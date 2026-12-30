using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The way out of a won boss room (the lead, 12-29: 「打完首领，落下来的是云梯，爬上去就相当于通关了」): a rope ladder falls into the
    /// room by itself, hangs there stirring a little, and stays until a hero presses E at it and climbs. The host says where
    /// it hangs (world.phase); each machine draws its own.
    internal sealed class WayUp : RoomProp
    {
        const float Again = 1.1f;   // whoever took it is out of the way by then, and it falls again for the next one

        LevelDirector level;
        SkyLift rope;
        float fallsAt, hintFrom;

        internal static WayUp Hang(LevelDirector level, Transform parent, Vector2 at)
        {
            var go = new GameObject("云梯出口");
            go.transform.SetParent(parent, false);
            var w = go.AddComponent<WayUp>();
            w.level = level; w.x = at.x; w.depth = at.y;
            w.reachX = .9f; w.reachDepth = .7f;
            w.hintFrom = Time.time + SkyLift.UpFall;
            return w;
        }

        internal bool Hanging => rope && rope.Down;

        void Update()
        {
            if (rope || Time.time < fallsAt || level.Completed) return;
            if (fallsAt > 0f && !(LanSession.Active && LanWorld.AnyoneOnFloor())) return;   // everyone is up
            rope = SkyLift.Hang(transform, x, depth);
        }

        /// Somebody climbs it and it is hauled up with them. Where it hung; null while it is not down (co-op, two at once):
        /// then one of the hero's own falls beside it.
        internal Vector2? Take()
        {
            if (!Hanging) return null;
            Destroy(rope.gameObject);
            rope = null;
            fallsAt = Time.time + Again;
            return new Vector2(x, depth);
        }

        internal override bool Wordless => true;   // the key alone

        internal override string Hint(Vector2 at, PlayerController hero)
        {
            if (level.Completed || Time.time < hintFrom || Merchant.Near(at)) return null;
            // one's own crate or piece in reach comes first: E there never means the ladder
            if (hero && level.GearFloor && (level.GearFloor.CanOpen(hero) || level.GearFloor.PieceNear(hero, out _, out bool mine, out _) && mine)) return null;
            return "E ";
        }

        internal override bool Use(Vector2 at, PlayerController hero) => level.TakeLadder(hero);
    }

    public partial class LevelDirector
    {
        WayUp wayUp;
        SkyLift companionsDown;   // the ladders of the heroes nobody plays, while they climb down (PlaceBystanders)
        float calm;
        readonly List<PlayerController> atLadder = new();   // StandAtExit: these take it as soon as they can

        /// Where the ladder out of this room hangs; null: not (yet).
        internal Vector2? WayUpAt => wayUp ? new Vector2(wayUp.x, wayUp.depth) : null;
        internal bool WayUpHanging => wayUp && wayUp.Hanging;
        internal void HangWayUp(Vector2 at) { if (!wayUp) wayUp = WayUp.Hang(this, world, at); }
        /// A co-op guest: the host's hero took it.
        internal void WayUpTaken() { if (wayUp) wayUp.Take(); }

        /// Where the scene of this room has its ladder: nothing may come down there.
        internal bool LadderComesTo(Vector2 at) => storyLadder is { } way && !wayUp && Mathf.Abs(way.x - at.x) < 2.6f && Mathf.Abs(way.y - at.y) < 1.4f;

        /// Solo and the co-op host: once the room is won, its story told, and the crates and companions are down, the ladder falls.
        void TickWayUp(float dt)
        {
            if (!LeavesByLadder || !Cleared || Completed || DoorsHeld || (Story && Story.Showing)) return;
            if (!wayUp)
            {
                if (spoils) return;   // 首领宝箱 and the crates brought along come down first (TickSpoils)
                bool busy = companionsDown || (gearField && gearField.CrateFalling) || Heroes.Exists(h => SkyLift.Holding(h));
                calm = busy ? 0f : calm + dt;
                if (calm < .5f && atLadder.Count == 0) return;
                if (stroll && !stroll.AtEnd && atLadder.Count == 0) return;   // what is said here is said first, unless they walk on
                if (stroll && stroll.Ladder is { } there) storyLadder = there;
                HangWayUp(storyLadder ?? WayUpSpot());
            }
            for (int i = atLadder.Count - 1; i >= 0; i--)
            {
                var p = atLadder[i];
                if (p && p.IsAlive && !SkyLift.Holding(p))
                {
                    p.Teleport(wayUp.x, wayUp.depth, 1f);
                    if (!TakeLadder(p)) continue;
                }
                atLadder.RemoveAt(i);
            }
        }

        /// The ropes would hang before a companion's face.
        bool InFront(Vector2 at)
        {
            foreach (var npc in bystanders.Values)
                if (npc && npc.TryGetComponent<DepthBody>(out var b) && b.depth >= at.y && Mathf.Abs(b.x - at.x) < 1.5f) return true;
            return false;
        }

        /// Free floor a few steps from the hero (co-op: from the one nearest to all the others), inside the picture and away
        /// from the crates, what lies about, everybody standing there and the far door.
        Vector2 WayUpSpot()
        {
            const float Steps = 3.5f, Near = 2.5f, CrateRoom = 4.5f;
            var by = Player;
            float least = float.MaxValue;
            if (lan)
                foreach (var h in Heroes)
                {
                    if (!LanWorld.Available(h)) continue;
                    float sum = 0f;
                    foreach (var o in Heroes) if (LanWorld.Available(o)) sum += Mathf.Abs(o.X - h.X);
                    if (sum < least) { least = sum; by = h; }
                }
            if (!gearField) gearField = GearField.Attach(this, world);
            var from = new Vector2(by.X, Mathf.Clamp(by.Depth, .4f, DepthBody.MaxDepth - .8f));
            var trader = Merchant.Find();
            var cam = Camera.main;   // the picture around that hero (CameraTarget): at the room's ends it reaches further on one side
            float half = cam ? Mathf.Min(9.6f, cam.orthographicSize * cam.aspect) : 9.6f;
            float middle = Mathf.Clamp(from.x, RoomMinX + half, RoomMaxX - half);
            Vector2? best = null;
            least = float.MaxValue;
            for (int i = -28; i <= 28; i++)
                for (int k = -8; k <= 8; k++)
                {
                    var at = from + new Vector2(i * .5f, k * .5f);
                    if (at.x < PlayerMinX + 1.2f || at.x > Mathf.Min(PlayerMaxX, ExitX) - 3f || at.y < .4f || at.y > DepthBody.MaxDepth - .8f) continue;
                    float away = Mathf.Abs(at.x - from.x);
                    float cost = Mathf.Abs(away - Steps) * .5f + Mathf.Abs(k * .5f) * .8f + (away < Near ? 4f : 0f) +
                        (Mathf.Abs(at.x - middle) > half - 2.6f ? 6f : 0f) + (gearField.CrateWithin(at.x, CrateRoom) ? 4f : 0f) + (InFront(at) ? 8f : 0f);
                    if (cost >= least || !gearField.Free(at) || (trader && Mathf.Abs(trader.Body.x - at.x) < 3f)) continue;
                    least = cost; best = at;
                }
            return best ?? (RoomSpace.Walk != null ? RoomSpace.Walk.Nearest(from) : from);
        }

        /// E at the ladder: alone, the whole party leaves; in co-op (the host, for any seat) this one hero climbs. False: not now.
        internal bool TakeLadder(PlayerController hero)
        {
            if (!wayUp || !hero) return false;
            if (lan) return lan.TakeLadder(hero, wayUp);
            if (hero != Player || !SoloMayLeave || !CampaignState.Current.Advance()) return false;   // saved first
            advanceIn = ClimbAway(wayUp.Take());
            Completed = true;
            return true;
        }
    }
}
