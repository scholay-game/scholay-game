using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // Shared look for the uGUI screens: rounded frames with a warm rim, a soft top sheen and a drop shadow,
    // pill-shaped meters, and the CJK system font. All sprites are drawn at startup, so no art files are needed.
    internal static class UiSkin
    {
        internal enum Look { Panel, Slot, Tab, Paper, Track, Meter, Chip, Strip }

        internal static readonly Color
            PanelFill = new Color32(16, 17, 15, 238),
            SlotFill = new Color32(26, 27, 23, 246),
            RimGold = new Color32(214, 168, 52, 255),
            RimSoft = new Color32(150, 132, 92, 255),
            RimPaper = new Color32(150, 112, 64, 255),
            TrackFill = new Color32(10, 10, 9, 240),
            Ink = new Color32(238, 230, 208, 255),
            InkDim = new Color32(172, 166, 146, 255),
            Accent = new Color32(236, 184, 40, 255);

        // Rasta: the game's colours (also SkillIconArt.Colors), on near-black
        internal static readonly Color RastaGreen = new Color32(22, 122, 56, 255), RastaYellow = new Color32(236, 184, 40, 255),
            RastaRed = new Color32(178, 30, 38, 255);

        static Sprite round, roundRim, pill, pillRim, sheen, pillSheen, chip;

        static Font uiFont;
        internal static Font Font => UiFont;

        // uGUI Text: the legacy font path walks the whole list, so PingFang on macOS and YaHei on Windows.
        // The game's typeface: LXGW WenKai Medium (霞鹜文楷, SIL OFL 1.1, Resources/Fonts, shipped unmodified with its licence).
        // Everything below falls back to the system fonts if the file is missing.
        static Font gameFont; static bool gameFontLoaded;
        internal static Font GameFont
        {
            get
            {
                if (!gameFontLoaded) { gameFont = Resources.Load<Font>("Fonts/LXGWWenKai-Medium"); gameFontLoaded = true; }
                return gameFont;
            }
        }

        internal static Font UiFont => uiFont ? uiFont : (uiFont = GameFont ? GameFont : Font.CreateDynamicFontFromOSFont(new[] {
            "PingFang SC", "Microsoft YaHei UI", "Microsoft YaHei", "Hiragino Sans GB", "Noto Sans CJK SC", "Arial Unicode MS", "Arial" }, 20));

        // IMGUI (OnGUI) text: Unity 6 draws it through TextCore, which resolves a dynamic font by its first
        // family name only and cannot open the macOS PingFang / Hiragino collections. A list starting with
        // a Windows font therefore drew every OnGUI label blank on macOS. Use one readable family per platform.
        internal static Font SystemFont(int size)
        {
            if (GameFont) return GameFont;  // an imported font asset carries its own data, so IMGUI can draw it on every platform
            var installed = new System.Collections.Generic.HashSet<string>(Font.GetOSInstalledFontNames());
            string[] families = Application.platform is RuntimePlatform.OSXPlayer or RuntimePlatform.OSXEditor
                ? new[] { "Arial Unicode MS", "Arial" }
                : new[] { "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "Noto Sans CJK SC", "Arial" };
            foreach (var family in families)
                if (installed.Contains(family)) return Font.CreateDynamicFontFromOSFont(family, size);
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // Rounded rectangle, filled or as a ring, as a 9-slice sprite.
        static Sprite Rounded(int size, float radius, float ring, int border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Distance(x + .5f, y + .5f, size, size, radius);
                float a = Cover(d);
                if (ring > 0f) a -= Cover(d + ring);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
        }

        // White at the top fading out by the middle, clipped to the rounded corners: a glassy highlight.
        static Sprite Sheen(int size, float radius, int border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float inside = Cover(Distance(x + .5f, y + .5f, size, size, radius) + 1.5f);
                float t = (y + .5f) / size;               // 0 bottom, 1 top
                float a = inside * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.42f, 1f, t)) * .55f;
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
        }

        static float Distance(float x, float y, float w, float h, float r)
        {
            float qx = Mathf.Abs(x - w * .5f) - (w * .5f - r), qy = Mathf.Abs(y - h * .5f) - (h * .5f - r);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static float Cover(float d) => Mathf.Clamp01(.5f - d);

        static void Ensure()
        {
            if (round) return;
            round = Rounded(48, 12f, 0f, 16);
            roundRim = Rounded(48, 12f, 2.2f, 16);
            pill = Rounded(32, 8f, 0f, 11);
            pillRim = Rounded(32, 8f, 1.6f, 11);
            sheen = Sheen(48, 12f, 16);
            pillSheen = Sheen(32, 8f, 11);
            chip = Rounded(24, 6f, 0f, 8);
        }

        internal static Sprite Fill { get { Ensure(); return round; } }

        // Alpha ramps for scrims over background art: opaque at the named edge, clear by the far side (smoothstep),
        // stretched over the whole rect. Flat is plain white (a uniform dim).
        internal enum Fade { Flat, FromLeft, Center, FromBottom, FromTop }
        static readonly System.Collections.Generic.Dictionary<Fade, Sprite> fades = new();

        internal static Sprite FadeSprite(Fade fade)
        {
            if (fades.TryGetValue(fade, out var s) && s) return s;  // Unity's null check: see FrameSprite
            const int n = 256;
            bool horizontal = fade is Fade.FromLeft or Fade.Center;
            var tex = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                float t = (i + .5f) / n;  // 0 at left / bottom
                float a = fade switch
                {
                    Fade.FromLeft => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.25f, .62f, t)),  // solid under the panel, gone past the middle
                    Fade.Center => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, .46f, Mathf.Abs(t - .5f))),  // a dark band behind a centred panel
                    Fade.FromBottom => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .4f, t)),
                    Fade.FromTop => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.75f, 1f, t)),
                    _ => 1f
                };
                px[i] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            return fades[fade] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100);
        }

        // Drawn frames (scripts/ui_kit.py -> Resources/Sprites/uikit-*.png): hollow metal-and-brass borders laid over the
        // tintable fill, so recolouring a slot for hover / selection still works. Borders in source pixels, from ui_kit.py;
        // the multiplier sets how thick the frame reads on the 1920x1080 canvas. A missing file falls back to the drawn rim.
        static readonly System.Collections.Generic.Dictionary<string, (Vector4 border, float scale)> FrameArt = new()
        {
            { "uikit-panel", (new Vector4(29, 29, 30, 30), 1.3f) },
            { "uikit-slot", (new Vector4(16, 16, 16, 16), 1.6f) },
            { "uikit-slot-on", (new Vector4(16, 16, 17, 16), 1.6f) },
            { "uikit-button", (new Vector4(24, 16, 24, 14), 1.6f) },
            { "uikit-tab", (new Vector4(20, 20, 21, 20), 1.8f) },
            { "uikit-bar", (new Vector4(19, 12, 19, 12), 2f) },
            { "uikit-paper", (new Vector4(24, 24, 24, 24), 1f) },
        };
        static readonly System.Collections.Generic.Dictionary<string, Sprite> frames = new();

        // Play mode starts without a domain reload (EditorSettings), so these caches outlive the editor play session whose
        // sprites they hold, and leaving play mode destroys those sprites. A destroyed sprite still passes `is { }` and `??=`
        // (they skip Unity's null check), and an Image drawing one shows a solid white block: test the cached sprite itself,
        // and hand out a real null when the art is missing.
        internal static Sprite FrameSprite(string name)
        {
            if (frames.TryGetValue(name, out var s) && s) return s;
            var src = Resources.Load<Sprite>("Sprites/" + name);
            s = src && FrameArt.TryGetValue(name, out var art)
                ? Sprite.Create(src.texture, src.rect, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, art.border)
                : null;
            return frames[name] = s;
        }

        static string FrameFor(Look look) => look switch
        {
            Look.Panel => "uikit-panel", Look.Slot => "uikit-slot", Look.Tab => "uikit-tab", Look.Track => "uikit-bar", _ => null
        };

        // Turns a plain rectangle into a skinned frame. Its colour keeps acting as the fill tint,
        // so code that recolours slots for hover / selection keeps working.
        internal static Image Apply(Image image, Look look, float corner = 1f)
        {
            Ensure();
            bool small = look is Look.Track or Look.Meter;
            image.sprite = look switch { Look.Chip => chip, Look.Track or Look.Meter => pill, _ => round };
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f / Mathf.Max(.2f, corner);
            if (look == Look.Strip) return image;
            if (look == Look.Paper && FrameSprite("uikit-paper") is { } paper)
            {
                image.sprite = paper;
                image.pixelsPerUnitMultiplier = FrameArt["uikit-paper"].scale;
                var paperShadow = Drop(image.gameObject);
                paperShadow.effectColor = new Color(0, 0, 0, .45f);
                paperShadow.effectDistance = new Vector2(0, -5);
                return image;
            }
            var frameName = FrameFor(look);
            if (frameName != null && FrameSprite(frameName) is { } frame)
            {
                Layer(image, "边框", frame, Color.white, 1f / FrameArt[frameName].scale, 0);
                if (look is Look.Panel or Look.Slot or Look.Tab)
                {
                    var frameShadow = Drop(image.gameObject);
                    frameShadow.effectColor = new Color(0, 0, 0, look == Look.Slot ? .35f : .45f);
                    frameShadow.effectDistance = new Vector2(0, look == Look.Slot ? -3 : -5);
                }
                return image;
            }
            int layers = 0;
            if (look is Look.Panel or Look.Slot or Look.Tab or Look.Paper or Look.Meter)
                Layer(image, "光泽", small ? pillSheen : sheen, new Color(1, 1, 1, look == Look.Paper ? .35f : look == Look.Meter ? .55f : .16f), corner, layers++);
            if (look != Look.Meter && look != Look.Chip)
            {
                Color rim = look switch
                {
                    Look.Panel or Look.Tab => RimGold,
                    Look.Paper => RimPaper,
                    Look.Track => new Color32(0, 0, 0, 150),
                    _ => RimSoft
                };
                Layer(image, "描边", small ? pillRim : roundRim, rim, corner, layers++);
            }
            if (look is Look.Panel or Look.Paper or Look.Tab || look == Look.Slot)
            {
                var shadow = Drop(image.gameObject);
                shadow.effectColor = new Color(0, 0, 0, look == Look.Slot ? .35f : .45f);
                shadow.effectDistance = new Vector2(0, look == Look.Slot ? -3 : -5);
            }
            return image;
        }

        // Overlays sit right above the fill, under the frame's own icon and text.
        static void Layer(Image owner, string name, Sprite sprite, Color color, float corner, int index)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(owner.transform, false);
            go.transform.SetSiblingIndex(index);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.sprite = sprite; img.type = Image.Type.Sliced; img.color = color; img.raycastTarget = false;
            img.pixelsPerUnitMultiplier = 1f / Mathf.Max(.2f, corner);
        }

        static GUIStyle guiBox, guiButton;
        static Texture2D guiFill, guiHover, guiPress;

        // IMGUI frames: the same rounded panel with a gold rim, colours baked in (IMGUI writes linear values).
        static Texture2D GuiTexture(Color fill, Color rim)
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Distance(x + .5f, y + .5f, size, size, 7f);
                float body = Cover(d), edge = body - Cover(d + 1.6f);
                var c = Color.Lerp(fill, rim, Mathf.Clamp01(edge / Mathf.Max(body, .001f)));
                c.a *= body;
                px[y * size + x] = c.linear;
            }
            tex.SetPixels(px); tex.Apply(false, true);
            return tex;
        }

        // A kept style still points at the textures and font it was built with; once one is destroyed (leaving play mode,
        // see FrameSprite), build it again. The fallback textures are made together, so the normal state stands for all.
        static bool Alive(GUIStyle style) => style != null && style.normal.background && style.font;

        internal static GUIStyle GuiBox
        {
            get
            {
                if (Alive(guiBox)) return guiBox;
                if (!guiFill) guiFill = GuiTexture(PanelFill, RimGold);
                var art = Resources.Load<Texture2D>("Sprites/uikit-gui-box");  // baked by scripts/ui_kit.py
                guiBox = new GUIStyle(GUI.skin.box) { border = art ? new RectOffset(12, 12, 11, 11) : new RectOffset(9, 9, 9, 9),
                    padding = art ? new RectOffset(14, 14, 8, 8) : new RectOffset(10, 10, 6, 6),
                    font = LanWorld.HudFont, alignment = TextAnchor.UpperLeft, wordWrap = true };
                guiBox.normal.background = art ? art : guiFill; guiBox.normal.textColor = Ink;
                return guiBox;
            }
        }

        internal static GUIStyle GuiButton
        {
            get
            {
                if (Alive(guiButton)) return guiButton;
                if (!guiFill) guiFill = GuiTexture(PanelFill, RimGold);
                if (!guiHover) guiHover = GuiTexture(new Color32(46, 86, 72, 240), Accent);
                if (!guiPress) guiPress = GuiTexture(new Color32(120, 92, 46, 245), Accent);
                var art = Resources.Load<Texture2D>("Sprites/uikit-gui-button");  // baked by scripts/ui_kit.py
                var artHover = Resources.Load<Texture2D>("Sprites/uikit-gui-button-hover");
                var artPress = Resources.Load<Texture2D>("Sprites/uikit-gui-button-press");
                bool drawn = art && artHover && artPress;
                guiButton = new GUIStyle(GUI.skin.button) { border = drawn ? new RectOffset(14, 14, 8, 9) : new RectOffset(9, 9, 9, 9),
                    padding = drawn ? new RectOffset(14, 14, 3, 3) : new RectOffset(8, 8, 3, 3),
                    font = LanWorld.HudFont, fontSize = 14, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
                guiButton.normal.background = drawn ? art : guiFill; guiButton.hover.background = drawn ? artHover : guiHover;
                guiButton.active.background = drawn ? artPress : guiPress; guiButton.focused.background = drawn ? art : guiFill;
                guiButton.normal.textColor = guiButton.focused.textColor = Ink;
                guiButton.hover.textColor = guiButton.active.textColor = Accent;
                return guiButton;
            }
        }

        // Outline derives from Shadow, so look for a plain Shadow only.
        static Shadow Drop(GameObject go)
        {
            foreach (var s in go.GetComponents<Shadow>()) if (s.GetType() == typeof(Shadow)) return s;
            return go.AddComponent<Shadow>();
        }

        internal static void NoDrop(Text text)
        {
            foreach (var s in text.GetComponents<Shadow>()) if (s.GetType() == typeof(Shadow)) Object.Destroy(s);
        }

        // Soft dark drop under a label so it reads on busy backgrounds without the heavy outline look.
        internal static Text Soft(Text text, float distance = 1.6f, float alpha = .7f)
        {
            text.font = Font;
            var s = Drop(text.gameObject);
            s.effectColor = new Color(0, 0, 0, alpha);
            s.effectDistance = new Vector2(distance, -distance);
            return text;
        }
    }
}
