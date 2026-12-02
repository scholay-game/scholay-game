using UnityEngine;

namespace ScholayGame
{
    /// Everything needed to resolve one hit.
    public struct DamagePacket
    {
        public ICombatant attacker, owner;
        public DamageSource source;
        public Element element;
        public int min, max;
        public float procCoef;
        public HitInfo reaction;
        public bool noCrit;
        public bool? rolledCrit;
        public float critDamageBonus;
        /// Optional status put on the target by this hit (bullet attribute: fire rounds, ice rounds ...).
        public StatusDef status;
        public int statusStacks;
    }

    /// The single place damage is resolved (players, enemies, summons, statuses and item effects all come here):
    /// roll -> x attacker Damage -> x target DamageTaken -> crit -> apply -> on-hit status -> broadcast hit / kill.
    public static class DamageSystem
    {
        /// Seedable so tests are repeatable.
        public static System.Random Rng = new System.Random();

        public static bool RollCrit(ICombatant attacker, float bonusChance = 0f) =>
            Rng.NextDouble() < Mathf.Clamp01(attacker.Stats.Get(Stat.CritChance) + bonusChance);

        public static HitEvent Deal(DamagePacket p, ICombatant target)
        {
            if (target == null || !target.Alive) return default;
            var owner = p.owner ?? p.attacker;
            int roll = p.max > p.min ? Rng.Next(p.min, p.max + 1) : p.min;
            float dmg = roll;
            if (p.attacker != null) dmg *= p.attacker.Stats.Get(Stat.Damage);
            dmg *= target.Stats.Get(Stat.DamageTaken);
            bool crit = !p.noCrit && p.source != DamageSource.Status && p.attacker != null
                        && (p.rolledCrit ?? RollCrit(p.attacker));
            if (crit) dmg *= p.attacker.Stats.Get(Stat.CritDamage) + p.critDamageBonus;
            int final = Mathf.Max(p.min > 0 ? 1 : 0, Mathf.RoundToInt(dmg));

            var info = p.reaction;
            info.damage = final;
            info.element = p.element;
            info.critical = crit;
            info.big |= crit || (p.max - p.min >= 4 && roll >= p.max - 2);   // a top roll shows a big number
            if (info.point == Vector3.zero) info.point = target.Center;
            bool landed = target.ApplyDamage(final, info, p.attacker);

            if (landed && p.status != null && target.Alive && target.Status)
                target.Status.Apply(p.status, Mathf.Max(1, p.statusStacks), owner);

            var e = new HitEvent
            {
                attacker = p.attacker, owner = owner, target = target, source = p.source, element = p.element,
                damage = landed ? final : 0, crit = crit, killed = landed && !target.Alive,
                meleeStyle = info.meleeStyle, meleeFinisher = info.meleeFinisher, hitDirection = info.dirX,
                chargePower = info.chargePower, chargeAccent = info.chargeAccent, rhinoCell = info.rhinoCell,
                procCoef = p.source == DamageSource.Status || p.source == DamageSource.Effect ? 0f : p.procCoef, point = info.point,
            };
            if (landed) CombatEvents.RaiseHit(e);
            return e;
        }

        /// Damage with no hit reaction (status ticks, detonations): no stun, no hit-stop, never triggers items.
        public static HitEvent Tick(ICombatant target, ICombatant owner, int amount, Element element, DamageSource source = DamageSource.Status)
        {
            return Deal(new DamagePacket
            {
                attacker = null, owner = owner, source = source, element = element, min = amount, max = amount, noCrit = true,
                reaction = new HitInfo { tick = true, type = HitType.Light },
            }, target);
        }
    }
}
