using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Every hero has one row of nine skills on keys 1-9: the six route cores in trunk order (符巫姆 I, 符巫姆 II,
    /// 乌斯塔 I, 乌斯塔 II, 塔吉巴 I, 塔吉巴 II), then the main route's middle A, middle B and ultimate.
    /// In play the main route is the hero's route marked 「全部解锁」 in planning/codex/职业与流派.md; its three later
    /// skills are learned with study points and every other route's later skills stay hidden. The camp trial
    /// (营地试炼) unlocks all 24 and lets the player pick the main route in 技能配置.
    internal static class SkillLoadout
    {
        internal const int Count = 9, Cores = 6;
        static readonly Dictionary<string, int> openRoutes = new(), practiceRoutes = new();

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

        /// In play: every route's core, and the later stages of the open route only.
        internal static bool Playable(string hero, int route, int stage) => stage == 0 || route == OpenRoute(hero);

        internal static int Route(int slot, int main) => slot < Cores ? slot : main;
        internal static int Stage(int slot) => slot < Cores ? 0 : slot - Cores + 1;

        /// In play: the guide ID of the open-route stage on this slot when it is not learned yet (drawn greyed), or null.
        internal static string Unlearned(PlayerController p, int slot)
        {
            var kit = p ? p.Kit : null;
            if (kit == null || kit.GuideChoice < 0 || p.Def == null || slot < Cores || slot >= Count) return null;
            int open = OpenRoute(p.Def.id);
            var skills = kit.Skills;
            if (open < 0 || skills != null && slot < skills.Count && skills[slot] != null) return null;
            return PracticeSkillBook.GuideId(p.Def.id, open, Stage(slot));
        }

        static string PracticeKey(string hero) => "practice.main-route.v1." + hero + "." + Hash128.Compute(LanProgress.DataPath);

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
