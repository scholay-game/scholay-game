using System;
using UnityEngine;

namespace ScholayGame
{
    /// A ranged tap buff (ISkillSupply) for skills that are not Rhino's or Buck's own: the skill loads a number of
    /// units (a volley, an orb, a falling bolt); each tap of J fires one unit, no faster than the cadence (a tap
    /// that comes early waits PlayerController.TapBuffer). Holding J charges the normal shot instead, unless the
    /// player turned on 连点辅助. The cooldown starts when the units or the time run out. While it lasts J fires the supply instead of the normal shot.
    /// Another supply of the same route replaces it (its cooldown starts at once).
    internal sealed class FireSupply : MonoBehaviour, ISkillSupply
    {
        PlayerController p;
        Skill skill;
        string group, unitName;
        int capacity, remaining;
        float expires, cadence, nextUnit, tapUntil = float.NegativeInfinity;
        bool held;
        Action<int> fireUnit;
        Action onEnd;

        public bool SupplyActive => skill != null;
        public int SupplyRemaining => remaining;
        public int SupplyCapacity => capacity;
        public bool SupplyExpiring => skill != null && expires - Time.time <= 3f;
        public string SupplyLabel => $"剩 {remaining} {unitName}";
        internal bool IsUsing(Skill s) => skill != null && s != null && skill.id == s.id;

        /// fireUnit(n) fires the n-th unit (0-based). onEnd runs once when the supply ends for any reason.
        internal static bool Begin(PlayerController p, Skill skill, string group, int units, string unitName,
            float seconds, float cadence, Action<int> fireUnit, Action onEnd = null)
        {
            if (!p || !p.IsAlive || skill == null || skill.CooldownLeft > 0f)
            { Debug.Log($"[FireSupply] {skill?.id} refused: alive {p && p.IsAlive}, cooldown {skill?.CooldownLeft}"); return false; }
            var s = p.GetComponent<FireSupply>() ?? p.gameObject.AddComponent<FireSupply>();
            if (s.skill != null)
            {
                if (s.skill.id == skill.id || s.group != group)
                { Debug.Log($"[FireSupply] {skill.id} refused: {s.skill.id} ({s.group}) still loaded"); return false; }
                s.End();
            }
            p.CancelRangedInput();
            s.p = p; s.skill = skill; s.group = group; s.unitName = unitName;
            s.capacity = s.remaining = units;
            s.expires = Time.time + seconds;
            s.cadence = cadence;
            s.nextUnit = 0f;
            s.fireUnit = fireUnit; s.onEnd = onEnd;
            s.held = p.RapidFireHeld;
            s.tapUntil = float.NegativeInfinity;
            skill.ReadyAt = 0f;
            p.Say($"{skill.name} · 点 J 发射");
            return true;
        }

        /// The J edge while the supply lasts: consumed so the normal shot does not also fire.
        internal bool FireEdge(bool pressed)
        {
            if (skill == null) return false;
            if (pressed && !TryFire()) tapUntil = Time.time + PlayerController.TapBuffer;
            held = pressed;
            return true;
        }

        void Update()
        {
            if (skill == null) return;
            if (!p || !p.IsAlive || Time.time >= expires || remaining <= 0) { End(); return; }
            if (p.State is PlayerState.Hurt or PlayerState.Down) { held = false; return; }
            if ((Time.time <= tapUntil || held && p.TapAssist) && TryFire()) tapUntil = float.NegativeInfinity;
        }

        bool TryFire()
        {
            if (remaining <= 0 || Time.time < nextUnit || p.State is PlayerState.Hurt or PlayerState.Down) return false;
            int n = capacity - remaining;
            remaining--;
            nextUnit = Time.time + cadence;
            fireUnit?.Invoke(n);
            if (remaining <= 0) End();
            return true;
        }

        internal void End()
        {
            if (skill == null) return;
            skill.BeginCooldown();
            skill = null; remaining = 0; held = false;
            var done = onEnd; onEnd = null; fireUnit = null;
            done?.Invoke();
        }

        internal static void Withdraw(PlayerController p)
        {
            if (p && p.TryGetComponent<FireSupply>(out var s)) s.End();
        }

        void OnDisable() => End();
    }
}
