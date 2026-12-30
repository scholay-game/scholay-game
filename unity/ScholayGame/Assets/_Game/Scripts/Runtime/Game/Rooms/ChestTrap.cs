using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// One 机关房 (the 宝箱房's third style): no monsters; a stretch of the room the party crosses to the lock at the far end,
    /// which opens and lets the crate fall when a hero gets there (the laser: when the light reaches the receiver). A hit
    /// costs health but never the last point (GearLoseHp). The one player or the co-op host judges every hero; guests draw
    /// the same trap from the same dice and clock (room.chest) and the host's hits on each seat.
    ///
    /// Once the lock is open the trap stops (待定清单 2 第 9 条, 12-18): the eels stay calm, the grate cools and the fans stand still,
    /// the turntables stop and their fence goes dead; the laser goes out a moment later, as before.
    ///
    /// The room is laid along u, from the middle (MidX) toward the lock: x = MidX + Dir·u. Two stretches of trap, u from
    /// NearU to FarU on either side of the middle; the middle stays clear (the doors above and below it), and so do both
    /// ends (the side doors).
    internal abstract class ChestTrap
    {
        internal readonly ChestRoom room;
        internal TrapKind Kind { get; }
        /// +1: the lock stands at the right end (the party came in on the left), -1: at the left end.
        internal int Dir { get; }
        protected Transform root;
        SpriteRenderer lockArt;

        internal const float NearU = 3.2f, FarU = 18.5f, GoalU = 19.6f, LockU = 21.2f, EndU = 23.2f;
        internal const float LockDepth = 4.4f;
        /// The flat things on the floor: over the floor and the door mats, under the shadows (PaintedRoom's order).
        internal const int FloorOrder = -16;

        internal float X(float u) => LevelDirector.MidX + Dir * u;
        internal float U(float x) => (x - LevelDirector.MidX) * Dir;
        internal virtual Vector2 LockSpot => new(X(LockU), LockDepth);
        /// Where the crate falls: before the lock.
        internal virtual Vector2 CrateSpot => new(X(LockU - 1.1f), 1.9f);

        /// Co-op, a crate a seat: the k-th of n around CrateSpot, past the goal and clear of the traps (two to a row
        /// 1.4 apart; a second row 1.4 deeper or nearer for a third and fourth).
        internal Vector2 CrateSpotOf(int k, int n)
        {
            var c = CrateSpot;
            if (n <= 1) return c;
            float u = U(c.x) + (k % 2 - .5f) * 1.4f;
            float depth = n <= 2 ? c.y : c.y + (k / 2 - .5f) * 1.4f;
            return new Vector2(X(u), depth);
        }

        // co-op: what the judge did to each seat, for the guests to show
        internal readonly int[] hits = new int[4], lost = new int[4];
        readonly int[] shown = new int[4];
        bool heard;
        /// A guest: it has the host's word on this trap (room.chest); how many of the host's hits it has drawn.
        internal bool Heard => heard;
        internal int SparksShown { get; private set; }
        readonly Dictionary<PlayerController, float> hurtAt = new();
        readonly List<Drift> drifts = new();
        struct Drift { public PlayerController p; public Vector2 v; public float left; }

        protected ChestTrap(ChestRoom room, TrapKind kind, int dir) { this.room = room; Kind = kind; Dir = dir; }

        internal static ChestTrap Build(ChestRoom room, TrapKind kind, int dir)
        {
            ChestTrap t = kind switch
            {
                TrapKind.Eels => new TrapEels(room, dir),
                TrapKind.Wind => new TrapWind(room, dir),
                TrapKind.Turntable => new TrapTurntable(room, dir),
                _ => new TrapLasers(room, dir),
            };
            t.root = new GameObject("Trap " + kind).transform;
            t.root.SetParent(room.transform);
            t.Lay();
            var at = t.LockSpot;
            t.lockArt = RoomArt.Stand(t.root, "Chest lock", RoomArt.Lock(false), at.x, at.y);
            room.Notice(t.Science, 8f);
            Debug.Log($"[Rooms] 机关房 {ChestTraps.Name(kind)}, the lock at the {(dir > 0 ? "right" : "left")} end");
            return t;
        }

        internal void Remove() { if (root) Object.Destroy(root.gameObject); }

        /// The lock's end: opposite the door the party came in by; through the door above or below (they stand in the
        /// middle), by the room's dice; dropped in (the ladder puts them at the left end, LevelDirector.SpawnPlayer), the right.
        internal static int DirFor(int enteredBy, uint seed) =>
            enteredBy == (int)CampaignState.MazeSide.Right ? -1
            : enteredBy == (int)CampaignState.MazeSide.Up || enteredBy == (int)CampaignState.MazeSide.Down ? (((seed >> 7) & 1) == 0 ? 1 : -1)
            : 1;

        // ---------------------------------------------------------------- what each kind says and does
        protected abstract void Lay();
        /// The line at the top until the lock opens, and the science under it for a while on the way in.
        internal abstract string Line { get; }
        internal abstract string Science { get; }
        internal virtual string SolvedLine => "机关房 · 锁开了，箱子落下来了";
        /// The judge: each hero alive in the room, every frame.
        protected abstract void Judge(PlayerController p, float dt);
        /// The judge: once a frame, before the heroes.
        protected virtual void JudgeTick(float dt) { }
        /// Every machine: draw it as it stands now.
        protected abstract void Show(float dt);
        internal virtual void Write(ChestRoom.Note n) { }
        internal virtual void Read(ChestRoom.Note n) { }
        protected virtual string HitClip => "hit-shock";
        protected virtual GameAudio.Cue HitCue => GameAudio.Cue.StatusShock;
        /// The lock opens when a hero gets to it (the laser: by the light on the receiver).
        protected virtual bool SolvesByWalking => true;
        /// The trap still works (judges the heroes): until the lock opens.
        protected virtual bool Running => !room.Solved;
        /// Checks and the campaign autopilot: open the lock as a hero would.
        internal virtual void DevSolve() { var at = CrateSpot; room.Solve(at.x, at.y); }

        // ---------------------------------------------------------------- every frame
        internal void Tick(float dt)
        {
            if (ChestRoom.Judges)
            {
                JudgeTick(dt);
                var level = room.Level;
                if (level && Running)
                    foreach (var p in level.Heroes)
                    {
                        // (the one player's companions hold their ground while there is nothing to fight: the trap is
                        // the player's to cross, not theirs)
                        if (!p || !p.gameObject.activeInHierarchy || !p.IsAlive || p.Companion != null) continue;
                        if (LanSession.Active && p.LanSeat >= 0 && LanWorld.Away(p.LanSeat)) continue;
                        Judge(p, dt);
                        if (SolvesByWalking && !room.Solved && U(p.X) >= GoalU) { var at = CrateSpot; room.Solve(at.x, at.y); }
                    }
                Slide(dt);
            }
            Show(dt);
            if (lockArt) RoomArt.Show(lockArt, room.Solved ? RoomArt.Lock(true) : RoomArt.Lock(false), LockSpot.y);
            ShowHits();
        }

        // ---------------------------------------------------------------- hits
        /// The judge: a hit costing `share` of the hero's health (never the last point), at most once per `grace` seconds.
        protected bool Hurt(PlayerController p, float share, float grace = -1f)
        {
            if (!p || !p.IsAlive || p.Invulnerable) return false;
            float now = Time.time;
            if (hurtAt.TryGetValue(p, out float at) && now - at < (grace < 0f ? ChestTraps.Grace : grace)) return false;
            hurtAt[p] = now;
            int before = p.Hp;
            p.GearLoseHp(Mathf.Max(1, Mathf.CeilToInt(p.maxHp * share)));
            int took = before - p.Hp;
            Spark(new Vector2(p.X, p.Depth), took);
            int seat = p.LanSeat;
            if (LanSession.Active && seat >= 0 && seat < hits.Length)
            {
                hits[seat]++; lost[seat] = took; shown[seat] = hits[seat];
                room.Changed();
            }
            return true;
        }

        /// The judge: seconds since this hero's last hit here (a big number if none).
        protected float SinceHurt(PlayerController p) => hurtAt.TryGetValue(p, out float at) ? Time.time - at : 999f;

        void Spark(Vector2 at, int took)
        {
            var pos = new Vector3(at.x, DepthBody.ScreenY(at.y) + .9f * DepthBody.Scale(at.y), 0f);
            FxClip.Play(HitClip, pos, RoomArt.Order(at.y) + 8, width: 1.3f);
            GameAudio.Play(HitCue);
            if (took > 0) DamageNumbers.Word(pos + Vector3.up * .7f, "-" + took, new Color32(255, 128, 96, 255));
        }

        /// A guest: the host's hits it has not shown yet, at the seat's hero as this machine draws it.
        void ShowHits()
        {
            if (ChestRoom.Judges) return;
            for (int s = 0; s < hits.Length; s++)
            {
                if (shown[s] >= hits[s]) continue;
                shown[s] = hits[s];
                if (LanWorld.TryShownSeat(s, out var at)) { Spark(at, lost[s]); SparksShown++; }
            }
        }

        internal void WriteAll(ChestRoom.Note n)
        {
            n.kind = (int)Kind; n.dir = Dir;
            n.hits = (int[])hits.Clone(); n.lost = (int[])lost.Clone();
            Write(n);
        }

        internal void ReadAll(ChestRoom.Note n)
        {
            if (n.hits != null && n.hits.Length == hits.Length)
            {
                for (int s = 0; s < hits.Length; s++)
                {
                    if (n.hits[s] < hits[s] || !heard) shown[s] = n.hits[s];   // the first word, or a host that started again
                    hits[s] = n.hits[s];
                    lost[s] = n.lost != null && n.lost.Length > s ? n.lost[s] : 0;
                }
                heard = true;
            }
            Read(n);
        }

        // ---------------------------------------------------------------- throws
        /// A hop's height and time (a little jump of its own: co-op guests draw the host's hero while it is in the air).
        internal const float HopUp = 6.5f;
        static float hopTime = -1f;
        internal static float HopTime => hopTime > 0f ? hopTime : hopTime = AirTime(HopUp);

        /// Seconds a jump started at upward speed `up` stays in the air (the hero's own jump gravity).
        internal static float AirTime(float up)
        {
            const float dt = 1f / 240f;
            float vz = up, h = 0f, t = 0f;
            while (t < 3f)
            {
                vz -= PlayerController.JumpGravityAt(vz) * dt;
                h += vz * dt;
                t += dt;
                if (h <= 0f && vz < 0f) break;
            }
            return t;
        }

        /// The judge: throw the hero by (dx, dDepth) in world units: a hop when it is free (the hop carries it along x,
        /// a slide the depth), else a quick slide.
        protected void Knock(PlayerController p, float dx, float dDepth, float up = HopUp)
        {
            if (p.State == PlayerState.Free && !p.Rooted)
            {
                float t = up == HopUp ? HopTime : AirTime(up);
                if (Mathf.Abs(dx) > .01f) p.Face(dx);
                if (p.Leap(Mathf.Abs(dx) / t, up))
                {
                    if (Mathf.Abs(dDepth) > .001f) drifts.Add(new Drift { p = p, v = new Vector2(0f, dDepth / t), left = t });
                    return;
                }
            }
            const float slide = .22f;
            drifts.Add(new Drift { p = p, v = new Vector2(dx, dDepth) / slide, left = slide });
        }

        void Slide(float dt)
        {
            for (int i = drifts.Count - 1; i >= 0; i--)
            {
                var d = drifts[i];
                if (!d.p) { drifts.RemoveAt(i); continue; }
                float step = Mathf.Min(dt, d.left);
                Push(d.p, d.v.x * step, d.v.y * step);
                d.left -= step;
                if (d.left <= 0f) drifts.RemoveAt(i);
                else drifts[i] = d;
            }
        }

        /// The judge: move the hero by (dx, dDepth) within the room.
        protected static void Push(PlayerController p, float dx, float dDepth)
        {
            var b = p.Body;
            b.x = Mathf.Clamp(b.x + dx, LevelDirector.PlayerMinX, LevelDirector.PlayerMaxX);
            b.depth = Mathf.Clamp(b.depth + dDepth, DepthBody.MinDepth, DepthBody.MaxDepth);
        }

        // ---------------------------------------------------------------- drawing helpers
        /// A flat picture on the floor covering x0..x1 and depth d0..d1 (its bottom edge at d0).
        protected SpriteRenderer Floor(string name, string id, float x0, float x1, float d0, float d1, int order = FloorOrder, bool flip = false)
        {
            float w = Mathf.Abs(x1 - x0), y0 = DepthBody.ScreenY(d0), y1 = DepthBody.ScreenY(d1);
            var sr = WorldUtil.Rect(root, name, Vector3.zero, new Vector2(w, w), Color.white, order);
            sr.transform.position = new Vector3((x0 + x1) / 2f, y0, 0f);
            if (GameSprites.Use(sr, id, w))
            {
                var s = sr.transform.localScale;
                sr.transform.localScale = new Vector3(s.x, (y1 - y0) / sr.sprite.bounds.size.y, 1f);
            }
            else sr.color = new Color(1f, 1f, 1f, .4f);
            sr.flipX = flip;
            return sr;
        }

        // ---------------------------------------------------------------- fixtures painted into the floor
        /// The lead, list 5 nos. 9–11: a trap's fixed parts painted into the room's floor (image2 over the room's own floor,
        /// outputs/2026-12-19-机关房整张/), two or three layouts per kind. Each layout is two patches, one either side of
        /// the clear middle (Sprites/{art}-{layout}-{side}, side 0 left in the world, 1 right), fading at their ends into
        /// the room's floor. The layout is picked by the room's seed, so every machine shows the same one.
        /// -1 when the patches are not drawn (the trap lays its own pictures then).
        protected int PaintedLayout(string art, int layouts) =>
            layouts > 0 && GameSprites.Get(art + "-0-0") ? (int)(room.Seed % (uint)layouts) : -1;

        /// Patch `side` of a painted layout, over the room's floor and its seam shading, under every floor mark.
        protected SpriteRenderer FloorPatch(string art, int layout, int side)
        {
            float lo = side == 0 ? LevelDirector.MidX - (FarU - .3f) - PatchMargin : LevelDirector.MidX + NearU + .3f - PatchMargin;
            float hi = side == 0 ? LevelDirector.MidX - (NearU + .3f) + PatchMargin : LevelDirector.MidX + FarU - .3f + PatchMargin;
            var sr = WorldUtil.Rect(root, $"Painted floor {side}", Vector3.zero, Vector2.one, Color.white, PatchOrder);
            var patch = GameSprites.Get($"{art}-{layout}-{side}");
            if (!patch) return sr;
            sr.sprite = patch;
            float top = PaintedRoom.WallBaseY, bottom = PaintedRoom.RoomBottom;
            int Px(float x) => Mathf.RoundToInt((x - LevelDirector.RoomMinX) * 100f);
            int Row(float y) => Mathf.RoundToInt((PaintedRoom.RoomTop - y) * 100f);
            var (x0, y0, x1, y1) = DoorPaint.OnGrid(patch, Px(lo), Row(top), Px(hi), Row(bottom));
            (lo, hi) = (LevelDirector.RoomMinX + x0 / 100f, LevelDirector.RoomMinX + x1 / 100f);
            (top, bottom) = (PaintedRoom.RoomTop - y0 / 100f, PaintedRoom.RoomTop - y1 / 100f);
            sr.transform.localScale = new Vector3((hi - lo) / patch.bounds.size.x, (top - bottom) / patch.bounds.size.y, 1f);
            sr.transform.position = new Vector3((lo + hi) / 2f, bottom - patch.bounds.min.y * sr.transform.localScale.y, 0f);
            return sr;
        }
        /// How far a patch reaches past the stretch it dresses (it fades out over it).
        const float PatchMargin = .8f;
        internal const int PatchOrder = -33;
        /// The chapter this room is in (each chapter paints its own floors).
        protected static int Chapter => CampaignState.Current.chapter;

        /// Where a standing picture's middle is drawn at (x, depth), `height` world units up (at that depth's size).
        protected static Vector3 Up(float x, float depth, float height) =>
            new(x, DepthBody.ScreenY(depth) + height * DepthBody.Scale(depth), 0f);
    }
}
