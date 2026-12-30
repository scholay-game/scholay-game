using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ScholayGame
{
    /// Icons and colours inside a prompt over a hero (第五张清单, 12-19: no words while playing, a key cap with icons and
    /// numbers). The one way every prompt plate writes pictures (rooms, maze-lan and gear, merged 12-19):
    /// - [sprite-name] (a sprite in Resources/Sprites, or one of the short names in `Aliases`) draws that sprite one line high;
    /// - [#RRGGBB] colours the words and icons after it, [#] goes back to the plate's own colour;
    /// - the rest is drawn as text, meant for numbers (gear and stat descriptions may keep a short name).
    /// "E " alone is the key cap and nothing after it (NpcConversation.KeyFirst).
    internal static class PromptArt
    {
        /// The 经费 icon's sprite, and its token.
        internal const string FundsSprite = "currency-funds", CoinSprite = "currency-scholay-coin";
        internal static readonly string FundsIcon = Icon(FundsSprite);
        /// Back to the plate's own colour.
        internal const string Untint = "[#]";
        /// Money short: the price in red.
        internal static readonly Color32 Short = new(0xE0, 0x4A, 0x3C, 0xFF);

        /// 智 技 体 as pictures (GearAttrs order), and their colours (gear).
        internal static readonly string[] AttrIcons = { "attr-intellect", "attr-skill", "attr-body" };
        internal static readonly Color32[] AttrColors = { new(140, 224, 106, 255), new(255, 222, 110, 255), new(235, 110, 90, 255) };

        /// Short names some prompts use (maze-lan's camp prompts).
        static readonly Dictionary<string, string> Aliases = new()
        {
            ["coin"] = CoinSprite, ["funds"] = FundsSprite, ["swap"] = "shop-swap-sign", ["scope"] = "ui-scope-lv1",
        };

        /// Until when a 肖莱币 icon on a plate flashes red (the chief said no: CampChief.Use).
        internal static float CoinDeniedUntil;

        internal static string Icon(string sprite) => string.IsNullOrEmpty(sprite) ? "" : "[" + sprite + "]";
        internal static string Tint(Color32 c) => "[#" + ColorUtility.ToHtmlStringRGB(c) + "]";

        /// The 经费 icon and the price, red when `funds` is short of it.
        internal static string Funds(int price, int funds) =>
            funds >= price ? FundsIcon + price : Tint(Short) + FundsIcon + price + Untint;

        /// `n` of the same icon in a row (casts left as baits).
        internal static string Repeat(string sprite, int n)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++) sb.Append(Icon(sprite));
            return sb.ToString();
        }

        const float Size = 26f, Gap = 3f;
        static readonly Dictionary<string, Sprite> cache = new();

        static Sprite Get(string name)
        {
            if (Aliases.TryGetValue(name, out var real)) name = real;
            if (cache.TryGetValue(name, out var s)) return s;
            return cache[name] = Resources.Load<Sprite>("Sprites/" + name);
        }

        enum Kind { Text, Icon, Tint }

        /// The words split into text, icons and colour marks, in order. An unknown [name] is dropped.
        static IEnumerable<(Kind kind, string text, Sprite icon, Color? tint)> Parts(string words)
        {
            if (string.IsNullOrEmpty(words)) yield break;
            int i = 0;
            while (i < words.Length)
            {
                int open = words.IndexOf('[', i);
                int close = open >= 0 ? words.IndexOf(']', open + 1) : -1;
                if (open < 0 || close < 0) { yield return (Kind.Text, words.Substring(i), null, null); yield break; }
                if (open > i) yield return (Kind.Text, words.Substring(i, open - i), null, null);
                string inside = words.Substring(open + 1, close - open - 1);
                if (inside.StartsWith("#"))
                {
                    if (inside.Length == 1) yield return (Kind.Tint, null, null, null);
                    else if (ColorUtility.TryParseHtmlString(inside, out var c)) yield return (Kind.Tint, null, null, c);
                }
                else
                {
                    var icon = Get(inside);
                    if (icon) yield return (Kind.Icon, inside, icon, null);
                }
                i = close + 1;
            }
        }

        /// One line high, but a tiny pixel sprite (the 10-texel float) at 2 points a texel, as the plate itself is drawn.
        static float IconHeight(Sprite s) => Mathf.Min(Size, s.rect.height * 2f);
        static float IconWidth(Sprite s) => IconHeight(s) * s.rect.width / Mathf.Max(1f, s.rect.height);

        /// How wide the words draw at `size` (points of a 1280 × 720 screen).
        internal static float Width(string words, int size)
        {
            float w = 0f;
            bool first = true;
            foreach (var (kind, text, icon, _) in Parts(words))
            {
                if (kind == Kind.Tint) continue;
                if (!first) w += Gap;
                first = false;
                w += kind == Kind.Icon ? IconWidth(icon) : StonePlate.Width(text, size);
            }
            return w;
        }

        /// Draws the words from the left of `to`, icons centred on its middle.
        internal static void Draw(Rect to, string words, int size, Color plain)
        {
            float x = to.x;
            Color? tint = null;
            bool coinRed = Time.unscaledTime < CoinDeniedUntil && Mathf.Repeat(Time.unscaledTime * 6f, 1f) < .6f;
            foreach (var (kind, text, icon, c) in Parts(words))
            {
                if (kind == Kind.Tint) { tint = c; continue; }
                float w = kind == Kind.Icon ? IconWidth(icon) : StonePlate.Width(text, size);
                if (kind == Kind.Icon)
                {
                    float h = IconHeight(icon);
                    bool red = coinRed && (text == "coin" || text == CoinSprite);
                    StonePlate.Icon(icon, new Rect(x, to.center.y - h / 2f, w, h), red ? new Color(1f, .35f, .3f) : tint ?? Color.white);
                }
                else StonePlate.Words(new Rect(x, to.y, w + 4f, to.height), text, size, tint ?? plain);
                x += w + Gap;
            }
        }

        /// For checks and logs: icons stay as [name], colour marks go.
        internal static string Plain(string words)
        {
            if (string.IsNullOrEmpty(words)) return words;
            return System.Text.RegularExpressions.Regex.Replace(words, @"\[#[0-9A-Fa-f]{0,8}\]", "");
        }

        /// The words without icons or colours (the plain box when the plate art is missing).
        internal static string Bare(string words)
        {
            var sb = new StringBuilder();
            foreach (var (kind, text, _, _) in Parts(words)) if (kind == Kind.Text) sb.Append(text);
            return sb.ToString();
        }
    }
}
