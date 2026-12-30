using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // 键位自定义 (主创 12-29): the buttons themselves are dragged about over the fight. The page's panel is LanMenu.TouchKeys; this holds the
    // scheme being changed, the fingers on it and the frames round it. Nothing is kept before 保存.
    internal sealed partial class TouchPad
    {
        bool editing;
        string chosen = "Slide", changing;
        List<TouchLayout> before; int schemeBefore;
        readonly List<(List<TouchLayout> all, int scheme)> undo = new();
        /// Goes up when the panel has something else to say.
        internal static int EditVersion { get; private set; }
        internal static bool Editing => shown && shown.editing;
        internal static TouchLayout Edited => shown.Layout;
        internal static int Scheme => shown.scheme;
        internal static TouchLayout.Part Chosen => shown.Layout[shown.chosen];
        internal static bool CanUndo => shown.undo.Count > 0;
        internal static bool Changed => shown && shown.editing && JsonUtility.ToJson(new Kept { all = shown.layouts, now = shown.scheme }) != JsonUtility.ToJson(new Kept { all = shown.before, now = shown.schemeBefore });
        [Serializable] sealed class Kept { public List<TouchLayout> all; public int now; }

        static List<TouchLayout> CopyOf(List<TouchLayout> all) => all.ConvertAll(l => l.Copy());

        internal static void BeginEdit()
        {
            if (!shown || shown.editing) return;
            var s = shown;
            s.LetGo(); s.stick = s.pulled = Vector2.zero;
            s.before = CopyOf(s.layouts); s.schemeBefore = s.scheme;
            s.undo.Clear(); s.changing = null; s.editing = true;
            s.canvas.sortingOrder = 890;   // under the page's panel (900)
            s.PickShown(); s.Lay(true); EditVersion++;
        }
        internal static void EndEdit(bool keep)
        {
            if (!Editing) return;
            var s = shown;
            if (keep) TouchLayout.Save(s.layouts, s.scheme); else { s.layouts = s.before; s.scheme = s.schemeBefore; }
            s.editing = false; s.before = null; s.undo.Clear();
            s.canvas.sortingOrder = 950;
            s.Lay(true);
            for (int i = 0; i < s.seen.Length; i++) s.seen[i] = 0;
        }

        /// One step of changes begins (`what`: a drag or a slider goes on being the same one until the finger lifts).
        void Note(string what)
        {
            if (what != null && changing == what) return;
            changing = what;
            undo.Add((CopyOf(layouts), scheme));
            if (undo.Count > 40) undo.RemoveAt(0);
        }
        void Redo() { Lay(true); EditVersion++; }
        void PickShown() { if (Layout[chosen] is not { } p || !p.shown && !Ghosted(p)) chosen = Layout["Slide"].shown ? "Slide" : "Fire"; }

        internal static void Undo()
        {
            if (!Editing || shown.undo.Count == 0) return;
            (shown.layouts, shown.scheme) = shown.undo[^1]; shown.undo.RemoveAt(shown.undo.Count - 1);
            shown.changing = null; shown.PickShown(); shown.Redo();
        }
        internal static void PickScheme(int n) { if (Editing && n != shown.scheme) { shown.Note(null); shown.scheme = n; shown.PickShown(); shown.Redo(); } }
        internal static void ResetScheme() { if (!Editing) return; shown.Note(null); shown.layouts[shown.scheme] = shown.Shipped()[shown.scheme]; shown.PickShown(); shown.Redo(); }
        internal static void StickStays(bool on) { if (!Editing) return; shown.Note(null); shown.Layout.stickStays = on; EditVersion++; }
        internal static void ShowChosen(bool on) { if (Editing && TouchLayout.MayHide(shown.chosen)) { shown.Note(null); Chosen.shown = on; shown.Redo(); } }

        /// The four parts one takes or leaves whole.
        internal static readonly (string says, string[] ids)[] Groups = {
            ("滑动键", new[] { "Slide" }), ("顶上一排", new[] { "Row" }), ("小组合键", new[] { "ChordJ", "ChordK" }),
            ("八个摊开", new[] { "Skill1", "Skill2", "Skill3", "Skill4", "Skill5", "Skill6", "Skill7", "Skill8" }) };
        static string[] GroupOf(string id) { foreach (var g in Groups) if (Array.IndexOf(g.ids, id) >= 0) return g.ids; return null; }
        internal static bool GroupOn(int g) => Array.Exists(Groups[g].ids, id => Edited[id].shown);
        internal static void ShowGroup(int g, bool on)
        {
            if (!Editing) return;
            shown.Note(null);
            foreach (string id in Groups[g].ids) Edited[id].shown = on;
            if (on) shown.chosen = Groups[g].ids[0]; else shown.PickShown();
            shown.Redo();
        }
        /// One put away on its own still stands there, pale, so that it can be brought back; of a part taken out whole nothing does.
        bool Ghosted(TouchLayout.Part p) => editing && !p.shown && (GroupOf(p.id) is not { } g || Array.Exists(g, id => Layout[id].shown));

        internal static void SizeChosen(float size) { if (Editing) shown.Resize(size); }
        void Resize(float size)
        {
            var p = Layout[chosen]; Note("size " + chosen);
            float was = p.size;
            TouchLayout.Resize(p, size, glass);
            if (Find(chosen) is { } k) { k.stretch *= p.size / was; k.at = Spot(p); k.root.anchoredPosition = k.at; k.root.localScale = Vector3.one * k.stretch; k.r = p.R; k.wide = p.wide * p.size; }
        }
        internal static void ClearChosen(float clear)
        {
            if (!Editing) return;
            shown.Note("clear " + shown.chosen);
            Chosen.clear = Mathf.Clamp(clear, TouchLayout.Clearest, 1f);
            if (shown.Find(shown.chosen) is { } k) k.clear = Chosen.clear;
        }

        internal static string NameOf(string id) => id switch
        {
            "Fire" => "射击", "Melee" => "近战", "Hop" => "闪避", "Jump" => "跳", "Slide" => "技能滑动键", "Row" => "顶上一排", "ChordJ" => "射击＋闪避", "ChordK" => "近战＋闪避",
            "Interact" => "互动", "Skills" => "技能页", "Gear" => "装备", "Chat" => "打字", "Menu" => "菜单", "Stick" => "摇杆", _ => "技能 " + id[^1],
        };

        // ---------------------------------------------------------------- the fingers

        int dragging = -1; bool sizing, moved; Vector2 grabbed, pressedAt; float sizeFrom, farFrom;

        void ReadEdit(int finger, int id, UnityEngine.InputSystem.TouchPhase phase, Vector2 at)
        {
            bool on = phase is UnityEngine.InputSystem.TouchPhase.Began or UnityEngine.InputSystem.TouchPhase.Moved or UnityEngine.InputSystem.TouchPhase.Stationary;
            if (id != seen[finger])
            {
                seen[finger] = id;
                if (id != 0 && on && dragging < 0 && !LanMenu.OverTouchPanel(at * unit)) Grab(finger, at);
            }
            if (dragging != finger) return;
            if (!on) { dragging = -1; if (moved) Haptics.Play(Buzz.Tick); return; }
            var p = Layout[chosen];
            if (!moved && (at - pressedAt).magnitude < 10f) return;
            moved = true;
            if (sizing) { Resize(sizeFrom * Mathf.Max(.1f, (at - Spot(p)).magnitude) / Mathf.Max(20f, farFrom)); return; }
            Note("move " + chosen);
            TouchLayout.Put(p, at - grabbed - foot, glass);
            if (Find(chosen) is { } k) { k.at = Spot(p); k.root.anchoredPosition = k.at; }
        }
        Vector2 Corner(Knob k) => k.at + new Vector2(Half(k).x + 8f, -Half(k).y - 8f);
        static Vector2 Half(Knob k) => new(k.wide > 0f ? k.wide : k.r, k.r);

        void Grab(int finger, Vector2 at)
        {
            PadInHand.Touched();
            pressedAt = at; moved = false;
            if (Find(chosen) is { } mine && (at - Corner(mine)).magnitude < 58f)
            { dragging = finger; sizing = true; sizeFrom = Layout[chosen].size; farFrom = (at - mine.at).magnitude; return; }
            Knob best = null; float near = 1.15f;
            foreach (var k in knobs)
            {
                var half = Half(k); var d = at - k.at;
                float far = k.wide > 0f ? Mathf.Max(Mathf.Abs(d.x) / half.x, Mathf.Abs(d.y) / half.y) : d.magnitude / Mathf.Max(k.r, 62f);
                if (far < near) { near = far; best = k; }
            }
            if (best == null) return;
            dragging = finger; sizing = false; grabbed = at - best.at;
            if (chosen != best.id) { chosen = best.id; EditVersion++; }
        }

        // ---------------------------------------------------------------- the frames

        sealed class Mark { internal Knob on; internal Image dashed, solid; }
        readonly List<Mark> marks = new();
        Image grip; Text lying;
        static readonly Color32 Line = new(176, 164, 138, 190), Wrong = new(222, 96, 62, 255);

        void BuildEdit()
        {
            marks.Clear();
            var veil = Rect("暗", pad, new Vector2(wide / 2f, 540f), new Vector2(wide + 8f, 1088f)).gameObject.AddComponent<Image>();
            veil.color = new Color(.04f, .035f, .03f, .5f); veil.raycastTarget = false; veil.transform.SetAsFirstSibling();
            foreach (float x in new[] { foot.x, foot.x + glass.x })
                for (float y = 13f; y < 1080f; y += 27f) Picture(Rect("边", pad, new Vector2(x, y), Vector2.zero), Round.Block, 1f, Line).rectTransform.sizeDelta = new Vector2(2f, 14f);
            var over = Rect("框", pad, Vector2.zero, Vector2.zero); over.anchorMin = over.anchorMax = over.pivot = Vector2.zero;
            foreach (var k in knobs)
            {
                Image Edge(bool dashed)
                {
                    var i = Picture(over, dashed ? Round.Dashes : Round.Edge, 1f, Line);
                    i.rectTransform.anchorMin = i.rectTransform.anchorMax = Vector2.zero;
                    i.type = dashed ? Image.Type.Tiled : Image.Type.Sliced; i.fillCenter = false; i.pixelsPerUnitMultiplier = 1f;
                    return i;
                }
                marks.Add(new Mark { on = k, dashed = Edge(true), solid = Edge(false) });
            }
            grip = Picture(over, Round.Disc, 20f, Amber); grip.rectTransform.anchorMin = grip.rectTransform.anchorMax = Vector2.zero;
            var bar = Picture(grip.rectTransform, Round.Block, 1f, Groove); bar.rectTransform.sizeDelta = new Vector2(24, 5); bar.rectTransform.localEulerAngles = new Vector3(0, 0, -45);
            lying = Say(over, "叠在一起了", 30); lying.color = Wrong; lying.rectTransform.anchorMin = lying.rectTransform.anchorMax = Vector2.zero;
        }

        void UpdateEdit()
        {
            playGroup.alpha = 1f;
            if (cells.Length > 0 && Time.frameCount - playedAt > 3) Pretend();
            DrawKnobs(false);
            if (back != null) { back.group.alpha = back.clear; }
            bool touched = dragging >= 0 || Mouse.current?.leftButton.isPressed == true || Touchscreen.current?.primaryTouch.press.isPressed == true;
            if (!touched && changing != null) { changing = null; Redo(); }   // drawn sharp at its new size
            var on = Layout.Overlaps(glass);
            Vector2? wrong = null;
            foreach (var m in marks)
            {
                var k = m.on; bool bad = on.Exists(o => o.a.id == k.id || o.b.id == k.id), mine = k.id == chosen;
                var size = Half(k) * 2f + Vector2.one * (mine ? 16f : 10f);
                m.dashed.enabled = !mine && !bad; m.solid.enabled = mine || bad;
                m.solid.color = mine ? Amber : Wrong;
                foreach (var i in new[] { m.dashed, m.solid }) { i.rectTransform.anchoredPosition = k.at; i.rectTransform.sizeDelta = size; }
                if (bad && (wrong == null || k.at.y + size.y / 2f > wrong.Value.y)) wrong = k.at + new Vector2(0, size.y / 2f);
                if (mine) { grip.rectTransform.anchoredPosition = Corner(k); k.group.alpha = Mathf.Max(k.group.alpha, k.ghost ? .25f : .6f * k.clear + .4f); }
            }
            lying.enabled = wrong != null;
            if (wrong is { } w) lying.rectTransform.anchoredPosition = w + new Vector2(0, w.y > 960f ? -190f : 26f);
        }

        /// No fight behind the page: some skills to show on the buttons.
        void Pretend()
        {
            string hero = CharacterDef.Roster[0].id;
            for (int slot = 0; slot < cells.Length; slot++)
            {
                int quick = slot - SkillLoadout.Cores, route = quick < 0 ? SkillLoadout.CoreRoute(slot) : quick / 2, stage = quick < 0 ? 0 : 1 + quick % 2;
                var c = cells[slot];
                c.icon = SkillIconArt.Get(PracticeSkillBook.GuideId(hero, route, stage)); c.cooling = 0f; c.seconds = ""; c.working = false; c.passive = route == PlayerController.SummonSlot && quick < 0;
                if (quick < 0) (c.keys, c.hold) = LevelHud.TriggerKeys(slot); else { c.keys = SkillCommandCatalog.SlotDefaults[quick]; c.hold = false; }
            }
        }
    }
}
