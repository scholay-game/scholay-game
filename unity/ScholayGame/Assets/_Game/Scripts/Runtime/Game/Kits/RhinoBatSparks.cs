using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// The swings of 打铁花 (0.2.0 M3), Rhino's J. Each one knocks a fan of iron sparks off a ball from the schoolbag.
    internal enum BatSwing { Sweep, Rise, Smash, Air, Hop, Charged }

    /// 打铁花: Rhino tosses a ball out of the schoolbag and hits it with the bat, and what flies off is a fan of iron
    /// sparks, one shell of a shotgun with unlimited ammo and no reload, held in check by the long swing (FireInterval).
    /// Buck's pellets fly flat and fast. These are lobbed upward and fall, so they hurt most at middle range and can drop
    /// behind the front row. The three ground swings take turns:
    /// - 平抡: low, flat and wide, for close targets.
    /// - 上挑: high and far.
    /// - 下砸: into the floor, so the sparks skip along it.
    /// In the air she swings forward and down. A charged swing (长按 J, one swing per ball she pulled out) lobs its sparks
    /// further, and each one bursts where it lands. A spark hits one enemy once. On the floor it leaves embers for half a
    /// second (looks only). Hits run on the host.
    /// After the 0.2.0 playtest (主创: the sparks were soft and few, nothing like real 打铁花) every swing is a burst of
    /// molten iron: twice the sparks at half the damage each (the fan deals what it did), drawn as white-hot streaks that
    /// leave the bat fast and are slowed by the air (Drag), landing where the old lobs did, inside a shower of sparks that
    /// only look (RhinoIronShower). Co-op guests replay the whole fan from one message (RhinoIronShower.Share).
    /// Standing in the 老爷车 she bats from up in its cockpit and aims that much lower, so every swing still comes down
    /// where it does from the floor.
    internal sealed class RhinoBatSpark : MonoBehaviour
    {
        public const int Sparks = 16, ChargedSparks = 12;
        // per spark: half of the 15-19 the 8-spark fan of 0.2.0 M3 had, so a fan deals what it did (二周目数值台账)
        public const int SparkMin = 7, SparkMax = 10;
        // the whole fan counts as much as the 8-spark fan did (.25 a spark), SYSTEMS.md rule 3
        const float ProcPerSpark = .125f;
        internal const float Gravity = 12f, Drag = 1.6f, MaxLife = 2.2f;

        /// 压炮 (the lead, 2026-12-11, after Shadow Fiend's raze): a charged swing's sparks come down around one spot ahead
        /// of the bat, and the longer J was held the further that spot is, in a straight line from RazeNear at the first
        /// lamp (RangedHoldThreshold) to RazeFar at full charge (RangedFullChargeTime). Tunable as rhino.raze.*.
        internal static float RazeNear = 2.5f, RazeFar = 9f;
        /// How far ahead of the bat the sparks of a charged swing of `power` land, on the floor.
        internal static float RazeReach(float power) =>
            Mathf.Lerp(RazeNear, RazeFar, Mathf.InverseLerp(PlayerController.ChargedPower(PlayerController.RangedHoldThreshold),
                PlayerController.ChargedPower(PlayerController.RangedFullChargeTime), power));
        const float RazeScatter = .9f;   // the sparks land this far either side of the spot, along the floor
        const float Tolerance = .35f, BurstRadius = .85f, BurstDepth = .45f;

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
        internal static float LastFanAngle, LastFanX;

        PlayerController owner;
        float x, depth, h, vx, vh, sideways, life, facing, startX;
        int bounces, dmgMin, dmgMax, statusStacks, fanSeed, index;
        Vector3 shown;
        bool burst, embers, hitDummy;
        DamageSource source;
        Element element;
        StatusDef status;
        float procCoef, power;
        ShotVolley volley;
        CampTrainingRange.Shell rangeShell;
        SpriteRenderer sr;

        /// One spark's flight off the bat, worked out the same on the host and on co-op guests (RhinoIronShower).
        /// sideways: how far it drifts across the depth lines per unit it flies along the floor.
        internal struct Launch { public float vx, vh, sideways; public bool embers; }

        /// The flights of a fan's damage sparks, from its seed. Lanes and pitches are each spread evenly over the fan, with
        /// a little jitter in each slot. The pitches are shuffled against the lanes, so the fan looks loose while its
        /// middle stays where the swing aims.
        internal static Launch[] Plan(RhinoIronShower.Fan fan)
        {
            var rng = new System.Random(fan.seed);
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
                if ((BatSwing)fan.swing == BatSwing.Charged && fan.power > 1f)
                {   // 压炮: keep the lob's rise and time in the air, and set how fast it carries forward so it comes down at
                    // the raze spot (from the floor; the cockpit and the air are both made up for below)
                    float floorH = Mathf.Max(.1f, fan.h - fan.lift);
                    float flight0 = (vh + Mathf.Sqrt(vh * vh + 2f * Gravity * floorH)) / Gravity;
                    float want = Mathf.Max(.5f, RazeReach(fan.power) + Mathf.Lerp(-RazeScatter, RazeScatter, (pitches[i] + R(.25f, .75f)) / n));
                    vx = fan.facing * want / Mathf.Max(.05f, flight0);
                }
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

        /// One swing's sparks, leaving from `bat` (the bat head where it meets the ball), `height` above the floor.
        /// `power` above 1 is a charged swing's.
        internal static void Fan(PlayerController owner, Vector3 bat, float height, BatSwing swing, float power,
            BulletMod bullet, DamageSource source)
        {
            int n = swing == BatSwing.Charged ? ChargedSparks : Sparks;
            var volley = new ShotVolley(owner.Def, owner);
            // In the 老爷车 the bat is as much higher as the cockpit floor (seatLift). Left alone the lobs would carry two
            // or three units further than from the floor and the charged ones would land off the screen.
            float lift = Mathf.Min(owner.Body.seatLift, height - .1f);
            var fan = new RhinoIronShower.Fan
            {
                epoch = LanSession.RoomEpoch, seed = Random.Range(1, int.MaxValue), swing = (int)swing, n = n,
                x = bat.x, batY = bat.y, depth = owner.Depth, h = Mathf.Max(.1f, height), facing = owner.Facing,
                power = power, lift = Mathf.Max(0f, lift), airAngle = PlayerController.AirShotAngle,
                order = owner.Body.SortingOrder + 10,
            };
            var plan = Plan(fan);
            Vector2 aim = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                var spark = new GameObject("bat-spark").AddComponent<RhinoBatSpark>();
                spark.owner = owner;
                spark.facing = fan.facing;
                spark.fanSeed = fan.seed; spark.index = i;
                spark.x = fan.x; spark.depth = fan.depth; spark.h = fan.h;
                spark.vx = plan[i].vx; spark.vh = plan[i].vh; spark.sideways = plan[i].sideways;
                spark.LaunchAngle = Mathf.Atan2(spark.vh, spark.vx) * Mathf.Rad2Deg;
                spark.startX = spark.x;
                aim += new Vector2(spark.vx, spark.vh).normalized;
                spark.bounces = ShapeOf(swing).bounces;
                spark.life = MaxLife;
                spark.power = power;
                spark.burst = swing == BatSwing.Charged;
                spark.embers = plan[i].embers;
                spark.dmgMin = Mathf.RoundToInt(SparkMin * power);
                spark.dmgMax = Mathf.RoundToInt(SparkMax * power);
                spark.source = source;
                spark.element = bullet.element;
                spark.status = bullet.status;
                spark.statusStacks = bullet.stacks;
                spark.procCoef = ProcPerSpark;
                spark.volley = volley;
                spark.rangeShell = CampTrainingRange.TrackPellet(owner, owner.Def, volley);
                spark.Show();
                Alive++;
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
            shown = Floor.Point(x, depth, h);
            Place(0f);
        }

        void OnDestroy()
        {
            Alive--;
            if (rangeShell != null) rangeShell.pending--;
        }

        void Place(float dt)
        {
            var at = Floor.Point(x, depth, h);
            RhinoIronShower.Draw(sr, at, at - shown, dt, 1f - life / MaxLife, true);
            shown = at;
            sr.sortingOrder = Floor.Order(depth) + 6;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!owner) { Destroy(gameObject); return; }
            float x0 = x, h0 = h, d0 = depth;
            Advance(ref x, ref h, ref vx, ref vh, dt);
            depth = Mathf.Clamp(depth + sideways * Mathf.Abs(x - x0), DepthBody.MinDepth - .2f, DepthBody.MaxDepth + .2f);
            life -= dt;
            bool landed = h <= 0f && vh < 0f;
            if (landed)
            {   // stop the step where it meets the floor
                float f = h0 / Mathf.Max(.0001f, h0 - h);
                x = Mathf.Lerp(x0, x, f); depth = Mathf.Lerp(d0, depth, f); h = 0f;
            }
            if (Strike(x0, d0, h0)) return;
            if (landed)
            {
                if (bounces-- > 0)
                {   // 下砸: skips along the floor, lower and slower each time
                    vh = -vh * .45f; vx *= .75f; h = .01f;
                }
                else { Land(); return; }
            }
            if (life <= 0f) { Destroy(gameObject); return; }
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
                if (!e || !e.Alive) continue;
                float entry = 0f, exit = 1f;
                if (!Clip(x0, x, e.X - e.halfWidth, e.X + e.halfWidth, ref entry, ref exit) ||
                    !Clip(d0, depth, e.Depth - Tolerance, e.Depth + Tolerance, ref entry, ref exit) ||
                    !Clip(h0, h, e.Height - .15f, e.Height + e.bodyHeight + .1f, ref entry, ref exit)) continue;
                if (entry < firstEntry) { first = e; firstEntry = entry; }
            }
            if (!first) return false;
            x = Mathf.Lerp(x0, x, firstEntry); depth = Mathf.Lerp(d0, depth, firstEntry); h = Mathf.Lerp(h0, h, firstEntry);
            Hit(first, Floor.Point(x, depth, h));
            if (burst) Burst(first);
            RhinoIronShower.Struck(fanSeed, index, x, depth, h, burst);   // the guests' copy of this spark stops here too
            Destroy(gameObject);
            return true;
        }

        void Hit(Enemy e, Vector3 point)
        {
            var info = new HitInfo { type = HitType.Light, dirX = facing, knock = burst ? 2.4f : 1.4f, shake = .04f, point = point,
                chargePower = power > 1f ? power : 0f };
            if (info.chargePower > 1f) info.chargeAccent = (volley.chargedContacts ??= new HashSet<Enemy>()).Add(e);
            var result = DamageSystem.Deal(new DamagePacket
            {
                attacker = owner, owner = owner, source = source, element = element, min = dmgMin, max = dmgMax,
                procCoef = procCoef, reaction = info, statusStacks = statusStacks,
                status = status != null && volley.statused.Add(e) ? status : null,
            }, e);
            if (rangeShell != null && e.PracticeDummy && result.damage > 0)
            {
                rangeShell.Hit(e.PracticeDummy, result, !hitDummy);
                hitDummy = true;
            }
        }

        void Land()
        {
            if (burst) Burst(null);
            else RhinoIronShower.Landed(fanSeed, x, depth, vx, embers);   // guests show the same landing from their own copy
            Destroy(gameObject);
        }

        /// A charged spark bursts where it lands (or on the enemy it lands on): everything close by on the floor is hit,
        /// `skip` (already hit by the spark itself) excepted.
        void Burst(Enemy skip)
        {
            RhinoIronShower.BurstFx(x, depth);
            foreach (var e in Enemy.AttackTargets.ToArray())
            {
                if (!e || !e.Alive || e == skip || e.Height > 1.2f) continue;
                if (Mathf.Abs(e.X - x) > BurstRadius + e.halfWidth || Mathf.Abs(e.Depth - depth) > BurstDepth) continue;
                Hit(e, e.Center);
            }
        }
    }
}
