using UnityEngine;

namespace ScholayGame
{
    internal sealed partial class RhinoMachines
    {
        /// The shadow of the car he stands in, which his own then joins (Carried). Not while he hops in or out: until his feet
        /// are down his shadow is under him like a jumper's. On the 公交车 too: he stands among its 猫鼬 in its shadow.
        internal static FloorShade ShadeUnder(PlayerController actor)
        {
            if (DeckAt(actor) != null) return DeckUnder(actor).vehicle.Shade;
            if (!actor.TryGetComponent<RhinoSeatRider>(out var rider) || !rider.Standing || !(rider.Seat is { vehicle: { } v } kit)) return null;
            if (!(kit.passenger == actor || kit.driving && kit.owner == actor)) return null;
            return Time.time - kit.standAt < HopTime(v.Kind) ? null : v.Shade;
        }
    }
}
