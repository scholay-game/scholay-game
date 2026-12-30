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
                SkillLoadout.Stage(6) == 1 && SkillLoadout.Stage(7) == 2 && SkillLoadout.Stage(8) == 3 && SkillLoadout.Stage(9) == -1 &&
                SkillLoadout.Stage(13) == -1 && SkillLoadout.Count == 14 && RunSkillGrowth.Keys == 8,
                "slots 1-6 are the six cores, then eight quick slots: keys 1-3 start with the main route's A, B and ultimate, 4-8 empty");
            UniversalInputs(Check);
            SlotMap(Check);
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
                Check(cores && empty, hero + ": a fresh study shows the six cores on slots 1-6 and leaves the quick slots empty");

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
                    hero + ": every core plays; later stages only on the open route (the permanent record)");
                Check(SkillLoadout.Learnable(hero, other, 2) && SkillLoadout.Learnable(hero, other, 3) && !SkillLoadout.Learnable(hero, other, 4),
                    hero + ": in a run every route's middle moves and ultimate can be learned (六条路线都能学)");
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
            for (int key = 0; key < RunSkillGrowth.Keys; key++) keys &= g.KeyNode(key) == (key < 3 ? RunSkillGrowth.Node(open, key + 1) : -1);
            Check(g.levels.Length == RunSkillGrowth.Nodes && g.Level(open, 0) == 1 && g.levels.Sum() == 1 && keys && !g.AnyStudyable(hero),
                hero + ": a fresh run knows only its main core; keys 1-3 hold the main branch's A, B, ultimate, 4-8 are empty");
            Check(g.StudyBlock(hero, other, 0) == StudyResource.Names[own] + "不足" && g.StudyBlock(hero, other, 1) == "先学这一枝的初始招" &&
                g.StudyBlock(hero, open, 3) == "先学任一中级", hero + ": another core waits for its resource, its middle moves for its core, the ultimate waits for a middle");
            g.Add(own, 1);
            Check(g.AnyStudyable(hero) && g.Study(hero, other, 0) && g.Level(other, 0) == 1 && g.Held(own) == 0 && g.Spent(own) == 1,
                hero + ": one " + StudyResource.Names[own] + " learns the " + PlayerController.RouteTriggerLabel(other) + " core");
            Check(SkillLoadout.Locate(hero, other, open, g, out int r, out int st) && r == other && st == 0 &&
                SkillLoadout.Locate(hero, SkillLoadout.Cores, open, g, out r, out st) && r == open && st == 1,
                hero + ": the core sits on its universal input, middle A on key 1");
            Check(g.SwapKeys(0, 2) && SkillLoadout.Locate(hero, SkillLoadout.Cores, open, g, out r, out st) && st == 3 &&
                SkillLoadout.Locate(hero, SkillLoadout.Cores + 2, open, g, out r, out st) && st == 1 && !g.SwapKeys(1, 1),
                hero + ": dragging key 1 onto key 3 trades the ultimate and middle A");
            // 六条路线都能学: another route's middle A, once learned, goes on the first empty quick slot (第 5 阶段)
            // 主创 12-21: the first middle move waits until every core is learned (level 1 or more)
            Check(g.StudyBlock(hero, other, 1) == "先学满六个初始招" && g.MiddleWaitsForCores(1) && !g.MiddleWaitsForCores(0),
                hero + ": a middle move waits until all six cores are learned");
            for (int rt = 0; rt < RunSkillGrowth.Routes; rt++)
                if (SkillLoadout.Learnable(hero, rt, 0)) g.levels[RunSkillGrowth.Node(rt, 0)] = Math.Max(1, g.levels[RunSkillGrowth.Node(rt, 0)]);
            var recipe = g.NextRecipe(other, 1);
            for (int res = 0; res < StudyResource.Count; res++) g.Add(res, recipe[res]);
            int otherA = RunSkillGrowth.Node(other, 1), mainA = RunSkillGrowth.Node(open, 1), ult = RunSkillGrowth.Node(open, 3);
            Check(g.Study(hero, other, 1) && g.KeyOf(otherA) == 3 && g.KeyOf(ult) == 0 && g.KeyNode(2) == mainA &&
                SkillLoadout.Locate(hero, SkillLoadout.Cores + 3, open, g, out r, out st) && r == other && st == 1,
                hero + ": another route's middle A is learned and takes the first empty key (4)");
            Check(g.PlaceKey(2, otherA) && g.KeyOf(otherA) == 2 && g.KeyNode(3) == mainA &&
                !g.PlaceKey(1, ult) && !g.PlaceKey(1, RunSkillGrowth.Node(other, 0)) && g.PlaceKey(0, otherA) && g.KeyNode(2) == ult &&
                g.PlaceKey(7, otherA) && g.KeyNode(0) == -1 && g.KeyOf(otherA) == 7 && g.PlaceKey(0, otherA),
                hero + ": the 技能板 puts a learned move on another key (the keys trade, an empty key too); unlearned moves and cores stay off");
            var copy = UnityEngine.JsonUtility.FromJson<RunSkillGrowth>(UnityEngine.JsonUtility.ToJson(g));
            copy.Ensure(hero, 1);
            Check(copy.KeyNode(0) == otherA && copy.KeyNode(2) == ult && copy.KeyNode(3) == mainA && copy.Level(other, 0) == 1 &&
                copy.Level(other, 1) == 1, hero + ": the order, another route's move on a key and the tree survive a save");
            // a save from the three-key row keeps its order on keys 1-3, keys 4-8 empty
            copy.keys = new[] { ult, RunSkillGrowth.Node(open, 2), mainA };
            copy.Ensure(hero, 1);
            Check(copy.keys.Length == RunSkillGrowth.Keys && copy.KeyNode(0) == ult && copy.KeyNode(2) == mainA && copy.KeyNode(3) == -1 &&
                copy.KeyNode(7) == -1, hero + ": a save from the three-key row keeps its order on keys 1-3");
            // all eight quick slots hold learned moves: the next one learned stays off the row (搓招 only, 第九十一段)
            var full = UnityEngine.JsonUtility.FromJson<RunSkillGrowth>(UnityEngine.JsonUtility.ToJson(g));
            full.Ensure(hero, 1);
            int k = 0, spare = -1;
            for (int rt = 0; rt < RunSkillGrowth.Routes; rt++)
                for (int stg = 1; stg <= 2; stg++)
                {
                    int node = RunSkillGrowth.Node(rt, stg);
                    if (k < RunSkillGrowth.Keys) { full.levels[RunSkillGrowth.Node(rt, 0)] = Math.Max(1, full.levels[RunSkillGrowth.Node(rt, 0)]); full.levels[node] = 1; full.keys[k++] = node; }
                    else if (spare < 0 && full.levels[node] == 0) spare = node;
                }
            full.levels[spare / RunSkillGrowth.Stages * RunSkillGrowth.Stages] = 1;
            var more = full.NextRecipe(spare / RunSkillGrowth.Stages, spare % RunSkillGrowth.Stages);
            for (int res = 0; res < StudyResource.Count; res++) full.Add(res, more[res]);
            Check(full.Study(hero, spare / RunSkillGrowth.Stages, spare % RunSkillGrowth.Stages) && full.Level(spare / RunSkillGrowth.Stages, spare % RunSkillGrowth.Stages) == 1 &&
                full.KeyOf(spare) == -1, hero + ": with all eight quick slots holding learned moves, a ninth is learned off the row");
            copy.keys = new[] { RunSkillGrowth.Node(other, 0), RunSkillGrowth.Node(open, 2), RunSkillGrowth.Node(open, 2) };
            copy.Ensure(hero, 1);
            Check(copy.KeyNode(0) == mainA && copy.KeyNode(2) == ult && copy.KeyNode(3) == -1,
                hero + ": a key order with a core or a move twice starts over");
            // 营地试炼 keeps its own order per hero (PlayerPrefs under this data path); trade and trade back.
            int first = SkillLoadout.PracticeStage(hero, 0), third = SkillLoadout.PracticeStage(hero, 2);
            bool traded = SkillLoadout.SwapPracticeKeys(hero, 0, 2);
            Check(traded && SkillLoadout.PracticeStage(hero, 0) == third && SkillLoadout.PracticeStage(hero, 2) == first &&
                SkillLoadout.Locate(hero, SkillLoadout.Cores + 2, open, null, out r, out st) && r == open && st == first &&
                SkillLoadout.SwapPracticeKeys(hero, 0, 2) && SkillLoadout.PracticeStage(hero, 0) == first && SkillLoadout.PracticeStage(hero, 5) == -1 && !SkillLoadout.SwapPracticeKeys(hero, 1, RunSkillGrowth.Keys),
                hero + ": the camp trial's number keys trade places and trade back");
        }

        // 「槽位 → 招」(planning/地牢关卡与装备 9.3): SlotOf undoes Locate on every slot, each universal input finds its
        // route's core, and the layout is still today's (cores on slots 1-6 in route order).
        static void SlotMap(Action<bool, string> Check)
        {
            foreach (var (hero, open) in OpenRoutes)
            {
                string bad = "";
                for (int slot = 0; slot < SkillLoadout.Count; slot++)
                {
                    // the trial fills keys 1-3; keys 4-8 are empty
                    bool filled = SkillLoadout.Locate(hero, slot, open, null, out int route, out int stage);
                    if (filled != slot < SkillLoadout.Cores + 3 || filled && SkillLoadout.SlotOf(hero, route, stage, open, null) != slot) bad += " " + slot;
                }
                for (int route = 0; route < SkillLoadout.Cores; route++)
                    if (SkillLoadout.SlotOf(hero, route, 0, open, null) != SkillLoadout.CoreSlot(route) ||
                        SkillLoadout.CoreRoute(SkillLoadout.CoreSlot(route)) != route || SkillLoadout.CoreSlot(route) != route) bad += " core" + route;
                Check(bad == "", $"{hero}: slot → move → slot is the same on every filled slot (cores, keys 1-3), cores on their own slots{(bad == "" ? "" : " (off:" + bad + ")")}");
            }
        }

        // 技能栏通用输入: what each slot shows, the gamepad's slot walk and the chord window (PlayerController.UniversalInput).
        static void UniversalInputs(Action<bool, string> Check)
        {
            string labels = "";
            for (int i = 0; i < SkillLoadout.Count; i++) labels += PlayerController.TriggerLabel(i) + " ";
            Check(labels == "空格+L 被动 J+L 长按J 长按K K+L 1 2 3 4 5 6 7 8 ", "slots show 空格+L 被动 J+L 长按J 长按K K+L, then keys 1-8 (" + labels.Trim() + ")");
            Check(PlayerController.StepPadSlot(0, 1) == 7 && PlayerController.StepPadSlot(6, -1) == 13 &&
                PlayerController.StepPadSlot(13, 1) == 6 && PlayerController.StepPadSlot(7, 1) == 8,
                "the gamepad's D-pad walks the quick slots 7-14 only");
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
