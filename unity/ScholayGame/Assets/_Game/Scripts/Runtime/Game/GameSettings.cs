using UnityEngine;

namespace ScholayGame
{
    /// Player preferences changed from the in-game settings page (LanMenu, Page.Settings) and kept between runs.
    internal static class GameSettings
    {
        const string ComboKey = "game.combo-commands", TapAssistKey = "game.tap-assist", RecordsKey = "game.play-records", NumbersKey = "game.damage-numbers", VibrationKey = "game.vibration";
        static int? vibration;
        static bool? comboCommands, tapAssist, playRecords, damageNumbers;

        /// 游玩记录 as a new player finds it: on in the playtest kits; the public release turns it off here (ask the lead then).
        const bool RecordsByDefault = true;

        /// 游玩记录 (PlayRecorder): keep what a run was like on this machine and hand it to the office server when it is there.
        internal static bool PlayRecords
        {
            get => playRecords ??= PlayerPrefs.GetInt(RecordsKey, RecordsByDefault ? 1 : 0) == 1;
            set
            {
                playRecords = value;
                PlayerPrefs.SetInt(RecordsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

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

        /// 伤害数字 (主创 12-25): the damage this player deals, over the enemy's head. Off by default; in a LAN game each player's own.
        internal static bool DamageNumbers
        {
            get => damageNumbers ??= PlayerPrefs.GetInt(NumbersKey, 0) == 1;
            set
            {
                damageNumbers = value;
                PlayerPrefs.SetInt(NumbersKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// 震动 (主创 12-29), on a phone: 0 off, 1 soft, 2 strong as a new player finds it (Haptics).
        internal static int Vibration
        {
            get => vibration ??= UnityEngine.Mathf.Clamp(PlayerPrefs.GetInt(VibrationKey, 2), 0, 2);
            set
            {
                vibration = UnityEngine.Mathf.Clamp(value, 0, 2);
                PlayerPrefs.SetInt(VibrationKey, vibration.Value);
                PlayerPrefs.Save();
            }
        }

        /// For films and tests: on or off for this run only, nothing written down.
        internal static void ShowNumbersOnce(bool on) => damageNumbers = on;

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
