using UnityEngine;

namespace ScholayGame
{
    /// The old meerkat chief (老狐獴族长, camp.json npc.elder): the one place camp spends 肖莱币. E opens his page
    /// (LanMenu.Camp): the camp's levels one after the other (CampLevels), and for now the scope's own three beside them
    /// (how the two become one is asked). Every machine buys for itself (camp.json): co-op guests find his replica by its role.
    internal static class CampChief
    {
        internal const string Prefix = "meerkatchief";
        const float Reach = 1.5f;

        internal static NpcIdle Find()
        {
            foreach (var npc in NpcIdle.Residents) if (npc && npc.Role == Resident.Chief) return npc;
            return null;
        }

        internal static bool Near(Vector2 at)
        {
            var npc = Find();
            if (!npc) return false;
            float dx = (npc.Body.x - at.x) / Reach, dy = (npc.Body.depth - at.y) / 1.1f;
            return dx * dx + dy * dy <= 1f;
        }

        /// The key and the next level's price, no words (第五张清单删字); the key alone when the camp is done.
        internal static string Hint => CampLevels.Level < CampLevels.Max ? $"E [coin]{CampLevels.PriceOf(CampLevels.Level + 1)}" : "E ";

        /// What the last purchase meant on this machine, never shown (the co-op test reads it): the player hears the denied
        /// or the clear sound, and the page and the camp change their look.
        internal static string LastSaid { get; private set; }

        static void Say(string text) => LastSaid = text;

        internal static void Use() => LanMenu.OpenCamp(LanMenu.CampPage.Chief);

        static bool Pay(int price)
        {
            if (ScholayCoins.Spend(price)) return true;
            Say($"肖莱币不够：还差 {price - ScholayCoins.Balance}");
            GameAudio.Play(GameAudio.Cue.Denied);
            return false;
        }

        internal static bool BuyLevel()
        {
            int next = CampLevels.Level + 1;
            if (next > CampLevels.Max || !Pay(CampLevels.PriceOf(next))) return false;
            CampLevels.Level = next;
            Debug.Log($"[Coins] the chief raised the camp to {next} for {CampLevels.PriceOf(next)}: {ScholayCoins.Balance} left");
            Say($"营地升到 {next} 级");
            GameAudio.Play(GameAudio.Cue.Clear);
            if (!LanSession.InGame || LanSession.IsHost) Object.FindAnyObjectByType<LevelDirector>()?.OpenCampPeople();
            return true;
        }

        internal static bool BuyScope()
        {
            int next = ScopeUpgrade.Bought + 1;
            if (next > ScopeUpgrade.Max || !Pay(ScopeUpgrade.PriceOf(next))) return false;
            ScopeUpgrade.Bought = next;
            Debug.Log($"[Coins] the chief upgraded the scope to {next}: {ScholayCoins.Balance} left");
            Say($"示波器升到 {next} 级");
            GameAudio.Play(GameAudio.Cue.Clear);
            return true;
        }
    }
}
