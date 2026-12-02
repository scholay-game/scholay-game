using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// Every number that items, talents, forms, rage states and reagents may change (SYSTEMS.md rule 1).
    /// Character weapon numbers (damage range, fire interval ...) stay in CharacterDef; these stats are the
    /// multipliers on top of them, so one item works the same on every character.
    public enum Stat
    {
        Damage,        // x outgoing damage
        AttackSpeed,   // x attacks per second (fire interval is divided by it)
        MoveSpeed,     // x walk / run / depth speed
        DamageTaken,   // x incoming damage (armor break raises it, guard lowers it)
        CritChance,    // 0..1
        CritDamage,    // x damage on a crit
        ReloadSpeed,   // x reload speed
        StatusPower,   // x status tick damage / heal
        ProcRate,      // x chance of every trigger effect
        MaxHp,
    }

    /// Flat: + value. Percent: all percents of a stat are summed, then x (1 + sum). Multiply: x value each.
    public enum ModOp { Flat, Percent, Multiply }

    /// On/off states that items and forms switch on (counted per source, so two sources stack safely).
    [Flags]
    public enum ActorFlag { None = 0, SuperArmor = 1, NoDodge = 2, Frozen = 4, FreeAmmo = 8 }

    [Serializable]
    public struct StatMod
    {
        public Stat stat;
        public ModOp op;
        public float value;

        public StatMod(Stat stat, ModOp op, float value) { this.stat = stat; this.op = op; this.value = value; }
        public static StatMod Pct(Stat s, float v) => new StatMod(s, ModOp.Percent, v);
        public static StatMod Mul(Stat s, float v) => new StatMod(s, ModOp.Multiply, v);
        public static StatMod Flat(Stat s, float v) => new StatMod(s, ModOp.Flat, v);
        public StatMod Scaled(float k) => op == ModOp.Multiply ? new StatMod(stat, op, Mathf.Pow(value, k)) : new StatMod(stat, op, value * k);

        public override string ToString()
        {
            string n = StatNames.Get(stat);
            return op switch
            {
                ModOp.Flat => $"{n} {(value >= 0 ? "+" : "")}{value:0.##}",
                ModOp.Percent => $"{n} {(value >= 0 ? "+" : "")}{value * 100:0}%",
                _ => $"{n} ×{value:0.##}",
            };
        }
    }

    public static class StatNames
    {
        public static string Get(Stat s) => s switch
        {
            Stat.Damage => "伤害", Stat.AttackSpeed => "攻速", Stat.MoveSpeed => "移速", Stat.DamageTaken => "受到伤害",
            Stat.CritChance => "暴击率", Stat.CritDamage => "暴击伤害", Stat.ReloadSpeed => "换弹速度",
            Stat.StatusPower => "状态强度", Stat.ProcRate => "触发率", Stat.MaxHp => "生命上限", _ => s.ToString(),
        };
    }

    /// Base values plus modifiers, each tagged with the object that granted it (an item, a form, a status ...).
    /// Removing a source removes everything it granted.
    public class StatBlock
    {
        static readonly Dictionary<Stat, float> Defaults = new Dictionary<Stat, float>
        {
            { Stat.Damage, 1f }, { Stat.AttackSpeed, 1f }, { Stat.MoveSpeed, 1f }, { Stat.DamageTaken, 1f },
            { Stat.CritChance, 0f }, { Stat.CritDamage, 1.5f }, { Stat.ReloadSpeed, 1f }, { Stat.StatusPower, 1f },
            { Stat.ProcRate, 1f }, { Stat.MaxHp, 100f },
        };

        readonly Dictionary<Stat, float> baseValues = new Dictionary<Stat, float>();
        readonly List<(StatMod mod, object source)> mods = new List<(StatMod, object)>();
        readonly List<(ActorFlag flag, object source)> flags = new List<(ActorFlag, object)>();

        /// Increments on every change (cheap "did anything change" check for UI and caches).
        public int Version { get; private set; }

        public float Base(Stat s) => baseValues.TryGetValue(s, out var v) ? v : Defaults[s];
        public void SetBase(Stat s, float v) { baseValues[s] = v; Version++; }

        public float Get(Stat s)
        {
            float flat = 0f, pct = 0f, mul = 1f;
            foreach (var (m, _) in mods)
            {
                if (m.stat != s) continue;
                switch (m.op)
                {
                    case ModOp.Flat: flat += m.value; break;
                    case ModOp.Percent: pct += m.value; break;
                    default: mul *= m.value; break;
                }
            }
            float v = (Base(s) + flat) * Mathf.Max(0f, 1f + pct) * mul;
            return s switch
            {
                Stat.CritChance => Mathf.Clamp01(v),
                Stat.AttackSpeed or Stat.ReloadSpeed => Mathf.Max(0.1f, v),
                _ => Mathf.Max(0f, v),
            };
        }

        public void Add(StatMod m, object source) { mods.Add((m, source)); Version++; }

        public void Add(IEnumerable<StatMod> list, object source)
        {
            if (list == null) return;
            foreach (var m in list) mods.Add((m, source));
            Version++;
        }

        public void AddFlags(ActorFlag f, object source)
        {
            foreach (ActorFlag one in Enum.GetValues(typeof(ActorFlag)))
                if (one != ActorFlag.None && (f & one) != 0) flags.Add((one, source));
            Version++;
        }

        public bool Has(ActorFlag f) { foreach (var (x, _) in flags) if ((x & f) != 0) return true; return false; }

        public bool HasSource(object source)
        {
            foreach (var (_, s) in mods) if (ReferenceEquals(s, source)) return true;
            foreach (var (_, s) in flags) if (ReferenceEquals(s, source)) return true;
            return false;
        }

        /// Removes every modifier and flag from `source`; returns how many were removed.
        public int RemoveSource(object source)
        {
            int n = mods.RemoveAll(e => ReferenceEquals(e.source, source)) + flags.RemoveAll(e => ReferenceEquals(e.source, source));
            if (n > 0) Version++;
            return n;
        }

        public IEnumerable<(StatMod mod, object source)> Modifiers => mods;
    }
}
