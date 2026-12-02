using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Player projectile on the depth floor. Horizontal shots fly along a depth line (pellets may drift
    /// across lines); air shots fly diagonally down and stop where they reach the floor.
    /// Hits enemies whose depth differs by at most `depthTolerance` and whose body overlaps in x and height.
    /// The pellets of one shotgun shot. A bullet status (chamber / special round) lands once per enemy per volley,
    /// not once per pellet.
    public class ShotVolley
    {
        public readonly HashSet<Enemy> statused = new HashSet<Enemy>();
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
        Element element;
        StatusDef status;
        int statusStacks;
        float procCoef;
        ShotVolley volley;
        CampTrainingRange.Shell rangeShell;
        bool hitDummy;
        bool renewVajra;
        readonly HashSet<Enemy> done = new HashSet<Enemy>();
        List<(Enemy enemy, float entry)> contacts;
        SpriteRenderer sr;
        bool showTracer;
        Vector2 tracerOrigin;

        internal static float ReachMultiplier(float power) => 1f + .5f * Mathf.Clamp01(power - 1f);

        internal static float DownAngle(float power) =>
            Mathf.Atan(Mathf.Tan(PlayerController.AirShotAngle * Mathf.Deg2Rad) / ReachMultiplier(power)) * Mathf.Rad2Deg;

        public static Shot Spawn(CharacterDef def, float x, float depth, float height, float facing,
                                 float depthDrift, bool angledDown, float tolerance, float power = 1f, HitType? typeOverride = null,
                                 ICombatant owner = null, DamageSource source = DamageSource.Weapon, Element element = Element.None,
                                 StatusDef status = null, int statusStacks = 0, float procCoef = 1f, int extraPierce = 0, Color? tint = null,
                                 ShotVolley volley = null, float liftDeg = 0f, float speedMul = 1f, float rangeMul = 1f, float drag = 0f,
                                 ICombatant attacker = null)
        {
            var go = new GameObject("shot");
            var s = go.AddComponent<Shot>();
            s.sr = go.AddComponent<SpriteRenderer>();
            s.sr.sprite = SpriteFactory.Get(def.shotSprite);
            s.showTracer = def.shotSprite == SpriteFactory.Kind.ShotTracer;
            s.tracerOrigin = new Vector2(x, DepthBody.FloorY + depth * DepthBody.DepthToScreen + height);
            s.sr.color = s.showTracer ? Color.white : (tint ?? def.shotColor);
            go.transform.localScale = Vector3.one * def.shotScale * (power > 1f ? 1.6f : 1f);
            var art = GameSprites.Get(def.shotArt);
            if (art)
            {   // drawn projectile: the arrow keeps its own colours, the white pellets / orbs take the tint
                s.sr.sprite = art;
                if (def.ThrowsBall) s.sr.color = Color.white;
                if (def.shotArt == "shot-arrow" && tint == null) s.sr.color = Color.white;
                go.transform.localScale = Vector3.one * (def.shotArtLength / art.bounds.size.x) * (power > 1f ? 1.6f : 1f);
            }
            s.x = x; s.depth = depth; s.h = height; s.tolerance = tolerance; s.angled = angledDown;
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
                float a = PlayerController.AirShotAngle * Mathf.Deg2Rad;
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
            s.hit = new HitInfo { type = typeOverride ?? def.hit, dirX = facing, knock = def.knock, shake = def.shake,
                chargePower = power > 1f ? power : 0f };
            s.renewVajra = def.shotSprite == SpriteFactory.Kind.FistWave;
            s.Place();
            LanVisual.Track(s);
            Alive++;
            return s;
        }

        void OnDestroy()
        {
            Alive--;
            if (rangeShell != null) rangeShell.pending--;
        }

        void Place(float stepFraction = 1f)
        {
            var tip = new Vector3(x, DepthBody.FloorY + depth * DepthBody.DepthToScreen + h, 0);
            transform.position = Vector3.Lerp(transform.position, tip, stepFraction);
            var v = new Vector2(vx, vh + depthRate * DepthBody.DepthToScreen);
            if (waveAmplitude != 0f) v.y += waveAmplitude * Mathf.Abs(vx) * 2.25f * Mathf.Cos(wavePhase);
            transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
            if (cell != null)
            {
                // The final atlas cell is just the head. Uncover the wake after clearing the hand or bore.
                var travelled = (Vector2)transform.position - tracerOrigin;
                sr.sprite = cell.Frame(travelled.sqrMagnitude < cell.TailReach * cell.TailReach ? cell.Count :
                    Mathf.FloorToInt((Time.time - cellBorn) * cell.Fps) % cell.Count);
            }
            else if (showTracer)
            {
                // Keep a readable length of the path behind each pellet, starting at the muzzle.
                float length = waveAmplitude != 0f ? .42f : Mathf.Min(3.1f, v.magnitude * 0.16f);
                float travelled = Vector2.Distance(tracerOrigin, transform.position);
                transform.localScale = new Vector3(Mathf.Min(length, travelled), 1f, 1f);
            }
            sr.sortingOrder = 1000 - Mathf.RoundToInt(depth * 100f) + 6;
        }

        void Finish(float stepFraction)
        {
            if (!showTracer) { Destroy(gameObject); return; }
            Place(stepFraction);
            // Keep the same renderer (and LAN visual ID) at the impact point after damage ends.
            gameObject.AddComponent<FxParticle>().FadeInPlace(sr, 0.09f, 0.30f);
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
                done.Add(e);
                var info = hit;
                float contactX = Mathf.Lerp(x0, x, entryFraction);
                float contactDepth = Mathf.Lerp(depth0, depth, entryFraction);
                float contactHeight = Mathf.Lerp(h0, h, entryFraction);
                info.point = new Vector3(contactX, DepthBody.FloorY + contactDepth * DepthBody.DepthToScreen + contactHeight, 0f);
                // one resolution path for every hit (SYSTEMS.md): stats, crit, statuses, events, item triggers
                if (info.chargePower > 1f)
                    info.chargeAccent = volley == null || (volley.chargedContacts ??= new HashSet<Enemy>()).Add(e);
                var result = DamageSystem.Deal(new DamagePacket
                {
                    attacker = attacker, owner = owner, source = source, element = element, min = dmgMin, max = dmgMax,
                    procCoef = procCoef, reaction = info, statusStacks = statusStacks,
                    rolledCrit = volley?.critical, critDamageBonus = volley?.critDamageBonus ?? 0f,
                    status = status != null && (volley == null || volley.statused.Add(e)) ? status : null,
                }, e);
                if (renewVajra && result.damage > 0 && owner is PlayerController player && player.Kit is BuckKit buck)
                {
                    buck.ExtendFromStrike();
                    renewVajra = false;
                }
                if (rangeShell != null && e.PracticeDummy && result.damage > 0)
                {
                    rangeShell.Hit(e.PracticeDummy, result, !hitDummy);
                    hitDummy = true;
                }
                // A charged projectile travels its full path, regardless of how many bodies it crosses.
                if (info.chargePower <= 1f && --pierceLeft <= 0)
                {
                    Finish(entryFraction);
                    return;
                }
            }
            if (hitFloor || (angled && h <= 0f))
            {   // reached the floor: little puff, no damage beyond what the path already hit
                var p = new Vector3(x, DepthBody.FloorY + depth * DepthBody.DepthToScreen, 0);
                if (cell != null)
                {
                    RhinoEelFx.Hit(p, vx, Floor.Order(depth) + 4, ground: true);
                    GameAudio.EelFloor(p.x);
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
