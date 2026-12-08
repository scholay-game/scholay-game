using UnityEngine;

namespace ScholayGame
{
    /// Player preferences changed from the in-game settings page (LanMenu, Page.Settings) and kept between runs.
    internal static class GameSettings
    {
        const string ComboKey = "game.combo-commands", TapAssistKey = "game.tap-assist";
        static bool? comboCommands, tapAssist;

        /// 连点辅助: holding J or K while a tap buff lasts taps for the player at the buff's own rate. Off by default,
        /// so holding J always charges. Each LAN player sends their own choice with their input.
        internal static bool TapAssist
        {
            get => tapAssist ??= PlayerPrefs.GetInt(TapAssistKey, 0) == 1;
            set
            {
                tapAssist = value;
                PlayerPrefs.SetInt(TapAssistKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// Direction combos ("down, forward + J" casts a skill). Off by default: ordinary walking produced the short
        /// ones by accident, so skills are cast from the skill bar (1–9) unless the player turns combos on. In a LAN
        /// game the host resolves every player's input, so the host's choice applies to the whole room.
        internal static bool ComboCommands
        {
            get => comboCommands ??= PlayerPrefs.GetInt(ComboKey, 0) == 1;
            set
            {
                comboCommands = value;
                PlayerPrefs.SetInt(ComboKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }
    }
}
