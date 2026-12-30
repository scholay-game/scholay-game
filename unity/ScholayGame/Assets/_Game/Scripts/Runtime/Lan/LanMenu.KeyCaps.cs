using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    public sealed partial class LanMenu
    {
        /// A row of key caps where a menu used to spell out its keys (第五张清单: 「↑ ↓ 选择 … Esc 返回」 became caps alone).
        /// Each key is the kit's blank cap (selui-key) with its own label on it; caps sit together, groups apart.
        /// `align` < 0 starts at x, 0 centres the row in the width, > 0 ends it at the right.
        void KeyRow(float x, float y, float width, float height, int align, params string[] groups)
        {
            if (PadInHand.Touch) return;   // no keys on a phone: every page has its buttons, and 返回
            const float Cap = 30f, Space = 6f, GroupSpace = 22f;
            var cap = GameSprites.Get("selui-key");
            float total = 0f;
            var widths = new float[groups.Length][];
            for (int g = 0; g < groups.Length; g++)
            {
                var keys = groups[g].Split(' ');
                widths[g] = new float[keys.Length];
                for (int k = 0; k < keys.Length; k++)
                {
                    widths[g][k] = Mathf.Max(Cap, 12f + keys[k].Length * 9f);
                    total += widths[g][k] + (k > 0 ? Space : 0f);
                }
                if (g > 0) total += GroupSpace;
            }
            float at = align < 0 ? x : align == 0 ? x + (width - total) / 2f : x + width - total;
            float top = y + (height - Cap) / 2f;
            for (int g = 0; g < groups.Length; g++)
            {
                if (g > 0) at += GroupSpace;
                var keys = groups[g].Split(' ');
                for (int k = 0; k < keys.Length; k++)
                {
                    if (k > 0) at += Space;
                    var box = Box(panel, "Key " + keys[k], at, top, widths[g][k], Cap);
                    var im = box.gameObject.AddComponent<Image>();
                    im.raycastTarget = false;
                    if (cap) Framed(im, widths[g][k] > Cap + 2 ? "selui-key-wide" : "selui-key"); else im.color = new Color32(214, 206, 186, 255);
                    var t = Label(box, keys[k], 14, Cream, -4, 0, widths[g][k] + 8, Cap * .76f, true);
                    t.alignment = TextAnchor.MiddleCenter;
                    at += widths[g][k];
                }
            }
        }
    }
}
