#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // 挨打不泛白 (主创 12-20): do hitfilm k=<dir> films a grunt, an elite, a boss, the heroes and 雅美's owls being struck,
    // then an elite struck all through its wind-up. Nobody may turn white in the first ones ("hit-…"); the last one must
    // still show its red flash ("struck-windup"). The LAN windup scenario runs the same stage on two machines.
    internal sealed partial class WindupFilm
    {
        internal static IEnumerator StageHits(LevelDirector level, Action<string> say)
        {
            bool paused = Enemy.AiPaused, god = Dev.God;
            Dev.SetGod(false);
            Enemy.AiPaused = true;
            var lead = level.Player;
            var all = FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Where(h => h.gameObject.activeSelf).OrderBy(h => h.CharIndex).ToArray();
            bool solo = !LanSession.Active;
            void Only(PlayerController one) { if (solo) foreach (var h in all) h.gameObject.SetActive(h == one); }
            foreach (var h in all) h.ClearFollowers();
            float centre = Mathf.Clamp(18f, LevelDirector.PlayerMinX + 6f, LevelDirector.PlayerMaxX - 8f);
            void Place() { float x = centre; foreach (var h in all) { h.Teleport(x, 2f, 1f); x -= 1.4f; } }

            void Strike(Enemy e, int n)
            {   // through DamageSystem, which also tells the guests
                var hit = new HitInfo { type = HitType.Light, dirX = 1f, knock = .3f, point = e.Center, big = n == 4 };
                if (n % 2 == 1) { hit.meleeStyle = MeleeStyle.Fist; hit.meleeFinisher = n == 3; }
                if (n == 5) hit.tick = true;   // a burn's or a bleed's tick
                DamageSystem.Deal(new DamagePacket
                {
                    attacker = lead, owner = lead, source = n == 5 ? DamageSource.Status : DamageSource.Effect, min = 1, max = 1,
                    rolledCrit = n == 4, reaction = hit,
                }, e);
            }

            Only(lead);
            foreach (string who in new[] { "grunt", "elite", "boss" })
            {
                level.ClearEnemies(); Place();
                yield return new WaitForSeconds(.4f);
                var e = who == "boss" ? level.SpawnBoss(lead.X + 2.6f, 2f, "prince") : Spawn(level, who == "elite" ? "twintether" : "rusher", 2.4f, lead);
                e.maxHp = e.hp = 100000;
                yield return new WaitForSeconds(1.2f);
                say("hit-" + who);
                for (int n = 0; n < 6; n++) { Strike(e, n); yield return new WaitForSeconds(.4f); }
                if (!solo || who == "grunt") continue;
                say("hit-fight-" + who);   // the hero's own blows, with their sounds: what is left to see without the white
                lead.Teleport(e.X - 1.1f, 2f, 1f);
                for (float t = 0f, next = 0f; t < 4.5f; t += Time.deltaTime)
                {
                    if (t < 3f) { if (t >= next) { lead.autoMeleePress = true; next = t + .2f; } }
                    else lead.autoFire = true;
                    yield return null;
                }
                lead.autoFire = false;
                yield return new WaitForSeconds(.5f);
            }
            level.ClearEnemies();
            foreach (var h in all)
            {
                Only(h); Place(); h.Teleport(centre, 2f, 1f);
                say("settle");
                yield return new WaitForSeconds(.8f);
                say("hit-" + h.Def.id);
                for (int n = 0; n < 2; n++)
                {
                    h.TakeHit(1, h.X + 1f, false);
                    yield return new WaitForSeconds(1.5f);
                }
                h.ApplyDamage(1, new HitInfo { tick = true }, null);
                yield return new WaitForSeconds(.4f);
                ((ICombatant)h).Heal(3);
                if (h.Kit is not YamiKit) continue;
                var owls = Enumerable.Range(0, 3).Select(i => Summon.Spawn(h, YamiKit.Flock, i)).ToArray();
                yield return new WaitForSeconds(1f);
                say("hit-owl");
                for (int n = 0; n < 4; n++) { foreach (var owl in owls) owl.ApplyDamage(1, new HitInfo(), null); yield return new WaitForSeconds(.5f); }
                foreach (var owl in owls) if (owl) owl.Despawn();
            }
            Only(lead); Place();
            Dev.SetGod(true);
            say("struck-windup");
            var foe = Spawn(level, "twintether", 1.6f, lead);
            foe.maxHp = foe.hp = 100000;
            Enemy.AiPaused = false;
            SetFloat(foe, "attackCd", 0f);
            float until = Time.time + 8f;
            while (Time.time < until && foe && !(foe.WindupFlashes > 0 && foe.State != EnemyState.Windup))
            {
                if (foe.State == EnemyState.Windup) Strike(foe, 0);
                yield return new WaitForSeconds(.07f);
            }
            Enemy.AiPaused = true;
            yield return new WaitForSeconds(.6f);
            level.ClearEnemies();
            say("end");
            if (solo) foreach (var h in all) h.gameObject.SetActive(true);
            Enemy.AiPaused = paused; Dev.SetGod(god);
        }

        /// What went wrong on this machine, null when nothing did.
        internal string HitFault()
        {
            foreach (var (name, s) in steps)
                if (name.StartsWith("hit-", StringComparison.Ordinal) && s.white + s.red > 0) return $"{name} turned white {s.white}, red {s.red}";
            return steps.TryGetValue("struck-windup", out var w) && w.red > 0 && w.white == 0 ? null : "the struck elite's wind-up flash did not show red alone";
        }

        internal static bool SoloHits(LevelDirector level, string dir)
        {
            if (!level || !level.Player || string.IsNullOrEmpty(dir)) return false;
            var film = Begin(dir);
            if (!film) return false;
            film.StartCoroutine(film.HitRun(level));
            return true;
        }

        IEnumerator HitRun(LevelDirector level)
        {
            yield return StageHits(level, Step);
            Debug.Log($"[WindupFilm] struck: {HitFault() ?? "PASS, nobody turned white"}");
            End();
        }
    }
}
#endif
