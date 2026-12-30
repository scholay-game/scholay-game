using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    public partial class LevelHud
    {
        // 顶部技能栏 (第 5 阶段 5c, 策划稿第八十九–九十一段): one strip along the top of the screen, right of the hero
        // panel, smaller than the old row. Left to right, the eight quick slots, each with its number key and its 搓招 under
        // it; from the right edge leftwards, the six route cores (被动 and the 组合键 moves), their keys under them. All 14 cells always stand in
        // their places, one step apart (主创 12-23 「要一排全摆上，没学的也空槽占位」「紧凑等距就行」): one with no learned move is a dim empty stone that keeps
        // its keys. A move off the row (the 9th and later) is not shown.
        const int PracticeSlots = PracticeSkillBook.Slots;
        const float PracticeSlotW = 56, PracticeSlotH = 56, PracticeStep = 60;
        /// The icon fills the cell's opening (the stone round it is an eighth of the cell).
        const float PracticeInset = 7, PracticeArt = PracticeSlotW - 2 * PracticeInset;
        static readonly Color[] RouteInlay = { new Color32(79, 132, 113, 255), new Color32(192, 145, 63, 255), new Color32(170, 74, 53, 255) };
        const float PracticeWidth = PracticeSlots * PracticeStep - (PracticeStep - PracticeSlotW);
        /// 2026-12-11 the lead hid the old row (从 P 技能板上看连招); 5c brings it back as the top strip.
        internal const bool ShowSkillRow = true;
        // 5b's left-stick aim, drawn right of the strip while the stick is held in: eight cells round an empty middle
        const float PadGridCell = 18, PadGridStep = 19;
        Image padGrid;
        readonly Image[] padGridCell = new Image[8];
        Image practiceBar;
        readonly Image[] practiceSlot = new Image[PracticeSlots], practiceStripe = new Image[PracticeSlots];
        readonly Image[] practiceLit = new Image[PracticeSlots], practiceFlashArt = new Image[PracticeSlots];
        readonly Image[] practiceIcon = new Image[PracticeSlots], practiceCd = new Image[PracticeSlots];
        readonly GameObject[] practicePassive = new GameObject[PracticeSlots];
        readonly Text[] practiceName = new Text[PracticeSlots], practiceTime = new Text[PracticeSlots];
        Text practiceMessage;
        Camera practiceCamera;
        int pressedSlot = -1;

        Text PracticeText(string id, Transform parent, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
        {
            var label = Label(id, parent, pos, size, fontSize, align);
            label.font = UiSkin.UiFont;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return label;
        }

        static float PracticeSlotX(int i) => i < SkillLoadout.Cores ? PracticeWidth - PracticeSlotW - i * PracticeStep : (i - SkillLoadout.Cores) * PracticeStep;

        /// Every cell in its own place, every frame (a refused press shakes it, UpdateSlotMarks); the ones `learned` says
        /// hold no learned move are dim. `growth` has the player's own 搓招 for the quick slots (null: the defaults).
        void LayoutSkillRow(System.Func<int, bool> learned, RunSkillGrowth growth)
        {
            RedrawKeys();
            for (int i = 0; i < PracticeSlots; i++)
            {
                practiceSlot[i].rectTransform.anchoredPosition = new Vector2(PracticeSlotX(i), 0);
                practiceSlot[i].color = learned(i) ? SlotStone : EmptyStone;
                int key = i - SkillLoadout.Cores;
                if (key >= 0) ShowSlotMotion(key, growth != null ? growth.SlotCommand(key) : player ? SlotCommands.Of(player.Def.id, key) : SkillCommandCatalog.SlotDefaults[key]);
            }
        }

        static Color SlotStone => RuneArt.Ready ? Color.white : UiSkin.SlotFill;
        static Color EmptyStone => RuneArt.Ready ? new Color(.7f, .7f, .7f, 1f) : UiSkin.SlotFill * new Color(.7f, .7f, .7f, 1f);

        // 1-8 clockwise from straight up, as the stick (PlayerController.PadDirectionKey): grid column and row of each
        static readonly Vector2Int[] PadGridAt = { new(1,0), new(2,0), new(2,1), new(2,2), new(1,2), new(0,2), new(0,1), new(0,0) };

        void BuildPadGrid(Transform root)
        {
            padGrid = Box("手柄九宫格", root, new Vector2(PracticeWidth + 16, 0), new Vector2(3 * PadGridStep - 1, 3 * PadGridStep - 1), new Color32(8, 20, 17, 200));
            padGrid.raycastTarget = false;
            for (int k = 0; k < 8; k++)
            {
                var cell = Box("方向 " + (k + 1), padGrid.transform, new Vector2(PadGridAt[k].x * PadGridStep, -PadGridAt[k].y * PadGridStep),
                    new Vector2(PadGridCell, PadGridCell), UiSkin.SlotFill);
                cell.raycastTarget = false;
                var number = PracticeText("键", cell.transform, Vector2.zero, new Vector2(PadGridCell, PadGridCell), 12, TextAnchor.MiddleCenter);
                number.text = (k + 1).ToString(); number.color = UiSkin.Accent;
                padGridCell[k] = cell;
            }
            padGrid.gameObject.SetActive(false);
        }

        /// For the checks: the screen point at the middle of slot `slot` on the top strip, or null while it is not drawn.
        internal Vector2? SlotScreenPoint(int slot)
        {
            if (slot < 0 || slot >= PracticeSlots || !practiceSlot[slot] || !practiceSlot[slot].gameObject.activeInHierarchy) return null;
            var rt = practiceSlot[slot].rectTransform;
            return RectTransformUtility.WorldToScreenPoint(practiceCamera, rt.TransformPoint(rt.rect.center));
        }

        /// For the checks: the grid is up and which of its cells is lit (-1 none), or null while it is hidden.
        internal int? PadGridLit
        {
            get
            {
                if (!padGrid || !padGrid.gameObject.activeSelf) return null;
                for (int k = 0; k < 8; k++) if (padGridCell[k].color != (Color)UiSkin.SlotFill) return k;
                return -1;
            }
        }

        /// The quick slot (0-7) the held-in left stick points at lights on the grid and on the strip; -1 hides the grid.
        void ShowPadGrid(int pointing, bool aiming)
        {
            if (!padGrid) return;
            padGrid.gameObject.SetActive(aiming);
            for (int k = 0; k < 8; k++) padGridCell[k].color = k == pointing ? new Color32(160, 110, 44, 255) : UiSkin.SlotFill;
        }

        void BuildPracticeBar()
        {
            practiceCamera = GetComponentInParent<Canvas>().worldCamera;
            practiceBar = UiSkin.Apply(Box("试炼技能栏", combatRow, new Vector2(HeroPanelWidth + PanelGap, 0), new Vector2(PracticeWidth, PracticeSlotH), UiSkin.PanelFill), UiSkin.Look.Panel);
            var root = practiceBar.transform;
            practiceMessage = PracticeText("操作提示", root, new Vector2(4, -UnderSkillRow), new Vector2(PracticeWidth - 8, 38), 21, TextAnchor.MiddleLeft);
            practiceMessage.gameObject.AddComponent<Outline>().effectColor = new Color32(16, 25, 24, 255);
            for (int i = 0; i < PracticeSlots; i++)
            {
                var cell = Box("试炼槽 " + (i+1), root, new Vector2(PracticeSlotX(i), -6), new Vector2(PracticeSlotW, PracticeSlotH), Panel);
                if (!RuneArt.Dress(cell, "selui-cell", PracticeSlotH)) UiSkin.Apply(cell, UiSkin.Look.Slot, .85f);
                practiceSlot[i] = cell;
                // the branch colour (符巫姆 green, 乌斯塔 gold, 塔吉巴 red) in the cell's groove stands in for the old page tabs
                practiceStripe[i] = RuneArt.Over(cell.transform, "流派嵌槽", "selui-cell-groove", PracticeSlotH, Color.white);
                if (!practiceStripe[i]) practiceStripe[i] = Box("流派色条", cell.transform, new Vector2(3, -2), new Vector2(PracticeSlotW - 6, 4), Color.white);
                practiceStripe[i].raycastTarget = false;
                practicePassive[i] = BuildPassiveMark(cell.transform, PracticeSlotW, true);
                // the icon fills the slot; the name is on the P board only (the hover card went, the lead 12-19)
                var art = Box("技能图标", cell.transform, new Vector2(PracticeInset, -PracticeInset), new Vector2(PracticeArt, PracticeArt), Color.white);
                art.preserveAspect = true;
                practiceIcon[i] = art;
                practiceCd[i] = Box("冷却遮罩", cell.transform, new Vector2(PracticeInset, -PracticeInset), new Vector2(PracticeArt, 0), new Color(0,0,0,.6f));
                practiceCd[i].raycastTarget = false;
                practiceTime[i] = PracticeText("冷却", cell.transform, new Vector2(1, -8), new Vector2(PracticeSlotW-2, 34), 16, TextAnchor.MiddleCenter);
                practiceTime[i].fontStyle = FontStyle.Bold;
                practiceTime[i].gameObject.AddComponent<Outline>().effectColor = new Color32(15, 18, 22, 245);
                // the keys that cast it under the cell, the number in its corner, the gold frame (SlotMarks)
                BuildSlotMarks(cell.transform, i);
                practiceName[i] = PracticeText("技能名", cell.transform, new Vector2(4, -40), new Vector2(PracticeSlotW-8, 28), 22, TextAnchor.MiddleCenter);
                practiceName[i].resizeTextForBestFit = true;
                practiceName[i].resizeTextMinSize = 16;
                practiceName[i].resizeTextMaxSize = 22;
                practiceName[i].gameObject.SetActive(false);
            }
            // the strip has no frame of its own: the slots stand on the room (the frame would show the empty space)
            practiceBar.enabled = false;
            foreach (Transform child in root) if (child.name == "边框") child.gameObject.SetActive(false);
            if (!ShowSkillRow) foreach (var cell in practiceSlot) cell.gameObject.SetActive(false);
            // the prompt line only carries a short notice (冷却中, 清场后才能研习 ...) under the status strip (LateUpdate);
            // the standing 已清场 cue stays gone (the lead, 2026-12-11)
            BuildPadGrid(root);
            BuildStudyWidget();
            BuildStatusStrip();
        }

        void ResetPracticePointer() => pressedSlot = -1;

        void LateUpdate()
        {
            if (!practiceBar || !practiceCamera || !wavePanel) return;
            var canvasRect = (RectTransform)transform;
            var screen = practiceCamera.pixelRect;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen.max, practiceCamera, out var corner)) return;
            // A tall Game view leaves space above and below the 16:9 room artwork.
            float top = Mathf.Max(0, corner.y - canvasRect.rect.yMax);
            float right = Mathf.Max(0, corner.x - canvasRect.rect.xMax);
            combatRow.anchoredPosition = new Vector2(RowLeft, top - RowTop);
            // 触屏: the row of skills lies along the top, the hero's face and health under it
            if (TouchPad.HeroUnderRow is { } under && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, new Vector2(screen.xMin + under.x * TouchPad.UnitNow, screen.yMax - under.y * TouchPad.UnitNow), practiceCamera, out var spot))
                combatRow.anchoredPosition = new Vector2(spot.x - canvasRect.rect.xMin, spot.y - canvasRect.rect.yMax);
            BlockLift = top;
            // under the strip: the teammates' rows in co-op, then the prompt line
            bool team = false;
            if (teamPanel) foreach (Transform row in teamPanel) team |= row.gameObject.activeSelf;
            practiceMessage.rectTransform.anchoredPosition = new Vector2(4, -UnderSkillRow - (team ? TeamSide + 4 : 0));
            wavePanel.rectTransform.anchoredPosition = new Vector2(1920 - 32 - wavePanel.rectTransform.rect.width + right, -963 - top);
        }

        int HitPractice(Image[] items, Vector2 position)
        {
            for (int i = 0; i < items.Length; i++)
                if (items[i].gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(items[i].rectTransform, position, practiceCamera)) return i;
            return -1;
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ResetPracticePointer();
        }

        int ReadPracticeMouse(PracticeSkillBook book)
        {
            var mouse = Mouse.current;
            bool arranging = LanMenu.ArrangingRow;
            if (!ShowSkillRow || mouse == null || (LanMenu.BlocksInput && !arranging) || (level.Story && level.Story.Showing))
            {
                ResetPracticePointer();
                return -1;
            }
            int slot = HitPractice(practiceSlot, mouse.position.ReadValue());
            if (arranging)
            {   // 暂停里只换位置，不放招
                if (mouse.leftButton.wasPressedThisFrame) pressedSlot = slot;
                if (mouse.leftButton.wasReleasedThisFrame)
                {
                    if (Dragging(pressedSlot, slot) && player.SwapNumberKeys(pressedSlot, slot)) GameAudio.Play(GameAudio.Cue.Click);
                    pressedSlot = -1;
                }
                return slot;
            }
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (slot>=0 && RhinoMachines.CanAimDetonation(player,book.At(slot)?.id))
                {
                    RhinoMachines.HandleDetonationPress(player,book.At(slot).id,RhinoMachines.MouseControl);
                    ResetPracticePointer();
                    return slot;
                }
                pressedSlot = slot;
            }
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                if (slot >= 0 && pressedSlot == slot) player.PressSlot(slot);
                else if (Dragging(pressedSlot, slot) && player.SwapNumberKeys(pressedSlot, slot)) GameAudio.Play(GameAudio.Cue.Click);
                pressedSlot = -1;
            }
            return slot;
        }

        // A press on one number-key slot (7-9) let go over another trades their moves; a click still casts.
        static bool Dragging(int from, int over) => from >= SkillLoadout.Cores && over >= SkillLoadout.Cores && from != over;

        void UpdatePracticeBar()
        {
            var book = player.CampSkillBar;
            if (book == null) return;
            int hover = ReadPracticeMouse(book);
            LayoutSkillRow(i => book.At(i)?.skill != null, player.RunGrowth);
            int pointing = player.PadPointing;
            ShowPadGrid(pointing, pointing >= 0 || player.PadAiming);
            for (int i = 0; i < PracticeSlots; i++)
            {
                var card = book.At(i);
                var skill = card?.skill;
                int route = card != null && PracticeSkillBook.TryFind(player.Def.id, card.id, out int cardRoute, out _) ? cardRoute : -1;
                practiceStripe[i].enabled = skill != null && route >= 0;
                if (route >= 0) practiceStripe[i].color = RouteColor(route);
                practicePassive[i].SetActive(skill?.passive == true);
                practiceIcon[i].sprite = card?.icon;
                practiceIcon[i].enabled = skill != null && card.icon;   // an unlearned move leaves its stone empty
                practiceName[i].text = card == null ? "" : string.IsNullOrEmpty(card.name) ? "待定" : card.name;
                practiceName[i].color = skill == null ? new Color32(161, 173, 162, 255) : Ink;
                bool recast = skill != null && RhinoMachines.CanAimDetonation(player, card.CommandId);
                float cd = skill?.CooldownLeft ?? 0f;
                bool casting = skill != null && player.CastingSkill == skill;
                bool active = skill != null && skill.cooldownOnEnd &&
                    ((player.rhinoRapid && player.rhinoRapid.IsUsing(skill)) || (player.rhinoGatling && player.rhinoGatling.IsUsing(skill)) ||
                     (player.TryGetComponent<FireSupply>(out var fire) && fire.IsUsing(skill)) ||
                     (player.TryGetComponent<ComboStance>(out var stance) && stance.IsUsing(skill)));
                // only the cooldown seconds stay as digits; 未习得 is the empty stone, 再按 / 施法 / 生效 the gold frame
                practiceTime[i].text = recast || casting ? "" : Skill.CooldownText(cd);
                practiceTime[i].color = Color.white;
                practiceIcon[i].color = cd > 0 && !recast ? new Color(.60f,.60f,.64f,1f) : Color.white;
                practiceCd[i].rectTransform.sizeDelta = new Vector2(PracticeArt, recast ? 0f : PracticeArt * (skill?.CooldownFraction ?? 0f));
                bool pad = pointing >= 0 && i == SkillLoadout.Cores + pointing;
                bool held = i == pressedSlot && Dragging(pressedSlot, hover);
                bool pointed = i == hover || pad || held, last = skill != null && player.LastSkill == skill;
                LightSlot(i, pointed, last);
                NoteSlotMove(i, card?.id, skill != null);
                UpdateSlotMarks(i, recast || casting || active, card != null && book.Limited && skill == null);
            }
            UpdateOffRow(player.RunGrowth);
            if (noticeLeft > 0) noticeLeft -= Time.unscaledDeltaTime;
            practiceMessage.text = noticeLeft > 0 ? notice : "";   // the standing 已清场 cue stays gone (2026-12-11)
            UpdateStatusStrip(StatusesOf(player.Status));
        }

        static Color RouteColor(int route) => RuneArt.Ready ? RouteInlay[route / 2] : SkillIconArt.Colors[route / 2];

        void LightSlot(int i, bool pointed, bool last)
        {
            if (practiceLit[i]) RuneArt.Alpha(practiceLit[i], pointed ? 1f : last ? .5f : 0f);
            else if (pointed || last) practiceSlot[i].color = new Color32(24, 92, 46, 255);
        }
    }
}
