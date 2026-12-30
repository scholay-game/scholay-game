using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 符文石的共用零件（主创 12-20：边框改成哑光的凿石，赭石、琥珀、松青，石头选偏暗）。Pages that set `runePage` draw
    /// their panel, buttons, tabs, rows, sliders and switches from the selui-* kit, and show the focus as amber light in the groove.
    public sealed partial class LanMenu
    {
        bool runePage;    // the whole page is in the kit: the focus is the lit groove
        Image focusArt;   // the light on the focused control (null while the four strips mark it instead)

        // the three minerals set in the stone, for lines and lamps
        internal static readonly Color Ochre = new Color32(160, 74, 53, 255), Amber = new Color32(192, 145, 63, 255), Pine = new Color32(79, 132, 113, 255);
        static readonly Color StoneLine = new Color32(125, 106, 76, 255);   // a quiet line on the stone

        static bool RuneKit => GameSprites.Get("selui-panel");

        /// The kit's panel behind `panel`'s contents, reaching `outX` / `outY` past it. Call right after the panel is made.
        void RunePanelArt(float outX, float outY, float scale = 2f / 3f)
        {
            RuneBack(panel, outX, outY, scale);
            runeSkin = runePage = true;
        }

        RunePanel RuneBack(RectTransform host, float outX, float outY, float scale)
        {
            var t = Box(host, "石板", 0, 0, 1, 1);
            Stretch(t);
            t.offsetMin = new Vector2(-outX, -outY); t.offsetMax = new Vector2(outX, outY);
            var stone = t.gameObject.AddComponent<RunePanel>();
            stone.art = GameSprites.Get("selui-panel"); stone.scale = scale;
            return stone;
        }

        /// A rail with the set stone in its middle; `height` is the stone's.
        void Divider(Transform parent, float x, float y, float width, float height)
        {
            Art(parent, "selui-divider", x, y + height * .31f, width, height * .38f);
            Art(parent, "selui-gem", x + (width - height * 1.14f) / 2, y, height * 1.14f, height);
        }

        Image Art(Transform parent, string sprite, float x, float y, float width, float height)
        {
            var image = Box(parent, sprite, x, y, width, height).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.enabled = Framed(image, sprite).sprite;
            return image;
        }

        /// A line of a list: plain, or with the groove in pine and an arrow when it is the one shown.
        Button RowButton(string value, float x, float y, float width, System.Action action, bool chosen = false, bool enabled = true,
            float height = 44, int fontSize = 18)
        {
            var button = Button(value, x, y, width, action, chosen, enabled, height, fontSize);
            if (!runePage) return button;
            Reskin(button, chosen ? "selui-row-on" : "selui-row");
            var label = button.GetComponentInChildren<Text>();
            label.alignment = TextAnchor.MiddleLeft;
            label.color = !enabled ? label.color : chosen ? BoardWhite : Cream;
            label.rectTransform.anchoredPosition = new Vector2(height * .86f, 0);
            label.rectTransform.sizeDelta = new Vector2(width - height * 1.25f, height);
            return button;
        }

        Button TabButton(string value, float x, float y, float width, System.Action action, bool chosen, float height = 46, int fontSize = 20)
        {
            var button = Button(value, x, y, width, action, chosen, true, height, fontSize);
            if (!runePage) return button;
            Reskin(button, chosen ? "selui-tab-on" : "selui-tab");
            var label = button.GetComponentInChildren<Text>();
            label.color = chosen ? BoardWhite : Muted;
            if (value.Length > 4) label.fontSize = 17;   // clear of the marks cut into the ends
            return button;
        }

        /// A stone cell on a page in the kit: `inlay` in its groove (a quality), clear for none.
        static Image StoneCell(RectTransform slot, Color inlay, bool locked = false)
        {
            var image = slot.gameObject.AddComponent<Image>();
            float side = slot.sizeDelta.y;
            if (!RuneArt.Dress(image, locked ? "selui-cell-lock" : "selui-cell", side))
                UiSkin.Apply(image, UiSkin.Look.Slot).color = locked ? new Color(.12f, .12f, .11f, .9f) : UiSkin.SlotFill;
            else if (inlay.a > 0) RuneArt.Over(slot, "嵌槽", "selui-cell-groove", side, inlay);
            return image;
        }

        static readonly Color BoardWhite = new Color32(240, 223, 184, 255);

        static void Reskin(Button button, string sprite)
        {
            Framed((Image)button.targetGraphic, sprite);
            button.transition = Selectable.Transition.None;
        }

        /// A switch: the knob left (off) or right (on, the groove in pine).
        Button Switch(string name, float x, float y, bool on, System.Action action)
        {
            var button = Button("", x, y, 98, action, on, true, 49);
            button.name = name;   // a fixed name keeps the focus on it after the redraw
            Reskin(button, on ? "selui-toggle-on" : "selui-toggle");
            return button;
        }

        // the light for each part, and how far it reaches past the part (in the part's own heights)
        static readonly Dictionary<string, (string art, float reach)> LitArt = new()
        {
            { "selui-btn", ("selui-btn-lit", 0) }, { "selui-btn-on", ("selui-btn-lit", 0) },
            { "selui-row", ("selui-row-lit", 0) }, { "selui-row-on", ("selui-row-lit", 0) },
            { "selui-tab", ("selui-tab-lit", 0) }, { "selui-tab-on", ("selui-tab-lit", 0) },
            { "selui-toggle", ("selui-toggle-lit", 14f / 106) }, { "selui-toggle-on", ("selui-toggle-lit", 14f / 106) },
            { "selui-frame", ("selui-frame-lit", 0) }, { "selui-frame-off", ("selui-frame-lit", 0) }, { "selui-frame-lock", ("selui-frame-lit", 0) },
            { "selui-cell", ("selui-cell-lit", 0) }, { "selui-cell-lock", ("selui-cell-lit", 0) },
            { "selui-knob", ("selui-knob-lit", 14f / 95) },
        };

        /// Puts the light on the focused control. False: this control has none, the four strips mark it.
        bool LightFocus(Selectable target)
        {
            if (!runePage) return false;
            var image = target.targetGraphic as Image;
            if (!image || !image.sprite) return false;
            var host = image.transform;
            if (focusArt && focusArt.transform.parent == host) return true;
            if (focusArt) GearCorners.Off(focusArt.transform.parent);
            if (image.sprite.name is "selui-cell" or "selui-cell-lock" && (host.Find("品质底") is { } || host.Find("角选") is { }))
            {   // a gear cell (the gear page, the camp's collection): the four corners breathe outside it, in a colour no
                // quality has (主创 12-21: not like 史诗)
                if (!focusArt) focusArt = Box(panel, "焦点亮光", 0, 0, 1, 1).gameObject.AddComponent<Image>();
                focusArt.raycastTarget = false; focusArt.enabled = false;
                focusArt.rectTransform.SetParent(host, false);
                GearCorners.On((RectTransform)host, GearChosen, true);
                return true;
            }
            if (focusArt) focusArt.enabled = true;
            if (!LitArt.TryGetValue(image.sprite.name, out var lit)) return false;
            if (!focusArt) focusArt = Box(panel, "焦点亮光", 0, 0, 1, 1).gameObject.AddComponent<Image>();
            focusArt.raycastTarget = false;
            var t = focusArt.rectTransform;
            t.SetParent(host, false);
            float reach = lit.reach * image.rectTransform.rect.height;
            Stretch(t);
            t.offsetMin = new Vector2(-reach, -reach); t.offsetMax = new Vector2(reach, reach);
            if (lit.art == "selui-cell-lit") { t.SetAsLastSibling(); return RuneArt.Dress(focusArt, lit.art, image.rectTransform.rect.height); }   // over the quality in the groove
            t.SetAsFirstSibling();   // over the part, under its words
            return Framed(focusArt, lit.art).sprite;
        }

        /// 十字键左: the gear page from play (C on the keyboard). Not while the raised scope steers its pick with the D-pad,
        /// a story close-up is up, or in the old test room, where left turns the slots.
        bool PadOpensGear(Gamepad pad) => page == Page.Playing && pad != null && KeyBinds.Down(GameKey.Gear, kb: false) && LocalGear != null
            && !MazeMiniMap.Steering && !ScopeCloseUp.IsOpen && !LanWorld.StoryVisible && SkillRowInPlay;

        bool SkillRowInPlay
        {
            get
            {
                if (LanSession.Active) return true;
                var level = GearLevel;
                return level && level.Player && level.Player.IsAlive && level.Player.CampSkillBar != null;
            }
        }
    }

    /// Under the mouse the control takes the focus, so a page never shows two lit buttons.
    internal sealed class HoverFocus : MonoBehaviour, IPointerEnterHandler
    {
        public void OnPointerEnter(PointerEventData e)
        {
            if (!e.IsPointerMoving()) return;   // a button that shows up under a resting pointer leaves the keyboard's focus alone
            var control = GetComponent<Selectable>();
            if (!control || !control.IsInteractable() || !EventSystem.current || EventSystem.current.currentSelectedGameObject == gameObject) return;
            control.Select();
            GameAudio.Play(GameAudio.Cue.UiFocus);
        }
    }

    /// The kit's panel at any size. The corners and the two set stones keep their shape, the rails between them repeat
    /// (every other length mirrored, so it has no seam), and the field is laid over the middle from a patch that repeats
    /// both ways. Nothing is stretched: pulled stone shows at once.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class RunePanel : MaskableGraphic
    {
        internal Sprite art;
        internal float scale = 2f / 3f;   // canvas units a picture pixel
        // the picture: the panel at its top-left, the field's patch beside it (px from the top-left)
        const float W = 587, H = 786, FieldX = 597, FieldY = 2, Field = 900;
        static readonly (float from, float to, bool grows)[] Across = { (0, 104, false), (104, 228, true), (228, 360, false), (360, 484, true), (484, W, false) };
        static readonly (float from, float to, bool grows)[] Down = { (0, 112, false), (112, 682, true), (682, H, false) };
        const float FadeFrom = 74, FadeTo = 114;   // the field comes in between these distances from the edge

        public override Texture mainTexture => art ? art.texture : s_WhiteTexture;

        protected override void Awake() { base.Awake(); raycastTarget = false; }

        /// Pieces along one side: where each starts and ends on the canvas, and in the picture.
        static List<(float at, float end, float from, float to)> Pieces((float from, float to, bool grows)[] parts, float size, float scale)
        {
            float still = 0; int growing = 0;
            foreach (var p in parts) if (p.grows) growing++; else still += p.to - p.from;
            float each = Mathf.Max(0, (size - still * scale) / growing);
            var pieces = new List<(float, float, float, float)>();
            float at = 0;
            foreach (var p in parts)
            {
                float length = (p.to - p.from) * scale;
                if (!p.grows) { pieces.Add((at, at + length, p.from, p.to)); at += length; continue; }
                bool mirrored = false;
                for (float left = each; left > .01f; left -= length, mirrored = !mirrored)
                {
                    float part = Mathf.Min(length, left), px = part / scale;
                    pieces.Add(mirrored ? (at, at + part, p.to, p.to - px) : (at, at + part, p.from, p.from + px));
                    at += part;
                }
            }
            return pieces;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!art) return;
            var r = GetPixelAdjustedRect();
            float s = Mathf.Min(scale, r.width / 340f, r.height / 220f);   // the parts that never grow always fit
            float tw = art.rect.width, th = art.rect.height;
            foreach (var y in Pieces(Down, r.height, s))
                foreach (var x in Pieces(Across, r.width, s))
                    Quad(x.at, y.at, x.end, y.end, x.from, y.from, x.to, y.to, 1, 1, 1, 1);
            // the field, its border fading in over the drawn one
            float a = FadeFrom * s, b = FadeTo * s;
            if (r.width <= 2 * b || r.height <= 2 * b) return;
            var xs = FieldCuts(r.width); var ys = FieldCuts(r.height);
            for (int j = 0; j + 1 < ys.Count; j++)
                for (int i = 0; i + 1 < xs.Count; i++)
                {
                    float x0 = xs[i], x1 = xs[i + 1], y0 = ys[j], y1 = ys[j + 1];
                    float u = Wrap(x0), v = Wrap(y0);
                    float a0 = Shade(x0, r.width), a1 = Shade(x1, r.width), b0 = Shade(y0, r.height), b1 = Shade(y1, r.height);
                    Quad(x0, y0, x1, y1, FieldX + u, FieldY + v, FieldX + u + (x1 - x0) / s, FieldY + v + (y1 - y0) / s,
                        Mathf.Min(a0, b0), Mathf.Min(a1, b0), Mathf.Min(a1, b1), Mathf.Min(a0, b1));
                }

            float Wrap(float at) { float n = (at - a) / s; return n - Mathf.Floor((n + .01f) / Field) * Field; }
            float Shade(float at, float size) => Mathf.Clamp01((Mathf.Min(at, size - at) - a) / (b - a));
            List<float> FieldCuts(float size)
            {
                var cuts = new List<float> { a, b, size - b, size - a };
                for (float at = a + Field * s; at < size - a - .01f; at += Field * s) cuts.Add(at);
                cuts.Sort();
                return cuts;
            }
            void Quad(float x0, float y0, float x1, float y1, float u0, float v0, float u1, float v1, float c00, float c10, float c11, float c01)
            {
                int n = vh.currentVertCount;
                Vert(x0, y0, u0, v0, c00); Vert(x1, y0, u1, v0, c10); Vert(x1, y1, u1, v1, c11); Vert(x0, y1, u0, v1, c01);
                // fading corners split along the line that keeps the fade round
                if (Mathf.Abs(c00 - c11) > Mathf.Abs(c10 - c01)) { vh.AddTriangle(n, n + 1, n + 3); vh.AddTriangle(n + 1, n + 2, n + 3); }
                else { vh.AddTriangle(n, n + 1, n + 2); vh.AddTriangle(n, n + 2, n + 3); }
            }
            void Vert(float px, float py, float u, float v, float alpha)
            {
                var c = color; c.a *= alpha;
                vh.AddVert(new Vector3(r.xMin + px, r.yMax - py), c, new Vector2(u / tw, 1 - v / th));
            }
        }
    }
}
