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
        // BossPlaytest.Run runs these before the bosses (on their own: -bosses crowd). What keeps a crowd of grunts readable
        // and dangerous (主创 2026-12-08; Enemy.WindupArmor, ElitePoise, AttackSlots): an attack clip plays the frames before
        // its impact frame through the wind-up, holds the impact for the strike and plays the rest through the recovery; a
        // light hit late in a wind-up does not stop the swing; an elite has a poise meter instead of flinching and goes down
        // on its own knock-down clip when it breaks; no more than AttackSlots grunts swing at one hero at once; hurt and
        // knock-down clips hold their marked frames.
        static readonly FieldInfo EnemyTimer = typeof(Enemy).GetField("timer", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo EnemyCooldown = typeof(Enemy).GetField("attackCd", BindingFlags.NonPublic | BindingFlags.Instance);
        static float TimerOf(Enemy e) => (float)EnemyTimer.GetValue(e);
        /// now: it swings on its next frame if a hero is in reach; otherwise it does not swing for a long while.
        static void Ready(Enemy e, bool now) => EnemyCooldown.SetValue(e, now ? 0f : 99f);
        static HitInfo Hit(Enemy e, HitType type, int damage = 1) =>
            new HitInfo { damage = damage, type = type, dirX = -1f, knock = 1f, point = e.Center };
        static bool Rising(List<int> l) { for (int i = 1; i < l.Count; i++) if (l[i] < l[i - 1]) return false; return l.Count > 0; }

        /// The frames of one clip an enemy showed, filed under the state it started that frame in (an enemy sets its pose
        /// first and only then moves on to its next state), and how long it spent in each state.
        sealed class Seen
        {
            readonly Dictionary<EnemyState, List<int>> frames = new Dictionary<EnemyState, List<int>>();
            readonly Dictionary<EnemyState, float> seconds = new Dictionary<EnemyState, float>();
            public List<int> this[EnemyState s] => frames.TryGetValue(s, out var l) ? l : frames[s] = new List<int>();
            public float Seconds(EnemyState s) => seconds.TryGetValue(s, out var v) ? v : 0f;
            public void Add(EnemyState s, int frame, float dt) { seconds[s] = Seconds(s) + dt; if (frame >= 0) this[s].Add(frame); }
            public string Of(EnemyState s) => this[s].Count == 0 ? "none" : string.Join(",", this[s].Distinct());
        }

        static IEnumerator Follow(Enemy e, LayeredClip clip, Seen seen, float seconds, System.Func<bool> stop)
        {
            var view = e.GetComponent<LayeredCharacterView>();
            var before = e.State;
            for (float t = 0f; t < seconds && e && !stop(); t += Time.deltaTime)
            {
                yield return null;
                if (!e) yield break;
                seen.Add(before, view.clip == clip ? view.frame : -1, Time.deltaTime);
                before = e.State;
            }
        }

        static IEnumerator GameTime(System.Func<bool> done, float seconds)
        {
            for (float t = 0f; !done() && t < seconds; t += Time.deltaTime) yield return null;
        }

        IEnumerator CrowdChecks(LevelDirector d, PlayerController p)
        {
            float capture = Time.captureDeltaTime, armor = Enemy.WindupArmor, poise = Enemy.ElitePoise;
            int slots = Enemy.AttackSlots;
            Time.captureDeltaTime = 1f / 60f;   // the same frames every run
            var assets = d.assets;

            // ---- the clips: every attack clip of a campaign enemy marks its impact frame; every grunt's and elite's
            //      knock-down clip its air, down and rise frames
            var wrong = new List<string>();
            int attacks = 0, falls = 0;
            foreach (var def in Campaign.AllEnemies().GroupBy(e => e.prefix).Select(g => g.First()))
            {
                foreach (var c in assets.clips)
                {
                    if (!c || !c.id.StartsWith(def.prefix + "-attack")) continue;
                    attacks++;
                    if (c.impactFrame < 1 || c.impactFrame >= c.FrameCount) wrong.Add($"{c.id} impact {c.impactFrame} of {c.FrameCount}");
                }
                if (def.tier == EnemyTier.Boss) continue;
                falls++;
                var kd = assets.Clip(def.prefix + "-knockdown");
                if (!kd) wrong.Add(def.prefix + "-knockdown missing");
                else if (!(kd.airFrame >= 0 && kd.airFrame < kd.downFrame && kd.downFrame < kd.riseFrame && kd.riseFrame < kd.FrameCount))
                    wrong.Add($"{kd.id} air {kd.airFrame} down {kd.downFrame} rise {kd.riseFrame} of {kd.FrameCount}");
            }
            Check(wrong.Count == 0 && attacks > 0 && falls > 0,
                $"crowd: {attacks} attack clips mark their impact frame, {falls} grunt and elite knock-downs their air / down / rise frames" +
                (wrong.Count > 0 ? "  WRONG " + string.Join("; ", wrong) : ""));

            // ---- one swing of a chapter 1 grunt
            var grunt = Campaign.Chapters[0].mobs[0];
            var atk = assets.Clip(grunt.prefix + "-attack");
            d.ClearEnemies(); yield return null;
            p.Heal(); p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var mob = d.SpawnCampaignEnemy(grunt, 9.2f, 1.5f);
            var view = mob.GetComponent<LayeredCharacterView>();
            Ready(mob, true);
            var swing = new Seen();
            yield return Follow(mob, atk, swing, 4f, () => mob.State == EnemyState.Chase && swing.Seconds(EnemyState.Recover) > 0f);
            int impact = atk.impactFrame, last = atk.FrameCount - 1;
            var w = swing[EnemyState.Windup]; var s = swing[EnemyState.Strike]; var r = swing[EnemyState.Recover];
            Check(Rising(w) && w[0] == 0 && w[w.Count - 1] == impact - 1 && s.Count > 0 && s.All(f => f == impact) &&
                  Rising(r) && r[0] == impact + 1 && r[r.Count - 1] == last,
                $"{grunt.prefix}: wind-up frames {swing.Of(EnemyState.Windup)}, strike {swing.Of(EnemyState.Strike)}, " +
                $"recovery {swing.Of(EnemyState.Recover)} (impact frame {impact} of 0-{last})");

            // ---- late in the wind-up (its last enemy.windupArmor seconds) a light hit only hurts; early, or heavy, it interrupts
            var cases = new (bool late, HitType type, float armor, bool swings, string what)[]
            {
                (true, HitType.Light, armor, true, "a light hit late in the wind-up does not stop the swing"),
                (false, HitType.Light, armor, false, "a light hit early in the wind-up interrupts it"),
                (true, HitType.Heavy, armor, false, "a heavy hit late in the wind-up interrupts it"),
                (true, HitType.Light, 0f, false, "enemy.windupArmor 0: a late light hit interrupts again"),
            };
            foreach (var c in cases)
            {
                yield return GameTime(() => mob.State == EnemyState.Chase, 3f);
                Enemy.WindupArmor = c.armor;
                mob.Teleport(9.2f, 1.5f); p.Teleport(8f, 1.5f, 1f);
                Ready(mob, true);
                yield return GameTime(() => mob.State == EnemyState.Windup && (!c.late || TimerOf(mob) <= armor - .05f), 2f);
                bool winding = mob.State == EnemyState.Windup;
                float left = TimerOf(mob); int hp = mob.hp;
                mob.TakeHit(Hit(mob, c.type));
                Check(winding && (mob.State == EnemyState.Windup) == c.swings && mob.hp == hp - 1,
                    $"{grunt.prefix}: {c.what} ({left:0.00} s of it left, now {mob.State})");
            }
            Enemy.WindupArmor = armor;

            // ---- a flinch starts on hurt frame 1 and holds frame 2 for a light hit, 3 for a heavy one
            var hurt = assets.Clip(grunt.prefix + "-hurt");
            int peak = hurt.impactFrame >= 0 ? hurt.impactFrame : 2;
            foreach (bool heavy in new[] { false, true })
            {
                yield return GameTime(() => mob.State == EnemyState.Chase, 3f);
                Ready(mob, false);
                mob.TakeHit(Hit(mob, heavy ? HitType.Heavy : HitType.Light));
                int first = view.clip == hurt ? view.frame : -1;
                var flinch = new Seen();
                yield return Follow(mob, hurt, flinch, 2f, () => mob.State != EnemyState.Stun);
                var f = flinch[EnemyState.Stun];
                int want = Mathf.Min(heavy ? peak + 1 : peak, hurt.FrameCount - 1);
                Check(first == 1 && Rising(f) && f[f.Count - 1] == want,
                    $"{grunt.prefix}: a {(heavy ? "heavy" : "light")} hit flinches from hurt frame {first} through {flinch.Of(EnemyState.Stun)} (holds {want})");
            }

            // ---- knocked down
            yield return GameTime(() => mob.State == EnemyState.Chase, 3f);
            Ready(mob, false);
            mob.TakeHit(Hit(mob, HitType.Down));
            yield return Falls(grunt.prefix, mob, assets.Clip(grunt.prefix + "-knockdown"), .6f);

            // ---- an elite is not flinched: hits wear down its poise (elite.poise of its health); the hit that empties it
            //      knocks it down for longer, on its own knock-down clip, and it gets up with full poise
            d.ClearEnemies(); yield return null;
            var eliteDef = Campaign.Chapters[0].elite;
            p.Heal(); p.Teleport(8f, 1.5f, 1f);
            var elite = d.SpawnCampaignEnemy(eliteDef, 9.4f, 1.5f);
            Ready(elite, false);
            int share = Mathf.Max(1, Mathf.RoundToInt(elite.maxHp * Enemy.ElitePoise));
            Check(elite.isElite && elite.poiseMax == share && elite.Poise == share,
                $"{eliteDef.prefix}: poise {elite.Poise}/{elite.poiseMax}, {Enemy.ElitePoise:0.##} of its {elite.maxHp} health");
            elite.TakeHit(Hit(elite, HitType.Light));
            elite.TakeHit(Hit(elite, HitType.Heavy));
            Check(elite.State == EnemyState.Chase && elite.Poise == share - 2,
                $"{eliteDef.prefix}: light and heavy hits do not flinch it (now {elite.State}), poise {elite.Poise}/{share}");
            int breaks = elite.PoiseBreaks;
            elite.TakeHit(Hit(elite, HitType.Light, elite.Poise));
            Check(elite.State == EnemyState.Air && elite.PoiseBreaks == breaks + 1 && elite.Poise == share,
                $"{eliteDef.prefix}: the hit that empties its poise knocks it off its feet (now {elite.State}), poise back to {elite.Poise}");
            yield return Falls(eliteDef.prefix, elite, assets.Clip(eliteDef.prefix + "-knockdown"), Enemy.EliteDownSeconds);
            Check(elite.State == EnemyState.Chase && elite.Poise == share,
                $"{eliteDef.prefix}: back on its feet with full poise {elite.Poise}/{share}");
            Enemy.ElitePoise = 0f;
            var plain = d.SpawnCampaignEnemy(eliteDef, 10.4f, 2.2f);
            Ready(plain, false);
            plain.TakeHit(Hit(plain, HitType.Light));
            Check(plain.State == EnemyState.Stun, $"elite.poise 0: an elite flinches like a grunt again (now {plain.State})");
            Enemy.ElitePoise = poise;

            // ---- no more than enemy.attackSlots grunts swing at one hero at once (0: no limit)
            foreach (int limit in new[] { slots, 0 })
            {
                d.ClearEnemies(); yield return null;
                Enemy.AttackSlots = limit;
                p.Heal(); p.Teleport(8f, 1.5f, 1f);
                var ready = new List<Enemy>();
                foreach (float x in new[] { 6.6f, 6.9f, 7.2f, 9.1f, 9.4f })   // all within reach on the hero's line
                    ready.Add(d.SpawnCampaignEnemy(grunt, x, 1.5f));
                foreach (var e in ready) Ready(e, true);
                yield return null;
                int swinging = ready.Count(e => e.State == EnemyState.Windup);
                Check(swinging == (limit > 0 ? Mathf.Min(limit, ready.Count) : ready.Count),
                    $"enemy.attackSlots {limit}: of {ready.Count} grunts ready at the same moment, {swinging} start to swing");
            }
            Enemy.AttackSlots = slots;

            // ---- and in a real scuffle
            d.ClearEnemies(); yield return null;
            p.Heal(); p.Teleport(8f, 1.5f, 1f); d.SnapCamera();
            var crowd = new List<Enemy>();
            var mobs = Campaign.Chapters[0].mobs;
            for (int i = 0; i < 6; i++)
                crowd.Add(d.SpawnCampaignEnemy(mobs[i % mobs.Length], (i & 1) == 0 ? 5.6f - .3f * i : 10.4f + .3f * i, .8f + .35f * (i % 4)));
            int most = 0, swings = 0, full = 0;
            var busy = new HashSet<Enemy>();
            for (float t = 0f; t < 8f; t += Time.deltaTime)
            {
                yield return null;
                foreach (var e in crowd)
                {
                    bool now = e && (e.State == EnemyState.Windup || e.State == EnemyState.Strike);
                    if (now) { if (busy.Add(e)) swings++; }
                    else busy.Remove(e);
                }
                most = Mathf.Max(most, busy.Count);
                if (busy.Count >= slots) full++;
                if (p.Hp < p.maxHp / 2) p.Heal();
            }
            Check(most <= slots && swings >= 3,
                $"six chapter 1 grunts around one hero for 8 s: {swings} swings, at most {most} at once ({full} frames at the limit of {slots})");

            yield return DashChecks(d, p);   // BossAutopilot.Dash.cs
            yield return RangedChecks(d, p);   // BossAutopilot.Ranged.cs
            yield return BlinkChecks(d, p);   // BossAutopilot.Blink.cs
            yield return AmbushChecks(d, p);   // BossAutopilot.Ambush.cs
            yield return ExtraMovesChecks(d, p);   // BossAutopilot.ExtraMoves.cs
            d.ClearEnemies();
            yield return new WaitForSecondsRealtime(.3f);
            Time.captureDeltaTime = capture;
        }

        /// Knocked down: it flies in the air frame, lies through the frames after it up to the down frame for `lying`
        /// seconds and gets up from the rise frame to the last.
        IEnumerator Falls(string who, Enemy e, LayeredClip kd, float lying)
        {
            var view = e.GetComponent<LayeredCharacterView>();
            int flying = view.clip == kd ? view.frame : -1;
            var seen = new Seen();
            yield return Follow(e, kd, seen, 5f, () => e.State == EnemyState.Chase);
            var down = seen[EnemyState.Down]; var up = seen[EnemyState.GetUp];
            float lay = seen.Seconds(EnemyState.Down);
            Check(kd && flying == kd.airFrame && Rising(down) && down[0] > kd.airFrame && down[down.Count - 1] == kd.downFrame &&
                  Rising(up) && up[0] == kd.riseFrame && up[up.Count - 1] == kd.FrameCount - 1 && Mathf.Abs(lay - lying) < .05f,
                $"{who}: knocked down it flies in frame {flying}, lies through {seen.Of(EnemyState.Down)} for {lay:0.00} s, gets up through " +
                $"{seen.Of(EnemyState.GetUp)} ({(kd ? kd.id : "no clip")}: air {(kd ? kd.airFrame : -1)}, down {(kd ? kd.downFrame : -1)}, " +
                $"rise {(kd ? kd.riseFrame : -1)}, last {(kd ? kd.FrameCount - 1 : -1)}; lies {lying:0.0#} s)");
        }
    }
}
#endif
