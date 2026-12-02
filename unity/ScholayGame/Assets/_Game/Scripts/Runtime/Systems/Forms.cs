using UnityEngine;

namespace ScholayGame
{
    /// A parameter pack (SYSTEMS.md: 形态): stat modifiers + flags + bullet attribute + aura colour.
    /// "只换参数包，不换模型": the rhino's three chambers, Buck's frenzy / vajra, Yami's summon styles.
    public class FormDef
    {
        public string id, name;
        public StatMod[] mods;
        public ActorFlag flags;
        public Color aura = Color.white;          // body tint while active (white = none)
        public float switchCooldown = 1.5f;        // before another switch is allowed
        public float switchStagger = 0.2f;         // short stun when switching by hand
        // bullet attribute while in this form (null = the weapon's own)
        public Element bulletElement;
        public StatusDef bulletStatus;
        public int bulletStacks = 1;
        /// Trigger effects active only in this form (e.g. the heal chamber's self-regen on hit).
        public TriggerDef[] triggers;

        public string Describe()
        {
            var parts = new System.Collections.Generic.List<string>();
            if (mods != null) foreach (var m in mods) parts.Add(m.ToString());
            if ((flags & ActorFlag.SuperArmor) != 0) parts.Add("霸体");
            if ((flags & ActorFlag.NoDodge) != 0) parts.Add("不能闪避");
            if (bulletStatus != null) parts.Add($"子弹附带{bulletStatus.name}");
            return string.Join("，", parts);
        }
    }

    /// The active form of one combatant. Entering a form removes the previous one's modifiers.
    public class FormSet
    {
        readonly ICombatant owner;
        readonly TriggerSet triggers;
        float readyAt;
        public FormDef Current { get; private set; }
        public float CooldownLeft => Mathf.Max(0f, readyAt - Time.time);
        public event System.Action<FormDef, FormDef> Changed;   // (old, new)

        public FormSet(ICombatant owner, TriggerSet triggers = null) { this.owner = owner; this.triggers = triggers; }

        /// Manual switch: respects the cooldown. Forced switches (gauge levels) ignore it.
        public bool TryEnter(FormDef f, bool force = false)
        {
            if (f == Current) return false;
            if (!force && Time.time < readyAt) return false;
            var old = Current;
            if (old != null) { owner.Stats.RemoveSource(old); triggers?.RemoveSource(old); }
            Current = f;
            if (f != null)
            {
                owner.Stats.Add(f.mods, f);
                if (f.flags != ActorFlag.None) owner.Stats.AddFlags(f.flags, f);
                triggers?.Add(f.triggers, f);
                if (!force) readyAt = Time.time + f.switchCooldown;
            }
            Changed?.Invoke(old, f);
            return true;
        }

        public void Exit() { TryEnter(null, true); }
    }
}
