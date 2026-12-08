#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace ScholayGame
{
    public partial class BossAutopilot
    {
        // 远程 (主创 2026-12-08; Enemy.Ranged.cs, EnemyShot), after the charges: a shooter stands still through its wind-up with
        // its aim line on the floor, fires its volley, and each shot flies down the line at its own speed and hurts the hero
        // standing in it. A jump clears a shot, a roll lets it through, a precise 接招 stops it. The turret never walks and
        // holds its fire until the hero is on its line; the courier backs away from a hero who closes in. 双印守卫 puts a red
        // seal under the hero and a blue one where the hero has got to, both coming down with its stamps, and a hit out of
        // the wind-up takes them away. Shooters wait their turn (enemy.attackSlots); enemy.shotCooldown 0 turns shooting off;
        // the developer panel spawns one; the campaign bot keeps out of the shots.
        static readonly FieldInfo EnemyShotWait = typeof(Enemy).GetField("shotCd", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo BotSkillAt = typeof(CampaignBot).GetField("nextSkill", BindingFlags.NonPublic | BindingFlags.Instance);

        /// It shoots at its next chance and never swings.
        static void ShootNow(Enemy e) { Ready(e, false); EnemyShotWait.SetValue(e, 0f); }

        static EnemyShot ShotOf(Enemy e) => EnemyShot.All.FirstOrDefault(s => s && s.enabled && s.Owner == e);

        /// Seconds until the shot's front reaches the hero (0 once it is there).
        static float Arrives(EnemyShot s, PlayerController p) => Mathf.Max(0f, (p.X - s.X) * s.Direction - EnemyShot.HalfWidth) / s.Speed;

        /// One volley as it went: seconds in each part, the first shot's speed, what happened to the hero.
        sealed class Volley
        {
            public float windup, strike, rest, speed;
            public bool marked, still = true;
            public int fired, lost;
        }

        /// Follows a volley from the wind-up (waiting for one to start) to the end of the recovery and of its last shot.
        /// A frame counts for the state the shooter started it in.
        static IEnumerator FollowVolley(Enemy e, PlayerController p, Volley v)
        {
            yield return GameTime(() => e.State == EnemyState.Windup, 2f);
            if (e.State != EnemyState.Windup) yield break;
            v.marked = e.Aiming && e.Telegraph && e.Telegraph.enabled && ((AttackFootprint)EnemyMarked.GetValue(e)).Contains(p.X, p.Depth);
            int hp = p.Hp, fired = EnemyShot.Fired;
            float x = e.X, clock = 0f, firstX = 0f, firstT = 0f, lastX = 0f, lastT = 0f;
            EnemyShot first = null;
            var before = e.State;
            for (float t = 0f; t < 5f && e; t += Time.deltaTime)
            {
                yield return null;
                if (!e) yield break;
                clock += Time.deltaTime;
                switch (before)
                {
                    case EnemyState.Windup: v.windup += Time.deltaTime; v.still &= Mathf.Abs(e.X - x) < .001f; break;
                    case EnemyState.Strike: v.strike += Time.deltaTime; v.still &= Mathf.Abs(e.X - x) < .001f; break;
                    case EnemyState.Recover: v.rest += Time.deltaTime; break;
                }
                if (!first && EnemyShot.Fired == fired + 1 && ShotOf(e) is EnemyShot s) { first = s; firstX = lastX = s.X; firstT = lastT = clock; }
                else if (first && first.enabled) { lastX = first.X; lastT = clock; }
                if (before == EnemyState.Recover && e.State != EnemyState.Recover && !ShotOf(e)) break;
                before = e.State;
            }
            v.fired = EnemyShot.Fired - fired;
            v.speed = lastT > firstT ? Mathf.Abs(lastX - firstX) / (lastT - firstT) : 0f;
            v.lost = hp - p.Hp;
        }

        /// A shooter fires one shot at a hero standing in its line, `gap` away; returns the shot once it is out.
        bool aimPictured;

        IEnumerator FirstShot(LevelDirector d, PlayerController p, EnemyDef def, float gap, EnemyShot[] got)
        {
            yield return Settled(d, p);
            p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var e = d.SpawnCampaignEnemy(def, 8f + gap, 1.5f);
            ShootNow(e);
            got[0] = null;
            float aiming = 0f;
            for (float t = 0f; t < 3f && e && !(got[0] = ShotOf(e)); t += Time.deltaTime)
            {
                if (e.State == EnemyState.Windup) aiming += Time.deltaTime;
                if (!aimPictured && aiming >= .3f) { aimPictured = true; Capture("ranged-aim-warning"); }   // the aim line, once
                yield return null;
            }
        }

        IEnumerator RangedChecks(LevelDirector d, PlayerController p)
        {
            float cooldown = Enemy.ShotCooldown, armor = Enemy.WindupArmor, poise = Enemy.ElitePoise;
            int slots = Enemy.AttackSlots;
            var defs = Campaign.AllEnemies().GroupBy(e => e.prefix).ToDictionary(g => g.Key, g => g.First());

            // ---- who shoots: grunts and elites of the campaign, and nobody else
            var strangers = Enemy.Shots.Keys.Where(id => !defs.TryGetValue(id, out var def) || def.tier == EnemyTier.Boss).ToList();
            Check(Enemy.Shots.Count > 0 && strangers.Count == 0,
                $"ranged: {string.Join(", ", Enemy.Shots.Keys)} shoot" + (strangers.Count > 0 ? "  NOT A CAMPAIGN GRUNT OR ELITE " + string.Join(", ", strangers) : ""));

            // ---- their effects: every clip a shot flies or bursts as (and the glint and muzzle flash) is in Resources/FxLib,
            //      and each frame comes back by its name, as on a co-op guest (LanVisual.Resolve → FxClip.Resolve)
            var clipIds = Enemy.Shots.Values.Where(s => s.kind == Enemy.ShotKind.Bolt).SelectMany(s => new[] { s.fly, s.burst })
                .Concat(new[] { "draw-glint", "fx-muzzle" }).Distinct().ToList();
            var unresolved = clipIds.Where(id =>
            {
                var clip = FxClip.Get(id);
                return clip == null || clip.frames.Length == 0 || clip.frames.Any(f => FxClip.Resolve(f.name) != f);
            }).ToList();
            Check(unresolved.Count == 0, $"ranged effects: {clipIds.Count} clips load and resolve by frame name ({string.Join(", ", clipIds)})" +
                (unresolved.Count > 0 ? "  MISSING OR UNRESOLVED " + string.Join(", ", unresolved) : ""));

            // ---- each shooter: wind-up, volley, shot speed, a hit, recovery, as its table row says
            foreach (var row in Enemy.Shots.Where(r => r.Value.kind == Enemy.ShotKind.Bolt))
            {
                if (!defs.TryGetValue(row.Key, out var def)) continue;
                var spec = row.Value;
                yield return Settled(d, p);
                p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
                float gap = Mathf.Clamp(spec.keep > 0f ? spec.keep : 4f, 3f, spec.range - 1f);
                var e = d.SpawnCampaignEnemy(def, 8f + gap, 1.5f);
                ShootNow(e);
                var v = new Volley();
                yield return FollowVolley(e, p, v);
                Check(e.CanShoot && v.marked && v.still && Mathf.Abs(v.windup - spec.windup) < .03f && v.fired == spec.count &&
                      Mathf.Abs(v.speed - spec.speed) < .1f && v.lost > 0 && Mathf.Abs(v.rest - spec.recover) < .03f,
                    $"{row.Key}: aims {v.windup:0.00} s standing still with the line on the hero ({v.marked}), fires {v.fired} " +
                    $"(over {v.strike:0.00} s), the shot flies {v.speed:0.0} a second and hurts the hero (-{v.lost}), stands {v.rest:0.00} s " +
                    $"(table: {spec.windup:0.0#} s, {spec.count} at {spec.speed:0.#} a second, {spec.recover:0.0#} s; still {v.still})");
            }

            var courier = defs["courier"];
            var turret = defs["armturret"];
            var got = new EnemyShot[1];

            // ---- a jump clears a shot: the hero in the air as it passes takes nothing, the shot flies on
            yield return FirstShot(d, p, courier, 6f, got);
            var js = got[0];
            int hp = p.Hp;
            bool jumped = false;
            float over = -1f;
            for (float t = 0f; t < 3f && js && js.enabled; t += Time.deltaTime)
            {
                if (!jumped && Arrives(js, p) <= .3f) { jumped = true; p.autoJumpPress = true; }
                yield return null;
                if (js && over < 0f && (js.X - p.X) * js.Direction > 0f) over = p.Body.height;
                if (over >= 0f && js && (js.X - p.X) * js.Direction > 1f) break;
            }
            bool flewOn = js && js.enabled;
            Check(jumped && over >= AttackFootprint.ClearHeight && p.Hp == hp && flewOn && js.Height < AttackFootprint.ClearHeight,
                $"courier: a hero jumping over its shot ({over:0.00} high as it passes, it flies {(js ? js.Height : 0f):0.00} high) " +
                $"takes nothing (-{hp - p.Hp}) and the shot flies on ({flewOn})");

            // ---- a roll lets a shot through
            yield return FirstShot(d, p, turret, 5f, got);
            var rs = got[0];
            hp = p.Hp;
            bool rolled = false, passed = false;
            for (float t = 0f; t < 3f && rs && rs.enabled; t += Time.deltaTime)
            {
                if (!rolled && Arrives(rs, p) <= .06f) { rolled = true; p.autoMove = new Vector2(-rs.Direction, 0f); p.autoDodgePress = true; }
                yield return null;
                if (rs && (rs.X - p.X) * rs.Direction > .8f) { passed = true; break; }
            }
            p.autoMove = Vector2.zero;
            Check(rolled && passed && p.Hp == hp,
                $"armturret: a hero rolling through its shot takes nothing (-{hp - p.Hp}) and the shot goes through ({passed})");

            // ---- a precise 接招 as it arrives stops it: no damage, the shot bursts on the hero
            yield return FirstShot(d, p, courier, 6f, got);
            var cs = got[0];
            int caught = p.PreciseCatches;
            hp = p.Hp;
            // K goes down so that the stance forms (HoldMeleeSeconds later, a frame after the press) mid-window as it arrives
            float lead = PlayerController.HoldMeleeSeconds + PlayerController.CatchWindow * .5f + 1f / 60f;
            bool pressed = false, beyond = false;
            for (float t = 0f; t < 3f && cs && cs.enabled; t += Time.deltaTime)
            {
                if (!pressed && Arrives(cs, p) <= lead) { pressed = true; p.autoMeleePress = true; p.autoMeleeHeld = true; }
                yield return null;
                beyond |= cs && (cs.X - p.X) * cs.Direction > .5f;
            }
            p.autoMeleeHeld = false;
            Check(p.PreciseCatches == caught + 1 && p.Hp == hp && !(cs && cs.enabled) && !beyond,
                $"courier: a precise 接招 as its shot arrives takes nothing (-{hp - p.Hp}) and stops it (caught {p.PreciseCatches - caught}, " +
                $"flew past: {beyond})");

            // ---- the turret never walks, and holds its fire until the hero is on its line
            yield return Settled(d, p);
            p.Teleport(8f, 2.3f, 1f); d.SnapCamera();
            var tu = d.SpawnCampaignEnemy(turret, 13f, 1.5f);
            ShootNow(tu);
            float tx = tu.X;
            bool early = false;
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) { yield return null; early |= tu.Aiming; }
            p.Teleport(8f, 1.6f, 1f);
            yield return GameTime(() => tu.Aiming, .5f);
            bool aims = tu.Aiming;
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            Check(!early && aims && Mathf.Abs(tu.X - tx) < .001f,
                $"armturret: holds its fire with the hero .8 off its line (fired: {early}), aims once the hero steps onto it ({aims}), " +
                $"never walks (moved {Mathf.Abs(tu.X - tx):0.000})");

            // ---- the courier backs away from a hero who closes in
            yield return Settled(d, p);
            p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var co = d.SpawnCampaignEnemy(courier, 13f, 1.5f);
            Ready(co, false);
            EnemyShotWait.SetValue(co, 99f);
            yield return null;
            p.Teleport(10.5f, 1.5f, 1f);
            float near = co.X - p.X;
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
            float away = co.X - p.X;
            Check(away > near + .8f, $"courier: backs away from a hero who closes in ({near:0.0} → {away:0.0} in 1.5 s; keeps {Enemy.Shots["courier"].keep:0.#})");

            // ---- 双印守卫: a red seal under the hero, a blue one where the hero has got to, both down with the stamps
            var seal = defs["twinseal"];
            var ss = Enemy.Shots["twinseal"];
            yield return Settled(d, p);
            p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var tw = d.SpawnCampaignEnemy(seal, 12f, 1.5f);
            ShootNow(tw);
            yield return GameTime(() => tw.State == EnemyState.Windup, 2f);
            p.Teleport(9.5f, 2.5f, 1f);
            var seals = new List<(float x, float depth)>();
            var seen = new HashSet<Hazard>();
            int fired0 = Hazard.Fired, firedAt = -1;
            float slam = -1f, clock2 = 0f, lastGone = -1f;
            hp = p.Hp;
            bool down = false;
            for (float t = 0f; t < 3f && tw; t += Time.deltaTime)
            {
                yield return null;
                clock2 += Time.deltaTime;
                foreach (var h in Hazard.All) if (h && h.Owner == tw && seen.Add(h)) seals.Add((h.X, h.Depth));
                if (slam < 0f && tw.State == EnemyState.Strike) slam = clock2;
                if (Hazard.Fired - fired0 >= 2 && firedAt < 0) { firedAt = Hazard.Fired - fired0; lastGone = clock2; }
                down |= p.State == PlayerState.Down;
                if (tw.State == EnemyState.Chase) break;
            }
            bool placed = seals.Count == 2 && Mathf.Abs(seals[0].x - 8f) < .01f && Mathf.Abs(seals[0].depth - 1.5f) < .01f &&
                          Mathf.Abs(seals[1].x - 9.5f) < .01f && Mathf.Abs(seals[1].depth - 2.5f) < .01f;
            Check(placed && slam >= 0f && lastGone >= 0f && lastGone - slam < .05f && down && hp > p.Hp,
                $"twinseal: seals at {string.Join(", ", seals.Select(s => $"({s.x:0.0}, {s.depth:0.0})"))} (the hero at (8, 1.5), then " +
                $"(9.5, 2.5)), both down {(lastGone - slam):0.00} s after its stamps (wind-up {ss.windup:0.0#} s), knock the hero down ({down}, -{hp - p.Hp})");

            // ---- a hit out of the wind-up takes the seals away
            yield return Settled(d, p);
            Enemy.ElitePoise = 0f;   // no poise meter: a heavy hit stops it
            p.Teleport(8f, 1.5f, 1f);
            var tw2 = d.SpawnCampaignEnemy(seal, 12f, 1.5f);
            ShootNow(tw2);
            yield return GameTime(() => tw2.State == EnemyState.Windup, 2f);
            yield return null;
            int pendingBefore = Hazard.All.Count(h => h && h.Owner == tw2);
            fired0 = Hazard.Fired;
            tw2.TakeHit(Hit(tw2, HitType.Heavy));
            for (float t = 0f; t < 1.2f; t += Time.deltaTime) yield return null;
            int left = Hazard.All.Count(h => h && h.Owner == tw2);
            Enemy.ElitePoise = poise;
            Check(pendingBefore == 1 && left == 0 && Hazard.Fired == fired0,
                $"twinseal: hit out of its wind-up, the red seal goes ({pendingBefore} → {left}), no blue one follows, nothing comes down " +
                $"({Hazard.Fired - fired0})");

            // ---- it waits its turn: with enemy.attackSlots 1 taken by a grunt's swing, a ready shooter does not aim
            yield return Settled(d, p);
            Enemy.AttackSlots = 1;
            p.Teleport(8f, 1.5f, 1f);
            var grunt = Campaign.Chapters[0].mobs[0];
            var swinger = d.SpawnCampaignEnemy(grunt, 9.2f, 1.5f);
            Ready(swinger, true);
            yield return null;
            var waiting = d.SpawnCampaignEnemy(courier, 13f, 1.5f);
            ShootNow(waiting);
            yield return null;
            yield return null;
            Check(!swinger.CanShoot && swinger.State == EnemyState.Windup && !waiting.Aiming,
                $"enemy.attackSlots 1: a shooter waits while a grunt swings at the hero (grunt {swinger.State}, courier {waiting.State})");
            Enemy.AttackSlots = slots;

            // ---- enemy.shotCooldown 0: nobody shoots, and the turret walks like any grunt
            yield return Settled(d, p);
            Enemy.ShotCooldown = 0f;
            p.Teleport(8f, 1.5f, 1f);
            var calm = d.SpawnCampaignEnemy(turret, 13f, 1.5f);
            ShootNow(calm);
            float cx = calm.X;
            bool shot = false;
            for (float t = 0f; t < .8f; t += Time.deltaTime) { yield return null; shot |= calm && calm.Aiming; }
            Enemy.ShotCooldown = cooldown;
            Check(!shot && Mathf.Abs(calm.X - cx) > .05f,
                $"enemy.shotCooldown 0: a ready turret does not shoot ({shot}) and walks ({Mathf.Abs(calm.X - cx):0.00} in .8 s)");

            // ---- the developer panel's button (DevApi foe)
            yield return Settled(d, p);
            string said = DevApi.Handle("/api/do", new Dictionary<string, string> { { "a", "foe" }, { "k", "twinseal" } });
            var spawned = Enemy.All.FirstOrDefault(x => x && x.Alive && x.clipPrefix == "twinseal");
            Check(spawned && spawned.CanShoot && said.Contains("\"ok\":true"),
                $"developer panel: 双印守卫 · 盖印 puts a twinseal in front of the hero ({said}{(spawned ? $", at {spawned.X - p.X:0.0} from the hero" : "")})");

            // ---- the campaign bot (CampaignBot.Collect): sees the aim line and the shots, keeps out of them
            yield return Settled(d, p);
            Enemy.WindupArmor = 1f;   // its own shots do not stop the wind-ups it is to dodge
            Enemy.ElitePoise = 0f;
            var bot = new CampaignBot(p);
            // no skills: a heavy one knocks a shooter out of its aim, and this is about keeping out of the shots
            BotSkillAt.SetValue(bot, float.MaxValue);
            var shooters = new[] { ("courier", 5f), ("armturret", 4f), ("twintank", 4f) };
            int volleys = 0, hits = 0;
            var told = new List<string>();
            foreach (var (id, gap) in shooters)
            {
                yield return Settled(d, p);
                bot.Release();
                p.Teleport(8f, 1.5f, 1f);
                var s = d.SpawnCampaignEnemy(defs[id], 8f + gap, 1.5f);
                s.maxHp = s.hp = 1000000;
                ShootNow(s);
                int before = EnemyShot.Fired, life = p.Hp, stuns = 0;
                var was = s.State;
                for (float t = 0f; t < 5f && s; t += Time.deltaTime)
                {
                    bot.Tick();
                    yield return null;
                    if (s.State == EnemyState.Stun && was != EnemyState.Stun) stuns++;
                    was = s.State;
                    if (EnemyShot.Fired == before && s.State == EnemyState.Chase) EnemyShotWait.SetValue(s, 0f);   // a stunned one tries again
                    if (EnemyShot.Fired > before && !s.Aiming && !ShotOf(s)) break;
                }
                int fired = EnemyShot.Fired - before;
                if (fired > 0) volleys++;
                if (p.Hp < life) hits++;
                told.Add($"{id} from {gap:0.#}: {fired} shots, -{life - p.Hp}" + (stuns > 0 ? $", stunned {stuns}×" : ""));
            }
            bot.Release();
            Enemy.WindupArmor = armor;
            Enemy.ElitePoise = poise;
            Check(volleys == shooters.Length && hits == 0,
                $"campaign bot: {volleys} of {shooters.Length} shooters fire at it, {hits} hit it ({string.Join("; ", told)}; dodges {bot.Dodges})");
            yield return Settled(d, p);
        }
    }
}
#endif
