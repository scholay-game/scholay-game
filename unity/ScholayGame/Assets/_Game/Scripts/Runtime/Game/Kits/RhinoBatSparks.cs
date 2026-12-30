using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The swings of 打铁花 (0.2.0 M3), Rhino's J. Each one knocks a fan of iron sparks off a ball from the schoolbag.
    /// Chain, Jet and Gatling are the 乌斯塔 I (Ua) moves' sparks (12-21): 火流星's spinning chain, 火树银花's jet and the
    /// 铁花加特林's lobs. Their numbers are sent to co-op guests, so new kinds go at the end.
    internal enum BatSwing { Sweep, Rise, Smash, Air, Hop, Charged, Chain, Jet, Gatling }

    /// 打铁花: Rhino tosses a ball out of the schoolbag and hits it with the bat, and what flies off is a fan of iron
    /// sparks, one shell of a shotgun with unlimited ammo and no reload, held in check by the long swing (FireInterval).
    /// Buck's pellets fly flat and fast. These are lobbed upward and fall, so they hurt most at middle range and can drop
    /// behind the front row. The three ground swings take turns:
    /// - 平抡: low, flat and wide, for close targets.
    /// - 上挑: high and far.
    /// - 下砸: into the floor, so the sparks skip along it.
    /// In the air she swings forward and down. A charged swing (长按 J, one swing per ball she pulled out) lobs its sparks
    /// further, and each one crackles where it lands, like a small firework. A spark hits one enemy once. On the floor one in
    /// four of a plain swing's pops once (looks only). Hits run on the host.
    /// After the 0.2.0 playtest (主创: the sparks were soft and few, nothing like real 打铁花) every swing is a burst of
    /// molten iron: twice the sparks at half the damage each (the fan deals what it did), drawn as white-hot streaks that
    /// leave the bat fast and are slowed by the air (Drag), landing where the old lobs did, inside a shower of sparks that
    /// only look (RhinoIronShower). Co-op guests replay the whole fan from one message (RhinoIronShower.Share).
    /// Standing in the 老爷车 she bats from up in its cockpit and aims that much lower, so every swing still comes down
    /// where it does from the floor. From the 扑翼机 and the 公交车's deck, higher still, she bats down at the nearest enemy before
    /// her, and level when there is none (FromAbove).
    internal sealed class RhinoBatSpark : MonoBehaviour
    {
        public const int Sparks = 16, ChargedSparks = 12;
        // per spark: half of the 15-19 the 8-spark fan of 0.2.0 M3 had, so a fan deals what it did (二周目数值台账)
        public const int SparkMin = 7, SparkMax = 10;
        // the whole fan counts as much as the 8-spark fan did (.25 a spark), SYSTEMS.md rule 3
        const float ProcPerSpark = .125f;
        internal const float Gravity = 12f, Drag = 1.6f, MaxLife = 2.2f;

        /// 压炮 (the lead, 2026-12-11, after Shadow Fiend's raze; 12-22: a band of a fan, not one spot): a fan opens on the
        /// floor from her feet, and a charged swing's sparks fill one band of it, RazeBand deep at every distance. The longer
        /// J was held the further the band is, in a straight line: its near edge at RazeNear at the first lamp
        /// (RangedHoldThreshold), its far edge at RazeFar at full charge (RangedFullChargeTime). Tunable as rhino.raze.*.
        internal static float RazeNear = 0f, RazeFar = 9f, RazeBand = 3f;
        /// Half as wide as the fan is at her feet, and how much wider each step ahead makes it (across the depth lines).
        internal static float RazeFoot = .35f, RazeOpen = .16f;
        /// How far ahead of her feet the band of a charged swing of `power` begins.
        internal static float RazeStart(float power) =>
            Mathf.Lerp(RazeNear, Mathf.Max(RazeNear, RazeFar - RazeBand), Mathf.InverseLerp(PlayerController.ChargedPower(PlayerController.RangedHoldThreshold),
                PlayerController.ChargedPower(PlayerController.RangedFullChargeTime), power));
        internal static float RazeMiddle(float power) => RazeStart(power) + RazeBand * .5f;
        static float RazeHalf(float ahead) => RazeFoot + RazeOpen * ahead;
        /// What a spark of the band counts for: near her the fan is narrow and more of them reach one enemy, so each deals
        /// less, and an enemy in the middle of the band takes what it took from the old single spot at every charge.
        /// (Measured with do feelfilm v=3; it goes with how wide the fan is there.)
        internal static float RazeShare(float power, bool above = false) => Mathf.Clamp(RazeHalf(BandStart(power, above) + RazeBand * .5f) * 1.03f - .23f, .2f, 2f);
        static float BandStart(float power, bool above) => above ? Mathf.Max(BandFromAbove, RazeStart(power)) : RazeStart(power);
        const float Tolerance = .35f;

        /// 噼啪 (主创 12-22: no fire on the floor, a small crackle like fireworks): a charged spark goes off in three to five small
        /// pops round where it landed, one after another. All of them together hit an enemy once.
        internal const float PopRadius = .5f, PopDepth = .3f, PopFirst = .05f, PopLast = .35f;
        internal struct Pop { public float x, depth, h, at; }
        /// The pops of spark `index` of the swing `seed`, as offsets from where it landed: the same on every machine.
        internal static Pop[] Pops(int seed, int index)
        {
            var rng = new System.Random(unchecked(seed * 31 + index));
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var pops = new Pop[rng.Next(3, 6)];
            for (int k = 0; k < pops.Length; k++)
                pops[k] = new Pop { x = R(-.45f, .45f), depth = R(-.22f, .22f), h = R(.05f, .4f),
                    at = Mathf.Lerp(PopFirst, PopLast, (k + R(.1f, .9f)) / pops.Length) };
            return pops;
        }

        internal struct Shape { public float pitchMin, pitchMax, speedMin, speedMax, spread; public int bounces; }

        internal static Shape ShapeOf(BatSwing swing) => ShapeOf(swing, PlayerController.AirShotAngle);

        internal static Shape ShapeOf(BatSwing swing, float airShotAngle) => swing switch
        {
            BatSwing.Rise => new Shape { pitchMin = 30f, pitchMax = 42f, speedMin = 8f, speedMax = 9f, spread = .5f },
            BatSwing.Smash => new Shape { pitchMin = -24f, pitchMax = -8f, speedMin = 8.5f, speedMax = 10f, spread = .7f, bounces = 2 },
            // forward and down at the angle of every hero's air shot (a live tuning value)
            BatSwing.Air => new Shape { pitchMin = -airShotAngle - 8f, pitchMax = -airShotAngle + 8f,
                speedMin = 10f, speedMax = 11.5f, spread = .6f },
            BatSwing.Hop => new Shape { pitchMin = -4f, pitchMax = 12f, speedMin = 9.5f, speedMax = 11f, spread = .7f },
            BatSwing.Charged => new Shape { pitchMin = 24f, pitchMax = 36f, speedMin = 10f, speedMax = 11f, spread = .6f },
            // 火树银花: a narrow jet almost level, landing about 7 ahead (further and narrower than a swing's fan)
            BatSwing.Jet => new Shape { pitchMin = 3f, pitchMax = 9f, speedMin = 12.5f, speedMax = 13.5f, spread = .16f },
            // 铁花加特林's sparks each have their own stretch of floor (PlanBands); this is only what its looks shower aims round
            BatSwing.Gatling => new Shape { pitchMin = 4f, pitchMax = 54f, speedMin = 8.2f, speedMax = 10f, spread = 0f },
            // 火流星's sparks leave a circle (PlanChain); this is only what its looks shower aims round
            BatSwing.Chain => new Shape { pitchMin = 20f, pitchMax = 160f, speedMin = 5f, speedMax = 8f, spread = 0f },
            _ => new Shape { pitchMin = 4f, pitchMax = 16f, speedMin = 9f, speedMax = 11f, spread = .9f },
        };

        /// Sparks still flying (the autopilot waits for them).
        public static int Alive;

        /// The angle it left the bat at, in degrees (0 is straight ahead to the right), for tests.
        internal float LaunchAngle { get; private set; }
        /// For tests: how far it has flown along the floor (negative to the left).
        internal float Flight => x - startX;
        /// For tests: how many fans have left a bat, and the middle angle and x of the last one.
        internal static int Fans;
        /// For tests: 铁花加特林 sparks that came down on the floor, and ones whose life ran out in the air, and ones that hit an enemy.
        internal static int GatlingDown, GatlingFaded, GatlingStruck;
        internal static float LastFanAngle, LastFanX;

        PlayerController owner;
        float x, depth, h, vx, vh, sideways, life, facing, startX;
        AmmoRound round;
        int bounces, dmgMin, dmgMax, statusStacks, fanSeed, index;
        Vector3 shown;
        bool charged, embers, hitDummy, splash;
        RhinoIronShower.Fan fan;
        float landX, landDepth, landed = -1f;   // charged: where it comes down, and how long ago it did
        Pop[] pops;
        int popped;
        HashSet<Enemy> struck;   // charged: everyone it has hit
        BatSwing swing;
        /// The 铁花加特林's last shot: told when this spark is gone (RhinoRapidBuff's finish waits for them).
        internal System.Action Gone;
        DamageSource source;
        string move;   // whose move it is, from the moment it flew (PlayMoves)
        Element element;
        StatusDef status;
        float procCoef, power;
        ShotVolley volley;
        CampTrainingRange.Shell rangeShell;
        SpriteRenderer sr;
        Color? tint;

        /// One spark's flight off the bat, worked out the same on the host and on co-op guests (RhinoIronShower).
        /// sideways: how far it drifts across the depth lines per unit it flies along the floor.
        /// ox, oh: where along the floor (signed, world x) and how high above the fan's point it leaves (火流星: a point of
        /// the chain's circle); 0 for a bat.
        /// landX, landDepth: exactly where a charged one comes down, whatever the frame rate (host and guests alike).
        internal struct Launch { public float vx, vh, sideways, ox, oh, landX, landDepth; public bool embers; }

        /// The flights of a fan's damage sparks, from its seed. Lanes and pitches are each spread evenly over the fan, with
        /// a little jitter in each slot. The pitches are shuffled against the lanes, so the fan looks loose while its
        /// middle stays where the swing aims.
        internal static Launch[] Plan(RhinoIronShower.Fan fan)
        {
            var rng = new System.Random(fan.seed);
            if ((BatSwing)fan.swing == BatSwing.Chain) return PlanChain(fan, rng);
            if ((BatSwing)fan.swing == BatSwing.Charged) return PlanBand(fan, rng);
            if ((BatSwing)fan.swing == BatSwing.Gatling) return PlanBands(fan, rng);
            if (fan.aimed > 0) return PlanAimed(fan, rng);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var shape = ShapeOf((BatSwing)fan.swing, fan.airAngle);
            int n = fan.n;
            var pitches = new int[n];
            var plan = new Launch[n];
            for (int i = 0; i < n; i++) pitches[i] = i;
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); (pitches[i], pitches[j]) = (pitches[j], pitches[i]); }
            for (int i = 0; i < n; i++)
            {
                float u = (i + R(.15f, .85f)) / n;
                float pitch = Mathf.Lerp(shape.pitchMin, shape.pitchMax, (pitches[i] + R(.25f, .75f)) / n) * Mathf.Deg2Rad;
                float speed = R(shape.speedMin, shape.speedMax);
                float vx = fan.facing * speed * Mathf.Cos(pitch), vh = speed * Mathf.Sin(pitch);
                if (fan.lift > 0f)
                {   // aimed down by the cockpit's height over the time the same lob takes from the floor: it lands where
                    // and when that one would
                    float flight = (vh + Mathf.Sqrt(vh * vh + 2f * Gravity * (fan.h - fan.lift))) / Gravity;
                    vh -= fan.lift / flight;
                }
                // fast off the bat, then slowed by the air: as much faster as it takes to come down where the plain lob did
                float boost = Boost(vx, vh, fan.h);
                // the fan opens over the half second the plain lob took to get there: as wide at every distance as it was
                plan[i] = new Launch { vx = vx * boost, vh = vh * boost,
                    sideways = Mathf.Lerp(-shape.spread, shape.spread, u) / .5f / Mathf.Max(.5f, Mathf.Abs(vx)),
                    embers = i % 4 == 0 };
            }
            return plan;
        }

        // ---- from up on the 扑翼机 or the 公交车's deck (12-24)

        /// How steep the middle of a fan may go down, how much faster than the plain lob its sparks leave (the air slows them),
        /// the slowest they may be thrown to come down on somebody close by, and how far off an enemy may be.
        const float Steepest = 35f, AimedFaster = 1.35f, AimedSlowest = 2.5f, AimedReach = 9f, AimedLanes = .18f;
        /// A charged swing's band begins at least this far from her feet, so its sparks clear the machine under her.
        const float BandFromAbove = 2.2f;

        /// (vx, vh) of a spark that passes `dx` ahead and `dh` up (down when negative) from the bat, thrown at `speed` along the
        /// floor, or slower where that would be steeper than Steepest.
        static Vector2 Toward(float dx, float dh, float speed)
        {
            const float terminal = Gravity / Drag;
            speed = Mathf.Max(speed, dx * Drag * 1.35f);   // fast enough to get there at all through the air
            for (; ; speed *= .9f)
            {
                float t = -Mathf.Log(1f - Drag * dx / speed) / Drag;
                float up = (dh + terminal * t) / ((1f - Mathf.Exp(-Drag * t)) / Drag) - terminal;
                if (up >= -speed * Mathf.Tan(Steepest * Mathf.Deg2Rad)) return new Vector2(speed, up);
                if (speed * .9f < Mathf.Max(AimedSlowest, dx * Drag * 1.1f)) return new Vector2(speed, -speed * Mathf.Tan(Steepest * Mathf.Deg2Rad));
            }
        }

        static Vector2 AimedThrow(RhinoIronShower.Fan fan, float speed) =>
            fan.aimed == 1 ? Toward(fan.ahead, fan.middle - fan.h, speed) : new Vector2(speed, 0f);

        /// The angle such a fan's middle leaves the bat at, in degrees (negative is down).
        internal static float AimOf(RhinoIronShower.Fan fan)
        {
            var shape = ShapeOf((BatSwing)fan.swing, fan.airAngle);
            var v = AimedThrow(fan, (shape.speedMin + shape.speedMax) * .5f * AimedFaster);
            return Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        }

        /// Aboard every swing is one off his feet, whose own fan is a narrow one: the lanes here are those of a plain swing on the
        /// floor, as wide at every distance (12-24), so no more of them reach one enemy than down there.
        static Launch[] PlanAimed(RhinoIronShower.Fan fan, System.Random rng)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var shape = ShapeOf((BatSwing)fan.swing, fan.airAngle);
            int n = fan.n;
            var plan = new Launch[n];
            var pitches = new int[n];
            for (int i = 0; i < n; i++) pitches[i] = i;
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); (pitches[i], pitches[j]) = (pitches[j], pitches[i]); }
            float half = (shape.pitchMax - shape.pitchMin) * .5f;
            for (int i = 0; i < n; i++)
            {
                float u = (i + R(.15f, .85f)) / n, speed = R(shape.speedMin, shape.speedMax);
                Vector2 v = Quaternion.Euler(0f, 0f, Mathf.Lerp(-half, half, (pitches[i] + R(.25f, .75f)) / n)) * AimedThrow(fan, speed * AimedFaster);
                plan[i] = new Launch { vx = fan.facing * v.x, vh = v.y, embers = i % 4 == 0,
                    sideways = Mathf.Lerp(-AimedLanes, AimedLanes, u) };
            }
            return plan;
        }

        /// Aboard the 扑翼机 or on the 公交车's deck: at whom this fan goes, and what it is drawn over.
        static void FromAbove(PlayerController owner, ref RhinoIronShower.Fan fan)
        {
            if (!RhinoMachines.BatsFromAbove(owner, out fan.over, out fan.overTo)) return;
            fan.aimed = 2;
            float least = float.PositiveInfinity;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.Cage) continue;
                float dx = (e.X - fan.x) * fan.facing, dd = Mathf.Abs(e.Depth - fan.depth);
                if (dx < -e.halfWidth || dx > AimedReach) continue;
                float far = Mathf.Abs(dx) + dd * 1.6f;
                if (far >= least) continue;
                least = far; fan.aimed = 1;
                fan.ahead = Mathf.Max(.5f, dx);
                fan.middle = e.Height + e.bodyHeight * .5f;
            }
        }

        /// The drawing order of a spark of `fan`: with whoever stands there, and over the machine it was batted from.
        internal static int OrderOf(in RhinoIronShower.Fan fan, float x, float depth)
        {
            int order = Floor.Order(depth) + 6;
            return fan.aimed > 0 && (x - fan.overTo) * fan.facing < 0f ? Mathf.Max(order, fan.over) : order;
        }

        /// 压炮: the sparks of a charged swing, spread evenly over the band and across the fan. The nearer ones come down
        /// first, so the band crackles from her outward.
        static Launch[] PlanBand(RhinoIronShower.Fan fan, System.Random rng)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int n = fan.n;
            var plan = new Launch[n];
            var lanes = new int[n];
            for (int i = 0; i < n; i++) lanes[i] = i;
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); (lanes[i], lanes[j]) = (lanes[j], lanes[i]); }
            float start = BandStart(fan.power, fan.aimed > 0);
            for (int i = 0; i < n; i++)
            {
                float along = (i + R(.1f, .9f)) / n, ahead = start + RazeBand * along, half = RazeHalf(ahead);
                float across = Mathf.Lerp(-half, half, (lanes[i] + R(.1f, .9f)) / n);
                float landX = fan.feet + fan.facing * ahead;
                float landDepth = Mathf.Clamp(fan.depth + across, DepthBody.MinDepth, DepthBody.MaxDepth);
                float flight = .45f + .04f * start + .25f * along, want = landX - fan.x;
                float vx = want / flight, vh = Gravity * flight * .5f - fan.h / flight;
                float boost = Boost(vx, vh, fan.h);
                plan[i] = new Launch { vx = vx * boost, vh = vh * boost, landX = landX, landDepth = landDepth,
                    sideways = (landDepth - fan.depth) / Mathf.Max(.02f, Mathf.Abs(want)) };
            }
            return plan;
        }

        /// 铁花加特林 (主创 12-25, for now: 「暂时按建议」): its three sparks come down near, in the middle and far, one each, so nobody
        /// before her stands under all of them. Before that all three were thrown high and flew over whoever stood 2 to 5.5 off.
        /// near, far: where each comes down, from the bat; low, high: the angle it leaves at; wide: how far beside her line.
        /// The far one is as thin on one enemy as the old lobs were. From the cockpit they come down in the same places.
        static readonly (float near, float far, float low, float high, float wide)[] Bands =
            { (1.4f, 3.4f, 4f, 14f, .4f), (3.4f, 5.5f, 16f, 26f, .5f), (5.5f, 8.8f, 46f, 56f, .5f) };

        static Launch[] PlanBands(RhinoIronShower.Fan fan, System.Random rng)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int n = fan.n;
            var plan = new Launch[n];
            var order = new int[n];   // which spark goes where changes from shot to shot: so do the affixes they carry
            for (int i = 0; i < n; i++) order[i] = i;
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            for (int i = 0; i < n; i++)
            {
                var band = Bands[order[i] % Bands.Length];
                float land = R(band.near, band.far), up = Mathf.Tan(R(band.low, band.high) * Mathf.Deg2Rad);
                float vx = land * Mathf.Sqrt(Gravity / (2f * (fan.h + land * up))), vh = vx * up;   // the plain lob that comes down there
                float boost = Boost(vx, vh, fan.h);
                plan[i] = new Launch { vx = fan.facing * vx * boost, vh = vh * boost, sideways = R(-band.wide, band.wide) / land, embers = true };
            }
            return plan;
        }

        /// 火流星 (主创 12-21): the chain turns one full circle standing upright beside him, facing the camera like a 风火轮,
        /// its top running forward. The fan's point (x, h) is the circle's hub, ChainHub ahead of him. Each spark lets go
        /// somewhere round the front, top and back of the circle and flies off along it (forward and down at the front,
        /// forward over the top, up at the back, back and up low behind), thrown just hard enough that it comes down
        /// inside a wide flat ellipse round his feet, ChainReach along the floor and ChainDepth across it.
        internal const float ChainHub = .45f, ChainRadius = .8f, ChainHeight = 1.25f, ChainReach = 2.5f, ChainDepth = 1f;

        static Launch[] PlanChain(RhinoIronShower.Fan fan, System.Random rng)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int n = fan.n;
            var plan = new Launch[n];
            var lanes = new int[n];
            for (int i = 0; i < n; i++) lanes[i] = i;
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); (lanes[i], lanes[j]) = (lanes[j], lanes[i]); }
            float hub = ChainHub * fan.facing;   // the hub from his feet, along the floor
            for (int i = 0; i < n; i++)
            {
                // where it lets go: from the front (60°, high in front) over the top to low behind (240°), in his facing
                float a = Mathf.Lerp(60f, 240f, (i + R(.15f, .85f)) / n) * Mathf.Deg2Rad;
                float ox = fan.facing * ChainRadius * Mathf.Cos(a), oh = ChainRadius * Mathf.Sin(a);
                float h = Mathf.Max(.15f, fan.h + oh);
                // along the circle, the top running forward
                float dx = fan.facing * Mathf.Sin(a), dh = -Mathf.Cos(a);
                float speed = R(5f, 8f);
                float vx = dx * speed, vh = dh * speed;
                float land = hub + ox + Reach(vx, vh, h, 0f);   // from his feet
                if (Mathf.Abs(land) > ChainReach && Mathf.Abs(dx) > .05f)
                {   // too hard: slow it so it comes down near the ellipse's end on that side
                    float want = Mathf.Sign(land) * R(.75f, 1f) * ChainReach - hub - ox;
                    float lead = h + dh * want / dx;
                    if (want / dx > 0f && lead > .05f)
                    {
                        speed = Mathf.Sqrt(Gravity * want * want / (2f * dx * dx * lead));
                        vx = dx * speed; vh = dh * speed;
                        land = hub + ox + Reach(vx, vh, h, 0f);
                    }
                }
                float boost = Boost(vx, vh, h);
                float travel = Mathf.Abs(land - hub - ox);
                // across the depth lines: spread evenly, narrower toward the ellipse's ends
                float edge = Mathf.Clamp01(Mathf.Abs(land) / ChainReach);
                float across = Mathf.Lerp(-ChainDepth, ChainDepth, (lanes[i] + R(.2f, .8f)) / n) * Mathf.Sqrt(Mathf.Max(.2f, 1f - edge * edge));
                plan[i] = new Launch { vx = vx * boost, vh = vh * boost, ox = ox, oh = h - fan.h,
                    sideways = across / Mathf.Max(.35f, travel), embers = i % 3 == 0 };
            }
            return plan;
        }

        /// One step of a spark's flight through air (Drag) under gravity, exact for any step, so every frame rate (and a
        /// guest replaying it) flies the same curve.
        internal static void Advance(ref float x, ref float h, ref float vx, ref float vh, float dt, float drag = Drag)
        {
            float e = Mathf.Exp(-drag * dt), terminal = Gravity / drag, k = (1f - e) / drag;
            x += vx * k;
            h += (vh + terminal) * k - terminal * dt;
            vx *= e;
            vh = (vh + terminal) * e - terminal;
        }

        /// Where a spark launched at (vx, vh) from `h` comes down along the floor; through air when drag > 0.
        static float Reach(float vx, float vh, float h, float drag)
        {
            if (drag <= 0f) return vx * (vh + Mathf.Sqrt(vh * vh + 2f * Gravity * h)) / Gravity;
            // Advance's steps with its constants worked out once (the same arithmetic in the same order, so the same
            // result): the host and every guest run this 16 times for each of up to 16 sparks a swing
            const float dt = 1f / 120f;
            float e = Mathf.Exp(-drag * dt), terminal = Gravity / drag, k = (1f - e) / drag, fall = terminal * dt;
            float x = 0f;
            for (int i = 0; i < 400; i++)
            {
                float x0 = x, h0 = h;
                x += vx * k;
                h += (vh + terminal) * k - fall;
                vx *= e;
                vh = (vh + terminal) * e - terminal;
                if (h <= 0f) return Mathf.Lerp(x0, x, h0 / Mathf.Max(.0001f, h0 - h));
            }
            return x;
        }

        /// How much faster than the plain lob a spark leaves the bat so that, slowed by the air, it lands where that did.
        static float Boost(float vx, float vh, float h)
        {
            float want = Mathf.Abs(Reach(vx, vh, h, 0f));
            if (want < .05f) return 1f;
            float lo = 1f, hi = 4f;
            for (int i = 0; i < 16; i++)
            {
                float f = (lo + hi) * .5f;
                if (Mathf.Abs(Reach(vx * f, vh * f, h, Drag)) < want) lo = f; else hi = f;
            }
            return (lo + hi) * .5f;
        }

        const string ChargeCore = "rhino.ustadi.charge.core";

        /// One swing's sparks, leaving from `bat` (the bat head where it meets the ball), `height` above the floor.
        /// `power` above 1 is a charged swing's.
        internal static void Fan(PlayerController owner, Vector3 bat, float height, BatSwing swing, float power,
            BulletMod bullet, DamageSource source)
        {
            bool charged = swing == BatSwing.Charged;
            // 12-21: a charged swing is the 普攻蓄力 move's, so its damage grows with that move's level
            float share = charged ? RazeShare(power, RhinoMachines.BatsFromAbove(owner, out _, out _)) : 1f;
            float rank = charged ? share * RunSkillTuning.Power(owner.RunSkillLevel(ChargeCore)) : 1f;
            Volley(owner, bat, height, swing, power, bullet, source, charged ? ChargedSparks : Sparks, SparkMin, SparkMax, rank, ProcPerSpark * share, true);
        }

        /// What a Ua move's shot hands back: the sparks it threw (the 铁花加特林's last shot waits for them, RhinoRapidBuff).
        internal static readonly List<RhinoBatSpark> Thrown = new();

        /// `n` sparks of `swing` from `bat`, each dealing min-max times power times rank (a move's level power) to the
        /// one enemy it hits; proc: what each counts for on-hit effects. A bat swing's is Fan; the Ua moves call this.
        internal static void Volley(PlayerController owner, Vector3 bat, float height, BatSwing swing, float power,
            BulletMod bullet, DamageSource source, int n, int min, int max, float rank, float proc, bool aims = false)
        {
            Thrown.Clear();
            var volley = new ShotVolley(owner.Def, owner);
            // In the 老爷车 the bat is as much higher as the cockpit floor (seatLift). Left alone the lobs would carry two
            // or three units further than from the floor and the charged ones would land off the screen.
            float lift = Mathf.Min(owner.Body.seatLift, height - .1f);
            var fan = new RhinoIronShower.Fan
            {
                epoch = LanSession.RoomEpoch, seed = Random.Range(1, int.MaxValue), swing = (int)swing, n = n,
                x = bat.x, feet = owner.X, batY = bat.y, depth = owner.Depth, h = Mathf.Max(.1f, height), facing = owner.Facing,
                power = power, lift = Mathf.Max(0f, lift), airAngle = PlayerController.AirShotAngle,
                order = owner.Body.SortingOrder + 10,
            };
            if (aims) FromAbove(owner, ref fan);
            if (aims && owner.SaddleHand is { } tip) { fan.tipX = tip.x - bat.x; fan.tipY = tip.y - bat.y; }   // seen to leave the bat's head
            if (swing == BatSwing.Chain) fan.lift = 0f;   // the chain's circle is where it is, cockpit or not
            var plan = Plan(fan);
            // 3b: the sparks of a triggered swing carry the affixes by the ratio
            var mixed = bullet.mix?.Split(n);
            Vector2 aim = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                var spark = new GameObject("bat-spark").AddComponent<RhinoBatSpark>();
                spark.owner = owner;
                spark.facing = fan.facing;
                spark.fanSeed = fan.seed; spark.index = i; spark.fan = fan;
                spark.x = fan.x + plan[i].ox; spark.depth = fan.depth; spark.h = fan.h + plan[i].oh;
                spark.swing = swing;
                spark.splash = swing == BatSwing.Chain;
                spark.vx = plan[i].vx; spark.vh = plan[i].vh; spark.sideways = plan[i].sideways;
                spark.LaunchAngle = Mathf.Atan2(spark.vh, spark.vx) * Mathf.Rad2Deg;
                spark.startX = spark.x;
                aim += new Vector2(spark.vx, spark.vh).normalized;
                spark.bounces = ShapeOf(swing).bounces;
                spark.life = MaxLife;
                spark.power = power;
                spark.charged = swing == BatSwing.Charged;
                spark.landX = plan[i].landX; spark.landDepth = plan[i].landDepth;
                spark.embers = plan[i].embers;
                // a charged fan's sparks are worth little each: some round up and some down, so together they come out even
                float even = swing == BatSwing.Charged ? (i * 5 % n + .5f) / n : .5f;
                int Whole(float damage) => Mathf.FloorToInt(damage + even);
                spark.dmgMin = Whole(min * power * rank);
                spark.dmgMax = Whole(max * power * rank);
                spark.source = source;
                spark.move = swing == BatSwing.Charged ? ChargeCore : PlayMoves.Of(owner, source, 1f);
                spark.element = bullet.element;
                spark.status = bullet.status;
                spark.statusStacks = bullet.stacks;
                var round = mixed != null ? mixed[i] : bullet.round;
                if (round != null)
                {   // its element goes before the chamber's own; 爆炸 bursts on the hit; 穿透, 追踪, 反弹, 分裂 only colour a spark
                    foreach (var (affix, level) in round.parts)
                        if (AmmoAffixes.StatusOf(affix) is StatusDef st) { spark.element = AmmoAffixes.ElementOf(affix); spark.status = st; spark.statusStacks = level; break; }
                    spark.tint = round.Color;
                    spark.round = round;
                    spark.dmgMin = Whole(min * power * rank * round.Hit);
                    spark.dmgMax = Whole(max * power * rank * round.Hit);
                }
                spark.procCoef = proc;
                spark.volley = volley;
                spark.rangeShell = CampTrainingRange.TrackPellet(owner, owner.Def, volley);
                spark.Show();
                Alive++;
                Thrown.Add(spark);
            }
            // the burst around them (looks only), the crack and the flash, here and on every co-op guest
            RhinoIronShower.Play(fan, true);
            RhinoIronShower.Share(fan);
            Fans++;
            LastFanAngle = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
            LastFanX = bat.x;
        }

        void Show()
        {
            sr = RhinoIronShower.Streak(gameObject, true);
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(vh, vx) * Mathf.Rad2Deg);   // pointing along its flight
            shown = RhinoIronShower.Seen(fan, x, depth, h, 0f);
            Place(0f);
        }

        void OnDestroy()
        {
            Alive--;
            var gone = Gone; Gone = null;
            gone?.Invoke();
            if (rangeShell != null) rangeShell.pending--;
        }

        void Place(float dt)
        {
            var at = RhinoIronShower.Seen(fan, x, depth, h, MaxLife - life);
            RhinoIronShower.Draw(sr, at, at - shown, dt, 1f - life / MaxLife, true);
            if (tint.HasValue && sr) { var c = Color.Lerp(sr.color, tint.Value * .7f, .75f); c.a = sr.color.a; sr.color = c; }
            shown = at;
            sr.sortingOrder = OrderOf(fan, x, depth);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!owner) { Destroy(gameObject); return; }
            if (landed >= 0f) { Crackle(dt); return; }
            float x0 = x, h0 = h, d0 = depth;
            Advance(ref x, ref h, ref vx, ref vh, dt);
            depth = Mathf.Clamp(depth + sideways * Mathf.Abs(x - x0), DepthBody.MinDepth - .2f, DepthBody.MaxDepth + .2f);
            life -= dt;
            bool down = h <= 0f && vh < 0f;
            if (down)
            {   // stop the step where it meets the floor
                float f = h0 / Mathf.Max(.0001f, h0 - h);
                x = Mathf.Lerp(x0, x, f); depth = Mathf.Lerp(d0, depth, f); h = 0f;
                if (charged) { x = landX; depth = landDepth; }
            }
            if (Strike(x0, d0, h0)) return;
            if (down)
            {
                if (bounces-- > 0)
                {   // 下砸: skips along the floor, lower and slower each time
                    vh = -vh * .45f; vx *= .75f; h = .01f;
                }
                else { Land(); return; }
            }
            if (life <= 0f) { if (swing == BatSwing.Gatling) GatlingFaded++; Destroy(gameObject); return; }
            Place(dt);
        }

        static bool Clip(float start, float end, float min, float max, ref float enter, ref float exit)
        {
            float delta = end - start;
            if (Mathf.Abs(delta) < .00001f) return start >= min && start <= max;
            float a = (min - start) / delta, b = (max - start) / delta;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            exit = Mathf.Min(exit, Mathf.Max(a, b));
            return enter <= exit;
        }

        /// The first enemy the step from (x0, d0, h0) passes through at its own height: a spark high in its lob flies
        /// over the front row.
        bool Strike(float x0, float d0, float h0)
        {
            Enemy first = null;
            float firstEntry = 2f;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || struck != null && struck.Contains(e)) continue;
                float entry = 0f, exit = 1f;
                if (!Clip(x0, x, e.X - e.halfWidth, e.X + e.halfWidth, ref entry, ref exit) ||
                    !Clip(d0, depth, e.Depth - Tolerance, e.Depth + Tolerance, ref entry, ref exit) ||
                    !Clip(h0, h, e.Height - .15f, e.Height + e.bodyHeight + .1f, ref entry, ref exit)) continue;
                if (entry < firstEntry) { first = e; firstEntry = entry; }
            }
            if (!first) return false;
            if (first.LetsPast)
            {   // an air-drop crate: struck, and it flies on to whoever is behind
                (struck ??= new HashSet<Enemy>()).Add(first);
                Hit(first, Floor.Point(Mathf.Lerp(x0, x, firstEntry), Mathf.Lerp(d0, depth, firstEntry), Mathf.Lerp(h0, h, firstEntry)));
                return Strike(x0, d0, h0);
            }
            if (charged)
            {   // it goes on to its own place in the band, so the band is always full and lands alike on every machine
                (struck ??= new HashSet<Enemy>()).Add(first);
                Hit(first, Floor.Point(Mathf.Lerp(x0, x, firstEntry), Mathf.Lerp(d0, depth, firstEntry), Mathf.Lerp(h0, h, firstEntry)));
                return false;
            }
            x = Mathf.Lerp(x0, x, firstEntry); depth = Mathf.Lerp(d0, depth, firstEntry); h = Mathf.Lerp(h0, h, firstEntry);
            Hit(first, Floor.Point(x, depth, h));
            RhinoIronShower.Struck(fanSeed, index, x, depth, h);   // the guests' copy of this spark stops here too
            if (swing == BatSwing.Gatling && owner)
            {   // one that hits leaves its ember at the enemy's feet, or the finish has nothing to burst beside a big one
                RhinoIronShower.Ember(x, depth);
                RhinoRapidBuff.Ember(owner, x, depth);
                GatlingStruck++;
            }
            Destroy(gameObject);
            return true;
        }

        void Hit(Enemy e, Vector3 point)
        {
            var info = new HitInfo { type = HitType.Light, dirX = facing, knock = charged ? 2.4f : 1.4f, shake = .04f, point = point,
                chargePower = power > 1f ? power : 0f };
            if (info.chargePower > 1f) info.chargeAccent = (volley.chargedContacts ??= new HashSet<Enemy>()).Add(e);
            var result = DamageSystem.Deal(new DamagePacket
            {
                attacker = owner, owner = owner, source = source, element = element, min = dmgMin, max = dmgMax,
                procCoef = procCoef, reaction = info, statusStacks = statusStacks, move = move,
                status = status != null && volley.statused.Add((e, status)) ? status : null,
            }, e);
            if (round != null)
            {
                round.StickOthers(e, owner, status);
                if (round.Level(AmmoAffix.Explode) is int blast && blast > 0)
                    Shot.Blast(owner, owner, source, element, point, depth, blast, dmgMin, dmgMax, e, Floor.Order(depth) + 8, move);
            }
            if (rangeShell != null && e.PracticeDummy && result.damage > 0)
            {
                rangeShell.Hit(e.PracticeDummy, result, !hitDummy);
                hitDummy = true;
            }
        }

        void Land()
        {
            if (charged)
            {   // guests show the same crackle from their own copy
                RhinoIronShower.Crackle(fanSeed, index, x, depth);
                pops = Pops(fanSeed, index);
                landed = 0f;
                sr.enabled = false;
                return;
            }
            RhinoIronShower.Landed(fanSeed, x, depth, vx, embers);   // guests show the same landing from their own copy
            if (splash) Splash();
            if (swing == BatSwing.Gatling && owner) { RhinoRapidBuff.Ember(owner, x, depth); GatlingDown++; }
            Destroy(gameObject);
        }

        /// 火流星: a spark of the chain that lands spatters the floor round it (no burst of its own, the shards are the
        /// look): whoever stands close by is hit, so the ellipse it lands in is the move's reach.
        const float SplashRadius = .55f, SplashDepth = .35f;
        void Splash()
        {
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e || !e.Alive || e.Height > 1f) continue;
                if (Mathf.Abs(e.X - x) > SplashRadius + e.halfWidth || Mathf.Abs(e.Depth - depth) > SplashDepth) continue;
                Hit(e, e.Center);
                break;   // still one enemy a spark
            }
        }

        /// A charged spark's pops: each hits whoever stands on the floor in its small circle and this spark has not hit yet.
        void Crackle(float dt)
        {
            landed += dt;
            for (; popped < pops.Length && pops[popped].at <= landed; popped++)
            {
                float px = landX + pops[popped].x, pd = landDepth + pops[popped].depth;
                foreach (var e in Enemy.AttackTargets.ToArray())
                {
                    if (!e || !e.Alive || e.Height > 1.2f || struck != null && struck.Contains(e)) continue;
                    if (Mathf.Abs(e.X - px) > PopRadius + e.halfWidth || Mathf.Abs(e.Depth - pd) > PopDepth) continue;
                    (struck ??= new HashSet<Enemy>()).Add(e);
                    Hit(e, e.Center);
                }
            }
            if (popped >= pops.Length) Destroy(gameObject);
        }
    }
}
