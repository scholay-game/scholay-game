using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// The 示波器's message screen (主创 12-22: 「在右上角示波器下方拼一个message区」, 「缩小在右上角的时候，只显示屏幕，和窄边框。
    /// 放大的时候，上方正面，下方侧面，摞在一起」). Hanging: a second small screen in the same narrow frame under the map's,
    /// frame and all as wide as the map's display (「和地图屏内屏等宽」). Held up: the slot in the device's side, a piece of its
    /// own under the face with a gap between (「是可以分开的」). The two screens are read together: the map
    /// marks where to (each voted room in its voters' colours), this one says who.
    /// A message is a line of pictures, no words, up to three under one another; with none the hanging screen is only as
    /// high as one row; its ground lights, as the device's two lamps would, while
    /// they are out of sight: in the hero's colour for what a player does, cream for word from outside, in turn when both are on. Co-op only.
    /// A new kind of message: a ScopeLine added to Lines.
    internal sealed class ScopeBoard : MonoBehaviour
    {
        const float Width = MazeMapView.SmallInner + 2 * Rim, Rim = MazeMapView.FrameRim, RowH = 24, InnerW = Width - 2 * Rim;   // frame and display as wide as the map's above (主创 12-22: 「这不是等宽吧」)
        /// Hanging, everything stands this far apart (主创 12-22: 「不等距也不协调」): the two frames, the frame and what is in
        /// it, one head's cell and the next.
        internal const float Gap = 4;
        const float SlideSpeed = 420, Linger = .5f;   // units a second; seconds a line stays after its last word
        const int Most = 3;
        // ui-scope-side-message.png, in its pixels
        internal const float SideH = 36;
        static readonly Rect Slot = new(52, 6, 196, 24);
        /// Between the face and the side, in device pixels (two samples, 12-22: 3 and 8).
        internal static float SideGap = 3;
        /// The hanging screen itself lights (主创 12-22: 「我本意是在屏幕上」; no strip, no lamp beside the heads). 
        /// A player's doing lights it in that hero's colour, deeper than its cell; word from outside the party in cream (主创 12-23), which no hero has: the device's own lamp stays blue.
        static readonly Color Cream = new Color32(150, 142, 118, 255);
        static Color Deep(int seat) { var c = ScopeVoteLine.SeatPaint(seat) * .66f; c.a = 1; return c; }
        /// Its colour now: Unlit, or one of these.
        internal Color Ground { get; private set; } = MazeMapView.Unlit;

        internal static ScopeBoard Shown { get; private set; }
        internal ScopeVoteLine Vote { get; } = new();

        readonly List<ScopeLine> lines = new(), drawn = new();
        readonly List<ScopeRow> rows = new();
        RectTransform window, back, content, slot;
        Image ground, frame;
        float height, scale, quietAt = -1;

        internal static ScopeBoard Attach(RectTransform hud, LevelDirector level)
        {
            var window = MazeMapView.Rect(hud, "消息屏", 0, 0, Width, 0);
            var board = window.gameObject.AddComponent<ScopeBoard>();
            board.window = window;
            board.back = MazeMapView.Fill(window, "屏底", Rim - 2, Rim - 2, InnerW + 4, Closed - 2 * Rim + 4, MazeMapView.Unlit);
            board.ground = board.back.GetComponent<Image>();
            MazeMapView.DotMask(board.back, 2);
            board.content = MazeMapView.Rect(window, "内容", Rim + Gap, Rim + Gap, InnerW - 2 * Gap, 0);
            board.content.gameObject.AddComponent<RectMask2D>();
            board.frame = MazeMapView.Frame(window);
            board.height = Closed;
            board.Vote.Level = level;
            board.lines.Add(board.Vote);
            return Shown = board;
        }

        const float Closed = 2 * Rim + RowH + 2 * Gap;   // one row

        void OnDestroy() { if (Shown == this) Shown = null; }

        /// The device was drawn anew: put the side under its face (`k`: units a device pixel).
        internal void Mount(RectTransform device, float k)
        {
            scale = k;
            if (frame) MazeMapView.Reframe(frame);   // the scope may have a new level
            var side = ScopeRow.Picture(device, MazeMapView.Skin("ui-scope-side-message"), 0, (MazeMapView.SideY + SideGap) * k, MazeMapView.DevW * k, SideH * k);
            slot = MazeMapView.Rect(side.transform, "消息屏", Slot.x * k, Slot.y * k, Slot.width * k, Slot.height * k);
            slot.gameObject.AddComponent<RectMask2D>();
            Fill();
        }

        /// Each frame, from the scope. `at`: the lower left corner of the hanging map screen, null while the device is up.
        internal void Tick(Vector2? at)
        {
            int live = 0;
            bool same = true;
            foreach (var line in lines)
            {
                if (!line.Live || live == Most) continue;
                same &= live < drawn.Count && drawn[live] == line;
                live++;
            }
            float now = Time.unscaledTime;
            if (live > 0)
            {
                quietAt = -1;
                if (!same || live != drawn.Count) { drawn.Clear(); foreach (var line in lines) if (line.Live && drawn.Count < Most) drawn.Add(line); Fill(); }
            }
            else if (drawn.Count > 0)
            {
                if (quietAt < 0) quietAt = now;
                if (now - quietAt > Linger && height <= Closed) { drawn.Clear(); Fill(); }
            }
            float want = Closed;
            if (drawn.Count > 0 && (live > 0 || now - quietAt < Linger))
                {
                want -= RowH + Gap;
                foreach (var line in drawn) want += line.Height + Gap;
            }
            height = Mathf.MoveTowards(height, want, SlideSpeed * Time.unscaledDeltaTime);

            window.gameObject.SetActive(at.HasValue);
            if (at is { } p) window.anchoredPosition = new Vector2(p.x, -p.y - Gap);
            float h = Mathf.Round(height);
            window.sizeDelta = new Vector2(Width, h);
            back.sizeDelta = new Vector2(back.sizeDelta.x, h - 2 * Rim + 4);
            content.sizeDelta = new Vector2(content.sizeDelta.x, Mathf.Max(0, h - 2 * Rim - 2 * Gap));
            // what comes from others blinks, so with both on this player's colour shows in its gaps
            ground.color = Ground = ScopeDevice.OutsideLit ? ScopeDevice.OutsideSeat is >= 0 and var mate ? Deep(mate) : Cream
                : ScopeDevice.LocalLit ? Deep(LanSession.LocalSeat) : MazeMapView.Unlit;
            foreach (var row in rows) row.Draw();
        }

        void Fill()
        {
            rows.Clear();
            foreach (var root in new[] { content, slot })
            {
                if (!root) continue;
                foreach (Transform old in root) Destroy(old.gameObject);
                float all = 0, y = 0;
                foreach (var line in drawn) all += line.Height;
                float k = root == content ? 1 : Mathf.Min(scale, root.sizeDelta.y / Mathf.Max(1, all));
                if (root == slot) y = Mathf.Round((root.sizeDelta.y - all * k) / 2 / k) * k;
                foreach (var line in drawn)
                {
                    rows.Add(line.Row(MazeMapView.Rect(root, "一条", 0, y, root.sizeDelta.x, line.Height * k), k));
                    y += line.Height * k + (root == content ? Gap : 0);
                }
            }
        }
    }

    /// One kind of message: a row of pictures `Height` units high on the hanging screen, larger on the device's side.
    internal abstract class ScopeLine
    {
        internal abstract bool Live { get; }
        internal abstract float Height { get; }
        /// Lay it out in `row`, at `k` times the hanging size.
        internal abstract ScopeRow Row(RectTransform row, float k);
    }

    internal abstract class ScopeRow
    {
        internal abstract void Draw();

        internal static Image Picture(Transform parent, Sprite sprite, float x, float y, float w, float h)
        {
            var img = MazeMapView.Rect(parent, sprite ? sprite.name : "图", x, y, w, h).gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.sprite = sprite; img.enabled = sprite; img.preserveAspect = true;
            return img;
        }
    }

    /// 投票: a cell for each player online, by seat, in the player's colour (the colour of its mark on the map): lit once
    /// it has voted, dark before. As the party goes the whole row lights, each cell in its own colour (主创 12-23).
    internal sealed class ScopeVoteLine : ScopeLine
    {
        /// A sample to compare (12-22, B): a small arrow beside each head, to the door voted for if it is in this room.
        internal static bool Arrows;
        /// The heads are pixel pictures (主创 12-22: 「要是像素风的」, 「消息条的像素可以比示波器的像素高一点」): dots half the size of
        /// the map's beside it, or (the other sample) just as large.
        internal static bool Coarse;
        /// The heroes' colours (牛犀犀, 巴克, 雅美, 热烈; LanMenu.SeatColor) as this screen and the map's marks show them: as deep as the carved stone's paint, not the HUD's bright ones.
        static readonly Color[] Paint = { new Color32(182, 134, 58, 255), new Color32(150, 70, 54, 255), new Color32(62, 114, 80, 255), new Color32(74, 114, 142, 255) };
        internal static Color SeatPaint(int seat) => Paint[Mathf.Clamp(LanMenu.HeroOf(seat), 0, 3)];
        internal LevelDirector Level;

        internal MazeVote Now => Level && LanProgress.Campaign.UsesMaze ? Level.ShownVote : null;
        internal override bool Live => Now is { Any: true };
        internal override float Height => Arrows ? 40 : 24;
        internal override ScopeRow Row(RectTransform row, float k) => new Cells(this, row, k);

        /// What the cell of this seat says, for the checks.
        internal string Shows(int seat)
        {
            var v = Now;
            if (v is not { Any: true } || System.Array.Find(LanSession.Slots, s => s != null && s.seat == seat && s.online) == null) return "";
            return v.Going ? "going" : !v.Votes(seat) ? "" : Arrows && LanWorld.VoteSideHere(v, seat) is >= 0 and var side ? "arrow " + side : "lit";
        }

        sealed class Cells : ScopeRow
        {
            const float CellW = 30, HeadW = 24, HeadH = 20;
            static readonly Color Asleep = new(.42f, .45f, .45f, 1f);
            readonly ScopeVoteLine line;
            readonly RectTransform row;
            readonly float k;
            readonly List<(int seat, Image rim, Image plate, Image head, Image arrow)> cells = new();
            string party;

            internal Cells(ScopeVoteLine line, RectTransform row, float k) { this.line = line; this.row = row; this.k = k; }

            static string Party()
            {
                string key = "";
                foreach (var slot in LanSession.Slots) if (slot != null && slot.online) key += slot.seat + ":" + slot.character + " ";
                return key;
            }

            void Build()
            {
                party = Party();
                foreach (Transform old in row) Object.Destroy(old.gameObject);
                cells.Clear();
                var online = new List<LanSlot>();
                foreach (var slot in LanSession.Slots) if (slot != null && slot.online && slot.seat is >= 0 and < 4) online.Add(slot);
                online.Sort((a, b) => a.seat.CompareTo(b.seat));
                bool hangs = k < 1.5f;
                float x = hangs ? 0 : Mathf.Floor((row.sizeDelta.x / k - CellW * online.Count) / 4) * 2, w = CellW - 2, h = line.Height;
                // hanging: however many play, their cells fill the row, a gap between
                float room = row.sizeDelta.x / k + ScopeBoard.Gap, edge = hangs ? 1 : 2;
                float From(int i) => Mathf.Round(room * i / online.Count);
                int nth = 0;
                Image Box(string name, float inset, float at) =>
                    MazeMapView.Fill(row, name, (at + (hangs ? 0 : 1) + inset) * k, inset * k, (w - 2 * inset) * k, (h - 2 * inset) * k, Color.clear).GetComponent<Image>();
                foreach (var slot in online)
                {
                    if (hangs) { x = From(nth); w = From(++nth) - ScopeBoard.Gap - x; }
                    float mid = hangs ? x + Mathf.Floor(w / 2) : x + CellW / 2;
                    Image rim = Box("边", 0, x), plate = Box("底", edge, x);
                    string hero = LanSession.ValidCharacter(slot.character) ? CharacterDef.Roster[slot.character].id : null;
                    var head = Picture(row, hero == null ? null : GameSprites.Get($"ui-scope-head-{hero}-{(k < 1.5f ? 12 : 24) * (Coarse ? 1 : 2)}"),
                        (mid - HeadW / 2) * k, 2 * k, HeadW * k, HeadH * k);
                    head.color = Color.clear;   // until the first Draw of a vote, as its cell
                    Image arrow = null;
                    if (Arrows)
                    {
                        arrow = Picture(row, GameSprites.Get(k < 1.5f ? "ui-scope-arrow" : "meter-arrow"), mid * k, 31 * k, 14 * k, 14 * k);
                        arrow.rectTransform.pivot = new Vector2(.5f, .5f);
                    }
                    cells.Add((slot.seat, rim, plate, head, arrow));
                    x += CellW;
                }
                float dot = (k < 1.5f ? 2 : k) / (Coarse ? 1 : 2);
                MazeMapView.DotMask(row, dot, dot);
            }

            internal override void Draw()
            {
                if (Party() != party) Build();
                var v = line.Now;
                if (v is not { Any: true }) return;   // going in again: as it last stood
                bool going = v.Going;
                foreach (var (seat, rim, plate, head, arrow) in cells)
                {
                    bool voted = v.Votes(seat);
                    var own = SeatPaint(seat);
                    rim.color = voted || going ? own : Color.Lerp(MazeMapView.Unlit, own, .45f);
                    plate.color = voted || going ? own : k < 1.5f && ScopeBoard.Shown ? ScopeBoard.Shown.Ground : MazeMapView.Unlit;   // no vote yet: the screen shows through
                    head.color = voted || going ? Color.white : Asleep;
                    if (!arrow) continue;
                    int side = LanWorld.VoteSideHere(v, seat);
                    arrow.enabled = side >= 0;
                    if (side >= 0) arrow.rectTransform.localEulerAngles = new Vector3(0, 0, 90f - 90f * side);   // the picture points right; sides go up, right, down, left
                }
            }
        }
    }
}
