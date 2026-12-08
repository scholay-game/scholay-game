using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    /// The nine-slot row: slots 1-6 are the six route cores on their universal inputs, slots 7-9 are number keys 1-3.
    /// In play the number keys hold the main route's middle A, B and ultimate in the order the player dragged them
    /// (RunSkillGrowth.keys), and the row shows each move greyed until it is learned. The camp trial puts the route
    /// picked in 技能配置 on the number keys, in its own dragged order.
    internal static class SkillLoadout
    {
        internal const int Count = 9, Cores = 6;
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

        /// The fixed layout: slot `slot` with `main` on the number keys in A, B, ultimate order.
        internal static int Route(int slot, int main) => slot < Cores ? slot : main;
        internal static int Stage(int slot) => slot < Cores ? 0 : slot - Cores + 1;

        /// The route and stage on row slot `slot`. `growth` is the run's in play; null in the camp trial, where `main`
        /// (the route picked in 技能配置) fills the number keys in the trial's dragged order.
        internal static bool Locate(string hero, int slot, int main, RunSkillGrowth growth, out int route, out int stage)
        {
            route = stage = -1;
            if (slot < 0 || slot >= Count) return false;
            if (slot < Cores) { route = slot; stage = 0; return true; }
            int node = growth != null ? growth.KeyNode(slot - Cores) :
                main < 0 ? -1 : RunSkillGrowth.Node(main, PracticeStage(hero, slot - Cores));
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
                    growth.Level(route, stage) <= 0 && Playable(p.Def.id, route, stage) ? PracticeSkillBook.GuideId(p.Def.id, route, stage) : null;
            // no run growth: a main-route stage on keys 1-3 that the equipped choice leaves out
            if (kit.GuideChoice < 0 || slot < Cores) return null;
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
            return key >= 0 && key < order.Length ? order[key] : -1;
        }

        static int[] PracticeKeys(string hero)
        {
            hero ??= "";
            if (practiceKeys.TryGetValue(hero, out var order)) return order;
            string saved = PlayerPrefs.GetString(PracticeKeysKey(hero), "");
            order = saved.Length == RunSkillGrowth.Keys ? saved.Select(c => c - '0').ToArray() : null;
            if (order == null || !order.OrderBy(stage => stage).SequenceEqual(Enumerable.Range(1, RunSkillGrowth.Keys)))
                order = Enumerable.Range(1, RunSkillGrowth.Keys).ToArray();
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

        /// 营地试炼: the route whose middle A, B and ultimate sit on keys 7-9, picked in 技能配置.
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
