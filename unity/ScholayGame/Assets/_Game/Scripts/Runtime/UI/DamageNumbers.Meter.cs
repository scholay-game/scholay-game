using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // The bar over a hero's head (0.2.0 M3 step 4): a row of painted lamps and, above it, the 搓招 just made as
    // glyphs. No text at all: MeterReading says how many lamps, how far they are lit and in which colour. The art is
    // generated (Resources/Sprites/meter-*.png, cut from grok sheets kept in outputs/overhead-meter-2026-12-06/).
    // 主创 12-06 found the first cut hard to read: the lamps got a thin rim, sit on a dark soft plate so they stand off
    // any floor, and a lit lamp glows in its colour (meter-glow: Kenney circle_05, CC0). On a second look the 20 px row
    // was too thick and too loud: the lamps are 10 px now, well under the 搓招 cells, their plate and glow half as deep
    // over and under them, and the whole bar, lamps and 搓招 alike, is drawn see-through at 75% so it does not pull the
    // eye from the fight (主创 12-06: half see-through was too faint).
    // The 搓招 glyphs are lamps too (主创: hollow, like the lamps): an iron outline in the shape of the arrow with
    // gold light inside, glowing like a lit lamp, and the button as the gamepad's A B C D.
    public partial class DamageNumbers
    {
        const float LampHeight = 10f, LampGap = 3f, GlyphCell = 28f, GlyphGap = 3f, GlyphLift = 18f;
        const float LampArtScale = 4f;   // the 26 px lamp PNGs at a quarter: a 2 px rim round a 6 px light
        const float PlatePad = 12f, GlowPad = 7f, GlowAlpha = .5f;
        const float LampPlatePad = 6f, LampGlowPad = 3.5f;   // over and under the lamps: half the 搓招's, as the row is
        const float MeterAlpha = .75f;   // the whole bar: the lamps and the 搓招 with their plates and glows
        const float MeterLift = 6f;   // the row's middle line over the anchor, clear of hats (it was halved round it)
        static readonly Color PlateColor = new(0f, 0f, 0f, .6f);
        static readonly Vector4 LampBorder = new(9, 8, 9, 8);   // left, bottom, right, top: the rim and its rivets
        static readonly Vector4 SoftBorder = new(30, 30, 30, 30);   // meter-glow is 64 px: round ends, a stretched middle
        static readonly string[] LampArt =
            { "meter-lamp-off", "meter-lamp-green", "meter-lamp-gold", "meter-lamp-red", "meter-lamp-orange", "meter-lamp-cyan" };
        static readonly Color[] LampGlow =
        {
            Color.clear, new(.35f, 1f, .3f), new(1f, .82f, .25f), new(1f, .25f, .2f), new(1f, .55f, .15f), new(.3f, .88f, 1f),
        };
        // Play mode starts without a domain reload, so a cached sprite can outlive its texture: test it before use.
        static readonly Dictionary<string, Sprite> meterArt = new();

        sealed class Meter
        {
            public RectTransform root, lampRow, glyphRow;
            public CanvasGroup fade;   // on the root: everything in the bar see-through together
            public Image plate, glyphPlate;
            public readonly RectTransform[] slot = new RectTransform[MeterReading.MaxLamps];
            public readonly RectTransform[] window = new RectTransform[MeterReading.MaxLamps];
            public readonly Image[] off = new Image[MeterReading.MaxLamps], on = new Image[MeterReading.MaxLamps];
            public readonly Image[] glow = new Image[MeterReading.MaxLamps];
            public readonly List<Image> glyphs = new(), glyphGlows = new();
            public RectTransform glyphGlowRow;
            public int lamps = -1;
            public string command;
        }

        readonly Meter[] meters = new Meter[5]; // Solo plus the four independent LAN seats.
        readonly Vector3[] anchors = new Vector3[5];   // where each was last drawn, in the world (for tests)

        /// Whether a bar of lamps shows over anyone's head (a cast winding up, a charge, a supply...).
        public static bool CastBarVisible
        {
            get
            {
                if (inst)
                    foreach (var m in inst.meters)
                        if (m != null && m.root.gameObject.activeInHierarchy && m.lamps > 0) return true;
                return false;
            }
        }

        /// For tests and screenshots: the lamps over the seat's head as the player sees them (null when hidden).
        internal static MeterLamp[] LampsShown(int seat)
        {
            if (!inst || seat < -1 || seat > 3 || inst.meters[seat + 1] is not { } m || !m.root.gameObject.activeSelf || m.lamps <= 0)
                return null;
            var shown = new MeterLamp[m.lamps];
            for (int i = 0; i < m.lamps; i++)
                shown[i] = m.window[i].sizeDelta.x <= .5f ? MeterLamp.Off : (MeterLamp)System.Array.IndexOf(LampArt, m.on[i].sprite ? m.on[i].sprite.name : "");
            return shown;
        }

        /// For tests: the 搓招 glyphs showing over the seat's head ("62B", see PlayerController.CommandMotion; null when
        /// none show), and whether anything in that bar is a text component.
        internal static string GlyphsShown(int seat, out bool text)
        {
            text = false;
            if (!inst || seat < -1 || seat > 3 || inst.meters[seat + 1] is not { } m) return null;
            text = m.root.GetComponentsInChildren<Text>(true).Length > 0;
            if (!m.root.gameObject.activeSelf) return null;
            foreach (var g in m.glyphs)
                if (g.gameObject.activeSelf) return m.command;
            return null;
        }

        /// For tests: each 搓招 glyph showing over the seat's head, as its cell, its x and the way it points (degrees
        /// anticlockwise from right).
        internal static (Vector2 size, float x, float points)[] GlyphCells(int seat)
        {
            var cells = new List<(Vector2, float, float)>();
            if (inst && seat >= -1 && seat <= 3 && inst.meters[seat + 1] is { } m)
                foreach (var g in m.glyphs)
                {
                    if (!g.gameObject.activeSelf) continue;
                    var rt = g.rectTransform;
                    var tip = rt.localRotation * Vector3.Scale(rt.localScale, Vector3.right);
                    cells.Add((rt.sizeDelta, rt.anchoredPosition.x, Mathf.Repeat(Mathf.Atan2(tip.y, tip.x) * Mathf.Rad2Deg, 360f)));
                }
            return cells.ToArray();
        }

        /// For tests: how tall a lamp and a 搓招 cell over the seat's head are drawn, and how opaque each is drawn (the
        /// CanvasGroups over it multiplied; zeros for what does not show).
        internal static (float lamp, float glyph, float lampAlpha, float glyphAlpha) MeterLook(int seat)
        {
            if (!inst || seat < -1 || seat > 3 || inst.meters[seat + 1] is not { } m || !m.root.gameObject.activeSelf) return default;
            float lamp = 0f, glyph = 0f, lampAlpha = 0f, glyphAlpha = 0f;
            if (m.lamps > 0) { lamp = m.slot[0].rect.height; lampAlpha = GroupAlpha(m.slot[0], m.root); }
            foreach (var g in m.glyphs)
                if (g.gameObject.activeSelf) { glyph = g.rectTransform.rect.height; glyphAlpha = GroupAlpha(g.transform, m.root); break; }
            return (lamp, glyph, lampAlpha, glyphAlpha);
        }

        static float GroupAlpha(Transform t, Transform root)
        {
            float alpha = 1f;
            for (; t && t != root.parent; t = t.parent)
                if (t.TryGetComponent(out CanvasGroup group)) alpha *= group.alpha;
            return alpha;
        }

        /// For tests: the world point the bar over the seat's head stands on (null while it is hidden).
        internal static Vector3? MeterAnchorShown(int seat) =>
            inst && seat >= -1 && seat <= 3 && inst.meters[seat + 1] is { } m && m.root.gameObject.activeSelf ? inst.anchors[seat + 1] : null;

        internal static void HideActionMeter(int seat)
        {
            if (!inst || seat < -1 || seat > 3) return;
            var meter = inst.meters[seat + 1];
            if (meter != null && meter.root.gameObject.activeSelf) meter.root.gameObject.SetActive(false);
        }

        internal static void ActionMeter(int seat, Vector3 world, in MeterReading reading)
        {
            if (!inst || !inst.canvas || seat < -1 || seat > 3) return;
            if (!reading.Shown || LanMenu.BlocksInput || LanWorld.StoryVisible) { HideActionMeter(seat); return; }
            var canvas = inst.canvas;
            var cam = canvas.worldCamera ? canvas.worldCamera : Camera.main;
            if (!cam) return;
            var screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0f) { HideActionMeter(seat); return; }
            var m = inst.meters[seat + 1] ??= inst.BuildMeter(seat);
            inst.anchors[seat + 1] = world;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)inst.transform, screen,
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam, out var point);
            m.root.anchoredPosition = point + new Vector2(0f, MeterLift);
            m.root.gameObject.SetActive(true);
            int lamps = Mathf.Clamp(reading.lamps, 0, MeterReading.MaxLamps);
            if (lamps != m.lamps) LayOutLamps(m, lamps);
            if (reading.command != m.command) LayOutGlyphs(m, reading.command);
            m.glyphRow.anchoredPosition = new Vector2(0f, lamps > 0 ? LampHeight / 2f + GlyphLift : 0f);
            float width = LampWidth(lamps);
            float alpha = reading.warning && Mathf.Repeat(Time.time, .4f) >= .24f ? .3f : 1f;
            for (int i = 0; i < lamps; i++)
            {
                var lamp = reading.LampAt(i, out float part);
                m.window[i].sizeDelta = new Vector2(width * part, LampHeight);
                m.glow[i].enabled = part > 0f;
                if (part <= 0f) continue;
                m.on[i].sprite = Art(LampArt[(int)lamp], LampBorder);
                m.on[i].color = new Color(1f, 1f, 1f, alpha);
                // the glow follows the lit part of the lamp, so a filling lamp's light grows with it
                var glow = LampGlow[(int)lamp];
                glow.a = GlowAlpha * alpha;
                m.glow[i].color = glow;
                m.glow[i].rectTransform.sizeDelta = new Vector2(width * part + 2f * GlowPad, LampHeight + 2f * LampGlowPad);
            }
        }

        static float LampWidth(int lamps) => lamps switch { <= 1 => 120f, 2 => 56f, 3 => 40f, 4 => 31f, 5 => 26f, 6 => 22f, 7 => 19f, _ => 17f };

        // border zero: the sprite as imported; otherwise a copy sliced along that border (left, bottom, right, top)
        static Sprite Art(string name, Vector4 border)
        {
            if (meterArt.TryGetValue(name, out var s) && s) return s;
            var src = Resources.Load<Sprite>("Sprites/" + name);
            bool sliced = border != Vector4.zero;
            s = !src ? null : !sliced ? src
                : Sprite.Create(src.texture, src.rect, new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, border);
            if (s && sliced) s.name = name;
            return meterArt[name] = s;
        }

        // A soft dark plate or a glow: meter-glow sliced so both ends stay round over the given height.
        static Image Soft(string name, Transform parent, Color color)
        {
            var image = Rect(name, parent, 1f, 1f).gameObject.AddComponent<Image>();
            image.sprite = Art("meter-glow", SoftBorder);
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static void SizeSoft(Image soft, float width, float height)
        {
            soft.rectTransform.sizeDelta = new Vector2(width, height);
            soft.pixelsPerUnitMultiplier = SoftBorder.y / (height / 2f);
        }

        static void LayOutLamps(Meter m, int lamps)
        {
            m.lamps = lamps;
            float width = LampWidth(lamps), row = lamps * width + (lamps - 1) * LampGap, x0 = -row / 2f;
            m.plate.gameObject.SetActive(lamps > 0);
            if (lamps > 0) SizeSoft(m.plate, row + 2f * PlatePad, LampHeight + 2f * LampPlatePad);
            for (int i = 0; i < MeterReading.MaxLamps; i++)
            {
                bool used = i < lamps;
                m.slot[i].gameObject.SetActive(used);
                m.glow[i].gameObject.SetActive(used);
                if (!used) continue;
                float left = x0 + i * (width + LampGap);
                m.slot[i].sizeDelta = new Vector2(width, LampHeight);
                m.slot[i].anchoredPosition = new Vector2(left + width / 2f, 0f);
                m.on[i].rectTransform.sizeDelta = new Vector2(width, LampHeight);
                SizeSoft(m.glow[i], width + 2f * GlowPad, LampHeight + 2f * LampGlowPad);
                m.glow[i].rectTransform.anchoredPosition = new Vector2(left - GlowPad, 0f);
            }
        }

        // The 搓招 as glyphs (PlayerController.CommandMotion): arrows in numpad notation (6 right, 9 up-right, 8 up ...),
        // < > a sprint, then the gamepad button, A for J, B for K, C for L (D is spare). Every glyph takes the same
        // square cell (主创: the arrows turn four ways now and maybe eight later, and must stay one size): the arrow art
        // is drawn small enough to turn to any angle inside its square, so the row keeps one pitch whatever was pressed.
        static void LayOutGlyphs(Meter m, string command)
        {
            m.command = command;
            foreach (var g in m.glyphs) g.gameObject.SetActive(false);
            foreach (var g in m.glyphGlows) g.gameObject.SetActive(false);
            m.glyphPlate.gameObject.SetActive(false);
            if (string.IsNullOrEmpty(command)) return;
            var gold = LampGlow[(int)MeterLamp.Gold];
            gold.a = GlowAlpha;
            int n = 0;
            foreach (char c in command)
            {
                if (GlyphArt(c, out float angle, out bool mirrored) is not { } art || Art(art, Vector4.zero) is not { } sprite) continue;
                if (n >= m.glyphs.Count)
                {
                    var glow = Soft("Glow", m.glyphGlowRow, gold);
                    SizeSoft(glow, GlyphCell + 2f * GlowPad, GlyphCell + 2f * GlowPad);
                    m.glyphGlows.Add(glow);
                    var image = Rect("Glyph", m.glyphRow, GlyphCell, GlyphCell).gameObject.AddComponent<Image>();
                    image.raycastTarget = false;
                    m.glyphs.Add(image);
                }
                var g = m.glyphs[n];
                g.sprite = sprite;
                g.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
                g.rectTransform.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
                g.gameObject.SetActive(true);
                m.glyphGlows[n].gameObject.SetActive(true);
                n++;
            }
            if (n == 0) return;
            float pitch = GlyphCell + GlyphGap, x = -(n - 1) * pitch / 2f;
            for (int i = 0; i < n; i++, x += pitch)
                m.glyphs[i].rectTransform.anchoredPosition = m.glyphGlows[i].rectTransform.anchoredPosition = new Vector2(x, 0f);
            m.glyphPlate.gameObject.SetActive(true);
            SizeSoft(m.glyphPlate, n * pitch - GlyphGap + 2f * PlatePad, GlyphCell + 2f * PlatePad);
        }

        // The art a glyph code draws and how it is turned. The arrow art points right; the ones pointing left are
        // mirrored first, so their light still falls from above.
        static string GlyphArt(char c, out float angle, out bool mirrored)
        {
            mirrored = c is '4' or '7' or '1' or '<';
            angle = c switch { '9' or '1' => 45f, '8' => 90f, '7' or '3' => -45f, '2' => -90f, _ => 0f };
            return c switch
            {
                '1' or '2' or '3' or '4' or '6' or '7' or '8' or '9' => "meter-arrow",
                '<' or '>' => "meter-dash",
                'A' or 'B' or 'C' or 'D' => "meter-button-" + char.ToLowerInvariant(c),
                _ => null,
            };
        }

        static RectTransform Rect(string name, Transform parent, float width, float height)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        Meter BuildMeter(int seat)
        {
            var m = new Meter();
            m.root = Rect(seat < 0 ? "ActionMeter-Solo" : $"ActionMeter-P{seat + 1}", transform, 1f, 1f);
            m.fade = m.root.gameObject.AddComponent<CanvasGroup>();
            m.fade.alpha = MeterAlpha;
            m.fade.interactable = m.fade.blocksRaycasts = false;
            // back to front: the dark plate, every lamp's glow, the lamps, then the 搓招 on its own plate
            m.plate = Soft("Plate", m.root, PlateColor);
            var glows = Rect("Glows", m.root, 1f, 1f);
            m.lampRow = Rect("Lamps", m.root, 1f, LampHeight);
            m.glyphRow = Rect("Command", m.root, 1f, 16f);
            m.glyphPlate = Soft("Plate", m.glyphRow, PlateColor);
            m.glyphPlate.gameObject.SetActive(false);
            m.glyphGlowRow = Rect("Glows", m.glyphRow, 1f, 1f);   // under the glyphs, which are added after it
            for (int i = 0; i < MeterReading.MaxLamps; i++)
            {
                var glow = m.glow[i] = Soft($"Glow{i + 1}", glows, Color.clear);
                glow.rectTransform.pivot = new Vector2(0f, .5f);
                glow.gameObject.SetActive(false);
                var slot = m.slot[i] = Rect($"Lamp{i + 1}", m.lampRow, 10f, LampHeight);
                var off = m.off[i] = Rect("Off", slot, 0f, 0f).gameObject.AddComponent<Image>();
                off.rectTransform.anchorMin = Vector2.zero; off.rectTransform.anchorMax = Vector2.one;
                off.sprite = Art(LampArt[0], LampBorder);
                off.type = Image.Type.Sliced;
                off.pixelsPerUnitMultiplier = LampArtScale;
                off.raycastTarget = false;
                // the lit lamp is the same size, shown through a window that opens from the left as it fills
                var window = m.window[i] = Rect("Lit", slot, 0f, LampHeight);
                window.anchorMin = window.anchorMax = window.pivot = new Vector2(0f, .5f);
                window.anchoredPosition = Vector2.zero;
                window.gameObject.AddComponent<RectMask2D>();
                var on = m.on[i] = Rect("Glow", window, 10f, LampHeight).gameObject.AddComponent<Image>();
                on.rectTransform.anchorMin = on.rectTransform.anchorMax = on.rectTransform.pivot = new Vector2(0f, .5f);
                on.rectTransform.anchoredPosition = Vector2.zero;
                on.type = Image.Type.Sliced;
                on.pixelsPerUnitMultiplier = LampArtScale;
                on.raycastTarget = false;
                slot.gameObject.SetActive(false);
            }
            return m;
        }
    }
}
