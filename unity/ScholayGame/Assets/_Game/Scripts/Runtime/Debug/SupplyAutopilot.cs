using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// Automated check of the buff-then-repeat skills (ISkillSupply): for each converted skill of the four heroes it
    /// casts the skill in the legacy room, checks the supply is loaded and the cooldown has not started, holds J or K
    /// and checks the supply is spent, then waits for it to run out and checks the cooldown started only then.
    /// Timed melee buffs (Relie's palms) are checked for the hold-K repeat (MeleeRepeat); Yami's Tb stances are cases since 12-21.
    /// report.txt goes to <repo>/outputs/unity-supply/.
    public class SupplyAutopilot : MonoBehaviour
    {
        public static bool Requested, Done;
        public static string Report = "";
        /// Optional skill id prefix (same as -supply on the command line, which wins); empty = all cases.
        public static string Only = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested || FindFirstObjectByType<SupplyAutopilot>()) return;
            Done = false;
            new GameObject("SupplyAutopilot").AddComponent<SupplyAutopilot>();
        }

        readonly StringBuilder log = new();
        int fails;
        LevelDirector d;
        PlayerController p;

        void Check(bool ok, string what)
        {
            if (!ok) fails++;
            log.AppendLine((ok ? "ok   " : "FAIL ") + what);
            Debug.Log("[SupplyAutopilot] " + (ok ? "ok   " : "FAIL ") + what);
        }

        // The rapid cores are 居合 now (M3), instant moves checked in LevelAutopilot's inputs section, not supplies.
        static readonly (int hero, string id, char button, string name)[] Cases =
        {
            (0, "rhino.ustadi.rapid.a", 'J', "牛犀犀 火流星"),
            (0, "rhino.ustadi.rapid.b", 'J', "牛犀犀 火树银花"),
            (0, "rhino.ustadi.rapid.ult", 'J', "牛犀犀 铁花加特林"),
            (0, "rhino.tajriba.combo.a", 'K', "牛犀犀 推山"),
            (0, "rhino.tajriba.combo.b", 'K', "牛犀犀 掀天"),
            (0, "rhino.tajriba.combo.ult", 'K', "牛犀犀 万犀"),
            (1, "gorilla.ustadi.rapid.a", 'J', "巴克 Origin-12"),
            (1, "gorilla.ustadi.rapid.b", 'J', "巴克 TS-12"),
            (1, "gorilla.ustadi.rapid.ult", 'J', "巴克 双乌兹"),
            (1, "gorilla.tajriba.combo.a", 'K', "巴克 托马斯"),
            (1, "gorilla.tajriba.combo.b", 'K', "巴克 大回环"),
            (1, "gorilla.tajriba.combo.ult", 'K', "巴克 咏春寸拳"),
            (2, "giraffe.ustadi.rapid.a", 'J', "雅美 浮空追踪箭"),
            (2, "giraffe.ustadi.rapid.b", 'J', "雅美 神圣箭雨"),
            (2, "giraffe.ustadi.rapid.ult", 'J', "雅美 神剑御雷"),
            (2, "giraffe.tajriba.combo.a", 'K', "雅美 形意拳"),
            (2, "giraffe.tajriba.combo.b", 'K', "雅美 无影腿"),
            (2, "giraffe.tajriba.combo.ult", 'K', "雅美 黑手"),
            (3, "zebra.ustadi.rapid.a", 'J', "热烈 元素陨落"),
            (3, "zebra.ustadi.rapid.b", 'J', "热烈 元素狂涌"),
            (3, "zebra.ustadi.rapid.ult", 'J', "热烈 元素之门"),
        };

        IEnumerator Start()
        {
            Application.targetFrameRate = 60;
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/unity-supply"));
            Directory.CreateDirectory(outDir);
            yield return null;
            d = FindFirstObjectByType<LevelDirector>();
            if (!d || d.CampaignMode) { Check(false, "legacy level not running"); Finish(outDir); yield break; }
            d.AutoWaves = false; d.RestartEnabled = false; d.ClearEnemies();
            p = d.Player;
            foreach (var h in d.Heroes.ToArray())
                if (h && h != p) { if (h.Body && h.Body.shadow) Destroy(h.Body.shadow.gameObject); Destroy(h.gameObject); }
            d.Heroes.RemoveAll(h => h != p);
            p.keyboardEnabled = false;
            p.maxHp = 1000000; p.Heal();

            string only = string.IsNullOrEmpty(Only) ? null : Only;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-supply") only = args[i + 1];
            foreach (var c in Cases)
                if (only == null || c.id.StartsWith(only)) yield return RunCase(c.hero, c.id, c.button, c.name);
            if (only != null) { Finish(outDir); yield break; }
            Finish(outDir);
        }

        Skill Find(string id)
        {
            if (p.Kit is YamiKit yami) return yami.TestSkill(id);
            return p.Kit.PracticeSkill(id);
        }

        IEnumerator Prepare(int hero)
        {
            p.autoFire = false; p.autoMeleeHeld = false; p.autoTapAssist = false;
            float wait = Time.time + 8f;
            while (p.CharIndex != hero && Time.time < wait) { if (p.SwitchTo(hero)) break; yield return new WaitForSeconds(.25f); }
            while ((p.CharIndex != hero || p.Def.id != CharacterDef.Roster[hero].id || p.State != PlayerState.Free) && Time.time < wait)
                yield return null;
            yield return new WaitForSeconds(.4f);
            d.ClearEnemies();
            p.Heal();
            p.Teleport(6f, 1.5f, 1f);
            var dummy = d.SpawnBoss(10f, 1.5f, "prince");   // something to shoot at that does not die
            dummy.maxHp = dummy.hp = 1000000; dummy.poiseMax = 100000000;
            Enemy.AiPaused = true;
            yield return new WaitForSeconds(.3f);
        }

        IEnumerator RunCase(int hero, string id, char button, string name)
        {
            yield return Prepare(hero);
            var skill = Find(id);
            if (skill == null) { Check(false, $"{name}: skill {id} not found"); yield break; }
            skill.ReadyAt = 0f;
            string said = null;
            System.Action<string> listen = m => said ??= m;
            p.Notice += listen;
            bool cast = p.UseSkillForTest(skill);
            float appear = Time.time + 3f;   // ultimates play their wind-up first
            while (p.Supply == null && Time.time < appear) yield return null;
            p.Notice -= listen;
            var supply = p.Supply;
            Check(cast && supply != null, $"{name}: casting loads a supply ({(supply != null ? supply.SupplyLabel : "none")}; cast {cast}, said \"{said}\")");
            if (supply == null) yield break;
            int loaded = supply.SupplyRemaining;
            bool rhinoUa = id.StartsWith(RhinoRapidBuff.Group + ".");
            if (rhinoUa)
                Check(supply is FireSupply && loaded == RhinoRapidBuff.Shots(id),
                    $"{name}: loads {RhinoRapidBuff.Shots(id)} shots of iron sparks ({supply.GetType().Name}, {loaded})");
            int rhinoShots = RhinoRapidBuff.ShotsFired, rhinoFans = RhinoBatSpark.Fans, rhinoFinishes = RhinoRapidBuff.Finishes,
                sparksDown = RhinoBatSpark.GatlingDown, sparksFaded = RhinoBatSpark.GatlingFaded;
            Check(skill.CooldownLeft <= 0f, $"{name}: no cooldown while the supply lasts");

            // tap buffs (FireSupply, ComboStance) spend one unit per tap; holding J charges instead, and only
            // 连点辅助 makes a hold spend. Channelled supplies (gatling, Buck's guns) spend while held.
            bool tap = supply is FireSupply || supply is ComboStance;
            if (supply is FireSupply { HoldRepeats: true })
            {   // 牛犀犀 打铁花速射 (主创 12-21「按住 J = 一直连点」): holding J keeps firing without 连点辅助, and charges nothing
                float powerBefore = p.LastRangedPower;
                Hold(button, true);
                yield return new WaitForSeconds(.8f);
                int afterHeld = p.Supply != null ? p.Supply.SupplyRemaining : 0;
                Check(afterHeld < loaded - 1, $"{name}: holding {button} keeps firing without 连点辅助 ({loaded} -> {afterHeld})");
                Hold(button, false);
                yield return new WaitForSeconds(.4f);
                Check(p.LastRangedPower <= 1f || p.LastRangedPower == powerBefore, $"{name}: letting go of the held J releases no charged shot (power {p.LastRangedPower:0.00})");
                Check(RhinoRapidBuff.ShotsFired - rhinoShots == RhinoBatSpark.Fans - rhinoFans && RhinoRapidBuff.ShotsFired > rhinoShots,
                    $"{name}: each J spent throws one handful of iron sparks (shots {RhinoRapidBuff.ShotsFired - rhinoShots}, spark fans {RhinoBatSpark.Fans - rhinoFans})");
            }
            else if (tap)
            {
                Hold(button, true);
                yield return new WaitForSeconds(.8f);
                int afterPlainHold = p.Supply != null ? p.Supply.SupplyRemaining : 0;
                Check(afterPlainHold >= loaded - 1, $"{name}: holding {button} without 连点辅助 spends at most the first tap ({loaded} -> {afterPlainHold})");
                Hold(button, false);
                yield return new WaitForSeconds(.4f);
                if (button == 'J') Check(p.LastRangedPower > 1f, $"{name}: letting go of a held J releases a charged shot (power {p.LastRangedPower:0.00})");
                loaded = p.Supply != null ? p.Supply.SupplyRemaining : 0;
                yield return Tap(button, 1.2f);
                int afterTaps = p.Supply != null ? p.Supply.SupplyRemaining : 0;
                Check(afterTaps < loaded, $"{name}: tapping {button} spends it ({loaded} -> {afterTaps})");
                if (rhinoUa)
                    Check(RhinoRapidBuff.ShotsFired - rhinoShots == RhinoBatSpark.Fans - rhinoFans && RhinoRapidBuff.ShotsFired > rhinoShots,
                        $"{name}: each J spent throws one handful of iron sparks (shots {RhinoRapidBuff.ShotsFired - rhinoShots}, spark fans {RhinoBatSpark.Fans - rhinoFans})");
            }
            else
            {
                // hold the button for a moment: the supply is spent
                Hold(button, true);
                yield return new WaitForSeconds(1.2f);
                int afterHold = p.Supply != null ? p.Supply.SupplyRemaining : 0;
                Check(afterHold < loaded, $"{name}: holding {button} spends it ({loaded} -> {afterHold})");
            }

            // let go: the supply stays (Rhino's gatling and the stances let the hero walk meanwhile)
            Hold(button, false);
            yield return new WaitForSeconds(.6f);
            if (p.Supply != null)
            {
                int idle = p.Supply.SupplyRemaining;
                yield return new WaitForSeconds(.5f);
                Check(p.Supply == null || p.Supply.SupplyRemaining == idle, $"{name}: letting go stops spending");
            }

            // 铁花加特林's finish needs sparks that come down on the floor: the dummy stands right where they land and took
            // nearly all of them (one or two embers left, now and then none), so it steps behind him for the rest
            if (id == RhinoRapidBuff.GatlingId)
                foreach (var e in Enemy.All) if (e && e.Alive) e.Teleport(1.5f, 1.5f);

            // hold (with 连点辅助 for tap buffs) until it runs out (or 16 s), then the cooldown must have started
            p.autoTapAssist = tap;
            Hold(button, true);
            float until = Time.time + 16f;
            while (p.Supply != null && Time.time < until) yield return null;
            Hold(button, false);
            p.autoTapAssist = false;
            Check(p.Supply == null, $"{name}: the supply runs out");
            Check(skill.CooldownLeft > 0f, $"{name}: the cooldown starts when it runs out ({skill.CooldownLeft:0.0} s)");
            if (id == RhinoRapidBuff.GatlingId)
            {   // the 40th shot's sparks come down, then every ember still glowing bursts
                float by = Time.time + 3.5f;
                while (RhinoRapidBuff.Finishes == rhinoFinishes && Time.time < by) yield return null;
                Check(RhinoRapidBuff.Finishes == rhinoFinishes + 1 && RhinoRapidBuff.LastFinishEmbers > 0,
                    $"{name}: once the 40th shot is down the embers on the floor burst together ({RhinoRapidBuff.Finishes - rhinoFinishes} finish, {RhinoRapidBuff.LastFinishEmbers} embers; of {40 * 3} sparks {RhinoBatSpark.GatlingDown - sparksDown} came down, {RhinoBatSpark.GatlingFaded - sparksFaded} ran out of life in the air)");
            }
            if (id == RhinoRapidBuff.GatlingId) yield return GatlingBesideBig(name);
            yield return new WaitForSeconds(3.5f);   // Origin-12's recovery and the like end before the next case
        }

        /// Right beside a boss, where nearly every spark hits it and hardly one comes down: the 40 shots still end in a finish.
        IEnumerator GatlingBesideBig(string name)
        {
            yield return Prepare(0);
            Enemy big = null;
            foreach (var e in Enemy.All) if (e && e.Alive) big = e;
            p.Teleport(big.X - big.halfWidth - 1f, big.Depth, 1f);
            var skill = Find(RhinoRapidBuff.GatlingId);
            skill.ReadyAt = 0f;
            bool cast = p.UseSkillForTest(skill);
            float until = Time.time + 3f;
            while (p.Supply == null && Time.time < until) yield return null;
            int finishes = RhinoRapidBuff.Finishes, struck = RhinoBatSpark.GatlingStruck, down = RhinoBatSpark.GatlingDown, bursts = 0;
            void Count(HitEvent hit) { if (hit.target == (ICombatant)big && hit.damage >= 60) bursts++; }
            CombatEvents.Hit += Count;
            Hold('J', true);
            until = Time.time + 16f;
            while (p.Supply != null && Time.time < until) yield return null;
            Hold('J', false);
            until = Time.time + 3.5f;
            while (RhinoRapidBuff.Finishes == finishes && Time.time < until) yield return null;
            CombatEvents.Hit -= Count;
            Check(cast && RhinoRapidBuff.Finishes == finishes + 1 && RhinoRapidBuff.LastFinishEmbers > 0 && bursts == 1,
                $"{name}: beside a boss the finish bursts too, and strikes it once ({RhinoBatSpark.GatlingStruck - struck} sparks hit it, " +
                $"{RhinoBatSpark.GatlingDown - down} came down, {RhinoRapidBuff.LastFinishEmbers} embers, struck {bursts}×)");
        }

        IEnumerator MeleeRepeat(int hero, string id, string name)
        {
            yield return Prepare(hero);
            var skill = Find(id);
            if (skill == null) { Check(false, $"{name}: skill {id} not found"); yield break; }
            skill.ReadyAt = 0f;
            Check(p.UseSkillForTest(skill), $"{name}: buff on");
            yield return new WaitForSeconds(.3f);
            int before = p.MeleeSwings;
            yield return Tap('K', 1.5f);
            Check(p.MeleeSwings - before >= 3, $"{name}: tapping K keeps swinging ({p.MeleeSwings - before} swings in 1.5 s)");
            yield return new WaitForSeconds(.6f);
            before = p.MeleeSwings;
            p.autoMeleeHeld = true;
            yield return new WaitForSeconds(1.2f);
            Check(p.MeleeSwings - before <= 1, $"{name}: holding K without 连点辅助 does not repeat ({p.MeleeSwings - before} swings)");
            p.autoTapAssist = true;
            before = p.MeleeSwings;
            yield return new WaitForSeconds(1.5f);
            p.autoMeleeHeld = false; p.autoTapAssist = false;
            Check(p.MeleeSwings - before >= 3, $"{name}: with 连点辅助 holding K keeps swinging ({p.MeleeSwings - before} swings in 1.5 s)");
        }

        void Hold(char button, bool on)
        {
            if (button == 'J') p.autoFire = on; else p.autoMeleeHeld = on;
        }

        // ten taps a second, each a press and release within one frame
        IEnumerator Tap(char button, float seconds)
        {
            float until = Time.time + seconds;
            while (Time.time < until)
            {
                if (button == 'J') p.autoFirePress = true; else p.autoMeleePress = true;
                yield return new WaitForSeconds(.1f);
            }
        }

        void Finish(string outDir)
        {
            Enemy.AiPaused = false;
            log.AppendLine(fails == 0 ? "STATUS OK" : $"STATUS FAIL ({fails})");
            Report = log.ToString();
            File.WriteAllText(Path.Combine(outDir, "report.txt"), Report);
            Debug.Log("[SupplyAutopilot]\n" + Report);
            Done = true;
        }
    }
}
