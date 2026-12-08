#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Linq;

namespace ScholayGame
{
    /// Pure checks of the one-row skill layout (SkillLoadout) against 职业与流派「局内」. Run by
    /// EditorTools.SkillRowRegression; needs no scene.
    public static class SkillRowCheck
    {
        static readonly (string hero, int open)[] OpenRoutes = { ("rhino", 5), ("gorilla", 4), ("giraffe", 2), ("zebra", 1) };

        /// Returns the number of failed checks; every result goes to log.
        public static int Run(Action<string> log)
        {
            int failures = 0;
            void Check(bool ok, string label)
            {
                if (!ok) failures++;
                log((ok ? "PASS " : "FAIL ") + label);
            }

            Check(SkillLoadout.Route(2, 4) == 2 && SkillLoadout.Stage(2) == 0 && SkillLoadout.Route(6, 4) == 4 &&
                SkillLoadout.Stage(6) == 1 && SkillLoadout.Stage(7) == 2 && SkillLoadout.Stage(8) == 3,
                "slots 1-6 are the six cores, slots 7-9 the main route's A, B and ultimate");
            UniversalInputs(Check);
            foreach (var (hero, open) in OpenRoutes)
            {
                string Id(int route, int stage) => PracticeSkillBook.GuideId(hero, route, stage);
                bool guide = true;
                for (int route = 0; route < SkillLoadout.Cores; route++) guide &= PracticeSkillBook.RouteEntry(hero, route) != null;
                Check(guide, hero + ": all six routes are in the field guide");
                Check(SkillLoadout.OpenRoute(hero) == open, hero + ": open route is " + Id(open, 0).Replace(".core", ""));

                var row = new string[SkillLoadout.Count];
                RhinoSpecialization.Fill(row, RhinoSpecialization.Modern, hero, Id);
                bool cores = true, empty = true;
                for (int i = 0; i < SkillLoadout.Cores; i++) cores &= row[i] == Id(i, 0);
                for (int i = SkillLoadout.Cores; i < row.Length; i++) empty &= row[i] == null;
                Check(cores && empty, hero + ": a fresh study shows the six cores on slots 1-6 and leaves 7-9 empty");

                int other = (open + 1) % SkillLoadout.Cores, learned = RhinoSpecialization.Modern;
                for (int stage = 1; stage <= 3; stage++)
                    learned = RhinoSpecialization.Learn(RhinoSpecialization.Learn(learned, open, stage), other, stage);
                RhinoSpecialization.Fill(row, learned, hero, Id);
                Check(row[6] == Id(open, 1) && row[7] == Id(open, 2) && row[8] == Id(open, 3),
                    hero + ": learned open-route A, B and ultimate fill slots 7-9");
                bool hidden = !RhinoSpecialization.Includes(learned, hero, other, 1) && !RhinoSpecialization.Includes(learned, hero, other, 3);
                foreach (var id in row) hidden &= id == null || id.EndsWith(".core") || id.StartsWith(Id(open, 0).Replace(".core", "."));
                Check(hidden, hero + ": another route's learned A, B and ultimate stay hidden");
                Check(SkillLoadout.Playable(hero, other, 0) && !SkillLoadout.Playable(hero, other, 2) && SkillLoadout.Playable(hero, open, 3),
                    hero + ": every core plays; later stages only on the open route");
                GrowthTree(Check, hero, open);
            }
            return failures;
        }

        // 两层技能树 (RunSkillGrowth): a fresh run, the General layer, the closed branches and the number keys' order.
        static void GrowthTree(Action<bool, string> Check, string hero, int open)
        {
            var g = new RunSkillGrowth();
            g.Ensure(hero, 1);
            int other = (open + 1) % RunSkillGrowth.Routes, own = StudyResource.Order(other)[0];
            bool keys = true;
            for (int key = 0; key < RunSkillGrowth.Keys; key++) keys &= g.KeyNode(key) == RunSkillGrowth.Node(open, key + 1);
            Check(g.levels.Length == RunSkillGrowth.Nodes && g.Level(open, 0) == 1 && g.levels.Sum() == 1 && keys && !g.AnyStudyable(hero),
                hero + ": a fresh run knows only its main core; keys 1-3 hold the main branch's A, B, ultimate");
            Check(g.StudyBlock(hero, other, 0) == StudyResource.Names[own] + "不足" && g.StudyBlock(hero, other, 1) == "未开放" &&
                g.StudyBlock(hero, open, 3) == "先学任一中级", hero + ": another core waits for its resource, its branch is closed, the ultimate waits for a middle");
            g.Add(own, 1);
            Check(g.AnyStudyable(hero) && g.Study(hero, other, 0) && g.Level(other, 0) == 1 && g.Held(own) == 0 && g.Spent(own) == 1,
                hero + ": one " + StudyResource.Names[own] + " learns the " + PlayerController.TriggerLabel(other) + " core");
            Check(SkillLoadout.Locate(hero, other, open, g, out int r, out int st) && r == other && st == 0 &&
                SkillLoadout.Locate(hero, SkillLoadout.Cores, open, g, out r, out st) && r == open && st == 1,
                hero + ": the core sits on its universal input, middle A on key 1");
            Check(g.SwapKeys(0, 2) && SkillLoadout.Locate(hero, SkillLoadout.Cores, open, g, out r, out st) && st == 3 &&
                SkillLoadout.Locate(hero, SkillLoadout.Cores + 2, open, g, out r, out st) && st == 1 && !g.SwapKeys(1, 1),
                hero + ": dragging key 1 onto key 3 trades the ultimate and middle A");
            var copy = UnityEngine.JsonUtility.FromJson<RunSkillGrowth>(UnityEngine.JsonUtility.ToJson(g));
            copy.Ensure(hero, 1);
            Check(copy.KeyNode(0) == RunSkillGrowth.Node(open, 3) && copy.Level(other, 0) == 1, hero + ": the order and the tree survive a save");
            copy.keys = new[] { RunSkillGrowth.Node(other, 1), -1, 7 };
            copy.Ensure(hero, 1);
            Check(copy.KeyNode(0) == RunSkillGrowth.Node(open, 1) && copy.KeyNode(2) == RunSkillGrowth.Node(open, 3),
                hero + ": a key order that is not the main branch's three moves starts over");
            // 营地试炼 keeps its own order per hero (PlayerPrefs under this data path); trade and trade back.
            int first = SkillLoadout.PracticeStage(hero, 0), third = SkillLoadout.PracticeStage(hero, 2);
            bool traded = SkillLoadout.SwapPracticeKeys(hero, 0, 2);
            Check(traded && SkillLoadout.PracticeStage(hero, 0) == third && SkillLoadout.PracticeStage(hero, 2) == first &&
                SkillLoadout.Locate(hero, SkillLoadout.Cores + 2, open, null, out r, out st) && r == open && st == first &&
                SkillLoadout.SwapPracticeKeys(hero, 0, 2) && SkillLoadout.PracticeStage(hero, 0) == first && !SkillLoadout.SwapPracticeKeys(hero, 1, 3),
                hero + ": the camp trial's number keys trade places and trade back");
        }

