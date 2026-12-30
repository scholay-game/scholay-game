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
        // 闪现 (主创 2026-12-08; Enemy.Blink.cs), after the shooters: a blinker fades out, is gone (no hit lands on it, nothing
        // picks it as a target, the room still counts it, its tint is clear for co-op guests) while its warning follows the
        // hero, comes back where the warning locked and strikes it, knocking the hero down. The predictor's circle leads a
        // running hero; the doorkeeper's door opens behind the hero (in front of them against a wall) and it swings at their
        // back. Stepping out once the warning locks takes nothing; a hit as it comes out stops it. Blinkers wait their turn
        // (enemy.attackSlots); enemy.blinkCooldown 0 turns blinking off; the developer panel spawns one; the campaign bot
        // keeps out of the strikes.
        static readonly FieldInfo EnemyBlinkWait = typeof(Enemy).GetField("blinkCd", BindingFlags.NonPublic | BindingFlags.Instance);

        /// It blinks at its next chance and never swings.
        static void BlinkNow(Enemy e) { Ready(e, false); EnemyBlinkWait.SetValue(e, 0f); }

        static float Tint(Enemy e) => e.GetComponent<LayeredCharacterView>().tint.a;

        /// One blink as it went: seconds in each part, how it looked and what could touch it while gone, where it came out,
        /// what happened to the hero.
        sealed class Blink
        {
            public float vanish, gone, locked, rest;
            public bool clear = true, untouched = true, counted = true, marked, knocked;
            public Vector2 aim, cameOut, rift;
            public float riftLead;   // how long before it came out the rift opened
            public GameAudio.Cue? cue;
            public float swing;
            public int lost;
        }

        /// Follows a blink from its start (waiting for one) to the end of the recovery. `move` runs every frame first
        /// (to walk the hero); a frame counts for the part the blinker started it in.
        static IEnumerator FollowBlink(LevelDirector d, Enemy e, PlayerController p, Blink b, System.Action<float> move = null)
        {
            float riftedAt = -1f;
            yield return GameTime(() => e.Blinking, 2f);
            if (!e.Blinking) yield break;
            int hp = p.Hp;
            float clock = 0f;
            bool wasLocked = false;
            var before = e.State;
            bool gone = e.Vanished, locked = e.BlinkLocked;
            for (float t = 0f; t < 4f && e; t += Time.deltaTime)
            {
                move?.Invoke(clock);
                yield return null;
                if (!e) yield break;
                clock += Time.deltaTime;
                if (before == EnemyState.Windup)
                {
                    if (gone) b.gone += Time.deltaTime;
                    else if (locked) b.locked += Time.deltaTime;
                    else b.vanish += Time.deltaTime;
                }
                else if (before == EnemyState.Recover) b.rest += Time.deltaTime;
                if (e.Vanished)
                {   // gone: clear, out of reach, still counted
                    b.clear &= Tint(e) < .01f;
                    b.counted &= !e.Alive && e.Living && d.EnemiesAlive == 1 && !Enemy.All.Any(x => x && x.Alive);
                    int left = e.hp;
                    var ev = DamageSystem.Deal(new DamagePacket { attacker = p, owner = p, source = DamageSource.Melee, min = 50, max = 50, noCrit = true,
                        reaction = new HitInfo { type = HitType.Heavy, dirX = 1f } }, e);
                    b.untouched &= ev.damage == 0 && e.hp == left;
                }
                if (e.Rifted && riftedAt < 0f) { riftedAt = clock; b.cue = e.WindupCue; }
                if (e.BlinkLocked && !wasLocked)
                {
                    wasLocked = true;
                    b.rift = e.RiftAt; b.riftLead = riftedAt < 0f ? -1f : clock - riftedAt;
                    b.aim = e.BlinkAim; b.cameOut = new Vector2(e.X, e.Depth);
                    b.marked = ((AttackFootprint)EnemyMarked.GetValue(e)).Contains(p.X, p.Depth) && Tint(e) > .99f;
                    b.swing = e.Facing;
                }
                b.knocked |= p.State == PlayerState.Down;
                if (before == EnemyState.Recover && e.State != EnemyState.Recover) break;
                before = e.State; gone = e.Vanished; locked = e.BlinkLocked;
            }
            b.lost = hp - p.Hp;
        }

        IEnumerator BlinkChecks(LevelDirector d, PlayerController p)
        {
            float cooldown = Enemy.BlinkCooldown, armor = Enemy.WindupArmor, poise = Enemy.ElitePoise;
            int slots = Enemy.AttackSlots;
            var defs = Campaign.AllEnemies().GroupBy(e => e.prefix).ToDictionary(g => g.Key, g => g.First());

            // ---- who blinks: grunts and elites of the campaign, and nobody else
            var strangers = Enemy.Blinks.Keys.Where(id => !defs.TryGetValue(id, out var def) || def.tier == EnemyTier.Boss).ToList();
            Check(Enemy.Blinks.Count > 0 && strangers.Count == 0,
                $"blink: {string.Join(", ", Enemy.Blinks.Keys)} blink" + (strangers.Count > 0 ? "  NOT A CAMPAIGN GRUNT OR ELITE " + string.Join(", ", strangers) : ""));

            // ---- its effects are in Resources/FxLib and come back by frame name (as on a co-op guest)
            var clipIds = new[] { "blink-out", "void-rift", "boss-shockwave" };
            var unresolved = clipIds.Where(id =>
            {
                var clip = FxClip.Get(id);
                return clip == null || clip.frames.Length == 0 || clip.frames.Any(f => FxClip.Resolve(f.name) != f);
            }).ToList();
            Check(unresolved.Count == 0, $"blink effects: {clipIds.Length} clips load and resolve by frame name ({string.Join(", ", clipIds)})" +
                (unresolved.Count > 0 ? "  MISSING OR UNRESOLVED " + string.Join(", ", unresolved) : ""));

            // ---- each blinker on a hero standing still: the parts as its table row says, gone out of reach, back on the hero
            foreach (var (id, spec) in Enemy.Blinks.Select(r => (r.Key, r.Value)))
            {
                if (!defs.TryGetValue(id, out var def)) continue;
                yield return Settled(d, p);
                p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
                var e = d.SpawnCampaignEnemy(def, 13f, 1.5f);
                BlinkNow(e);
                var b = new Blink();
                yield return FollowBlink(d, e, p, b);
                bool timed = Mathf.Abs(b.vanish - spec.vanish) < .03f && Mathf.Abs(b.gone - spec.track) < .03f &&
                             Mathf.Abs(b.locked - spec.strike) < .03f && Mathf.Abs(b.rest - spec.recover) < .03f;
                bool placed = spec.kind == Enemy.BlinkKind.Predict
                    ? Vector2.Distance(b.cameOut, new Vector2(8f, 1.5f)) < .05f
                    : Mathf.Abs(b.cameOut.x - (8f - spec.behind)) < .05f && Mathf.Abs(b.cameOut.y - 1.5f) < .05f && b.swing > 0f;
                // 起手 (12-19): a rift opens on the spot 0.3 s before it comes out there, with the blink's wind-up sound
                bool rift = Vector2.Distance(b.rift, b.cameOut) < .05f && Mathf.Abs(b.riftLead - Enemy.RiftLead) < .04f &&
                            b.cue == GameAudio.Cue.WindupBlink;
                Check(rift, $"{id}: a rift opens where it comes out {b.riftLead:0.00} s before it does (table {Enemy.RiftLead:0.0#}), " +
                    $"at ({b.rift.x:0.0}, {b.rift.y:0.0}), coming out at ({b.cameOut.x:0.0}, {b.cameOut.y:0.0}), sound {b.cue}");
                Check(e.CanBlink && timed && b.clear && b.untouched && b.counted && placed && b.marked && b.knocked && b.lost > 0,
                    $"{id}: fades {b.vanish:0.00} s, gone {b.gone:0.00} s (clear {b.clear}, no hit lands {b.untouched}, still counted {b.counted}), " +
                    $"back at ({b.cameOut.x:0.0}, {b.cameOut.y:0.0}) with the hero (8, 1.5) in its warning ({b.marked}" +
                    (spec.kind == Enemy.BlinkKind.Behind ? $", the hero facing right, it swings {(b.swing > 0f ? "right" : "left")}" : "") +
                    $"), strikes {b.locked:0.00} s later, knocks the hero down ({b.knocked}, -{b.lost}), stands {b.rest:0.00} s " +
                    $"(table: {spec.vanish:0.0#} / {spec.track:0.0#} / {spec.strike:0.0#} / {spec.recover:0.0#} s)");
            }

            var predictor = defs["predictor"];
            var doorkeeper = defs["doorkeeper"];
            var ps = Enemy.Blinks["predictor"];

            // ---- the predictor leads a running hero: its circle fixes where the hero will be `lead` seconds on, as the rift
            // opens (起手, 12-19: the spot follows the hero no more from then on)
            yield return Settled(d, p);
            p.Teleport(4f, 1.5f, 1f); d.SnapCamera();
            var lead = d.SpawnCampaignEnemy(predictor, 11f, 1.5f);
            lead.maxHp = lead.hp = 1000000;
            BlinkNow(lead);
            const float run = 3f;
            float heroAtLock = 0f;
            var lb = new Blink();
            yield return FollowBlink(d, lead, p, lb, clock =>
            {
                if (!lead.Rifted && lead.State == EnemyState.Windup) { p.Teleport(4f + run * clock, 1.5f, 1f); heroAtLock = p.X; }
                else p.Teleport(heroAtLock + 3f, 1.5f, 1f);   // once the rift opens: away, out of the circle
            });
            float ahead = lb.aim.x - heroAtLock;
            Check(Mathf.Abs(ahead - run * ps.lead) < .25f && lb.lost == 0,
                $"predictor: a hero running {run:0} a second gets its circle {ahead:0.00} ahead when the rift opens (table: {run * ps.lead:0.00}); " +
                $"stepping out then takes nothing (-{lb.lost})");

            // ---- a hit as the doorkeeper comes out stops it: no strike, back in sight, the warning gone
            yield return Settled(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var dk = d.SpawnCampaignEnemy(doorkeeper, 13f, 1.5f);
            BlinkNow(dk);
            yield return GameTime(() => dk.BlinkLocked, 2f);
            bool cameBack = dk.BlinkLocked;
            int hp = p.Hp;
            dk.TakeHit(Hit(dk, HitType.Light));
            for (float t = 0f; t < .8f; t += Time.deltaTime) yield return null;
            Check(cameBack && hp == p.Hp && !dk.Blinking && Tint(dk) > .99f && !(dk.Telegraph && dk.Telegraph.enabled),
                $"doorkeeper: a light hit as it comes out stops it (hero -{hp - p.Hp}, blinking {dk.Blinking}, seen {Tint(dk):0.00}, " +
                $"warning {(dk.Telegraph && dk.Telegraph.enabled ? "still up" : "gone")})");

            // ---- against a wall the door opens in front of the hero, and it swings back at them
            yield return Settled(d, p);
            var probe = d.SpawnCampaignEnemy(doorkeeper, 8f, 1.5f);
            float wall = probe.maxX;
            d.ClearEnemies();
            yield return null;
            p.Teleport(wall - .8f, 1.5f, -1f);   // facing left: behind it is the wall
            var walled = d.SpawnCampaignEnemy(doorkeeper, wall - 6f, 1.5f);
            BlinkNow(walled);
            var wb = new Blink();
            yield return FollowBlink(d, walled, p, wb);
            Check(Mathf.Abs(wb.cameOut.x - (wall - .8f - Enemy.Blinks["doorkeeper"].behind)) < .05f && wb.swing > 0f && wb.knocked,
                $"doorkeeper: the hero facing left with the wall behind ({wall:0.0}): the door opens in front at {wb.cameOut.x:0.0}, " +
                $"it swings {(wb.swing > 0f ? "right" : "left")} and knocks the hero down ({wb.knocked})");

            // ---- it waits its turn: with enemy.attackSlots 1 taken by a grunt's swing, a ready blinker does not blink
            yield return Settled(d, p);
            Enemy.AttackSlots = 1;
            p.Teleport(8f, 1.5f, 1f);
            var grunt = Campaign.Chapters[0].mobs[0];
            var swinger = d.SpawnCampaignEnemy(grunt, 9.2f, 1.5f);
            Ready(swinger, true);
            yield return null;
            var waiting = d.SpawnCampaignEnemy(doorkeeper, 13f, 1.5f);
            BlinkNow(waiting);
            yield return null;
            yield return null;
            Check(!swinger.CanBlink && swinger.State == EnemyState.Windup && !waiting.Blinking,
                $"enemy.attackSlots 1: a blinker waits while a grunt swings at the hero (grunt {swinger.State}, doorkeeper {waiting.State})");
            Enemy.AttackSlots = slots;

            // ---- enemy.blinkCooldown 0: nobody blinks, it walks up like any grunt
            yield return Settled(d, p);
            Enemy.BlinkCooldown = 0f;
            p.Teleport(8f, 1.5f, 1f);
            var calm = d.SpawnCampaignEnemy(predictor, 13f, 1.5f);
            BlinkNow(calm);
            float cx = calm.X;
            bool blinked = false;
            for (float t = 0f; t < .8f; t += Time.deltaTime) { yield return null; blinked |= calm && calm.Blinking; }
            Enemy.BlinkCooldown = cooldown;
            Check(!blinked && Mathf.Abs(calm.X - cx) > .05f,
                $"enemy.blinkCooldown 0: a ready predictor does not blink ({blinked}) and walks ({Mathf.Abs(calm.X - cx):0.00} in .8 s)");

            // ---- the developer panel's button (DevApi foe)
            yield return Settled(d, p);
            string said = DevApi.Handle("/api/do", new Dictionary<string, string> { { "a", "foe" }, { "k", "predictor" } });
            var spawned = Enemy.All.FirstOrDefault(x => x && x.Alive && x.clipPrefix == "predictor");
            Check(spawned && spawned.CanBlink && said.Contains("\"ok\":true"),
                $"developer panel: 预判机甲 · 闪现 puts a predictor in front of the hero ({said}{(spawned ? $", at {spawned.X - p.X:0.0} from the hero" : "")})");

            // ---- the campaign bot (CampaignBot.Collect): sees the warning while the blinker is gone, keeps out of the strike
            yield return Settled(d, p);
            Enemy.WindupArmor = 1f;   // its own hits do not stop the strikes it is to dodge
            Enemy.ElitePoise = 0f;
            var bot = new CampaignBot(p);
            BotSkillAt.SetValue(bot, float.MaxValue);   // no skills: this is about keeping out of the strike
            var blinkers = new[] { ("predictor", 5f), ("doorkeeper", 5f), ("predictor", 3f), ("doorkeeper", 3f) };
            int struck = 0, hits = 0;
            var told = new List<string>();
            foreach (var (id, gap) in blinkers)
            {
                yield return Settled(d, p);
                bot.Release();
                p.Teleport(8f, 1.5f, 1f);
                var s = d.SpawnCampaignEnemy(defs[id], 8f + gap, 1.5f);
                s.maxHp = s.hp = 1000000;
                BlinkNow(s);
                int life = p.Hp;
                bool went = false, done = false;
                for (float t = 0f; t < 5f && s && !done; t += Time.deltaTime)
                {
                    bot.Tick();
                    yield return null;
                    if (s.State == EnemyState.Strike) went = true;
                    if (!went && s.State == EnemyState.Chase) EnemyBlinkWait.SetValue(s, 0f);   // a stopped one tries again
                    done = went && s.State == EnemyState.Recover;
                }
                if (went) struck++;
                if (p.Hp < life) hits++;
                told.Add($"{id} from {gap:0.#}: {(went ? "struck" : "never struck")}, -{life - p.Hp}");
            }
            bot.Release();
            Enemy.WindupArmor = armor;
            Enemy.ElitePoise = poise;
            Check(struck == blinkers.Length && hits == 0,
                $"campaign bot: {struck} of {blinkers.Length} blinks strike at it, {hits} hit it ({string.Join("; ", told)}; dodges {bot.Dodges})");
            yield return Settled(d, p);
        }
    }
}
#endif
