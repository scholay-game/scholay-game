using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // Skills on the glass (主创 12-29): the row along the top (what the computer's strip holds, in its order), the key one slides from
    // with the eight quick slots round it, the short slide between two buttons for the 组合键 moves (「改成短滑」), and the moves that want a
    // held or a timed press, done by one touch.
    internal sealed partial class TouchPad
    {
        /// One slot of the row, as LevelHud says every frame of play.
        sealed class Cell
        {
            internal Sprite icon; internal float cooling, shake, flash, glow; internal string seconds = "", keys = ""; internal bool working, passive, hold;
            internal int fingers;
            internal RectTransform root, keyRow; internal Vector2 home; internal Image frame, art, cool, lit, bar; internal Text number, left; internal string keysDrawn;
        }
        readonly Cell[] cells = new Cell[SkillLoadout.Count];

        /// `keys`: U D F B for arrows, then J K L or the space bar; `hold`: the last one is held.
        internal static void ShowCell(int slot, Sprite icon, bool passive, float cooling, string seconds, bool working, string keys, bool hold)
        {
            if (!shown) return;
            playedAt = Time.frameCount;
            var c = shown.cells[slot];
            c.icon = icon; c.passive = passive; c.cooling = icon ? cooling : 0f; c.seconds = seconds; c.working = working; c.keys = keys ?? ""; c.hold = hold;
        }
        internal static void Deny(int slot) { if (shown && slot >= 0 && slot < shown.cells.Length) shown.cells[slot].shake = .28f; }
        /// A new move came to this slot.
        internal static void Flash(int slot) { if (shown && slot >= 0 && slot < shown.cells.Length) shown.cells[slot].flash = 1f; }
        /// A move can be studied now: 技能 breathes (the book beside the scope makes room for the row).
        internal static bool CanLearn;

        static int CellOf(int route)
        {
            for (int i = 0; i < SkillLoadout.Cores; i++) if (SkillLoadout.CoreRoute(i) == route) return i;
            return -1;
        }
        /// The row from the left: quick slots 1-8, then the cores as the computer's strip has them.
        static int SlotAt(int place) => place < SkillLoadout.Count - SkillLoadout.Cores ? SkillLoadout.Cores + place : SkillLoadout.Count - 1 - place;

        // ---------------------------------------------------------------- where everything stands to begin with

        /// The four schemes a phone begins with: the sliding key and the row; the eight all out, as it was; two more of the first to change.
        List<TouchLayout> Shipped()
        {
            float right = foot.x + glass.x, corner = 133f - (wide - right);   // 菜单's middle from the safe area's right side: it stands beside the island
            bool roomy = wide > 2150f;   // beside the 16:9 picture the glass has room for it; on a squarer one (a tablet) it goes left of the small scope
            float scope = wide / 2f + 784f * Mathf.Min(1f, wide / 1920f), end = (roomy ? scope : wide - 133f - 356f - 48f) - 8f;
            float step = Mathf.Min((end - foot.x) / SkillLoadout.Count, 134f), low = foot.y;
            TouchLayout Make(string name, bool rows)
            {
                var l = new TouchLayout { name = name };
                void Add(string id, float x, float y, float r, float clear, bool on = true, bool top = false, float reach = 0f, float bar = 0f, bool left = false) =>
                    l.parts.Add(new TouchLayout.Part { id = id, side = (int)(left ? TouchLayout.Side.Left : TouchLayout.Side.Right), top = top, x = x, y = y, r = r, clear = clear, shown = on, reach = reach, wide = bar });
                Add("Stick", 190, 250 - low, 150, .3f, left: true);
                if (rows) { Add("Fire", 125, 196, 115, .5f); Add("Melee", 305, 385, 78, .5f); Add("Hop", 430, 170, 78, .5f); Add("Jump", 125, 437, 78, .5f); }
                else { Add("Fire", 117, 196, 117, .5f); Add("Melee", 288, 367, 78, .5f); Add("Hop", 359, 196, 78, .5f); Add("Jump", 117, 437, 78, .5f); }
                Add("Slide", 590, 330, 84, .6f, rows);
                Add("ChordJ", 297, 150, 46, .8f, false); Add("ChordK", 372, 281, 46, .8f, false);
                (float x, float y)[] places = { (535, 196), (502, 355), (412, 491), (277, 582), (676, 307), (591, 512), (434, 669), (117, 613) };
                for (int i = 0; i < 8; i++) Add("Skill" + (i + 1), places[i].x, places[i].y, 70, .6f, !rows);   // the first four next to the thumb's rest, the other four behind them
                Add("Interact", rows ? 150 : 168, rows ? 660 : 783, 70, 1f);
                float reach = Mathf.Max(0f, 48f - corner), aside = roomy ? 0f : 356f;
                Add("Row", step * 7f, step * .44f + 9f, step * .44f, .9f, rows, true, bar: step * 7f, left: true);
                Add("Menu", corner + aside, 69, 48, .8f, true, true, reach);
                Add("Gear", rows ? corner : corner + 470, rows ? 190 : 69, 48, .8f, true, true, reach);
                Add("Skills", rows ? corner + 122 : corner + 584, rows ? 190 : 69, 48, .8f, true, true, reach);
                Add("Chat", rows ? corner + 244 : corner + 698, rows ? 190 : 69, 48, .8f, true, true, reach);
                return l;
            }
            return new List<TouchLayout> { Make("方案一", true), Make("方案二", false), Make("方案三", true), Make("方案四", true) };
        }

        /// The row lies over the hero's face and health: how far down (and from the left) they go, in units from the glass's upper left corner.
        internal static Vector2? HeroUnderRow
        {
            get
            {
                if (!InUse || shown.layouts == null || shown.Find("Row") is not { ghost: false } row) return null;
                float home = (shown.wide - 1920f) / 2f + 24f, foot = 1080f - row.at.y + row.r;
                if (row.at.x - row.wide > home + 258f || row.at.x + row.wide < home || 1080f - row.at.y - row.r > 113f) return null;
                return new Vector2(Mathf.Max(shown.foot.x + 6f, Mathf.Min(home, row.at.x - row.wide + 6f)), foot + 12f);
            }
        }
        internal static float UnitNow => shown ? shown.unit : 1f;

        // ---------------------------------------------------------------- the row

        float rowStep;
        Knob BuildRow(TouchLayout.Part part, Vector2 at)
        {
            var root = Rect("技能排", play, at, new Vector2(2 * part.Across, 2 * part.R));
            var k = new Knob { does = Does.Row, root = root, group = root.gameObject.AddComponent<CanvasGroup>() };
            k.group.blocksRaycasts = false;
            knobs.Add(k);
            rowStep = 2 * part.Across / cells.Length;
            float side = 2 * part.R;
            for (int i = 0; i < cells.Length; i++)
            {
                int slot = SlotAt(i); var c = cells[slot];
                c.home = new Vector2((i + .5f) * rowStep - part.Across, 0f);
                c.root = Rect("格 " + slot, root, c.home, new Vector2(side, side));
                c.frame = Picture(c.root, null, side / 2f, Color.white); RuneArt.Dress(c.frame, "selui-cell", side);
                float r = side * .375f;
                c.art = Picture(c.root, null, r, Color.white);
                c.cool = Picture(c.root, null, r, new Color(0, 0, 0, .6f)); c.cool.type = Image.Type.Simple;
                c.cool.rectTransform.pivot = new Vector2(.5f, 1f); c.cool.rectTransform.anchoredPosition = new Vector2(0, r);
                c.lit = Picture(c.root, null, side / 2f, Color.clear); RuneArt.Dress(c.lit, "selui-cell-lit", side); c.lit.color = Color.clear;
                c.keysDrawn = null; c.keyRow = null;
                if (slot >= SkillLoadout.Cores)
                {
                    c.number = Say(c.root, (slot - SkillLoadout.Cores + 1).ToString(), Mathf.RoundToInt(side * .2f));
                    c.number.rectTransform.anchoredPosition = new Vector2(-side * .36f, side * .36f);
                }
                c.left = Say(c.root, "", Mathf.RoundToInt(side * .4f));
                c.left.fontStyle = FontStyle.Bold; c.left.GetComponent<Outline>().effectDistance = new Vector2(3, -3);
            }
            return k;
        }

        /// The keys that cast it along the cell's foot: arrows, and the buttons on the glass in place of J, K, L and the space bar.
        void DrawKeys(Cell c, float side)
        {
            if (c.keysDrawn == c.keys) return;
            c.keysDrawn = c.keys; c.bar = null;
            if (c.keyRow) Destroy(c.keyRow.gameObject);
            c.keyRow = null;
            if (c.keys.Length == 0) return;
            float high = side * .235f, glyph = Mathf.Min(high, side * .96f / c.keys.Length), width = glyph * c.keys.Length;
            c.keyRow = Rect("按法", c.root, new Vector2(0, -side / 2f + high / 2f), new Vector2(Mathf.Min(side, width + 8f), high + 2f));
            var plate = c.keyRow.gameObject.AddComponent<Image>(); plate.color = new Color32(8, 12, 11, 215); plate.raycastTarget = false;
            for (int i = 0; i < c.keys.Length; i++)
            {
                char key = c.keys[i]; var at = new Vector2((i + .5f) * glyph - width / 2f, 0f);
                bool arrow = "UDFB".IndexOf(key) >= 0;
                float angle = 0f; bool mirrored = false;
                var sprite = arrow ? GameSprites.Get(DamageNumbers.GlyphArt(key switch { 'U' => '8', 'D' => '2', 'B' => '4', _ => '6' }, out angle, out mirrored))
                    : Art(key switch { 'J' => "fire", 'K' => "melee", 'L' => "hop", _ => "jump" });
                var image = Picture(c.keyRow, sprite, glyph * (arrow ? .43f : .53f), Color.white);
                image.rectTransform.anchoredPosition = at;
                image.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
                if (mirrored) image.rectTransform.localScale = new Vector3(-1, 1, 1);
            }
            if (!c.hold) return;
            c.bar = Picture(c.keyRow, Round.Block, 1f, Amber);
            c.bar.rectTransform.sizeDelta = new Vector2(glyph * 1.7f, 4f); c.bar.rectTransform.anchoredPosition = new Vector2(0, -high / 2f + 1f);
            c.bar.type = Image.Type.Filled; c.bar.fillMethod = Image.FillMethod.Horizontal;
        }

        void DrawRow(bool fallen)
        {
            foreach (var c in cells)
            {
                c.shake = Mathf.Max(0f, c.shake - Time.unscaledDeltaTime);
                c.flash = Mathf.Max(0f, c.flash - Time.unscaledDeltaTime * 2.2f);
                if (!c.root) continue;
                float side = c.root.sizeDelta.y, r = side * .375f;
                DrawKeys(c, side);
                c.root.anchoredPosition = c.home + Shaking(c, 7f);
                c.frame.color = !c.icon ? new Color(.62f, .62f, .62f, .8f) : Color.white;
                c.art.enabled = c.icon; c.art.sprite = c.icon;
                c.art.color = fallen ? new Color(.45f, .45f, .48f) : c.passive ? new Color(.7f, .7f, .7f, .8f) : c.cooling > 0f ? new Color(.6f, .6f, .64f) : Color.white;
                c.cool.rectTransform.sizeDelta = new Vector2(2 * r, 2 * r * c.cooling);
                if (c.left.text != c.seconds) c.left.text = c.seconds;
                float light = c.fingers > 0 && c.icon && !c.passive || c.flash > 0f ? 1f : c.working ? .55f + .45f * Mathf.Sin(Time.unscaledTime * 7f) : 0f;
                c.glow = Mathf.MoveTowards(c.glow, light, Time.unscaledDeltaTime * 10f);
                c.lit.color = new Color(1, 1, 1, c.glow);
                if (c.bar) c.bar.fillAmount = Mathf.Repeat(Time.unscaledTime * .8f, 1.25f) / 1.25f;
            }
        }

        Vector2? CellAt(int slot) => Find("Row") is { } row && slot >= 0 && slot < cells.Length ? row.at + cells[slot].home : null;
        int RowAt(Vector2 at)
        {
            if (Find("Row") is not { } row) return -1;
            var d = at - row.at;
            if (Mathf.Abs(d.x) >= row.wide || d.y < -row.r - 10f || d.y > row.r + 14f) return -1;
            return SlotAt(Mathf.Clamp(Mathf.FloorToInt((d.x + row.wide) / rowStep), 0, cells.Length - 1));
        }

        // ---------------------------------------------------------------- one touch casts it

        int chord = -1, chordAt = -1, selfPressed = -1;
        /// J+L or K+L this frame, by a short slide or a button of its own: PlayerController.RapidSlot or ComboSlot, else -1.
        internal static int Chord => shown && shown.chordAt == Time.frameCount ? shown.chord : -1;

        void Cast(ref Finger f, int slot)
        {
            var c = cells[slot];
            if (!c.icon || c.passive) return;
            CancelAuto();
            if (slot >= SkillLoadout.Cores) { f.key1 = (int)GameKey.Skill1 + slot - SkillLoadout.Cores; Press((GameKey)f.key1); return; }
            int route = SkillLoadout.CoreRoute(slot);
            if (route is PlayerController.RapidSlot or PlayerController.ComboSlot) { Both(ref f, route); return; }
            if (c.cooling > 0f || route == PlayerController.RideSlot && Own is { EvadeCoolingDown: true }) { c.shake = .28f; GameAudio.Play(GameAudio.Cue.Denied); return; }
            StartAuto(route);
        }

        /// The two keys of `route` at once, held as long as the finger is.
        void Both(ref Finger f, int route)
        {
            chord = route; chordAt = Time.frameCount;
            int first = (int)(route == PlayerController.RapidSlot ? GameKey.Fire : GameKey.Melee);
            // the press itself is the chord's: these only say the keys are down
            if (f.key1 < 0) { f.key1 = first; Press((GameKey)first, false); f.key2 = (int)GameKey.Hop; Press(GameKey.Hop, false); }
            else { f.key2 = f.key1 == (int)GameKey.Hop ? first : (int)GameKey.Hop; Press((GameKey)f.key2, false); }
        }

        // what one touch does over time: 长按J until it is full, 长按K long enough, 空格+L the jump and then L at its top. As long as by hand; 闪避 or
        // any other button breaks it off.
        int auto = -1, autoHolds = -1, lateKey = -1; float autoSince, lateAt; bool autoHopped, autoFlew;

        void StartAuto(int route, bool jumping = false)
        {
            CancelAuto();
            auto = route; autoSince = Time.time; autoHopped = autoFlew = false;
            if (jumping) return;
            selfPressed = Time.frameCount;   // the walking thumb draws no 搓招 into it
            Hold(route == PlayerController.ChargeSlot ? GameKey.Fire : route == PlayerController.TechniqueSlot ? GameKey.Melee : GameKey.Jump);
        }
        void Hold(GameKey key) { Free(ref autoHolds); autoHolds = (int)key; Press(key); }
        void Free(ref int key) { if (key >= 0) held[key]--; key = -1; }

        void CancelAuto()
        {
            if (auto < 0) return;
            // let go a moment later: the button that broke it off is heard first, and takes the charge back
            Free(ref lateKey); lateKey = autoHolds; lateAt = Time.unscaledTime + .12f;
            auto = autoHolds = -1;
        }

        PlayerController Own
        {
            get
            {
                if (LanSession.InGame) return null;   // by the clock then: the hero is on the host's machine
                if (!level) level = LevelHud.Level;
                return level ? level.Player : null;
            }
        }
        static float FullCharge(PlayerController p)
        {
            if (p) return p.Def.chargeSeconds;
            var mine = System.Array.Find(LanSession.Slots, s => s != null && s.seat == LanSession.LocalSeat);
            return mine != null && LanSession.ValidCharacter(mine.character) ? CharacterDef.Roster[mine.character].chargeSeconds : 1.7f;
        }

        void TickAuto()
        {
            if (lateKey >= 0 && Time.unscaledTime >= lateAt) Free(ref lateKey);
            if (auto < 0) return;
            var p = Own; float t = Time.time - autoSince;
            if (auto == PlayerController.ChargeSlot)
            {
                float full = FullCharge(p);
                if (p ? t > .1f && p.RangedChargeProgress >= 1f || t > .4f && p.RangedChargeProgress < 0f || t > full + .5f : t > full + .1f) End();   // nothing to charge: J has something else to fire
            }
            else if (auto == PlayerController.TechniqueSlot) { if (t >= PlayerController.HoldMeleeSeconds + (p ? .06f : .12f)) End(); }
            else if (!autoHopped)
            {
                autoFlew |= p && p.State == PlayerState.Air;
                bool top = p ? p.AtJumpPeak && p.JumpAge >= .46f : t >= .3f;
                if (top) { autoHopped = true; autoSince = Time.time; Hold(GameKey.Hop); }
                else if (t > 1f || p && p.State != PlayerState.Air && (autoFlew || t > .4f)) End();   // he never left the floor, or something took him
            }
            else if (t >= .05f && !Staying()) End();   // held, 空中 L keeps going

            void End() { Free(ref autoHolds); auto = -1; }
            bool Staying()
            {
                foreach (var f in fingers) if (f.on && (f.flicked && f.key1 == (int)GameKey.Jump || f.cell >= 0 && SkillLoadout.CoreRoute(f.cell) == PlayerController.RideSlot)) return true;
                return false;
            }
        }

        // ---------------------------------------------------------------- 短滑

        /// How far (millimetres on the glass) and how soon after the press a slide counts, and how far off the other button's direction.
        internal static float FlickMillimetres = 4f, FlickSeconds = .25f, FlickAngle = 40f;
        float FlickReach => Mathf.Clamp((Screen.dpi > 60f ? FlickMillimetres / 25.4f * Screen.dpi / unit : FlickMillimetres * 16.5f), 30f, 110f);

        static readonly (string from, string to, int route)[] Slides = {
            ("Fire", "Hop", PlayerController.RapidSlot), ("Hop", "Fire", PlayerController.RapidSlot),
            ("Melee", "Hop", PlayerController.ComboSlot), ("Hop", "Melee", PlayerController.ComboSlot), ("Jump", "Hop", PlayerController.RideSlot) };

        /// A quick slide off the button just pressed, towards the other one of a pair: it is the start and the way that say which, not what
        /// lies between; at once, not when the finger lifts. What the first press began is taken back as with the keys.
        void Flick(ref Finger f)
        {
            if (Time.unscaledTime - f.since > FlickSeconds) return;   // held by now: a charge or a stance
            var way = f.at - f.start;
            if (way.magnitude < FlickReach) return;
            Knob to = null; int route = -1; float off = FlickAngle;
            foreach (var s in Slides)
            {
                if (s.from != f.knob.id || Find(s.to) is not { } k || !cells[CellOf(s.route)].icon) continue;
                float angle = Vector2.Angle(way, k.at - f.start);
                if (angle <= off) { off = angle; to = k; route = s.route; }
            }
            if (to == null) return;
            Haptics.Play(Buzz.Tick);
            f.flicked = true; f.other = to; to.fingers++;
            hintOn = to; hintSlot = CellOf(route); hintUntil = Time.unscaledTime + .55f;
            if (route != PlayerController.RideSlot) Both(ref f, route);
            else if (cells[hintSlot].cooling <= 0f) { StartAuto(route, true); autoSince = Time.time - (Time.unscaledTime - f.since); }
        }

        Knob hintOn; int hintSlot; float hintUntil;
        Face hint;
        readonly List<(Image dark, Image pale, Knob a, Knob b, int slot)> tracks = new();
        void BuildSlides()
        {
            tracks.Clear(); hintOn = null;
            foreach (var (a, b, route) in Slides)
            {
                if (a == "Hop" || Find(a) is not { } from || Find(b) is not { } to) continue;
                var d = to.at - from.at; float gap = d.magnitude - from.r - to.r;
                if (gap < 8f) continue;
                Image Line(float thick, Color color)
                {
                    var line = Picture(play, Round.Block, 1f, color); var t = line.rectTransform;
                    t.sizeDelta = new Vector2(gap - 6f, thick); t.anchorMin = t.anchorMax = Vector2.zero;
                    t.anchoredPosition = from.at + d.normalized * (from.r + gap / 2f); t.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                    t.SetAsFirstSibling();
                    return line;
                }
                var pale = Line(8f, Color.clear); var dark = Line(16f, Color.clear);
                tracks.Add((dark, pale, from, to, CellOf(route)));
            }
            var holder = Rect("短滑", play, Vector2.zero, Vector2.zero);
            hint = Picture(holder, 74f); hint.root.gameObject.SetActive(false);
        }
        void DrawSlides(bool fallen)
        {
            foreach (var t in tracks)
            {
                float a = cells[t.slot].icon && !fallen && !Recording && !t.a.ghost && !t.b.ghost ? cells[t.slot].cooling > 0f ? .45f : 1f : 0f;
                a *= Mathf.Lerp(1f, .3f, ringOpen);
                t.dark.color = new Color(.05f, .04f, .035f, .2f * a); t.pale.color = new Color(.86f, .74f, .55f, .055f * a);
            }
            bool up = hintOn != null && Time.unscaledTime < hintUntil && !editing;
            if (hint.root.gameObject.activeSelf != up) hint.root.gameObject.SetActive(up);
            if (!up) return;
            ((RectTransform)hint.root.parent).anchoredPosition = hintOn.at;
            hint.root.localScale = Vector3.one * (hintOn.r / 74f);
            Show(hint, cells[hintSlot], fallen, 1f);
        }

        // ---------------------------------------------------------------- the key one slides from

        const float RingReach = 196f, RingDead = 42f;
        RectTransform ring;
        CanvasGroup ringGroup;
        Image ringPicked;
        readonly Face[] ringFaces = new Face[8], ringSmall = new Face[8];
        readonly RectTransform[] ringSpots = new RectTransform[8];
        readonly Image[] ringFrames = new Image[8];
        bool ringUp; float ringOpen; int ringPick = -1;
        Vector2 ringFrom, ringAt;

        static Vector2 RingWay(int key) { float a = (90f - 45f * key) * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }

        void BuildRing(Knob k)
        {
            // at rest: the eight in small, each where it will stand
            for (int i = 0; i < 8; i++)
            {
                var spot = Rect("小 " + (i + 1), k.root, RingWay(i) * k.r * .6f, Vector2.zero);
                ringSmall[i] = Picture(spot, k.r * .2f);
            }
            ring = Rect("技能环", play, k.at, Vector2.zero);
            ringGroup = ring.gameObject.AddComponent<CanvasGroup>(); ringGroup.alpha = 0f; ringGroup.blocksRaycasts = false;
            Picture(ring, Round.Disc, RingReach + 72f, new Color32(14, 12, 11, 125));
            for (int i = 0; i < 8; i++)
            {
                ringSpots[i] = Rect("键 " + (i + 1), ring, RingWay(i) * RingReach, Vector2.zero);
                ringFaces[i] = Picture(ringSpots[i], 58f);
                ringFrames[i] = Picture(ringSpots[i], Art("skill-frame"), 58f, Color.white);
            }
            Picture(ring, Art("skill-frame"), 52f, new Color(1, 1, 1, .9f));
            for (int s = -1; s <= 1; s += 2)
            {
                var stroke = Picture(ring, Round.Block, 1f, Words); stroke.rectTransform.sizeDelta = new Vector2(46f, 7f); stroke.rectTransform.localEulerAngles = new Vector3(0, 0, 45f * s);
            }
        }
        void OpenRing(Vector2 at)
        {
            CancelAuto();
            var k = Find("Slide");
            ringUp = true; ringPick = -1; ringFrom = at;
            // near the glass's edge it opens further in; the finger's way still counts from where it is
            float m = RingReach + 66f;
            ringAt = new Vector2(Mathf.Clamp(k.at.x, m, wide - m), Mathf.Clamp(k.at.y, m, 1080f - m));
            ring.anchoredPosition = ringAt; ring.SetAsLastSibling();
        }
        void AimRing(Vector2 at)
        {
            var home = Find("Slide").at;
            // near the start its own way counts, further out what the finger points at from the middle
            var way = at - Vector2.Lerp(ringFrom, home, Mathf.Clamp01((at - ringFrom).magnitude / 150f));
            int pick = -1;
            if (way.magnitude >= RingDead) pick = PlayerController.PadDirectionKey(way.normalized);
            if (pick >= 0 && !cells[SkillLoadout.Cores + pick].icon) pick = -1;   // not learned: it cannot be chosen
            if (pick != ringPick && pick >= 0) { GameAudio.Play(GameAudio.Cue.UiFocus); Haptics.Play(Buzz.Tick); }
            ringPick = pick;
        }
        void CloseRing(bool cast)
        {
            int pick = ringPick;
            ringUp = false; ringPick = -1;
            if (cast && pick >= 0) { Press(GameKey.Skill1 + pick); held[(int)GameKey.Skill1 + pick]--; }
        }
        void DrawRing()
        {
            if (Find("Slide") is not { } k || !ring) return;
            float small = 1f - ringOpen;
            for (int i = 0; i < 8; i++)
            {
                var c = cells[SkillLoadout.Cores + i];
                Show(ringSmall[i], c, false, 0f);
                ringSmall[i].root.gameObject.SetActive(small > .5f && c.icon);
                if (ringOpen <= 0f) continue;
                Show(ringFaces[i], c, false, ringOpen);
                ringFaces[i].root.gameObject.SetActive(c.icon);
                bool on = i == ringPick;
                ringSpots[i].localScale = Vector3.one * Mathf.MoveTowards(ringSpots[i].localScale.x, on ? 1.28f : 1f, Time.unscaledDeltaTime * 4f);
                ringFrames[i].sprite = Art(on ? "skill-frame-on" : "skill-frame"); ringFrames[i].color = c.icon ? Color.white : new Color(1, 1, 1, .35f);
            }
            ringGroup.alpha = ringOpen; ring.localScale = Vector3.one * Mathf.Lerp(.7f, 1f, ringOpen);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static Vector2 RingSpot(int key) => shown && shown.ring ? (shown.Find("Slide").at + RingWay(key) * 120f) * shown.unit : default;
        internal static int RingPick => shown ? shown.ringPick : -1;
        internal static bool Automatic => shown && shown.auto >= 0;
        internal static float FlickPixels => shown ? shown.FlickReach * shown.unit : 0f;
        internal static string HintShown => shown && shown.hint != null && shown.hint.root.gameObject.activeSelf ? shown.hintOn.id : null;
        internal static void UseScheme(int n) { if (shown && shown.layouts != null) { shown.scheme = n; shown.Lay(true); } }
#endif
    }
}
