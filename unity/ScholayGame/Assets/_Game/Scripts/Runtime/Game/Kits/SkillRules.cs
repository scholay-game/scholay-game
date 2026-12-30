using UnityEngine;

namespace ScholayGame
{
    /// 技能全开放的通用规矩（主创 12-21 签字，outputs/2026-12-21-技能排查/重做方案.md 第二、七节），四人共用：
    /// 冷却、主动召唤的寿命、杀怪出的随从。各人的招式包从这里取数，不各写各的。
    internal static class SkillRules
    {
        /// 冷却：初级不动（各人自己的表），中级 5 秒，终极 10 秒。等级和智力的冷却缩短照旧乘在上面（Skill.EffectiveCooldown）。
        internal const float MiddleCooldown = 5f, UltimateCooldown = 10f;
        /// stage: 0 初级, 1 中级甲, 2 中级乙, 3 终极. initial: the hero's own number for the 初级 (and for passives, 0).
        internal static float Cooldown(int stage, float initial) =>
            initial <= 0f ? initial : stage == 3 ? UltimateCooldown : stage > 0 ? MiddleCooldown : initial;

        /// 乌斯塔 II（Ub，route 3）低频一大下，冷却长一档：中级 8 秒、终极 14 秒（主创 12-21「长一档，按草案」）。
        internal const int HeavyRoute = 3;
        internal const float HeavyMiddleCooldown = 8f, HeavyUltimateCooldown = 14f;
        internal static float Cooldown(int route, int stage, float initial) =>
            route != HeavyRoute || initial <= 0f || stage == 0 ? Cooldown(stage, initial) :
            stage == 3 ? HeavyUltimateCooldown : HeavyMiddleCooldown;

        /// 主动召唤的随从活这么久（巴克竖笛那只递枪的装弹手除外，它一直在）。
        internal const float SummonSeconds = 15f;

        /// 杀怪出的随从（牛犀犀电子寄居蟹、巴克拆件猴、雅美枯木之手、热烈宝贝球）：活 6 秒，最后 1 秒闪，到时自毁炸一圈。
        internal const float FollowerSeconds = 6f, FollowerBlink = 1f, FollowerBlastRadius = 1.5f;

        /// 退场那一炸的伤害：约等于主人普攻 1 秒（犀牛、雅美约 100，热烈约 80，巴克约 300）。
        internal static int FollowerBlast(string hero) => hero switch
        {
            "gorilla" => 300,
            "zebra" => 80,
            _ => 100,
        };
    }
}
