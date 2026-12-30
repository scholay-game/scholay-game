using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 触屏 (主创 12-28): a stick that stands where the left thumb lands, and the buttons under the right one. It only says which
    /// GameKey is down (KeyBinds asks it as one more keyboard), so what a press means is the same as on the keys. On phones only, and put
    /// away while a gamepad is in use (PadInHand). Which buttons stand, where, how big and how clear is the player's own (TouchLayout; the
    /// page is TouchPad.Edit). Skills, chords and the short slide are in TouchPad.Skills.
    /// The stick's base stays where the thumb came down until it is lifted (主创 12-28 「不能被拖拽走」).
    /// Sizes are in 1080ths of the screen's height, from the side the button hangs on. The buttons are carved stones with a sign and no word (主创 12-28 「按键就用这套」): Resources/Sprites/touch-*,
    /// each also as it looks pressed (-on).
    internal sealed partial class TouchPad : MonoBehaviour
    {
        const float DeadZone = 26f, StickReach = 120f, Near = 1.18f;

        static TouchPad shown;
        /// This machine is played by touch (a phone, or switched on for a check).
        internal static bool Live => shown;
        /// The player's fingers are what plays now: no key names on the prompts.
        internal static bool InUse => shown && PadInHand.Touch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isMobilePlatform) Begin();
        }

        internal static void Begin()
        {
            if (shown) return;
            var go = new GameObject("触屏");
            DontDestroyOnLoad(go);
            shown = go.AddComponent<TouchPad>();
        }
        internal static void End() { if (shown) Destroy(shown.gameObject); }

        // ---------------------------------------------------------------- what KeyBinds asks

        static readonly int Keys = Enum.GetValues(typeof(GameKey)).Length;
        readonly int[] held = new int[Keys], downAt = new int[Keys];
        Vector2 stick;
        int backAt = -1, chatAt = -1;

        internal static bool Down(GameKey key) => shown && shown.downAt[(int)KeyOf(key)] == Time.frameCount;
        internal static bool Held(GameKey key) => shown && shown.held[(int)KeyOf(key)] > 0;
        /// One button for 互动 and 上车/开箱, as on a gamepad.
        static GameKey KeyOf(GameKey key) => key == GameKey.Ride ? GameKey.Interact : key;
        internal static Vector2 Stick => shown ? shown.stick : Vector2.zero;
        /// Every frame of play, before the hero acts: the thumb's way into the 搓招 reader; on the frame 射击 or 近战 goes down, what it
        /// drew (TouchMotion.Pack), 0 for nothing.
        internal static int Motion(float facing)
        {
            if (!InUse) return 0;
            shown.motion.Feed(shown.pulled / StickReach, Time.unscaledTime, facing);
            if (!Down(GameKey.Fire) && !Down(GameKey.Melee) || shown.selfPressed == Time.frameCount) return 0;
            string drawn = shown.motion.Take(Time.unscaledTime, out float faced);
            return TouchMotion.Pack(drawn, faced);
        }
        /// The directions drawn so far, for 录搓招.
        internal static string Drawing => shown ? shown.motion.Peek(Time.unscaledTime) : "";
        readonly TouchMotion motion = new();
        Vector2 pulled;   // the thumb from the stick's middle, in units
        /// 菜单 while playing, 返回 on a page: what Esc does.
        internal static bool Back => shown && shown.backAt == Time.frameCount;
        /// 打字, alone too: what one types goes into 游玩记录 (主创 12-28 「不联机也得有吧」). What Enter does.
        internal static bool Chats => shown && shown.chatAt == Time.frameCount;
        internal static bool AnyDown
        {
            get
            {
                if (shown) foreach (int at in shown.downAt) if (at == Time.frameCount) return true;
                return false;
            }
        }

        // ---------------------------------------------------------------- what the game tells it

        static int offeredAt = -10, playedAt = -10;
        /// Something here answers to 互动 this frame: its button stands.
        internal static void Offer() => offeredAt = Time.frameCount;
        static bool Offered => Time.frameCount - offeredAt <= 2;

        /// What is cast from a main button: `slide` with 闪避 as well (its left half counts), else by holding it (the right half). 0 = ready.
        internal static void ShowCore(GameKey key, bool slide, float cooling)
        {
            if (!shown) return;
            foreach (var k in shown.knobs) if (k.does == Does.Key && k.key == key) { if (slide) k.slideCool = cooling; else k.holdCool = cooling; }
        }
        static float notedAt = -10f;
        /// The line just typed is in the record: 打字 lights up.
        internal static void Noted() => notedAt = Time.unscaledTime;

        // ---------------------------------------------------------------- the buttons

        enum Does { Key, Skill, Back, Chat, Chord, Ring, Row, Stick }
        sealed class Knob
        {
            internal string id; internal Does does; internal GameKey key; internal int slot;   // Skill, Chord: which slot of the row
            internal Vector2 at; internal float r, clear, wide; internal bool ghost;   // wide: half of what is no circle; ghost: put away, drawn only on the page
            internal RectTransform root; internal CanvasGroup group; internal Image stone, lit;
            internal Arc slide, hold; internal float slideCool, holdCool; internal Face face;
            internal int fingers; internal float glow, stretch = 1f;   // stretch: the size being dragged, over the one it was built at
        }
        /// One skill's picture: its icon cut round, the cooldown running round it, the seconds left.
        sealed class Face { internal RectTransform root; internal Vector2 home; internal Image icon, cool; internal Text seconds; internal CanvasGroup loud; }
        /// Half of a button's rim: a dark groove the amber climbs back up as the move comes back.
        sealed class Arc { internal Image groove, amber; }

        readonly List<Knob> knobs = new();
        Knob interact, back, chat;
        RectTransform pad, stickBase, stickKnob, play;
        Canvas canvas;
        CanvasGroup playGroup;
        (int w, int h, Rect safe) laidFor;
        float unit = 1f, wide;   // screen pixels in one unit; the screen's width in units
        Vector2 foot, glass;     // the safe area's lower left corner and its size, in units (TouchLayout)
        List<TouchLayout> layouts;
        int scheme;
        TouchLayout Layout => layouts[scheme];

        static readonly Color32 Words = new(242, 228, 190, 255), Amber = new(214, 150, 62, 255), Groove = new(20, 16, 14, 255), Cannot = new(128, 131, 138, 255);
        const float Big = 1.05f;   // a stone's chipped rim stands a little past the round one presses

        void Awake()
        {
            Array.Fill(downAt, -1);
            for (int i = 0; i < cells.Length; i++) cells[i] = new Cell();
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 950;   // 返回 stands over the menu's pages (900)
            InputSystem.onAfterUpdate += Read;
        }

        void OnDestroy()
        {
            InputSystem.onAfterUpdate -= Read;
            if (shown == this) shown = null;
        }

        void OnApplicationFocus(bool on) { if (!on) LetGo(); }
        void OnApplicationPause(bool on) { if (on) LetGo(); }

        void Lay(bool again = false)
        {
            var now = (Screen.width, Screen.height, Screen.safeArea);
            bool turned = !now.Equals(laidFor);
            if (!again && !turned) return;
            laidFor = now;
            LetGo();
            unit = Screen.height / 1080f; wide = Screen.width / unit;
            canvas.scaleFactor = unit;
            // clear of the notch or the island, and of the glass's round corners; the home bar only takes what is under the thumb's reach
            float left = Mathf.Max(100f, Screen.safeArea.xMin / unit + 6f), right = wide - Mathf.Max(100f, (Screen.width - Screen.safeArea.xMax) / unit + 6f);
            foot = new Vector2(left, Mathf.Max(0f, Screen.safeArea.yMin / unit - 60f)); glass = new Vector2(right, 1080f) - foot;
            if (layouts == null || turned)
            {
                var first = Shipped();
                layouts = layouts == null ? TouchLayout.Load(first, out scheme) : layouts.ConvertAll(l => l.Mended(first[Mathf.Min(layouts.IndexOf(l), first.Count - 1)]));
            }
            if (pad) { pad.gameObject.SetActive(false); Destroy(pad.gameObject); }
            knobs.Clear();
            interact = back = chat = null;
            foreach (var c in cells) c.root = null;
            pad = Rect("键", transform, Vector2.zero, Vector2.zero);
            pad.anchorMin = pad.anchorMax = pad.pivot = Vector2.zero;
            play = Rect("战斗键", pad, Vector2.zero, Vector2.zero);
            playGroup = play.gameObject.AddComponent<CanvasGroup>(); playGroup.blocksRaycasts = false;
            foreach (var part in Layout.parts) if (part.shown || Ghosted(part) || Recording && part.id is "Fire" or "Melee" or "Jump" && Recording) Build(part);
            BuildSlides();
            StickHome();
            if (editing) BuildEdit();
        }
        Vector2 Spot(TouchLayout.Part part) => foot + TouchLayout.Drawn(part, glass);
        Knob Find(string id) { foreach (var k in knobs) if (k.id == id) return k; return null; }

        void Build(TouchLayout.Part part)
        {
            var at = Spot(part); float r = part.R; string id = part.id;
            Knob k;
            if (id == "Stick")
            {
                k = new Knob { does = Does.Stick, root = Rect("摇杆底", play, at, new Vector2(2 * r, 2 * r)) };
                knobs.Add(k);
                stickBase = k.root; k.group = stickBase.gameObject.AddComponent<CanvasGroup>(); k.group.blocksRaycasts = false;
                stickShade = Picture(stickBase, Round.Disc, r, Color.clear); stickRing = Picture(stickBase, Art("stick-base"), r, Color.clear);
                stickKnob = Rect("摇杆", stickBase, Vector2.zero, new Vector2(.85f * r, .85f * r));
                stickStone = Picture(stickKnob, Art("stick-knob"), r * .427f, Color.clear); stickLit = Picture(stickKnob, Art("stick-knob-on"), r * .427f, Color.clear);
            }
            else if (id == "Row") k = BuildRow(part, at);
            else if (id == "Slide") { k = Make(Does.Ring, default, at, r, "skill-frame"); BuildRing(k); }
            else if (id == "Chat") k = chat = Make(Does.Chat, default, at, r, "chat");
            else if (id == "Menu")
            {
                k = back = Make(Does.Back, default, at, r, "menu");
                k.root.SetParent(pad, false);   // it stays on the pages
                backSays = "menu";
            }
            else if (id.StartsWith("Skill") && char.IsDigit(id[^1]))
            {
                k = Make(Does.Skill, default, at, r, "skill-frame");
                k.slot = SkillLoadout.Cores + id[5] - '1'; k.face = Picture(k.root, r * Big);
            }
            else if (id is "ChordJ" or "ChordK")
            {
                k = Make(Does.Chord, default, at, r, "skill-frame");
                k.slot = CellOf(id == "ChordJ" ? PlayerController.RapidSlot : PlayerController.ComboSlot); k.face = Picture(k.root, r * Big);
            }
            else
            {
                var key = (GameKey)Enum.Parse(typeof(GameKey), id);
                k = Key(key, id.ToLowerInvariant(), at, r);
                if (key == GameKey.Interact) interact = k;
            }
            k.id = id; k.at = at; k.r = r; k.clear = part.clear; k.wide = part.wide * part.size; k.ghost = !part.shown && !Recording;
        }
        string backSays;
        Image stickShade, stickRing, stickStone, stickLit;
        float stickHeld;   // 0 at rest, faint; 1 under the thumb
        bool stickStays => Layout.stickStays;

        Vector2 StickRest => Spot(Layout["Stick"]);
        float Reach => StickReach * Layout["Stick"].size;
        void StickHome() { if (stickBase) { stickBase.anchoredPosition = StickRest; stickKnob.anchoredPosition = Vector2.zero; } }

        Knob Make(Does does, GameKey key, Vector2 at, float r, string art)
        {
            var root = Rect(does == Does.Key ? key.ToString() : does.ToString(), play, at, new Vector2(2 * r, 2 * r));
            var k = new Knob { does = does, key = key, at = at, r = r, root = root, group = root.gameObject.AddComponent<CanvasGroup>() };
            k.group.blocksRaycasts = false;
            k.stone = Picture(root, Art(art), r * Big, Color.white); k.lit = Picture(root, Art(art + "-on"), r * Big, Color.clear);
            knobs.Add(k);
            return k;
        }
        Knob Key(GameKey key, string art, Vector2 at, float r)
        {
            var k = Make(Does.Key, key, at, r, art);
            if (key is GameKey.Fire or GameKey.Melee) { k.slide = Half(k.root, r * Big, true); k.hold = Half(k.root, r * Big, false); }
            else if (key == GameKey.Jump) k.slide = Half(k.root, r * Big, true);
            return k;
        }
        static Sprite Art(string name) => GameSprites.Get("touch-" + name);

        /// From 20 degrees beside the bottom, 140 degrees up the left or the right side.
        const float ArcSpan = 140f / 360f;
        static Arc Half(RectTransform root, float r, bool left)
        {
            Image Side(Sprite sprite, Color color)
            {
                var i = Picture(root, sprite, r * .9f, color);
                i.rectTransform.localEulerAngles = new Vector3(0, 0, left ? -20 : 20);
                i.type = Image.Type.Filled; i.fillMethod = Image.FillMethod.Radial360; i.fillOrigin = 0; i.fillClockwise = left; i.fillAmount = ArcSpan;
                i.enabled = false;
                return i;
            }
            return new Arc { groove = Side(Round.Wide, Groove), amber = Side(Round.Ring, Amber) };
        }
        static void Climb(Arc arc, float cooling)
        {
            if (arc == null) return;
            arc.groove.enabled = arc.amber.enabled = cooling > 0f;
            arc.amber.fillAmount = ArcSpan * (1f - Mathf.Clamp01(cooling));
        }

        /// Between the frame and its dark ground, so the frame's rim lies over the picture's edge.
        static Face Picture(RectTransform on, float R)
        {
            var root = Rect("技能", on, Vector2.zero, new Vector2(2 * R, 2 * R));
            root.SetAsFirstSibling();
            float r = R * .86f;
            Picture(root, Round.Disc, R * .9f, new Color32(24, 20, 18, 255));
            var cut = Picture(root, Round.Disc, r, Color.white);
            cut.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var f = new Face { root = root, home = Vector2.zero };
            f.icon = Picture(cut.rectTransform, null, r * 1.02f, Color.white);   // a square tile: the round cut takes its corners
            f.cool = Picture(root, Round.Disc, r, new Color32(8, 8, 10, 175));
            f.cool.type = Image.Type.Filled; f.cool.fillMethod = Image.FillMethod.Radial360; f.cool.fillOrigin = 2; f.cool.fillClockwise = false;
            f.seconds = Say(root, "", Mathf.RoundToInt(R * .66f));
            f.seconds.fontStyle = FontStyle.Bold; f.seconds.GetComponent<Outline>().effectDistance = new Vector2(3, -3);   // read over a bright icon
            f.loud = f.seconds.gameObject.AddComponent<CanvasGroup>(); f.loud.ignoreParentGroups = true; f.loud.blocksRaycasts = false;   // as clear as ever on a half clear button
            return f;
        }

        // ---------------------------------------------------------------- the fingers

        struct Finger
        {
            internal bool on, stick, flicked; internal Knob knob, other; internal int cell;   // cell: one of the row's, else -1
            internal int key1, key2;   // the GameKeys it holds down, else -1
            internal Vector2 start, at; internal float since;
        }
        readonly Finger[] fingers = new Finger[10];
        readonly int[] seen = new int[10];

        bool Playing => PadInHand.Touch && !LanMenu.BlocksInput && Time.frameCount - playedAt <= 3;
        /// 录搓招 on the skill board: the stick and the buttons that end or clear it stand over the page.
        bool Recording => PadInHand.Touch && LanMenu.RecordsMotion;
        LevelDirector level;
        /// A story page or the flight away from the camp: a tap anywhere turns it.
        bool Tells
        {
            get
            {
                if (LanMenu.BlocksInput) return false;
                if (!level) level = LevelHud.Level;
                return level && level.Story && level.Story.Showing || LanWorld.StoryVisible || CampFlight.Running;
            }
        }

        void Read()
        {
            if (InputState.currentUpdateType is not (InputUpdateType.Dynamic or InputUpdateType.Manual)) return;
            if (laidFor.w == 0) return;
            TickAuto();
            var screen = Touchscreen.current;
            if (screen == null) return;
            for (int i = 0; i < fingers.Length && i < screen.touches.Count; i++)
            {
                var t = screen.touches[i];
                int id = t.touchId.ReadValue();
                var phase = t.phase.ReadValue();
                bool on = phase is UnityEngine.InputSystem.TouchPhase.Began or UnityEngine.InputSystem.TouchPhase.Moved or UnityEngine.InputSystem.TouchPhase.Stationary;
                var at = t.position.ReadValue() / unit;
                if (editing) { ReadEdit(i, id, phase, at); continue; }
                if (id != seen[i])
                {   // a new finger, also one that came and went between two frames
                    if (fingers[i].on) Up(ref fingers[i]);
                    seen[i] = id;
                    if (id != 0 && phase != UnityEngine.InputSystem.TouchPhase.None) Begin(ref fingers[i], at);
                }
                if (!fingers[i].on) continue;
                if (on) Move(ref fingers[i], at); else Up(ref fingers[i]);
            }
        }

        /// A finger, or the button that does it for him (TickAuto), holds `key`; `down` false: held, without a press of its own.
        void Press(GameKey key, bool down = true) { held[(int)key]++; if (down) downAt[(int)key] = Time.frameCount; }

        void Begin(ref Finger f, Vector2 at)
        {
            f = new Finger { on = true, cell = -1, key1 = -1, key2 = -1, start = at, at = at, since = Time.unscaledTime };
            PadInHand.Touched();
            if (back != null && back.group.alpha > 0f && Hits(back, at) < 1f) { backAt = Time.frameCount; Lit(ref f, back); return; }
            bool records = Recording;
            if (!records)
            {
                if (Tells) { downAt[(int)GameKey.Fire] = Time.frameCount; return; }
                if (!Playing) return;
                if (MazeMiniMap.TouchAt(at * unit)) { downAt[(int)GameKey.Map] = Time.frameCount; return; }
                if (MazeMiniMap.Steering) return;
            }
            Knob best = null; float near = Near;
            foreach (var k in knobs)
            {
                if (k.group.alpha <= 0f || k.does is Does.Back or Does.Stick or Does.Row || (k.does is Does.Skill or Does.Chord) && !cells[k.slot].icon) continue;
                float d = Hits(k, at);
                if (d < near) { near = d; best = k; }
            }
            if (best != null)
            {
                Lit(ref f, best);
                switch (best.does)
                {
                    case Does.Key: CancelAuto(); f.key1 = (int)best.key; Press(best.key); break;
                    case Does.Chat: chatAt = Time.frameCount; break;
                    case Does.Skill: Cast(ref f, best.slot); break;
                    case Does.Chord: Cast(ref f, best.slot); break;
                    case Does.Ring: OpenRing(at); break;
                }
                return;
            }
            if (!records && RowAt(at) is var cell && cell >= 0) { f.cell = cell; cells[cell].fingers++; Cast(ref f, cell); return; }
            var rest = StickRest;
            bool leftHand = rest.x < wide / 2f;
            if (stickStays ? (at - rest).magnitude < 1.35f * Layout["Stick"].R : (leftHand ? at.x < wide * .42f : at.x > wide * .58f) && at.y < 860f)
            {
                foreach (var other in fingers) if (other.on && other.stick) return;
                f.stick = true;
                if (!stickStays) stickBase.anchoredPosition = at;
                stickKnob.anchoredPosition = Vector2.zero;
            }
        }

        static float Hits(Knob k, Vector2 at) => (at - k.at).magnitude / Mathf.Max(k.r, k.does == Does.Chord ? k.r : 62f);   // never less than a thumb's 44 points, but for the two between their neighbours
        static void Lit(ref Finger f, Knob k) { f.knob = k; k.fingers++; }

        void Move(ref Finger f, Vector2 at)
        {
            f.at = at;
            if (f.stick)
            {
                var pull = at - stickBase.anchoredPosition;
                stickKnob.anchoredPosition = Vector2.ClampMagnitude(pull, Reach);
                stick = Walk(pull);
                pulled = pull / Layout["Stick"].size;
                return;
            }
            if (f.knob == null) return;
            if (f.knob.does == Does.Ring) AimRing(at);
            else if (f.knob.does == Does.Key && !f.flicked) Flick(ref f);
        }

        /// Full speed in any direction past the dead zone; near level or near upright it is exactly that, so a walk along the
        /// floor does not drift in depth.
        internal static Vector2 Walk(Vector2 pull)
        {
            if (pull.magnitude < DeadZone) return Vector2.zero;
            pull.Normalize();
            const float Straight = .24f;   // about 14 degrees
            if (Mathf.Abs(pull.y) < Straight) return new Vector2(Mathf.Sign(pull.x), 0f);
            if (Mathf.Abs(pull.x) < Straight) return new Vector2(0f, Mathf.Sign(pull.y));
            return pull;
        }

        /// `lifted`: by the player, not because the buttons went away.
        void Up(ref Finger f, bool lifted = true)
        {
            if (f.stick) { stick = pulled = Vector2.zero; StickHome(); }
            if (f.key1 >= 0) held[f.key1]--;
            if (f.key2 >= 0) held[f.key2]--;
            if (f.cell >= 0) cells[f.cell].fingers--;
            if (f.other != null) f.other.fingers--;
            if (f.knob != null)
            {
                f.knob.fingers--;
                if (f.knob.does == Does.Ring) CloseRing(lifted);
            }
            f = default;
        }

        void LetGo()
        {
            for (int i = 0; i < fingers.Length; i++) if (fingers[i].on) Up(ref fingers[i], false);
            CancelAuto();
        }

        // ---------------------------------------------------------------- drawing

        /// On the floor: nothing on the buttons answers.
        bool HeroDown
        {
            get
            {
                if (LanSession.InGame) return LanWorld.TrySeatState(LanSession.LocalSeat, out _, out int hp, out _) && hp <= 0;
                if (!level) level = LevelHud.Level;
                return level && level.Player && level.Player.Hp <= 0;
            }
        }

        bool recorded;
        void Update()
        {
            bool records = Recording;
            Lay(records != recorded);
            recorded = records;
            if (editing) { UpdateEdit(); return; }
            bool playing = Playing, tells = Tells, steering = MazeMiniMap.Steering;
            bool fighting = playing && !tells && !steering || records;
            if (!fighting)
            {
                for (int i = 0; i < fingers.Length; i++) if (fingers[i].on && (back == null || fingers[i].knob != back)) Up(ref fingers[i], false);
                CancelAuto();
            }
            playGroup.alpha = fighting ? 1f : 0f;
            bool page = LanMenu.BlocksInput;
            string says = page ? "back" : "menu";
            if (back != null && backSays != says) { backSays = says; back.stone.sprite = Art(says); back.lit.sprite = Art(says + "-on"); }
            bool seesBack = PadInHand.Touch && (page ? LanMenu.CanGoBack : playing);
            if (!fighting && !page) { if (back != null) back.group.alpha = seesBack ? Mathf.Lerp(back.clear, 1f, back.glow) : 0f; return; }
            bool fallen = HeroDown && !records;
            DrawKnobs(fallen);
            if (back != null) back.group.alpha = seesBack ? page ? 1f : Mathf.Lerp(back.clear, 1f, back.glow) : 0f;
            if (records) foreach (var k in knobs) if (k != back) k.group.alpha = k.does == Does.Stick || k.does == Does.Key && k.key is GameKey.Fire or GameKey.Melee or GameKey.Jump && k.does == Does.Key ? 1f : 0f;
        }

        void DrawKnobs(bool fallen)
        {
            bool onStick = false;
            foreach (var finger in fingers) onStick |= finger.on && finger.stick;
            stickHeld = Mathf.MoveTowards(stickHeld, onStick ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            float idle = editing ? .85f : Layout["Stick"].clear;   // 主创 12-28: three tenths while nobody holds it
            stickShade.color = new Color32(16, 14, 12, (byte)Mathf.Lerp(30, 70, stickHeld));
            stickRing.color = new Color(1, 1, 1, Mathf.Lerp(idle, .85f, stickHeld));
            stickStone.color = new Color(1, 1, 1, Mathf.Max(.8f, idle)); stickLit.color = new Color(1, 1, 1, stickHeld);
            ringOpen = Mathf.MoveTowards(ringOpen, ringUp ? 1f : 0f, Time.unscaledDeltaTime * 9f);
            foreach (var k in knobs)
            {
                if (k.does == Does.Stick) continue;
                float to = k.fingers > 0 && k.does != Does.Ring ? .94f : 1f;
                k.root.localScale = Vector3.one * (k.stretch * Mathf.MoveTowards(k.root.localScale.x / k.stretch, to, Time.unscaledDeltaTime * 2.5f));
                if (k.does == Does.Row) { k.group.alpha = k.clear; continue; }
                var cell = k.does is Does.Skill or Does.Chord ? cells[k.slot] : null;
                bool fights = cell != null || k.does == Does.Ring || k.does == Does.Key && k.key is GameKey.Fire or GameKey.Melee or GameKey.Hop or GameKey.Jump && k.does == Does.Key;
                bool off = cell != null && !cell.icon || fallen && fights;
                float light = k.fingers > 0 || k == chat && Time.unscaledTime - notedAt < 1.4f ? 1f : cell is { working: true } || k.does == Does.Key && k.key == GameKey.Skills && CanLearn ? .55f + .45f * Mathf.Sin(Time.unscaledTime * 7f) : 0f;
                k.glow = Mathf.MoveTowards(k.glow, off ? 0f : light, Time.unscaledDeltaTime * 10f);
                k.lit.color = new Color(1, 1, 1, k.glow);
                k.stone.color = off ? Cannot : Color.white;   // nothing to press here now
                if (k.key == GameKey.Fire && k.does == Does.Key) k.stone.sprite = Art(off ? "fire-off" : "fire");
                float alpha = Mathf.Lerp(k.clear, 1f, k.glow);
                if (k == interact) alpha = Offered || k.fingers > 0 || editing ? alpha : 0f;
                else if (k.does == Does.Chord && !cell.icon && !editing) alpha = 0f;   // 学会了才有
                else if (cell != null && !cell.icon) alpha *= .5f;   // a slot with no move yet: a faint ring in its place
                if (fights && k.does != Does.Ring) alpha *= Mathf.Lerp(1f, .45f, ringOpen);   // the open ring is what is read then
                k.group.alpha = k.ghost ? .25f : alpha;
                Climb(k.slide, off ? 0f : k.slideCool); Climb(k.hold, off ? 0f : k.holdCool);
                if (k.face != null) Show(k.face, cell, fallen, k.group.alpha > .01f ? 1f : 0f);
            }
            DrawRow(fallen);
            DrawRing();
            DrawSlides(fallen);
        }

        /// One round skill as it is now.
        void Show(Face f, Cell c, bool fallen, float loud)
        {
            f.icon.enabled = c.icon; f.icon.sprite = c.icon;
            f.icon.color = fallen ? new Color(.45f, .45f, .48f) : Color.white;
            f.cool.fillAmount = c.icon ? c.cooling : 0f;
            string says = c.icon ? c.seconds : "";
            if (f.seconds.text != says) f.seconds.text = says;
            f.loud.alpha = loud * playGroup.alpha;
            f.root.anchoredPosition = f.home + Shaking(c, 7f);
        }
        static Vector2 Shaking(Cell c, float far) => c.shake > 0f ? new Vector2(Mathf.Sin(Time.unscaledTime * 70f) * far * c.shake / .28f, 0f) : Vector2.zero;

        static RectTransform Rect(string name, Transform parent, Vector2 at, Vector2 size)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent, false);
            bool top = parent.name is "触屏" or "键" or "战斗键";
            t.anchorMin = t.anchorMax = top ? Vector2.zero : new Vector2(.5f, .5f);
            t.pivot = new Vector2(.5f, .5f);
            t.anchoredPosition = at; t.sizeDelta = size;
            return t;
        }
        static Image Picture(RectTransform parent, Sprite sprite, float r, Color color)
        {
            var i = Rect("图", parent, Vector2.zero, new Vector2(2 * r, 2 * r)).gameObject.AddComponent<Image>();
            i.sprite = sprite; i.color = color; i.raycastTarget = false;
            return i;
        }
        static Text Say(RectTransform parent, string says, int size)
        {
            var t = Rect("字", parent, Vector2.zero, new Vector2(200, 80)).gameObject.AddComponent<Text>();
            t.font = UiSkin.UiFont; t.fontSize = size; t.text = says; t.color = Words;
            t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.gameObject.AddComponent<Outline>().effectColor = new Color32(14, 13, 12, 230);
            return t;
        }

        /// The plain shapes under and over the stones, made once.
        static class Round
        {
            static Sprite disc, ring, wide;
            internal static Sprite Disc => disc ? disc : disc = Make(0f);
            internal static Sprite Ring => ring ? ring : ring = Make(.92f);
            internal static Sprite Wide => wide ? wide : wide = Make(.88f);
            static Sprite block, edge, dashes;
            /// Plain white; a square's outline to stretch, and one in dashes to tile.
            internal static Sprite Block => block ? block : block = Square(4, 0, (x, y) => true);
            internal static Sprite Edge => edge ? edge : edge = Square(24, 8, (x, y) => Rim(x, y, 24, 4));
            internal static Sprite Dashes => dashes ? dashes : dashes = Square(52, 14, (x, y) => Rim(x, y, 52, 2) && (Corner(x, y) || Mathf.Repeat((x < 2 || x > 49 ? y : x) - 14, 24) is >= 6 and < 18));
            static bool Rim(int x, int y, int n, int w) => x < w || y < w || x >= n - w || y >= n - w;
            static bool Corner(int x, int y) => (x < 9 || x > 42) && (y < 9 || y > 42);
            static Sprite Square(int n, int border, Func<int, int, bool> on)
            {
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var a = new Color32[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) a[y * n + x] = new Color32(255, 255, 255, (byte)(on(x, y) ? 255 : 0));
                tex.SetPixels32(a); tex.Apply(false, true);
                return Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * border);
            }
            static Sprite Make(float hollow)
            {
                const int N = 256;
                var tex = new Texture2D(N, N, TextureFormat.Alpha8, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
                var a = new byte[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = new Vector2(x - N / 2f + .5f, y - N / 2f + .5f).magnitude, r = N / 2f - 2f;
                        a[y * N + x] = (byte)(255 * Mathf.Clamp01(r - d) * (hollow > 0f ? Mathf.Clamp01(d - r * hollow) : 1f));
                    }
                tex.SetPixelData(a, 0); tex.Apply(true, true);
                return Sprite.Create(tex, new UnityEngine.Rect(0, 0, N, N), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// For films and checks: where button `name` is on the screen (a GameKey, "Skill1".."Skill8", "Stick", "Back"), in pixels.
        internal static Vector2? At(string name)
        {
            if (!shown || !shown.pad) return null;
            float u = shown.unit;
            if (name == "Stick") return shown.StickRest * u;
            if (name == "Back") name = "Menu";
            if (name.StartsWith("Cell") && int.TryParse(name.Substring(4), out int slot)) return shown.CellAt(slot) is { } cell ? cell * u : null;
            return shown.Find(name) is { } k ? k.at * u : null;
        }
        internal static float Unit => shown ? shown.unit : 1f;
        internal static Vector2 StickFoot => shown && shown.stickBase ? shown.stickBase.anchoredPosition : default;
        internal static bool Fighting => shown && shown.playGroup && shown.playGroup.alpha > 0f;
        internal static bool Offering => Offered;
        internal static bool HasSkill(int key) => shown && shown.cells[SkillLoadout.Cores + key].icon && shown.cells[SkillLoadout.Cores + key].cooling <= 0f;
#endif
    }
}
