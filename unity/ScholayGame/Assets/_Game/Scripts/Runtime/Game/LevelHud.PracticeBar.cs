using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    public partial class LevelHud
    {
        // One row (SkillLoadout): the six route cores on their universal inputs, a small gap, then the main route's A, B
        // and ultimate on keys 1-3, which the mouse can drag into another order.
        const int PracticeSlots = PracticeSkillBook.Slots;
        const float PracticeSlotW = 110, PracticeSlotH = 70, PracticeStep = 114, PracticeGroupGap = 10;
        const float PracticeWidth = 12 + PracticeSlots * PracticeSlotW + (PracticeSlots - 1) * (PracticeStep - PracticeSlotW) + PracticeGroupGap;
        const float TipWidth = 1240;
        /// The row is no longer drawn (the lead, 2026-12-11: 1-9 技能栏都不显示，从 P 技能板上看连招、背连招). It is still
        /// built and kept up to date underneath, so its cooldowns, the number keys and the checks that read it work as
        /// before; only its slots, its frame and its mouse clicks are gone. The prompt line moves up into its place.
        internal const bool ShowSkillRow = false;
        Image practiceBar, practiceTip;
        readonly Image[] practiceSlot = new Image[PracticeSlots], practiceStripe = new Image[PracticeSlots];
        readonly Image[] practiceIcon = new Image[PracticeSlots], practiceCd = new Image[PracticeSlots];
        readonly GameObject[] practicePassive = new GameObject[PracticeSlots];
        readonly Text[] practiceTap = new Text[PracticeSlots];
        readonly Text[] practiceName = new Text[PracticeSlots], practiceTime = new Text[PracticeSlots];
        Text practiceMessage, tipName, tipRoute, tipBody;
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

        static float PracticeSlotX(int i)
        {
            float row = PracticeSlots * PracticeStep - (PracticeStep - PracticeSlotW) + PracticeGroupGap;
            return (PracticeWidth - row) / 2 + i * PracticeStep + (i >= SkillLoadout.Cores ? PracticeGroupGap : 0);
        }

        void BuildPracticeBar()
        {
            practiceCamera = GetComponentInParent<Canvas>().worldCamera;
            practiceBar = UiSkin.Apply(Box("试炼技能栏", combatRow, new Vector2(HeroPanelWidth + PanelGap, 0), new Vector2(PracticeWidth, RowHeight), UiSkin.PanelFill), UiSkin.Look.Panel);
            var root = practiceBar.transform;
            practiceMessage = PracticeText("操作提示", root, new Vector2(4, -RowHeight - 4), new Vector2(PracticeWidth - 8, 38), 21, TextAnchor.MiddleLeft);
            practiceMessage.gameObject.AddComponent<Outline>().effectColor = new Color32(16, 25, 24, 255);
            for (int i = 0; i < PracticeSlots; i++)
            {
                var cell = UiSkin.Apply(Box("试炼槽 " + (i+1), root, new Vector2(PracticeSlotX(i), -6), new Vector2(PracticeSlotW, PracticeSlotH), Panel), UiSkin.Look.Slot, .85f);
                practiceSlot[i] = cell;
                // the branch colour (符巫姆 green, 乌斯塔 gold, 塔吉巴 red) along the top edge stands in for the old page tabs
                practiceStripe[i] = Box("流派色条", cell.transform, new Vector2(3, -2), new Vector2(PracticeSlotW - 6, 4), Color.white);
                practiceStripe[i].raycastTarget = false;
                practicePassive[i] = BuildPassiveMark(cell.transform, PracticeSlotW, false);
                practiceTap[i] = BuildTapBadge(cell.transform);
                // the icon fills the slot; the name only shows in the hover card (practiceTip)
                var art = Box("技能图标", cell.transform, new Vector2((PracticeSlotW - 60) / 2, -6), new Vector2(60, 60), Color.white);
                art.preserveAspect = true;
                practiceIcon[i] = art;
                practiceCd[i] = UiSkin.Apply(Box("冷却遮罩", cell.transform, Vector2.zero, new Vector2(PracticeSlotW, 0), new Color(0,0,0,.54f)), UiSkin.Look.Strip, .85f);
                practiceTime[i] = PracticeText("冷却", cell.transform, new Vector2(3, -22), new Vector2(PracticeSlotW-6, 41), 21, TextAnchor.MiddleCenter);
                practiceTime[i].fontStyle = FontStyle.Bold;
                practiceTime[i].gameObject.AddComponent<Outline>().effectColor = new Color32(15, 18, 22, 245);
                // a core shows its universal input (长按K, J+L ...), slots 7-9 their number key
                bool trigger = i < SkillLoadout.Cores;
                var keySize = new Vector2(trigger ? 48 : 22, 22);
                UiSkin.Apply(Box("键位底", cell.transform, new Vector2(3, -3), keySize, new Color32(8, 20, 17, 210)), UiSkin.Look.Chip, .7f).raycastTarget = false;
                var key = PracticeText("快捷键", cell.transform, new Vector2(3, -3), keySize, trigger ? 13 : 17, TextAnchor.MiddleCenter);
                key.fontStyle = FontStyle.Bold; key.color = UiSkin.Accent;
                key.horizontalOverflow = HorizontalWrapMode.Overflow;
                key.text = PlayerController.TriggerLabel(i);
                practiceName[i] = PracticeText("技能名", cell.transform, new Vector2(4, -40), new Vector2(PracticeSlotW-8, 28), 22, TextAnchor.MiddleCenter);
                practiceName[i].resizeTextForBestFit = true;
                practiceName[i].resizeTextMinSize = 16;
                practiceName[i].resizeTextMaxSize = 22;
                practiceName[i].gameObject.SetActive(false);
            }
            practiceTip = UiSkin.Apply(Box("试炼技能详情", root, new Vector2(0, -RowHeight - 4), new Vector2(TipWidth, 104), new Color32(244, 236, 214, 250)), UiSkin.Look.Paper);
            tipName = PracticeText("技能名", practiceTip.transform, new Vector2(14, -8), new Vector2(250, 40), 25, TextAnchor.MiddleLeft);
            tipName.fontStyle = FontStyle.Bold; tipName.color = new Color32(32, 54, 52, 255);
            tipRoute = PracticeText("流派与阶次", practiceTip.transform, new Vector2(14, -48), new Vector2(250, 37), 18, TextAnchor.MiddleLeft);
            tipRoute.color = new Color32(73, 94, 86, 255);
            tipBody = PracticeText("操作与效果", practiceTip.transform, new Vector2(276, -5), new Vector2(TipWidth-292, 94), 21, TextAnchor.MiddleLeft);
            tipBody.color = new Color32(36, 54, 54, 255);
            tipBody.resizeTextForBestFit = true; tipBody.resizeTextMinSize = 16; tipBody.resizeTextMaxSize = 21;
            UiSkin.NoDrop(tipName); UiSkin.NoDrop(tipRoute); UiSkin.NoDrop(tipBody);
            practiceTip.gameObject.SetActive(false);
            if (!ShowSkillRow)
            {
                practiceBar.enabled = false;
                // the bar's painted frame is a child layer (UiSkin.Apply): it goes with the bar
                foreach (Transform child in root) if (child.name == "边框") child.gameObject.SetActive(false);
                foreach (var cell in practiceSlot) cell.gameObject.SetActive(false);
                // the prompt line only carries a short notice now (冷却中, 清场后才能研习 ...), under the status strip;
                // the standing 已清场 cue is gone with the frame (the lead, 2026-12-11)
                practiceMessage.rectTransform.anchoredPosition = new Vector2(4, -StatusCell - 10);
            }
            BuildStudyWidget();
            BuildStatusStrip();
        }

        void ResetPracticePointer()
        {
            pressedSlot = -1;
            if (practiceTip) practiceTip.gameObject.SetActive(false);
        }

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
            // Leave the boss health and poise visible while inspecting a skill.
            practiceTip.rectTransform.anchoredPosition = new Vector2(0, bossRoot.activeSelf ? -800f - top : -RowHeight - 4);
            practiceMessage.enabled = !practiceTip.gameObject.activeSelf;
            wavePanel.rectTransform.anchoredPosition = new Vector2(1920 - 32 - wavePanel.rectTransform.rect.width + right, -963 - top);
        }

        int HitPractice(Image[] items, Vector2 position)
        {
            for (int i = 0; i < items.Length; i++)
                if (RectTransformUtility.RectangleContainsScreenPoint(items[i].rectTransform, position, practiceCamera)) return i;
            return -1;
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ResetPracticePointer();
        }

        int ReadPracticeMouse(PracticeSkillBook book)
        {
            var mouse = Mouse.current;
            if (!ShowSkillRow || mouse == null || LanMenu.BlocksInput || (level.Story && level.Story.Showing))
            {
                ResetPracticePointer();
                return -1;
            }
            int slot = HitPractice(practiceSlot, mouse.position.ReadValue());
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
        const string DragHint = "松开鼠标，两个数字键的招式互换位置";

        void UpdatePracticeBar()
        {
            var book = player.CampSkillBar;
            if (book == null) return;
            int hover = ReadPracticeMouse(book);
            var growth = level.SoloGrowth;
            for (int i = 0; i < PracticeSlots; i++)
            {
                var card = book.At(i);
                var skill = card?.skill;
                int route = card != null && PracticeSkillBook.TryFind(player.Def.id, card.id, out int cardRoute, out _) ? cardRoute : -1;
                practiceStripe[i].enabled = card != null && route >= 0;
                if (route >= 0) practiceStripe[i].color = SkillIconArt.Colors[route / 2];
                practicePassive[i].SetActive(skill?.passive == true);
                SetTapBadge(i, skill?.passive == true ? null : TapBadge.Of(card?.id));
                practiceIcon[i].sprite = card?.icon;
                practiceIcon[i].enabled = card?.icon;
                practiceName[i].text = card == null ? "" : string.IsNullOrEmpty(card.name) ? "待定" : card.name;
                practiceName[i].color = skill == null ? new Color32(161, 173, 162, 255) : Ink;
                bool recast = skill != null && RhinoMachines.CanAimDetonation(player, card.CommandId);
                float cd = skill?.CooldownLeft ?? 0f;
                bool casting = skill != null && player.CastingSkill == skill;
                bool active = skill != null && skill.cooldownOnEnd &&
                    ((player.rhinoRapid && player.rhinoRapid.IsUsing(skill)) || (player.rhinoGatling && player.rhinoGatling.IsUsing(skill)) ||
                     (player.TryGetComponent<FireSupply>(out var fire) && fire.IsUsing(skill)) ||
                     (player.TryGetComponent<ComboStance>(out var stance) && stance.IsUsing(skill)));
                practiceTime[i].text = card != null && book.Limited && skill == null ? "未习得" :
                    recast ? "再按瞄准" : casting ? "施法中" : cd > 0 ? Skill.CooldownText(cd) : active ? "生效中" : "";
                practiceTime[i].color = recast || casting || active ? new Color32(255, 222, 150, 255) :
                    skill == null ? new Color32(205, 212, 200, 255) : Color.white;
                practiceIcon[i].color = skill == null ? new Color(1f,1f,1f,.45f) :
                    cd > 0 && !recast ? new Color(.60f,.60f,.64f,1f) : Color.white;
                practiceCd[i].rectTransform.sizeDelta = new Vector2(PracticeSlotW, recast ? 0f : PracticeSlotH * (skill?.CooldownFraction ?? 0f));
                bool pad = Gamepad.current != null && player.padSlot == i;
                bool held = i == pressedSlot && Dragging(pressedSlot, hover);
                practiceSlot[i].color = i == hover || pad || held || (skill != null && player.LastSkill == skill) ? new Color32(24, 92, 46, 255) : UiSkin.SlotFill;
            }
            if (noticeLeft > 0) noticeLeft -= Time.unscaledDeltaTime;
            practiceMessage.text = Dragging(pressedSlot, hover) ? DragHint : noticeLeft > 0 ? notice : ShowSkillRow ? studyCue : "";
            UpdateStatusStrip(player.Status);
            var item = hover >= 0 ? book.At(hover) : null;
            practiceTip.gameObject.SetActive(item != null);
            if (item == null) return;
            tipName.text = string.IsNullOrEmpty(item.name) ? "待定" : item.name;
            tipRoute.text = (item.skill?.passive == true ? item.origin + " · 被动" : item.origin) + "　" + PlayerController.TriggerHint(hover);
            string command = GameSettings.ComboCommands ? SkillCommandCatalog.Label(item.CommandId) : "";
            string detail = string.IsNullOrEmpty(command) ? item.description : "搓招：" + command + "　" + item.description;
            if (growth != null && PracticeSkillBook.TryFind(player.Def.id, item.id, out int itemRoute, out int itemStage) &&
                SkillLoadout.Playable(player.Def.id, itemRoute, itemStage))
            {
                int rank = growth.Level(itemRoute, itemStage);
                tipName.text += rank > 0 ? $"  Lv.{rank}" : "";
                detail = rank > 0 ? RunSkillTuning.Describe(item.id, rank) + "　" + detail : "清场后研习可学。 " + detail;
            }
            else if (item.skill == null) detail = "此槽位尚未开放。 " + detail;
            tipBody.text = detail;
        }

        // 「点 J」/「点 K」 chip in the slot's top-right corner (TapBadge); the 被动 mark uses the same corner for passives.
        Text BuildTapBadge(Transform cell)
        {
            var chip = UiSkin.Apply(Box("点按角标", cell, new Vector2(PracticeSlotW - 37, -3), new Vector2(34, 20), new Color32(8, 20, 17, 215)), UiSkin.Look.Chip, .7f);
            chip.raycastTarget = false;
            var text = PracticeText("点按", chip.transform, Vector2.zero, new Vector2(34, 20), 13, TextAnchor.MiddleCenter);
            text.fontStyle = FontStyle.Bold;
            text.color = new Color32(255, 222, 150, 255);
            chip.gameObject.SetActive(false);
            return text;
        }

        void SetTapBadge(int i, string label)
        {
            var chip = practiceTap[i] ? practiceTap[i].transform.parent.gameObject : null;
            if (!chip) return;
            chip.SetActive(label != null);
            if (label != null) practiceTap[i].text = label;
        }
    }
}
