using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 示波器, placeholder (主创 2026-12-17: code-drawn grid and lines until the art is drawn): the chapter's maze as the
    /// party knows it. Cleared rooms green, the current room gold, rooms seen through a cleared room's door dim with their
    /// type's glyph, corridors as lines once one end is cleared; nothing else shows (minesweeper-style).
    /// Two sizes on one device (ui-scope.png): hanging at the top right showing the rooms around, and raised to the
    /// middle showing the whole maze (M, or the pause menu's route page).
    internal static class MazeMapView
    {
        static readonly Color Current = new Color32(246, 204, 88, 255);
        static readonly Color ClearedFill = new Color32(70, 150, 110, 255);
        static readonly Color SeenFill = new Color32(58, 58, 50, 255);
        static readonly Color Line = new Color32(150, 190, 160, 255);
        static readonly Color Paper = new Color32(236, 225, 199, 255);
        static readonly Color Boss = new Color32(214, 80, 66, 255);

        /// Draw the maze into `parent` (top-left anchored), cells of `cell` pixels; returns the drawn size.
        /// Co-op 分头行动: the room this machine's player stands in, if not the party's (MazeMiniMap sets it before drawing),
        /// and the rooms the other players stand in (a small dot each: 「队友在哪一格」).
        internal static string Here;
        /// 迷宫变化's broadcast (MazeMiniMap sets them while it plays): the corridors that just opened, drawn a dot at a time
        /// under StrokeName in the order the broadcast lights them, and the ones that just shut, still drawn under FadeName.
        internal static HashSet<string> CastOpened = new(), CastShut = new();
        internal const string StrokeName = "新路", FadeName = "断路";
        internal static List<string> Mates = new();
        static readonly Color MateDot = new Color32(120, 230, 255, 255);

        /// Everything on the screen lights whole dots (主创 12-18: 「点阵上的像素算法不能很清晰地表示出路线、图标，需要更多像素，
        /// 还需要明度色阶」): `parent` is laid out in dots of `pitch` units, `cellDots` dots a room with its gap, and the
        /// colours come in steps of brightness on a few hues.
        internal static Vector2 Draw(RectTransform parent, CampaignState s, int cellDots, float pitch, bool labels, bool hereCleared = false)
        {
            string hereCell = Here ?? s.MazeCell;
            var design = s.MazeDesign;
            int rows = design.grid.Length, cols = 0;
            foreach (var r in design.grid) cols = Mathf.Max(cols, r.Length);
            var seen = s.MazeSeen(hereCleared);
            var cleared = new HashSet<string>(s.mazeCleared);
            if (hereCleared) cleared.Add(s.MazeCell);
            int gap = Mathf.Max(2, Mathf.RoundToInt(cellDots * (labels ? .28f : .22f))), room = cellDots - gap, off = gap / 2;
            int lane = Mathf.Max(1, Mathf.RoundToInt(cellDots * .12f)), mid = (room - lane) / 2;
            RectTransform Dots(Transform p, string name, int x, int y, int w, int h, Color c) =>
                Fill(p, name, x * pitch, y * pitch, w * pitch, h * pitch, c);
            // corridors first, under the rooms, centre to centre: the doors as they are now (迷宫变换 opens and shuts them)
            var kinds = new Dictionary<string, string>();
            // 主创 12-21: 通路是一张路网（支路、岔路、死胡同都算），路口看得出十字、丁字、拐角: each corridor also runs into its
            // explored rooms from their door up to the centre, the same width and colour, so the arms meet there
            var arms = new Dictionary<string, Color>();   // "room>neighbour" → the corridor's colour
            foreach (var e in design.edges) kinds[MazeLayout.Pair(MazeDeal.Key(e.a.r, e.a.c), MazeDeal.Key(e.b.r, e.b.c))] = e.kind;
            foreach (var a in s.MazeRoomCells())
                foreach (var d in s.MazeDoors(a))
                {
                    string b = d.to;
                    if (string.CompareOrdinal(a, b) > 0) continue;   // each corridor once
                    if (!(cleared.Contains(a) || cleared.Contains(b))) continue;
                    var (ra, ca) = MazeDeal.Parse(a); var (rb, cb) = MazeDeal.Parse(b);
                    int xa = ca * cellDots + off + mid, ya = ra * cellDots + off + mid;
                    int xb = cb * cellDots + off + mid, yb = rb * cellDots + off + mid;
                    kinds.TryGetValue(MazeLayout.Pair(a, b), out var kind);
                    if (CastOpened.Contains(MazeLayout.Pair(a, b)))
                    {   // 迷宫变化's broadcast draws this one itself, a dot at a time from the party's room (MazeMiniMap)
                        bool fromA = a == hereCell;
                        int n = Mathf.Abs(xb - xa) + Mathf.Abs(yb - ya) + lane;
                        for (int i = 0; i < n; i++)
                        {
                            int k = fromA ? i : n - 1 - i;
                            if (ra == rb) Dots(parent, StrokeName, Mathf.Min(xa, xb) + k, ya, 1, lane, Lv(Shifted, 1f));
                            else Dots(parent, StrokeName, xa, Mathf.Min(ya, yb) + k, lane, 1, Lv(Shifted, 1f));
                        }
                        continue;
                    }
                    // 主创 12-21 (路线看不清): a corridor the party walked is bright, one between explored rooms plain, one into
                    // the unknown faint
                    bool walked = s.Layout.walked.Contains(MazeLayout.Pair(a, b)), known = cleared.Contains(a) && cleared.Contains(b);
                    var tint = kind == null ? Lv(Shifted, .8f) : walked ? Trail : Lv(Line, known ? .75f : .5f);   // a side road as bright as the main one
                    arms[a + ">" + b] = arms[b + ">" + a] = tint;
                    var look = ca == cb ? UpDown(s.chapter, Mathf.Max(ra, rb) == rows - 1) : Stair.Plain;
                    if (look == Stair.Plain)
                        Dots(parent, "通路", Mathf.Min(xa, xb), Mathf.Min(ya, yb), Mathf.Abs(xb - xa) + lane, Mathf.Abs(yb - ya) + lane, tint);
                    else   // only the gap between the two rooms shows, so only that is drawn, a dot row at a time
                    {
                        int top = Mathf.Min(ra, rb) * cellDots + off + room, bottom = Mathf.Max(ra, rb) * cellDots + off;
                        for (int y = top, i = 0; y < bottom; y++, i++)
                            switch (look)
                            {
                                case Stair.Steps:   // 楼层: a flight of steps climbing to the right
                                    Dots(parent, "楼梯", xa - 1 + i % 3, y, 2, 1, tint); break;
                                case Stair.Fork:    // 卷轴: a dashed side road
                                    if (i % 3 != 2) Dots(parent, "岔路", xa, y, lane, 1, tint); break;
                                case Stair.Ladder:  // 地下室: two rails and a rung every other dot
                                    Dots(parent, "梯子", xa - 1, y, 1, 1, tint);
                                    Dots(parent, "梯子", xa + lane, y, 1, 1, tint);
                                    if (i % 2 == 1) Dots(parent, "梯子", xa, y, lane, 1, Lv(tint, .7f)); break;
                                case Stair.Grand:   // 城堡: a wide stair
                                    Dots(parent, "大阶", xa - 1, y, lane + 2, 1, i % 2 == 0 ? tint : Lv(tint, .75f)); break;
                            }
                    }
                }
            var layout = s.Layout;
            // 迷宫变化's broadcast: a corridor that just shut is still drawn, for the broadcast to let it go dark
            foreach (var pair in CastShut)
            {
                int i = pair.IndexOf('~');
                var (ra, ca) = MazeDeal.Parse(pair.Substring(0, i)); var (rb, cb) = MazeDeal.Parse(pair.Substring(i + 1));
                int xa = ca * cellDots + off + mid, ya = ra * cellDots + off + mid;
                int xb = cb * cellDots + off + mid, yb = rb * cellDots + off + mid;
                Dots(parent, FadeName, Mathf.Min(xa, xb), Mathf.Min(ya, yb), Mathf.Abs(xb - xa) + lane, Mathf.Abs(yb - ya) + lane, Lv(Line, .75f));
            }
            // 示波器升级: level 1 sees two rooms out from the cleared ones (the outer ring outlines only), level 2 shows those
            // rooms' types and the boss room from the chapter's start
            var outer = new HashSet<string>();
            var ring = new HashSet<string>(seen);
            for (int k = ScopeUpgrade.Reach - 1; k > 0; k--)
                foreach (var near in new List<string>(ring))
                    foreach (var d in s.MazeDoorsIn(layout, near, throughSeals: true))
                        if (ring.Add(d.to)) outer.Add(d.to);
            if (ScopeUpgrade.TypesAhead)
                foreach (var key in s.Dealt.types.Keys) if (s.MazeCode(key) == "王" && !seen.Contains(key)) outer.Add(key);
            // 营地 5 级: one reward room of the chapter is marked from the start: its type shows and its border blinks until it is won
            string mark = CampLevels.Level >= CampLevels.Mark ? s.MazeMarked : "";
            if (mark != "" && (cleared.Contains(mark) || !s.Dealt.types.ContainsKey(mark))) mark = "";
            if (mark != "" && !seen.Contains(mark)) outer.Add(mark);
            seen.UnionWith(outer);
            // level 3 (主创 12-22 「按这版做」, 第一百五十五段): the rooms where the chapter's trigger waits show from the
            // chapter's start, each with a small orange block in its corner until the trigger is used
            var triggers = new HashSet<string>();
            if (ScopeUpgrade.MarksTriggers)
                foreach (var cell in MazeTriggers.Rooms(s))
                {
                    if (!s.Dealt.types.ContainsKey(cell)) continue;
                    triggers.Add(cell);
                    if (!seen.Contains(cell)) outer.Add(cell);
                }
            seen.UnionWith(outer);
            // the full view shows the shape of the whole maze: every room not seen yet as a faint outline
            if (labels)
                foreach (var key in s.Dealt.types.Keys)
                {
                    if (seen.Contains(key)) continue;
                    var (r0, c0) = MazeDeal.Parse(key);
                    var ghost = Dots(parent, key, c0 * cellDots + off, r0 * cellDots + off, room, room, Lv(Line, .25f));
                    Dots(ghost, "空", 1, 1, room - 2, room - 2, Unlit);
                }
            // the borders (主创 12-18): in a fight the current room's blinks; once it is clear, the rooms its doors lead to that
            // nobody has cleared blink; a room already explored has none
            bool fighting = !cleared.Contains(hereCell), crates = CampLevels.Level >= CampLevels.Crates;
            var next = new HashSet<string>();
            if (!fighting) foreach (var d in s.MazeDoors(hereCell)) if (!cleared.Contains(d.to)) next.Add(d.to);
            foreach (var key in seen)
            {
                var (r, c) = MazeDeal.Parse(key);
                bool here = key == hereCell, done = cleared.Contains(key) && !here;
                string code = s.MazeCode(key);
                Color rim = here ? Lv(HereLight, .3f) : done ? Lv(Done, 1) : Lv(Line, .7f);
                Color fill = here ? Lv(HereLight, .2f) : done ? Lv(Done, .26f) : Lv(Line, .1f);
                // both named after the room: a vote blinks the whole room, and the pick's frame hangs on the outer one
                if (done) rim = fill;   // explored: no border
                var box = Dots(parent, key, c * cellDots + off, r * cellDots + off, room, room, rim);
                Dots(box, key, 1, 1, room - 2, room - 2, fill);
                if (done || here)   // the road through the room: arms from its doors meet at the centre
                    foreach (var d in s.MazeDoors(key))
                    {
                        if (!arms.TryGetValue(key + ">" + d.to, out var road)) continue;
                        var (dr, dc) = MazeDeal.Parse(d.to);
                        if (dr < r) Dots(box, "路口", mid, 0, lane, mid + lane, road);
                        else if (dr > r) Dots(box, "路口", mid, mid, lane, room - mid, road);
                        else if (dc < c) Dots(box, "路口", 0, mid, mid + lane, lane, road);
                        else Dots(box, "路口", mid, mid, room - mid, lane, road);
                    }
                if (key == mark && !here) box.gameObject.AddComponent<RimBlink>().Set(Current, Lv(Current, .4f));
                else if (here)   // 主创 12-21: 「像跑马灯一样的框」, faster while the room is still being fought
                    Marquee.On(box, room, pitch, 0, HereLight, Lv(HereLight, .42f), fighting ? 30f : 16f, 2, 14, false);
                else if (next.Contains(key))
                    box.gameObject.AddComponent<RimBlink>().Set(rim, fill);
                if ((labels || code == "王" || key == mark) && (!outer.Contains(key) || ScopeUpgrade.TypesAhead || key == mark))
                {
                    // 主创 12-22: 「除了 boss 房有居中的图标，其他所有的房间，图标全都作为各自颜色的角标呈现。否则看不清路。」
                    _ = code == "王" ? Icon(box, code, room, pitch, Boss, fill) : Corner(box, code, room, pitch, fill, done && !here && TagColours.TryGetValue(code, out var tag) ? Lv(tag, .7f) : null);
                }
                // 营地 3 级: the colour of the crate that waits in the room, in its bottom left corner
                if (labels && crates && !done && !here && (!outer.Contains(key) || ScopeUpgrade.TypesAhead || key == mark))
                {
                    int q = CampLevels.RoomCrate(s, key, LanSession.InGame ? LanSession.LocalSeat : -1);
                    if (q >= 0) Dots(box, "箱", 2, room - 5, 3, 3, LanMenu.QualityColor(CrateQuality[q]));
                }
                // level 3: the chapter's trigger waits in this room
                if (triggers.Contains(key) && room >= 6) Dots(box, "由头", 1, 1, 2, 2, Lv(Shifted, 1.2f));
                // 主创 12-21: the explored rooms show which way their doors go, a bright notch in the border on each door's side
                if ((done || here) && room >= 6)
                    foreach (var d in s.MazeDoors(key))
                    {
                        var (dr, dc) = MazeDeal.Parse(d.to);
                        int nw = lane + 2, at = mid - 1;
                        var notch = Lv(Paper, here ? 1f : .8f);
                        if (dr < r) Dots(box, "门", at, 0, nw, 1, notch);
                        else if (dr > r) Dots(box, "门", at, room - 1, nw, 1, notch);
                        else if (dc < c) Dots(box, "门", 0, at, 1, nw, notch);
                        else Dots(box, "门", room - 1, at, 1, nw, notch);
                    }
                int mates = 0;
                foreach (var m in Mates) if (m == key) mates++;
                for (int i = 0; i < mates; i++)
                    Dots(box, "队友", room - 4 - i * 3, room - 4, 2, 2, MateDot);
            }
            return new Vector2(cols * cellDots * pitch, rows * cellDots * pitch);
        }

        /// The 示波器's picture for its level (`name`-lv<级>, 示波器升级: level 2 on the school body), the nearest level below
        /// that has one, else the first one. The body is the same in every chapter (第一百三十六段); the layout is the same at
        /// every level, so a new picture needs no code.
        internal static Sprite Skin(string name)
        {
            for (int lv = ScopeUpgrade.Level; lv >= 1; lv--)
            {
                var own = GameSprites.Get($"{name}-lv{lv}");
                if (own) return own;
            }
            return GameSprites.Get(name);
        }

        /// How far the antenna (level 1 on) stands out over the body's top edge, in the body's pixels: kept inside the screen
        /// when the scope is centred.
        internal static float AntennaRise => ScopeUpgrade.Level >= 1 ? 16 : 0;

        /// How a corridor between two floors looks, by the chapter's skin (策划稿 7.9: 楼层、卷轴、地下室、机房、城堡、城堡加地下).
        internal enum Stair { Plain, Steps, Fork, Ladder, Grand }
        internal static Stair UpDown(int chapter, bool intoBottomRow) => chapter switch
        {
            1 => Stair.Steps,
            2 => Stair.Fork,
            3 => Stair.Ladder,
            5 => Stair.Grand,
            6 => intoBottomRow ? Stair.Ladder : Stair.Grand,   // the church's way down to the last fight
            _ => Stair.Plain,
        };

        /// A room's border blinking between its colour and `off` (the fight's room, the next rooms once it is clear).
        [DefaultExecutionOrder(-50)]   // before the scope's vote blink, which then lays its gold over it
        sealed class RimBlink : MonoBehaviour
        {
            Image img; Color on, off;
            internal void Set(Color on, Color off) { img = GetComponent<Image>(); this.on = on; this.off = off; }
            void Update() { if (img) img.color = Mathf.Repeat(Time.unscaledTime * 1.6f, 1f) < .55f ? on : off; }
        }

        static readonly string[] CrateQuality = { "common", "elite", "epic", "legend" };   // 白 绿 紫 橙
        /// The room this player stands in: a rose light running round its border (no quality, the gold of a vote or the
        /// white of a pick is rose); the corridors walked: bright pale jade.
        internal static readonly Color HereLight = new Color32(255, 122, 186, 255);
        static readonly Color Trail = new Color32(200, 255, 226, 255);

        /// A light running round a room's border, a dot at a time (主创 12-21: 跑马灯). `ring` dots outside the room (0: on its
        /// border); `heads` lights, `tail` dots long, `speed` dots a second; `reverse` runs anticlockwise.
        internal sealed class Marquee : MonoBehaviour
        {
            Image[] dots;
            Color on, dim;
            float speed, tail, burst = -1;
            int heads;
            internal Color Lit { get => on; set => on = value; }

            internal static Marquee On(RectTransform box, int roomDots, float pitch, int ring, Color on, Color dim, float speed, int heads, float tail, bool reverse)
            {
                var holder = Rect(box, "跑马灯", -ring * pitch, -ring * pitch, (roomDots + 2 * ring) * pitch, (roomDots + 2 * ring) * pitch);
                var m = holder.gameObject.AddComponent<Marquee>();
                int n = roomDots + 2 * ring, count = 4 * (n - 1);
                m.dots = new Image[count];
                for (int i = 0; i < count; i++)
                {
                    int k = reverse ? (count - i) % count : i, x, y;
                    if (k < n - 1) { x = k; y = 0; }
                    else if (k < 2 * (n - 1)) { x = n - 1; y = k - (n - 1); }
                    else if (k < 3 * (n - 1)) { x = n - 1 - (k - 2 * (n - 1)); y = n - 1; }
                    else { x = 0; y = n - 1 - (k - 3 * (n - 1)); }
                    m.dots[i] = Fill(holder, "灯", x * pitch, y * pitch, pitch, pitch, dim).GetComponent<Image>();
                }
                m.on = on; m.dim = dim; m.speed = speed; m.heads = heads; m.tail = tail;
                m.Update();
                return m;
            }

            /// Every dot lit at once for a moment, then the run goes on (the pick confirmed).
            internal void Burst() => burst = Time.unscaledTime;

            void Update()
            {
                if (dots == null) return;
                int count = dots.Length;
                float t = Time.unscaledTime, lit = burst >= 0 && t - burst < .45f ? 1f - (t - burst) / .45f : 0f;
                float head = t * speed;
                for (int i = 0; i < count; i++)
                {
                    float b = 0f;
                    for (int h = 0; h < heads; h++)
                    {
                        float behind = Mathf.Repeat(head + h * (float)count / heads - i, count);
                        if (behind < tail) b = Mathf.Max(b, 1f - behind / tail);
                    }
                    if (dots[i]) dots[i].color = Color.Lerp(Color.Lerp(dim, on, b), Color.white, lit);
                }
            }
        }

        /// The room being picked (issue 434): a pin bobbing over it and its floor pulsing, so it is told from the lit rooms at a glance.
        internal sealed class PickPin : MonoBehaviour
        {
            static readonly string[] Shape = { ".#####.", ".#####.", "#######", ".#####.", "..###..", "...#..." };
            RectTransform pin;
            Image floor;
            float pitch, top;
            Image[] dots;
            internal Color Lit;

            internal static PickPin On(RectTransform box, float pitch, Color on)
            {
                float room = box.sizeDelta.x;
                var holder = Rect(box, "目标", 0, 0, room, room);
                var p = holder.gameObject.AddComponent<PickPin>();
                pitch *= 2;   // two dots of the screen to one of the pin
                p.pitch = pitch; p.Lit = on;
                p.floor = Fill(holder, "底", 0, 0, room, room, Color.clear).GetComponent<Image>();
                float w = Shape[0].Length * pitch, h = Shape.Length * pitch;
                p.top = -h - pitch;
                p.pin = Rect(holder, "针", Mathf.Round((room - w) / 2 / pitch) * pitch, p.top, w, h);
                var rim = new Color32(12, 14, 12, 255);
                for (int pass = 0; pass < 2; pass++)
                    for (int y = 0; y < Shape.Length; y++)
                        for (int x = 0; x < Shape[y].Length; x++)
                            if (Shape[y][x] == '#')
                            {
                                if (pass == 0) Fill(p.pin, "边", (x - 1) * pitch, (y - 1) * pitch, 3 * pitch, 3 * pitch, rim);
                                else Fill(p.pin, "点", x * pitch, y * pitch, pitch, pitch, on);
                            }
                p.dots = System.Array.FindAll(p.pin.GetComponentsInChildren<Image>(), i => i.name == "点");
                p.Update();
                return p;
            }

            void Update()
            {
                if (dots == null) return;
                float t = Time.unscaledTime;
                int up = Mathf.RoundToInt(Mathf.PingPong(t * 5f, 2f));   // whole dots
                pin.anchoredPosition = new Vector2(pin.anchoredPosition.x, -(top - up * pitch));
                var c = Lit; c.a = .12f + .3f * (.5f + .5f * Mathf.Sin(t * 6f));
                floor.color = c;
                foreach (var d in dots) if (d) d.color = Lit;
            }
        }

        /// The way the party would go to a picked room, a run of dots from room centre to room centre flowing toward it
        /// (主创 12-21: 传送去哪要有明确提示).
        internal sealed class PathFlow : MonoBehaviour
        {
            readonly List<Image> dots = new();
            Color on, dim;
            float burst = -1;

            internal static PathFlow Lay(RectTransform area, List<Vector2> centres, float pitch, Color on, Color dim)
            {
                var holder = Rect(area, "去路", 0, 0, area.sizeDelta.x, area.sizeDelta.y);
                var f = holder.gameObject.AddComponent<PathFlow>();
                f.on = on; f.dim = dim;
                for (int k = 1; k < centres.Count; k++)
                {
                    Vector2 a = centres[k - 1], b = centres[k];
                    int steps = Mathf.Max(1, Mathf.RoundToInt((b - a).magnitude / pitch));
                    for (int i = k == 1 ? 0 : 1; i <= steps; i++)
                    {
                        var p = Vector2.Lerp(a, b, i / (float)steps);
                        float x = Mathf.Round(p.x / pitch) * pitch, y = Mathf.Round(p.y / pitch) * pitch;
                        f.dots.Add(Fill(holder, "路", x - pitch, y - pitch, 2 * pitch, 2 * pitch, dim).GetComponent<Image>());
                    }
                }
                f.Update();
                return f;
            }

            internal void Burst() => burst = Time.unscaledTime;

            void Update()
            {
                float t = Time.unscaledTime, lit = burst >= 0 && t - burst < .6f ? 1f - (t - burst) / .6f : 0f;
                for (int i = 0; i < dots.Count; i++)
                {
                    // dashes of three lit, three dark, flowing from here to the pick; the confirm sweeps a white light along
                    bool dash = Mathf.Repeat(i - t * 14f, 6f) < 3f;
                    float sweep = lit > 0 ? Mathf.Clamp01(1f - Mathf.Abs(i - (1f - lit) * dots.Count) / 6f) : 0f;
                    if (dots[i]) dots[i].color = Color.Lerp(dash ? on : dim, Color.white, Mathf.Max(sweep, lit * .5f));
                }
            }
        }
        static readonly Color Done = new Color32(110, 220, 160, 255);
        /// 迷宫变换: corridors a change opened and the 「可能已变」 mark (amber); a sealed room (red).
        internal static readonly Color Shifted = new Color32(255, 176, 64, 255);
        /// `hue` at brightness `b` (the screen's steps of light).
        static Color Lv(Color hue, float b) => new Color(Mathf.Min(1, hue.r * b), Mathf.Min(1, hue.g * b), Mathf.Min(1, hue.b * b), 1);

        // ---------------------------------------------------------------- dot-matrix room icons (主创: no words on the
        // screen, everything icons made of dots). 9 x 9 in four steps of light: '#' full, '+' 65 %, ':' 35 %, '.' off.
        // 战 (a plain fight) has none.
        static readonly Dictionary<string, string[]> Icons = new()
        {
            ["王"] = new[] { "..#####..", ".#######.", "##..#..##", "##..#..##", "####:####", ".###.###.", "..#####..", "..#+#+#..", "..+.+.+.." },   // skull
            ["挑"] = new[] { ".##...##.", ".##...##.", ".........", "##.....##", "##.....##", "...###...", "..#####..", ".#######.", "..#####.." },   // paw print (主创 12-22: the crossed blades read as a ×)
            ["宝"] = new[] { ".........", ".:#####:.", ":#.....#:", "#########", "#...#...#", "#..#+#..#", "#...#...#", "#########", "........." },   // chest
            ["商"] = new[] { "..:###:..", ".#:...:#.", ":#.....#:", "#..###..#", "#..#.#..#", "#..###..#", ":#.....#:", ".#:...:#.", "..:###:.." },   // coin
            ["趣"] = new[] { "....#....", "...#:#...", "...#:#...", "####:####", ".#:::::#.", "..#:::#..", ".#::#::#.", ".##...##.", ".#.....#." },   // star
            ["剧"] = new[] { ".........", ":#######:", "#.......#", "#.#.#.#.#", "#.......#", ":##:####:", "..##.....", "..#......", "........." },   // speech
            ["补"] = new[] { "...###...", "...:#:...", "...#.#...", "..#:.:#..", ".#.....#.", "#+++++++#", "#++#+#++#", ".#+++++#.", "..#####.." },   // potion bottle (第一百三十五段)
            ["固"] = new[] { "..:###:..", ".#.....#.", ":..###..:", "#.#...#.#", "#.#.#.#.#", "#.#...#.#", ":..###..:", ".#.....#.", "..:###:.." },   // target
            ["入"] = new[] { "....#....", "...#.#...", "..#.:.#..", ".#.:.:.#.", "#..:.:..#", "#.:...:.#", "#.:...:.#", "#########", "........." },   // tent
        };
        static readonly Dictionary<string, Texture2D> iconTextures = new();

        /// Each room type's own colour for its corner tag, apart from the crate qualities (白 绿 紫 橙), the current room's
        /// rose, the pick's white, the vote's gold and the seals' red (主创 12-22).
        static readonly Dictionary<string, Color> TagColours = new()
        {
            ["挑"] = new Color32(108, 146, 255, 255),   // cobalt
            ["宝"] = new Color32(214, 152, 92, 255),    // bronze
            ["商"] = new Color32(176, 228, 84, 255),    // lime
            ["趣"] = new Color32(236, 140, 226, 255),   // orchid
            ["剧"] = new Color32(86, 186, 226, 255),    // sea blue
            ["补"] = new Color32(255, 168, 140, 255),   // peach
            ["固"] = new Color32(186, 192, 210, 255),   // silver
            ["入"] = new Color32(226, 204, 150, 255),   // sand
        };

        /// Where a room's corner tag sits, in dots: its top right corner, inside the border (the bottom left holds the crate's
        /// colour, the top left the 「可能已变」 dots, the bottom right the mates). Null when the room is too small for one.
        static (int x, int y, int size)? CornerAt(int room) => room >= 24 ? (room - 10, 1, 9) : room >= 9 ? (room - 6, 1, 5) : null;

        /// The tags at five by five dots, for the rooms of the raised scope (twelve-odd dots a room): the colour says the
        /// type, the shape backs it up.
        static readonly Dictionary<string, string[]> Tags = new()
        {
            ["挑"] = new[] { "#.#.#", ".....", "#...#", ".###.", ".###." },   // paw
            ["宝"] = new[] { ".###.", "#####", "#.#.#", "#####", "....." },   // chest
            ["商"] = new[] { ".###.", "#...#", "#.#.#", "#...#", ".###." },   // coin
            ["趣"] = new[] { "..#..", "#####", ".###.", ".#.#.", "#...#" },   // star
            ["剧"] = new[] { "#####", "#...#", "#####", ".#...", "#...." },   // speech
            ["补"] = new[] { ".###.", "..#..", ".#.#.", "#####", ".###." },   // bottle
            ["固"] = new[] { "..#..", ".#.#.", "##.##", ".#.#.", "..#.." },   // sight
            ["入"] = new[] { "..#..", ".#.#.", "#...#", "#.#.#", "#####" },   // tent
        };
        static readonly Dictionary<string, Texture2D> tagTextures = new();
        static Texture2D TagTexture(string code, int size)
        {
            if (size == 9) return IconTexture(code);
            if (code == null || !Tags.TryGetValue(code, out var rows)) return null;
            if (!tagTextures.TryGetValue(code, out var tex) || !tex)
            {
                tex = new Texture2D(5, 5, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "scope-tag" };
                var px = new Color32[25];
                for (int r = 0; r < 5; r++)
                    for (int c = 0; c < 5; c++)
                        px[(4 - r) * 5 + c] = new Color32(255, 255, 255, (byte)(rows[r][c] == '#' ? 255 : 0));
                tex.SetPixels32(px);
                tex.Apply(false, true);
                tagTextures[code] = tex;
            }
            return tex;
        }

        /// A room's icon as a small tag in its corner, in the type's own colour, on the room's floor: the centre stays the road's.
        static RawImage Corner(RectTransform box, string code, int room, float pitch, Color plate, Color? color = null)
        {
            if (CornerAt(room) is not var (x, y, size) || TagTexture(code, size) is not { } tex) return null;
            Fill(box, "角标底", x * pitch, y * pitch, size * pitch, size * pitch, plate);
            var img = Rect(box, "角标", x * pitch, y * pitch, size * pitch, size * pitch).gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.texture = tex;
            img.color = color ?? (TagColours.TryGetValue(code, out var c) ? c : Paper);
            return img;
        }

        /// The room's icon, a dot a texel, as big as whole multiples of its 9 dots fit the room.
        static RawImage Icon(RectTransform box, string code, int room, float pitch, Color color, Color? plate = null)
        {
            if (room < 10 || IconTexture(code) is not { } tex) return null;
            int k = Mathf.Max(1, room / 14), size = 9 * k, at = (room - size) / 2;
            // the room's floor behind the icon: the road's arms stop at it (a crossroads around the icon, not through it)
            if (plate is { } under) Fill(box, "图标底", (at - 1) * pitch, (at - 1) * pitch, (size + 2) * pitch, (size + 2) * pitch, under);
            var img = Rect(box, "图标", at * pitch, at * pitch, size * pitch, size * pitch).gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.texture = tex;
            img.color = color;
            return img;
        }

        /// An icon's nine by nine dots in white (the room types, 笼, the gear slots), or null.
        internal static Texture2D IconTexture(string code)
        {
            if (code == null || !Icons.TryGetValue(code, out var rows)) return null;
            if (!iconTextures.TryGetValue(code, out var tex) || !tex)
            {
                tex = new Texture2D(9, 9, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "scope-icon" };
                var px = new Color32[81];
                for (int r = 0; r < 9; r++)
                    for (int c = 0; c < 9; c++)
                        px[(8 - r) * 9 + c] = new Color32(255, 255, 255, rows[r][c] switch { '#' => 255, '+' => 166, ':' => 90, _ => 0 });
                tex.SetPixels32(px);
                tex.Apply(false, true);
                iconTextures[code] = tex;
            }
            return tex;
        }

        static readonly Dictionary<int, Texture2D> dieTextures = new();
        /// A die's face (1–6) in nine by nine dots, the same dot-matrix way as the room icons: a faint rim, full pips.
        internal static Texture2D DieTexture(int face)
        {
            if (dieTextures.TryGetValue(face, out var tex) && tex) return tex;
            var pips = face switch
            {
                1 => new[] { (4, 4) },
                2 => new[] { (2, 6), (6, 2) },
                3 => new[] { (2, 6), (4, 4), (6, 2) },
                4 => new[] { (2, 2), (2, 6), (6, 2), (6, 6) },
                5 => new[] { (2, 2), (2, 6), (4, 4), (6, 2), (6, 6) },
                _ => new[] { (2, 2), (2, 6), (4, 2), (4, 6), (6, 2), (6, 6) },
            };
            tex = new Texture2D(9, 9, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "scope-die" };
            var px = new Color32[81];
            for (int r = 0; r < 9; r++)
                for (int c = 0; c < 9; c++)
                {
                    bool rim = (r == 0 || r == 8 || c == 0 || c == 8) && !((r == 0 || r == 8) && (c == 0 || c == 8));
                    px[(8 - r) * 9 + c] = rim ? new Color32(255, 226, 120, 200) : new Color32(0, 0, 0, 0);
                }
            foreach (var (r, c) in pips) px[(8 - r) * 9 + c] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply(false, true);
            dieTextures[face] = tex;
            return tex;
        }

        internal static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);
            return rt;
        }

        internal static RectTransform Fill(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var rt = Rect(parent, name, x, y, w, h);
            var g = rt.gameObject.AddComponent<Image>();
            g.raycastTarget = false;
            g.color = color;
            return rt;
        }

        internal static Text Caption(Transform parent, string value, int size, float x, float y, float w, float h, Color color,
            TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var label = Rect(parent, value, x, y, w, h).gameObject.AddComponent<Text>();
            label.font = UiSkin.Font;
            label.fontSize = Mathf.Max(8, size);
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.text = value;
            return label;
        }

        // ---------------------------------------------------------------- the device (主创 picked 横1, 2026-12-17)
        // ui-scope.png is a flat top-down PixelLab UI panel, 300 x 224; its screen is the dark rectangle at (28, 49),
        // 207 x 116. Drawn at whole-number scales only, so the pixels stay square.
        internal const float DevW = 300, DevH = 224;
        internal const float ScrX = 28, ScrY = 49, ScrW = 207, ScrH = 116;
        // ui-scope-side.png is the device's bottom side (主创 12-18: 「这个是立方体 有厚度」), 300 x 22; its dot strip is the
        // dark slot at (52, 6), 196 x 10. Held up (M) or on the menu's route page only the face shows (主创 12-18, 第一百三十三
        // 段: 「放大的时候 侧边不要和正面一起展示」); the side appears alone in the story close-up (ScopeCloseUp).
        internal const float SideY = 218, SideH = 22;
        internal const float StripX = 52, StripY = SideY + 6, StripW = 196, StripH = 10;
        internal static readonly Color Unlit = new Color32(10, 26, 24, 255);
        static readonly Color Glow = new Color32(150, 230, 200, 255);

        /// The 示波器 itself at `scale` times its pixels with its top-left at (x, y); `screen` is its screen, clipped.
        /// `raised`: the toggles and the dial stand the way they are turned when it is held up (M).
        internal static RectTransform Device(Transform parent, string name, float x, float y, float scale, bool raised, out RectTransform screen)
        {
            var dev = Rect(parent, name, x, y, DevW * scale, DevH * scale);
            var face = Rect(dev, "机身", 0, 0, DevW * scale, DevH * scale).gameObject.AddComponent<Image>();
            face.raycastTarget = false;
            face.sprite = Skin("ui-scope");
            if (!face.sprite) face.color = new Color32(60, 60, 56, 230);
            screen = Fill(dev, "屏", ScrX * scale, ScrY * scale, ScrW * scale, ScrH * scale, Unlit);
            screen.gameObject.AddComponent<RectMask2D>();
            dev.gameObject.AddComponent<ScopeDevice>().Build(scale, raised);
            return dev;
        }

        /// Hanging (主创: as UI the thumbnail needs no casing): `w` x `h` in a thin metal frame, the device's own steel and brass
        /// (主创 12-23: 「照着这个铜铁效果修改一下，还是细边」; corners round, not cut off). `px` is how many of the display's
        /// pixels a unit takes there: a dot is a whole number of them (2 at 1080p, 1 at 720p), and so the screen is whole dots on
        /// whole pixels. Messages flash by on its bottom rows, as on the device's side, and only then cover them.
        const int StripDots = 7;
        internal const float FrameRim = 7;   // ui-scope-frame*.png: a pixel a unit, larger than either screen and cut off between its corners; metal from the box's edge to the display's
        internal static Image Frame(Transform box)
        {
            var img = RuneArt.Over(box, "铁框", "ui-scope-frame", 1, Color.white);
            if (img) Reframe(img);
            return img;
        }
        /// The frame of the scope's level now (the green body has its own).
        internal static void Reframe(Image img) { img.sprite = Skin("ui-scope-frame"); img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 1; }
        /// The hanging display itself, inside its frame.
        internal const float SmallInner = 152 - 2 * FrameRim;
        internal static RectTransform Bare(RectTransform parent, string name, float x, float y, float w, float h, float px, Camera cam, out RectTransform screen, out float pitch)
        {
            var box = Rect(parent, name, x, y, w, h);
            bool framed = GameSprites.Get("ui-scope-frame");
            if (!framed) UiSkin.Apply(box.gameObject.AddComponent<Image>(), UiSkin.Look.Slot, .6f).raycastTarget = false;
            pitch = Mathf.Max(1, Mathf.FloorToInt(2 * px + .01f)) / px;
            Fill(box, "屏底", FrameRim - 2, FrameRim - 2, w - 2 * FrameRim + 4, h - 2 * FrameRim + 4, Unlit);
            float sw = Mathf.Floor((w - 2 * FrameRim) / pitch + .01f) * pitch, sh = Mathf.Floor((h - 2 * FrameRim) / pitch + .01f) * pitch;
            float left = (w - sw) / 2, top = (h - sh) / 2;
            Vector2 at = RectTransformUtility.WorldToScreenPoint(cam, box.TransformPoint(left, -top, 0));
            left += (Mathf.Round(at.x) - at.x) / px; top -= (Mathf.Round(at.y) - at.y) / px;
            screen = Fill(box, "屏", left, top, sw, sh, Unlit);
            screen.gameObject.AddComponent<RectMask2D>();
            var strip = Fill(box, "短信条", left, top + sh - StripDots * pitch, sw, StripDots * pitch, Unlit);
            strip.gameObject.AddComponent<RectMask2D>();
            strip.gameObject.AddComponent<ScopeStrip>().Build(pitch, pitch * px, over: true);
            Frame(box);
            return box;
        }

        /// What the screen shows (主创 12-18: 「整个显示屏都留给地图」; the messages move to a strip on the device's side).
        /// Hanging (full = false): the current room and the ring around it. Raised (full = true): the whole maze.
        /// `pitch`: the units a dot (the screen's size is whole dots).
        internal static void Screen(RectTransform screen, CampaignState s, bool full, bool hereCleared, float pitch, float dotPixels = 2)
        {
            var design = s.MazeDesign;
            int rows = design.grid.Length, cols = 0;
            foreach (var r in design.grid) cols = Mathf.Max(cols, r.Length);
            float w = screen.sizeDelta.x, h = screen.sizeDelta.y;
            int dw = Mathf.FloorToInt(w / pitch + .01f), dh = Mathf.FloorToInt(h / pitch + .01f);
            if (full)
            {
                int cell = Mathf.Max(4, Mathf.Min((dw - 4) / cols, (dh - 4) / rows));
                var area = Rect(screen, "迷宫", (dw - cols * cell) / 2 * pitch, (dh - rows * cell) / 2 * pitch, cols * cell * pitch, rows * cell * pitch);
                Draw(area, s, cell, pitch, labels: true, hereCleared);
            }
            else
            {   // three rooms across, the current one in the middle
                int cell = Mathf.Max(4, Mathf.RoundToInt(Mathf.Min(dw, dh) / 3.1f));
                var (r, cc) = MazeDeal.Parse(Here ?? s.MazeCell);
                var area = Rect(screen, "迷宫", (dw / 2 - cc * cell - cell / 2) * pitch, (dh / 2 - r * cell - cell / 2) * pitch,
                    cols * cell * pitch, rows * cell * pitch);
                Draw(area, s, cell, pitch, labels: false, hereCleared);
            }
            DotMask(screen, pitch, dotPixels);
        }

        /// The dots themselves: a dark gap on the right and bottom of every dot, over everything on the screen; unlit
        /// dots keep the screen's own faint green. A dot of one display pixel has no room for a gap.
        static readonly Dictionary<int, Texture2D> masks = new();
        internal static void DotMask(RectTransform screen, float pitch, float dotPixels = 2)
        {
            if (dotPixels < 1.5f) return;
            int p = Mathf.Max(2, Mathf.RoundToInt(pitch));
            byte dark = (byte)(p == 2 ? 80 : 235);   // half of a two-pixel dot is gap: a full one would put the lines out
            if (!masks.TryGetValue(p, out var tex) || !tex)
            {
                tex = new Texture2D(p, p, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = "scope-dots" };
                var px = new Color32[p * p];
                for (int y = 0; y < p; y++)   // texture rows run bottom up: row 0 is the dot's bottom edge
                    for (int x = 0; x < p; x++)
                        px[y * p + x] = x == p - 1 || y == 0 ? new Color32(2, 7, 7, dark) : new Color32(0, 0, 0, 0);
                tex.SetPixels32(px);
                tex.Apply(false, true);
                masks[p] = tex;
            }
            float w = screen.sizeDelta.x, h = screen.sizeDelta.y;
            var img = Rect(screen, "点阵", 0, 0, w, h).gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.texture = tex;
            img.uvRect = new UnityEngine.Rect(0, 0, w / pitch, h / pitch);
        }

        // ---------------------------------------------------------------- the message strip (ScopeNews): on the device's
        // bottom side since 12-18 (ScopeStrip), and the story close-up (ScopeCloseUp).
        internal static Color KindColor(ScopeNews.Kind kind) => kind switch
        {
            ScopeNews.Kind.Story => Paper,
            ScopeNews.Kind.Clue => Current,
            ScopeNews.Kind.Talk => MateDot,
            _ => Glow,
        };

        // A message as dot script: made-up 3 x 5 glyphs in words of 2-5 (the same seed, the same line), drawn into a
        // texture at 4 x 4 pixels a dot with 3 x 3 lit, so the screen shows square dots with gaps at any size.
        const int DotPx = 4;
        static readonly Dictionary<(uint, int), (Texture2D tex, int dots)> scripts = new();

        internal static Texture2D ScriptTexture(uint seed, int glyphs, out int dotsWide)
        {
            if (scripts.TryGetValue((seed, glyphs), out var known) && known.tex) { dotsWide = known.dots; return known.tex; }
            if (scripts.Count > 32) ForgetScripts();
            var rng = new MazeRng(seed == 0 ? 1u : seed);
            var lit = new List<(int x, int y)>();
            int cx = 0, left = glyphs;
            while (left > 0)
            {
                int word = Mathf.Min(left, 2 + (int)(rng.Next() * 4));
                for (int g = 0; g < word; g++, cx += 4)
                    for (int r = 0; r < 5; r++)
                        for (int c = 0; c < 3; c++)
                            if (rng.Next() < .5) lit.Add((cx + c, r));
                left -= word;
                if (left > 0) cx += 3;
            }
            dotsWide = Mathf.Max(1, cx - 1);
            var tex = new Texture2D(dotsWide * DotPx, 5 * DotPx, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "scope-script" };
            var px = new Color32[tex.width * tex.height];
            var on = new Color32(255, 255, 255, 255);
            foreach (var (x, y) in lit)
                for (int dy = 0; dy < DotPx - 1; dy++)
                    for (int dx = 0; dx < DotPx - 1; dx++)
                        px[((4 - y) * DotPx + 1 + dy) * tex.width + x * DotPx + dx] = on;
            tex.SetPixels32(px);
            tex.Apply(false, true);
            scripts[(seed, glyphs)] = (tex, dotsWide);
            return tex;
        }

        /// Drop the scripts of messages no longer in the log (they are not on any screen).
        static void ForgetScripts()
        {
            var keep = new HashSet<(uint, int)>();
            foreach (var item in ScopeNews.Items) keep.Add((item.Seed, item.Glyphs));
            var gone = new List<(uint, int)>();
            foreach (var key in scripts.Keys) if (!keep.Contains(key)) gone.Add(key);
            foreach (var key in gone) { if (scripts[key].tex) Object.Destroy(scripts[key].tex); scripts.Remove(key); }
        }

        /// The pause menu's route page in a maze chapter: the device raised, as with M.
        internal static RectTransform DrawPage(RectTransform parent, CampaignState s, bool hereCleared = false)
        {
            const float width = 916, height = 680;
            var panel = Rect(parent, "示波器", 0, 0, width, height);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            const float k = 2.8f;   // 840 x 627, the face alone (the menu draws this page half as big again)
            Device(panel, "设备", (width - DevW * k) / 2, (height - (DevH + AntennaRise) * k) / 2 + AntennaRise * k, k, raised: true, out var screen);
            var level = Object.FindFirstObjectByType<LevelDirector>();
            Here = level && level.ViewCell != s.MazeCell ? level.ViewCell : null;
            Mates = LanWorld.MateCells();
            Screen(screen, s, full: true, hereCleared, k);
            Here = null; Mates = new List<string>();
            return panel;
        }

    }

    /// The HUD's 示波器 (top right), rebuilt when the room loads; M (a gamepad's D-pad down) swaps it for the full view.
    /// Co-op: a player standing in another room than the party's picks a room on the raised scope and votes for it
    /// (主创 「不在这间房的人用示波器投」); its hero stands still meanwhile.
    internal sealed class MazeMiniMap : MonoBehaviour
    {
        RectTransform hud, small, big;
        LevelDirector level;
        bool drawnCleared;
        static MazeMiniMap shown;

        internal static void Attach(RectTransform hud, LevelDirector level)
        {
            var s = CampaignState.Current;
            if (!s.UsesMaze || s.restingAtCamp) return;
            var map = hud.gameObject.AddComponent<MazeMiniMap>();
            map.hud = hud; map.level = level;
            shown = map;
            map.Build(s);
            Announce(s);
        }

        void OnDestroy() { if (shown == this) shown = null; }

        /// What a room says on the strip as it loads: the chapter's broadcast in its entry room, a story room's message.
        /// Once each per run, however often the room is loaded.
        static void Announce(CampaignState s)
        {
            var c = Campaign.Chapter(s.chapter);
            string run = s.mazeSeed + ":" + s.playthrough + ":" + s.chapter;
            if (s.MazeCell == s.MazeEntry && s.mazeCleared.Count == 0)
                ScopeNews.PostOnce(run, ScopeNews.Kind.Broadcast, $"第 {s.chapter} 章 {c?.place}");
            if (s.MazeCode(s.MazeCell) == "剧" && !s.MazeIsCleared(s.MazeCell))   // 主创: its close-up opens the first time in
                ScopeNews.PostStory(run + ":" + s.MazeCell, $"{c?.name} 的剧情消息", opensItself: true);
        }

        // hanging at the top right, level with the block at the top left and as far from the edge (主创 12-20; the book stands beside
        // it); raised to the middle at four times. The shape is the one it had when it was bigger.
        const float BigScale = 4, SmallH = LevelHud.BlockHeight, SmallW = 152;
        Vector2 SmallAt => new(1920 - LevelHud.BlockEdge - SmallW, LevelHud.BlockTop - lift);
        /// Where the book (可研习, LevelHud) puts its right side: left of the device, in the same row, a gap between.
        internal float BookRight => SmallAt.x - 12f;
        float lift;   // LevelHud.BlockLift as drawn
        LevelHud levelHud;
        float Lift => levelHud ? levelHud.BlockLift : 0;
        Rect smallScreen;   // of the hanging one, on the HUD
        float drawnPx;
        Camera HudCamera => hud.GetComponentInParent<Canvas>() is { } canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        /// The display's pixels a HUD unit takes now.
        float UnitPx()
        {
            var cam = HudCamera;
            float px = (RectTransformUtility.WorldToScreenPoint(cam, hud.TransformPoint(100, 0, 0)) - RectTransformUtility.WorldToScreenPoint(cam, hud.TransformPoint(0, 0, 0))).x / 100;
            return px > .05f ? px : 1;
        }
        /// Where the raised device starts its flight: shrunk so its screen lies on the hanging screen.
        float FlyScale => smallScreen.width / (MazeMapView.ScrW * BigScale);
        Vector2 FlyFrom => smallScreen.position - new Vector2(MazeMapView.ScrX, MazeMapView.ScrY) * BigScale * FlyScale;
        static Vector2 BigAt => new((1920 - MazeMapView.DevW * BigScale) / 2,
            Mathf.Min((1080 - (BigH + MazeMapView.AntennaRise) * BigScale) / 2 + MazeMapView.AntennaRise * BigScale,
                1080 - BigH * BigScale - 4));   // with the side below, the long antenna's tip rather than the side leaves the screen
        // in co-op the side with the message screen is stacked under the face (主创 12-22; ScopeBoard)
        static float BigH => LanSession.Active ? MazeMapView.SideY + ScopeBoard.SideGap + ScopeBoard.SideH : MazeMapView.DevH;
        ScopeBoard board;
        float raiseT = -1;   // >= 0 while the device flies up or down
        bool raising;

        string drawnView;
        /// The view cell and the teammates' cells this machine draws (co-op), as one string to notice a change.
        /// Also the maze's changes and used triggers so far, and the scope's level (示波器升级: what it sees and marks).
        string ViewKey() => level && CampaignState.Current.UsesMaze ? level.ViewCell + "|" + string.Join(";", LanWorld.MateCells()) +
            "|" + CampaignState.Current.Layout.shifts + "|" + CampaignState.Current.Layout.used.Count +
            "|" + ScopeUpgrade.Level + "|" + CampLevels.Level + "|" + GearMaze.ViewKey(CampaignState.Current) : "";

        /// Draw again now (the dev reveal).
        internal void Rebuild() => Build(CampaignState.Current);
        /// The raised device, for the checks.
        internal RectTransform Big => big;

        void Build(CampaignState s)
        {
            bool full = Full;
            drawnView = ViewKey();
            var s0 = CampaignState.Current;
            MazeMapView.Here = level && s0.UsesMaze && level.ViewCell != s0.MazeCell ? level.ViewCell : null;
            MazeMapView.Mates = LanWorld.MateCells();
            if (small) Destroy(small.gameObject);
            if (big) Destroy(big.gameObject);
            drawnCleared = level && level.Cleared;
            if (!levelHud) hud.TryGetComponent(out levelHud);
            lift = Lift;
            bool playing = doorCast == CastPhase.Play;
            MazeMapView.CastOpened = playing ? new HashSet<string>(castOpened) : new HashSet<string>();
            MazeMapView.CastShut = playing ? new HashSet<string>(castShut) : new HashSet<string>();
            small = MazeMapView.Bare(hud, "示波器缩略", SmallAt.x, SmallAt.y, SmallW, SmallH, drawnPx = UnitPx(), HudCamera, out var screen, out float pitch);
            smallScreen = new Rect(SmallAt.x + screen.anchoredPosition.x, SmallAt.y - screen.anchoredPosition.y, screen.sizeDelta.x, screen.sizeDelta.y);
            MazeMapView.Screen(screen, s, full: false, drawnCleared, pitch, pitch * drawnPx);
            big = MazeMapView.Device(hud, "示波器全景", BigAt.x, BigAt.y, BigScale, true, out var bigScreen);
            if (LanSession.Active)
            {
                if (!board) board = ScopeBoard.Attach(hud, level);
                board.Mount(big, BigScale);
            }
            MazeMapView.Screen(bigScreen, s, full: true, drawnCleared, BigScale);
            MazeMapView.Here = null; MazeMapView.Mates = new List<string>();
            MazeMapView.CastOpened = new HashSet<string>(); MazeMapView.CastShut = new HashSet<string>();
            strokes.Clear(); fades.Clear();
            if (playing)
                foreach (var root in new[] { small, big })
                {
                    var list = new List<Image>();
                    foreach (var g in root.GetComponentsInChildren<Image>(true))
                    {
                        if (g.name == MazeMapView.StrokeName) list.Add(g);
                        else if (g.name == MazeMapView.FadeName) fades.Add((g, g.color));
                    }
                    if (list.Count > 0) strokes.Add(list);
                }
            big.gameObject.SetActive(full);
            small.gameObject.SetActive(!full);
            cellImages.Clear(); blinking.Clear(); bigCells.Clear();
            foreach (var root in new[] { small, big })
                foreach (var g in root.GetComponentsInChildren<Image>(true))
                    if (g.name.Contains(","))
                    {
                        if (!cellImages.TryGetValue(g.name, out var l)) cellImages[g.name] = l = new List<Image>();
                        l.Add(g);
                        if (root == big) bigCells.TryAdd(g.name, (RectTransform)g.transform);
                    }
            cursorFrame = voteFrame = null;   // they hung on the old device's cells
            routeFor = null; route = null; pickRun = null; hereRun = null;
        }

        // the co-op door vote on the screen (主创 第六十三段 「投票读秒也在这上面显示」): the room a door being voted for
        // leads to blinks, faster as the door reads to its end
        static readonly Color VoteBlink = new Color32(255, 226, 120, 255);
        readonly Dictionary<string, List<Image>> cellImages = new();
        readonly Dictionary<Image, Color> blinking = new();
        void ShowVote()
        {
            foreach (var (img, col) in blinking) if (img) img.color = col;
            blinking.Clear();
            for (int i = 0; i < stripes.Count; i++) if (stripes[i]) stripes[i].enabled = false;
            var s = CampaignState.Current;
            if (MazeFlood.Voting)
            {   // the flood vote: rooms someone voted for blink, faster the more votes they have
                foreach (var cell in MazeFlood.Targets)
                {
                    int n = MazeFlood.VotesFor(cell);
                    if (n <= 0 || !cellImages.TryGetValue(cell, out var lit)) continue;
                    bool blink = Mathf.Repeat(Time.unscaledTime * (2.5f + 3f * n), 1f) < .5f;
                    foreach (var img in lit) { if (!img) continue; blinking[img] = img.color; if (blink) img.color = VoteBlink; }
                }
                return;
            }
            var v = level ? level.ShownVote : null;
            Dice(v != null && v.Any && s.UsesMaze ? v : null);
            if (v == null || !v.Any || !s.UsesMaze) return;
            for (int i = 0; i < MazeVote.Slots; i++)
            {
                if (v.Voters[i] <= 0 || v.Target[i] == null || !cellImages.TryGetValue(v.Target[i], out var images)) continue;
                float p = Mathf.Clamp01(v.Progress[i]);
                float beat = Time.unscaledTime * (2.5f + 9f * p);
                bool on = Mathf.Repeat(beat, 1f) < .5f;
                // in the voters' own colours, side by side in the room (主创 12-22: 「四个玩家要有对应的颜色区分」)
                var lit = VoteBlink;
                voters.Clear();
                for (int seat = 0; seat < 4; seat++) if (v.Votes(seat) && v.BySeat[seat] == i) voters.Add(ScopeVoteLine.SeatPaint(seat));
                if (voters.Count > 0) lit = voters[0];
                if (on && voters.Count > 1) Stripes(images);
                foreach (var img in images)
                {
                    if (!img) continue;
                    blinking[img] = img.color;
                    if (on) img.color = lit;
                }
            }
        }

        readonly List<Color> voters = new();
        readonly List<Image> stripes = new();
        /// The room's drawn squares (each screen's inner one) cut into as many upright bands as it has voters.
        void Stripes(List<Image> images)
        {
            stripes.RemoveAll(x => !x);
            foreach (var img in images)
            {
                if (!img || cellImages.TryGetValue(img.transform.parent.name, out var same) && same == images) continue;   // the outer square
                float w = img.rectTransform.sizeDelta.x, h = img.rectTransform.sizeDelta.y;
                for (int n = 0; n < voters.Count; n++)
                {
                    var band = stripes.Find(x => x.transform.parent == img.transform && x.name == "票色" + n);
                    if (!band) stripes.Add(band = MazeMapView.Fill(img.transform, "票色" + n, 0, 0, 0, 0, Color.clear).GetComponent<Image>());
                    float from = Mathf.Round(w * n / voters.Count), to = Mathf.Round(w * (n + 1) / voters.Count);
                    band.rectTransform.anchoredPosition = new Vector2(from, 0);
                    band.rectTransform.sizeDelta = new Vector2(to - from, h);
                    band.transform.SetAsLastSibling();
                    band.color = voters[n]; band.enabled = true;
                }
            }
        }

        // 主创 12-22: 「数字的表意还是可以的。读秒的时候，可以在示波器上目标框框用色子 54321 切换来读秒。」 Each room a vote
        // reads for shows a die in its middle, the seconds left as its face (a lone voter's 5 s start at 5), a beat a
        // face; when the last face runs out the departure's white light sweeps the way.
        readonly Dictionary<string, (RawImage die, int face)> dice = new();   // the die hangs over the map (over the way's dashes and the vote's blink), its plate as its parent
        void Dice(MazeVote v)
        {
            var live = new HashSet<string>();
            if (v != null && Full)
                for (int i = 0; i < MazeVote.Slots; i++)
                {
                    if (v.Voters[i] <= 0 || v.Target[i] == null || !bigCells.TryGetValue(v.Target[i], out var box) || !box) continue;
                    string cell = v.Target[i];
                    live.Add(cell);
                    int face = Mathf.Clamp(Mathf.CeilToInt(v.Left(i) - .001f), 1, 6);
                    if (!dice.TryGetValue(cell, out var d) || !d.die)
                    {
                        int dots = Mathf.RoundToInt(box.sizeDelta.x / BigScale), k = Mathf.Max(1, dots / 14), size = 9 * k, at = (dots - size) / 2;
                        var plate = MazeMapView.Fill(box.parent, "骰底", box.anchoredPosition.x + (at - 1) * BigScale, -box.anchoredPosition.y + (at - 1) * BigScale,
                            (size + 2) * BigScale, (size + 2) * BigScale, MazeMapView.Unlit);
                        var img = MazeMapView.Rect(plate, "骰", BigScale, BigScale, size * BigScale, size * BigScale).gameObject.AddComponent<RawImage>();
                        img.raycastTarget = false; img.color = Color.white;
                        d = (img, 0);
                    }
                    d.die.transform.parent.SetAsLastSibling();
                    if (d.face != face) { d.die.texture = MazeMapView.DieTexture(face); if (d.face != 0) GameAudio.Play(GameAudio.Cue.UiPage); d.face = face; }
                    dice[cell] = d;
                }
            var gone = new List<string>();
            foreach (var (cell, d) in dice)
                if (!live.Contains(cell))
                {
                    if (d.die) Destroy(d.die.transform.parent.gameObject);
                    if (d.face == 1 && v == null) { Depart(); JiayiAnswers(0f); }   // read to the end: off it goes, on every machine
                    gone.Add(cell);
                }
            foreach (var cell in gone) dice.Remove(cell);
        }

        internal bool Full => big && big.gameObject.activeSelf && (raiseT < 0 || raising);

        // ---------------------------------------------------------------- 迷宫变换's broadcast (主创 12-17 甲: the fight goes on;
        // the scope's corner grows into a small window for 2–3 s, blinks what changed, with the chapter's sound)
        const float CastHold = 2.4f, CastTurn = .25f, CastScale = 4f;
        float castT = -1, castHold = CastHold;
        List<string> castCells = new();

        // 迷宫变化's broadcast (主创 12-17 第十二段 「插入式的动画」; 12-22 第一百五十五段): the scope rises to the middle of the
        // screen for about two seconds; the corridor that shut goes dark, the one that opened is drawn in one stroke; then
        // it hangs back. The game goes on under it and nobody is held. No words.
        enum CastPhase { None, Wait, Play }
        const float DoorCastSeconds = 2.2f, FadeFrom = .3f, FadeTo = .9f, StrokeFrom = .55f, StrokeTo = 1.5f;
        CastPhase doorCast;
        float doorCastT, doorCastWait;
        bool doorCastRaised;
        List<string> castOpened = new(), castShut = new();
        readonly List<List<Image>> strokes = new();
        readonly List<(Image img, Color lit)> fades = new();

        /// The maze just changed (this machine's host, or the snapshot that brought it): play the broadcast, `after`
        /// seconds from now (the door in the room and the camera's look at it come first).
        internal static void Broadcast(CampaignState s, float after = 0f)
        {
            var layout = s.Layout;
            // 第 1 章's doors have their own sounds (DoorShift); the other chapters keep the warning toll until theirs come
            if (!DoorShift.HasSound(s.chapter)) GameAudio.Play(GameAudio.Cue.BossWarn);
            Broadcasts++;
            if (!shown) return;
            shown.castOpened = new List<string>(layout.lastOpened);
            shown.castShut = new List<string>(layout.lastShut);
            shown.doorCast = CastPhase.Wait;
            shown.doorCastWait = Mathf.Max(0f, after);
        }

        /// How many broadcasts this machine has played since it started (the checks).
        internal static int Broadcasts { get; private set; }

        void DoorCast()
        {
            float dt = Time.unscaledDeltaTime;
            if (doorCast == CastPhase.Wait)
            {
                if ((doorCastWait -= dt) > 0f || raiseT >= 0 || castT >= 0) return;
                doorCast = CastPhase.Play;
                doorCastT = 0f;
                Build(CampaignState.Current);
                // raised by itself unless the player holds it up already, or something else has the screen
                doorCastRaised = !Full && !LanMenu.BlocksInput && !ScopeCloseUp.IsOpen && !MazeFlood.Voting;
                if (doorCastRaised) Toggle();
                ScopeDevice.Outside(DoorCastSeconds);   // the blue lamp: this came from outside
                return;
            }
            doorCastT += dt;
            float fade = Mathf.InverseLerp(FadeFrom, FadeTo, doorCastT), stroke = Mathf.InverseLerp(StrokeFrom, StrokeTo, doorCastT);
            foreach (var (img, lit) in fades)
                if (img) img.color = Color.Lerp(lit, MazeMapView.Unlit, fade < 1f && Mathf.Repeat(doorCastT * 6f, 1f) < .35f ? 1f : fade * .85f);
            foreach (var list in strokes)
            {
                int on = Mathf.CeilToInt(stroke * list.Count);
                for (int i = 0; i < list.Count; i++) if (list[i]) list[i].enabled = i < on;
            }
            if (doorCastT < DoorCastSeconds || raiseT >= 0) return;
            doorCast = CastPhase.None;
            Build(CampaignState.Current);
            if (doorCastRaised && Full) Toggle();
            doorCastRaised = false;
        }

        /// 日影神谕 (chapter 6, MazeMind): the corner grows into the broadcast window and a spot of sunlight passes over
        /// these rooms, a beat each, and stays on the last.
        internal static void Sun(List<string> path)
        {
            if (!shown || !shown.small || shown.Full || path.Count == 0) return;
            shown.sunPath = path;
            shown.castCells = new List<string>();
            shown.castHold = SunBeat * path.Count + .6f;
            shown.castT = 0;
        }
        const float SunBeat = .45f;
        static readonly Color SunSpot = new Color32(255, 236, 160, 255);
        List<string> sunPath;

        /// 黑拳台 (chapter 2, MazeBout): the corner grows into the broadcast window and shows the bout on its screen.
        internal static void Bout(bool redWins)
        {
            if (!shown || !shown.small || shown.Full) return;
            shown.castCells = new List<string>();
            shown.castHold = ScopeBout.Seconds;
            shown.castT = 0;
            ScopeBout.Play(shown.small.Find("屏") as RectTransform, shown.level, redWins);
        }

        /// The broadcast is on (LanPlaytest, the shift check).
        internal static bool Casting => shown && (shown.castT >= 0 || shown.doorCast != CastPhase.None);

        void Cast()
        {
            castT += Time.unscaledDeltaTime;
            float total = CastTurn * 2 + castHold;
            float u = castT < CastTurn ? castT / CastTurn : castT > total - CastTurn ? (total - castT) / CastTurn : 1;
            u = Mathf.Clamp01(u); u = 1 - (1 - u) * (1 - u);
            float k = Mathf.Lerp(1, CastScale, u);
            if (small)
            {   // grows out of its top right corner, which stays where it hangs
                small.localScale = new Vector3(k, k, 1);
                small.anchoredPosition = new Vector2(SmallAt.x + SmallW - SmallW * k, -SmallAt.y);
            }
            if (sunPath != null)
            {   // the sun spot: one room at a time, then it stays on the last
                int at = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(0, castT - CastTurn) / SunBeat), 0, sunPath.Count - 1);
                if (cellImages.TryGetValue(sunPath[at], out var lit))
                    foreach (var img in lit) { if (!img || blinking.ContainsKey(img)) continue; blinking[img] = img.color; img.color = SunSpot; }
            }
            bool on = Mathf.Repeat(castT * 4f, 1f) < .5f;
            if (on)
                foreach (var cell in castCells)
                    if (cellImages.TryGetValue(cell, out var images))
                        foreach (var img in images)
                        {
                            if (!img || blinking.ContainsKey(img)) continue;
                            blinking[img] = img.color;
                            img.color = MazeMapView.Shifted;
                        }
            if (castT < total) return;
            castT = -1;
            sunPath = null;
            if (small) { small.localScale = Vector3.one; small.anchoredPosition = new Vector2(SmallAt.x, -SmallAt.y); }
        }

        void Update()
        {
            var s = CampaignState.Current;
            // the room was cleared: its doors are open, so the rooms behind them show
            // (not once a fall has left the maze: the device stays as it was until the scene goes)
            if (level && s.UsesMaze && (level.Cleared != drawnCleared || ViewKey() != drawnView || castT < 0 && (Mathf.Abs(UnitPx() - drawnPx) > .001f || Mathf.Abs(Lift - lift) > .01f)) && raiseT < 0)
                Build(s);
            ShowVote();
            TickJiayi();
            TickMates();
            if (castT >= 0) Cast();
            if (doorCast != CastPhase.None) DoorCast();
            var kb = Keyboard.current; var gp = Gamepad.current;
            bool menus = LanMenu.BlocksInput;
            bool wasSteering = steering;
            // 第 3 章水位警报: the vote raises the device by itself, and lowers it again when it ends
            if (MazeFlood.Voting && !floodRaised && !Full && raiseT < 0 && !ScopeCloseUp.IsOpen) { floodRaised = true; Toggle(); }
            else if (!MazeFlood.Voting && floodRaised) { floodRaised = false; if (Full && raiseT < 0) Toggle(); }
            bool may = Full && !menus && s.UsesMaze && level && !MazeFlood.Voting && !(doorCast == CastPhase.Play && doorCastRaised), travels = may && level.ScopeTravels;
            goes = travels ? s.MazeScopeTargets() : NoRooms;
            if (!LanSession.Active && goes.Count == 0) travels = false;   // solo, nowhere to go back to yet: the hero is not held
            bool voting = MazeFlood.Voting || travels;
            // 空白支票: pick a room and write it. Solo J does it, for a room the hero cannot go to at once; in co-op J votes, so
            // the cheque has a key of its own (K / pad X), in the party's cleared room
            cheque = may && level.Cleared && GearMaze.CanWrite(s) && LanWorld.PartyRoomShown && GearMaze.ChequeRooms(s).Count > 0;
            steering = Full && !menus && s.UsesMaze && (voting || cheque);
            HoldHero(steering);
            if (!menus)
            {
                // D-pad down raises and lowers it; while a room is being picked, the D-pad and stick move the pick and B lowers it
                bool toggle = KeyBinds.Down(GameKey.Map, pad: false) ||
                    (steering ? gp?.buttonEast.wasPressedThisFrame == true : KeyBinds.Down(GameKey.Map, kb: false));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (DevKey == "m") { toggle = true; DevKey = null; }
#endif
                // the story close-up: M (or B) closes it; a waiting story message opens it by itself (a story room's first
                // entry) or on M while the device hangs
                bool closeUp = ScopeCloseUp.IsOpen;
                if (closeUp)
                {
                    if (toggle || gp?.buttonEast.wasPressedThisFrame == true) ScopeCloseUp.CloseOpen();
                    toggle = false;
                }
                else if (ScopeNews.StoryWaiting is ScopeNews.Item story && !Full && raiseT < 0 && (ScopeNews.StoryOpensItself || toggle))
                {
                    ScopeNews.StoryShown();
                    ScopeCloseUp.Open(hud, story);
                    toggle = false;
                }
                if (toggle) { Toggle(); steering = false; doorCastRaised = false; ScopeDevice.Local(ScopeDevice.Tap); }   // the player's own hand: the broadcast no longer lowers it
                else if (steering) Steer(s, kb, gp);
            }
            if (wasSteering && !steering) LanWorld.SetScopeVote(null);   // lowered (or a menu opened): as stepping out of a door
            DrawPick();
            if (raiseT >= 0) Fly();
            if (board) board.Tick(small && small.gameObject.activeSelf   // under the map's screen, also while a broadcast enlarges that
                ? new Vector2(SmallAt.x, -small.anchoredPosition.y + SmallH * small.localScale.y) : null);
        }

        /// Raise the device to the middle of the screen, or hang it back (M; the dev action scope): the big one flies
        /// out of the small one's place, its switches and dial turning on the way.
        internal void Toggle()
        {
            raising = !Full;
            raiseT = 0;
            big.gameObject.SetActive(true);
            small.gameObject.SetActive(false);
            big.GetComponent<ScopeDevice>().Turn(raising, .22f);
            Fly();
        }

        void Fly()
        {
            raiseT += Time.unscaledDeltaTime / .22f;
            float t = Mathf.Clamp01(raiseT), e = 1 - (1 - t) * (1 - t);
            float u = raising ? e : 1 - e;   // 0 = hanging, 1 = raised
            float scale = Mathf.Lerp(FlyScale, 1, u);
            big.localScale = new Vector3(scale, scale, 1);
            var at = Vector2.Lerp(FlyFrom, BigAt, u);
            big.anchoredPosition = new Vector2(at.x, -at.y);
            if (t < 1) return;
            raiseT = -1;
            big.localScale = Vector3.one;
            big.anchoredPosition = new Vector2(BigAt.x, -BigAt.y);
            big.gameObject.SetActive(raising);
            small.gameObject.SetActive(!raising);
        }

        // ---------------------------------------------------------------- the pick on the scope: solo goes there, co-op votes
        /// This machine's player is picking a room on the raised scope (LevelDirector.ScopeTravels): its hero stands still.
        internal static bool Steering => shown && shown.steering;
        /// The scope on this machine's HUD (LanPlaytest raises it and picks a room as a player would).
        internal static MazeMiniMap Shown => shown;
        bool steering, floodRaised;
        string pick;
        static readonly List<string> NoRooms = new();
        /// The rooms this player may go to (solo) or vote for (co-op) from the scope now.
        List<string> goes = NoRooms;
        /// The pick is a room the cheque would open a corridor to, not one to go to.
        bool ChequePick => cheque && !LanSession.Active && !goes.Contains(pick);
        /// Co-op: the cheque is written with its own key, whatever J does with the pick.
        bool ChequeKey => cheque && LanSession.Active;
        RectTransform cursorFrame, voteFrame;
        RectTransform keyRow, floodTrack;
        Image floodFill;
        string keyRowSet;
        readonly Dictionary<string, RectTransform> bigCells = new();

        /// 触屏: a finger at `at` (screen pixels) is the scope's: true where it raises the small one or puts the big one away. On a room of
        /// the raised scope it picks that room, and on the pick again it says yes.
        internal static bool TouchAt(Vector2 at)
        {
            if (ScopeCloseUp.IsOpen) return true;
            if (!shown || LanMenu.BlocksInput || shown.raiseT >= 0) return false;
            bool On(RectTransform t, float more = 0f) => t && t.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(t, at, shown.HudCamera, Vector4.one * -more);
            if (!shown.Full) return On(shown.small, 14f);
            if (shown.steering)
                foreach (var cell in shown.bigCells)
                    if (On(cell.Value)) { shown.touched = cell.Key; return false; }
            return shown.steering ? !On(shown.big) : On(shown.big);
        }
        string touched;

        static bool Hit(GameKey key) => KeyBinds.Down(key, pad: false);
        static bool Hit(UnityEngine.InputSystem.Controls.ButtonControl b) => b != null && b.wasPressedThisFrame;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// A key for the raised scope's pick, pressed by the dev action scopekey (left, right, up, down, j) or "m".
        internal static string DevKey;
        internal string DevState => $"raised {Full} steering {steering} pick {pick ?? "-"} goes {string.Join(" ", goes)} amber {ScopeDevice.LocalLit} blue {ScopeDevice.OutsideLit} 迦翌 {JiayiAnswered}";
