namespace ScholayGame
{
    /// A skill that, once cast, loads a supply (shots, punches, swings) the player spends by holding or
    /// mashing J or K: holding and tapping fast do the same thing. Rhino's rapid throws were the first;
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

    public partial class PlayerController
    {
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
