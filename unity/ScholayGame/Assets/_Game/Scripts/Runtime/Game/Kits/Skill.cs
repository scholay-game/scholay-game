using System;
using System.Collections.Generic;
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

        /// 主创 12-21「效果结束才开始冷却」: while this says the move's effect is still on (a stance, a form, a summon, a
        /// lasting buff), its cooldown waits; it starts the frame this turns false, or when the hero falls. Setting it makes
        /// the cooldown start on the end. Moves that call BeginCooldown themselves (supplies, ComboStance) need none.
        /// A room change rebuilds the hero and its skills, so nothing waits across rooms (but Buck's armours: Resume).
        public Func<bool> lasting;
        /// 变身还原 (issue 438): pressed again while its effect is on, the move ends it (a spirit, an armour). False: it cannot now.
        public Func<bool> turnBack;
        internal void Lasting(Func<bool> on) { lasting = on; cooldownOnEnd = true; }

        public float ReadyAt;
        PlayerController waitingFor;
        static readonly List<Skill> waiting = new List<Skill>();
        internal bool WaitingForEnd => waitingFor != null;
        int castLevel = 1;
        float castScale = 1f;   // the 符巫姆 specialist bonus at the moment of casting
        public float EffectiveCooldown => cooldown * RunSkillTuning.Cooldown(castLevel) * castScale;
        public float CooldownLeft => Mathf.Max(0f, ReadyAt - Time.time);
        public float CooldownFraction => EffectiveCooldown > 0f ? Mathf.Clamp01(CooldownLeft / EffectiveCooldown) : 0f;
        internal static string CooldownText(float remaining)
        {
            if (remaining <= 0f) return "";
            return remaining < 10f ? (Mathf.Ceil(remaining * 10f) / 10f).ToString("0.0") :
                Mathf.CeilToInt(remaining).ToString();
        }
        public int Uses { get; private set; }

        public void Used() => Used(1);
        internal void Used(int level, float scale = 1f, PlayerController owner = null)
        {
            castLevel = level;
            castScale = Mathf.Clamp(scale, .5f, 1f);
            Uses++;
            if (!cooldownOnEnd) BeginCooldown();
            else if (owner)
            {   // the cooldown starts when the effect ends (lasting), when the move's own code says so, or when the hero falls
                waitingFor = owner;
                if (!waiting.Contains(this)) waiting.Add(this);
            }
        }
        /// An effect carried over from the last room (Buck's armours): on again as it was cast there, its cooldown still to come.
        internal void Resume(PlayerController owner, int level, float scale)
        {
            castLevel = Mathf.Max(1, level);
            castScale = Mathf.Clamp(scale, .5f, 1f);
            waitingFor = owner;
            if (!waiting.Contains(this)) waiting.Add(this);
        }
        internal (int level, float scale) CastAs => (castLevel, castScale);
        internal void BeginCooldown() => BeginCooldown(Time.time);
        internal void BeginCooldown(float start)
        {
            if (waitingFor != null) { waitingFor = null; waiting.Remove(this); }
            ReadyAt = Dev.NoCooldown ? Time.time : start + EffectiveCooldown;
        }

        /// As if never cast: what it called was taken away before its time.
        internal void Refund() { waitingFor = null; waiting.Remove(this); ReadyAt = 0f; }

        /// Once a frame for each hero: start the cooldowns of its moves whose effect has ended (or all of them, fallen).
        internal static void TickEnds(PlayerController owner)
        {
            for (int i = waiting.Count - 1; i >= 0; i--)
            {
                if (i >= waiting.Count) continue;
                var s = waiting[i];
                if (!s.waitingFor) { s.waitingFor = null; waiting.RemoveAt(i); continue; }   // its hero is gone (a new room)
                if (s.waitingFor != owner) continue;
                bool on;
                try { on = s.lasting == null || s.lasting(); }
                catch (Exception) { on = false; }   // what it watched is gone: the effect is over
                if (!owner.IsAlive || !on) s.BeginCooldown();
            }
        }
        public string Describe() => passive ? $"{name}（被动）　{desc}" : $"{name}：{desc}（冷却 {EffectiveCooldown:0.##} 秒）";
    }
}
