using System;
using UnityEngine;

namespace ScholayGame
{
    public enum Team { Player, Enemy }

    /// Anything that can deal or take damage: the player, enemies, and later summons.
    public interface ICombatant
    {
        Team Team { get; }
        string Name { get; }
        bool Alive { get; }
        float X { get; }
        float Depth { get; }
        Vector3 Center { get; }
        StatBlock Stats { get; }
        StatusHost Status { get; }
        /// Apply already-resolved damage with its hit reaction. Returns false if it was ignored (invulnerable ...).
        bool ApplyDamage(int damage, HitInfo reaction, ICombatant attacker);
        void Heal(int amount);
    }

    /// Where a hit came from. Item triggers can filter on it.
    public enum DamageSource { Weapon, AirShot, Melee, Skill, Summon, Status, Effect, Enemy }

    public enum Element { None, Fire, Shock, Ice, Life }

    /// One attack action (SYSTEMS.md: "按攻击动作结算"): one shot / swing / cast / summon attack, pellets included.
    public struct AttackEvent
    {
        public ICombatant attacker;   // who swung (the summon itself, for a summon)
        public ICombatant owner;      // who it counts for (the summon's master)
        public DamageSource source;
        public float procCoef;
    }

    public struct HitEvent
    {
        public ICombatant attacker, owner, target;
        public DamageSource source;
        public Element element;
        public int damage;
        public bool crit, killed;
        public bool big;   // a heavy blow or a top roll (HitInfo.big)
        public MeleeStyle meleeStyle;
        public bool meleeFinisher;
        public float chargePower;
        public float shake;   // how hard the blow shook the screen (HitInfo.shake): Haptics takes it for its weight
        public bool chargeAccent;
        public ChargeBurst chargeBurst;
        public bool rhinoCell;
        public float hitDirection;
        /// 1 for the player's own hits, about 0.6 for summons, 0 for damage made by effects (no chain reactions).
        public float procCoef;
        public Vector3 point;
        /// The move that dealt it (a field guide id), where the move itself said so; null: PlayMoves works it out (游玩记录).
        public string move;
    }

    public struct HurtEvent
    {
        public ICombatant victim, attacker;
        public int damage;
        public bool tick;   // a status or a liquid eating at the health, not a blow
    }

    public enum ActionKind { Dodge, Reload, Jump, UseReagent }

    public struct ActionEvent
    {
        public ICombatant actor;
        public ActionKind kind;
    }

    /// The combat event bus (SYSTEMS.md rule 2). Items, talents and gauges listen here instead of being called
    /// from weapon code. Cleared when a level starts so listeners from an old run cannot leak in.
    public static class CombatEvents
    {
        /// Proc coefficient for summon hits (SYSTEMS.md rule 3, tunable 0.5 - 0.7).
        public static float SummonProcCoef = 0.6f;

        public static event Action<AttackEvent> Attacked;
        public static event Action<HitEvent> Hit;
        public static event Action<HitEvent> Killed;
        public static event Action<HurtEvent> Hurt;
        public static event Action<ActionEvent> Acted;

        public static void Attack(ICombatant attacker, ICombatant owner, DamageSource source, float procCoef = 1f)
            => Attacked?.Invoke(new AttackEvent { attacker = attacker, owner = owner ?? attacker, source = source, procCoef = procCoef });

        public static void RaiseHit(in HitEvent e)
        {
            Hit?.Invoke(e);
            if (e.killed) Killed?.Invoke(e);
        }

        public static void RaiseHurt(ICombatant victim, ICombatant attacker, int damage, bool tick = false)
            => Hurt?.Invoke(new HurtEvent { victim = victim, attacker = attacker, damage = damage, tick = tick });

        public static void Act(ICombatant actor, ActionKind kind) => Acted?.Invoke(new ActionEvent { actor = actor, kind = kind });

        /// How many times Clear ran: a long-lived listener hooks itself again after a clear.
        public static int Clears { get; private set; }

        public static void Clear() { Attacked = null; Hit = null; Killed = null; Hurt = null; Acted = null; Clears++; }
    }
}
