using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ScholayGame
{
    /// What 打铁花 looks like besides its damage sparks (after the 0.2.0 playtest): real 打铁花 is molten iron struck into
    /// the air, bursting into a wide shower of white-hot streaks that shoot out, are slowed by the air and rain down,
    /// some bursting again on the way, lighting everything up and shattering when they hit the floor, to a sharp crack
    /// and a crackle. One swing here is that:
    /// - a crack (GameAudio IronCrack), a flash of light and a flare at the bat;
    /// - Looks (Looks / ChargedLooks) sparks that hit nothing, wider and higher than the damage fan; about a third burst
    ///   again into three (each a crackle), and about half of those that reach the floor bounce once, throwing shards;
    /// - the damage sparks (RhinoBatSpark, host only) drawn the same way, white-hot and thicker.
    /// Co-op: nothing here is tracked sprite by sprite. The host sends one world.ironfan message per swing (the fan's
    /// seed and where it left the bat) and the guest replays it: the same looks sparks and a copy of each damage spark
    /// flying the same curve (RhinoBatSpark.Plan / Advance). A damage spark that hits an enemy on the host sends
    /// world.ironspark, at most one per damage spark, and the guest's copy stops there. So a swing costs a guest one
    /// message plus one per hit, however many sparks it shows.
    internal sealed class RhinoIronShower : MonoBehaviour
    {
        public const int Looks = 90, ChargedLooks = 45, JetLooks = 22, GatlingLooks = 8, ChainLooksCount = 34;
        const float SplitChance = .33f, BounceChance = .5f;
        static readonly Color Spark = new(1f, .66f, .29f);

        /// One swing, as sent to co-op guests.
        [Serializable] internal struct Fan
        {
            public int epoch, seed, swing, n, order;
            public float x, feet, batY, depth, h, facing, power, lift, airAngle;
            /// Batted from up on the 扑翼机 or the 公交车's deck (RhinoBatSpark.FromAbove): 1 at an enemy `ahead` of the bat whose
            /// middle is `middle` over the floor, 2 at nobody, level; 0 from anywhere else. Until overTo its sparks are drawn over
            /// the machine (order `over`): they fly out past its near side, not through it.
            public int aimed, over;
            public float ahead, middle, overTo;
            /// Batted from a friend's back (12-25): how far the bat's head is from (x, batY), ahead and up. Only what is seen starts
            /// there; the sparks that hurt fly from (x, h) as ever, and their pictures join them within JoinTime.
            public float tipX, tipY;
        }
        const float JoinTime = .22f;
        /// Where a damage spark of `fan` is seen, `age` seconds after it left the bat.
        internal static Vector3 Seen(in Fan fan, float x, float depth, float h, float age) =>
            Floor.Point(x, depth, h) + new Vector3(fan.tipX, fan.tipY) * Mathf.Clamp01(1f - age / JoinTime);

        [Serializable] sealed class Strike
        {
            public int epoch, seed, index;
            public float x, depth, h;
        }

        enum Kind { Look, Copy, Shard }

        sealed class Particle
        {
            public Kind kind;
            public SpriteRenderer sr;
            public float x, depth, h, vx, vh, vdepth, sideways, drag, life, age, split = -1f;
            public int index, bounces;
            public bool embers, charged;
            public float landX, landDepth;
            public Vector3 shown;
        }

        /// For tests: swings a co-op guest has replayed, the damage sparks its copies still show and all it made, and
        /// on the host the hits it sent (world.ironspark).
        internal static int Replayed, Copies, CopiesMade, Strikes;
        internal static int LiveShowers => Live.Count;

        static readonly Dictionary<int, RhinoIronShower> Live = new();
        static readonly Stack<SpriteRenderer> Pool = new();
        static Transform poolRoot;

        readonly List<Particle> particles = new();
        /// Pops still to go off (a charged swing's landed sparks), by this shower's own clock.
        readonly List<(float at, float x, float depth, float h)> crackle = new();
        /// For tests: where each charged spark came down on this machine.
        internal static readonly Dictionary<(int seed, int index), Vector2> Band = new();
        System.Random rng;
        Fan fan;
        bool host;
        float alive;

        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        /// Shows one swing's shower. On the host the damage sparks are the RhinoBatSpark objects; on a guest
        /// (host false) copies of them fly here too.
        internal static void Play(Fan fan, bool host)
        {
            var go = new GameObject("iron-shower");
            var shower = go.AddComponent<RhinoIronShower>();
            shower.fan = fan;
            shower.host = host;
            shower.rng = new System.Random(fan.seed ^ 0x2545F491);
            Live[fan.seed] = shower;
            shower.Begin();
        }

        /// Sends the swing to the co-op guests (host only).
        internal static void Share(Fan fan)
        {
            if (!LanWorld.HostWorld) return;
            fan.epoch = LanSession.RoomEpoch;
            LanSession.Broadcast("world.ironfan", JsonUtility.ToJson(fan));
        }

        /// A damage spark hit an enemy on the host: the guests' copy stops there.
        internal static void Struck(int seed, int index, float x, float depth, float h)
        {
            if (!LanWorld.HostWorld) return;
            Strikes++;
            LanSession.Broadcast("world.ironspark", JsonUtility.ToJson(new Strike
                { epoch = LanSession.RoomEpoch, seed = seed, index = index, x = x, depth = depth, h = h }));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            LanSession.Message -= Receive;
            LanSession.Message += Receive;
            Replayed = Copies = CopiesMade = Strikes = 0;
        }

        static void Receive(int seat, string kind, string json)
        {
            if (LanSession.IsHost || seat != 0 || !LanWorld.Current || !LanWorld.Ready) return;
            if (kind == "world.ironfan")
            {
                var f = JsonUtility.FromJson<Fan>(json);
                if (f.epoch != LanSession.RoomEpoch || f.n <= 0 || f.n > 64) return;
                Play(f, false);
                Replayed++;
            }
            else if (kind == "world.ironspark")
            {
                var s = JsonUtility.FromJson<Strike>(json);
                if (s.epoch != LanSession.RoomEpoch) return;
                if (Live.TryGetValue(s.seed, out var shower) && shower && shower.EndCopy(s.index) &&
                    (BatSwing)shower.fan.swing == BatSwing.Gatling) Ember(s.x, s.depth);   // the ember at the enemy's feet, as on the host
            }
        }

        void Begin()
        {
            var swing = (BatSwing)fan.swing;
            bool charged = swing == BatSwing.Charged;
            var bat = new Vector3(fan.x + fan.tipX, fan.batY + fan.tipY, 0f);
            // the bat meets the ball: a crack, a flare and a flash that lights the room. The Ua moves fire many times a
            // second, so theirs are smaller (the 铁花加特林's smallest); 火流星 has no bat, only the chain's hub.
            float flare = charged ? 1.5f : swing == BatSwing.Gatling ? .7f : swing == BatSwing.Jet ? .9f : 1.15f;
            if (swing != BatSwing.Chain) FxClip.Play("shot-fizzle", bat, fan.order, width: flare, tint: Spark, seconds: .2f);
            float glow = swing switch { BatSwing.Charged => 4.5f, BatSwing.Gatling => 2.2f, BatSwing.Jet or BatSwing.Chain => 2.8f, _ => 3.5f };
            SkillFx.Flash(bat, Spark, glow, charged ? 1.3f : swing == BatSwing.Gatling ? .6f : 1f, .3f, peakAt: .1f);
            if (charged) GameAudio.At(GameAudio.Cue.BatHeavy, fan.x, Mathf.Lerp(1.05f, .92f, fan.power - 1f));   // 主创 12-22: one dull, heavy, loud blow
            else GameAudio.At(GameAudio.Cue.IronCrack, fan.x, swing == BatSwing.Gatling ? 1.2f : swing == BatSwing.Jet ? 1.1f : 1f,
                louder: swing == BatSwing.Gatling ? .6f : 1f);

            if (!host)
            {   // the damage sparks, flying the host's curves
                var plan = RhinoBatSpark.Plan(fan);
                int bounces = RhinoBatSpark.ShapeOf((BatSwing)fan.swing, fan.airAngle).bounces;
                for (int i = 0; i < plan.Length; i++)
                    Add(new Particle { kind = Kind.Copy, index = i, x = fan.x + plan[i].ox, depth = fan.depth, h = fan.h + plan[i].oh, vx = plan[i].vx,
                        vh = plan[i].vh, sideways = plan[i].sideways, drag = RhinoBatSpark.Drag, life = RhinoBatSpark.MaxLife,
                        bounces = bounces, embers = plan[i].embers, charged = charged,
                        landX = plan[i].landX, landDepth = plan[i].landDepth }, true);
                Copies += plan.Length;
                CopiesMade += plan.Length;
            }

            if (swing == BatSwing.Chain) { ChainLooks(); return; }
            // the shower around them: wider and higher than the fan, around where the swing aims (the Ua moves' narrower
            // and thinner: many shots a second)
            var shape = RhinoBatSpark.ShapeOf(swing, fan.airAngle);
            float aim = (shape.pitchMin + shape.pitchMax) * .5f + (swing is BatSwing.Jet or BatSwing.Gatling ? 0f : 12f);
            float cone = swing switch { BatSwing.Jet => 9f, BatSwing.Gatling => 28f, _ => 42f };
            if (fan.aimed > 0) { aim = RhinoBatSpark.AimOf(fan); cone = 20f; }   // where the sparks that hurt go
            int looks = charged ? ChargedLooks : swing == BatSwing.Jet ? JetLooks : swing == BatSwing.Gatling ? GatlingLooks : Looks;
            for (int i = 0; i < looks; i++)
            {
                float pitch = (aim + R(-cone, cone)) * Mathf.Deg2Rad;
                float speed = (swing == BatSwing.Jet ? R(12f, 22f) : R(7f, 21f)) * (charged ? 1.15f : 1f);
                Add(new Particle { kind = Kind.Look, x = fan.x + fan.tipX, depth = fan.depth, h = Mathf.Max(.05f, fan.h + fan.tipY),
                    vx = fan.facing * speed * Mathf.Cos(pitch), vh = speed * Mathf.Sin(pitch), vdepth = R(-1.8f, 1.8f),
                    drag = R(2.2f, 3.4f), life = R(.6f, 1.5f),
                    split = rng.NextDouble() < SplitChance ? R(.16f, .42f) : -1f,
                    bounces = rng.NextDouble() < BounceChance ? 1 : 0 }, false);
            }
        }

        /// 火流星's look: the chain's turn drawn as sparks flung off it all the way round its circle, each along it (the
        /// top running forward), a ring of light that faces the camera while they fly apart.
        void ChainLooks()
        {
            for (int i = 0; i < ChainLooksCount; i++)
            {
                float a = (i + R(0f, 1f)) / ChainLooksCount * Mathf.PI * 2f;
                float ox = fan.facing * RhinoBatSpark.ChainRadius * Mathf.Cos(a), oh = RhinoBatSpark.ChainRadius * Mathf.Sin(a);
                float speed = R(4f, 11f);
                Add(new Particle { kind = Kind.Look, x = fan.x + ox, depth = fan.depth, h = Mathf.Max(.05f, fan.h + oh),
                    vx = fan.facing * Mathf.Sin(a) * speed, vh = -Mathf.Cos(a) * speed, vdepth = R(-1.2f, 1.2f),
                    drag = R(2.4f, 3.6f), life = R(.45f, 1.1f),
                    split = rng.NextDouble() < SplitChance * .5f ? R(.16f, .4f) : -1f,
                    bounces = rng.NextDouble() < BounceChance ? 1 : 0 }, false);
            }
        }

        void Add(Particle p, bool hot)
        {
            p.sr = Rent(hot, p.vx, p.vh);
            p.shown = At(p);
            particles.Add(p);
            Draw(p, 0f);
        }

        /// Stops the copy of damage spark `index`, unless it has already come down.
        bool EndCopy(int index)
        {
            foreach (var p in particles)
                if (p.kind == Kind.Copy && p.index == index && p.life > 0f) { p.life = 0f; Copies--; return true; }
            return false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            alive += dt;
            for (int i = crackle.Count - 1; i >= 0; i--)
                if (crackle[i].at <= alive) { var c = crackle[i]; crackle.RemoveAt(i); PopFx(c.x, c.depth, c.h, 1f); }
            int count = particles.Count;
            for (int i = 0; i < count; i++)
            {
                var p = particles[i];
                if (p.life <= 0f) continue;
                p.age += dt; p.life -= dt;
                float h0 = p.h, x0 = p.x, d0 = p.depth;
                RhinoBatSpark.Advance(ref p.x, ref p.h, ref p.vx, ref p.vh, dt, p.drag);
                p.depth = Mathf.Clamp(p.depth + p.vdepth * dt + p.sideways * Mathf.Abs(p.x - x0), DepthBody.MinDepth - .2f,
                    DepthBody.MaxDepth + .2f);
                if (p.kind != Kind.Copy) p.vdepth *= Mathf.Exp(-p.drag * dt);
                if (p.split > 0f && p.age >= p.split)
                {   // bursts again into three, with a crackle
                    p.split = -1f; p.life = 0f;
                    GameAudio.At(GameAudio.Cue.IronCrackle, p.x, R(.9f, 1.3f));
                    for (int k = 0; k < 3; k++)
                    {
                        float a = R(0f, Mathf.PI * 2f), v = R(2.5f, 5.5f);
                        float cvx = p.vx * .4f + Mathf.Cos(a) * v, cvh = p.vh * .4f + Mathf.Sin(a) * v;
                        particles.Add(new Particle { kind = Kind.Look, x = p.x, depth = p.depth, h = p.h, vx = cvx, vh = cvh,
                            vdepth = p.vdepth * .5f, drag = 2.6f, life = R(.3f, .65f), sr = Rent(false, cvx, cvh),
                            shown = Floor.Point(p.x, p.depth, p.h) });
                    }
                    continue;
                }
                if (p.h <= 0f && p.vh < 0f)
                {
                    float f = h0 / Mathf.Max(.0001f, h0 - p.h);
                    p.x = Mathf.Lerp(x0, p.x, f); p.depth = Mathf.Lerp(d0, p.depth, f); p.h = 0f;
                    if (p.kind == Kind.Copy)
                    {
                        if (p.bounces-- > 0) { p.vh = -p.vh * .45f; p.vx *= .75f; p.h = .01f; }   // as RhinoBatSpark skips
                        else
                        {
                            p.life = 0f; Copies--;
                            if (p.charged) Crackle(fan.seed, p.index, p.landX, p.landDepth); else Landed(fan.seed, p.x, p.depth, p.vx, p.embers);
                        }
                    }
                    else if (p.bounces-- > 0)
                    {   // bounces once, shattering into shards
                        p.vh = -p.vh * .35f; p.vx *= .5f; p.h = .01f;
                        Shards(p.x, p.depth, p.vx, 2);
                    }
                    else p.life = 0f;
                    if (p.life <= 0f) continue;
                }
                if (p.kind == Kind.Copy && p.life <= 0f) Copies--;
            }
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var p = particles[i];
                if (p.life > 0f) { Draw(p, dt); continue; }
                Return(p.sr);
                particles.RemoveAt(i);
            }
            // stays while the host's damage sparks can still land and shatter here (Landed)
            if (particles.Count == 0 && crackle.Count == 0 && alive > RhinoBatSpark.MaxLife) Destroy(gameObject);
        }

        void Shards(float x, float depth, float vx, int n)
        {
            for (int k = 0; k < n; k++)
            {
                float svx = vx * .3f + R(-2.5f, 2.5f), svh = R(1.2f, 3f);
                particles.Add(new Particle { kind = Kind.Shard, x = x, depth = depth, h = .02f, vx = svx, vh = svh,
                    vdepth = R(-.6f, .6f), drag = 1.5f, life = R(.18f, .36f), sr = Rent(false, svx, svh),
                    shown = Floor.Point(x, depth, .02f) });
            }
        }

        Vector3 At(Particle p) => p.kind == Kind.Copy ? Seen(fan, p.x, p.depth, p.h, p.age) : Floor.Point(p.x, p.depth, p.h);

        void Draw(Particle p, float dt)
        {
            var at = At(p);
            float heat = p.kind == Kind.Copy ? 1f - p.life / RhinoBatSpark.MaxLife : p.age / Mathf.Max(.01f, p.age + p.life);
            Draw(p.sr, at, at - p.shown, dt, heat, p.kind == Kind.Copy, p.kind == Kind.Shard ? .5f : 1f);
            p.sr.sortingOrder = RhinoBatSpark.OrderOf(fan, p.x, p.depth);
            p.shown = at;
        }

        void OnDestroy()
        {
            foreach (var p in particles)
            {
                if (p.kind == Kind.Copy && p.life > 0f) Copies--;
                Return(p.sr);
            }
            particles.Clear();
            if (Live.TryGetValue(fan.seed, out var s) && s == this) Live.Remove(fan.seed);
        }

        // ---- drawing, shared with RhinoBatSpark

        /// A streak renderer on `go` (the damage sparks own theirs), additive, white for the code to colour.
        internal static SpriteRenderer Streak(GameObject go, bool hot)
        {
            var sr = go.AddComponent<SpriteRenderer>();
            Dress(sr, hot);
            return sr;
        }

        static Material plain;
        static Vector2 cometSize;

        /// The damage sparks glow (added as light); the shower is painted, so its orange holds on a bright floor where
        /// a hundred streaks of added light would burn to white.
        static void Dress(SpriteRenderer sr, bool hot)
        {
            var clip = FxClip.Get("iron-comet");
            sr.sprite = clip != null ? clip.frames[0] : SpriteFactory.Get(SpriteFactory.Kind.Circle);
            if (!plain) plain = sr.sharedMaterial;   // a fresh renderer's default sprite material
            sr.sharedMaterial = hot && FxClip.Additive ? FxClip.Additive : plain;
            sr.color = hot ? Color.white : Spark;
        }

        /// Lays a streak from where the spark was last frame to where it is (`moved` in world units over dt): its bright
        /// head at the spark, as long as the way it covers in about 1/20 s, cooling from white-hot through orange to
        /// dull red as `heat` runs from 0 to 1. Hot (damage) sparks are thicker and stay brighter.
        internal static void Draw(SpriteRenderer sr, Vector3 at, Vector3 moved, float dt, float heat, bool hot, float scale = 1f)
        {
            if (!sr) return;
            if (cometSize.x <= 0f) cometSize = FxClip.Size("iron-comet");
            var size = cometSize.x > 0f ? cometSize : new Vector2(1.28f, .48f);
            float speed = dt > 0f ? moved.magnitude / dt : 0f;
            float length = Mathf.Clamp(speed * .05f, .14f, hot ? 1.1f : .85f) * scale;
            float thick = (hot ? .13f : .12f) * scale;
            var t = sr.transform;
            if (moved.sqrMagnitude > 1e-8f) t.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(moved.y, moved.x) * Mathf.Rad2Deg);
            t.localScale = new Vector3(length / size.x, thick / size.y, 1f);
            t.position = at - t.right * (length * .4f);   // the head (right end of the comet) sits on the spark
            heat = Mathf.Clamp01(heat);
            // the hot ones hurt, so they stand out of the painted shower: added as light by SkillFxAdditive (x1.6), an orange-red
            // whose core alone goes past white, fading to a third as they fall
            Color c = hot
                ? Color.Lerp(new Color(1f, .62f, .24f), new Color(1f, .34f, .08f), Mathf.Clamp01(heat * 2f)) * Mathf.Lerp(1f, .6f, heat)
                : heat < .35f ? Color.Lerp(new Color(1f, .9f, .55f), new Color(1f, .55f, .12f), heat / .35f)
                : Color.Lerp(new Color(1f, .55f, .12f), new Color(.75f, .16f, .04f), (heat - .35f) / .65f);
            c.a = hot ? 1f : Mathf.Clamp01((1f - heat) * 2.2f);
            sr.color = c;
        }

        /// A pooled streak, already pointing along (vx, vh) so its first frame is not drawn flat.
        static SpriteRenderer Rent(bool hot, float vx, float vh)
        {
            SpriteRenderer sr = null;
            while (Pool.Count > 0 && !sr) sr = Pool.Pop();
            if (!sr)
            {
                if (!poolRoot)
                {   // kept across rooms: the showers hand their renderers back when a room unloads
                    poolRoot = new GameObject("iron-shower pool").transform;
                    DontDestroyOnLoad(poolRoot.gameObject);
                }
                sr = new GameObject("iron-shower spark").AddComponent<SpriteRenderer>();
                sr.transform.SetParent(poolRoot, false);
            }
            Dress(sr, hot);
            sr.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(vh, vx) * Mathf.Rad2Deg);
            sr.enabled = true;
            return sr;
        }

        static void Return(SpriteRenderer sr)
        {
            if (!sr) return;
            sr.enabled = false;
            Pool.Push(sr);
        }

        // ---- landings, played on each side from its own sparks

        /// For tests: embers of the Ua moves drawn on this machine.
        internal static int EmbersDrawn;

        /// The look of one ember on the floor.
        internal static void Ember(float x, float depth)
        {
            EmbersDrawn++;
            FxClip.Play("rising-embers", Floor.Point(x, depth), Floor.Order(depth) + 2, width: .7f, seconds: .5f, fade: .1f);
        }

        /// A damage spark (or its guest copy) of the swing `seed` comes down: it shatters into shards, and one in four
        /// pops (主创 12-22: nothing burns on the floor); the Ua moves' leave embers.
        internal static void Landed(int seed, float x, float depth, float vx, bool embers)
        {
            bool live = Live.TryGetValue(seed, out var shower) && shower;
            if (embers && live && (BatSwing)shower.fan.swing < BatSwing.Chain) shower.PopFx(x, depth, .12f, .6f);
            else if (embers) Ember(x, depth);
            if (live) shower.Shards(x, depth, vx, 3);
        }

        /// A charged spark (or its guest copy) comes down: its pops go off here one after another (RhinoBatSpark.Pops).
        internal static void Crackle(int seed, int index, float x, float depth)
        {
            if (Band.Count > 400) Band.Clear();
            Band[(seed, index)] = new Vector2(x, depth);
            if (!Live.TryGetValue(seed, out var shower) || !shower) return;
            foreach (var pop in RhinoBatSpark.Pops(seed, index))
                shower.crackle.Add((shower.alive + pop.at, x + pop.x, depth + pop.depth, pop.h));
        }

        /// One small pop: a spark star, a handful of streaks shot out all round it, a crack. No light, nothing left behind.
        void PopFx(float x, float depth, float h, float size)
        {
            FxClip.Play("shot-fizzle", Floor.Point(x, depth, h), Floor.Order(depth) + 4, width: R(.85f, 1.15f) * size, angle: R(0f, 90f),
                tint: Color.Lerp(Spark, Color.white, R(.3f, .8f)), seconds: .24f, first: 1);
            GameAudio.At(GameAudio.Cue.IronCrackle, x, R(.85f, 1.25f), louder: 2.2f * size);
            int rays = size < 1f ? 4 : 7;
            float turn = R(0f, Mathf.PI * 2f);
            for (int k = 0; k < rays; k++)
            {
                float a = turn + (k + R(-.3f, .3f)) / rays * Mathf.PI * 2f, v = R(3f, 5f) * size;
                float vx = Mathf.Cos(a) * v, vh = Mathf.Sin(a) * v;
                particles.Add(new Particle { kind = Kind.Shard, x = x, depth = depth, h = h, vx = vx, vh = vh, drag = 5f,
                    life = R(.16f, .28f), sr = Rent(false, vx, vh), shown = Floor.Point(x, depth, h) });
            }
        }
    }
}
