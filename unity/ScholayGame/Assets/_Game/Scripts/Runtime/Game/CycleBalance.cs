using System;
using UnityEngine;

namespace ScholayGame
{
    /// Per-playthrough difficulty switches (planning/0.2.0版本计划.md, M4): how much stronger a playthrough's enemies are,
    /// at what share of its health a boss enrages, and how many elites the second wave of an elite room fields.
    /// The first and third playthroughs keep the 0.1.0 numbers (strength 1 and 2.2, enrage at half health, one elite).
    /// M5 (2026-12-06) set the second for players rather than for the test bot: strength 1.25 instead of 1.6, bosses
    /// enrage at 60% health instead of 50%, two elites instead of one (the measurements: planning/二周目数值台账.md).
    /// Every value is a tuning parameter (developer panel 调参 › 小怪, saved in Resources/tuning.json) and applies to the
    /// enemies spawned after the change.
    public static class CycleBalance
    {
        /// Strength of playthrough 1..3 on top of the chapter's: health × it, attack × its square root.
        public static readonly float[] Strength = { 1f, 1.25f, 2.2f };
        /// Loop mode (playthrough 4+) keeps climbing from the third playthrough by this much per lap.
        public const float LoopStep = .6f;
        /// A boss is enraged at or below this share of its health.
        public static readonly float[] EnrageAt = { .5f, .6f, .5f };
        /// Elites in the second wave of an elite room; the four mobs around them stay.
        public static readonly int[] Elites = { 1, 2, 1 };

        static int Index(int playthrough) => Mathf.Clamp(playthrough, 1, Strength.Length) - 1;

        public static float StrengthOf(int playthrough) => playthrough <= Strength.Length
            ? Strength[Index(playthrough)]
            : Strength[Strength.Length - 1] + LoopStep * (playthrough - Strength.Length);

        public static float EnrageOf(int playthrough) => EnrageAt[Index(playthrough)];
        public static int ElitesOf(int playthrough) => Elites[Index(playthrough)];

        /// Called by Tuning while it builds its registry (the developer panel's 小怪 group).
        internal static void Register(Action<string, string, string, float, float, Func<float>, Action<float>, bool> add)
        {
            for (int i = 0; i < Strength.Length; i++)
            {
                int k = i;
                string cycle = "一二三"[k] + "周目";
                add("enemy", $"cycle{k + 1}.strength", cycle + "系数（敌人强度倍数）", .5f, 4f, () => Strength[k], v => Strength[k] = v, false);
                add("enemy", $"cycle{k + 1}.enrage", cycle + "首领狂暴线（剩余血量比例）", .1f, 1f, () => EnrageAt[k], v => EnrageAt[k] = v, false);
                add("enemy", $"cycle{k + 1}.elites", cycle + "精英房第二波精英数", 0f, 3f, () => Elites[k], v => Elites[k] = Mathf.RoundToInt(v), true);
            }
        }
    }
}
