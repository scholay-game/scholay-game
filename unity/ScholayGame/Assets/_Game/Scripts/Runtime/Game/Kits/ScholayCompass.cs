using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 肖莱罗盘的正面 (planning/地牢关卡与装备 第六十八、六十九段和「肖莱罗盘正面」): a hexagram whose six corners are the
    /// hero's six routes, a discipline's two routes side by side so each colour is one 120° sector (智力 at the top, 技艺 lower
    /// right, 体能 lower left), the colours muted 30% toward grey and blended at the junctions. How far each corner reaches is
    /// what the gear gives of its attribute (the capacity, not a score); the solid star inside is what the learned moves take.
    /// A move's take of another attribute is drawn on that attribute's nearest corner, in the colour of the move's own route.
    /// The same layout as the design desk's compass view (tools/design-desk/src/views/compass.tsx, 「子流派相邻」).
    /// 主创 12-21: a hexagram in a hexagon of thin carved stone lines, open work (乙 of 细线罗盘). Three layers of one size (image2,
    /// cut by outputs/2026-12-20-界面重做/罗盘和装备牌/细线罗盘/原图/cut.py): the mineral inlay (this graphic: grey art, tinted by
    /// discipline, let into each route's two cells from the hub outward as far as the attribute reaches), the frame over it and
    /// the hub on top. A cell without its attribute is empty: the panel shows through.
    internal sealed class ScholayCompass : MaskableGraphic
    {
        /// Corner angle (degrees, counter-clockwise from east) of each route (0-1 符巫姆, 2-3 乌斯塔, 4-5 塔吉巴).
        internal static readonly float[] Angle = { 120, 60, 0, -60, 180, -120 };
        /// Points of attribute that reach the hexagram's printed corners.
        internal const float FullPoints = 50f;
        // Radii as parts of half the art's size: where a slot starts at the hub, its tip, and where a route's name goes
        // (beside the left and right corners, beyond the other four).
        static readonly (string art, float from, float tip, float side, float corner, float gem) Stone = ("compass-thin", .13f, .768f, .869f, .97f, .768f);
        const float Fit = .89f;   // the stone in its box: the names have the rest

        /// The compass in `rect` (pivot in the middle): the base on it, the inlay and the hub over it.
        internal static ScholayCompass Build(RectTransform rect)
        {
            Image Layer(string part)
            {
                var img = Child(rect, part).gameObject.AddComponent<Image>();
                img.sprite = GameSprites.Get(Stone.art + part);
                img.enabled = img.sprite; img.raycastTarget = false;
                return img;
            }
            // the frame is open work (主创 12-21: a hexagram in a hexagon, thin lines, hollow): the inlay lies under its lines
            var inlay = Child(rect, "-inlay");
            inlay.gameObject.AddComponent<CanvasRenderer>();   // a Graphic added from code does not bring its renderer along here
            var compass = inlay.gameObject.AddComponent<ScholayCompass>();
            compass.raycastTarget = false;
            Layer("-base");
            Layer("-hub");
            compass.gem = Child(rect, "-gem").gameObject.AddComponent<Image>();
            compass.gem.sprite = GameSprites.Get("selui-disc");
            compass.gem.enabled = false; compass.gem.raycastTarget = false;
            return compass;
        }

        static RectTransform Child(RectTransform rect, string name)
        {
            var to = new GameObject("罗盘" + name, typeof(RectTransform)).GetComponent<RectTransform>();
            to.SetParent(rect, false);
            to.anchorMin = to.anchorMax = to.pivot = new Vector2(.5f, .5f);
            float size = Mathf.Min(rect.rect.width, rect.rect.height) * Fit;
            to.sizeDelta = new Vector2(size, size);
            return to;
        }

        public override Texture mainTexture => GameSprites.Get(Stone.art + "-inlay") is { } s ? s.texture : base.mainTexture;

        static Color Tone(int attr) => attr == 0 ? RuneArt.Pine : attr == 1 ? RuneArt.Amber : RuneArt.Ochre;

        readonly float[] cap = new float[3];
        readonly float[] used = new float[6];
        readonly List<(int corner, float from, float to, int route)> segments = new();
        Image gem;   // set in the main route's corner from the start of the run

        /// What to draw: the gear's attributes, the learned levels in order (RunSkillGrowth.order), the hero's main route.
        internal void Set(GearAttrs attrs, IList<int> order, int mainRoute)
        {
            for (int a = 0; a < 3; a++) cap[a] = (float)attrs[a];
            System.Array.Clear(used, 0, used.Length);
            segments.Clear();
            if (gem)
            {
                gem.enabled = mainRoute >= 0 && gem.sprite;
                if (gem.enabled)
                {
                    gem.rectTransform.sizeDelta = Vector2.one * Half * .095f;
                    gem.rectTransform.anchoredPosition = Dir(Angle[mainRoute]) * Stone.gem * Half;
                    gem.color = Tone(mainRoute / 2);
                }
            }
            var seen = new Dictionary<int, int>();
            if (order != null)
                foreach (int node in order)
                {
                    int route = node / RunSkillGrowth.Stages, stage = node % RunSkillGrowth.Stages;
                    int level = seen.TryGetValue(node, out int n) ? n + 1 : 1;
                    seen[node] = level;
                    var take = SkillOccupancy.Take(route, stage, level, out _, out _);
                    for (int a = 0; a < 3; a++)
                    {
                        if (take[a] <= 0) continue;
                        int corner = a == SkillOccupancy.Attr(route) ? route : Nearest(route, a);
                        segments.Add((corner, used[corner], used[corner] + (float)take[a], route));
                        used[corner] += (float)take[a];
                    }
                }
            SetVerticesDirty();
        }

        /// The corner of attribute `attr` nearest to route `route`'s corner (where a cross-axis take is drawn).
        internal static int Nearest(int route, int attr)
        {
            int a = attr * 2, b = a + 1;
            return Gap(Angle[a], Angle[route]) <= Gap(Angle[b], Angle[route]) ? a : b;
        }

        static float Gap(float x, float y) => Mathf.Abs(Mathf.Repeat(x - y + 180f, 360f) - 180f);

        float Half => rectTransform.rect.width * .5f;
        /// How far from the middle `points` reach: a route's share of the frame is two cells, the one in the middle facing
        /// it (from the hub to the line across it, half the tip's distance in a regular hexagram) and its star point
        /// beyond that line; the first half of the points fill the middle cell, the rest the point, so a colour's edge lies
        /// on a line whenever a cell is full (12-21, 策划: the colour keeps to the cells, its edges along the lines).
        float Reach(float points)
        {
            float half = FullPoints / 2f, line = Stone.tip / 2f;
            float r = points <= half ? Mathf.Lerp(Stone.from, line, points / half) : Mathf.Lerp(line, Stone.tip, (points - half) / half);
            return r * Half;
        }

        /// Where the middle of route `route`'s name goes, its text `width` wide, from the compass's middle.
        internal Vector2 NameAt(int route, float width)
        {
            var d = Dir(Angle[route]);
            return Mathf.Abs(d.y) < .1f ? d * (Stone.side * Half + 8f + width / 2f) : d * (Stone.corner * Half + 12f);
        }

        static Vector2 Dir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            for (int route = 0; route < 6; route++)
                if (cap[route / 2] > 0) Inlay(vh, route, 0, cap[route / 2], Dim(Tone(route / 2), .55f));   // what the gear gives
            foreach (var (corner, from, to, route) in segments)
            {   // what each learned move takes, a seam between two moves
                Inlay(vh, corner, from, to, Tone(route / 2));
                if (to < FullPoints) Inlay(vh, corner, to - .5f, to + .5f, new Color(.1f, .08f, .07f, 1f));
            }
        }

        static Color Dim(Color c, float by) => new(c.r * by, c.g * by, c.b * by, c.a);

        /// The corner's slot from `from` to `to` points, cut out of the inlay art: a sector of 60° reaches both sides of it.
        void Inlay(VertexHelper vh, int corner, float from, float to, Color tint)
        {
            float a = Reach(Mathf.Clamp(from, 0, FullPoints)), b = Reach(Mathf.Clamp(to, 0, FullPoints));
            if (b <= a) return;
            Vector2 d = Dir(Angle[corner]), n = new(-d.y, d.x);
            const float Tan30 = .57735f;
            int s = vh.currentVertCount;
            foreach (var p in new[] { d * a + n * a * Tan30, d * b + n * b * Tan30, d * b - n * b * Tan30, d * a - n * a * Tan30 })
                vh.AddVert(p, tint, p / (2f * Half) + new Vector2(.5f, .5f));
            vh.AddTriangle(s, s + 1, s + 2); vh.AddTriangle(s, s + 2, s + 3);
        }
    }
}
