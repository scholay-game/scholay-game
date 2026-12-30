using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 小石牌（主创 12-20）: every small plate drawn over the room in IMGUI — the E prompt, the rescue mark, a room's line, what
    /// someone says — as one set: the stone (selui-prompt), the key's amber cell (selui-prompt-key) and its own letter.
    /// Positions are points of a 1280 × 720 screen; the words are drawn at the display's own size, so they stay sharp.
    internal static class StonePlate
    {
        internal const float Height = 38f, KeyHeight = 26f, Edge = 10f;
        const float PointsPerTexel = Height / 80f;   // selui-prompt is 80 high
        internal static readonly Color Ink = new Color32(240, 223, 184, 255);
        static readonly Color Outline = new Color32(20, 16, 13, 255), Grey = new Color(.5f, .5f, .5f, .8f);
        static readonly Dictionary<string, Sprite> cache = new();
        static readonly Dictionary<(int, TextAnchor, bool), GUIStyle> styles = new();

        internal static Sprite Get(string name)
        {
            if (cache.TryGetValue(name, out var s) && s) return s;
            return cache[name] = Resources.Load<Sprite>("Sprites/" + name);
        }

        /// IMGUI writes what it is given as linear light (see UiSkin), so a picture handed over as it is comes out washed pale.
        /// Colours and words go through `.linear`; a picture is encoded once more on its way, so it goes through it twice
        /// (the blit reads it linear, then each pixel). Half floats, so the dark stone keeps its steps.
        static Texture Linear(Texture source)
        {
            if (linear.TryGetValue(source, out var t) && t) return t;
            var to = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var was = RenderTexture.active;
            Graphics.Blit(source, to);
            RenderTexture.active = to;
            var made = new Texture2D(source.width, source.height, TextureFormat.RGBAHalf, true, true) { name = source.name + " (linear)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            made.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            var px = made.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = px[i].linear;
            made.SetPixels(px);
            made.Apply(true, true);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(to);
            linear[source] = made;
            return made;
        }
        static readonly Dictionary<Texture, Texture> linear = new();

        internal static bool Ready => Get("selui-prompt");

        /// Points to the display's pixels. Zero: nothing to draw on.
        internal static float Scale => Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        internal static float ScreenWidth => Screen.width / Scale;
        internal static float ScreenHeight => Screen.height / Scale;

        static Rect Px(Rect r)
        {
            float k = Scale;
            return Rect.MinMaxRect(Mathf.Round(r.xMin * k), Mathf.Round(r.yMin * k), Mathf.Round(r.xMax * k), Mathf.Round(r.yMax * k));
        }

        /// A plate of `size` with its bottom middle at `foot` (a Unity screen point), kept inside the screen.
        internal static Rect Over(Vector3 foot, Vector2 size)
        {
            float k = Scale;
            return new Rect(Mathf.Clamp(foot.x / k - size.x / 2f, 8f, ScreenWidth - size.x - 8f),
                Mathf.Clamp((Screen.height - foot.y) / k - size.y, 8f, ScreenHeight - size.y - 8f), size.x, size.y);
        }

        internal static void Plate(Rect r, float alpha = 1f) => Sliced(Get("selui-prompt"), r, PointsPerTexel, new Color(1f, 1f, 1f, alpha));

        internal static float KeyWidth(string letter) => letter.Length > 1 ? 40f : 27f;

        /// The key's cell with its letter, from its top left; `live` false: it does nothing now, grey.
        internal static void Key(float x, float y, string letter, bool live = true)
        {
            var r = new Rect(x, y, KeyWidth(letter), KeyHeight);
            Sliced(Get("selui-prompt-key"), r, .5f, live ? Color.white : Grey);
            Words(r, letter, letter.Length > 1 ? 15 : 18, live ? Ink : new Color(.62f, .58f, .5f, .9f), TextAnchor.MiddleCenter, bold: true);
        }

        internal static void Icon(Sprite s, Rect r, Color tint)
        {
            if (!s) return;
            var t = Linear(s.texture); var tr = s.textureRect;
            float k = Mathf.Min(r.width / s.rect.width, r.height / s.rect.height);
            var at = new Rect(r.center.x - s.rect.width * k / 2f, r.center.y - s.rect.height * k / 2f, s.rect.width * k, s.rect.height * k);
            var was = GUI.color; GUI.color = tint.linear;
            GUI.DrawTextureWithTexCoords(Px(at), t, new Rect(tr.x / t.width, tr.y / t.height, tr.width / t.width, tr.height / t.height));
            GUI.color = was;
        }

        /// The style for `size` points at this display.
        internal static GUIStyle Style(int size, TextAnchor anchor = TextAnchor.MiddleLeft, bool wrap = false)
        {
            if (!styles.TryGetValue((size, anchor, wrap), out var s))
                styles[(size, anchor, wrap)] = s = new GUIStyle { alignment = anchor, wordWrap = wrap, richText = false, clipping = TextClipping.Overflow };
            s.font = UiSkin.Font;
            s.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * Scale));
            return s;
        }

        internal static float Width(string words, int size) => string.IsNullOrEmpty(words) ? 0f : Style(size).CalcSize(new GUIContent(words)).x / Scale;

        internal static void Words(Rect r, string words, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false, bool wrap = false)
        {
            if (string.IsNullOrEmpty(words)) return;
            var style = Style(size, anchor, wrap);
            var at = Px(r);
            var text = new GUIContent(words);
            float d = Mathf.Max(1f, Mathf.Round(Scale));
            var dark = Outline; dark.a = color.a;
            style.normal.textColor = dark.linear;
            foreach (var o in Around) GUI.Label(new Rect(at.x + o.x * d, at.y + o.y * d, at.width, at.height), text, style);
            style.normal.textColor = color.linear;
            GUI.Label(at, text, style);
            if (bold) GUI.Label(new Rect(at.x + .6f * Scale, at.y, at.width, at.height), text, style);
        }
        static readonly Vector2[] Around = { new(-1, 0), new(1, 0), new(0, -1), new(0, 1), new(1, 1) };

        /// What someone says, on a plate over `foot`, wrapped at `width`.
        internal static void Say(Vector3 foot, string words, float width, int size = 17)
        {
            if (string.IsNullOrEmpty(words) || Scale <= 0f || foot.z <= 0f) return;
            var was = GUI.matrix; GUI.matrix = Matrix4x4.identity;
            float all = Width(words, size), room = width - 2f * Pad;
            int lines = Mathf.CeilToInt(all / room);   // lines of one length, no lone character on the last
            float w = lines <= 1 ? all + 2f * Pad : Mathf.Min(width, all / lines + 1.2f * size + 2f * Pad);
            float h = Style(size, TextAnchor.MiddleCenter, true).CalcHeight(new GUIContent(words), (w - 2f * Pad + 1f) * Scale) / Scale + 2f * Edge;
            var r = Over(foot, new Vector2(w, Mathf.Max(Height, h)));
            if (prompt is { } p && Time.frameCount - promptFrame <= 1 && r.Overlaps(p))
                r.y = Mathf.Max(8f, p.y - r.height - 4f);   // a bubble never hides behind the prompt plate: it steps up over it
            Plate(r);
            Words(new Rect(r.x + Pad - 1f, r.y, r.width - 2f * Pad + 2f, r.height), words, size, Ink, TextAnchor.MiddleCenter, wrap: true);
            GUI.matrix = was;
        }
        const float Pad = 16f;

        static Rect? prompt;
        static int promptFrame;
        /// The E prompt's plate (NpcConversation, GearPlate) as drawn this frame: words floating near it (Say) keep clear of it.
        internal static void Prompt(Rect r) { prompt = r; promptFrame = Time.frameCount; }

        /// Nine-slice: `points` is how large a texel is drawn.
        internal static void Sliced(Sprite s, Rect to, float points, Color tint)
        {
            if (!s) return;
            var b = s.border;   // left, bottom, right, top
            var t = Linear(s.texture); var tr = s.textureRect;
            float W = s.rect.width, H = s.rect.height;
            points = Mathf.Min(points, to.width / (b.x + b.z), to.height / (b.y + b.w));
            float[] sx = { 0, b.x, W - b.z, W }, sy = { 0, b.y, H - b.w, H };
            float[] dx = { to.xMin, to.xMin + b.x * points, to.xMax - b.z * points, to.xMax };
            float[] dy = { to.yMax, to.yMax - b.y * points, to.yMin + b.w * points, to.yMin };
            var was = GUI.color; GUI.color = tint.linear;
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    var part = Px(Rect.MinMaxRect(dx[i], dy[j + 1], dx[i + 1], dy[j]));
                    if (part.width <= 0 || part.height <= 0) continue;
                    GUI.DrawTextureWithTexCoords(part, t, new Rect((tr.x + sx[i]) / t.width, (tr.y + sy[j]) / t.height, (sx[i + 1] - sx[i]) / t.width, (sy[j + 1] - sy[j]) / t.height));
                }
            GUI.color = was;
        }
    }
}
