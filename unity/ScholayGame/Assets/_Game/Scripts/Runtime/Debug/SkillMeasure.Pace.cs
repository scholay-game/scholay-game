#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    // 攻速 on K and the 速射 (主创 12-24; developer action skilldamage, k = one hero id or nothing, then ":pace"; ":pacerecord" prints the records only): every K and
    // every 速射 frame by frame at 60 frames a second. Without attack speed they must be what they were before it was wired in
    // (Before, recorded on master eb4f51347); with it only their time changes, never their hits, shots or lunge. ":pacetable"
    // measures what each deals with nothing on, with 攻速 +30% and with 火 at level 3. "rhino:gatling": 铁花加特林 on one enemy every half
    // metre from .5 to 10. [Pace] lines.
    public sealed partial class SkillMeasure
    {
        const float Frame = 1f / 60f;
        /// What one swing chain or one 速射 did, in frames from its first one.
        sealed class Trace
        {
            public readonly List<int> beats = new(), hits = new(), poses = new();
            public int end; public float moved; public long dealt; public int carried;
            public override string ToString() => $"{string.Join(",", beats)}|{string.Join(",", hits)}|{string.Join(",", poses)}|{end}|{moved:0.00}|{dealt}";
        }
        readonly object paceToken = new();
        int paceFails, seed;
        void Pace(bool ok, string what) { if (!ok) paceFails++; Debug.Log($"[Pace] {(ok ? "ok  " : "FAIL")} {what}"); }

        (int route, int stage) NodeOf(string id)
        {
            for (int r = 0; r < 6; r++) for (int s = 0; s < 4; s++) if (PracticeSkillBook.GuideId(Hero.Def.id, r, s) == id) return (r, s);
            return (-1, -1);
        }

        /// 60 frames a game second whatever the machine does, and nothing drawn meanwhile (it is far quicker).
        static void Unseen(bool on)
        {
            Time.captureDeltaTime = on ? Frame : 0f; Time.timeScale = on ? 1f : 2f;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = on ? 600 : 1;
            if (on) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
        }

        void Fast(float speed)
        {
            Hero.Stats.RemoveSource(paceToken);
            if (speed != 1f) Hero.Stats.Add(StatMod.Pct(Stat.AttackSpeed, speed - 1f), paceToken);
        }

        IEnumerator Ready(string id, float far)
        {
            var g = Growth();
            System.Array.Clear(g.levels, 0, g.levels.Length); g.order?.Clear();
            var (route, stage) = id == null ? (-1, -1) : NodeOf(id);
            if (route >= 0) g.levels[RunSkillGrowth.Node(route, stage)] = 1;
            yield return Setup(far, 1);
            for (int i = 0; i < 30; i++) yield return null;
        }

        /// One K chain to its last blow, or one K in the air; `armour` puts one of 巴克's on first.
        IEnumerator Swing(string armour, bool air, float speed, Trace t)
        {
            yield return Ready(armour, 1.2f);
            if (armour != null)
            {
                var skill = Hero.Kit.PracticeSkill(armour);
                skill.ReadyAt = 0f;
                if (!Hero.UseSkillForTest(skill)) { Pace(false, armour + " could not be put on"); yield break; }
                for (int i = 0; i < 150; i++) yield return null;
                Hero.Body.x = stand; if (Hero.Facing < 0f) Hero.Face(1f);
            }
            Fast(speed);
            yield return null;
            long before = Hp(); hits = 0; CombatEvents.Hit += Count;
            if (air) { Hero.autoJumpPress = true; for (int i = 0; i < 3; i++) yield return null; }
            float x = Hero.Body.x; int swings = Hero.MeleeCount, stage = -1, seen = 0, pose = -1; bool begun = false;
            Hero.autoMeleePress = true;
            for (int n = -1, i = 0; i < 300; i++)
            {
                yield return null;
                bool on = air ? Hero.InAirMelee : Hero.State == PlayerState.Melee;
                if (on) { if (!begun) { begun = true; n = 0; } else n++; }
                else if (begun) { t.end = n + 1; break; }
                if (!on) continue;
                if (Hero.MeleeCount != swings) { swings = Hero.MeleeCount; stage = Hero.ActiveMeleeStage; t.beats.Add(n); }
                if (hits != seen) { seen = hits; t.hits.Add(n); }
                if (Hero.View.frame != pose) { pose = Hero.View.frame; t.poses.Add(n); }
                if (!air && stage < Hero.LastMeleeStage) Hero.autoMeleePress = true;
            }
            t.moved = air ? 0f : Hero.Body.x - x;
            for (int i = 0; i < 30; i++) yield return null;
            CombatEvents.Hit -= Count;
            t.dealt = before - Hp();
            Fast(1f);
            if (armour != null) { ((BuckKit)Hero.Kit).Combat.ResetFumbo(); for (int i = 0; i < 60; i++) yield return null; }
        }

        /// One 速射 from the cast to its last shot, J held with 连点辅助, and what it left burning.
        IEnumerator Rapid(string id, float speed, Trace t, float far = 0f)
        {
            yield return Ready(id, far > 0f ? far : id == RhinoRapidBuff.GatlingId || id == "zebra.ustadi.rapid.a" ? 1.2f : 2.4f);   // 铁花加特林's sparks fly over whoever stands two steps off, 元素陨落's bolts come down anywhere round her
            var skill = Hero.Kit is YamiKit yami ? yami.TestSkill(id) : Hero.Kit.PracticeSkill(id);
            skill.ReadyAt = 0f;
            Fast(speed);
            Random.InitState(20261224 + seed);
            long before = Hp(); hits = 0; CombatEvents.Hit += Count;
            int carried = Hero.Rounds.Carried;
            bool cast = false;
            for (int i = 0; i < 300 && !(cast = Hero.UseSkillForTest(skill)); i++) yield return null;   // 巴克 may still be loading
            if (!cast) { Pace(false, $"{id} was not cast ({Hero.State}, supply {Hero.Supply})"); CombatEvents.Hit -= Count; Fast(1f); yield break; }
            for (int i = 0; i < 300 && Hero.Supply == null; i++) yield return null;
            Hero.autoTapAssist = true; Hero.autoFire = true;
            int left = Hero.Supply?.SupplyCapacity ?? 0;
            for (int n = 0, first = -1; n < 1200; n++)
            {
                yield return null;
                int now = Hero.Supply?.SupplyRemaining ?? 0;
                if (now != left) { if (first < 0) first = n; t.beats.Add(n - first); left = now; }
                if (now == 0) { t.end = n - first; break; }
                if (Mathf.Abs(Hero.Body.x - stand) > .05f && Hero.State == PlayerState.Free) Hero.Body.x = stand;
            }
            Hero.autoFire = false; Hero.autoTapAssist = false;
            t.carried = Hero.Rounds.Carried - carried;
            long hp = Hp();
            for (int i = 0, still = 0; i < 480 && still < 100; i++) { yield return null; long now = Hp(); if (now != hp) { hp = now; still = 0; } else still++; }
            CombatEvents.Hit -= Count;
            t.dealt = before - Hp(); t.hits.Add(hits);
            Fast(1f);
        }

        IEnumerable<(string name, string id, bool air)> Swinging()
        {
            yield return ("K", null, false); yield return ("空中 K", null, true);
            if (Hero.Def.id != "gorilla") yield break;
            yield return ("重铠一 K", "gorilla.fumbo.ride.a", false); yield return ("重铠二 K", "gorilla.fumbo.ride.b", false);
        }

        IEnumerator Paces(CharacterDef def, bool record)
        {
            Unseen(true); paceFails = 0;
            string h = def.id;
            foreach (var (name, id, air) in Swinging())
            {
                var plain = new Trace(); yield return Swing(id, air, 1f, plain);
                Same($"{h} {name}", plain, true);
                if (record) continue;
                foreach (var (speed, pace) in new[] { (1.3f, 1.3f), (2.6f, 1.5f), (.5f, .85f) })
                {
                    var t = new Trace(); yield return Swing(id, air, speed, t);
                    bool Near(List<int> a, List<int> b) => a.Count == b.Count && !a.Where((v, i) => Mathf.Abs(b[i] - v / pace) > 2f + i).Any();
                    Pace(Near(plain.beats, t.beats) && Near(plain.hits, t.hits) && Mathf.Abs(t.end - plain.end / pace) <= 4f && Mathf.Abs(t.moved - plain.moved) < .03f,
                        $"{h} {name} 攻速 ×{speed}: {plain.end} frames -> {t.end} (×{pace} wanted), blows at {string.Join(",", t.hits)}, moved {t.moved:0.00} (was {plain.moved:0.00})");
                }
            }
            for (int stage = 1; stage < 4; stage++)
            {
                string id = PracticeSkillBook.GuideId(h, 2, stage);
                var plain = new Trace(); yield return Rapid(id, 1f, plain);
                Same(id, plain, false);
                if (record) continue;
                foreach (var (speed, pace) in new[] { (1.3f, 1.3f), (2.6f, 1.5f), (.5f, .85f) })
                {
                    var t = new Trace(); yield return Rapid(id, speed, t);
                    float was = plain.end / (float)(plain.beats.Count - 1), now = t.end / (float)Mathf.Max(1, t.beats.Count - 1);
                    Pace(t.beats.Count == plain.beats.Count && Mathf.Abs(now - was / pace) <= 1f,
                        $"{id} 攻速 ×{speed}: {t.beats.Count} beats (was {plain.beats.Count}), one every {now * Frame:0.000} s (was {was * Frame:0.000}, ×{pace} wanted), dealt {t.dealt} (was {plain.dealt})");
                }
                // every shot asks once and carries one thing
                foreach (var affix in new[] { AmmoAffix.Fire, AmmoAffix.Ice, AmmoAffix.Shock })
                {
                    float single = AmmoTuning.StepSingle, spread = AmmoTuning.StepSpread;
                    AmmoTuning.StepSingle = AmmoTuning.StepSpread = 10f;
                    Hero.Rounds.Dev.Clear(); Hero.Rounds.Dev[affix] = 3; Hero.Rounds.Reset();
                    var on = AmmoAffixes.StatusOf(affix); stuckOn = 0; watching = on;
                    var t = new Trace(); yield return Rapid(id, 1f, t);
                    watching = null; Hero.Rounds.Dev.Clear(); Hero.Rounds.Reset();
                    AmmoTuning.StepSingle = single; AmmoTuning.StepSpread = spread;
                    int asks = id == "gorilla.ustadi.rapid.ult" ? t.beats.Count / 2 : t.beats.Count;   // 双乌兹's two guns fire in turn (12-25) and share one roll
                    Pace(t.carried == asks && stuckOn > 0, $"{id} {AmmoAffixes.NameOf(affix)}3: {t.carried} of {asks} asked and carried it, up to {stuckOn} stacks on the enemy, dealt {t.dealt} (plain {plain.dealt})");
                }
            }
            Unseen(false);
            Debug.Log($"[Pace] {h} {(paceFails == 0 ? "all ok" : paceFails + " FAILED")}");
        }

        StatusDef watching; int stuckOn;
        void Update() { if (watching != null) foreach (var (foe, _, _) in foes) if (foe && foe.Status) stuckOn = Mathf.Max(stuckOn, foe.Status.Stacks(watching)); }

        void Same(string what, Trace now, bool exact)
        {
            string got = now.ToString();
            Debug.Log($"[Pace] trace\t{what}\t{got}");
            if (!Before.TryGetValue(what, out string was)) { Pace(false, what + ": no record"); return; }
            string[] a = was.Split('|'), b = got.Split('|');
            // the blows' own dice differ from run to run: the damage is compared by its size
            long before = long.Parse(a[5]);
            // a 速射's wait ends on whatever frame comes next, and 0.2 s is 12 or 13 of them: two runs of the same code differ by
            // a frame a beat, so its beats are compared one wait at a time, and the whole within a twentieth
            static List<int> Waits(string beats)
            {
                var n = beats.Split(',').Select(int.Parse).ToList();
                return n.Skip(1).Select((v, i) => v - n[i]).ToList();
            }
            bool time;
            if (exact) time = a[0] == b[0] && a[1] == b[1] && a[2] == b[2] && a[3] == b[3] && a[4] == b[4];
            else
            {
                var w = Waits(a[0]); var v = Waits(b[0]);
                time = w.Count == v.Count && !w.Where((x, i) => Mathf.Abs(x - v[i]) > 1).Any() && Mathf.Abs(int.Parse(a[3]) - int.Parse(b[3])) <= Mathf.Max(2f, int.Parse(a[3]) * .05f);
            }
            // 元素陨落's bolts come down at random places: how many meet the one enemy says nothing
            Pace(time && (what == "zebra.ustadi.rapid.a" || Mathf.Abs(now.dealt - before) <= Mathf.Max(before * .25f, 10f)), $"{what} without attack speed: as before {(exact ? "frame by frame" : "to the frame")} ({time}), dealt {now.dealt} (was {before})");
        }

        /// The table for 总台: K 20 s on end and each 速射 over the time its shots take, a second.
        /// The whole 铁花加特林 on one enemy at each distance, to the end of its finish and what it left burning: how many of its
        /// sparks met it, and what they, the finish and the fire dealt.
        IEnumerator GatlingByRange()
        {
            const int Times = 4;
            Unseen(true);
            for (int step = 1; step <= 20; step++)
            {
                long sparks = 0, finish = 0, fire = 0; int struck = RhinoBatSpark.GatlingStruck;
                void Sum(HitEvent e) { if (e.source == DamageSource.Status) fire += e.damage; else if (e.damage >= 60) finish += e.damage; else sparks += e.damage; }
                CombatEvents.Hit += Sum;
                for (int r = 0; r < Times; r++)
                {
                    int finishes = RhinoRapidBuff.Finishes;
                    seed = r; yield return Rapid(RhinoRapidBuff.GatlingId, 1f, new Trace(), step * .5f);
                    for (int i = 0; i < 240 && RhinoRapidBuff.Finishes == finishes; i++) yield return null;
                    for (int i = 0; i < 200; i++) yield return null;
                }
                CombatEvents.Hit -= Sum;
                float Each(long sum) => sum / (float)Times;
                Debug.Log(System.FormattableString.Invariant($"[Pace] 加特林\t{step * .5f:0.0}\t整招 {Each(sparks + finish + fire):0}\t火花 {Each(sparks):0}\t收尾 {Each(finish):0}\t灼烧 {Each(fire):0}\t打中 {Each(RhinoBatSpark.GatlingStruck - struck):0.0} 粒"));
            }
            seed = 0;
            Debug.Log("[Pace] 加特林 done");
            Unseen(false);
        }

        IEnumerator PaceTable(CharacterDef def)
        {
            Unseen(true);
            foreach (var (name, speed, fire) in new[] { ("什么都不带", 1f, 0), ("攻速 +30%", 1.3f, 0), ("火 3 级", 1f, 3) })
            {
                Hero.Rounds.Dev.Clear(); if (fire > 0) Hero.Rounds.Dev[AmmoAffix.Fire] = fire;
                Hero.Rounds.Reset();
                yield return Ready(null, 1.2f);
                Fast(speed);
                long before = Hp();
                for (int i = 0; i < 60 * 20; i++)
                {
                    Hero.autoMeleePress = true;
                    if (Mathf.Abs(Hero.Body.x - stand) > .3f && Hero.State == PlayerState.Free) Hero.Body.x = stand;
                    yield return null;
                }
                Debug.Log($"[Pace] 表\t{def.displayName}\tK\t{name}\t{(before - Hp()) / 20f:0.0}");
                Fast(1f);
                for (int stage = 1; stage < 4; stage++)
                {
                    string id = PracticeSkillBook.GuideId(def.id, 2, stage);
                    long dealt = 0; float seconds = 0f; int shots = 0, Rounds = id == "zebra.ustadi.rapid.a" ? 12 : 3;   // 元素陨落's bolts come down anywhere round her
                    
                    for (int r = 0; r < Rounds; r++)
                    {
                        var t = new Trace(); seed = r; yield return Rapid(id, speed, t);
                        dealt += t.dealt; shots = t.beats.Count; seconds += t.end * Frame * shots / Mathf.Max(1, shots - 1);
                    }
                    Debug.Log($"[Pace] 表\t{def.displayName}\t{id}\t{name}\t{dealt / seconds:0.0}\t整招 {dealt / (float)Rounds:0}\t{seconds / Rounds:0.00} 秒\t{shots} 发");
                }
            }
            Hero.Rounds.Dev.Clear(); Hero.Rounds.Reset(); seed = 0;
            Unseen(false);
        }

        /// Beats | blows | pose changes | end | lunge | damage, on master eb4f51347 before the wiring.
        static readonly Dictionary<string, string> Before = new()
        {
            ["rhino K"] = "0,13,26,38|8,21,35,46|0,1,3,6,8,13,14,15,17,18,20,21,27,28,30,31,35,38,39,40,42,44,46,51,56,60,65|70|1.08|197",
            ["rhino 空中 K"] = "0|7|0,1,3,5,7,9,11|13|0.00|35",
            ["rhino.ustadi.rapid.a"] = "0,12,25,38,50,62,75,87,100,113,125,137|41||137|0.00|326",
            ["rhino.ustadi.rapid.b"] = "0,8,16,24,32,40,48,56,64,72,80,88,96,104,112,120,128,136,144,152|111||152|0.00|575",
            ["rhino.ustadi.rapid.ult"] = "0,6,12,18,24,30,36,42,48,54,60,66,72,78,84,90,96,102,108,114,120,126,132,138,144,150,156,162,168,174,180,186,192,198,204,210,216,222,228,234|134||234|0.00|931",
            ["gorilla K"] = "0,12,26,40|5,19,33,51|0,3,5,7,10,12,16,19,21,24,26,30,33,35,38,40,42,44,46,48,49,51,55,60,64,68|72|0.68|290",
            ["gorilla 空中 K"] = "0|5|0,1,3,5,7,9,11|13|0.00|58",
            ["gorilla 重铠一 K"] = "0,12,26,40|5,19,33,51|0,3,5,10,12,16,19,24,26,30,33,38,40,44,46,49,51,60,68|72|0.68|283",
            ["gorilla 重铠二 K"] = "0,12,26,40|5,19,33,51|0,3,5,10,12,16,19,24,26,30,33,38,40,44,46,49,51,60,68|72|0.68|281",
            ["gorilla.ustadi.rapid.a"] = "0,11,25,36,49,60,73,84,96,108|90||108|0.00|1045",
            ["gorilla.ustadi.rapid.ult"] = "0,2,6,9,12,15,18,20,24,26,29,32,36,39,42,45,48,51,54,57,60,62,66,69,72,75,78,81,84,87,90,92,96,99,102,105,108,111,114,117|40||117|0.00|1972",
            ["giraffe K"] = "0,13,26,39|8,21,34,47|0,1,3,6,8,13,14,17,21,25,27,34,38,40,41,43,45,47,53,59,65|71|1.44|167",
            ["giraffe 空中 K"] = "0|6|0,1,3,4,6,8,9,11|13|0.00|32",
            ["giraffe.ustadi.rapid.a"] = "0,7,14,21,28,35,42,49,56,63,70,77,84,91,98|15||98|0.00|420",
            ["giraffe.ustadi.rapid.b"] = "0,11,22,33,44,55,66,77,88,99|9||99|0.00|567",
            ["giraffe.ustadi.rapid.ult"] = "0,10,20,30,40,50,60,70,80,90,100,110|24||110|0.00|1044",
            ["zebra K"] = "0,13,26,39|8,21,34,47|0,1,3,6,8,13,14,16,19,21,26,27,30,34,38,40,43,47,51,55,59,63,67|71|1.44|185",
            ["zebra 空中 K"] = "0|4|0,1,3,4,6,8,9,11|13|0.00|35",
            ["zebra.ustadi.rapid.a"] = "0,19,37,56,75,94,112,131,150,169,187,206,225,244,262,281,300,319,337,356|13||356|0.00|237",
            ["zebra.ustadi.rapid.b"] = "0,24,48,73,97,121,146,170|53||170|0.00|684",
            ["zebra.ustadi.rapid.ult"] = "0,12,24,36,48,60,72,84,96,108,120,132,144,156,168,180,192,204,216,228,240,252,264,276,288,300,312,324,336,348|39||348|0.00|1149",
            ["gorilla.ustadi.rapid.b"] = "0,20,40,63,81,103,121,143,161,182|90||182|0.00|884",
        };
    }
}
#endif
