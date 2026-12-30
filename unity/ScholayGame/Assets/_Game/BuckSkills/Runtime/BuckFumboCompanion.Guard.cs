using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    // 越狱猩猩 is a door that walks (主创 12-24: 「尽量让它承担持盾防御的角色 保持在巴克的前面或后面帮挡怪物或者飞行道具」). He keeps a step and a
    // half from 巴克 on the side the enemies are on, behind him when they are on both, with the cell door outwards. What flies
    // level and what strikes or charges from in front of the door ends at it (Enemy.Door.cs asks here), and mobs walk round it.
    // A heavy blow is stopped too, but throws him back, and the way is open until he has walked up again. He slaps the door
    // down on one that stands against it, seldom, and not while a shot is on its way to it or a boss before it draws back for a blow.
    internal sealed partial class BuckFumboCompanion
    {
        /// How far from Buck he stands; the next change of side at the earliest after ChangeWait; how far a heavy blow throws him.
        const float Post = 1.4f, PostBehindLoader = 1.9f, ChangeWait = 1.5f, Shoved = 2.5f, ShoveSeconds = .42f;
        /// How fast he walks backwards behind his door (faster than that he turns and runs), and comes back after a heavy blow.
        const float BackPace = 3.4f, ReturnPace = 2.7f;
        const float SlapWait = 2.5f, ShotSoon = .7f;
        const float DoorFront = .68f;      // the door's outer face from his feet, at the pictures' own size
        internal const float DoorDepth = .5f;   // this far beside its line it still stops things
        const float Watch = 9.5f;          // how far to a side of Buck an enemy counts

        static readonly List<BuckFumboCompanion> doors = new();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void NoDoors() { doors.Clear(); DoorStopped = DoorShoved = 0; }
        /// For the checks and the measuring: blows and shots stopped, and how many of them threw him back.
        internal static int DoorStopped { get; private set; }
        internal static int DoorShoved { get; private set; }
        internal static BuckFumboCompanion AtTheDoor => doors.Count > 0 ? doors[^1] : null;

        LayeredClip drawnBrace;
        bool Guards => role == "pet-orangutan" && drawnIdle && stride != null;
        float side, sideSince = float.NegativeInfinity;
        bool turned, returning, settled;
        float shovedAt = float.NegativeInfinity, shoveDir, shoveFrom, returnSince;
        float nudgedAt = float.NegativeInfinity;
        object takenBy;       // the swing or shot the door is stopping: it meets it frame after frame
        float takenAt = float.NegativeInfinity;

        internal float DoorX => x + facing * DoorFront * DepthBody.Scale(depth);
        bool Slapping => Time.time - attackedAt < ClipSeconds(drawnAttack);
        /// From the blow until he has it up again there is no door.
        bool DoorDown => Slapping && Time.time - attackedAt >= strikeWait;
        internal bool DoorStands => Guards && !Arriving && !returning && !turned && !DoorDown && Alive;

        void BindGuard()
        {
            drawnBrace = SummonDrop.Clip(owner.assets, "buck-jailbreaker", "brace");
            side = -owner.Facing;
            doors.Add(this);
        }

        void OnDestroy() => doors.Remove(this);

        bool With(Enemy e) => owner && e.gameObject.scene == owner.gameObject.scene && LanWorld.Available(owner);

        // ---- asked by the enemies (Enemy.Door.cs)

        /// The door a blow along `dir` over this ground runs into; null: none. The blow has to come from in front of it.
        /// wide: how far beside its own line the blow sweeps, when that is more than the door covers.
        internal static BuckFumboCompanion DoorAgainst(Enemy from, in AttackFootprint area, float dir, float wide = 0f)
        {
            foreach (var d in doors)
            {
                if (!d || !d.DoorStands || d.facing * dir >= 0f || Mathf.Abs(d.depth - area.Depth) > Mathf.Max(DoorDepth, wide) || !d.With(from)) continue;
                float start = (area.X - dir * area.HalfWidth - d.x) * d.facing, end = (area.X + dir * area.HalfWidth - d.x) * d.facing;
                if (start > .3f && end <= DoorFront * DepthBody.Scale(d.depth)) return d;
            }
            return null;
        }

        /// The door in the way of an enemy at (atX, atDepth), no further than `near` before its face; `gap`: how far from his feet.
        internal static BuckFumboCompanion DoorBefore(Enemy e, float atX, float atDepth, float beside, float near, out float gap)
        {
            gap = 0f;
            foreach (var d in doors)
            {
                if (!d || !d.DoorStands || Mathf.Abs(d.depth - atDepth) > beside || !d.With(e)) continue;
                gap = (atX - d.x) * d.facing;
                if (gap > .2f && gap < DoorFront * DepthBody.Scale(d.depth) + near) return d;
            }
            return null;
        }

        internal bool Hides(float atX, float atDepth) => (atX - DoorX) * facing < .1f && Mathf.Abs(atDepth - depth) <= DoorDepth;

        /// The door takes a blow from `swing` (the same one goes on over some frames). True the first time.
        internal bool Take(object swing, bool heavyBlow, float height)
        {
            bool again = ReferenceEquals(swing, takenBy) && Time.time - takenAt < .5f;
            takenBy = swing; takenAt = Time.time;
            if (again) return false;
            DoorStopped++;
            FxClip.Play("iron-spark", Floor.Point(DoorX, depth, height), Floor.Order(depth) + 6, width: heavyBlow ? 1.5f : .9f, flip: facing > 0f, share: true);
            GameAudio.Action(GameAudio.Cue.Block, x, heavyBlow ? .8f : 1.05f);
            if (!heavyBlow) { nudgedAt = Time.time; return true; }
            DoorShoved++;
            shovedAt = Time.time; shoveDir = -facing; shoveFrom = x;
            attackedAt = float.NegativeInfinity; strikeTarget = null;
            returning = true; settled = false;
            returnSince = Time.time;
            stride.Stand();
            GameFeel.Shake(.14f, .12f);
            return true;
        }

        // ---- his own step
        void StepGuard(float dt)
        {
            if (dt <= 0f) return;
            Engaged = null;
            float gone = float.IsNaN(ownerWasX) || Mathf.Abs(owner.X - ownerWasX) > 1.5f ? 0f : owner.X - ownerWasX;
            ownerWasX = owner.X;
            ownerPace = Mathf.Lerp(ownerPace, Mathf.Abs(gone) / dt, 1f - Mathf.Exp(-dt * 14f));

            bool left = false, right = false;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!Foe(e) || Mathf.Abs(e.X - owner.X) > Watch) continue;
                if (e.X < owner.X - .3f) left = true;
                else if (e.X > owner.X + .3f) right = true;
            }
            bool foes = left || right;
            // on both sides: at his back, Buck shoots what is before him
            float want = !foes || left && right ? -owner.Facing : right ? 1f : -1f;
            if (want != side && Time.time - sideSince >= ChangeWait) { side = want; sideSince = Time.time; settled = false; }

            if (Time.time - shovedAt < ShoveSeconds)
            {
                float rest = 1f - (Time.time - shovedAt) / ShoveSeconds;
                Go(new Vector2(shoveFrom + shoveDir * Shoved * (1f - rest * rest), depth));
                return;
            }
            if (Time.time - shovedAt < ClipSeconds(drawnBrace)) return;   // he pushes himself up again
            if (Slapping) return;

            var master = new Vector2(owner.X, owner.Depth);
            float off = side != owner.Facing && combat.LoaderOut ? PostBehindLoader : Post;
            var spot = new Vector2(Mathf.Clamp(owner.X + side * off, owner.minX, owner.maxX), Mathf.Min(owner.Depth + .14f, DepthBody.MaxDepth));
            var goal = legs.Follow(master, spot);
            var at = new Vector2(x, depth);
            var aim = legs.Aim(ref at, goal, master);
            x = at.x; depth = at.y;   // no way left: he is put beside Buck
            float far = (goal - at).magnitude, dx = goal.x - at.x;
            if (returning && (far < .35f || Time.time - returnSince > 4f)) returning = false;

            bool still = ownerPace < .3f;
            if (settled && still && far < .3f) { stride.Stand(); facing = foes ? side : owner.Facing; return; }
            settled = still && far < .04f;
            if (settled) { stride.Stand(); turned = false; facing = foes ? side : owner.Facing; return; }

            if (!foes && !returning)
            {   // nobody about: after Buck as the others go (Step), a walk for the last bit and a run for more
                turned = false;
                strolling = far < (strolling ? 1f : Stepping ? 0f : .6f);
                float quick = strolling ? SummonStride.StrollPace : 5.6f;
                float oldX = x, oldDepth = depth;
                Go(new Vector2(Mathf.MoveTowards(at.x, aim.x, dt * quick), Mathf.MoveTowards(at.y, aim.y, dt * Mathf.Min(3.3f, quick))));
                float along = x - oldX, across = depth - oldDepth;
                if (Mathf.Abs(along) > .002f) facing = Mathf.Sign(along);
                if (along != 0f || across != 0f) { restless = Time.time + .05f; stride.Move(along, across, dt, facing, DepthBody.Scale(depth)); }
                else if (Time.time >= restless) stride.Stand();
                return;
            }

            // away from the side he guards: backwards behind the door, as long as he keeps up
            bool inwards = foes && dx * side < 0f;
            if (!inwards || returning) turned = false;
            else if (!turned) turned = -dx * side > .6f;
            else turned = ownerPace > BackPace || -dx * side > .15f;
            bool backwards = inwards && !turned;
            // no faster than he goes backwards he walks, forwards too: a turn of Buck's does not make him run for a frame
            bool leaning = !backwards && !turned && far < 3f && Against();
            strolling = backwards || leaning || !returning && !turned && far < (strolling ? 1f : .6f) && ownerPace < BackPace * (strolling ? 1.1f : .9f);
            float pace = Mathf.Clamp(ownerPace + far * 5f, SummonStride.StrollPace, returning ? ReturnPace : strolling ? BackPace : Mathf.Max(5.6f, ownerPace + .8f));
            // against a mob he leans the door on it, he does not sweep it along
            if (leaning) pace = Mathf.Min(pace, 1.4f);
            var next = new Vector2(Mathf.MoveTowards(at.x, aim.x, dt * pace), Mathf.MoveTowards(at.y, aim.y, dt * Mathf.Min(3.3f, pace)));
            if (foes && !turned) facing = side;
            else if (Mathf.Abs(next.x - at.x) > .002f) facing = Mathf.Sign(next.x - at.x);
            float wasX = x, wasDepth = depth;
            Go(next);
            stride.Move(x - wasX, depth - wasDepth, dt, facing, DepthBody.Scale(depth), strolling);
        }

        void Go(Vector2 to)
        {
            var at = SummonLegs.Hold(new Vector2(x, depth), new Vector2(Mathf.Clamp(to.x, owner.minX, owner.maxX), to.y));
            x = at.x; depth = at.y;
        }

        bool Foe(Enemy e) => e && e.Alive && !e.Cage && e.gameObject.scene == owner.gameObject.scene &&
            Mathf.Abs(e.X - owner.X) <= 14f && Mathf.Abs(e.Depth - owner.Depth) <= 3.3f;

        bool Leaning(Enemy e, float more) => Foe(e) && Mathf.Abs(e.Depth - depth) < DoorDepth && (e.X - x) * facing is var gap && gap > 0f &&
            gap < DoorFront * DepthBody.Scale(depth) + e.halfWidth * Enemy.DoorHalf + more;

        bool Against()
        {
            foreach (var e in Enemy.AttackTargets) if (Leaning(e, .08f)) return true;
            return false;
        }

        void TickSlap()
        {
            // his hand is up already: he lets it be, if the door would still be down as the blow lands
            if (strikeTarget && Slapping && !DoorDown && BlowComing(attackedAt + ClipSeconds(drawnAttack) - Time.time))
            {
                strikeTarget = null;
                attackedAt = float.NegativeInfinity;
                nextAttack = Time.time;
                return;
            }
            if (strikeTarget && !clanged && Time.time - attackedAt >= strikeWait - .16f)
            {
                clanged = true;
                GameAudio.Action(GameAudio.Cue.ApeDoor, x);
            }
            if (strikeTarget && Time.time - attackedAt >= strikeWait)
            {
                if (Leaning(strikeTarget, .6f)) Strike(strikeTarget);
                strikeTarget = null;
            }
            if (Time.time < nextAttack || Slapping || !DoorStands || Stepping && ownerPace > .5f) return;
            Enemy nearest = null;
            foreach (var e in Enemy.AttackTargets)
                if (Leaning(e, .25f) && (!nearest || Mathf.Abs(e.X - x) < Mathf.Abs(nearest.X - x))) nearest = e;
            if (!nearest || ShotComing() || BlowComing(AnyWindup)) return;
            strikeTarget = nearest;
            attackedAt = Time.time;
            nextAttack = attackedAt + SlapWait;
            stride.Stand();
            clanged = false;
        }
        const float AnyWindup = 60f;   // a finite one: no blow at all is infinity
        bool clanged;   // the sound of this slap has begun

        /// A boss before the door draws back for a blow that lands within `soon`, or is in the middle of a run of them.
        bool BlowComing(float soon)
        {
            foreach (var e in Enemy.AttackTargets)
                if (Foe(e) && (e.X - x) * facing > 0f && Mathf.Abs(e.X - x) <= Watch && e.BlowIn <= soon) return true;
            return false;
        }

        bool ShotComing()
        {
            foreach (var s in EnemyShot.All)
                if (s && s.Direction * facing < 0f && Mathf.Abs(s.Depth - depth) <= DoorDepth && (s.X - DoorX) * facing > 0f &&
                    s.Warns(DoorX, out _, out float soon) && soon < ShotSoon) return true;
            return false;
        }

        /// Shoved: the whole clip. A light knock: its last two pictures, a hand's breadth back, while he stands.
        Sprite GuardFrame()
        {
            if (!drawnBrace) return null;
            float shoved = Time.time - shovedAt;
            if (shoved < ClipSeconds(drawnBrace)) return At(drawnBrace, shoved, false);
            float knocked = Time.time - nudgedAt;
            if (knocked < NudgeSeconds && !Stepping && !Slapping) return drawnBrace.body[drawnBrace.FrameCount - (knocked < NudgeSeconds * .6f ? 2 : 1)];
            return null;
        }
        const float NudgeSeconds = .18f;
        float Nudge
        {
            get
            {
                float t = (Time.time - nudgedAt) / NudgeSeconds;
                return t < 1f && Guards && !Stepping ? facing * .08f * (1f - t) : 0f;
            }
        }

        /// Beside Buck he is drawn behind him: Buck's gun and what it fires stay in front.
        int GuardOrder(int order) => Mathf.Abs(owner.Depth - depth) < .4f && Mathf.Abs(owner.X - x) < 3.5f ? Mathf.Min(order, owner.Body.SortingOrder - 1) : order;
    }
}
