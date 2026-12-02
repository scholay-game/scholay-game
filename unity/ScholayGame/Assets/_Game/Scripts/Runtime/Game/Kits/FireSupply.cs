using System;
using UnityEngine;

namespace ScholayGame
{
    /// A ranged supply (ISkillSupply) for skills that are not Rhino's or Buck's own: the skill loads a number of
    /// units (a volley, an orb, a falling bolt); holding or mashing J fires one unit per beat until they or the
    /// time run out, and the cooldown starts then. While it lasts J fires the supply instead of the normal shot.
    /// Another supply of the same route replaces it (its cooldown starts at once).
    internal sealed class FireSupply : MonoBehaviour, ISkillSupply
    {
        const float MashWindow = .3f;
        PlayerController p;
        Skill skill;
        string group, unitName;
        int capacity, remaining;
        float expires, cadence, nextUnit, lastPress = float.NegativeInfinity;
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
            s.lastPress = float.NegativeInfinity;
            skill.ReadyAt = 0f;
            p.Say($"{skill.name} · 按住或连按 J 发射");
            return true;
        }

        /// The J edge while the supply lasts: consumed so the normal shot does not also fire.
        internal bool FireEdge(bool pressed)
        {
            if (skill == null) return false;
            if (pressed) { lastPress = Time.time; TryFire(); }
            held = pressed;
            return true;
        }

        void Update()
        {
            if (skill == null) return;
            if (!p || !p.IsAlive || Time.time >= expires || remaining <= 0) { End(); return; }
            if (p.State is PlayerState.Hurt or PlayerState.Down) { held = false; return; }
            if (held || Time.time - lastPress < MashWindow) TryFire();
        }

        void TryFire()
        {
            if (remaining <= 0 || Time.time < nextUnit || p.State is PlayerState.Hurt or PlayerState.Down) return;
            int n = capacity - remaining;
            remaining--;
            nextUnit = Time.time + cadence;
            fireUnit?.Invoke(n);
            if (remaining <= 0) End();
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