#endif

        void Steer(CampaignState s, Keyboard kb, Gamepad gp)
        {
            bool flood = MazeFlood.Voting;
            // 空白支票: the rooms beside this one a door could open toward, with the rooms to go to
            var chequeRooms = cheque ? GearMaze.ChequeRooms(s) : NoRooms;
            var targets = flood ? new List<string>(MazeFlood.Targets) : goes;
            if (!flood && chequeRooms.Count > 0) { targets = new List<string>(goes); foreach (var c in chequeRooms) if (!targets.Contains(c)) targets.Add(c); }
            if (targets.Count == 0) { pick = null; return; }
            string voted = flood ? MazeFlood.Mine : LanWorld.ScopeVote;
            if (pick == null || !targets.Contains(pick)) pick = voted ?? Nearest(targets, level.ViewCell);
            int dr = 0, dc = 0;
            if (Hit(kb?.leftArrowKey) || Hit(GameKey.Left) || Hit(gp?.leftStick.left) || Hit(gp?.dpad.left)) dc = -1;
            else if (Hit(kb?.rightArrowKey) || Hit(GameKey.Right) || Hit(gp?.leftStick.right) || Hit(gp?.dpad.right)) dc = 1;
            else if (Hit(kb?.upArrowKey) || Hit(GameKey.Up) || Hit(gp?.leftStick.up)) dr = -1;
            else if (Hit(kb?.downArrowKey) || Hit(GameKey.Down) || Hit(gp?.leftStick.down) || Hit(gp?.dpad.down)) dr = 1;
            bool confirm = Hit(GameKey.Fire) || Hit(kb?.enterKey) || Hit(kb?.numpadEnterKey) || Hit(kb?.spaceKey) || Hit(gp?.buttonSouth);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DevKey != null)
            {   // DevApi scopekey: a key as the player's hand would press it
                switch (DevKey) { case "left": dc = -1; break; case "right": dc = 1; break; case "up": dr = -1; break; case "down": dr = 1; break; case "j": confirm = true; break; }
                DevKey = null;
            }
