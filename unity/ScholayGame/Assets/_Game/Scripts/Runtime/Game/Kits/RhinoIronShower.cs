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
        public const int Looks = 90, ChargedLooks = 45;
        const float SplitChance = .33f, BounceChance = .5f;
        static readonly Color Spark = new(1f, .66f, .29f);

        /// One swing, as sent to co-op guests.
        [Serializable] internal struct Fan
        {
            public int epoch, seed, swing, n, order;
            public float x, batY, depth, h, facing, power, lift, airAngle;
        }

        [Serializable] sealed class Strike
        {
            public int epoch, seed, index;
            public float x, depth, h;
            public bool burst;
        }

        enum Kind { Look, Copy, Shard }

        sealed class Particle
        {
            public Kind kind;
            public SpriteRenderer sr;
            public float x, depth, h, vx, vh, vdepth, sideways, drag, life, age, split = -1f;
            public int index, bounces;
            public bool embers, burst;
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
        internal static void Struck(int seed, int index, float x, float depth, float h, bool burst)
        {
            if (!LanWorld.HostWorld) return;
            Strikes++;
            LanSession.Broadcast("world.ironspark", JsonUtility.ToJson(new Strike
                { epoch = LanSession.RoomEpoch, seed = seed, index = index, x = x, depth = depth, h = h, burst = burst }));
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
                // the burst shows once: here, unless the copy already came down (and burst) by itself
                bool live = Live.TryGetValue(s.seed, out var shower) && shower;
                if (s.burst && (!live || shower.EndCopy(s.index))) BurstFx(s.x, s.depth);
                else if (live) shower.EndCopy(s.index);
            }
        }

        void Begin()
        {
            bool charged = fan.swing == (int)BatSwing.Charged;
            var bat = new Vector3(fan.x, fan.batY, 0f);
            // the bat meets the ball: a crack, a flare and a flash that lights the room
            FxClip.Play("shot-fizzle", bat, fan.order, width: charged ? 1.5f : 1.15f, tint: Spark, seconds: .2f);
            SkillFx.Flash(bat, Spark, charged ? 4.5f : 3.5f, charged ? 1.3f : 1f, .3f, peakAt: .1f);
            GameAudio.At(GameAudio.Cue.IronCrack, fan.x, charged ? .85f : 1f);

            if (!host)
            {   // the damage sparks, flying the host's curves
                var plan = RhinoBatSpark.Plan(fan);
                int bounces = RhinoBatSpark.ShapeOf((BatSwing)fan.swing, fan.airAngle).bounces;
                for (int i = 0; i < plan.Length; i++)
                    Add(new Particle { kind = Kind.Copy, index = i, x = fan.x, depth = fan.depth, h = fan.h, vx = plan[i].vx,
                        vh = plan[i].vh, sideways = plan[i].sideways, drag = RhinoBatSpark.Drag, life = RhinoBatSpark.MaxLife,
                        bounces = bounces, embers = plan[i].embers, burst = charged }, true);
                Copies += plan.Length;
                CopiesMade += plan.Length;
            }

            // the shower around them: wider and higher than the fan, around where the swing aims
            var shape = RhinoBatSpark.ShapeOf((BatSwing)fan.swing, fan.airAngle);
            float aim = (shape.pitchMin + shape.pitchMax) * .5f + 12f;
            int looks = charged ? ChargedLooks : Looks;
            for (int i = 0; i < looks; i++)
            {
                float pitch = (aim + R(-42f, 42f)) * Mathf.Deg2Rad;
                float speed = R(7f, 21f) * (charged ? 1.15f : 1f);
                Add(new Particle { kind = Kind.Look, x = fan.x, depth = fan.depth, h = fan.h,
                    vx = fan.facing * speed * Mathf.Cos(pitch), vh = speed * Mathf.Sin(pitch), vdepth = R(-1.8f, 1.8f),
                    drag = R(2.2f, 3.4f), life = R(.6f, 1.5f),
                    split = rng.NextDouble() < SplitChance ? R(.16f, .42f) : -1f,
                    bounces = rng.NextDouble() < BounceChance ? 1 : 0 }, false);
            }
        }

        void Add(Particle p, bool hot)
        {
            p.sr = Rent(hot, p.vx, p.vh);
            p.shown = Floor.Point(p.x, p.depth, p.h);
            particles.Add(p);
            Draw(p, 0f);
        }

        /// Stops the copy of damage spark `index`; false when it had already come down.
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
                    GameAudio.At(GameAudio.Cue.IronCrackle, p.x, R(1.4f, 2.1f));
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
                            if (p.burst) BurstFx(p.x, p.depth); else Landed(fan.seed, p.x, p.depth, p.vx, p.embers);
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
            if (particles.Count == 0 && alive > RhinoBatSpark.MaxLife) Destroy(gameObject);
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

        void Draw(Particle p, float dt)
        {
            var at = Floor.Point(p.x, p.depth, p.h);
            float heat = p.kind == Kind.Copy ? 1f - p.life / RhinoBatSpark.MaxLife : p.age / Mathf.Max(.01f, p.age + p.life);
            Draw(p.sr, at, at - p.shown, dt, heat, p.kind == Kind.Copy, p.kind == Kind.Shard ? .5f : 1f);
            p.sr.sortingOrder = Floor.Order(p.depth) + 6;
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
            // the hot ones are added as light by SkillFxAdditive (x1.6), so they stay under white; the shower is painted
            Color c = hot
                ? Color.Lerp(new Color(1f, .78f, .42f), new Color(1f, .48f, .14f), heat) * .55f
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

        /// A damage spark (or its guest copy) of the swing `seed` comes down: it shatters into shards, and one in four
        /// leaves embers.
        internal static void Landed(int seed, float x, float depth, float vx, bool embers)
        {
            if (embers)
                FxClip.Play("rising-embers", Floor.Point(x, depth), Floor.Order(depth) + 2, width: .7f, seconds: .5f, fade: .1f);
            if (Live.TryGetValue(seed, out var shower) && shower) shower.Shards(x, depth, vx, 3);
        }

        /// Where a charged spark bursts.
        internal static void BurstFx(float x, float depth) =>
            FxClip.Play("lava-burst", Floor.Point(x, depth), Floor.Order(depth) + 4, width: 1.5f);
    }
}
