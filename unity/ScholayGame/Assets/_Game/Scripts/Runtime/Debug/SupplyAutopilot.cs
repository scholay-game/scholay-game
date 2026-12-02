using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// Automated check of the buff-then-repeat skills (ISkillSupply): for each converted skill of the four heroes it
    /// casts the skill in the legacy room, checks the supply is loaded and the cooldown has not started, holds J or K
    /// and checks the supply is spent, then waits for it to run out and checks the cooldown started only then.
    /// The melee buffs that were already timed (Yami's body arts, Relie's palms) are checked for the hold-K repeat.
    /// report.txt goes to <repo>/outputs/unity-supply/.
    public class SupplyAutopilot : MonoBehaviour
    {
        public static bool Requested, Done;
        public static string Report = "";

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

        static readonly (int hero, string id, char button, string name)[] Cases =
        {
            (0, "rhino.ustadi.rapid.ult", 'J', "牛犀犀 元素加特林"),
            (0, "rhino.tajriba.combo.a", 'K', "牛犀犀 闪电拳"),
            (0, "rhino.tajriba.combo.b", 'K', "牛犀犀 火焰拳"),
            (0, "rhino.tajriba.combo.ult", 'K', "牛犀犀 暴走拳"),
            (1, "gorilla.ustadi.rapid.a", 'J', "巴克 Origin-12"),
            (1, "gorilla.ustadi.rapid.b", 'J', "巴克 TS-12"),
            (1, "gorilla.ustadi.rapid.ult", 'J', "巴克 双乌兹"),
            (1, "gorilla.tajriba.combo.a", 'K', "巴克 托马斯"),
            (1, "gorilla.tajriba.combo.b", 'K', "巴克 大回环"),
            (2, "giraffe.ustadi.rapid.core", 'J', "雅美 3 连发"),
            (2, "giraffe.ustadi.rapid.a", 'J', "雅美 浮空追踪箭"),
            (3, "zebra.ustadi.rapid.core", 'J', "热烈 元素倾泻"),
            (3, "zebra.ustadi.rapid.a", 'J', "热烈 元素陨落"),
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

            string only = null;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-supply") only = args[i + 1];
            foreach (var c in Cases)
                if (only == null || c.id.StartsWith(only)) yield return RunCase(c.hero, c.id, c.button, c.name);
            if (only != null) { Finish(outDir); yield break; }
            yield return MeleeRepeat(2, "giraffe.tajriba.combo.a", "雅美 形意拳");
            Finish(outDir);
        }

        Skill Find(string id)
        {
            if (p.Kit is YamiKit yami) return yami.TestSkill(id);
            return p.Kit.PracticeSkill(id);
        }

        IEnumerator Prepare(int hero)
        {
            p.autoFire = false; p.autoMeleeHeld = false;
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
            Check(skill.CooldownLeft <= 0f, $"{name}: no cooldown while the supply lasts");

            // hold the button for a moment: the supply is spent
            if (button == 'J') p.autoFire = true; else p.autoMeleeHeld = true;
            yield return new WaitForSeconds(1.2f);
            int afterHold = p.Supply != null ? p.Supply.SupplyRemaining : 0;
            Check(afterHold < loaded, $"{name}: holding {button} spends it ({loaded} -> {afterHold})");

            // let go: the supply stays (Rhino's gatling and the stances let the hero walk meanwhile)
            p.autoFire = false; p.autoMeleeHeld = false;
            yield return new WaitForSeconds(.6f);
            if (p.Supply != null)
            {
                int idle = p.Supply.SupplyRemaining;
                yield return new WaitForSeconds(.5f);
                Check(p.Supply == null || p.Supply.SupplyRemaining == idle, $"{name}: letting go stops spending");
            }

            // hold until it runs out (or 16 s), then the cooldown must have started
            if (button == 'J') p.autoFire = true; else p.autoMeleeHeld = true;
            float until = Time.time + 16f;
            while (p.Supply != null && Time.time < until) yield return null;
            p.autoFire = false; p.autoMeleeHeld = false;
            Check(p.Supply == null, $"{name}: the supply runs out");
            Check(skill.CooldownLeft > 0f, $"{name}: the cooldown starts when it runs out ({skill.CooldownLeft:0.0} s)");
            yield return new WaitForSeconds(3.5f);   // Origin-12's recovery and the like end before the next case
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
            p.autoMeleeHeld = true;
            yield return new WaitForSeconds(1.5f);
            p.autoMeleeHeld = false;
            Check(p.MeleeSwings - before >= 3, $"{name}: holding K keeps swinging ({p.MeleeSwings - before} swings in 1.5 s)");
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
