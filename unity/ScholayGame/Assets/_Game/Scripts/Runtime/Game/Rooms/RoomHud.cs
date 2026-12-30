using UnityEngine;

namespace ScholayGame
{
    /// The rooms' own line at the top of the screen (挑战房的条件和进度), on the E prompt's stone plate (StonePlate).
    internal static class RoomHud
    {
        const int Size = 18;

        /// One line centred at `top` (points from the top of a 1280 × 720 screen), in `color`.
        internal static void Line(string words, float top, Color color)
        {
            if (string.IsNullOrEmpty(words) || StonePlate.Scale <= 0f) return;
            var was = GUI.matrix; GUI.matrix = Matrix4x4.identity;
            float w = StonePlate.Width(words, Size) + 32f;
            var r = new Rect((StonePlate.ScreenWidth - w) / 2f, top, w, StonePlate.Height);
            StonePlate.Plate(r);
            StonePlate.Words(r, words, Size, color, TextAnchor.MiddleCenter);
            GUI.matrix = was;
        }
    }
}
