using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    internal static class SkillCastTimings
    {
        // Each row is one branch. Columns are core, A, B and ultimate.
        // Reactive moves and skills with their own charge or aiming phase start immediately.
        static readonly Dictionary<string, float[,]> Times = new()
        {
            ["rhino"] = new float[,] {
                { .35f, .65f, .8f, 1.35f }, { .35f, .6f, .8f, 1.55f },
                { 0f, 0f, 0f, 0f }, { 0f, 0f, 0f, 0f },   // Ub: 高速风暴 spins up its own 0.5 s (RhinoStrikes)
                { 0f, 0f, 0f, .7f }, { 0f, .15f, .2f, .45f } },
            // 机械翅膀 opens at the jump's peak and 崩天拳 winds up inside its own move (BuckMelee), so both start at once.
            ["gorilla"] = new float[,] {
                { 0f, .65f, .8f, 1.25f }, { 0f, .35f, .7f, 1.6f },
                { 0f, .2f, 0f, .3f }, { 0f, 0f, 0f, 0f },   // Ub: each move sets up its own 0.5 s (BuckRangedCombat)
                { 0f, 0f, 0f, 0f }, { 0f, .12f, .15f, .22f } },
            ["giraffe"] = new float[,] {
                { 0f, .4f, .55f, 1.5f }, { .35f, .55f, .65f, 1.25f },
                { 0f, .3f, .85f, 1.8f }, { 0f, 0f, 0f, 0f },   // Ub: each move draws its own 0.5 s (YamiPracticeArchery.HeavyShot)
                { 0f, .12f, 0f, 0f }, { 0f, .3f, .3f, .85f } },
            ["zebra"] = new float[,] {
                { .15f, .55f, .75f, 1.55f }, { .15f, .6f, .7f, 1.6f },
                { 0f, .85f, .5f, 1.75f }, { 0f, 0f, 0f, .5f },   // 剑挑 .25 → 0 (12-25); Ub 火焰之门 1.55 → .5; 元素狂涌 1.15 → 0.5 (主创 12-21: tap-J moves start fast)
                { 0f, .7f, .65f, 1.6f }, { 0f, .22f, .22f, 2f } }
        };

        static Dictionary<string, string> buckGuideIds;

        internal static string GuideId(string heroId, Skill skill)
        {
            string id = skill?.id;
            if (string.IsNullOrEmpty(id)) return "";
            if (heroId != "gorilla" || !id.StartsWith("buck.", System.StringComparison.Ordinal)) return id;
            if (buckGuideIds == null)
            {
                buckGuideIds = new Dictionary<string, string>();
                for (int route = 0; route < 6; route++)
                    for (int stage = 0; stage < 4; stage++)
                    {
                        var entry = BuckSpecialization.Get(route, stage);
                        buckGuideIds["buck." + entry.id] = PracticeSkillBook.GuideId("gorilla", route, stage);
                    }
            }
            return buckGuideIds.TryGetValue(id, out string guide) ? guide : id;
        }

        internal static float Duration(string heroId, Skill skill)
        {
            if (skill == null || skill.passive || string.IsNullOrEmpty(heroId)) return 0f;
            if (Times.TryGetValue(heroId, out var times) &&
                PracticeSkillBook.TryFind(heroId, GuideId(heroId, skill), out int route, out int stage))
                return times[route, stage];
            return skill.castAnim ? Mathf.Clamp(skill.castTime, 0f, 2f) : 0f;
        }
    }
}
