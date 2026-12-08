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
                "zebra" => WizardPractice.BaseCooldown(stage), _ => 0f
            };
            string separator = compare ? "\n" : " · ";
            string power = Value(Power(level - 1) * 100, Power(level) * 100) + "%";
            string effect = guideId switch {
                Capture => $"收服率 {Value(CaptureChance(level - 1) * 100, CaptureChance(level) * 100)}%" + separator + $"随从伤害 {power}",
                Cats or Dogs => $"召唤 {Value(FamilyCount(level - 1), FamilyCount(level))} 只" + separator + $"飞弹伤害 {power}",
                Recall => $"出门随从伤害 {power}",
                _ => $"伤害 {power}"
            };
            if (baseSeconds <= 0f) return effect;   // passives and held moves: no cooldown to show
            string seconds = Value(baseSeconds * Cooldown(level - 1), baseSeconds * Cooldown(level), "0.##");
            return effect + separator + $"冷却 {seconds} 秒";
        }
    }
}
