namespace ScholayGame
{
    /// A skill that, once cast, loads a supply (shots, punches, swings). Tap buffs (FireSupply, ComboStance,
    /// 双手快投) spend one unit per tap of J or K; the rest (gatling, Buck's guns) fire while held. Rhino's rapid throws were the first;
    /// Buck's guns, Yami's and Relie's rapid fire and the combo stances follow the same rules:
    /// the supply lasts a fixed time or count, a skill of the same route replaces it, the cooldown starts
    /// when it runs out, and without it J and K are the normal attacks again.
    /// The meter over the head and the LAN snapshot read every supply through this interface.
    internal interface ISkillSupply
    {
        bool SupplyActive { get; }
        int SupplyRemaining { get; }
        int SupplyCapacity { get; }
        bool SupplyExpiring { get; }   // last seconds of the time limit: the meter blinks
        string SupplyLabel { get; }
    }

    /// A timed form or transformation (slot 1): the shared bar over the head shows its seconds left.
    internal interface ITimedForm
    {
        bool FormActive { get; }
        float FormSecondsLeft { get; }
        float FormSeconds { get; }
        string FormName { get; }
        /// The move that turned the hero (a field guide id): the form's own blows are its (PlayMoves).
        string FormGuide { get; }
    }

    public partial class PlayerController
    {
        internal ITimedForm TimedForm
        {
            get
            {
                foreach (var f in GetComponents<ITimedForm>()) if (f.FormActive) return f;
                return null;
            }
        }

        internal static float TimedFraction(ITimedForm f) => f.FormSeconds <= 0f ? 0f : UnityEngine.Mathf.Clamp01(f.FormSecondsLeft / f.FormSeconds);

        /// The supply the player is spending now, if any.
        internal ISkillSupply Supply
        {
            get
            {
                if (RhinoRapidBuff.Active(this)) return rhinoRapid;
                if (Kit is BuckKit buck && buck.Combat && buck.Combat.SupplyActive) return buck.Combat;
                foreach (var s in GetComponents<ISkillSupply>()) if (s.SupplyActive) return s;
                return null;
            }
        }

        internal static float SupplyFraction(ISkillSupply s) =>
            s == null || s.SupplyCapacity <= 0 ? 0f : (float)s.SupplyRemaining / s.SupplyCapacity;
    }
}
