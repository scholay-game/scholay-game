using UnityEngine;
using Side = ScholayGame.CampaignState.MazeSide;

namespace ScholayGame
{
    /// A door's lamps tell what lies behind it, in the same three colours in all six chapters: yellow a room nobody has been in
    /// (or that is not cleared), green one that is cleared, red the boss's (主创 12-23:「首领门用红灯」「未知没探索过的用黄， 已知的安全区域用绿」).
    /// All of a door's own lamps: in the pillars and behind the front door, at the way down, in the passage on the left, in the sign on the right. The colour is in
    /// the lamps alone: dull, no brighter than any lamp was, nothing on the floor. Yellow and red breathe, green burns steady.
    /// What is cleared is what the scope's map shows (CampaignState.mazeCleared), the host's in co-op.
    internal static class DoorLight
    {
        internal enum Kind { Unknown, Safe, Boss }
        internal static Color Yellow => new Color32(0xD2, 0x9A, 0x4C, 0xFF);
        internal static Color Green => new Color32(0x4E, 0x8C, 0x5C, 0xFF);
        internal static Color Red => new Color32(0xB0, 0x38, 0x22, 0xFF);

        /// The two small lamps at the way down are a few dots on the floor: their green is this much brighter, or it drowns on a blue floor (总台 12-23).
        internal static float GreenDown = 1.4f;

        /// Dev: this side's door counts as such a one whatever is behind it (pictures); TryAll: every side's.
        internal static Side? TrySide;
        internal static bool TryAll;
        internal static Kind TryKind;

        internal static Kind Of(Side side, string to)
        {
            if (TryAll || TrySide == side) return TryKind;
            var s = CampaignState.Current;
            if (string.IsNullOrEmpty(to)) return Kind.Unknown;
            return s.MazeIsCleared(to) ? Kind.Safe : to == s.Dealt?.boss ? Kind.Boss : Kind.Unknown;
        }

        /// The colour light layer `art` is tinted with; null: as it was painted, which is this yellow already but for the lamps in the
        /// pillars and at the way down in chapters 3 to 5 (green, blue, pale).
        internal static Color? Tint(Kind kind, string art) => kind switch
        {
            Kind.Safe => art.Contains("-door-down-") ? Green * new Color(GreenDown, GreenDown, GreenDown, 1f) : Green,
            Kind.Boss => Red,
            _ => art.Contains("-way-") || !(art.StartsWith("room-c3") || art.StartsWith("room-c4") || art.StartsWith("room-ftu") || art.StartsWith("room-c5")) ? null : Yellow,
        };
    }
}
