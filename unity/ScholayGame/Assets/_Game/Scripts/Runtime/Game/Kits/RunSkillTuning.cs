using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Per-rank effects shared by battle simulation and the room reward cards.
    internal static class RunSkillTuning
    {
        internal const string Shoulder = "gorilla.tajriba.technique.core", GroundHammer = "gorilla.tajriba.technique.a",
            SiegePunch = "gorilla.tajriba.technique.b", SkyBreaker = "gorilla.tajriba.technique.ult";
        internal const string AncientIai = "giraffe.ustadi.rapid.core", TrackingArrow = "giraffe.ustadi.rapid.a",
            ArrowRain = "giraffe.ustadi.rapid.b", SwordStorm = "giraffe.ustadi.rapid.ult";
        internal const string Capture = "zebra.fumbo.summon.core", Cats = "zebra.fumbo.summon.a",
            Dogs = "zebra.fumbo.summon.b", Recall = "zebra.fumbo.summon.ult";

        static int Steps(int level) => Mathf.Clamp(level, 1, RunSkillGrowth.MaxLevel) - 1;
        internal static float Power(int level) => 1f + .125f * Steps(level);

        /// 招式的尺子（主创 12-22「行，这样改」，outputs/2026-12-22-强弱期/方案.md 第六节）：一派三招合起来，1 级打一个木桩每秒 200，
        /// 四个人一样；巴克 300（他要贴身）。这里是每招的伤害倍数，乘在招式原来的数上；没列的招 = 1。冷却和等级倍数不变。
        /// 主创 12-28「按建议调低」：雅美和巴克的蓄力不再守这把尺子（1.13 → 0.57，0.56 → 0.42），因为它们从这天起也按自己那一派成长。
        /// Measured with `do skilldamage` (SkillMeasure); change a number here, not in the move.
        static readonly Dictionary<string, float> Strength = new()
        {
            ["rhino.tajriba.technique.a"] = 2.5f, ["rhino.tajriba.technique.b"] = 1.18f, ["rhino.tajriba.technique.ult"] = 1.42f,
            ["rhino.tajriba.combo.a"] = 1.47f, ["rhino.tajriba.combo.b"] = 1.47f, ["rhino.tajriba.combo.ult"] = 1.47f,
            ["rhino.ustadi.rapid.a"] = 1.26f, ["rhino.ustadi.rapid.b"] = 1.26f, ["rhino.ustadi.rapid.ult"] = 1.26f,
            ["rhino.ustadi.charge.a"] = 1.39f, ["rhino.ustadi.charge.b"] = 1.39f, ["rhino.ustadi.charge.ult"] = 1.39f,
            ["rhino.fumbo.summon.a"] = 3.6f, ["rhino.fumbo.summon.b"] = 3.6f, ["rhino.fumbo.summon.ult"] = 3.6f,
            ["gorilla.tajriba.technique.a"] = 0.5f, ["gorilla.tajriba.technique.b"] = 0.5f, ["gorilla.tajriba.technique.ult"] = 0.5f,
            ["gorilla.tajriba.combo.a"] = 0.71f, ["gorilla.tajriba.combo.b"] = 0.71f, ["gorilla.tajriba.combo.ult"] = 0.71f,
            ["gorilla.ustadi.rapid.a"] = 0.5f, ["gorilla.ustadi.rapid.b"] = 0.5f, ["gorilla.ustadi.rapid.ult"] = 2.95f,
            ["gorilla.ustadi.charge.a"] = 0.42f, ["gorilla.ustadi.charge.b"] = 0.42f, ["gorilla.ustadi.charge.ult"] = 0.42f,
            ["gorilla.fumbo.summon.b"] = 2.3f, ["gorilla.fumbo.summon.ult"] = 2.1f,
            ["giraffe.ustadi.rapid.a"] = 1.39f, ["giraffe.ustadi.rapid.b"] = 2.1f, ["giraffe.ustadi.rapid.ult"] = 1.75f,
            ["giraffe.ustadi.charge.a"] = 0.57f, ["giraffe.ustadi.charge.b"] = 0.57f, ["giraffe.ustadi.charge.ult"] = 0.57f,
            ["giraffe.tajriba.technique.a"] = 1.13f, ["giraffe.tajriba.technique.b"] = 1.13f, ["giraffe.tajriba.technique.ult"] = 1.13f,
            ["giraffe.tajriba.combo.a"] = 1.42f, ["giraffe.tajriba.combo.b"] = 1.42f, ["giraffe.tajriba.combo.ult"] = 1.42f,
            ["giraffe.fumbo.summon.a"] = 5.2f, ["giraffe.fumbo.summon.b"] = 5.2f, ["giraffe.fumbo.summon.ult"] = 3.6f,
            ["zebra.fumbo.transform.a"] = 2.15f, ["zebra.fumbo.transform.b"] = 1.5f, ["zebra.fumbo.transform.ult"] = 4.4f,
            ["zebra.fumbo.summon.a"] = 6.2f, ["zebra.fumbo.summon.b"] = 6.2f,
            ["zebra.ustadi.rapid.a"] = 4f, ["zebra.ustadi.rapid.b"] = 1.8f, ["zebra.ustadi.rapid.ult"] = 4.5f,
            ["zebra.ustadi.charge.a"] = 1.33f, ["zebra.ustadi.charge.b"] = 1.33f, ["zebra.ustadi.charge.ult"] = 1.33f,
            ["zebra.tajriba.technique.a"] = 1.88f, ["zebra.tajriba.technique.b"] = 1.88f, ["zebra.tajriba.technique.ult"] = 1.88f,
            ["zebra.tajriba.combo.a"] = 1.86f, ["zebra.tajriba.combo.b"] = 1.86f, ["zebra.tajriba.combo.ult"] = 1.86f,
        };
        internal static float StrengthOf(string guideId) => guideId != null && Strength.TryGetValue(guideId, out float k) ? k : 1f;
        /// What a hero's move multiplies its damage by: its own strength times its level's power.
        internal static float Power(PlayerController hero, string guideId) => StrengthOf(guideId) * Power(hero.RunSkillLevel(guideId));
        internal static float Cooldown(int level) => 1f - .08f * Steps(level);
        internal static int FamilyCount(int level) => 1 + Steps(level) / 2;
        internal static float CaptureChance(int level) => .35f + .05f * Steps(level);

        internal static string Describe(string guideId, int level, bool compare = false)
        {
            if (level <= 0 || string.IsNullOrEmpty(guideId)) return "未习得";
            string hero = guideId.Split('.')[0];
            if (!PracticeSkillBook.TryFind(hero, guideId, out int route, out int stage)) return "";
            // Compare only changed values. Passive skills and summons supply their own metrics.
            string Value(float before, float after, string format = "0.#") =>
                compare && level > 1 && !Mathf.Approximately(before, after)
                    ? before.ToString(format) + " → " + after.ToString(format) : after.ToString(format);
            float baseSeconds = hero switch {
                "rhino" => RhinoKit.BaseCooldown(route, stage),
                "gorilla" => BuckKit.BaseCooldown(route, stage),
                "giraffe" => YamiPracticeCombat.BaseCooldown(route, stage),
                "zebra" => WizardPractice.BaseCooldown(route, stage), _ => 0f
            };
            string separator = compare ? "\n" : " · ";
            string power = Value(Power(level - 1) * 100, Power(level) * 100) + "%";
            string effect = guideId switch {
                Capture => $"收服率 {Value(CaptureChance(level - 1) * 100, CaptureChance(level) * 100)}%" + separator + $"随从伤害 {power}",
                Dogs => $"召唤 {Value(FamilyCount(level - 1), FamilyCount(level))} 只" + separator + $"合起来的伤害 {power}",
                Recall => $"出门随从伤害 {power}",
                _ => $"伤害 {power}"
            };
            if (baseSeconds <= 0f) return effect;   // passives and held moves: no cooldown to show
            string seconds = Value(baseSeconds * Cooldown(level - 1), baseSeconds * Cooldown(level), "0.##");
            return effect + separator + $"冷却 {seconds} 秒";
        }
    }
}