        // 技能栏通用输入: what each slot shows, the gamepad's slot walk and the chord window (PlayerController.UniversalInput).
        static void UniversalInputs(Action<bool, string> Check)
        {
            string labels = "";
            for (int i = 0; i < SkillLoadout.Count; i++) labels += PlayerController.TriggerLabel(i) + " ";
            Check(labels == "空格+L 被动 J+L 长按J 长按K K+L 1 2 3 ", "slots show 空格+L 被动 J+L 长按J 长按K K+L, then keys 1-3 (" + labels.Trim() + ")");
            Check(PlayerController.StepPadSlot(0, 1) == 7 && PlayerController.StepPadSlot(6, -1) == 8 &&
                PlayerController.StepPadSlot(8, 1) == 6 && PlayerController.StepPadSlot(7, 1) == 8,
                "the gamepad's D-pad walks slots 7-9 only");
            const int none = -1, rapid = PlayerController.RapidSlot, combo = PlayerController.ComboSlot;
            float w = PlayerController.ChordWindow;
            var chords = new ChordReader();
            int jThenL = chords.Read(10f, true, false, false, false) == none ? chords.Read(10f + w * .7f, false, false, true, false) : -9;
            chords = new ChordReader();
            int lThenK = chords.Read(20f, false, false, true, false) == none ? chords.Read(20f + w * .7f, false, true, false, false) : -9;
            chords = new ChordReader();
            int late = chords.Read(30f, false, true, false, false) == none ? chords.Read(30f + w * 1.4f, false, false, true, false) : -9;
            chords = new ChordReader();
            int together = chords.Read(40f, true, false, true, false);
            int noChain = chords.Read(40f + w * .3f, false, false, true, false);
            int padJ = new ChordReader().Read(50f, true, false, false, true), padK = new ChordReader().Read(50f, false, true, false, true);
            Check(jThenL == rapid && lThenK == combo && late == none && together == rapid && noChain == none && padJ == rapid && padK == combo,
                $"J+L and K+L within {w:0.00} s in either order or with LB, not later, not chained ({jThenL} {lThenK} {late} {together} {noChain} {padJ} {padK})");

            // 接招 (PlayerController.Catch): the version plan's first numbers, the window counted from the stance, the powers
            float cw = PlayerController.CatchWindow;
            Check(Math.Abs(cw - .15f) < 1e-4f && Math.Abs(PlayerController.CatchCut - .5f) < 1e-4f && PlayerController.CatchChargeMax == 1 &&
                PlayerController.MaxFollowers == 3 && Math.Abs(PlayerController.PassiveChance - .15f) < 1e-4f,
                $"接招 starts at a {cw:0.00} s window, half damage tanked, 攒劲 up to 1; the passive at 15% and 3 followers");
            Check(PlayerController.CatchOutcome(0f) == CatchResult.Precise && PlayerController.CatchOutcome(cw) == CatchResult.Precise &&
                PlayerController.CatchOutcome(cw + .01f) == CatchResult.Tanked && PlayerController.CatchOutcome(-.01f) == CatchResult.Tanked,
                $"a blow up to {cw:0.00} s into the stance is 精准, later is 硬扛");
            Check(PlayerController.CatchPower(CatchResult.Precise, 0) == 2f && PlayerController.CatchPower(CatchResult.Tanked, 1) == 1.5f &&
                PlayerController.CatchPower(CatchResult.Tanked, 4) == 1.5f && PlayerController.CatchPower(CatchResult.Plain, 0) == 1f,
                "the counter hits ×2, a release after 攒劲 ×1.5 however many blows were taken, an untouched release ×1");
        }
    }
}
#endif
