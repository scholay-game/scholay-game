using UnityEngine;

namespace ScholayGame
{
    // QuickCheats' feedback on the HUD: the health bar flashes when the lock goes on or off and stays a cool stone blue
    // while it is on (amber is taken by a teammate helping a fallen hero up, bone by the shield, red by low health); the
    // 经费 counter bumps like a pickup's.
    public partial class LevelHud
    {
        static readonly Color32 HpLocked = new Color32(92, 146, 176, 255);
        static float healthFlash;
        static bool fundsBump;

        internal static void FlashHealth() => healthFlash = .45f;
        internal static void BumpFunds() => fundsBump = true;

        static float HealthFlash => healthFlash > 0f ? healthFlash / .45f * .8f : 0f;

        static Color HealthColor(float health, bool locked)
        {
            Color c = locked ? HpLocked : health < .3f ? HpLow : Hp;
            return Color.Lerp(c, Color.white, HealthFlash);
        }

        void TickCheats()
        {
            if (healthFlash > 0f) healthFlash -= Time.unscaledDeltaTime;
            if (fundsBump) { fundsBump = false; backpackBump[StudyResource.Count] = .35f; }
        }
    }
}
