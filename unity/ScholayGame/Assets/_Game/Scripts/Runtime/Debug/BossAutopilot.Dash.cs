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
        // 突进 (主创 2026-12-08; Enemy.Dash.cs), after the crowd checks: an enemy that charges stands still through its wind-up
        // with the lane it will run marked under it, runs the lane at its own speed, knocks down the hero it hits, stops at a
        // wall and stands through its recovery. A hero out of the lane is missed; a precise 接招 stops the charge and stuns
        // the charger; it waits its turn (enemy.attackSlots); enemy.dashCooldown 0 turns charging off; the developer panel
        // spawns one; the campaign bot keeps out of its way.
        static readonly FieldInfo EnemyDashWait = typeof(Enemy).GetField("dashCd", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo EnemyMarked = typeof(Enemy).GetField("markedArea", BindingFlags.NonPublic | BindingFlags.Instance);

        /// It charges at its next chance and never swings.
        static void DashNow(Enemy e) { Ready(e, false); EnemyDashWait.SetValue(e, 0f); }

        /// One charge as it went: seconds in each part, where the run started and ended, what happened to the hero.
        sealed class Charge
        {
            public float windup, run, rest, from, to;
            public bool marked, still = true, knocked;
            public int lost;
        }

        /// Follows a charge from its wind-up (waiting for one to start) to the end of its recovery. A frame counts for the
        /// state the charger started it in.
        static IEnumerator FollowCharge(Enemy e, PlayerController p, Charge c)
        {
            yield return GameTime(() => e.State == EnemyState.Windup, 2f);
            if (e.State != EnemyState.Windup) yield break;
            c.marked = e.Dashing && ((AttackFootprint)EnemyMarked.GetValue(e)).Contains(p.X, p.Depth);
            int hp = p.Hp;
            float x = c.from = c.to = e.X;
            var before = e.State;
            for (float t = 0f; t < 4f && e; t += Time.deltaTime)
            {
                yield return null;
                if (!e) yield break;
                switch (before)
                {
                    case EnemyState.Windup: c.windup += Time.deltaTime; c.still &= Mathf.Abs(e.X - x) < .001f; c.from = c.to = e.X; break;
                    case EnemyState.Strike: c.run += Time.deltaTime; c.to = e.X; break;
                    case EnemyState.Recover: c.rest += Time.deltaTime; c.still &= Mathf.Abs(e.X - c.to) < .001f; break;
                }
                c.knocked |= p.State == PlayerState.Down;
                if (before == EnemyState.Recover && e.State != EnemyState.Recover) break;
                before = e.State;
            }
            c.lost = hp - p.Hp;
        }

        IEnumerator Settled(LevelDirector d, PlayerController p)
        {
            d.ClearEnemies();
            yield return null;
            yield return GameTime(() => p.State == PlayerState.Free, 3f);   // up again after a knock-down
            p.autoMeleeHeld = false;
            p.Heal();
        }

        IEnumerator DashChecks(LevelDirector d, PlayerController p)
        {
            float cooldown = Enemy.DashCooldown, armor = Enemy.WindupArmor;
            int slots = Enemy.AttackSlots;
            var defs = Campaign.AllEnemies().GroupBy(e => e.prefix).ToDictionary(g => g.Key, g => g.First());

            // ---- who charges: grunts and elites of the campaign, and nobody else
            var strangers = Enemy.Dashes.Keys.Where(id => !defs.TryGetValue(id, out var def) || def.tier == EnemyTier.Boss).ToList();
            Check(Enemy.Dashes.Count > 0 && strangers.Count == 0,
                $"dash: {string.Join(", ", Enemy.Dashes.Keys)} charge" + (strangers.Count > 0 ? "  NOT A CAMPAIGN GRUNT OR ELITE " + string.Join(", ", strangers) : ""));

            // ---- each one: wind-up, run, knock-down, recovery, as its table row says
            foreach (var row in Enemy.Dashes)
            {
                if (!defs.TryGetValue(row.Key, out var def)) continue;
                var spec = row.Value;
                yield return Settled(d, p);
                p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
                var e = d.SpawnCampaignEnemy(def, 8f + Mathf.Min(4.5f, spec.distance - 1f), 1.5f);
                DashNow(e);
                var c = new Charge();
                yield return FollowCharge(e, p, c);
                float ran = Mathf.Abs(c.to - c.from);
                Check(e.CanDash && c.marked && c.still && Mathf.Abs(c.windup - spec.windup) < .03f && Mathf.Abs(ran - spec.distance) < .05f &&
                      Mathf.Abs(c.run - spec.distance / spec.speed) < .03f && c.knocked && c.lost > 0 && Mathf.Abs(c.rest - spec.recover) < .03f,
                    $"{row.Key}: winds up {c.windup:0.00} s standing still over the lane it runs (the hero in it: {c.marked}), runs {ran:0.00} in {c.run:0.00} s, " +
                    $"knocks the hero down ({c.knocked}, -{c.lost} health), stands {c.rest:0.00} s (table: {spec.windup:0.0#} s, {spec.distance:0.0#} at " +
                    $"{spec.speed:0.#} a second, {spec.recover:0.0#} s)");
            }

            var rusher = defs["rusher"];
            var rs = Enemy.Dashes["rusher"];

            // ---- the hero steps out of the lane during the wind-up: missed; the wall ends the run early
            yield return Settled(d, p);
            float wall = LevelDirector.PlayerMinX;
            p.Teleport(wall + 2f, 1.5f, 1f); d.SnapCamera();
            var w = d.SpawnCampaignEnemy(rusher, wall + 5.5f, 1.5f);
            DashNow(w);
            yield return GameTime(() => w.State == EnemyState.Windup, 2f);
            p.Teleport(wall + 2f, 2.4f, 1f);
            var wc = new Charge();
            yield return FollowCharge(w, p, wc);
            Check(wc.lost == 0 && !wc.knocked && Mathf.Abs(w.X - w.minX) < .01f && wc.run < rs.distance / rs.speed - .05f,
                $"rusher: misses a hero who stepped out of its lane (-{wc.lost} health), stops at the wall (x {w.X:0.00}, wall {w.minX:0.00}) " +
                $"after {wc.run:0.00} s of its {rs.distance / rs.speed:0.00}");

            // ---- a precise 接招 as the front arrives: no damage, the charge stops short of the hero, the charger is stunned
            yield return Settled(d, p);
            p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var k = d.SpawnCampaignEnemy(rusher, 12.5f, 1.5f);
            DashNow(k);
            yield return GameTime(() => k.State == EnemyState.Windup, 2f);
            int caught = p.PreciseCatches, hp = p.Hp;
            // K goes down so that the stance forms (HoldMeleeSeconds later, a frame after the press) mid-window before the front arrives
            float lead = PlayerController.HoldMeleeSeconds + PlayerController.CatchWindow * .5f + 1f / 60f;
            bool pressed = false;
            var at = EnemyState.Chase;
            float stunned = 0f, stoppedAt = 0f;
            for (float t = 0f; t < 3f && k; t += Time.deltaTime)
            {
                if (!pressed && k.Dashing)
                {
                    float ahead = (p.X - k.X) * k.Facing - k.DashReach;
                    float arrive = (k.State == EnemyState.Windup ? TimerOf(k) : 0f) + Mathf.Max(0f, ahead) / k.DashSpeed;
                    if (arrive <= lead) { pressed = true; p.autoMeleePress = true; p.autoMeleeHeld = true; }
                }
                yield return null;
                if (p.PreciseCatches > caught) { at = k.State; stunned = TimerOf(k); stoppedAt = k.X; break; }
                if (k.State == EnemyState.Recover) break;
            }
            p.autoMeleeHeld = false;
            bool stopped = at == EnemyState.Stun || at == EnemyState.Air || at == EnemyState.Down;
            Check(p.PreciseCatches == caught + 1 && p.Hp == hp && stopped && stoppedAt > p.X,
                $"rusher: a precise 接招 as it arrives takes no damage (-{hp - p.Hp}) and stops it short of the hero (x {stoppedAt:0.00}, hero " +
                $"{p.X:0.00}), now {at} for {stunned:0.00} s (want {Enemy.DashCaughtStun:0.#} s; caught {p.PreciseCatches - caught})");

            // ---- it waits its turn: with enemy.attackSlots 1 taken by a grunt's swing, a ready charger does not start
            yield return Settled(d, p);
            Enemy.AttackSlots = 1;
            p.Teleport(8f, 1.5f, 1f);
            var grunt = Campaign.Chapters[0].mobs.First(m => !Enemy.Dashes.ContainsKey(m.prefix));   // 持盾机甲 charges since 12-21
            var swinger = d.SpawnCampaignEnemy(grunt, 9.2f, 1.5f);
            Ready(swinger, true);
            yield return null;
            var waiting = d.SpawnCampaignEnemy(rusher, 3.5f, 1.5f);
            DashNow(waiting);
            yield return null;
            yield return null;
            Check(!swinger.CanDash && swinger.State == EnemyState.Windup && !waiting.Dashing,
                $"enemy.attackSlots 1: a charger waits while a grunt swings at the hero (grunt {swinger.State}, charger {waiting.State}; " +
                $"{grunt.prefix} charges: {swinger.CanDash})");
            Enemy.AttackSlots = slots;

            // ---- enemy.dashCooldown 0: nobody charges
            yield return Settled(d, p);
            Enemy.DashCooldown = 0f;
            p.Teleport(8f, 1.5f, 1f);
            var calm = d.SpawnCampaignEnemy(rusher, 12.5f, 1.5f);
            DashNow(calm);
            bool charged = false;
            for (float t = 0f; t < .5f; t += Time.deltaTime) { yield return null; charged |= calm && calm.Dashing; }
            Enemy.DashCooldown = cooldown;
            Check(!charged, $"enemy.dashCooldown 0: a ready rusher does not charge (charged: {charged})");

            // ---- the developer panel's button (DevApi foe)
            yield return Settled(d, p);
            string said = DevApi.Handle("/api/do", new Dictionary<string, string> { { "a", "foe" }, { "k", "rusher" } });
            var spawned = Enemy.All.FirstOrDefault(x => x && x.Alive && x.clipPrefix == "rusher");
            Check(spawned && spawned.CanDash && said.Contains("\"ok\":true"),
                $"developer panel: 奔袭机甲 · 突进 puts a rusher in front of the hero ({said}{(spawned ? $", at {spawned.X - p.X:0.0} from the hero" : "")})");

            // ---- the campaign bot (CampaignBot.Collect): sees the lane, walks out of it or rolls through the front in time
            yield return Settled(d, p);
            Enemy.WindupArmor = 1f;   // its own shots do not stop the wind-ups it is to dodge
            var bot = new CampaignBot(p);
            int charges = 0, hits = 0;
            var gaps = new[] { 4.5f, 3.7f, 2.9f };
            foreach (float gap in gaps)
            {
                yield return Settled(d, p);
                p.Teleport(8f, 1.5f, 1f);
                var r = d.SpawnCampaignEnemy(rusher, 8f + gap, 1.5f);
                r.maxHp = r.hp = 1000000;
                DashNow(r);
                bool struck = false, down = false;
                for (float t = 0f; t < 3f && r; t += Time.deltaTime)
                {
                    bot.Tick();
                    yield return null;
                    struck |= r.State == EnemyState.Strike && r.Dashing;
                    down |= struck && p.State == PlayerState.Down;
                    if (struck && r.State == EnemyState.Recover) break;
                }
                if (struck) charges++;
                if (down) hits++;
            }
            bot.Release();
            Enemy.WindupArmor = armor;
            Check(charges == gaps.Length && hits == 0,
                $"campaign bot: {charges} rushers charge it from {string.Join(", ", gaps)} away, {hits} knock it down (dodges {bot.Dodges})");
            yield return Settled(d, p);
        }
    }
}
#endif
