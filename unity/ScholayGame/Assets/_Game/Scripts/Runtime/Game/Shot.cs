using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Player projectile on the depth floor. Horizontal shots fly along a depth line (pellets may drift
    /// across lines); air shots fly diagonally down and stop where they reach the floor.
    /// Hits enemies whose depth differs by at most `depthTolerance` and whose body overlaps in x and height.
    /// The pellets of one shotgun shot. A bullet status (chamber / special round) lands once per enemy per volley,
    /// not once per pellet; a shot of two elements lands each of them once.
    public class ShotVolley
    {
        public readonly HashSet<(Enemy, StatusDef)> statused = new HashSet<(Enemy, StatusDef)>();
        internal HashSet<Enemy> chargedContacts;
        public readonly bool? critical;
        public readonly float critDamageBonus;
        internal CampTrainingRange.Shell rangeShell;

        public ShotVolley(CharacterDef def, ICombatant shooter, float shellCritMultiplier = 1f)
        {
            if (def.shellCritChance <= 0f || shooter == null) return;
            critical = DamageSystem.RollCrit(shooter, Mathf.Clamp01(def.shellCritChance * shellCritMultiplier));
            critDamageBonus = def.shellCritDamageBonus;
        }
    }

    public class Shot : MonoBehaviour
    {
        public static int Alive;
        /// Bullets on screen at most: split pellets are not made past this (策划稿：场上子弹有上限).
        public static int AliveCap => AmmoTuning.AliveCap;

        // ---- the magazine round this bullet carries (3b, Ammo/AmmoAffix.cs); derived bullets (split) carry none
        AmmoRound round;
        CharacterDef def;
        int homing, bounces, explode, split;
        bool derived;
        /// Counts for the checks: affix effects that happened.
        internal static int Bounced, SplitOff, Exploded, Homed;

        float x, depth, h, vx, vh, depthRate, life, tolerance, drag;
        float forwardReach;
        float waveAmplitude, wavePhase;
        RhinoEelFx.Clip cell;
        float cellBorn;

        internal void UseEelCell(RhinoEelFx.Clip art, float amplitude = 0f)
        {
            cell = art;
            cellBorn = Time.time;
            waveAmplitude = amplitude;
            hit.rhinoCell = true;
            showTracer = false;
            sr.color = Color.white;
            transform.localScale = Vector3.one;
            Place();
        }
        bool angled, thrown, airPellet;
        int pierceLeft;
        HitInfo hit;
        int dmgMin, dmgMax;
        ICombatant owner;
        ICombatant attacker;
        DamageSource source;
        string move;   // whose move it is, from the moment it was fired (PlayMoves)
        Element element;
        StatusDef status;
        int statusStacks;
        float procCoef;
        ShotVolley volley;
        CampTrainingRange.Shell rangeShell;
        bool hitDummy;
        readonly HashSet<Enemy> done = new HashSet<Enemy>();
        List<(Enemy enemy, float entry)> contacts;
        SpriteRenderer sr;
        // 热烈's paper talisman turns over slowly as it flies (12-18 lead): its height swings through the flat paper
        bool flutter; float flutterBorn; Vector3 flutterScale;
        // 热烈 as a spirit throws what it is made of (WizardPractice.DressShot): the same shot in another picture
        Sprite[] dress, dressLeft; float dressFps, dressSpin, dressBorn; System.Action<Vector2, float> broke;
        bool showTracer;
        Vector2 tracerOrigin;

        /// 巴克's pellets (主创 12-22: the white lines were too plain to see): a small warm-grey grain with a faint tail, at most this
        /// long. An attribute's colour goes on the grain.
        internal const float PelletTail = .5f;
        static readonly Color DustGrey = new Color(.72f, .76f, .84f, .85f), EmberWarm = new Color(1f, .88f, .62f);
        static readonly Color Lead = new Color32(200, 174, 146, 255);

        internal static float ReachMultiplier(float power) => 1f + .5f * Mathf.Clamp01(power - 1f);

        internal static float DownAngle(float power) =>
            Mathf.Atan(Mathf.Tan(PlayerController.AirShotAngle * Mathf.Deg2Rad) / ReachMultiplier(power)) * Mathf.Rad2Deg;

        internal static int Spawned, Struck;   // for the checks
        public static Shot Spawn(CharacterDef def, float x, float depth, float height, float facing,
                                 float depthDrift, bool angledDown, float tolerance, float power = 1f, HitType? typeOverride = null,
                                 ICombatant owner = null, DamageSource source = DamageSource.Weapon, Element element = Element.None,
                                 StatusDef status = null, int statusStacks = 0, float procCoef = 1f, int extraPierce = 0, Color? tint = null,
                                 ShotVolley volley = null, float liftDeg = 0f, float speedMul = 1f, float rangeMul = 1f, float drag = 0f,
                                 ICombatant attacker = null, AmmoRound round = null, string move = null)
        {
            Spawned++;
            var go = new GameObject("shot");
            var s = go.AddComponent<Shot>();
            s.sr = go.AddComponent<SpriteRenderer>();
            s.sr.sprite = SpriteFactory.Get(def.shotSprite);
            s.showTracer = def.shotSprite == SpriteFactory.Kind.ShotTracer;
            s.tracerOrigin = new Vector2(x, DepthBody.ScreenY(depth) + height);
            s.sr.color = s.showTracer ? Lead : (tint ?? def.shotColor);
            if (def.gun != null) GunFx.Dress(s.sr, def.gun);
            go.transform.localScale = Vector3.one * def.shotScale * (power > 1f ? 1.6f : 1f);
            var art = GameSprites.Get(def.shotArt);
            if (art)
            {   // drawn projectile: the arrow keeps its own colours, the white pellets / orbs take the tint
                s.sr.sprite = art;
                if (def.ThrowsBall) s.sr.color = Color.white;
                if (def.shotArt == "shot-arrow" && tint == null) s.sr.color = Color.white;
                go.transform.localScale = Vector3.one * (def.shotArtLength / art.bounds.size.x) * (power > 1f ? 1.6f : 1f);
            }
            if (art && def.shotArt == "shot-talisman")
            {
                s.flutter = true; s.flutterBorn = Time.time; s.flutterScale = go.transform.localScale;
            }
            s.x = x; s.depth = depth; s.h = height; s.tolerance = tolerance; s.angled = angledDown;
            s.move = move ?? PlayMoves.Of(owner, source, power);
            float speed = def.bulletSpeed * speedMul;
            s.drag = drag;
            s.thrown = def.ThrowsBall && !angledDown;
            s.airPellet = def.blunderbuss && source == DamageSource.AirShot;
            s.life = def.range * rangeMul / speed;
            if (drag > 0) s.life = Mathf.Min(s.life * 1.6f, 1.2f);   // slowing pellets need a little longer to cover their range
            s.depthRate = depthDrift / s.life;
            if (s.airPellet)
            {
                // The fan is aimed in screen space. Its real lane drift contributes to the same projected line.
                float pitch = (liftDeg - (angledDown ? PlayerController.AirShotAngle : 0f)) * Mathf.Deg2Rad;
                s.vx = facing * speed * Mathf.Cos(pitch);
                s.vh = speed * Mathf.Sin(pitch) - s.depthRate * DepthBody.DepthToScreen;
            }
            else if (angledDown)
            {
                float a = (PlayerController.AirShotAngle - (def.gun != null ? liftDeg : 0f)) * Mathf.Deg2Rad;
                s.vx = facing * speed * Mathf.Cos(a);
                s.vh = -speed * Mathf.Sin(a);
            }
            else
            {
                s.vx = facing * speed;
                s.vh = speed * Mathf.Tan(liftDeg * Mathf.Deg2Rad);   // blunderbuss cone: pellets fan up and down (looks only)
                if (s.thrown) s.vh = 1.8f;
            }
            // Stretch the real forward path. Vertical flight time, floor contact, drag and the depth lanes retain their timing.
            s.forwardReach = ReachMultiplier(power);
            s.vx *= s.forwardReach;
            s.pierceLeft = Mathf.Max(1, def.pierce + extraPierce);
            s.dmgMin = Mathf.RoundToInt(def.dmgMin * power); s.dmgMax = Mathf.RoundToInt(def.dmgMax * power);
            s.owner = owner; s.source = source; s.element = element; s.status = status; s.statusStacks = statusStacks; s.procCoef = procCoef; s.volley = volley;
            s.attacker = attacker ?? owner;
            s.rangeShell = CampTrainingRange.TrackPellet(owner, def, volley);
            s.def = def;
            if (round != null) s.Load(round);
            s.hit = new HitInfo { type = typeOverride ?? def.hit, dirX = facing, knock = def.knock, shake = def.shake,
                chargePower = power > 1f ? power : 0f };
            s.Place();
            LanVisual.Track(s);
            Alive++;
            return s;
        }

        /// Takes on a round's affixes: 穿透 more targets, 附元素 its element and status (stacks = level), the colour, and the
        /// on-hit ones (追踪, 反弹, 分裂, 爆炸) by level.
        void Load(AmmoRound r)
        {
            round = r;
            dmgMin = Mathf.RoundToInt(dmgMin * r.Hit); dmgMax = Mathf.RoundToInt(dmgMax * r.Hit);
            pierceLeft += r.Level(AmmoAffix.Pierce);
            foreach (var (affix, level) in r.parts)
            {
                var st = AmmoAffixes.StatusOf(affix);
                if (st == null) continue;
                if (element == Element.None) element = AmmoAffixes.ElementOf(affix);
                if (status == null) { status = st; statusStacks = Mathf.Max(statusStacks, level); }
            }
            homing = r.Level(AmmoAffix.Homing);
            bounces = r.Level(AmmoAffix.Bounce);
            explode = r.Level(AmmoAffix.Explode);
            split = r.Level(AmmoAffix.Split);
            var tint = r.Color;
            sr.color = showTracer ? tint : Color.Lerp(sr.color, tint, .65f);
            if (r.Heavy) transform.localScale *= AmmoTuning.HeavyScale;
        }

        /// 热烈's 速射 bolt in a triggered run: it keeps its own element, status and colour, and carries the round besides
        /// (主创 12-24 「另外多带一层」). `stuck`: the enemies this shot's bolts have already put the round's element on.
        internal void AlsoCarry(AmmoRound r, HashSet<Enemy> stuck)
        {
            if (r == null) return;
            round = r; besides = stuck;
            pierceLeft += r.Level(AmmoAffix.Pierce);
            homing = r.Level(AmmoAffix.Homing);
            bounces = r.Level(AmmoAffix.Bounce);
            explode = r.Level(AmmoAffix.Explode);
            split = r.Level(AmmoAffix.Split);
        }
        HashSet<Enemy> besides;

        internal AmmoRound Round => round;

        /// Another picture for this shot, at the heroes' density: frames at fps, turning spin degrees a second (0 keeps it along
        /// its path). ended: called with its place on the floor and its height when it is gone. left: what flies on once it
        /// has gone through an enemy. Speed, reach and damage stay.
        internal void Dress(Sprite[] frames, float fps, float spin, System.Action<Vector2, float> ended, ChargeBurst burst, Sprite[] left = null)
        {
            dressLeft = left;
            hit.chargeBurst = burst;
            dress = frames; dressFps = fps; dressSpin = spin; dressBorn = Time.time; broke = ended;
            flutter = false;
            if (round == null) sr.color = Color.white;
            float k = DepthBody.Scale(depth);
            transform.localScale = new Vector3(k, spin == 0f && vx < 0f ? -k : k, 1f);   // flying left: mirrored, not upside down
            Place();
        }
        internal bool Charged => hit.chargePower > 1f;

        /// Seen to leave a hand that is higher up at handX, falling `fall` for each unit it goes (PlayerController.ComeDown),
        /// down to `level`, where it goes on straight.
        internal void From(float handX, float height, float fall, float level = .1f)
        {
            if (thrown || angled || airPellet) return;
            h = Mathf.Max(level, height + fall * (x - handX) * Mathf.Sign(vx));
            vh += fall * Mathf.Abs(vx); lands = true; levelAt = level;
            transform.position = tracerOrigin = new Vector2(x, DepthBody.ScreenY(depth) + h);
            Place();
        }
        bool lands, trailed;
        float levelAt = .1f;
        Color? Ink => round != null ? round.Color : null;   // of its particles

        /// Seen to leave a hand `rise` over its muzzle (YamiPracticeCombat.DressShot). Level it flies that much higher; coming down
        /// from the air it meets its own path at the floor. What it passes through and hits stays as it was.
        internal void SeenFrom(float rise)
        {
            if (rise <= 0f || h <= 0f) return;
            seenRise = rise; seenFrom = h;
            transform.position = tracerOrigin = new Vector2(x, DepthBody.ScreenY(depth) + h + rise);
            Place();
        }
        float seenRise, seenFrom;
        internal float Height => h;
        float Seen(float height) => height + (angled ? seenRise * Mathf.Clamp01(height / Mathf.Max(.01f, seenFrom)) : seenRise);

        /// A move's skill-level power on its shot's damage alone (Spawn's power also makes the shot bigger and charged).
        internal void ScaleDamage(float k)
        {
            dmgMin = Mathf.RoundToInt(dmgMin * k); dmgMax = Mathf.Max(dmgMin, Mathf.RoundToInt(dmgMax * k));
        }

        /// The sword wave of a finisher that spent a 穿透 round (AmmoMelee.Wave): its own damage, drawn by the crescent.
        internal void AsWave(int lo, int hi)
        {
            dmgMin = lo; dmgMax = hi; derived = true;
            sr.enabled = false; showTracer = false;
        }

        void OnDestroy()
        {
            Alive--;
            if (rangeShell != null) rangeShell.pending--;
        }

        void Place(float stepFraction = 1f)
        {
            var tip = new Vector3(x, DepthBody.ScreenY(depth) + Seen(h), 0);
            transform.position = Vector3.Lerp(transform.position, tip, stepFraction);
            var v = new Vector2(vx, (angled && seenRise > 0f ? vh * (1f + seenRise / seenFrom) : vh) + depthRate * DepthBody.DepthToScreen);
            if (waveAmplitude != 0f) v.y += waveAmplitude * Mathf.Abs(vx) * 2.25f * Mathf.Cos(wavePhase);
            transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
            if (flutter)
            {   // about one slow turn of the paper every 0.9 s, never thinner than a third so it stays readable
                float turn = (Time.time - flutterBorn) * 7f, c = Mathf.Cos(turn);
                transform.localScale = new Vector3(flutterScale.x, flutterScale.y * Mathf.Sign(c) * Mathf.Max(.3f, Mathf.Abs(c)), flutterScale.z);
                transform.rotation *= Quaternion.Euler(0, 0, 7f * Mathf.Sin(turn * .5f));
            }
            if (dress != null)
            {
                float age = Time.time - dressBorn;
                sr.sprite = dress[(int)(age * dressFps) % dress.Length];
                if (dressSpin != 0f) transform.rotation = Quaternion.Euler(0, 0, -Mathf.Sign(vx) * dressSpin * age);
            }
            if (cell != null)
            {
                // The final atlas cell is just the head. Uncover the wake after clearing the hand or bore.
                var travelled = (Vector2)transform.position - tracerOrigin;
                sr.sprite = cell.Frame(travelled.sqrMagnitude < cell.TailReach * cell.TailReach ? cell.Count :
                    Mathf.FloorToInt((Time.time - cellBorn) * cell.Fps) % cell.Count);
            }
            else if (showTracer)
            {
                // The tail starts at the muzzle; the grain stays round, only the first step out squeezes it.
                float travelled = Vector2.Distance(tracerOrigin, transform.position);
                transform.localScale = new Vector3(Mathf.Clamp(travelled / PelletTail, .3f, 1f), 1f, 1f);
            }
            sr.sortingOrder = DepthBody.Order(depth) + 6;
        }

        // ---------------- the round's on-hit affixes

        /// 追踪: turns across the depth lines toward the nearest enemy ahead, faster with the level.
        void Home(float dt)
        {
            Enemy best = null; float bestD = AmmoTuning.HomingRange;
            float dir = Mathf.Sign(vx);
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.Cage || done.Contains(e)) continue;
                float ahead = (e.X - x) * dir;
                if (ahead < .2f) continue;
                float d = ahead + Mathf.Abs(e.Depth - depth) * 2f;
                if (d < bestD) { bestD = d; best = e; }
            }
            if (!best) return;
            float time = Mathf.Max(.08f, Mathf.Abs(best.X - x) / Mathf.Max(1f, Mathf.Abs(vx)));
            float want = (best.Depth - depth) / time;
            float before = depthRate;
            depthRate = Mathf.MoveTowards(depthRate, want, (AmmoTuning.HomingTurn + AmmoTuning.HomingTurnPerLevel * homing) * dt);
            if (Mathf.Abs(depthRate - before) > .001f) Homed++;
        }

        /// 反弹: the bullet goes on to the nearest enemy it has not hit, within reach; false when there is none.
        bool Bounce(float fromX, float fromDepth)
        {
            Enemy next = null; float bestD = AmmoTuning.BounceRange;
            foreach (var e in Enemy.AttackTargets)
            {
                if (!e || !e.Alive || e.Cage || done.Contains(e)) continue;
                float d = Mathf.Abs(e.X - fromX) + Mathf.Abs(e.Depth - fromDepth) * 2f;
                if (d < bestD) { bestD = d; next = e; }
            }
            if (!next) return false;
            bounces--;
            pierceLeft = 1;
            float speed = Mathf.Max(6f, Mathf.Abs(vx));
            x = fromX; depth = fromDepth;
            float dx = next.X - x;
            vx = (Mathf.Abs(dx) < .05f ? Mathf.Sign(vx) : Mathf.Sign(dx)) * speed;
            float time = Mathf.Max(.08f, Mathf.Abs(dx) / speed);
            depthRate = (next.Depth - depth) / time;
            life = Mathf.Max(life, time + .15f);
            Bounced++;
            return true;
        }

        /// 爆炸: a blast at the hit hurts the others around it (no item triggers).
        internal static void Blast(ICombatant owner, ICombatant attacker, DamageSource source, Element element, Vector3 point, float atDepth,
                                   int level, int min, int max, Enemy struck, int order, string move = null)
        {
            float radius = AmmoTuning.BlastRadius + AmmoTuning.BlastRadiusPerLevel * level;
            float share = AmmoTuning.BlastDamage + AmmoTuning.BlastDamagePerLevel * level;
            int lo = Mathf.Max(1, Mathf.RoundToInt(min * share)), hi = Mathf.Max(lo, Mathf.RoundToInt(max * share));
            foreach (var other in Enemy.AttackTargets.ToArray())
            {
                if (!other || !other.Alive || other == struck) continue;
                if (Mathf.Abs(other.X - point.x) > radius + other.halfWidth || Mathf.Abs(other.Depth - atDepth) > radius * .6f) continue;
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = attacker, owner = owner, source = source, element = element, min = lo, max = hi, procCoef = 0f, move = move,
                    reaction = new HitInfo { type = HitType.Light, dirX = Mathf.Sign(other.X - point.x), knock = 3f, point = other.Center },
                }, other);
            }
            FxClip.Play("hazard-blast", point, order, width: radius * 1.6f, tint: AmmoAffixes.ColorOf(AmmoAffix.Explode),
                seconds: .35f, share: true);
            Exploded++;
        }

        void RoundHit(Enemy e, Vector3 point, float atDepth, float atHeight)
        {
            if (explode > 0)
                Blast(owner, attacker, source, element, point, atDepth, explode, dmgMin, dmgMax, e, sr.sortingOrder + 2, move);
            if (split > 0 && !derived)
            {   // 分裂: two smaller bullets fork off the hit, across the depth lines; they do not split again
                split = 0;
                for (int k = -1; k <= 1; k += 2)
                {
                    if (Alive >= AliveCap) break;
                    var child = Spawn(def, point.x, atDepth, Mathf.Max(.2f, atHeight), Mathf.Sign(vx), k * AmmoTuning.SplitSpread, false, tolerance,
                        owner: owner, source: source, element: element, status: status, statusStacks: statusStacks,
                        procCoef: procCoef * .5f, tint: sr.color, rangeMul: AmmoTuning.SplitRange, attacker: attacker, move: move);
                    child.derived = true;
                    child.done.Add(e);
                    float share = AmmoTuning.SplitDamage + AmmoTuning.SplitDamagePerLevel * round.Level(AmmoAffix.Split);
                    child.dmgMin = Mathf.Max(1, Mathf.RoundToInt(dmgMin * share)); child.dmgMax = Mathf.Max(child.dmgMin, Mathf.RoundToInt(dmgMax * share));
                    if (seenRise > 0f) { var tint = sr.color; child.Dress(dress, dressFps, dressSpin, null, hit.chargeBurst); child.SeenFrom(seenRise); child.sr.color = tint; }   // two smaller darts, not arrows
                    child.transform.localScale *= .7f;
                    SplitOff++;
                }
            }
        }

        void Finish(float stepFraction)
        {
            if (broke != null) { Place(stepFraction); broke(new Vector2(transform.position.x, depth), Mathf.Max(0f, h)); broke = null; }
            if (!showTracer) { Destroy(gameObject); return; }
            Place(stepFraction);
            // Keep the same renderer (and LAN visual ID) at the impact point after damage ends.
            gameObject.AddComponent<FxParticle>().FadeInPlace(sr, 0.03f, 0.08f);
            enabled = false;
            Destroy(this);
        }

        static bool ClipAxis(float start, float end, float min, float max, ref float enter, ref float exit)
        {
            float delta = end - start;
            if (Mathf.Abs(delta) < .00001f) return start >= min && start <= max;
            float a = (min - start) / delta;
            float b = (max - start) / delta;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            exit = Mathf.Min(exit, Mathf.Max(a, b));
            return enter <= exit;
        }

        void Update()
        {
            if (Time.deltaTime <= 0f) return;
            if (life <= 0f) { Finish(0f); return; }
            if (!trailed) { trailed = true; if (ShotTrail.Follow(sr, Ink) && hit.chargeBurst < ChargeBurst.Plain) hit.chargeBurst = ChargeBurst.Plain; }
            float dt = Mathf.Min(Time.deltaTime, life);
            float x0 = x, h0 = h, depth0 = depth;
            bool hitFloor = (angled || airPellet) && vh < 0f && h + vh * dt <= 0f;
            if (hitFloor) dt = h / -vh;
            if (drag > 0)
            {   // blunderbuss pellets lose speed and droop
                float k = Mathf.Exp(-drag * dt);
                vx *= k; vh = vh * k - 4f * dt;
                if (h + vh * dt < 0.08f) { h = 0.08f; vh = 0f; }
                if (Mathf.Abs(vx) < 4f * forwardReach) life = Mathf.Min(life, 0.05f);   // spent
            }
            dt = Mathf.Min(dt, life);
            if (lands && h + vh * dt < levelAt) { h = levelAt; vh = 0f; }   // past them it skims the floor to its end
            if (homing > 0 && !angled && !thrown) Home(dt);
            if (thrown) vh -= 9f * dt;
            x += vx * dt; h += vh * dt; depth += depthRate * dt; life -= dt;
            if (waveAmplitude != 0f)
            {
                float phase = wavePhase + Mathf.Abs(x-x0) * 2.25f;
                h += waveAmplitude * (Mathf.Sin(phase)-Mathf.Sin(wavePhase));
                wavePhase = phase;
            }
            contacts?.Clear();
            float lo = Mathf.Min(x0, x), hi = Mathf.Max(x0, x);
            foreach (var target in Enemy.AttackTargets)
            {
                if (!target || !target.Alive || done.Contains(target)) continue;
                if (hi < target.X - target.halfWidth || lo > target.X + target.halfWidth) continue;
                float entry = 0f, exit = 1f;
                if (!ClipAxis(x0, x, target.X - target.halfWidth, target.X + target.halfWidth, ref entry, ref exit) ||
                    !ClipAxis(depth0, depth, target.Depth - tolerance, target.Depth + tolerance, ref entry, ref exit)) continue;
                // Ground attacks use the game's lane targeting. Air shots must also cross the target at its height.
                if (angled || airPellet)
                {
                    if (!ClipAxis(h0, h, target.Height - .25f, target.Height + target.bodyHeight + .25f, ref entry, ref exit)) continue;
                }
                else if (target.Height > 2.2f) continue;
                (contacts ??= new List<(Enemy, float)>(4)).Add((target, entry));
            }
            if (contacts != null && contacts.Count > 1) contacts.Sort((a, b) => a.entry.CompareTo(b.entry));
            for (int i = 0; contacts != null && i < contacts.Count; i++)
            {
                var (e, entryFraction) = contacts[i];
                if (!e || !e.Alive) continue;
                done.Add(e); Struck++;
                var info = hit;
                float contactX = Mathf.Lerp(x0, x, entryFraction);
                float contactDepth = Mathf.Lerp(depth0, depth, entryFraction);
                float contactHeight = Mathf.Lerp(h0, h, entryFraction);
                info.point = new Vector3(contactX, DepthBody.ScreenY(contactDepth) + Seen(contactHeight), 0f);
                // one resolution path for every hit (SYSTEMS.md): stats, crit, statuses, events, item triggers
                if (def?.gun != null) info.chargeBurst = ChargeBurst.Gun;
                if (info.chargePower > 1f || def?.gun != null)
                    info.chargeAccent = volley == null || (volley.chargedContacts ??= new HashSet<Enemy>()).Add(e);
                var result = DamageSystem.Deal(new DamagePacket
                {
                    attacker = attacker, owner = owner, source = source, element = element, min = dmgMin, max = dmgMax,
                    procCoef = procCoef, reaction = info, statusStacks = statusStacks, move = move,
                    rolledCrit = volley?.critical, critDamageBonus = volley?.critDamageBonus ?? 0f,
                    status = status != null && (volley == null || volley.statused.Add((e, status))) ? status : null,
                }, e);
                if (def?.gun != null && info.chargeAccent) GunFx.Hit(def.gun, info.point, sr.sortingOrder + 2, transform.eulerAngles.z, Ink);
                ShotTrail.Hit(sr.sprite, info.point, sr.sortingOrder + 2, transform.eulerAngles.z);
                if (e.LetsPast) continue;   // an air-drop crate stops no bullet
                if (dressLeft != null) { dress = dressLeft; dressLeft = null; }   // the boulder broke on it: the smaller piece flies on
                if (rangeShell != null && e.PracticeDummy && result.damage > 0)
                {
                    rangeShell.Hit(e.PracticeDummy, result, !hitDummy);
                    hitDummy = true;
                }
                if (round != null)
                {
                    if (besides != null) round.Stick(e, owner, besides);
                    else round.StickOthers(e, owner, status);
                    RoundHit(e, info.point, contactDepth, contactHeight);
                }
                // A charged projectile travels its full path, regardless of how many bodies it crosses.
                if (info.chargePower <= 1f && --pierceLeft <= 0)
                {
                    // 反弹: off to the next enemy near it instead of stopping
                    if (bounces > 0 && Bounce(contactX, contactDepth)) continue;
                    Finish(entryFraction);
                    return;
                }
            }
            if (hitFloor || (angled && h <= 0f))
            {   // reached the floor: little puff, no damage beyond what the path already hit
                var p = new Vector3(x, DepthBody.ScreenY(depth), 0);
                if (cell != null)
                {
                    RhinoEelFx.Hit(p, vx, Floor.Order(depth) + 4, ground: true);
                    GameAudio.EelFloor(p.x);
                }
                else if (def?.gun != null) GunFx.Floor(def.gun, p, sr.sortingOrder, vx, def.pellets);
                else if (airPellet)
                {   // 巴克's shot from the air: a few warm embers and a little grey dust (总台 12-22: no white points, no rings)
                    FxClip.Play("land-dust", p, sr.sortingOrder, width: .75f, flip: vx < 0f, tint: DustGrey, seconds: .32f, fade: .15f, share: true);
                    FxClip.Play("rising-embers", p, sr.sortingOrder + 1, width: .8f, flip: vx < 0f, tint: EmberWarm, seconds: .36f, fade: .14f, share: true);
                }
                else FxClip.Play("shot-fizzle", p, sr.sortingOrder, width: .6f, share: true);
                Finish(1f);
                return;
            }
            if (life <= 0f) { Finish(1f); return; }
            Place();
        }
    }
}
