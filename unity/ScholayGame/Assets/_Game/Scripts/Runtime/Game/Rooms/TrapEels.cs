using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 电鳗池 (3 章；导体和绝缘体): a shallow puddle across each stretch of the room with an electric eel in it. Every few
    /// seconds the eel lights up (the warning), then the whole puddle is live for a moment: a hero standing in the water
    /// loses 10% and jolts. The rubber mats in the water are safe (rubber does not conduct), and so is the air (a jump).
    /// Once the lock is open the eels stay calm (their clock stops).
    internal sealed class TrapEels : ChestTrap
    {
        /// Calm, then the eel glows, then the water is live (seconds).
        internal static float Calm = 1.9f, Warn = .8f, Live = .35f;
        internal static float Cycle => Calm + Warn + Live;
        const float D0 = -.25f, D1 = 6f;      // the puddle's drawn depths (its rows); the floor runs 0..6
        const float Margin = .3f;

        internal sealed class Pool
        {
            internal float u0, u1;
            internal bool flip;
            internal SpriteRenderer water, eel;
            internal readonly List<Vector4> mats = new();   // u, depth, half width (u), half depth
            internal float phase;                            // its cycle runs this far after the first pool's
            internal int was = -1;                           // the stage drawn last (0 calm, 1 glowing, 2 live)
        }

        internal readonly Pool[] pools = new Pool[2];
        /// The judge's clock: seconds into the first pool's cycle (guests take it from room.chest).
        internal float clock;
        static Color32[] wetPixels;
        static int wetW, wetH;

        internal TrapEels(ChestRoom room, int dir) : base(room, TrapKind.Eels, dir) { }

        // ---------------------------------------------------------------- the painted layouts
        /// The lead, list 5 nos. 9–11: fixtures painted into the room picture. Chapter 3's pool room has three layouts
        /// painted into its floor (image2 over c3a's floor, outputs/2026-12-19-机关房整张/c3/), one picked by the room's
        /// seed, so every machine shows the same. In world x (the room's Dir does not mirror a painting): per side of the
        /// room, left then right, the puddle's mirroring and its four mats (x, depth, half width, half depth).
        internal readonly struct PaintedPool
        {
            internal readonly bool flip;
            internal readonly Vector4[] mats;
            internal PaintedPool(bool flip, Vector4[] mats) { this.flip = flip; this.mats = mats; }
        }
        static readonly PaintedPool[][] Layouts =
        {
            new[] { new PaintedPool(false, new[] { new Vector4(-1.301f, 4.1f, 1.15f, 0.5f), new Vector4(1.933f, 1.9f, 0.75f, 0.42f), new Vector4(5.167f, 4.0f, 1.15f, 0.5f), new Vector4(8.401f, 2.0f, 0.75f, 0.42f) }), new PaintedPool(true, new[] { new Vector4(20.399f, 1.8f, 1.15f, 0.5f), new Vector4(23.633f, 3.9f, 0.75f, 0.42f), new Vector4(26.867f, 2.1f, 1.15f, 0.5f), new Vector4(30.101f, 4.2f, 0.75f, 0.42f) }) },
            new[] { new PaintedPool(true, new[] { new Vector4(-1.301f, 2.0f, 1.15f, 0.5f), new Vector4(1.933f, 4.1f, 0.75f, 0.42f), new Vector4(5.167f, 1.7f, 1.15f, 0.5f), new Vector4(8.401f, 3.9f, 0.75f, 0.42f) }), new PaintedPool(false, new[] { new Vector4(20.399f, 4.0f, 1.15f, 0.5f), new Vector4(23.633f, 2.1f, 0.75f, 0.42f), new Vector4(26.867f, 4.2f, 1.15f, 0.5f), new Vector4(30.101f, 1.9f, 0.75f, 0.42f) }) },
            new[] { new PaintedPool(false, new[] { new Vector4(-1.301f, 1.6f, 1.15f, 0.5f), new Vector4(1.933f, 4.8f, 0.75f, 0.42f), new Vector4(5.167f, 1.3f, 1.15f, 0.5f), new Vector4(8.401f, 4.4f, 0.75f, 0.42f) }), new PaintedPool(true, new[] { new Vector4(20.399f, 4.5f, 1.15f, 0.5f), new Vector4(23.633f, 1.4f, 0.75f, 0.42f), new Vector4(26.867f, 4.6f, 1.15f, 0.5f), new Vector4(30.101f, 1.5f, 0.75f, 0.42f) }) },
        };
        /// The layout this room drew (-1: the old dice, when the patches are not drawn).
        internal int Layout { get; private set; } = -1;

        internal override string Line => "机关房 · 电鳗一亮就放电：站上橡胶垫，或者跳起来";
        internal override string Science => "水导电，橡胶不导电（导体和绝缘体）";

        protected override void Lay()
        {
            uint h = room.Seed;
            Layout = PaintedLayout("room-c3-eels", Layouts.Length);
            for (int i = 0; i < pools.Length; i++)
            {
                if (Layout >= 0) { LayPainted(i); continue; }
                var pool = pools[i] = new Pool();
                float a = i == 0 ? -FarU : NearU, b = i == 0 ? -NearU : FarU;
                pool.u0 = a + Margin; pool.u1 = b - Margin;
                pool.flip = ((h >> (3 + i)) & 1) == 1;
                pool.phase = i * Cycle / 2f;
                float x0 = X(pool.u0), x1 = X(pool.u1);
                pool.water = Floor("Eel pool " + i, "room-trap-water", Mathf.Min(x0, x1), Mathf.Max(x0, x1), D0, D1, FloorOrder, pool.flip);
                // four rubber mats in a zigzag (big and small by turns), low and high by the dice
                bool high = ((h >> (5 + i)) & 1) == 1;
                for (int m = 0; m < 4; m++)
                {
                    float f = .17f + m * .22f;
                    float u = Mathf.Lerp(pool.u0, pool.u1, f);
                    uint k = ChallengeRules.Hash(room.Seed + ":mat:" + i + ":" + m);
                    float depth = (high ? 3.9f : 1.3f) + (k % 90) / 100f;
                    bool big = m % 2 == 0;
                    var mat = new Vector4(u, depth, big ? 1.15f : .75f, big ? .5f : .42f);
                    pool.mats.Add(mat);
                    float mx = X(u);
                    Floor($"Eel mat {i}.{m}", big ? "room-trap-mat-big" : "room-trap-mat-small", mx - mat.z, mx + mat.z, depth - mat.w, depth + mat.w, FloorOrder + 2);
                    high = !high;
                }
                pool.eel = WorldUtil.Rect(root, "Eel " + i, Vector3.zero, Vector2.one, Color.white, FloorOrder + 4);
                GameSprites.Use(pool.eel, "room-trap-eel", RoomArt.Width("room-trap-eel", 3f));
            }
        }

        /// Pool i from the painted layout: the patch is the water (it flashes when live), the mats are in the painting.
        void LayPainted(int i)
        {
            var pool = pools[i] = new Pool();
            float a = i == 0 ? -FarU : NearU, b = i == 0 ? -NearU : FarU;
            pool.u0 = a + Margin; pool.u1 = b - Margin;
            pool.phase = i * Cycle / 2f;
            int side = X((pool.u0 + pool.u1) / 2f) < LevelDirector.MidX ? 0 : 1;
            var painted = Layouts[Layout][side];
            pool.flip = painted.flip;
            foreach (var m in painted.mats) pool.mats.Add(new Vector4(U(m.x), m.y, m.z, m.w));
            pool.water = FloorPatch("room-c3-eels", Layout, side);
            pool.eel = WorldUtil.Rect(root, "Eel " + i, Vector3.zero, Vector2.one, Color.white, FloorOrder + 4);
            GameSprites.Use(pool.eel, "room-trap-eel", RoomArt.Width("room-trap-eel", 3f));
        }

        // ---------------------------------------------------------------- the water
        /// Is (x, depth) under water in this pool (the puddle as drawn: its picture's own outline)?
        internal bool Wet(Pool pool, float x, float depth)
        {
            float lo = Mathf.Min(X(pool.u0), X(pool.u1)), hi = Mathf.Max(X(pool.u0), X(pool.u1));
            if (x < lo || x > hi) return false;
            float gx = (x - lo) / (hi - lo);
            if (pool.flip) gx = 1f - gx;
            float y0 = DepthBody.ScreenY(D0), y1 = DepthBody.ScreenY(D1);
            float gy = (DepthBody.ScreenY(Mathf.Clamp(depth, DepthBody.MinDepth, DepthBody.MaxDepth)) - y0) / (y1 - y0);
            if (gy < 0f || gy > 1f) return false;
            if (wetPixels == null)
            {
                var sp = GameSprites.Get("room-trap-water");
                if (!sp || !sp.texture || !sp.texture.isReadable) return gx > .04f && gx < .96f;   // no picture to read: the box
                var t = sp.texture;
                wetPixels = t.GetPixels32(); wetW = t.width; wetH = t.height;
            }
            int px = Mathf.Clamp((int)(gx * wetW), 0, wetW - 1), py = Mathf.Clamp((int)(gy * wetH), 0, wetH - 1);
            return wetPixels[py * wetW + px].a > 128;
        }

        /// A spot in pool `i`'s water well off its mats and its edge (checks): the nearest such to the pool's middle.
        internal bool TryWetSpot(int i, out Vector2 at)
        {
            var pool = pools[i];
            float mid = (pool.u0 + pool.u1) / 2f;
            for (float du = 0f; du < 6f; du += .5f)
                foreach (float u in new[] { mid + du, mid - du })
                    for (float d = 1f; d <= 5f; d += .5f)
                    {
                        float x = X(u);
                        bool ok = true;
                        foreach (var o in new[] { Vector2.zero, new Vector2(.5f, 0f), new Vector2(-.5f, 0f), new Vector2(0f, .5f), new Vector2(0f, -.5f) })
                            ok &= Wet(pool, x + o.x, d + o.y) && !OnMat(pool, x + o.x, d + o.y);
                        if (ok) { at = new Vector2(x, d); return true; }
                    }
            at = default;
            return false;
        }

        internal bool OnMat(Pool pool, float x, float depth)
        {
            float u = U(x);
            foreach (var m in pool.mats)
                if (Mathf.Abs(u - m.x) <= m.z + .1f && Mathf.Abs(depth - m.y) <= m.w + .12f) return true;
            return false;
        }

        /// The stage of pool `i` now: 0 calm, 1 the eel glowing, 2 the water live.
        internal int Stage(int i)
        {
            if (room.Solved) return 0;
            float t = Mathf.Repeat(clock + pools[i].phase, Cycle);
            return t < Calm ? 0 : t < Calm + Warn ? 1 : 2;
        }

        /// Seconds until pool `i` is live next (0 while it is).
        internal float UntilLive(int i)
        {
            if (room.Solved) return float.PositiveInfinity;
            float t = Mathf.Repeat(clock + pools[i].phase, Cycle);
            return t >= Calm + Warn ? 0f : Calm + Warn - t;
        }

        // ---------------------------------------------------------------- the judge
        protected override void JudgeTick(float dt) { if (!room.Solved) clock += dt; }

        protected override void Judge(PlayerController p, float dt)
        {
            if (p.Body.height > .25f) return;   // a jump clears the water
            for (int i = 0; i < pools.Length; i++)
            {
                var pool = pools[i];
                if (Stage(i) != 2 || !Wet(pool, p.X, p.Depth) || OnMat(pool, p.X, p.Depth)) continue;
                if (Hurt(p, ChestTraps.Hit)) Knock(p, 0f, 0f, HopUp * .8f);   // the jolt: a little jump on the spot
            }
        }

        internal override void Write(ChestRoom.Note n) => n.clock = clock;
        internal override void Read(ChestRoom.Note n) => clock = n.clock;

        // ---------------------------------------------------------------- every machine
        protected override void Show(float dt)
        {
            if (!ChestRoom.Judges && !room.Solved) clock += dt;
            float now = Time.time;
            for (int i = 0; i < pools.Length; i++)
            {
                var pool = pools[i];
                int stage = Stage(i);
                // the eel swims a slow figure of eight in its pool, its back never past the water's far edge
                float mid = (pool.u0 + pool.u1) / 2f, reach = (pool.u1 - pool.u0) * .3f, ph = i * 2.1f;
                float u = mid + reach * Mathf.Sin(now * .45f + ph), d = 2.5f + 1.4f * Mathf.Sin(now * .9f + ph);
                float du = Mathf.Cos(now * .45f + ph);
                if (pool.eel)
                {
                    pool.eel.transform.position = new Vector3(X(u), DepthBody.ScreenY(d) - .25f * DepthBody.Scale(d), 0f);
                    pool.eel.flipX = Dir * du > 0f;   // the picture looks left
                    if (stage != pool.was) RoomArt.Show(pool.eel, stage == 0 ? "room-trap-eel" : "room-trap-eel-charged", 3f);
                    pool.eel.color = stage == 1 ? Color.Lerp(Color.white, new Color(.75f, 1f, 1f), .5f + .5f * Mathf.Sin(now * 30f)) : Color.white;
                }
                if (pool.water) pool.water.color = stage == 2 ? Color.Lerp(Color.white, new Color(.8f, 1.2f, 1.25f), .5f + .5f * Mathf.Sin(now * 40f)) : Color.white;
                if (stage != pool.was)
                {
                    var at = new Vector3(X(u), DepthBody.ScreenY(d) + .3f, 0f);
                    if (stage == 1) FxClip.Play("charge-thunder", at, RoomArt.Order(d) + 6, width: 2.2f, tint: new Color(.55f, 1f, 1f));
                    else if (stage == 2 && pool.was >= 0)
                    {
                        GameAudio.Play(GameAudio.Cue.StatusShock);
                        // sparks over the water, where the puddle is
                        for (int k = 0; k < 6; k++)
                        {
                            float su = Mathf.Lerp(pool.u0 + 1f, pool.u1 - 1f, (k + .5f) / 6f), sd = .8f + ((k * 7 + i * 3) % 5) * 1.1f;
                            if (!Wet(pool, X(su), sd)) continue;
                            FxClip.Play("hit-shock", new Vector3(X(su), DepthBody.ScreenY(sd) + .2f, 0f), RoomArt.Order(sd) + 6, width: 1.1f);
                        }
                    }
                    pool.was = stage;
                }
            }
        }
    }
}
