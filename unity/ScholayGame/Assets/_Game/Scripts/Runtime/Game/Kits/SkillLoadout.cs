using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// The skill row: slots 1-6 are the six route cores on their universal inputs, slots 7-14 the eight quick slots on
    /// number keys 1-8 (第 5 阶段技能栏, 策划稿第八十九、九十一段). In play the quick slots hold the middle moves and ultimates
    /// the player put there (RunSkillGrowth.keys; a move newly learned takes the first free one); the main route's A, B and
    /// ultimate start on keys 1-3 and show greyed until learned. A move learned past the eighth stays off the row and is
    /// cast by its 搓招 only. The camp trial puts the route picked in 技能配置 on keys 1-3, in its own dragged order.
    ///
    /// 「槽位 → 招」(planning/地牢关卡与装备 9.3): this class is the one place that knows which move sits on which slot.
    /// Locate gives the move on a slot, SlotOf the slot of a move; the universal inputs (PlayerController.TriggerSlot),
    /// the row, the camp bar and the kits all go through them, so the layout can change (phase 4: any route learnable,
    /// phase 5: eight quick slots) here alone. The kits themselves only know moves by id.
    internal static class SkillLoadout
    {
        internal const int Count = 14, Cores = 6;
        static readonly Dictionary<string, int> openRoutes = new(), practiceRoutes = new();
        static readonly Dictionary<string, int[]> practiceKeys = new();

        /// The route whose middle A, B and ultimate can be learned in play, or -1.
        internal static int OpenRoute(string hero)
        {
            if (string.IsNullOrEmpty(hero)) return -1;
            if (openRoutes.TryGetValue(hero, out int cached)) return cached;
            int open = -1;
            for (int route = 0; route < Cores && open < 0; route++)
                if (PracticeSkillBook.RouteEntry(hero, route)?.campaignOpen == true) open = route;
            openRoutes[hero] = open;
            return open;
        }

        /// Whether the move opens in this version: every route's core (the tree's General layer), and the main route's
        /// middle A, B and ultimate. Also the rule of the earlier permanent study record and its six-core layout.
        internal static bool Playable(string hero, int route, int stage) => stage == 0 || route == OpenRoute(hero);

        /// 学招改占用 第 4 阶段: in a run every route's middle A, B and ultimate can be learned, not only the main route's
        /// (六条路线都能学). Playable keeps the older rule for the permanent study record.
        internal static bool Learnable(string hero, int route, int stage) =>
            !string.IsNullOrEmpty(hero) && route >= 0 && route < Cores && stage >= 0 && stage < RunSkillGrowth.Stages;

        /// The fixed layout: slot `slot` with `main` on keys 1-3 in A, B, ultimate order (-1 stage: keys 4-8, empty).
        internal static int Route(int slot, int main) => slot < Cores ? CoreRoute(slot) : main;
        internal static int Stage(int slot) => slot < Cores ? 0 : slot - Cores + 1 < RunSkillGrowth.Stages ? slot - Cores + 1 : -1;

        /// The slot of route `route`'s core, and the route whose core is on `slot` (-1: none). Today each core sits on the
        /// slot of its own universal input.
        internal static int CoreSlot(int route) => route >= 0 && route < Cores ? route : -1;
        internal static int CoreRoute(int slot) => slot >= 0 && slot < Cores ? slot : -1;

        /// The slot holding route `route`'s stage `stage` (Locate's inverse), or -1 when it is not on the row.
        internal static int SlotOf(string hero, int route, int stage, int main, RunSkillGrowth growth)
        {
            for (int slot = 0; slot < Count; slot++)
                if (Locate(hero, slot, main, growth, out int r, out int s) && r == route && s == stage) return slot;
            return -1;
        }

        /// The route and stage on row slot `slot`. `growth` is the run's in play; null in the camp trial, where `main`
        /// (the route picked in 技能配置) fills the number keys in the trial's dragged order.
        internal static bool Locate(string hero, int slot, int main, RunSkillGrowth growth, out int route, out int stage)
        {
            route = stage = -1;
            if (slot < 0 || slot >= Count) return false;
            if (slot < Cores) { route = CoreRoute(slot); stage = 0; return route >= 0; }
            int trial = growth != null || main < 0 ? -1 : PracticeStage(hero, slot - Cores);   // -1: an empty trial key
            int node = growth != null ? growth.KeyNode(slot - Cores) : trial < 0 ? -1 : RunSkillGrowth.Node(main, trial);
            if (node < 0) return false;
            route = node / RunSkillGrowth.Stages;
            stage = node % RunSkillGrowth.Stages;
            return true;
        }

        /// In play: the guide ID on this slot when its move opens but is not learned yet (drawn greyed), or null.
        internal static string Unlearned(PlayerController p, int slot)
        {
            var kit = p ? p.Kit : null;
            if (kit == null || p.Def == null || slot < 0 || slot >= Count) return null;
            var growth = p.RunGrowth;
            if (growth != null)
                return Locate(p.Def.id, slot, OpenRoute(p.Def.id), growth, out int route, out int stage) &&
                    growth.Level(route, stage) <= 0 && Learnable(p.Def.id, route, stage) ? PracticeSkillBook.GuideId(p.Def.id, route, stage) : null;
            // no run growth: a main-route stage on keys 1-3 that the equipped choice leaves out
            if (kit.GuideChoice < 0 || slot < Cores || Stage(slot) < 0) return null;
            int open = OpenRoute(p.Def.id);
            var skills = kit.Skills;
            if (open < 0 || skills != null && slot < skills.Count && skills[slot] != null) return null;
            return PracticeSkillBook.GuideId(p.Def.id, open, Stage(slot));
        }

        static string PracticeKey(string hero) => "practice.main-route.v1." + hero + "." + Hash128.Compute(LanProgress.DataPath);
        static string PracticeKeysKey(string hero) => "practice.number-keys.v1." + hero + "." + Hash128.Compute(LanProgress.DataPath);

        /// 营地试炼: the stage (1 middle A, 2 middle B, 3 ultimate) number key `key` casts, in the order the player dragged them.
        internal static int PracticeStage(string hero, int key)
        {
            var order = PracticeKeys(hero);
            return key >= 0 && key < order.Length && order[key] > 0 ? order[key] : -1;
        }

        // The trial's eight keys, each a stage of the picked route (1 middle A, 2 middle B, 3 ultimate) or 0 (empty). Saves
        // from the three-key row (v1: three digits) keep their order on keys 1-3.
        static int[] PracticeKeys(string hero)
        {
            hero ??= "";
            if (practiceKeys.TryGetValue(hero, out var order)) return order;
            string saved = PlayerPrefs.GetString(PracticeKeysKey(hero), "");
            order = saved.Length > 0 && saved.Length <= RunSkillGrowth.Keys && saved.All(c => c >= '0' && c <= '3')
                ? saved.Select(c => c - '0').Concat(Enumerable.Repeat(0, RunSkillGrowth.Keys - saved.Length)).ToArray() : null;
            if (order == null || !order.Where(stage => stage > 0).OrderBy(stage => stage).SequenceEqual(Enumerable.Range(1, RunSkillGrowth.Stages - 1)))
                order = Enumerable.Range(0, RunSkillGrowth.Keys).Select(key => key + 1 < RunSkillGrowth.Stages ? key + 1 : 0).ToArray();
            practiceKeys[hero] = order;
            return order;
        }

        /// 营地试炼: two number keys trade their moves (dragging on the skill row). Kept per hero across trials.
        internal static bool SwapPracticeKeys(string hero, int a, int b)
        {
            var order = PracticeKeys(hero);
            if (a == b || a < 0 || b < 0 || a >= order.Length || b >= order.Length) return false;
            (order[a], order[b]) = (order[b], order[a]);
            PlayerPrefs.SetString(PracticeKeysKey(hero), string.Concat(order));
            PlayerPrefs.Save();
            return true;
        }

        /// 营地试炼: the route whose middle A, B and ultimate sit on the quick slots, picked in 技能配置.
        internal static int PracticeRoute(string hero)
        {
            if (practiceRoutes.TryGetValue(hero, out int cached)) return cached;
            int fallback = Mathf.Max(0, OpenRoute(hero)), saved = PlayerPrefs.GetInt(PracticeKey(hero), fallback);
            int route = saved >= 0 && saved < Cores ? saved : fallback;
            practiceRoutes[hero] = route;
            return route;
        }

        internal static void SetPracticeRoute(string hero, int route)
        {
            if (string.IsNullOrEmpty(hero) || route < 0 || route >= Cores) return;
            practiceRoutes[hero] = route;
            PlayerPrefs.SetInt(PracticeKey(hero), route);
            PlayerPrefs.Save();
        }
    }
}
