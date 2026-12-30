using UnityEngine;

namespace ScholayGame
{
    /// 靠近装备的小石牌（主创 12-20）: the E plate with what the piece is. First row the key, the name in its quality's colour and
    /// the price on the stall; second the slot, the attribute with how it compares with what is worn there, and the set; third its small
    /// bonuses, fourth the 词条, each in one line when it has any. GearCard works out what it says; this only lays it out.
    internal static class GearPlate
    {
        const float Side = 12f, Top = 8f, Row = 24f, RowGap = 4f, Gap = 6f;
        const int NameSize = 19, NumberSize = 17, LineSize = 16;
        static readonly Color Up = new Color32(132, 204, 128, 255), Down = new Color32(222, 110, 88, 255), Quiet = new Color32(205, 190, 160, 255),
            Carved = new Color32(196, 178, 148, 255);

        /// `key`: the key that takes it, null when this player may not (another's piece); `live` false: it would do nothing now.
        internal static void Draw(GearCard c, Vector3 foot, string key, bool live, int price = -1, bool afford = true)
        {
            if (c == null || foot.z <= 0f || StonePlate.Scale <= 0f || !StonePlate.Ready) return;
            var was = GUI.matrix; GUI.matrix = Matrix4x4.identity;
            string cost = price >= 0 ? price.ToString() : null;
            float keyW = key != null ? StonePlate.KeyWidth(key) + Gap + 2f : 0f;
            float first = keyW + StonePlate.Width(c.name, NameSize) + (c.maxLevel > 0 ? 8f + c.maxLevel * 11f : 0f) + (cost != null ? 16f + 24f + StonePlate.Width(cost, NumberSize) : 0f);
            float second = Second(c, null), third = Mathf.Max(StonePlate.Width(c.bonus, LineSize), StonePlate.Width(c.line, LineSize));
            float width = Mathf.Max(first, second, third) + 2f * Side + 4f;
            float height = 2f * Top + StonePlate.KeyHeight + RowGap + Row + (c.bonus != "" ? RowGap + 20f : 0f) + (c.line != "" ? RowGap + 20f : 0f);
            var r = StonePlate.Over(foot, new Vector2(width, height));
            StonePlate.Prompt(r);
            StonePlate.Plate(r);
            float x = r.x + Side + 2f, y = r.y + Top, right = r.xMax - Side - 2f;
            if (key != null) StonePlate.Key(x, y, key, live);
            x += keyW;
            StonePlate.Words(new Rect(x, y, 400f, StonePlate.KeyHeight), c.name, NameSize, LanMenu.QualityColor(c.quality), bold: true);
            x += StonePlate.Width(c.name, NameSize) + 8f;
            for (int i = 0; i < c.maxLevel; i++, x += 11f)   // a 词条件's level as set stones
                {
                StonePlate.Icon(StonePlate.Get("selui-disc"), new Rect(x, y + 8f, 10f, 10f), new Color32(22, 17, 14, 255));
                StonePlate.Icon(StonePlate.Get("selui-disc"), new Rect(x + 1.5f, y + 9.5f, 7f, 7f), i < c.level ? RuneArt.Amber : new Color32(84, 72, 61, 255));
            }
            if (cost != null)
            {
                float w = StonePlate.Width(cost, NumberSize);
                StonePlate.Words(new Rect(right - w, y, w + 4f, StonePlate.KeyHeight), cost, NumberSize, afford ? RuneArt.Amber : (Color)PromptArt.Short, bold: true);
                StonePlate.Icon(StonePlate.Get(PromptArt.FundsSprite), new Rect(right - w - 26f, y + 1f, 24f, 24f), Color.white);
            }
            y += StonePlate.KeyHeight + RowGap;
            Second(c, new Rect(r.x + Side + 2f, y, right - r.x - Side - 2f, Row));
            y += Row + RowGap;
            foreach (var said in new[] { c.bonus, c.line })
            {
                if (said == "") continue;
                StonePlate.Words(new Rect(r.x + Side + 2f, y, 600f, 20f), said, LineSize, StonePlate.Ink);
                y += 20f + RowGap;
            }
            GUI.matrix = was;
        }

