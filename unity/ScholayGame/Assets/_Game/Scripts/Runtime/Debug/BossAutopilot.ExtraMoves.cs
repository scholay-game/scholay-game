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
        // 二周目小怪加招 (主创 2026-12-08: 「小怪加招 可以」; Enemy.Pounce.cs, Enemy.Hook.cs, Enemy.Spit.cs), after the ambush
        // checks: from the second playthrough on (enemy.extraMovesFrom) the 外骨骼跳跃者 pounces onto a circle marked under
        // the hero, the 拖索机 throws a hook down its depth line and drags the hero it catches to the front of the truck,
        // and the 显色巡检球 spits a glob of acid onto a circle marked under the hero. A first-playthrough spawn has none of
        // them; a hero who leaves the marked area is safe; a leaping hopper hit in the air falls; a spit stopped in its
        // wind-up takes its circle away, one already in the air still lands; each cooldown at 0 turns its move off; they
        // wait their turn (enemy.attackSlots); the developer panel spawns each; the campaign bot keeps out of their way.
        static readonly FieldInfo EnemyPounceWait = typeof(Enemy).GetField("pounceCd", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo EnemyHookWait = typeof(Enemy).GetField("hookCd", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo EnemySpitWait = typeof(Enemy).GetField("spitCd", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo HeroInvuln = typeof(PlayerController).GetField("invuln", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo HeroHitsSinceDown = typeof(PlayerController).GetField("hitsSinceDown", BindingFlags.NonPublic | BindingFlags.Instance);

        /// It uses its move at its next chance and never swings.
        static void MoveNow(Enemy e, FieldInfo wait) { Ready(e, false); wait.SetValue(e, 0f); }

        /// One move as it went: seconds in each part, how high it got, where it and the hero ended up, what the hero took.
        sealed class MoveRun
        {
            public float windup, strike, rest, peak, endX, endDepth, heroX, cooldown = -1f;
            public bool marked, still = true, knocked, hurt, gone;
            public string broke = "";   // what took it out of the move, if anything did
            public int lost;
        }

        /// Follows a move from its wind-up (waiting for one to start) to the end of its recovery, and on for `after`
        /// seconds (a spit's circle goes off during the recovery; a hero dragged in is still sliding). A frame counts for
        /// the state the enemy started it in.
        static IEnumerator FollowMove(Enemy e, PlayerController p, MoveRun m, System.Func<bool> marks, float after = 0f)
        {
            yield return GameTime(() => e.State == EnemyState.Windup, 2f);
            if (e.State != EnemyState.Windup) yield break;
            m.marked = marks();
            int hp = p.Hp;
            float x = e.X;
            var before = e.State;
            for (float t = 0f; t < 4f && e; t += Time.deltaTime)
            {
                yield return null;
                if (!e) { m.gone = true; yield break; }
                if (before == EnemyState.Windup && e.State != EnemyState.Windup && e.State != EnemyState.Strike && m.broke == "") m.broke = $"{e.State} after {m.windup:0.00} s";
                switch (before)
                {
                    case EnemyState.Windup: m.windup += Time.deltaTime; m.still &= Mathf.Abs(e.X - x) < .001f; break;
                    case EnemyState.Strike: m.strike += Time.deltaTime; m.peak = Mathf.Max(m.peak, e.Height); break;
                    case EnemyState.Recover: m.rest += Time.deltaTime; m.endX = e.X; m.endDepth = e.Depth; break;
                }
                m.knocked |= p.State == PlayerState.Down;
                m.hurt |= p.State == PlayerState.Hurt;
                if (before == EnemyState.Recover && e.State != EnemyState.Recover) { m.cooldown = (float)EnemyCooldown.GetValue(e); break; }
                before = e.State;
            }
            for (float t = 0f; t < after; t += Time.deltaTime)
            {
                yield return null;
                m.knocked |= p.State == PlayerState.Down;
                m.hurt |= p.State == PlayerState.Hurt;
            }
            m.lost = hp - p.Hp;
            m.heroX = p.X;
        }

        /// Settled, the hero's invulnerability after the last hit worn off (it would swallow the next move's damage) and its
        /// count of hits towards a knock-down back at 0.
        IEnumerator Fresh(LevelDirector d, PlayerController p)
        {
            yield return Settled(d, p);
            HeroInvuln.SetValue(p, 0f);
            HeroHitsSinceDown.SetValue(p, 0);   // a third hit in a row knocks a hero down, whatever it is
        }

        static bool Marks(Enemy e, PlayerController p) => ((AttackFootprint)EnemyMarked.GetValue(e)).Contains(p.X, p.Depth);

        static bool SpitMarks(Enemy e, PlayerController p) =>
            e.SpitCircle && e.SpitCircle.Warns(out var area, out _, out _) && area.Contains(p.X, p.Depth);

        IEnumerator ExtraMovesChecks(LevelDirector d, PlayerController p)
        {
            float pounceCd = Enemy.PounceCooldown, hookCd = Enemy.HookCooldown, spitCd = Enemy.SpitCooldown, armor = Enemy.WindupArmor;
            int slots = Enemy.AttackSlots, from = Enemy.ExtraMovesFrom;
            var defs = Campaign.AllEnemies().GroupBy(e => e.prefix).ToDictionary(g => g.Key, g => g.First());

            // ---- who: grunts (and, since 主创 12-21, the 双索 elite's hook) of the first two chapters, and nobody else
            var owners = Enemy.Pounces.Keys.Concat(Enemy.Hooks.Keys).Concat(Enemy.Spits.Keys).ToList();
            var early = Campaign.Chapters.Take(2).SelectMany(c => c.mobs.Append(c.elite)).Where(m => m != null).Select(m => m.prefix).ToHashSet();
            var strangers = owners.Where(id => !early.Contains(id)).ToList();
            Check(owners.Count == 4 && strangers.Count == 0,
                $"second-playthrough moves: {string.Join(", ", owners)}" + (strangers.Count > 0 ? "  NOT A CHAPTER 1–2 GRUNT " + string.Join(", ", strangers) : ""));

            // ---- their effects load and every frame comes back by its name, as on a co-op guest
            var clipIds = new[] { "hook-lash", "hook-bite", "acid-splash", "shot-acid", "hop-dust", "land-dust" };
            var unresolved = clipIds.Where(id =>
            {
                var clip = FxClip.Get(id);
                return clip == null || clip.frames.Length == 0 || clip.frames.Any(f => FxClip.Resolve(f.name) != f);
            }).ToList();
            Check(unresolved.Count == 0, $"second-playthrough effects: {clipIds.Length} clips load and resolve by frame name" +
                (unresolved.Count > 0 ? "  MISSING OR UNRESOLVED " + string.Join(", ", unresolved) : ""));

            var hopper = defs["hopper"]; var tether = defs["tether"]; var indicator = defs["indicator"];

            // ---- the playthrough decides (enemy.extraMovesFrom 2, the rule before 主创 12-21: none in the first, all in the
            // second); 1 (the default since) and 0
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f);
            Enemy.ExtraMovesFrom = 2;
            var first = new[] { d.SpawnCampaignEnemy(hopper, 14f, .8f, 1), d.SpawnCampaignEnemy(tether, 15f, 2.2f, 1), d.SpawnCampaignEnemy(indicator, 16f, 1.5f, 1) };
            var second = new[] { d.SpawnCampaignEnemy(hopper, 14f, .8f, 2), d.SpawnCampaignEnemy(tether, 15f, 2.2f, 2), d.SpawnCampaignEnemy(indicator, 16f, 1.5f, 2) };
            Enemy.ExtraMovesFrom = 1;
            var always = d.SpawnCampaignEnemy(hopper, 17f, 1.5f, 1);
            Enemy.ExtraMovesFrom = 0;
            var never = d.SpawnCampaignEnemy(tether, 17f, 2.2f, 3);
            Enemy.ExtraMovesFrom = from;
            bool none = !first[0].CanPounce && !first[1].CanHook && !first[2].CanSpit, all = second[0].CanPounce && second[1].CanHook && second[2].CanSpit;
            Check(none && all && always.CanPounce && !never.CanHook,
                $"playthroughs (enemy.extraMovesFrom 2): the first has none of the moves ({none}), the second all three ({all}); enemy.extraMovesFrom 1 gives them " +
                $"to the first ({always.CanPounce}), 0 takes them away ({!never.CanHook})");

            // ---- pounce: crouches still over the hero's circle, leaps through the air onto it, knocks the hero down
            var ps = Enemy.Pounces["hopper"];
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var h = d.SpawnCampaignEnemy(hopper, 12f, 1.5f, 2);
            MoveNow(h, EnemyPounceWait);
            var pm = new MoveRun();
            yield return FollowMove(h, p, pm, () => h.Pouncing && Marks(h, p));
            Check(pm.marked && pm.still && Mathf.Abs(pm.windup - ps.windup) < .03f && Mathf.Abs(pm.strike - ps.flight) < .03f &&
                  Mathf.Abs(pm.peak - ps.apex) < .1f && Mathf.Abs(pm.endX - 8f) < .05f && Mathf.Abs(pm.endDepth - 1.5f) < .05f &&
                  pm.knocked && pm.lost > 0 && Mathf.Abs(pm.rest - ps.recover) < .03f,
                $"hopper: crouches {pm.windup:0.00} s standing still over the circle under the hero ({pm.marked}), leaps {pm.strike:0.00} s " +
                $"{pm.peak:0.00} high, lands at ({pm.endX:0.00}, {pm.endDepth:0.00}) on the hero (8, 1.5), knocks it down ({pm.knocked}, " +
                $"-{pm.lost} health), stands {pm.rest:0.00} s{(pm.broke != "" ? ", BROKEN OFF: " + pm.broke : "")}{(pm.gone ? ", GONE" : "")} (table: {ps.windup:0.0#} s, {ps.flight:0.0#} s, {ps.apex:0.0#} high, {ps.recover:0.0#} s)");

            // ---- the hero steps out of the circle: it lands where the hero was and hits nobody
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var ho = d.SpawnCampaignEnemy(hopper, 12f, 1.5f, 2);
            MoveNow(ho, EnemyPounceWait);
            yield return GameTime(() => ho.State == EnemyState.Windup, 2f);
            p.Teleport(5.5f, 1.5f, 1f);
            var po = new MoveRun();
            yield return FollowMove(ho, p, po, () => true);
            Check(po.lost == 0 && !po.knocked && Mathf.Abs(ho.X - 8f) < .05f,
                $"hopper: lands where the hero stood (x {ho.X:0.00}) and misses the hero who stepped out (-{po.lost} health)");

            // ---- hit in the air: it falls out of its leap and the landing hurts nobody
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var ha = d.SpawnCampaignEnemy(hopper, 12f, 1.5f, 2);
            MoveNow(ha, EnemyPounceWait);
            int before = p.Hp;
            yield return GameTime(() => ha.State == EnemyState.Strike && ha.Height > .5f, 3f);
            bool airborne = ha.State == EnemyState.Strike && ha.Height > .5f;
            ha.TakeHit(Hit(ha, HitType.Light));
            var fell = ha.State;
            yield return GameTime(() => false, 1f);
            Check(airborne && (fell == EnemyState.Air || fell == EnemyState.Down) && !ha.Pouncing && p.Hp == before,
                $"hopper: a light hit in mid-leap ({airborne}) knocks it out of the air ({fell}), the hero takes nothing (-{before - p.Hp})");

            // ---- hook: winds up with its line marked, the hook flies, the hero is dragged to the front of the truck
            var hs = Enemy.Hooks["tether"];
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var t1 = d.SpawnCampaignEnemy(tether, 12.5f, 1.5f, 2);
            MoveNow(t1, EnemyHookWait);
            var hm = new MoveRun();
            bool landed = false;
            float pulledTo = 0f;
            yield return FollowMove(t1, p, hm, () => t1.Hooking && Marks(t1, p), .3f);
            landed = hm.hurt && hm.lost > 0;
            pulledTo = t1.X + t1.Facing * (t1.halfWidth + hs.stop);
            int share = Mathf.Max(1, Mathf.RoundToInt(t1.attackDamage * hs.share));
            Check(hm.marked && hm.still && Mathf.Abs(hm.windup - hs.windup) < .03f && landed && !hm.knocked && hm.lost <= share &&
                  Mathf.Abs(hm.heroX - pulledTo) < .35f && hm.cooldown >= 0f && hm.cooldown <= .31f,
                $"tether: winds up {hm.windup:0.00} s standing still with its line marked over the hero ({hm.marked}), hooks it (-{hm.lost} " +
                $"health of {share}, hurt {hm.hurt}, not knocked down {!hm.knocked}), drags it from 8 to {hm.heroX:0.00} (front of the truck " +
                $"{pulledTo:0.00}), swings again in {hm.cooldown:0.00} s (table: {hs.windup:0.0#} s, after {HookFollowUp:0.0#} s)");

            // ---- off the line: the hook flies past, nobody is dragged
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var t2 = d.SpawnCampaignEnemy(tether, 12.5f, 1.5f, 2);
            MoveNow(t2, EnemyHookWait);
            yield return GameTime(() => t2.State == EnemyState.Windup, 2f);
            p.Teleport(8f, 2.3f, 1f);
            var hm2 = new MoveRun();
            yield return FollowMove(t2, p, hm2, () => true, .3f);
            Check(hm2.lost == 0 && !hm2.hurt && Mathf.Abs(p.X - 8f) < .05f,
                $"tether: a hero who stepped off its line is neither hit nor dragged (-{hm2.lost} health, at {p.X:0.00})");

            // ---- spit: rocks back over a circle under the hero, the glob arcs onto it, the acid hurts (no knock-down)
            var ss = Enemy.Spits["indicator"];
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var s1 = d.SpawnCampaignEnemy(indicator, 12.5f, 1.5f, 2);
            MoveNow(s1, EnemySpitWait);
            int fired = Hazard.Fired;
            var sm = new MoveRun();
            bool kept = false;
            float lobbed = 0f, lobX = 0f;
            IEnumerator Watch()
            {
                for (float t = 0f; t < 3f; t += Time.deltaTime)
                {
                    kept |= s1 && s1.SpitCircle;
                    var lob = Object.FindAnyObjectByType<EnemyLob>();
                    if (lob) { lobbed += Time.deltaTime; lobX = lob.transform.position.x; }
                    yield return null;
                }
            }
            StartCoroutine(Watch());
            yield return FollowMove(s1, p, sm, () => SpitMarks(s1, p), .3f);
            bool on = kept && Mathf.Abs(lobX - 8f) < .2f;
            Check(sm.marked && sm.still && Mathf.Abs(sm.windup - ss.windup) < .03f && Mathf.Abs(lobbed - ss.flight) < .05f && on &&
                  Hazard.Fired > fired && sm.hurt && !sm.knocked && sm.lost > 0 && Mathf.Abs(sm.rest - ss.recover) < .03f,
                $"indicator: rocks back {sm.windup:0.00} s standing still ({sm.still}) over a circle under the hero ({sm.marked}, kept {kept}), the glob flies {lobbed:0.00} s " +
                $"and comes down at x {lobX:0.00} (hero 8), the circle goes off ({Hazard.Fired - fired}), the hero is hurt ({sm.hurt}, " +
                $"-{sm.lost} health, not knocked down {!sm.knocked}), it stands {sm.rest:0.00} s (table: {ss.windup:0.0#} s, {ss.flight:0.0#} s, {ss.recover:0.0#} s)");

            // ---- the hero steps out of the circle: the acid splashes on the floor and hurts nobody
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var s2 = d.SpawnCampaignEnemy(indicator, 12.5f, 1.5f, 2);
            MoveNow(s2, EnemySpitWait);
            fired = Hazard.Fired;
            yield return GameTime(() => s2.State == EnemyState.Windup, 2f);
            p.Teleport(5.5f, 1.5f, 1f);
            var sm2 = new MoveRun();
            yield return FollowMove(s2, p, sm2, () => true, .3f);
            Check(sm2.lost == 0 && Hazard.Fired > fired, $"indicator: the acid lands ({Hazard.Fired - fired}) beside a hero who stepped out (-{sm2.lost} health)");

            // ---- stopped in its wind-up: the circle goes with the spit; hit once the glob is out: it still lands
            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var s3 = d.SpawnCampaignEnemy(indicator, 12.5f, 1.5f, 2);
            MoveNow(s3, EnemySpitWait);
            fired = Hazard.Fired;
            before = p.Hp;
            yield return GameTime(() => s3.State == EnemyState.Windup, 2f);
            var early3 = s3.SpitCircle;
            s3.TakeHit(Hit(s3, HitType.Heavy));
            yield return GameTime(() => false, 1.3f);
            bool gone = !early3 || !early3.Pending;
            Check(gone && Hazard.Fired == fired && p.Hp == before,
                $"indicator: a heavy hit in its wind-up takes the circle away ({gone}, went off {Hazard.Fired - fired}, -{before - p.Hp} health)");

            yield return Fresh(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var s4 = d.SpawnCampaignEnemy(indicator, 12.5f, 1.5f, 2);
            MoveNow(s4, EnemySpitWait);
            fired = Hazard.Fired;
            before = p.Hp;
            yield return GameTime(() => s4.State == EnemyState.Strike && s4.Spitting, 2f);
            bool released = s4.State == EnemyState.Strike;
            s4.TakeHit(Hit(s4, HitType.Heavy));
            yield return GameTime(() => false, 1f);
            Check(released && Hazard.Fired > fired && p.Hp < before,
                $"indicator: hit after the glob is out ({released}), the acid still lands ({Hazard.Fired - fired}, -{before - p.Hp} health)");

            // ---- each cooldown at 0 turns its move off
            yield return Fresh(d, p);
            Enemy.PounceCooldown = Enemy.HookCooldown = Enemy.SpitCooldown = 0f;
            p.Teleport(8f, 1.5f, 1f);
            var calm = new[] { d.SpawnCampaignEnemy(hopper, 12f, 1.5f, 2), d.SpawnCampaignEnemy(tether, 12.5f, 1.5f, 2), d.SpawnCampaignEnemy(indicator, 3.5f, 1.5f, 2) };
            MoveNow(calm[0], EnemyPounceWait); MoveNow(calm[1], EnemyHookWait); MoveNow(calm[2], EnemySpitWait);
            bool moved = false;
            for (float t = 0f; t < .6f; t += Time.deltaTime) { yield return null; moved |= calm.Any(c => c && (c.Pouncing || c.Hooking || c.Spitting)); }
            Enemy.PounceCooldown = pounceCd; Enemy.HookCooldown = hookCd; Enemy.SpitCooldown = spitCd;
            Check(!moved, $"enemy.pounceCooldown, hookCooldown, spitCooldown 0: none of the three moves comes (moved: {moved})");

            // ---- they wait their turn: with enemy.attackSlots 1 taken by a grunt's swing, a ready hopper does not crouch
            yield return Fresh(d, p);
            Enemy.AttackSlots = 1;
            p.Teleport(8f, 1.5f, 1f);
            var swinger = d.SpawnCampaignEnemy(Campaign.Chapters[0].mobs[0], 9.2f, 1.5f, 1);
            Ready(swinger, true);
            yield return null;
            var waiting = d.SpawnCampaignEnemy(hopper, 12f, 1.5f, 2);
            MoveNow(waiting, EnemyPounceWait);
            yield return null;
            yield return null;
            Check(swinger.State == EnemyState.Windup && !waiting.Pouncing,
                $"enemy.attackSlots 1: a hopper waits while a grunt swings at the hero (grunt {swinger.State}, hopper {waiting.State})");
            Enemy.AttackSlots = slots;

            // ---- the developer panel's buttons (DevApi foe, second playthrough)
            foreach (var (id, has) in new (string, System.Func<Enemy, bool>)[] { ("hopper", e => e.CanPounce), ("tether", e => e.CanHook), ("indicator", e => e.CanSpit) })
            {
                yield return Fresh(d, p);
                string said = DevApi.Handle("/api/do", new Dictionary<string, string> { { "a", "foe" }, { "k", id }, { "v", "2" } });
                var spawned = Enemy.All.FirstOrDefault(x => x && x.Alive && x.clipPrefix == id);
                Check(spawned && has(spawned) && said.Contains("\"ok\":true"), $"developer panel: {id} with its second-playthrough move ({said})");
            }

            // ---- the campaign bot (CampaignBot.Collect): keeps out of the circle, off the line
            Enemy.WindupArmor = 1f;   // its own shots do not stop the wind-ups it is to dodge
            var bot = new CampaignBot(p);
            BotSkillAt.SetValue(bot, float.MaxValue);   // no skills: this is about keeping out of the way
            var tries = new (EnemyDef def, FieldInfo wait, System.Func<Enemy, bool> doing, float gap)[]
            {
                (hopper, EnemyPounceWait, e => e.Pouncing, 4f), (hopper, EnemyPounceWait, e => e.Pouncing, 3f),
                (tether, EnemyHookWait, e => e.Hooking, 4.5f), (tether, EnemyHookWait, e => e.Hooking, 3f),
                (indicator, EnemySpitWait, e => e.Spitting, 5f), (indicator, EnemySpitWait, e => e.Spitting, 3f),
            };
            int moves = 0, hits = 0;
            foreach (var tr in tries)
            {
                yield return Fresh(d, p);
                p.Teleport(8f, 1.5f, 1f);
                var e = d.SpawnCampaignEnemy(tr.def, 8f + tr.gap, 1.5f, 2);
                e.maxHp = e.hp = 1000000;
                MoveNow(e, tr.wait);
                int hp = p.Hp;
                bool went = false, over = false;
                for (float t = 0f, end = 0f; t < 3.5f && e; t += Time.deltaTime)
                {
                    bot.Tick();
                    yield return null;
                    went |= tr.doing(e);
                    if (went && !over && e.State != EnemyState.Windup && e.State != EnemyState.Strike) over = true;
                    if (over && (end += Time.deltaTime) > .8f) break;   // a spit's circle goes off after it has spat
                }
                if (went) moves++;
                if (p.Hp < hp) hits++;
            }
            bot.Release();
            Enemy.WindupArmor = armor;
            Check(moves == tries.Length && hits == 0,
                $"campaign bot: {moves} of {tries.Length} pounces, hooks and spits come at it, {hits} hurt it (dodges {bot.Dodges})");
            yield return Settled(d, p);
        }

        static float HookFollowUp => .3f;
    }
}
#endif
