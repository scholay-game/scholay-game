#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    internal static class CharacterSelection
    {
        static PlayerController SoloPlayer => Object.FindFirstObjectByType<LevelDirector>()?.Player;
        internal static int DeveloperCharacterIndex => LanSession.InGame
            ? LanSession.Slots.FirstOrDefault(s => s.seat == LanSession.LocalSeat)?.character ?? -1
            : SoloPlayer?.CharIndex ?? -1;

        internal static string Occupancy(int character)
        {
            if (!LanSession.ValidCharacter(character)) return "";
            if (!LanSession.InGame) return DeveloperCharacterIndex == character ? "我" : "";
            var owner = LanSession.Slots.FirstOrDefault(s => s.character == character);
            if (owner == null) return "";
            return owner.seat == LanSession.LocalSeat ? "我" : owner.name + (owner.online ? "" : "（离线）");
        }

        internal static bool TryDeveloperSwitch(int character, out string reason)
        {
            if (LanSession.InGame) return LanSession.TryDeveloperCharacter(LanSession.LocalSeat, character, out reason);
            var player = SoloPlayer;
            if (!player || !LanSession.ValidCharacter(character)) { reason = "请先进入战役并选择有效角色"; return false; }
            if (player.CharIndex == character) { reason = "当前已是这个角色"; return false; }
            var companion = player.Level?.Heroes.Find(hero => hero.Companion != null && hero.CharIndex == character);
            if (companion && companion.State != PlayerState.Free) { reason = "队友正在行动，站定后再换"; return false; }
            int previous = player.CharIndex;
            if (!player.ApplyDeveloperCharacter(character)) { reason = "角色正在行动，站定后再换"; return false; }
            if (companion) companion.ApplyDeveloperCharacter(previous);
            CampaignState.Current.soloCharacter = character;
            CampaignState.Current.Save();
            reason = "已切换到" + player.Def.displayName;
            return true;
        }
    }
}
#endif