        /// The second row: drawn into `to`, or only measured when null.
        static float Second(GearCard c, Rect? to)
        {
            float x = to?.x ?? 0f, from = x, y = to?.y ?? 0f;
            bool draw = to != null;
            if (draw && MazeMapView.IconTexture(c.slot) is { } slot)
            {
                var was = GUI.color; GUI.color = Carved.linear;
                float k = Mathf.Max(1f, Mathf.Round(20f * StonePlate.Scale / 9f)) * 9f;   // its nine dots on whole pixels
                GUI.DrawTexture(new Rect(Mathf.Round(x * StonePlate.Scale), Mathf.Round((y + Row / 2f) * StonePlate.Scale - k / 2f), k, k), slot);
                GUI.color = was;
            }
            x += 20f + 12f;
            if (GearCard.ArmourMark(c.item?.armour) is { } kind)
            {
                x -= 6f;
                if (draw) StonePlate.Icon(kind, new Rect(x, y + 1f, 22f, 22f), Color.white);
                x += 22f + 12f;
            }
            if (c.attr >= 0) x = Attribute(c.attr, $"+{c.points:0}", c.diff[c.attr], x, y, draw);
            for (int a = 0; a < 3; a++)   // what its place takes away of another attribute
                if (a != c.attr && c.diff[a] < 0) x = Attribute(a, $"−{-c.diff[a]:0}", c.diff[a], x, y, draw);
            if (c.setName != "")
            {
                string count = $"{c.setName} {c.setWorn}/{GearCard.SetFull}";
                float w = 28f + StonePlate.Width(count, NumberSize - 1);
                float at = draw ? Mathf.Max(x, to.Value.xMax - w) : x;
                if (draw)
                {
                    bool lit = c.setWorn >= GearCard.SetNeeds || c.setAfter >= GearCard.SetNeeds;   // with this one on, the rule is lit
                    StonePlate.Icon(GearCard.SetMark(c.setChapter), new Rect(at, y, 24f, 24f), lit ? Color.white : new Color(.78f, .78f, .78f, 1f));
                    StonePlate.Words(new Rect(at + 28f, y, w, Row), count, NumberSize - 1, lit ? RuneArt.Amber : Quiet);
                }
                x = at + w;
            }
            else x -= 12f;
            return x - from;
        }

        static float Attribute(int a, string number, double diff, float x, float y, bool draw)
        {
            float w = StonePlate.Width(number, NumberSize);
            if (draw)
            {
                // 符石光效 (主创 12-22, 装备卡 the steady light only): what the piece gives, 3–4 faint, 5–6 bright, 7 on brightest
                int pts = 0;
                foreach (char ch in number) if (ch >= '0' && ch <= '9') pts = pts * 10 + (ch - '0');
                float light = pts >= 7 ? .9f : pts >= 5 ? .6f : pts >= 3 ? .3f : 0f;
                if (light > 0)
                {
                    var hue = (Color)PromptArt.AttrColors[a];
                    StonePlate.Icon(RuneGlow.Soft, new Rect(x - 14f, y - 14f, 52f, 52f), new Color(hue.r, hue.g, hue.b, light));
                }
                StonePlate.Icon(StonePlate.Get(PromptArt.AttrIcons[a]), new Rect(x, y, 24f, 24f), Color.white);
                StonePlate.Words(new Rect(x + 26f, y, w + 6f, Row), number, NumberSize, diff < 0 && number[0] == '−' ? Down : StonePlate.Ink, bold: true);
                if (diff != 0) Arrow(x + 26f + w + 5f, y + Row / 2f, diff > 0);
            }
            return x + 26f + w + (diff != 0 ? 5f + 12f : 0f) + 14f;
        }

        /// A small triangle in whole pixels.
        static void Arrow(float x, float middle, bool up)
        {
            float k = StonePlate.Scale;
            int rows = Mathf.Max(4, Mathf.RoundToInt(7f * k)), left = Mathf.RoundToInt(x * k), top = Mathf.RoundToInt(middle * k - rows / 2f);
            var was = GUI.color; GUI.color = (up ? Up : Down).linear;
            for (int i = 0; i < rows; i++)
            {
                int half = Mathf.RoundToInt((up ? i + 1 : rows - i) * .72f);
                GUI.DrawTexture(new Rect(left + rows * .72f - half, top + i, 2 * half, 1), Texture2D.whiteTexture);
            }
            GUI.color = was;
        }
    }
}
