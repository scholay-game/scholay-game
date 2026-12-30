using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // Each hero's own over-head meter (第五张清单第 12 条, 主创 12-19: one row only, shapes need not be rectangles,
    // the four need not match, a charge fills from the bottom up): 巴克 a pair of sunglasses (2 cells), 牛犀犀 a flask
    // (1 cell), 雅美 a chevron badge lighting left to right (3), 热烈 a fan of three cards (3). image2 art, cut by
    // outputs/2026-12-19-头顶组件/overhead_cells.py: overhead-<art>-dark.png is the unlit meter, and every lit window
    // is its own white cell (overhead-<art>-cell<N>.png), tinted here by the lamp colour MeterReading gives (the colour
    // rules stay the lamps': orange filling, white full, purple a cast or guard, green a supply) and filled from the
    // bottom. A reading of as many lamps as the shape has cells lights them one for one; any other count is shared
    // out over the cells by how much of it is lit (Buck's two shells on two lenses; a cast bar or six rounds in the
    // flask). A seat with no shape (no hero known yet) keeps the old lamp row.
    public partial class DamageNumbers
    {
        sealed class MeterShape
        {
            public string art;
            public Vector2 size;
            public RectInt[] cells;   // x, y from the art's top-left, in its pixels
        }

        static MeterShape Shape(string art, int w, int h, params RectInt[] cells) => new() { art = art, size = new Vector2(w, h), cells = cells };

        static readonly Dictionary<string, MeterShape> Shapes = new()
        {
            ["gorilla"] = Shape("buck", 40, 28, new RectInt(5, 11, 13, 13), new RectInt(22, 10, 12, 15)),
            ["rhino"] = Shape("rhino", 20, 28, new RectInt(3, 11, 14, 14)),
            ["giraffe"] = Shape("yami", 44, 20, new RectInt(5, 3, 13, 14), new RectInt(17, 2, 13, 15), new RectInt(28, 3, 12, 14)),
            ["zebra"] = Shape("relie", 44, 27, new RectInt(3, 5, 12, 18), new RectInt(16, 3, 12, 18), new RectInt(30, 6, 11, 17)),
        };
        const int MaxShapeCells = 3;
        const float ShapeScale = 1f;   // one art pixel to one canvas unit (1080p), as the samples were judged

        static readonly string[] meterHeroes = new string[5];

        sealed class ShapeView
        {
            public RectTransform root;
            public Image body;
            public readonly Image[] cells = new Image[MaxShapeCells];
            public MeterShape shape;
        }

        /// The colour cell i of a `cells`-cell meter shows for this reading (Off when it is out), and how much of it
        /// is lit from the bottom (0-1).
        internal static MeterLamp ShapeCell(in MeterReading r, int i, int cells, out float part)
        {
            int lamps = Mathf.Clamp(r.lamps, 0, MeterReading.MaxLamps);
            part = 0f;
            if (lamps <= 0 || cells <= 0) return MeterLamp.Off;
            if (lamps == cells) return r.LampAt(i, out part);
            float lit = 0f;
            for (int j = 0; j < lamps; j++) { r.LampAt(j, out float pj); lit += pj; }
            part = Mathf.Clamp01(lit / lamps * cells - i);
            if (part <= 0f) return MeterLamp.Off;
            // the colour of the lamp lit at this cell's top edge
            float edge = (i + part) / cells * lit - 1e-4f, sum = 0f;
            for (int j = 0; j < lamps; j++)
            {
                var lamp = r.LampAt(j, out float pj);
                sum += pj;
                if (pj > 0f && sum >= edge) return lamp;
            }
            return r.color;
        }

        /// For tests and screenshots: the shape over the seat's head (its art name, null when the old lamp row or
        /// nothing shows) and each cell's colour and how far it is lit, as drawn.
        internal static (string art, (MeterLamp lamp, float part)[] cells) ShapeShown(int seat)
        {
            if (!inst || seat < -1 || seat > 3 || inst.meters[seat + 1] is not { } m || !m.root.gameObject.activeSelf
                || m.shape == null || !m.shape.root.gameObject.activeSelf)
                return (null, null);
            var s = m.shape.shape;
            var cells = new (MeterLamp, float)[s.cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                var image = m.shape.cells[i];
                float part = image.gameObject.activeSelf ? image.fillAmount : 0f;
                cells[i] = (part <= 0f ? MeterLamp.Off : (MeterLamp)System.Array.IndexOf(LampGlow, Opaque(image.color)), part);
            }
            return (s.art, cells);
        }

        static Color Opaque(Color c) { c.a = 1f; return c; }

        static MeterShape ShapeFor(int seat) =>
            meterHeroes[seat + 1] is { } hero && Shapes.TryGetValue(hero, out var shape) ? shape : null;

        // Draws the seat's shape for this reading; false when the seat has none (the lamp row is drawn instead).
        static bool DrawShape(Meter m, int seat, int lamps, in MeterReading reading, float alpha)
        {
            var shape = lamps > 0 ? ShapeFor(seat) : null;
            if (shape == null)
            {
                if (m.shape != null) m.shape.root.gameObject.SetActive(false);
                return false;
            }
            var v = m.shape ??= BuildShape(m);
            if (v.shape != shape) LayOutShape(v, shape);
            v.root.gameObject.SetActive(true);
            for (int i = 0; i < shape.cells.Length; i++)
            {
                var lamp = ShapeCell(reading, i, shape.cells.Length, out float part);
                var cell = v.cells[i];
                cell.gameObject.SetActive(part > 0f);
                if (part <= 0f) continue;
                cell.fillAmount = part;
                var colour = LampGlow[(int)lamp];
                colour.a = alpha;
                cell.color = colour;
            }
            return true;
        }

        // how tall the hero's own picture is, the ranged shape or the melee stages (0: the old lamp row, or nothing)
        static float ShapeHeight(Meter m) => StagesUp(m) ? m.stages.height :
            m.shape != null && m.shape.root.gameObject.activeSelf ? m.shape.shape.size.y * ShapeScale : 0f;

        static ShapeView BuildShape(Meter m)
        {
            var v = new ShapeView { root = Rect("Shape", m.root, 1f, 1f) };
            v.body = v.root.gameObject.AddComponent<Image>();
            v.body.raycastTarget = false;
            for (int i = 0; i < MaxShapeCells; i++)
            {
                var cell = v.cells[i] = Rect($"Cell{i + 1}", v.root, 1f, 1f).gameObject.AddComponent<Image>();
                cell.type = Image.Type.Filled;
                cell.fillMethod = Image.FillMethod.Vertical;
                cell.fillOrigin = (int)Image.OriginVertical.Bottom;
                cell.raycastTarget = false;
                cell.gameObject.SetActive(false);
            }
            return v;
        }

        // The shape stands on the lamp row's old bottom edge, so it grows upwards, clear of the hero's head.
        static void LayOutShape(ShapeView v, MeterShape shape)
        {
            v.shape = shape;
            var size = shape.size * ShapeScale;
            v.root.sizeDelta = size;
            v.root.anchoredPosition = new Vector2(0f, size.y / 2f - LampHeight / 2f);
            v.body.sprite = Art($"overhead-{shape.art}-dark", Vector4.zero);
            for (int i = 0; i < MaxShapeCells; i++)
            {
                var cell = v.cells[i];
                if (i >= shape.cells.Length) { cell.gameObject.SetActive(false); continue; }
                var box = shape.cells[i];
                cell.sprite = Art($"overhead-{shape.art}-cell{i + 1}", Vector4.zero);
                cell.rectTransform.sizeDelta = new Vector2(box.width, box.height) * ShapeScale;
                cell.rectTransform.anchoredPosition = new Vector2(box.x + box.width / 2f - shape.size.x / 2f,
                    shape.size.y / 2f - box.y - box.height / 2f) * ShapeScale;
            }
        }
    }
}
