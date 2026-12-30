using UnityEngine;

namespace ScholayGame
{
    /// 散热风道 (4 章；伯努利原理): a hot cooling-duct grate across each stretch of the room, too wide to jump. Standing on
    /// it burns (5% every 0.6 s). A fan at each end blows along one lane: a hero who steps in front of the fan's mouth is
    /// carried over the grate in one gust (the near fan toward the lock, the far one back). Once the lock is open the grate
    /// cools and the fans stop: the grate is walked over.
    internal sealed class TrapWind : ChestTrap
    {
        internal const float HalfWidth = 3.5f;
        /// The gust: how high it lifts, and how far past the grate it sets the hero down.
        internal static float LiftUp = 10.6f, Beyond = 1.5f;
        const float D0 = -.25f, D1 = 6f, LaneHalf = .6f, MouthNear = .65f, MouthFar = .2f;

        /// The painted layouts' grate middles (world x from the room's middle, left then right; outputs/2026-12-19-机关房整张/c4).
        static readonly float[][] Placings = { new[] { -10.85f, 10.85f }, new[] { -9.6f, 12.1f }, new[] { -12.1f, 9.6f } };

        internal sealed class Grate
        {
            internal float u0, u1;
            internal SpriteRenderer art;
            internal readonly Fan[] fans = new Fan[2];
        }

        internal sealed class Fan
        {
            internal float u, lane;   // where it stands
            internal int blow;        // +1 along u (toward the lock), -1 back
            internal float mouth0, mouth1;   // the stretch in front of its mouth (u) where it takes a hero
            internal SpriteRenderer art;
            internal float puff;
        }

        internal readonly Grate[] grates = new Grate[2];
        static readonly string[] FanFrames = { "room-c4-wind-duct", "room-c4-wind-duct-a", "room-c4-wind-duct-b" };

        internal TrapWind(ChestRoom room, int dir) : base(room, TrapKind.Wind, dir) { }

        internal override string Line => "机关房 · 格栅烫脚：站到风口前，让风把你吹过去";
        internal override string Science => "风道越窄，风越急（伯努利原理）";
        protected override string HitClip => "hit-fire";
        protected override GameAudio.Cue HitCue => GameAudio.Cue.StatusBurn;

        protected override void Lay()
        {
            uint h = room.Seed;
            // painted into the floor (list 5 nos. 9–11): three placings of the two grates, in world x (as for Dir +1)
            string art = $"room-c{Chapter}-wind";
            int layout = PaintedLayout(art, Placings.Length);
            for (int i = 0; i < grates.Length; i++)
            {
                var g = grates[i] = new Grate();
                float mid = (i == 0 ? -1f : 1f) * (NearU + FarU) / 2f;
                if (layout >= 0)
                {   // grate i stays on the side of negative u (i 0) or positive u (i 1)
                    var c = Placings[layout];
                    mid = (Dir > 0) == (i == 0) ? c[0] * Dir : c[1] * Dir;
                }
                g.u0 = mid - HalfWidth; g.u1 = mid + HalfWidth;
                float x0 = X(g.u0), x1 = X(g.u1);
                g.art = layout >= 0
                    ? FloorPatch(art, layout, X(mid) < LevelDirector.MidX ? 0 : 1)   // the grate's warm shimmer tints its patch
                    : Floor("Hot grate " + i, "room-trap-grate", Mathf.Min(x0, x1), Mathf.Max(x0, x1), D0, D1);
                // the fan toward the lock on one lane, the one back on the other (back or front by the dice)
                bool back = ((h >> (4 + i)) & 1) == 0;
                for (int k = 0; k < 2; k++)
                {
                    var f = g.fans[k] = new Fan { blow = k == 0 ? 1 : -1, lane = (k == 0) == back ? 4.5f : 1.5f };
                    float edge = f.blow > 0 ? g.u0 : g.u1;
                    f.u = edge - f.blow * 1.3f;
                    f.mouth0 = Mathf.Min(edge - f.blow * MouthNear, edge + f.blow * MouthFar);
                    f.mouth1 = Mathf.Max(edge - f.blow * MouthNear, edge + f.blow * MouthFar);
                    f.art = RoomArt.Stand(root, $"Wind fan {i}.{k}", FanFrames[0], X(f.u), f.lane + .05f);
                    f.puff = k * .3f;
                }
            }
        }

        internal bool OnGrate(Grate g, float x) { float u = U(x); return u >= g.u0 && u <= g.u1; }

        internal bool AtMouth(Fan f, float x, float depth) { float u = U(x); return u >= f.mouth0 && u <= f.mouth1 && Mathf.Abs(depth - f.lane) <= LaneHalf; }

        /// Where fan `k` of grate `i` takes a hero (the middle of its mouth).
        internal Vector2 Mouth(int i, int k) { var f = grates[i].fans[k]; return new Vector2(X((f.mouth0 + f.mouth1) / 2f), f.lane); }

        // ---------------------------------------------------------------- the judge
        protected override void Judge(PlayerController p, float dt)
        {
            foreach (var g in grates)
            {
                foreach (var f in g.fans)
                {
                    if (!AtMouth(f, p.X, p.Depth) || p.Body.height > .1f || p.State != PlayerState.Free || p.Rooted) continue;
                    // the gust: over the grate and a step beyond it
                    float land = (f.blow > 0 ? g.u1 : g.u0) + f.blow * Beyond;
                    float far = Mathf.Abs(land - U(p.X));
                    p.Face(Dir * f.blow);
                    if (p.Leap(far / AirTime(LiftUp), LiftUp))
                    {
                        FxClip.Play("blast-wind", Up(p.X, p.Depth, .7f), RoomArt.Order(p.Depth) + 6, width: 1.6f);
                        GameAudio.Play(GameAudio.Cue.Jump);
                    }
                    return;
                }
                if (OnGrate(g, p.X) && p.Body.height <= .15f) Hurt(p, ChestTraps.Burn, ChestTraps.BurnEvery);
            }
        }

        // ---------------------------------------------------------------- every machine
        protected override void Show(float dt)
        {
            float now = Time.time;
            bool still = room.Solved;
            int frame = still ? 0 : (int)(now * 14f) % FanFrames.Length;
            for (int i = 0; i < grates.Length; i++)
            {
                var g = grates[i];
                if (g.art) g.art.color = still ? Color.white : Color.Lerp(Color.white, new Color(1.06f, 1f, .97f), .5f + .5f * Mathf.Sin(now * 2.2f + i));
                foreach (var f in g.fans)
                {
                    if (f.art) RoomArt.Show(f.art, FanFrames[frame], f.lane + .05f);
                    // a gust drifts from the fan's mouth over the grate now and then: the lane the wind takes
                    if (still || (f.puff -= dt) > 0f) continue;
                    f.puff = .55f;
                    float u = (f.mouth0 + f.mouth1) / 2f;
                    FxClip.Play("blast-wind", Up(X(u), f.lane, .45f), RoomArt.Order(f.lane) + 2, width: .9f,
                        velocity: new Vector2(Dir * f.blow * 9f, 0f), tint: new Color(.85f, 1f, 1f, .75f));
                }
            }
        }
    }
}
