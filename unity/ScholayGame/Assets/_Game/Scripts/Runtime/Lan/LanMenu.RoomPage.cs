using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 房间页（主创 2026-12-25 照样张定）：插画底下四个主角一人一格，点谁就是谁，被选走的写着队友的名字；右边一个大按钮跟着状态变，出发不了时写在等谁。
    /// 房主不用点准备。选完人焦点就到大按钮上，键盘和手柄按两下确认就准备好了。
    public sealed partial class LanMenu
    {
        const string RoomGo = "房间大按钮";   // its words change, the focus stays

        static LanSlot MySlot => LanSession.Slots.FirstOrDefault(s => s.seat == LanSession.LocalSeat);

        void DrawRoom(RectTransform root)
        {
            var slots = LanSession.Slots;
            var mine = MySlot;
            for (int i = 0; i < boardTakenBy.Length; i++) boardTakenBy[i] = -1;
            foreach (var s in slots)
                if (s.seat != LanSession.LocalSeat && LanSession.ValidCharacter(s.character)) boardTakenBy[s.character] = s.seat;
            if (!DrawSelectBoard(root))
            {
                var plain = Box(root, "选角底色", 0, 0, 1, 1);
                Stretch(plain);
                plain.gameObject.AddComponent<Image>().color = Ink;
            }
            Scrim(root, "Bottom shade", UiSkin.Fade.FromBottom, new Color(0, 0, 0, .8f));

            panel = Box(root, "房间操作栏", 0, 0, 1208, 260);
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, 0);
            panel.pivot = new Vector2(.5f, 0); panel.anchoredPosition = new Vector2(0, 20);
            if (RuneKit) RuneBack(panel, 14, 12, .42f);
            else UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.1f).color = new Color(.06f, .065f, .06f, .9f);
            runeSkin = runePage = RuneKit;

            var cells = new List<Button>();
            for (int k = 0; k < boardOrder.Length; k++)
            {
                int hero = HeroIndex(boardOrder[k]);
                if (hero >= 0) cells.Add(HeroCell(hero, slots.FirstOrDefault(s => s.character == hero), 22 + k * 208));
            }

            var (words, under, open, act) = RoomStep(slots, mine);
            var go = Button(words, 856, 22, 330, act, false, true, 112, 36);
            go.name = RoomGo;
            Words(go, words, under, 112, open);
            bool picked = mine != null && mine.character >= 0;
            var skills = Button("技能配置", 856, 148, 160, () => OpenSkillTree(mine.character), false, picked, 50, 19);
            var leave = Button("离开房间", 1026, 148, 160, () => { LanSession.Leave(); Browse(); }, false, true, 50, 19);
            RoomWays(cells.Where(c => c.interactable).ToList(), go, picked ? skills : null, leave);

            // where the others can reach this room; whose room it is, for a guest
            var where = LanSession.LocalAddresses.Take(2).ToArray();
            string note = !LanSession.IsHost ? (slots.FirstOrDefault(s => s.seat == 0)?.name ?? "房主") + "的房间"
                : "房间地址  " + string.Join("\n或  ", where);
            var place = Label(panel, note, 19, Muted, 860, 201, 330, 50);
            place.alignment = where.Length > 1 && LanSession.IsHost ? TextAnchor.MiddleLeft : TextAnchor.UpperLeft; place.verticalOverflow = VerticalWrapMode.Overflow;
            status = Label(panel, "", 19, Gold, 34, 222, 800, 28);
        }

        /// What the big button says and does: the one next step, or whom the room is waiting for.
        (string words, string under, bool open, System.Action act) RoomStep(LanSlot[] slots, LanSlot mine)
        {
            void Nothing() { }
            if (mine == null || !LanSession.ValidCharacter(mine.character)) return ("先选一个主角", null, false, Nothing);
            if (!LanSession.IsHost && !mine.ready) return ("准备", null, true, () => LanSession.Ready(true));
            if (LanSession.CanStart) return ("出发", null, true, () => LanSession.StartGame());
            var others = slots.Where(s => s.seat != mine.seat && s.online).ToArray();
            var chooses = others.FirstOrDefault(s => !LanSession.ValidCharacter(s.character));
            var unready = others.FirstOrDefault(s => !s.ready && (LanSession.IsHost || s.seat != 0));
            string waits = others.Length == 0 ? "等队友进来" : chooses != null ? $"等 {chooses.name} 选人" : unready != null ? $"等 {unready.name} 准备" : "等房主出发";
            return LanSession.IsHost ? (waits, null, false, Nothing) : (waits, "已准备，再按一下取消", true, () => LanSession.Ready(false));
        }

        /// One hero: the face, the name, and who plays it with a lamp for ready. Greyed when a teammate has it.
        Button HeroCell(int hero, LanSlot who, float x)
        {
            const float side = 196, y = 22;
            var def = CharacterDef.Roster[hero];
            bool mine = who != null && who.seat == LanSession.LocalSeat, others = who != null && !mine;
            var t = Box(panel, def.displayName, x, y, side, side);   // the board lights the hero of this name
            var ground = t.gameObject.AddComponent<Image>(); ground.color = new Color32(24, 22, 19, 235);
            var button = t.gameObject.AddComponent<Button>();
            button.targetGraphic = ground; button.transition = Selectable.Transition.None;
            button.interactable = mine || BoardCanChoose(hero);
            button.onClick.AddListener(() => BoardChoose(hero));
            t.gameObject.AddComponent<HoverFocus>();
            var face = Art(t, "menu-" + def.id, 13, 10, 170, 122);
            face.type = Image.Type.Simple; face.preserveAspect = true; face.rectTransform.pivot = new Vector2(.5f, 0);
            face.rectTransform.anchoredPosition = new Vector2(side / 2, -132);
            if (others) face.color = new Color(.5f, .5f, .5f, 1);
            Rule(t, 10, 132, side - 20, 54, new Color32(38, 33, 28, 255));
            var slab = Art(t, "selui-slab", 0, 0, side, side);
            slab.type = Image.Type.Sliced; slab.fillCenter = false; slab.pixelsPerUnitMultiplier = 2f;
            Label(t, def.displayName, 22, others ? Muted : Cream, 20, 133, 110, 28);
            string says = mine ? "我" : who == null ? "空着" : who.online ? who.name : who.name + " 没来";
            var owner = Label(t, says, 18, mine ? Gold : others && who.online ? Cream : Closed, 20, 158, who == null ? 150 : 112, 26);
            owner.resizeTextForBestFit = true; owner.resizeTextMaxSize = 18; owner.resizeTextMinSize = 13;
            if (who is { online: true })
            {
                Art(t, "selui-padbtn", side - 62, 161, 44, 20);
                if (who.ready) Rule(t, side - 54, 167, 28, 8, Color.Lerp(Pine, Color.white, .15f)).gameObject.name = "准备灯";
            }
            if (mine) CutFrame.On(t, 9, 2.4f, Amber);
            LitBySelf.On(t, CutFrame.On(t, 8, 4.5f, BoardGold).gameObject);
            return button;
        }

        /// Left and right along the heroes and on to the big button; the small ones under it.
        static void RoomWays(List<Button> cells, Button go, Button skills, Button leave)
        {
            var low = skills ? skills : leave;
            for (int i = 0; i < cells.Count; i++)
                cells[i].navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = i > 0 ? cells[i - 1] : null,
                    selectOnRight = i + 1 < cells.Count ? cells[i + 1] : go, selectOnDown = low };
            var last = cells.LastOrDefault();
            go.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = last, selectOnDown = low };
            if (skills) skills.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = last, selectOnRight = leave, selectOnUp = go };
            leave.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = skills ? skills : last, selectOnUp = go };
        }

        /// The line under the heroes speaks only when something went wrong: whom the room waits for is on the button.
        string RoomTrouble() => !string.IsNullOrEmpty(notice) ? notice : LanSession.RoutineStatus ? "" : LanSession.Status;
    }

    /// A line with cut corners, as in the stone's groove, `inset` inside its host.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class CutFrame : MaskableGraphic
    {
        float thick;
        const float Cut = 13;

        internal static CutFrame On(RectTransform host, float inset, float thick, Color color)
        {
            var t = new GameObject("亮线", typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(host, false);
            t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one;
            t.offsetMin = new Vector2(inset, inset); t.offsetMax = new Vector2(-inset, -inset);
            var line = t.gameObject.AddComponent<CutFrame>();
            line.thick = thick; line.color = color; line.raycastTarget = false;
            return line;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            Ring(0, Cut); Ring(thick, Cut - thick * .41f);   // .41: the slanted sides as thick as the straight ones
            for (int i = 0; i < 8; i++)
            {
                int next = (i + 1) % 8;
                vh.AddTriangle(i, next, 8 + next); vh.AddTriangle(i, 8 + next, 8 + i);
            }

            void Ring(float d, float cut)
            {
                float x0 = r.xMin + d, x1 = r.xMax - d, y0 = r.yMin + d, y1 = r.yMax - d;
                foreach (var p in new[] { new Vector2(x0 + cut, y1), new Vector2(x1 - cut, y1), new Vector2(x1, y1 - cut), new Vector2(x1, y0 + cut),
                    new Vector2(x1 - cut, y0), new Vector2(x0 + cut, y0), new Vector2(x0, y0 + cut), new Vector2(x0, y1 - cut) })
                    vh.AddVert(p, color, Vector2.zero);
            }
        }
    }
}
