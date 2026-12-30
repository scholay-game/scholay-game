using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 技能板 (P in a run) and 技能配置 (before a run, and the camp trial) in one layout, drawn in the stone kit (the lead
    /// 12-20「都按建议」). On the left the tree: six route cores at the bottom on their universal inputs, each route's middle A
    /// and B above its core, its ultimate on top. A cell carries the move's icon and its keys only; the name, the animation,
    /// what it does and its level stand on the right. In a small window the middle row's keys show on the right alone.
    /// Columns keep the design's order of the universal inputs (K+L, 长按K, J+L, 长按J, 被动, 空格+L).
    public sealed partial class LanMenu
    {
        static readonly int[] TreeColumns = { 5, 4, 2, 3, 1, 0 };
        static readonly string[] AttrIcons = { "attr-intellect", "attr-skill", "attr-body" };
        static readonly Color CostShort = new Color32(236, 92, 76, 255);

        readonly List<(RectTransform rect, string hero, int route, int stage)> studyNodes = new();
        Text studyDetailName, studyDetailLevel, studyDetailBody, studyButtonLabel;
        RectTransform studyKeys, studyCost, studySlots;
        Image studyPreview, studyMark;
        Button studyButton, commandButton, slotButton, forgetButton, boardClose;
        int studyDetailShown = -1, studySelected = -1, studyPreviewFrame;
        string studySelectedId;
        LayeredClip studyPreviewClip;
        float studyPreviewClock;
        GameObject studyFocusSeen;
        bool boardSmall;
        static Material greyMaterial;

        // the menu canvas is 1280 x 720 (LanMenu's CanvasScaler)
        const float BoardWidth = 1240, BoardHeight = 692;
        const float TreeLeft = 42, TreeStep = 119, UltTop = 84, MiddleTop = 248, CoreTop = 392, BigCell = 88, SmallCell = 54, HalfStep = 28;
        const float DetailLeft = 782, DetailWidth = 396, FootTop = 544, ActTop = 534;

        // under a finger the small things are bigger
        static float SlotRow => PadInHand.Touch ? 52 : 44;
        static float FootButton => PadInHand.Touch ? 54 : 40;

        enum CellLook { Learned, Open, Short, Locked }   // in colour with its level; in colour; dimmed; grey with the lock

        bool OnSkillBoard => page == Page.Study || page == Page.RhinoSkills;
        bool SmallWindow => canvas && canvas.scaleFactor < .85f;
        GameAssets BoardAssets => growthLevel ? growthLevel.assets : null;

        // ---------------------------------------------------------------- the two pages

        void DrawStudy(RectTransform root)
        {
            int heroIndex = LocalHeroIndex;
            if (!LanSession.ValidCharacter(heroIndex)) return;
            string hero = CharacterDef.Roster[heroIndex].id;
            int main = SkillLoadout.OpenRoute(hero);
            var growth = LocalGrowth;
            BoardPanel(root, "研习");
            DrawDetailPane();   // first: the cells' navigation points at its buttons
            studyButton = Button("", DetailLeft + 10, ActTop, DetailWidth - 20, () =>
            {
                if (studySelected < 0 || studySelected >= studyNodes.Count) return;
                var n = studyNodes[studySelected];
                StudyStage(n.route, n.stage);
            }, height: 58, fontSize: 24);
            studyButton.name = "研习按钮";
            studyButtonLabel = studyButton.GetComponentInChildren<Text>();
            studyCost = Box(studyButton.transform, "占用", 0, 0, DetailWidth - 20, 58);
            commandButton = Button("录搓招", DetailLeft + 176, 339, 116, StartRecording, height: 36, fontSize: 16);
            commandButton.name = "录搓招";
            slotButton = RowButton("", DetailLeft, 480, DetailWidth, NextSlot, height: SlotRow);
            slotButton.name = "上技能栏";
            studySlots = Box(slotButton.transform, "格子", 0, 0, DetailWidth, SlotRow);
            forgetButton = Button("遗忘", DetailLeft + 10, ActTop + 64, 150, ForgetSelected, height: FootButton, fontSize: 18);
            KeyCorner(forgetButton, PadInHand.Now ? "X" : "Del");
            KeyCorner(commandButton, PadInHand.Now ? "LB" : "R");
            boardClose = Button("关闭", DetailLeft + DetailWidth - 130, ActTop + 64, 120, CloseGrowthPanel, height: FootButton, fontSize: 18);

            DrawTree(hero, main, (route, stage) =>
            {
                int rank = growth.Level(route, stage);
                return (rank > 0 ? CellLook.Learned : growth.StudyBlock(hero, route, stage) == null ? CellLook.Open :
                    Reachable(growth, route, stage) ? CellLook.Short : CellLook.Locked, rank);
            }, (route, stage) => growth.Motion(route, stage), StudyStage);
            if (growth.Occupies) DrawAttributes(growth); else DrawBackpack(growth);
            growthHint = Label(panel, "", 15, Muted, 370, FootTop + 70, 380, 32);   // a failure, or a LAN guest waiting for the host
        }

        /// A small cap at the right end of a button: the key that presses it.
        void KeyCorner(Button button, string key)
        {
            if (PadInHand.Touch) return;
            var size = ((RectTransform)button.transform).sizeDelta;
            var cap = Art(button.transform, "selui-key", size.x - 27, size.y / 2 - 12, 24, 24);
            Label(cap.transform, key, key.Length > 2 ? 9 : key.Length > 1 ? 11 : 14, BoardWhite, -4, 0, 32, 18, true).alignment = TextAnchor.MiddleCenter;
        }

        void DrawRhinoSkills(RectTransform root)
        {
            string hero = StudyHeroId;
            int main = Mathf.Max(0, StudyMain);
            BoardPanel(root, "技能配置");
            DrawDetailPane();
            if (FreeStudy)
            {
                studyButton = Button("设为主修并返回", DetailLeft + 10, ActTop, DetailWidth - 20, ApplyRhinoSkills, height: 58, fontSize: 24);
                studyButtonLabel = null;
            }
            boardClose = Button(FreeStudy ? "取消" : "返回", DetailLeft + DetailWidth - 130, ActTop + 64, 120, LeaveSkillTree, height: FootButton, fontSize: 18);
            DrawTree(hero, main, (route, stage) => FreeStudy ?
                    // the camp trial casts every core, and the main route's other three
                    (stage == 0 || route == main ? CellLook.Learned : CellLook.Short, 0) :
                    (StudyRank(route, stage) > 0 ? CellLook.Learned : stage == 0 ? CellLook.Short : CellLook.Locked, StudyRank(route, stage)),
                (route, stage) => TrialMotion(hero, route, stage),
                (_, _) => { if (studyButton) studyButton.Select(); });
            // the main route: its branch's emblem and its name
            var emblem = Box(panel, "流派徽记", 62, FootTop + 2, 46, 46).gameObject.AddComponent<Image>();
            emblem.sprite = SkillIconArt.Branch(main / 2); emblem.preserveAspect = true; emblem.raycastTarget = false;
            Label(panel, RouteName(main), 26, Gold, 122, FootTop, 300, 50, true);
        }

        void BoardPanel(RectTransform root, string name)
        {
            panel = Box(root, name, 0, 0, BoardWidth, BoardHeight);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            RunePanelArt(0, 0);
            studyNodes.Clear();
            studyDetailShown = studySelected = -1;
            studyButton = commandButton = slotButton = forgetButton = boardClose = null;
            studyCost = studySlots = null;
            studyMark = null;
            boardSmall = SmallWindow;
        }

        /// The 搓招 a middle move or ultimate answers to with no run growth: in the camp trial as PlayerController.CommandMotionOf
        /// has it, before a run as the run starts out (the main route's three on the first three keys).
        string TrialMotion(string hero, int route, int stage)
        {
            if (stage == 0) return "";
            int main = StudyMain, key = FreeStudy ? SkillLoadout.SlotOf(hero, route, stage, main, null) - SkillLoadout.Cores : route == main ? stage - 1 : -1;
            if (key >= 0) return SlotCommands.Of(hero, key);
            string own = SkillCommandCatalog.Own(PracticeSkillBook.GuideId(hero, route, stage));
            return SlotCommands.OffRow(hero, own);
        }

        static bool Reachable(RunSkillGrowth g, int route, int stage) =>
            SkillStudyRules.CanStudyStage(stage, g.Level(route, 0) > 0, g.Level(route, 1) > 0, g.Level(route, 2) > 0) &&
            !g.MiddleWaitsForCores(stage);   // 12-21: the middle moves stay locked (dark) until all six cores are learned

        // ---------------------------------------------------------------- the tree

        void DrawTree(string hero, int main, System.Func<int, int, (CellLook look, int rank)> state, System.Func<int, int, string> motion, System.Action<int, int> again)
        {
            var cells = new Dictionary<(int route, int stage), Button>();
            for (int c = 0; c < TreeColumns.Length; c++)
            {
                int route = TreeColumns[c];
                float x = TreeLeft + TreeStep * (c + .5f);
                Color branch = skillColors[route / 2];
                bool tree = SkillLoadout.Learnable(hero, route, 1);
                var core = state(route, 0);
                if (tree)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        bool middle = state(route, side < 0 ? 1 : 2).look == CellLook.Learned, top = middle && state(route, 3).look == CellLook.Learned;
                        float under = MiddleTop + SmallCell + (boardSmall ? 8 : 26), over = CoreTop - (core.rank > 0 ? 20 : 6);
                        TreeLine(x + side * HalfStep, under, over, branch, middle);
                        TreeLine(x + side * HalfStep, UltTop + BigCell + 26, MiddleTop - 16, branch, top);
                    }
                cells[(route, 0)] = SkillCell(hero, route, 0, x, CoreTop, BigCell, core, again);
                if (CoreChord(route) != "") Chord(x, CoreTop + BigCell + 1, 21, CoreChord(route));
                if (!tree) continue;
                for (int stage = 1; stage <= 2; stage++)
                {
                    float mx = x + (stage == 1 ? -HalfStep : HalfStep);
                    cells[(route, stage)] = SkillCell(hero, route, stage, mx, MiddleTop, SmallCell, state(route, stage), again);
                    if (!boardSmall) SmallMotion(mx, MiddleTop + SmallCell + 2, motion(route, stage));
                }
                cells[(route, 3)] = SkillCell(hero, route, 3, x, UltTop, BigCell, state(route, 3), again);
                Chord(x, UltTop + BigCell + 1, 21, MotionKeys(motion(route, 3)));
            }
            Divider(panel, 52, CoreTop + BigCell + 29, 700, 22);
            LinkCells(cells);
            int keep = studySelectedId == null ? -1 : studyNodes.FindIndex(n => n.rect.name == studySelectedId);
            SelectStudyNode(keep >= 0 ? keep : studyNodes.FindIndex(n => n.route == main && n.stage == 0));
            KeyRow(62, FootTop + 70, 300, 30, -1, "Esc", "↑ ↓ ← →", "Enter");
        }

        void TreeLine(float x, float from, float to, Color branch, bool lit)
        {
            if (!lit) branch.a = .32f;
            Rule(panel, x - 4 / 3f, from, 8 / 3f, to - from, branch);
        }

        static string Arrow(char d) => d switch { 'U' => "↑", 'D' => "↓", 'F' => "→", 'B' => "←", 'J' when PadInHand.Touch => "@fire", 'K' when PadInHand.Touch => "@melee", _ => KeyBinds.OfLetter(d) is { } key ? KeyCap(key) : d.ToString() };
        static string MotionKeys(string motion) => string.IsNullOrEmpty(motion) ? "" : string.Join(" ", System.Array.ConvertAll(motion.ToCharArray(), Arrow));

        /// A middle move's 搓招 under its small cell: plain arrows and one cap.
        void SmallMotion(float centre, float y, string motion)
        {
            if (string.IsNullOrEmpty(motion)) return;
            const float cap = 15, step = 11;
            float total = (motion.Length - 1) * step + 2 + cap, x = centre - total / 2;
            for (int i = 0; i < motion.Length - 1; i++, x += step)
                Label(panel, Arrow(motion[i]), 12, Gold, x - 6, y, step + 12, cap + 2).alignment = TextAnchor.MiddleCenter;
            if (PadInHand.Touch) { Art(panel, motion[^1] == 'J' ? "touch-fire" : "touch-melee", x, y - 1, cap + 4, cap + 4); return; }
            var key = Art(panel, "selui-key", x + 2, y, cap, cap + 1);
            string letter = KeyBinds.Short(KeyBinds.OfLetter(motion[motion.Length - 1]) ?? GameKey.Fire);
            Label(key.transform, letter, letter.Length > 1 ? 8 : 10, BoardWhite, -6, 0, cap + 12, cap * .8f, true).alignment = TextAnchor.MiddleCenter;
        }

        // One move, named by its guide ID so focus and the selection survive a redraw. A click selects it; a click on the
        // selected one (Enter, the pad's A) does `again`: studies it.
        Button SkillCell(string hero, int route, int stage, float centre, float y, float side, (CellLook look, int rank) at, System.Action<int, int> again)
        {
            string id = PracticeSkillBook.GuideId(hero, route, stage);
            var cell = Box(panel, id, centre - side / 2, y, side, side * .96f);
            int index = studyNodes.Count;
            studyNodes.Add((cell, hero, route, stage));
            var frame = cell.gameObject.AddComponent<Image>();
            Framed(frame, "selui-frame" + (at.look == CellLook.Learned ? "" : at.look == CellLook.Locked ? "-lock" : "-off"));
            var button = cell.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            if (PadInHand.Touch && side == SmallCell) frame.raycastPadding = new Vector4(-1, -26, -1, -18);   // the narrow cells take a thumb above and below
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                GameAudio.Play(GameAudio.Cue.Click);
                if (studySelected == index) again(route, stage);
                else SelectStudyNode(index);
            });
            float art = side * .68f;
            var icon = Box(cell, "技能图标", (side - art) / 2, (side * .96f - art) / 2, art, art).gameObject.AddComponent<Image>();
            icon.sprite = SkillIconArt.Get(id); icon.preserveAspect = true; icon.raycastTarget = false;
            icon.enabled = icon.sprite;
            if (at.look == CellLook.Locked)
            {
                if (!greyMaterial && Resources.Load<Shader>("UiGrey") is Shader grey) greyMaterial = new Material(grey);
                icon.material = greyMaterial;
            }
            icon.color = at.look switch { CellLook.Locked => new Color(.55f, .55f, .55f), CellLook.Short => new Color(.6f, .6f, .6f), _ => Color.white };
            if (at.rank > 0) Pips(cell, side / 2, -15, at.rank);
            return button;
        }

        /// The level as small diamonds, filled up to `rank`.
        void Pips(Transform parent, float centre, float y, int rank)
        {
            const float size = 7, step = 11.5f;
            var row = Box(parent, "级", centre - RunSkillGrowth.MaxLevel * step / 2, y, RunSkillGrowth.MaxLevel * step, 10);
            for (int i = 0; i < RunSkillGrowth.MaxLevel; i++)
                foreach (bool rim in new[] { true, false })
                {
                    float side = rim ? size : size - 2.4f;
                    var pip = Box(row, rim ? "框" : i < rank ? "亮" : "暗", (i + .5f) * step, 5, side, side);
                    pip.pivot = new Vector2(.5f, .5f);
                    pip.localRotation = Quaternion.Euler(0, 0, 45);
                    var im = pip.gameObject.AddComponent<Image>();
                    im.raycastTarget = false;
                    im.color = rim ? StoneLine : i < rank ? new Color32(226, 162, 72, 255) : new Color32(18, 14, 10, 255);
                }
        }

        // Keys and pad on the tree: left and right walk the cores' row from branch to branch; up and down climb a branch.
        // Every row walks from branch to branch (issue 435); past the last branch, right goes to the buttons beside the shown move
        // (上技能栏, 录搓招), left from there back to it. Those buttons have keys of their own (StudyShortcuts).
        void LinkCells(Dictionary<(int route, int stage), Button> cells)
        {
            int n = TreeColumns.Length;
            Button Col(int c, int stage) => c >= 0 && c < n && cells.TryGetValue((TreeColumns[c], stage), out var b) ? b : null;
            for (int c = 0; c < n; c++)
            {
                Button core = Col(c, 0), a = Col(c, 1), b = Col(c, 2), ult = Col(c, 3);
                if (core) core.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = Col(c - 1, 0),
                    selectOnRight = Col(c + 1, 0), selectOnUp = a ? a : ult, selectOnDown = studyButton ? studyButton : boardClose };
                if (a) a.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = Col(c - 1, 2) ? Col(c - 1, 2) : Col(c - 1, 1),
                    selectOnRight = b, selectOnUp = ult, selectOnDown = core };
                if (b) b.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = a,
                    selectOnRight = Col(c + 1, 1) ? Col(c + 1, 1) : c == n - 1 ? commandButton : null, selectOnUp = ult, selectOnDown = core };
                if (ult) ult.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = Col(c - 1, 3),
                    selectOnRight = Col(c + 1, 3) ? Col(c + 1, 3) : c == n - 1 ? commandButton : null, selectOnDown = a ? a : b ? b : core };
            }
            if (studyButton) studyButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = commandButton ? commandButton : Col(n - 1, 3),
                selectOnLeft = Col(n - 1, 0), selectOnDown = forgetButton ? forgetButton : boardClose };
            if (forgetButton) forgetButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = studyButton, selectOnRight = boardClose, selectOnLeft = Col(n - 1, 0) };
            boardClose.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = studyButton ? studyButton : Col(n - 1, 0), selectOnLeft = forgetButton ? forgetButton : Col(n - 1, 0) };
            if (commandButton) LinkSideButtons(null);
            // after the cells, so the page opens on a move and Tab walks the tree first
            foreach (var b in new[] { commandButton, slotButton, studyButton, forgetButton, boardClose }) if (b) b.transform.SetAsLastSibling();
        }

        // 录搓招 and 上技能栏 answer for the move shown on the right: a cell's right reaches whichever of them shows, and
        // left goes back to that cell.
        void LinkSideButtons(Button cell)
        {
            bool command = commandButton.gameObject.activeSelf, slot = slotButton.gameObject.activeSelf;
            Selectable side = command ? commandButton : slot ? slotButton : null;
            foreach (var node in studyNodes)
            {
                if (!node.rect || !node.rect.TryGetComponent<Button>(out var b) || node.stage == 0 || node.stage == 1 || node.route != TreeColumns[TreeColumns.Length - 1]) continue;
                var nav = b.navigation; nav.selectOnRight = side; b.navigation = nav;
            }
            commandButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = slot ? slotButton : studyButton, selectOnLeft = cell };
            slotButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = command ? commandButton : null, selectOnDown = studyButton, selectOnLeft = cell };
            var study = studyButton.navigation; study.selectOnUp = slot ? slotButton : command ? commandButton : cell; studyButton.navigation = study;
        }

        // ---------------------------------------------------------------- the move in view

        void DrawDetailPane()
        {
            Art(panel, "selui-banner", DetailLeft - 10, 40, DetailWidth + 20, 64);
            studyDetailName = Label(panel, "", 27, BoardWhite, DetailLeft + 50, 51, DetailWidth - 100, 48, true);
            studyDetailName.alignment = TextAnchor.MiddleCenter;
            studyDetailName.resizeTextForBestFit = true; studyDetailName.resizeTextMinSize = 16; studyDetailName.resizeTextMaxSize = 27;

            const float top = 112, height = 216;
            Rule(panel, DetailLeft - 4, top - 4, DetailWidth + 8, height + 8, Color.black);
            Rule(panel, DetailLeft - 2, top - 2, DetailWidth + 4, height + 4, StoneLine);
            var stage = Box(panel, "动作", DetailLeft, top, DetailWidth, height);
            var back = stage.gameObject.AddComponent<Image>();
            back.color = new Color32(12, 11, 14, 255); back.raycastTarget = false;
            // the move plays on a painted floor, as it does in a room
            var floor = BoardAssets ? BoardAssets.Room("c3a")?.perspectiveFloor : null;
            if (floor)
            {
                stage.gameObject.AddComponent<RectMask2D>();
                float scale = height / floor.rect.height;
                var ground = Box(stage, "地面", -floor.rect.width * scale * .3f, 0, floor.rect.width * scale, height).gameObject.AddComponent<Image>();
                ground.sprite = floor; ground.raycastTarget = false;
                ground.color = new Color(.62f, .62f, .62f);
            }
            studyPreview = Box(stage, "动作帧", DetailWidth / 2, height / 2, DetailWidth - 16, height - 24).gameObject.AddComponent<Image>();
            studyPreview.rectTransform.pivot = new Vector2(.5f, .5f);   // the aspect is kept around the pivot
            studyPreview.preserveAspect = true; studyPreview.raycastTarget = false;

            studyDetailLevel = Label(panel, "", 22, Gold, DetailLeft + DetailWidth - 110, 339, 110, 36, true);
            studyDetailLevel.alignment = TextAnchor.MiddleRight;
            studyDetailBody = Label(panel, "", 17, Cream, DetailLeft, 382, DetailWidth, 98);
            studyDetailBody.alignment = TextAnchor.UpperLeft;
            studyDetailBody.horizontalOverflow = HorizontalWrapMode.Overflow;   // the lines are broken by Wrap
            studyDetailBody.verticalOverflow = VerticalWrapMode.Overflow;
            studyDetailBody.supportRichText = true;
            studyDetailBody.lineSpacing = 1.1f;
        }

        static string StudyMoveName(string hero, int route, int stage)
        {
            var slots = PracticeSkillBook.RouteEntry(hero, route)?.slotNames;
            return slots != null && stage < slots.Length && !string.IsNullOrEmpty(slots[stage]) ? slots[stage] :
                PracticeSkillBook.Name(PracticeSkillBook.GuideId(hero, route, stage));
        }

        void SelectStudyNode(int index)
        {
            if (index < 0 || index >= studyNodes.Count) return;
            studySelected = index;
            var node = studyNodes[index];
            studySelectedId = node.rect.name;
            if (page == Page.RhinoSkills && FreeStudy && node.route != draftMain)
            {   // the camp trial: the route in view is the one 设为主修 takes, and its column lights up
                draftMain = node.route;
                focused[page] = studySelectedId;
                Draw();
                return;
            }
            // the lit frame stays on the selected move, fainter, while the focus is on a button
            if (studyMark) Destroy(studyMark.gameObject);
            studyMark = Box(node.rect, "选中", 0, 0, 1, 1).gameObject.AddComponent<Image>();
            studyMark.raycastTarget = false;
            studyMark.enabled = Framed(studyMark, "selui-frame-lit").sprite;
            studyMark.color = new Color(1, 1, 1, PadInHand.Touch ? 1 : .5f);
            Stretch(studyMark.rectTransform);
            studyMark.transform.SetAsFirstSibling();   // under the icon, as the focus is
            studyDetailShown = -1;   // shown under the pointer already, but its buttons were off until it was selected
            ShowStudyDetail(index);
        }

        // The pointer over a move shows it on the right; keyboard or pad focus selects it; otherwise the selection shows.
        void TrackStudyDetail()
        {
            if (!OnSkillBoard || studyNodes.Count == 0) return;
            if (boardSmall != SmallWindow) { Draw(); return; }
            int index = -1;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                var at = mouse.position.ReadValue();
                for (int i = 0; i < studyNodes.Count && index < 0; i++)
                    if (studyNodes[i].rect && RectTransformUtility.RectangleContainsScreenPoint(studyNodes[i].rect, at, null)) index = i;
            }
            var focus = CurrentControl();
            var focused = focus ? focus.gameObject : null;
            // a mouse press moves the focus too: that one is left to the click, which selects first and studies second
            // a finger too: its press would select and its lift would then study at the first tap
            if (focused != studyFocusSeen && !PadInHand.Touch && !(mouse != null && mouse.leftButton.isPressed))
            {
                studyFocusSeen = focused;
                int f = focused ? studyNodes.FindIndex(n => n.rect && n.rect.gameObject == focused) : -1;
                if (f >= 0 && f != studySelected) SelectStudyNode(f);
            }
            if (studyMark) studyMark.enabled = PadInHand.Touch || !(focused && studyMark.transform.parent == focused.transform);
            ShowStudyDetail(index >= 0 ? index : studySelected);
            TickStudyPreview();
        }

        void ShowStudyDetail(int index)
        {
            if (index == studyDetailShown || index < 0 || index >= studyNodes.Count || !studyDetailName) return;
            studyDetailShown = index;
            var (_, hero, route, stage) = studyNodes[index];
            string id = PracticeSkillBook.GuideId(hero, route, stage);
            studyDetailName.text = StudyMoveName(hero, route, stage);
            if (page == Page.Study) ShowStudyMove(index, hero, route, stage, id); else ShowTrialMove(hero, route, stage, id);

            studyPreviewClip = SkillPreview.Clip(BoardAssets, id);
            studyPreviewFrame = 0; studyPreviewClock = 0f;
            studyPreview.sprite = studyPreviewClip ? studyPreviewClip.body[0] : SkillIconArt.Get(id);
            studyPreview.enabled = studyPreview.sprite;
            // a move with no animation yet shows its icon, smaller
            studyPreview.rectTransform.localScale = studyPreviewClip ? Vector3.one : new Vector3(.6f, .6f, 1f);
        }

        // 研习: how to press it, the level it has and the next one, what changes, its place on the skill row, and the button
        // with what learning takes.
        void ShowStudyMove(int index, string hero, int route, int stage, string id)
        {
            var growth = LocalGrowth;
            if (growth == null) { studyDetailShown = -1; return; }
            int rank = growth.Level(route, stage);
            bool maxed = rank >= RunSkillGrowth.MaxLevel;
            studyDetailLevel.text = maxed ? $"Lv.{rank}" : rank > 0 ? $"Lv.{rank} → {rank + 1}" : "";
            DetailKeys(stage == 0 ? CoreChord(route) : MotionKeys(growth.Motion(route, stage)));
            DetailBody(GrowthSkillDetail(hero, route, stage, id), RunSkillTuning.Describe(id, maxed ? rank : rank + 1, compare: !maxed && rank > 0), route, stage,
                stage > 0 && rank > 0 ? 96 : 142);   // the skill row takes its place
            bool selectedShown = index == studySelected;
            // 技能全开放 (主创 12-21): every route's learned middle or ultimate on a quick slot can change its 搓招, not only the
            // main route's (the 搓招 belongs to the slot, so a move off the row has none to change)
            commandButton.gameObject.SetActive(selectedShown && stage > 0 && growth.KeyOf(RunSkillGrowth.Node(route, stage)) >= 0);
            slotButton.gameObject.SetActive(selectedShown && stage > 0 && rank > 0);
            if (slotButton.gameObject.activeSelf) DetailSlots(growth.KeyOf(RunSkillGrowth.Node(route, stage)));
            if (selectedShown) LinkSideButtons(studyNodes[index].rect ? studyNodes[index].rect.GetComponent<Button>() : null);

            if (forgetButton)
            {
                bool can = selectedShown && growth.ForgetBlock(route, stage) == null && LanProgress.OutfitSwapOpen();
                forgetButton.gameObject.SetActive(growth.Occupies);
                forgetButton.interactable = can;
                forgetButton.targetGraphic.color = new Color(1, 1, 1, can ? 1 : .5f);
                forgetButton.GetComponentInChildren<Text>().color = can ? Cream : Muted;
            }
            string block = growth.StudyBlock(hero, route, stage);
            studyButton.interactable = selectedShown && block == null && !maxed;
            bool on = block == null && !maxed;
            studyButton.targetGraphic.color = new Color(1, 1, 1, on ? 1 : .5f);
            Clear(studyCost);
            var cost = maxed || !Reachable(growth, route, stage) ? null : CostOf(growth, route, stage, rank + 1);
            studyButtonLabel.text = cost != null ? "" : maxed ? "满级" : block;   // what has to be learned (or reached) first
            studyButtonLabel.fontSize = maxed ? 24 : 19;
            studyButtonLabel.color = Muted;
            if (cost != null) StudyCost(cost, on);
        }

        // What the next level takes, as icons and numbers; null when a threshold is missing (the button then says which).
        static List<(string icon, string number, bool enough)> CostOf(RunSkillGrowth growth, int route, int stage, int level)
        {
            var list = new List<(string, string, bool)>();
            if (growth.Occupies)
            {
                var take = SkillOccupancy.Step(growth.order, route, stage, level, out int needAttr, out double needN);
                var have = growth.bag.Attrs();
                var used = growth.Used;
                if (needAttr >= 0 && have[needAttr] < needN) return null;
                for (int x = 0; x < 3; x++)
                    if (take[x] > 0) list.Add((AttrIcons[x], $"{take[x]:0}", used[x] + take[x] <= have[x] + 1e-9));
                return list;
            }
            var recipe = growth.NextRecipe(route, stage);
            for (int r = 0; r < StudyResource.Count; r++)
                if (recipe[r] > 0) list.Add((StudyResource.Icons[r], recipe[r].ToString(), growth.Held(r) >= recipe[r]));
            return list;
        }

        void StudyCost(List<(string icon, string number, bool enough)> cost, bool on)
        {
            const float word = 54, icon = 34;
            float Wide(string n) => icon + 6 + n.Length * 14 + 12;
            float total = word + 10;
            foreach (var c in cost) total += Wide(c.number);
            float x = (studyCost.sizeDelta.x - total + 12) / 2;
            Label(studyCost, "研习", 24, on ? Cream : Muted, x, 0, word + 8, 56);
            x += word + 10;
            foreach (var c in cost)
            {
                var im = Box(studyCost, c.icon, x, 12, icon, icon).gameObject.AddComponent<Image>();
                im.sprite = GameSprites.Get(c.icon); im.enabled = im.sprite; im.preserveAspect = true; im.raycastTarget = false;
                Label(studyCost, c.number, 24, !c.enough ? CostShort : on ? Cream : Muted, x + icon + 6, 0, 60, 56);
                x += Wide(c.number);
            }
        }

        // 技能配置: what the move does; the level only where a run starts with it.
        void ShowTrialMove(string hero, int route, int stage, string id)
        {
            int rank = FreeStudy ? 0 : StudyRank(route, stage);
            studyDetailLevel.text = rank > 0 ? $"Lv.{rank}" : "";
            DetailKeys(stage == 0 ? CoreChord(route) : MotionKeys(TrialMotion(hero, route, stage)));
            DetailBody(id is RunSkillTuning.AncientIai or RunSkillTuning.TrackingArrow or RunSkillTuning.ArrowRain ?
                GrowthSkillDetail(hero, route, stage, id) : Instructions(route, stage), FreeStudy ? "" : RunSkillTuning.Describe(id, Mathf.Max(1, rank)), route, stage, 142);
        }

        void DetailKeys(string keys)
        {
            if (studyKeys) { studyKeys.gameObject.SetActive(false); Destroy(studyKeys.gameObject); }
            studyKeys = Box(panel, "按法", DetailLeft, 338, 190, 36);
            if (!string.IsNullOrEmpty(keys)) Chord(0, 1, 34, keys, studyKeys, left: true);
        }

        void DetailBody(string says, string effect, int route, int stage, float height)
        {
            // what the caps cannot tell: when the ride's second key lands, and what sets a passive off
            if (stage == 0 && (route == PlayerController.RideSlot && says?.Contains("空格") != true || route == PlayerController.SummonSlot && says?.Contains("击杀") != true))
                says = PlayerController.RouteTriggerHint(route) + "。" + says;
            says = KeyBinds.Say(says);   // the player's own keys in the sentence
            effect = (effect ?? "").Replace("\n", "　　").Replace(" · ", "　　");
            List<string> lines = null;
            for (int size = PadInHand.Touch ? 21 : 18; size >= 12; size--)   // the largest size that fits
            {
                lines = new List<string>();
                foreach (string part in (says ?? "").Split('\n')) lines.AddRange(Wrap(part, DetailWidth, size));
                if (effect != "")
                {   // the numbers on one line, closer together when they need it, else one line each
                    var row = Wrap(effect, DetailWidth, size);
                    if (row.Count > 1) row = Wrap(effect.Replace("　　", "　"), DetailWidth + size, size);
                    if (row.Count > 1) lines.AddRange(effect.Split("　　")); else lines.AddRange(row);
                }
                studyDetailBody.fontSize = size;
                if (lines.Count * size * 1.35f <= height) break;
            }
            studyDetailBody.text = Regex.Replace(string.Join("\n", lines), @"→ \S+", $"<color=#{ColorUtility.ToHtmlStringRGB(Gold)}>$0</color>");
        }

        // 技能栏: the eight number keys, the move's own in gold. The row is one button (the next key each press, as before);
        // a click on a key puts the move there.
        void DetailSlots(int onKey)
        {
            Clear(studySlots);
            if (PadInHand.Touch) { TouchSlots(onKey); return; }
            Label(studySlots, "技能栏", 16, Muted, 34, 0, 56, 44);
            for (int k = 0; k < RunSkillGrowth.Keys; k++)
            {
                int key = k;
                var cap = Art(studySlots, k == onKey ? "selui-key-on" : "selui-key", 91 + k * 34.5f, 7, 31, 31);
                cap.raycastTarget = true;
                cap.gameObject.AddComponent<CapClick>().action = () => PlaceOn(key);
                Label(cap.transform, KeyBinds.Short(GameKey.Skill1 + k), 17, BoardWhite, 0, 0, 31, 24, true).alignment = TextAnchor.MiddleCenter;
            }
        }

        /// The same row for a thumb: the eight across the whole width, each with the move that is on it.
        void TouchSlots(int onKey)
        {
            float step = DetailWidth / RunSkillGrowth.Keys;
            var growth = LocalGrowth;
            for (int k = 0; k < RunSkillGrowth.Keys; k++)
            {
                int key = k;
                var cap = Art(studySlots, k == onKey ? "selui-key-on" : "selui-key", k * step + 1, 2, step - 2, SlotRow - 4);
                cap.raycastTarget = true;
                cap.gameObject.AddComponent<CapClick>().action = () => PlaceOn(key);
                int node = growth == null ? -1 : NodeOn(growth, k);
                var sprite = node < 0 ? null : SkillIconArt.Get(PracticeSkillBook.GuideId(studyNodes[0].hero, node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages));
                if (sprite) Picture(cap.transform, sprite, (step - 34) / 2, 5, 32, 32, Color.white);
                else Label(cap.transform, (k + 1).ToString(), 20, Muted, 0, 0, step - 2, SlotRow - 14, true).alignment = TextAnchor.MiddleCenter;
            }
        }
        static int NodeOn(RunSkillGrowth growth, int key)
        {
            for (int n = 0; n < RunSkillGrowth.Nodes; n++) if (growth.KeyOf(n) == key) return n;
            return -1;
        }

        static void Clear(Transform t)
        {
            foreach (Transform child in t) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        }

        /// Loops the shown move's animation at its own frame times (the solo game is paused under the board: unscaled).
        void TickStudyPreview()
        {
            var clip = studyPreviewClip;
            if (!clip || !studyPreview || clip.FrameCount == 0) return;
            studyPreviewClock += Time.unscaledDeltaTime;
            float hold = clip.frameSeconds != null && studyPreviewFrame < clip.frameSeconds.Length && clip.frameSeconds[studyPreviewFrame] > 0f
                ? clip.frameSeconds[studyPreviewFrame] : .1f;
            if (studyPreviewFrame == clip.FrameCount - 1) hold += .4f;   // a beat on the last pose before it starts again
            if (studyPreviewClock < hold) return;
            studyPreviewClock = 0f;
            studyPreviewFrame = (studyPreviewFrame + 1) % clip.FrameCount;
            studyPreview.sprite = clip.body[studyPreviewFrame];
        }

        // ---------------------------------------------------------------- under the tree

        /// Each attribute as its icon and what is left of it after the learned moves (主创 12-27, issue 432: 「是减少过的才对」; one number, no lamps), and the 经费.
        void DrawAttributes(RunSkillGrowth growth)
        {
            var have = growth.bag.Attrs();
            var used = growth.Used;
            for (int r = 0; r < 3; r++)
            {
                float x = 62 + r * 176;
                var icon = Box(panel, GearAttrs.Names[r], x, FootTop, 50, 50).gameObject.AddComponent<Image>();
                icon.sprite = GameSprites.Get(AttrIcons[r]); icon.enabled = icon.sprite; icon.preserveAspect = true; icon.raycastTarget = false;
                Label(panel, $"{Mathf.Max(0, Mathf.FloorToInt((float)(have[r] - used[r]) + 1e-4f))}", 26, SkillOccupancy.Colors[r], x + 58, FootTop + 4, 110, 40, true);
            }
            Chip(StudyResource.FundsIcon, LocalCurrency.ToString(), Gold, 596, FootTop + 4, 150, 40, 24, 36, "经费");
        }

        /// Before the maze (no gear yet) learning spends 文献 / 数据 / 样本: the backpack, with what has been spent and its
        /// bonuses. A click drops one on the floor for a teammate.
        void DrawBackpack(RunSkillGrowth growth)
        {
            for (int r = 0; r < StudyResource.Count; r++)
            {
                int resource = r, tier = growth.Tier(r);
                float x = 56 + r * 176;
                var drop = Button("", x, FootTop - 6, 130, () => DropResource(resource), enabled: growth.Held(r) > 0, height: 42);
                drop.name = "丢下 1 " + StudyResource.Names[r];
                var icon = Box(drop.transform, "图标", 26, 6, 30, 30).gameObject.AddComponent<Image>();
                icon.sprite = GameSprites.Get(StudyResource.Icons[r]); icon.enabled = icon.sprite; icon.preserveAspect = true; icon.raycastTarget = false;
                Label(drop.transform, growth.Held(r).ToString(), 22, growth.Held(r) > 0 ? Cream : Muted, 64, 0, 60, 40, true);
                var said = Label(panel, tier == 0 ? $"{growth.Spent(r)} / {RunSkillGrowth.SpecialistStep}" : GrowthBonuses.Describe(r, tier), 14, tier == 0 ? Muted : StudyResource.Colors[r],
                    x + 4, FootTop + 38, 168, 24);
                said.resizeTextForBestFit = true; said.resizeTextMinSize = 10; said.resizeTextMaxSize = 14;
            }
            int at = 0;
            foreach (var c in StudyResource.Crossings)   // crossed disciplines: only the ones in force
                if (growth.Crossed(c.a, c.b))
                {
                    var text = Label(panel, c.name + " " + GrowthBonuses.CrossingEffect(c.status), 13, Gold, 560, FootTop + 42 + at++ * 20, 190, 20);
                    text.resizeTextForBestFit = true; text.resizeTextMinSize = 9; text.resizeTextMaxSize = 13;
                }
            Chip(StudyResource.FundsIcon, LocalCurrency.ToString(), Gold, 596, FootTop - 4, 150, 40, 24, 36, "经费");
        }
    }

    /// A key cap that answers to the mouse on its own, inside a button that keyboard and pad press as a whole.
    internal sealed class CapClick : MonoBehaviour, IPointerClickHandler
    {
        internal System.Action action;
        public void OnPointerClick(PointerEventData e) => action?.Invoke();
    }
}
