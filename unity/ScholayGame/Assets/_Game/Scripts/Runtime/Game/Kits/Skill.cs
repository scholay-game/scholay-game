using System;
using UnityEngine;

namespace ScholayGame
{
    /// One skill on the skills page (U, then 1-0). Every character starts with three (SYSTEMS.md 六).
    public class Skill
    {
        public string id, name, desc;
        public bool passive;
        public float cooldown = 5f;
        public bool cooldownOnEnd;
        /// Authored wind-up of a legacy skill. SkillCastTimings resolves the duration for each character.
        public float castTime = 0.45f;
        /// Use the character's authored cast and recovery animation alongside the shared wind-up.
        public bool castAnim = true;
        /// Returns why the skill can't be used right now, or null.
        public Func<string> blocked;
        public Action run;
        // Immediate actions can reject input, e.g. a second dash while the first is still running.
        public Func<bool> activate;
        public bool allowAir;

        public float ReadyAt;
        public float CooldownLeft => Mathf.Max(0f, ReadyAt - Time.time);
        public float CooldownFraction => cooldown > 0 ? Mathf.Clamp01(CooldownLeft / cooldown) : 0f;
        internal static string CooldownText(float remaining)
        {
            if (remaining <= 0f) return "";
            return remaining < 10f ? (Mathf.Ceil(remaining * 10f) / 10f).ToString("0.0") :
                Mathf.CeilToInt(remaining).ToString();
        }
        public int Uses { get; private set; }

        public void Used() { Uses++; if (!cooldownOnEnd) BeginCooldown(); }
        internal void BeginCooldown() => BeginCooldown(Time.time);
        internal void BeginCooldown(float start) => ReadyAt = Dev.NoCooldown ? Time.time : start + cooldown;
        public string Describe() => passive ? $"{name}（被动）　{desc}" : $"{name}：{desc}（冷却 {cooldown:0.#} 秒）";
    }
}
