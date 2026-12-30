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
        // 绕后偷袭 (主创 2026-12-08; Enemy.Ambush.cs), after the blinkers: an ambusher fades into its camouflage (its tint
        // nearly clear, which is what co-op guests read; its shadow still on the floor), walks round the hero wide of them
        // and comes out at their back with its lunge marked; into the back the lunge does more and knocks the hero down.
        // Against a wall it comes out in front and hits plainly; a hero who keeps facing it is never got from behind; a hit
        // while it is cloaked shows it and stuns it; it waits its turn (enemy.attackSlots); enemy.ambushCooldown 0 turns it
        // off; the developer panel spawns one; the campaign bot keeps out of the lunge.
        static readonly FieldInfo EnemyAmbushWait = typeof(Enemy).GetField("ambushCd", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo EnemyCrackle = typeof(Enemy).GetField("crackle", BindingFlags.NonPublic | BindingFlags.Instance);

        /// It cloaks at its next chance and never swings.
        static void AmbushNow(Enemy e) { Ready(e, false); EnemyAmbushWait.SetValue(e, 0f); }

        static bool ShadowShows(Enemy e)
        {
            var sr = e.Body.shadow ? e.Body.shadow.GetComponentInChildren<SpriteRenderer>() : null;
            if (!sr || !sr.enabled || !sr.gameObject.activeInHierarchy) return false;
            // 影子 · 动作剪影: the shape itself as dark as in the open (the round patch at its feet is out, issue 440)
            if (FloorShadow.Kind == 2) return e.Body.shadow.TryGetComponent<ContactShadow>(out var cast) && cast.ShapeDark > FloorShadow.Dark * .8f;
            return sr.color.a > .05f;
        }

        /// One ambush as it went: seconds in each part, how it looked while cloaked, how wide it passed the hero, where it
        /// came out and what happened to the hero.
        sealed class Ambush
        {
            public float fade, circle, windup, rest, faintest = 1f, wide = -1f;
            public bool drawn, shadow = true, crackled = true, cameOut, marked, knocked, back;
            public Vector2 at;
            public float lunge;
            public int lost;
        }

        /// Follows an ambush from its start (waiting for one) to the end of the recovery, or until it shows itself without
        /// lunging. `move` runs every frame first (to turn or walk the hero); a frame counts for the part the ambusher
        /// started it in.
        static IEnumerator FollowAmbush(LevelDirector d, Enemy e, PlayerController p, Ambush a, System.Action<float> move = null,
            System.Action<string> picture = null)
        {
            yield return GameTime(() => e.Cloaked, 2f);
            if (!e.Cloaked) yield break;
            int hp = p.Hp;
            float clock = 0f, side = Mathf.Sign(e.X - p.X);
            var before = e.State;
            bool fading = e.Fading, cloaked = true, wasOut = false;
            for (float t = 0f; t < 6f && e; t += Time.deltaTime)
            {
                move?.Invoke(clock);
                yield return null;
                if (!e) yield break;
                clock += Time.deltaTime;
                if (fading) a.fade += Time.deltaTime;
                else if (cloaked) a.circle += Time.deltaTime;
                else if (before == EnemyState.Windup) a.windup += Time.deltaTime;
                else if (before == EnemyState.Recover) a.rest += Time.deltaTime;
                if (e.Cloaked && !e.Fading)
                {
                    a.faintest = Mathf.Min(a.faintest, Tint(e));
                    a.shadow &= ShadowShows(e);
                    if (picture != null && !a.drawn && a.circle > .6f) { a.drawn = true; picture("ambush-cloaked-shadow" + FloorShadow.Kind); }
                    a.crackled &= EnemyCrackle.GetValue(e) is FxParticle c && c;
                    float now = Mathf.Sign(e.X - p.X);
                    if (now != side && now != 0f) { a.wide = Mathf.Max(a.wide, Mathf.Abs(e.Depth - p.Depth)); side = now; }
                }
                if (e.AmbushOut && !wasOut)
                {
                    wasOut = a.cameOut = true;
                    a.at = new Vector2(e.X, e.Depth);
                    a.marked = ((AttackFootprint)EnemyMarked.GetValue(e)).Contains(p.X, p.Depth) && Tint(e) > .99f;
                    a.lunge = e.Facing;
                }
                if (picture != null && wasOut && a.windup >= .25f) { picture("ambush-crescent-warning"); picture = null; }   // the crescent at its back
                if (e.State == EnemyState.Strike) a.back = e.AmbushedBack;
                a.knocked |= p.State == PlayerState.Down;
                if (cloaked && !e.Cloaked && !e.AmbushOut) { clock = 0f; break; }   // it showed itself without lunging
                if (before == EnemyState.Recover && e.State != EnemyState.Recover) break;
                before = e.State; fading = e.Fading; cloaked = e.Cloaked;
            }
            a.lost = hp - p.Hp;
        }

        IEnumerator AmbushChecks(LevelDirector d, PlayerController p)
        {
            float cooldown = Enemy.AmbushCooldown;
            int slots = Enemy.AttackSlots;
            var defs = Campaign.AllEnemies().GroupBy(e => e.prefix).ToDictionary(g => g.Key, g => g.First());

            // ---- who ambushes: grunts and elites of the campaign, and nobody else
            var strangers = Enemy.Ambushes.Keys.Where(id => !defs.TryGetValue(id, out var def) || def.tier == EnemyTier.Boss).ToList();
            Check(Enemy.Ambushes.Count > 0 && strangers.Count == 0,
                $"ambush: {string.Join(", ", Enemy.Ambushes.Keys)} ambush" + (strangers.Count > 0 ? "  NOT A CAMPAIGN GRUNT OR ELITE " + string.Join(", ", strangers) : ""));

            // ---- its effects are in Resources/FxLib and come back by frame name (as on a co-op guest)
            var clipIds = new[] { "cloak-crackle", "cloak-off", "stun-stars" };
            var unresolved = clipIds.Where(id =>
            {
                var clip = FxClip.Get(id);
                return clip == null || clip.frames.Length == 0 || clip.frames.Any(f => FxClip.Resolve(f.name) != f);
            }).ToList();
            Check(unresolved.Count == 0, $"ambush effects: {clipIds.Length} clips load and resolve by frame name ({string.Join(", ", clipIds)})" +
                (unresolved.Count > 0 ? "  MISSING OR UNRESOLVED " + string.Join(", ", unresolved) : ""));

            // ---- each ambusher on a hero standing still, facing it: fades, walks round them cloaked and wide of them,
            // comes out at their back and lunges into it
            // the two sharp shadows (设置 · 画面 · 影子) take turns: both must stay under a cloaked one
            int shadows = FloorShadow.Kind;
            var backs = new Dictionary<string, int>();
            foreach (var (id, spec) in Enemy.Ambushes.Select(r => (r.Key, r.Value)))
            {
                if (!defs.TryGetValue(id, out var def)) continue;
                yield return Settled(d, p);
                p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
                var e = d.SpawnCampaignEnemy(def, 13f, 1.5f);
                AmbushNow(e);
                var a = new Ambush();
                FloorShadow.Kind = backs.Count % 2 == 0 ? 2 : 1;
                yield return FollowAmbush(d, e, p, a, picture: backs.Count < 2 ? Capture : null);
                int lay = FloorShadow.Kind; FloorShadow.Kind = shadows;
                backs[id] = a.lost;
                float spot = 8f - spec.behind;
                bool timed = Mathf.Abs(a.fade - spec.cloak) < .03f && a.circle < spec.circle - .05f &&   // in place in time
                             Mathf.Abs(a.windup - spec.windup) < .03f && Mathf.Abs(a.rest - spec.recover) < .03f;
                bool hidden = a.faintest < .25f && a.shadow && a.crackled;
                bool placed = Mathf.Abs(a.at.x - spot) < .3f && Mathf.Abs(a.at.y - 1.5f) < .17f && a.lunge > 0f;
                Check(e.CanAmbush && timed && hidden && a.wide >= .7f && placed && a.marked && a.back && a.knocked && a.lost > e.attackDamage,
                    $"{id}: fades {a.fade:0.00} s, cloaked {a.circle:0.00} s (tint down to {a.faintest:0.00}, shadow {lay} shown {a.shadow}, " +
                    $"crackling {a.crackled}), passes the hero {a.wide:0.0} off their line, comes out at ({a.at.x:0.0}, {a.at.y:0.0}) behind " +
                    $"the hero (8, 1.5) facing right, lunges {(a.lunge > 0f ? "right" : "left")} with the hero in its warning ({a.marked}) " +
                    $"{a.windup:0.00} s later into their back ({a.back}): knocked down ({a.knocked}), -{a.lost} for its {e.attackDamage}, " +
                    $"stands {a.rest:0.00} s (table: {spec.cloak:0.0#} / at most {spec.circle:0.#} / {spec.windup:0.0#} / {spec.recover:0.0#} s)");
            }

            var camo = defs["camomech"];
            var cs = Enemy.Ambushes["camomech"];

            // ---- with a wall at the hero's back it comes out in front of them: a plain hit, no knock-down
            yield return Settled(d, p);
            var probe = d.SpawnCampaignEnemy(camo, 8f, 1.5f);
            float wall = probe.maxX;
            d.ClearEnemies();
            yield return null;
            p.Teleport(wall - .8f, 1.5f, -1f);   // facing left: behind them is the wall
            var walled = d.SpawnCampaignEnemy(camo, wall - 6f, 1.5f);
            AmbushNow(walled);
            var wa = new Ambush();
            yield return FollowAmbush(d, walled, p, wa);
            int front = wa.lost;
            Check(Mathf.Abs(wa.at.x - (wall - .8f - cs.behind)) < .3f && wa.lunge > 0f && !wa.back && !wa.knocked && front > 0 &&
                  backs.TryGetValue("camomech", out int back) && back > front,
                $"camomech: the hero facing left with the wall at their back ({wall:0.0}): it comes out in front at {wa.at.x:0.0}, " +
                $"lunges {(wa.lunge > 0f ? "right" : "left")}, a plain hit (into the back {wa.back}, knocked down {wa.knocked}): " +
                $"-{front}, into the back -{(backs.TryGetValue("camomech", out int b2) ? b2 : 0)}");

            // ---- a hero who keeps turning to face it is never got from behind: when its time is up it only shows itself
            yield return Settled(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var watched = d.SpawnCampaignEnemy(camo, 13f, 1.5f);
            AmbushNow(watched);
            var fa = new Ambush();
            float turned = 0f;
            yield return FollowAmbush(d, watched, p, fa, _ =>
            {
                float face = Mathf.Sign(watched.X - p.X);
                if (face != 0f && face != p.Facing) { p.Teleport(8f, 1.5f, face); turned++; }
            });
            Check(!fa.back && !fa.knocked && fa.lost <= front && turned >= 1 && !watched.Cloaked && Tint(watched) > .99f,
                $"camomech: a hero who turns to face it ({turned:0} turns) is never got from behind: after {fa.fade + fa.circle:0.00} s " +
                $"cloaked it {(fa.cameOut ? "lunges from the front" : "shows itself without a lunge")} (into the back {fa.back}, " +
                $"knocked down {fa.knocked}, hero -{fa.lost}, seen {Tint(watched):0.00})");

            // ---- a hit while it is cloaked shows it and stuns it
            yield return Settled(d, p);
            p.Teleport(8f, 1.5f, 1f);
            var hit = d.SpawnCampaignEnemy(camo, 13f, 1.5f);
            AmbushNow(hit);
            yield return GameTime(() => hit.Cloaked && !hit.Fading, 2f);
            for (float t = 0f; t < .3f; t += Time.deltaTime) yield return null;
            bool wasCloaked = hit.Cloaked;
            hit.TakeHit(Hit(hit, HitType.Light));
            bool shown = !hit.Cloaked && Tint(hit) > .99f && !(EnemyCrackle.GetValue(hit) as FxParticle);
            float stunned = 0f;
            for (float t = 0f; t < 1.5f && hit.State == EnemyState.Stun; t += Time.deltaTime) { yield return null; stunned += Time.deltaTime; }
            Check(wasCloaked && shown && stunned >= cs.exposed - .03f && hit.State == EnemyState.Chase && !hit.Cloaked,
                $"camomech: a light hit while it is cloaked shows it ({shown}) and stuns it {stunned:0.00} s (table: at least " +
                $"{cs.exposed:0.0#} s), then it walks again ({hit.State})");

            // ---- it waits its turn: with enemy.attackSlots 1 taken by a grunt's swing, it stays cloaked in place, then
            // shows itself without a lunge
            yield return Settled(d, p);
            Enemy.AttackSlots = 1;
            p.Teleport(8f, 1.5f, 1f);
            var grunt = Campaign.Chapters[0].mobs[0];
            var swinger = d.SpawnCampaignEnemy(grunt, 9.2f, 1.5f);
            Ready(swinger, true);
            yield return null;
            EnemyTimer.SetValue(swinger, 99f);   // it holds its wind-up (and the slot)
            var waiting = d.SpawnCampaignEnemy(camo, 13f, 1.5f);
            AmbushNow(waiting);
            var sa = new Ambush();
            float closest = float.MaxValue;
            yield return FollowAmbush(d, waiting, p, sa, _ =>
            {
                if (waiting.Cloaked && !waiting.Fading)
                    closest = Mathf.Min(closest, Mathf.Abs(waiting.X - (8f - cs.behind)) + Mathf.Abs(waiting.Depth - 1.5f));
            });
            Check(swinger.State == EnemyState.Windup && closest < .3f && !sa.cameOut && sa.lost == 0,
                $"enemy.attackSlots 1: with a grunt winding up at the hero ({swinger.State}) a camomech gets to its spot " +
                $"({closest:0.00} off) but does not come out (lunged {sa.cameOut}, hero -{sa.lost})");
            Enemy.AttackSlots = slots;

            // ---- enemy.ambushCooldown 0: nobody ambushes, it walks up like any grunt
            yield return Settled(d, p);
            Enemy.AmbushCooldown = 0f;
            p.Teleport(8f, 1.5f, 1f);
            var calm = d.SpawnCampaignEnemy(camo, 13f, 1.5f);
            AmbushNow(calm);
            float cx = calm.X;
            bool cloakedAtAll = false;
            for (float t = 0f; t < .8f; t += Time.deltaTime) { yield return null; cloakedAtAll |= calm && calm.Cloaked; }
            Enemy.AmbushCooldown = cooldown;
            Check(!cloakedAtAll && Mathf.Abs(calm.X - cx) > .05f && Tint(calm) > .99f,
                $"enemy.ambushCooldown 0: a ready camomech does not cloak ({cloakedAtAll}) and walks ({Mathf.Abs(calm.X - cx):0.00} in .8 s)");

            // ---- the developer panel's button (DevApi foe)
            yield return Settled(d, p);
            string said = DevApi.Handle("/api/do", new Dictionary<string, string> { { "a", "foe" }, { "k", "camomech" } });
            var spawned = Enemy.All.FirstOrDefault(x => x && x.Alive && x.clipPrefix == "camomech");
            Check(spawned && spawned.CanAmbush && said.Contains("\"ok\":true"),
                $"developer panel: 拟色伏击机甲 · 绕后 puts a camomech in front of the hero ({said}{(spawned ? $", at {spawned.X - p.X:0.0} from the hero" : "")})");

            // ---- the campaign bot (CampaignBot.Collect): standing still until the bell (no hit breaks the cloak first),
            // then, as in a real fight, it either turns and hits the ambusher before its lunge (a light hit stops a wind-up
            // until its last WindupArmor seconds) or sees the lunge's warning and keeps out of it
            yield return Settled(d, p);
            var bot = new CampaignBot(p);
            BotSkillAt.SetValue(bot, float.MaxValue);   // no skills: this is about keeping out of the lunge
            var ambushers = new[] { (12f, 1f), (13f, 1f), (4f, -1f), (3f, -1f) };
            int struck = 0, stopped = 0, hits = 0;
            var told = new List<string>();
            foreach (var (x, facing) in ambushers)
            {
                yield return Settled(d, p);
                bot.Release();
                p.Teleport(8f, 1.5f, facing);
                var s = d.SpawnCampaignEnemy(camo, x, 1.5f);
                s.maxHp = s.hp = 1000000;
                AmbushNow(s);
                int life = p.Hp;
                yield return GameTime(() => s.AmbushOut, 6f);
                bool went = false, done = false;
                for (float t = 0f; t < 3f && s && !done && (went || s.AmbushOut); t += Time.deltaTime)
                {
                    bot.Tick();
                    yield return null;
                    if (s.State == EnemyState.Strike) went = true;
                    done = went && s.State == EnemyState.Recover;
                }
                bool stop = !went && s && s.State == EnemyState.Stun;
                if (went) struck++;
                if (stop) stopped++;
                if (p.Hp < life) hits++;
                told.Add($"from {x - 8f:+0;-0} (hero facing {(facing > 0f ? "right" : "left")}): " +
                         $"{(went ? "lunged" : stop ? "stopped by its hit" : "never lunged")}, -{life - p.Hp}");
            }
            bot.Release();
            Check(struck + stopped == ambushers.Length && hits == 0,
                $"campaign bot: of {ambushers.Length} ambushes it stops {stopped} with a hit and {struck} lunge at it, {hits} hit it " +
                $"({string.Join("; ", told)}; dodges {bot.Dodges})");
            yield return Settled(d, p);
        }
    }
}
#endif