#endif
            if (touched != null)
            {
                if (touched == pick) confirm = true;
                else if (targets.Contains(touched)) { pick = touched; ScopeDevice.Local(ScopeDevice.Tap); }
                touched = null;
            }
            if (dr != 0 || dc != 0) { pick = Step(targets, pick, dr, dc); ScopeDevice.Local(ScopeDevice.Tap); }
            if (ChequeKey && (Hit(GameKey.Melee) || Hit(gp?.buttonWest)))
            {   // toward the pick when a door can open there, else toward the nearest room one can
                GearMaze.Act(chequeRooms.Contains(pick) || chequeRooms.Count == 0 ? pick : Nearest(chequeRooms, level.ViewCell));
                ScopeDevice.Local(ScopeDevice.Tap);
                Depart();
                return;
            }
            if (confirm)
            {
                ScopeDevice.Local(ChequePick ? ScopeDevice.Tap : ScopeDevice.Confirm);
                if (flood) MazeFlood.Cast(voted == pick ? null : pick);
                else if (ChequePick) { GearMaze.Act(pick); Struck(); }
                else if (!LanSession.Active) { if (level.ScopeTravel(pick)) { Depart(); JiayiAnswers(ScopeDevice.Confirm); } return; }
                else if (!goes.Contains(pick)) return;   // co-op: an open room, picked for the cheque, is not voted for
                else LanWorld.SetScopeVote(voted == pick ? null : pick);
                if (voted != pick) { if (flood || ChequePick) Depart(); else Struck(); }   // a door vote's sweep waits for its dice
            }
        }

        // ---- 去哪 (主创 12-21: 传送要有明确的目的地提示): the way there flows from the room this player stands in to the pick,
        // and a white light runs round the pick the other way, faster than the current room's (gold once voted for)
        string routeFor;
        MazeMapView.PathFlow route;
        MazeMapView.Marquee pickRun, hereRun;
        MazeMapView.PickPin pickPin;

        float departAt = -10;

        void DrawRoute(string cell, bool voted)
        {
            if (cell == null && Time.unscaledTime - departAt < .6f) return;   // the departure's light plays out (a cheque ends the pick)
            if (cell != routeFor)
            {
                if (route) Destroy(route.gameObject);
                if (pickRun) Destroy(pickRun.gameObject);
                if (pickPin) Destroy(pickPin.gameObject);
                route = null; pickRun = null; pickPin = null; hereRun = null;
                routeFor = cell;
                if (cell != null && bigCells.TryGetValue(cell, out var box) && box)
                {
                    var s = CampaignState.Current;
                    string from = level ? level.ViewCell : s.MazeCell;
                    var centres = new List<Vector2>();
                    foreach (var step in Route(s, from, cell))
                        if (bigCells.TryGetValue(step, out var b) && b)
                            centres.Add(new Vector2(b.anchoredPosition.x + b.sizeDelta.x / 2, -b.anchoredPosition.y + b.sizeDelta.y / 2));
                    if (centres.Count >= 2)
                    {
                        route = MazeMapView.PathFlow.Lay((RectTransform)box.parent, centres, BigScale, Color.white, new Color(1, 1, 1, .18f));
                        route.transform.SetAsLastSibling();
                    }
                    int dots = Mathf.RoundToInt(box.sizeDelta.x / BigScale);
                    pickRun = MazeMapView.Marquee.On(box, dots, BigScale, 2, Color.white, new Color(1, 1, 1, .15f), 44f, 4, 4, true);
                    pickPin = MazeMapView.PickPin.On(box, BigScale, Color.white);
                    box.SetAsLastSibling();   // the pin over its neighbours
                    if (bigCells.TryGetValue(from, out var hereBox) && hereBox) hereRun = hereBox.GetComponentInChildren<MazeMapView.Marquee>();
                }
            }
            if (pickRun) pickRun.Lit = voted ? VoteBlink : Color.white;
            if (pickPin) pickPin.Lit = voted ? VoteBlink : Color.white;
        }

        /// The rooms from `from` to `to`, both in: through open rooms (cleared, or the party's) by their doors, the shortest;
        /// straight across when there is no such way (a cheque's room anywhere on the map).
        static List<string> Route(CampaignState s, string from, string to)
        {
            var back = new Dictionary<string, string> { [from] = null };
            var queue = new Queue<string>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                string at = queue.Dequeue();
                if (at == to) break;
                if (at != from && !s.MazeCanWalkInto(at)) continue;
                foreach (var d in s.MazeDoors(at))
                    if (d.to != null && !back.ContainsKey(d.to)) { back[d.to] = at; queue.Enqueue(d.to); }
            }
            var path = new List<string>();
            if (!back.ContainsKey(to)) { path.Add(from); path.Add(to); return path; }
            for (string at = to; at != null; at = back[at]) path.Insert(0, at);
            return path;
        }

        /// The pick was confirmed: a light sweeps the way, both rooms flash, the departure sounds.
        void Depart()
        {
            departAt = Time.unscaledTime;
            if (route) route.Burst();
            if (pickRun) pickRun.Burst();
            if (hereRun) hereRun.Burst();
        }

        // ---- 迦翌回话 (主创 12-22: 准备传送的时候，可以听到迦翌的语音，然后蓝色的就闪): after the confirm she says a word and the
        // blue lamp flashes while she does; then the room changes. Each machine's own sound and picture.
        /// Confirm to the next room, alone: the amber lamp's hold, her word, a breath.
        internal static float TravelSeconds => ScopeDevice.Confirm + JiayiSeconds + .1f;
        static float JiayiSeconds => Mathf.Clamp(GameAudio.Seconds(GameAudio.Cue.VoiceJiayiGo), .7f, 1.6f);
        float jiayiAt = -1;
        internal static int JiayiAnswered { get; private set; }

        void JiayiAnswers(float after) => jiayiAt = Time.unscaledTime + after;

        void TickJiayi()
        {
            if (jiayiAt < 0 || Time.unscaledTime < jiayiAt) return;
            jiayiAt = -1;
            JiayiAnswered++;
            GameAudio.Play(GameAudio.Cue.VoiceJiayiGo);   // silent until her lines are in the build
            ScopeDevice.Outside(JiayiSeconds);
        }

        // co-op: a teammate's vote or a teammate moving to another room is news from outside too
        readonly string[] matesSeen = new string[4];
        void TickMates()
        {
            if (!LanSession.Active) return;
            for (int seat = 0; seat < 4; seat++)
            {
                string cell = LanWorld.MateCell(seat);
                if (matesSeen[seat] != null && cell != matesSeen[seat] && !ScopeDevice.LocalLit) ScopeDevice.Outside(.6f, seat);
                matesSeen[seat] = cell;
            }
            var v = level ? level.ShownVote : null;
            for (int seat = 0; seat < 4; seat++)
            {
                string to = v != null && v.Votes(seat) ? v.Target[v.BySeat[seat]] : null;
                if (to == votesSeen[seat]) continue;
                votesSeen[seat] = to;
                if (seat != LanSession.LocalSeat) ScopeDevice.Outside(.6f, seat);
                else if (to != null && !ScopeDevice.LocalLit) ScopeDevice.Local(ScopeDevice.Confirm);   // voted by J on the scope: that key lit it already
            }
        }
        readonly string[] votesSeen = new string[4];

        bool cheque, heldHero;
        static void Struck() { }   // the cheque's strike: the buzzer's short beep has sounded with the amber lamp

        /// The solo hero stands still while a room is picked (co-op: LanWorld holds its seat's input back).
        void HoldHero(bool hold)
        {
            if (hold == heldHero || LanSession.Active) return;
            var p = level ? level.Player : null;
            if (!p || (hold && !p.keyboardEnabled)) return;
            heldHero = hold;
            p.keyboardEnabled = !hold;
        }

        /// Pick `cell` and vote for it, as moving the frame there and pressing J would (LanPlaytest; co-op only).
        internal void PickAndVote(string cell)
        {
            pick = cell;
            LanWorld.SetScopeVote(cell);
        }

        /// The keys drawn beside the raised scope, top to bottom ("@id": a worn piece's picture); empty when none (LanPlaytest).
        internal List<string> KeysShown
        {
            get
            {
                var l = new List<string>();
                if (keyRow) foreach (Transform t in keyRow) if (t.name.StartsWith("键 ")) l.Add(t.name.Substring(2));
                return l;
            }
        }

        /// The room to pick first: the one nearest the room this player stands in.
        internal static string Nearest(List<string> targets, string from)
        {
            var (r0, c0) = MazeDeal.Parse(from);
            string best = null; int bestD = int.MaxValue;
            foreach (var t in targets)
            {
                var (r, c) = MazeDeal.Parse(t);
                int d = Mathf.Abs(r - r0) + Mathf.Abs(c - c0);
                if (d < bestD) { bestD = d; best = t; }
            }
            return best;
        }

        /// The next room that way (dr, dc: one of them ±1) from `from`, the nearest along it with sideways steps counting
        /// double; `from` itself if there is none.
        internal static string Step(List<string> targets, string from, int dr, int dc)
        {
            var (r0, c0) = MazeDeal.Parse(from);
            string best = from; int bestScore = int.MaxValue;
            foreach (var t in targets)
            {
                var (r, c) = MazeDeal.Parse(t);
                int along = (r - r0) * dr + (c - c0) * dc, across = dr != 0 ? Mathf.Abs(c - c0) : Mathf.Abs(r - r0);
                if (along <= 0) continue;
                int score = along + 2 * across;
                if (score < bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        /// The pick's frame (blinking white; steady gold once voted for), this player's vote's frame, and the keys
        /// under the device (on the HUD: the screen itself carries no words).
        void DrawPick()
        {
            bool flood = MazeFlood.Voting;
            string mine = flood ? MazeFlood.Mine : LanWorld.ScopeVote;
            DrawRoute(steering ? pick : null, pick == mine);
            Mark(ref voteFrame, "票框", Full && mine != null && mine != pick ? mine : null, VoteBlink, 1f);
            KeyRow(steering && !TouchPad.InUse, flood);
        }

        // Beside the device while steering: the keys as key caps in a column, no sentence (第五张清单删字) — pick
        // (arrows / left stick), vote (J / A), put away (M / B); during the flood vote an upright bar beside them drains
        // as its seconds run out. (Under the device there is no room: it reaches the screen's bottom.)
        // A worn piece that works here puts its own picture in the column: 空白支票 over the pick's keys (co-op: over its own K).
        void KeyRow(bool steering, bool flood)
        {
            bool pad = PadInHand.Now;
            string set = KeyBinds.Version + (pad ? "p" : "k") + (steering ? "s" : "") + (ChequePick ? "c" : ChequeKey ? "k" : "");
            if (keyRow && keyRowSet != set) { Destroy(keyRow.gameObject); keyRow = null; }
            bool any = steering;
            if (!keyRow && any)
            {
                keyRowSet = set;
                const float Cap = 60, Gap = 18, Bar = 12;
                var list = new List<string>();
                if (ChequePick) list.Add("@" + GearMaze.Cheque);
                if (steering) list.AddRange(pad ? new[] { "L", "A", "B" } : new[] { "←→", KeyBinds.Name(GameKey.Fire), KeyBinds.Name(GameKey.Map) });
                if (ChequeKey) { list.Add("@" + GearMaze.Cheque); list.Add(pad ? "X" : KeyBinds.Name(GameKey.Melee)); }
                var caps = list.ToArray();
                float colH = caps.Length * Cap + (caps.Length - 1) * Gap;
                keyRow = MazeMapView.Rect(hud, "按键", BigAt.x + MazeMapView.DevW * BigScale + 28,
                    BigAt.y + (MazeMapView.DevH * BigScale - colH) / 2, Cap + 14 + Bar, colH);
                for (int i = 0; i < caps.Length; i++)
                {
                    var cap = MazeMapView.Rect(keyRow, "键 " + caps[i], 0, i * (Cap + Gap), Cap, Cap);
                    var img = cap.gameObject.AddComponent<Image>();
                    img.raycastTarget = false;
                    if (caps[i][0] == '@')
                    {
                        img.preserveAspect = true;
                        img.sprite = GameSprites.Get(DesignData.Current.Item(caps[i].Substring(1))?.icon);
                        img.enabled = img.sprite;
                        continue;
                    }
                    img.sprite = GameSprites.Get("selui-prompt-key");
                    if (!img.sprite) img.color = new Color32(34, 32, 26, 255);
                    var glyph = MazeMapView.Caption(cap, caps[i], caps[i].Length > 3 ? 15 : caps[i].Length > 1 ? 24 : 30, 2, -2, Cap, Cap, new Color32(244, 236, 214, 255));
                    glyph.fontStyle = FontStyle.Bold;
                }
                floodTrack = MazeMapView.Rect(keyRow, "倒计时", Cap + 14, 0, Bar, colH);
                var track = floodTrack.gameObject.AddComponent<Image>();
                track.color = new Color(0, 0, 0, .6f); track.raycastTarget = false;
                floodFill = MazeMapView.Rect(floodTrack, "剩余", 0, 0, Bar, colH).gameObject.AddComponent<Image>();
                floodFill.rectTransform.pivot = new Vector2(0, 0);   // drains toward the bottom
                floodFill.rectTransform.anchorMin = floodFill.rectTransform.anchorMax = new Vector2(0, 0);
                floodFill.rectTransform.anchoredPosition = Vector2.zero;
                floodFill.raycastTarget = false;
            }
            if (!keyRow) return;
            keyRow.gameObject.SetActive(any);
            floodTrack.gameObject.SetActive(steering && flood);
            if (steering && flood)
            {
                float left = Mathf.Clamp01(MazeFlood.SecondsLeft / MazeFlood.VoteSeconds), colH = floodTrack.sizeDelta.y;
                floodFill.rectTransform.sizeDelta = new Vector2(floodTrack.sizeDelta.x, colH * left);
                floodFill.color = left < .3f && Mathf.Repeat(Time.unscaledTime * 3f, 1f) < .5f ? new Color32(235, 110, 90, 255) : new Color32(120, 200, 235, 255);
            }
        }

        void Mark(ref RectTransform frame, string name, string cell, Color color, float thick)
        {
            if (cell == null || !bigCells.TryGetValue(cell, out var box) || !box)
            {
                if (frame) frame.gameObject.SetActive(false);
                return;
            }
            if (!frame || frame.parent != box)
            {
                if (frame) Destroy(frame.gameObject);
                // whole dots: one wide (two for the pick), one dot of gap off the room
                float room = box.sizeDelta.x, t = BigScale * (thick > 1.2f ? 2 : 1), o = t + BigScale, w = room + 2 * o;
                frame = MazeMapView.Rect(box, name, -o, -o, w, w);
                MazeMapView.Fill(frame, "上", 0, 0, w, t, Color.white);
                MazeMapView.Fill(frame, "下", 0, w - t, w, t, Color.white);
                MazeMapView.Fill(frame, "左", 0, 0, t, w, Color.white);
                MazeMapView.Fill(frame, "右", w - t, 0, t, w, Color.white);
            }
            frame.gameObject.SetActive(true);
            foreach (var g in frame.GetComponentsInChildren<Image>()) g.color = color;
        }
    }

    /// The moving parts of the 示波器 (主创: the buttons and the power have to move, or it gives itself away): the vacuum
    /// tube flickers, the blue lamp beats, the water in the glass tube slowly brightens and its bubbles rise, and the three toggles and the dial turn when
    /// the device is raised or lowered. Positions are in ui-scope.png pixels.
    internal sealed class ScopeDevice : MonoBehaviour
    {
        RectTransform[] switches = new RectTransform[3];
        RectTransform dial;
        Image lamp, light;
        Sprite[] lampArt, lightArt;

        // 主创 12-22: 黄色是「本地输入」，蓝色是「外部输入」. The amber lamp (线稿 4 号) lights when this machine's player presses a
        // key on the scope; the blue one (6 号, the eel's window) flashes while something comes in from outside: 迦翌's
        // word, the maze's doors changing, a message, a teammate's vote or move. Both are dark otherwise.
        static float localUntil = -1, outsideUntil = -1;
        /// How often the amber lamp was lit (the checks: a short press can fall between two of their looks).
        internal static int LocalTimes { get; private set; }
        internal static void Local(float seconds)
        {
            localUntil = Mathf.Max(localUntil, Time.unscaledTime + seconds);
            LocalTimes++;
            // its buzzer with it (主创 12-22: 操作音效可以用蜂鸣): short for a key, long for the confirm
            GameAudio.Play(seconds >= Confirm ? GameAudio.Cue.ScopeBeepConfirm : GameAudio.Cue.ScopeBeepStep);
        }
        internal static void Outside(float seconds, int seat = -1)
        {
            outsideUntil = Mathf.Max(outsideUntil, Time.unscaledTime + seconds);
            outsideSeat = seat;
        }
        static int outsideSeat = -1;
        /// The teammate the blue lamp flashes for; -1: word from outside the party (迦翌, the doors, a message).
        internal static int OutsideSeat => Time.unscaledTime < outsideUntil ? outsideSeat : -1;
        internal const float Tap = .12f, Confirm = .4f;
        /// For the checks: the lamps as drawn on the raised device now.
        internal static bool LocalLit => Time.unscaledTime < localUntil;
        internal static bool OutsideLit
        {
            get
            {   // a message flashes it 2.5 s; a story message not read yet blinks slowly
                float now = Time.unscaledTime;
                bool flashing = now < outsideUntil || now - ScopeNews.NewestAt < 2.5f;
                return flashing ? Mathf.Repeat(now * 5f, 1f) < .6f : ScopeNews.StoryWaiting != null && Mathf.Repeat(now, 1.6f) < .5f;
            }
        }
        float scale, turnFrom, turnTo = -1, turnT = 1, turnTime = .2f;
        bool raised;

        internal void Build(float k, bool raised)
        {
            scale = k; this.raised = raised;
            var rt = (RectTransform)transform;
            for (int i = 0; i < 3; i++) switches[i] = Part(rt, "ui-scope-sw" + (i + 1), 93 + 18 * i, 28, 13, 13, true);
            dial = Part(rt, "ui-scope-dial", 249, 52, 32, 32, true);
            // each lamp is a pair of small pictures, out and lit, seat and all (the green body of level 2 has its own);
            // until they are in the build, the old lit lamp dimmed
            string body = LampBody;
            lampArt = Pair(body + "lamp"); lightArt = Pair(body + "light");
            lamp = Part(rt, lampArt != null ? body + "lamp-0" : "ui-scope-lamp", 159, 24, 22, 22, false).GetComponent<Image>();
            light = Part(rt, lightArt != null ? body + "light-0" : "ui-scope-light", 256, 105, 18, 18, false).GetComponent<Image>();
            // 示波器升级: the long antenna from level 1 (over the short one drawn on the body). Level 3's lamp
            // (ui-scope-warn-0/1) has nothing to wait for since 第一百五十五段 and is not shown (总台 12-22).
            if (ScopeUpgrade.Level >= 1) Part(rt, "ui-scope-antenna", 16, -MazeMapView.AntennaRise, 16, 40, false);
            // the glass tube under the screen (主创 12-23:「发光管现在先不安排生物， 有光就行」): nothing swims in it. The water painted on
            // the body slowly brightens and dims, a few small bubbles rise, and the glass's shine lies over them. Both states.
            // (every body is the grey one's drawing, the green one too since 12-23: the tube sits in the same place)
            float lx = 56, lw = tubeW = 150, top = 2;
            var lane = MazeMapView.Rect(rt, "发光管", lx * k, 177 * k, lw * k, 23 * k);
            lane.gameObject.AddComponent<RectMask2D>();
            tubeLight = MazeMapView.Rect(lane, "光", 0, top * k, lw * k, (23 - top) * k).gameObject.AddComponent<Image>();
            tubeLight.raycastTarget = false;
            if (GameSprites.Get("ui-scope-bubble-0"))
            {
                bubbles = new Bubble[BubbleCount];
                for (int i = 0; i < bubbles.Length; i++)
                {
                    int kind = i % 3;   // ring, small ring, speck
                    float size = kind == 0 ? 5 : kind == 1 ? 3 : 2;
                    var b = bubbles[i] = new Bubble { size = size, seed = i * 7.31f + 1.7f, speed = (kind == 0 ? 2.1f : kind == 1 ? 2.9f : 3.6f) * (.85f + .3f * Mathf.Repeat(i * .618f, 1f)) };
                    b.at = Part(lane, "ui-scope-bubble-" + kind, 0, 0, size, size, false);
                    b.x = 6 + Mathf.Repeat(i * 53.7f + 11f, lw - 12); b.y = 3 + Mathf.Repeat(i * 5.9f, 16f - size);
                }
            }
            Part(lane, "ui-scope-tube-shine", 0, top - 2, lw, 23, false);
            Turned(raised ? 1 : 0);
            Tube(Time.unscaledTime, 0f);   // drawn right from its first frame: an uncoloured light is a solid white bar
        }

        internal static string LampBody => ScopeUpgrade.Level >= 2 && GameSprites.Get("ui-scope-lv2-lamp-0") ? "ui-scope-lv2-" : "ui-scope-";

        internal static Sprite[] Pair(string name)
        {
            Sprite off = GameSprites.Get(name + "-0"), on = GameSprites.Get(name + "-1");
            return off && on ? new[] { off, on } : null;
        }

        internal static void Lamp(Image img, Sprite[] art, bool on)
        {
            if (!img) return;
            if (art != null) { img.sprite = art[on ? 1 : 0]; img.color = Color.white; }
            else img.color = new Color(1, 1, 1, on ? 1f : .3f);
        }

        const int BubbleCount = 7;
        sealed class Bubble { internal RectTransform at; internal float x, y, size, speed, seed; }
        Bubble[] bubbles;
        Image tubeLight;
        float tubeW = 150;

        RectTransform Part(RectTransform parent, string sprite, float x, float y, float w, float h, bool centred)
        {
            var part = MazeMapView.Rect(parent, sprite, x * scale, y * scale, w * scale, h * scale);
            if (centred)
            {   // turn about its middle
                part.pivot = new Vector2(.5f, .5f);
                part.anchoredPosition += new Vector2(w * scale / 2, -h * scale / 2);
            }
            var img = part.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.sprite = GameSprites.Get(sprite);
            img.enabled = img.sprite;
            return part;
        }

        /// Flip the switches and turn the dial to the raised (or hanging) position over `seconds`.
        internal void Turn(bool up, float seconds)
        {
            turnFrom = raised ? 1 : 0; turnTo = up ? 1 : 0; raised = up;
            turnT = 0; turnTime = Mathf.Max(.01f, seconds);
        }

        void Turned(float u)
        {
            foreach (var sw in switches) if (sw) sw.localEulerAngles = new Vector3(0, 0, 180 * u);
            if (dial) dial.localEulerAngles = new Vector3(0, 0, -90 * u);
        }

        void Update()
        {
            float now = Time.unscaledTime;
            if (turnT < 1)
            {
                turnT = Mathf.Min(1, turnT + Time.unscaledDeltaTime / turnTime);
                Turned(Mathf.Lerp(turnFrom, turnTo, turnT));
            }
            // amber: this machine's player pressed something on the scope
            Lamp(lamp, lampArt, LocalLit);
            // blue: something came in from outside
            Lamp(light, lightArt, OutsideLit);
            Tube(now, Time.unscaledDeltaTime);
        }

        void Tube(float now, float dt)
        {
            // the tube's light: slow, uneven, in steps as the device's own pixels are; never a glow outside the glass
            if (tubeLight)
            {
                float v = .5f + .32f * Mathf.Sin(now * .9f) + .18f * Mathf.Sin(now * .37f + 1.3f);
                tubeLight.color = new Color(.62f, 1f, .9f, Mathf.Round(Mathf.Clamp01(v) * 6f) / 6f * .22f);
            }
            if (bubbles != null)
                foreach (var b in bubbles)
                {
                    b.y -= b.speed * dt;
                    if (b.y < 3f) { b.y = 19f - b.size;   // from just inside the glass at the bottom to just inside it at the top
                        b.x = 6 + Mathf.Repeat(b.x * 1.7f + b.seed * 31f + now * 13f, tubeW - 12); }
                    float x = b.x + 1.2f * Mathf.Sin(now * .8f + b.seed);
                    b.at.anchoredPosition = new Vector2(Mathf.Round(x), -Mathf.Round(b.y)) * scale;   // on the device's own pixels
                }
        }
    }

    /// A dot strip where the newest message flashes by (主创 12-18: 「message也不用常显」): its dot script sweeps across
    /// once from the right, stops with its start at the left and blinks twice, then the strip goes dark. Worked out from
    /// the message's age alone, so a strip built after the room loads picks up where the old one was. While a story
    /// message waits for its close-up, its first words blink on the strip every few seconds.
    internal sealed class ScopeStrip : MonoBehaviour
    {
        const float Speed = 70;   // dots a second
        const float Blink = .3f;
        float pitch;
        RawImage script;
        int dots;
        uint drawn;

        Image back;   // of a strip laid over the map: there only while a message is

        internal void Build(float pitch, float dotPixels = 2, bool over = false)
        {
            this.pitch = pitch;
            var win = (RectTransform)transform;
            if (over) { back = GetComponent<Image>(); back.enabled = false; }
            script = MazeMapView.Rect(win, "乱码", 0, 0, 1, 1).gameObject.AddComponent<RawImage>();
            script.raycastTarget = false;
            script.enabled = false;
            if (!over) MazeMapView.DotMask(win, pitch, dotPixels);
        }

        void Update()
        {
            var win = (RectTransform)transform;
            int winDots = Mathf.RoundToInt(win.sizeDelta.x / pitch), rows = Mathf.RoundToInt(win.sizeDelta.y / pitch);
            float now = Time.unscaledTime;
            var items = ScopeNews.Items;
            bool on = false;
            float x = 0;
            ScopeNews.Item item = default;
            if (items.Count > 0)
            {
                item = items[items.Count - 1];
                Show(item);
                float age = now - item.at;
                // in from the right until its start reaches the left edge, then two blinks
                float travel = (winDots - 1) / Speed;
                if (age >= 0 && age < travel) { on = true; x = winDots - 1 - age * Speed; }
                else if (age >= travel && age < travel + 4 * Blink) { x = 1; on = Mathf.FloorToInt((age - travel) / Blink) % 2 == 0; }
            }
            if (!on && ScopeNews.StoryWaiting is ScopeNews.Item story)
            {
                Show(story);
                item = story;
                x = 1;
                on = Mathf.Repeat(now, 3f) < .45f;
            }
            script.enabled = on;
            if (back) back.enabled = on;
            if (!on) return;
            script.color = MazeMapView.KindColor(item.kind);
            var rt = script.rectTransform;
            rt.anchoredPosition = new Vector2(Mathf.Round(x) * pitch, -Mathf.Max(0, (rows - 5) / 2) * pitch);
        }

        void Show(ScopeNews.Item item)
        {
            uint key = item.Seed ^ (uint)item.Glyphs * 2654435761u;
            if (key == drawn && script.texture) return;
            drawn = key;
            script.texture = MazeMapView.ScriptTexture(item.Seed, item.Glyphs, out dots);
            script.rectTransform.sizeDelta = new Vector2(dots * pitch, 5 * pitch);
        }
    }

    /// The story close-up (主创 12-18: 「跟剧情有关的时候放大特写，文字也一定是看不懂的，会在字幕配合翻译」): the device's
    /// side turns up into the middle of the screen, the message's dot script comes out glyph by glyph on its strip, and
    /// the subtitle under it translates as it goes. M (or B) puts it away; it goes by itself a while after the last word.
    internal sealed class ScopeCloseUp : MonoBehaviour
    {
        const float K = 6;              // the side at six times its pixels: 1800 x 132
        const float PerGlyph = .09f, Stay = 7f, Turn = .25f;
        static ScopeCloseUp open;
        internal static bool IsOpen => open;
        /// The message the open close-up shows (LanPlaytest / dev checks).
        internal static string OpenText => open ? open.item.text : null;

        ScopeNews.Item item;
        RectTransform side, reveal;
        Image dim;
        Text subtitle;
        int dots;
        float t, closing = -1;

        internal static void Open(RectTransform hud, ScopeNews.Item item, bool keys = true)
        {
            if (open) Destroy(open.gameObject);
            var root = MazeMapView.Rect(hud, "剧情特写", 0, 0, 1920, 1080);
            open = root.gameObject.AddComponent<ScopeCloseUp>();
            open.Build(root, item, keys);
        }

        internal static void CloseOpen() { if (open) open.Close(); }

        void Build(RectTransform root, ScopeNews.Item item, bool withKeys)
        {
            this.item = item;
            dim = MazeMapView.Fill(root, "暗", 0, 0, 1920, 1080, new Color(0, 0, 0, 0)).GetComponent<Image>();
            float w = MazeMapView.DevW * K, h = MazeMapView.SideH * K;
            // the side, turning about its middle
            var holder = MazeMapView.Rect(root, "侧面特写", (1920 - w) / 2, 380, w, h);
            holder.pivot = new Vector2(.5f, .5f);
            holder.anchoredPosition += new Vector2(w / 2, -h / 2);
            side = holder;
            var sideArt = MazeMapView.Rect(holder, "侧面", 0, 0, w, h).gameObject.AddComponent<Image>();
            sideArt.raycastTarget = false;
            sideArt.sprite = MazeMapView.Skin("ui-scope-side");
            if (!sideArt.sprite) sideArt.color = new Color32(48, 46, 44, 255);
            float sx = MazeMapView.StripX * K, sy = (MazeMapView.StripY - MazeMapView.SideY) * K;
            float sw = MazeMapView.StripW * K, sh = MazeMapView.StripH * K;
            var strip = MazeMapView.Fill(holder, "短信条", sx, sy, sw, sh, new Color32(10, 26, 24, 255));
            strip.gameObject.AddComponent<RectMask2D>();
            // the script, revealed from the left by a mask that grows a glyph at a time
            var tex = MazeMapView.ScriptTexture(item.Seed, item.Glyphs, out dots);
            int winDots = Mathf.RoundToInt(sw / K), rows = Mathf.RoundToInt(sh / K);
            int start = Mathf.Max(1, (winDots - dots) / 2);
            reveal = MazeMapView.Rect(strip, "显出", start * K, Mathf.Max(0, (rows - 5) / 2) * K, 0, 5 * K);
            reveal.gameObject.AddComponent<RectMask2D>();
            var script = MazeMapView.Rect(reveal, "乱码", 0, 0, dots * K, 5 * K).gameObject.AddComponent<RawImage>();
            script.raycastTarget = false;
            script.texture = tex;
            script.color = MazeMapView.KindColor(item.kind);
            MazeMapView.DotMask(strip, K);
            subtitle = MazeMapView.Caption(root, "", 44, 160, 880, 1600, 70, new Color32(236, 225, 199, 255));
            subtitle.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .9f);
            var keys = MazeMapView.Caption(root, withKeys ? "M / B" : "", 24, 160, 960, 1600, 36, new Color(1, 1, 1, .7f));
            keys.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f);
            Apply();
        }

        void Close() { if (closing < 0) closing = 0; }

        void OnDestroy() { if (open == this) open = null; }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (closing >= 0)
            {
                closing += dt;
                if (closing >= Turn) { Destroy(gameObject); return; }
            }
            else
            {
                t += dt;
                if (t > Turn + item.Glyphs * PerGlyph + Stay) Close();
            }
            Apply();
        }

        void Apply()
        {
            // turning up: the side grows from a line (as if the device were flipped over to show its edge)
            float u = closing >= 0 ? 1 - Mathf.Clamp01(closing / Turn) : Mathf.Clamp01(t / Turn);
            float e = 1 - (1 - u) * (1 - u);
            side.localScale = new Vector3(1, Mathf.Max(.02f, e), 1);
            dim.color = new Color(0, 0, 0, .55f * e);
            // the script comes out glyph by glyph (a glyph is about four dots), the subtitle keeps pace
            float typed = Mathf.Clamp01((t - Turn) / Mathf.Max(.01f, item.Glyphs * PerGlyph));
            int shownDots = Mathf.Min(dots, Mathf.CeilToInt(typed * item.Glyphs) * 4);
            reveal.sizeDelta = new Vector2(shownDots * K, reveal.sizeDelta.y);
            string words = item.text ?? "";
            subtitle.text = words.Substring(0, Mathf.Min(words.Length, Mathf.CeilToInt(typed * words.Length)));
            subtitle.color = new Color(subtitle.color.r, subtitle.color.g, subtitle.color.b, e);
        }
    }
}
