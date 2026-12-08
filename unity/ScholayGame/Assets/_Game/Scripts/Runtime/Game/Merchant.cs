using UnityEngine;

namespace ScholayGame
{
    /// The tribe's trader: a meerkat who never speaks and deals by gesture. One window, as an MMO vendor: his goods (buy) and the backpack (sell).
    /// Selling one returns 10 经费, buying one costs 20 (half is lost on a round trip). 器械 and 试剂 are not for sale.
    internal static class Merchant
    {
        internal const string Prefix = "meerkat";
        internal const int SellPrice = 10, BuyPrice = 20;
        internal const float Reach = 1.6f;

        internal static NpcIdle Find()
        {
            foreach (var npc in NpcIdle.Residents) if (npc && npc.Role == Resident.Merchant) return npc;
            return null;
        }

        internal static bool Near(Vector2 at)
        {
            var npc = Find();
            if (!npc) return false;
            float dx = (npc.Body.x - at.x) / Reach, dy = (npc.Body.depth - at.y) / 1.1f;
            return dx * dx + dy * dy <= 1f;
        }
    }
}
