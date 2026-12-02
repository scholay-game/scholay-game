using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    public partial class LevelHud
    {
        // One row, keys 1-9 (SkillLoadout): the six route cores, a small gap, then the main route's A, B and ultimate.
        const int PracticeSlots = PracticeSkillBook.Slots;
        const float PracticeSlotW = 196, PracticeStep = 202, PracticeGroupGap = 14, PracticeWidth = 1840;
        Image practiceBar, practiceTip;
        readonly Image[] practiceSlot = new Image[PracticeSlots], practiceStripe = new Image[PracticeSlots];
        readonly Image[] practiceIcon = new Image[PracticeSlots], practiceCd = new Image[PracticeSlots];
        readonly GameObject[] practicePassive = new GameObject[PracticeSlots];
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
            practiceBar = UiSkin.Apply(Box("试炼技能栏", transform, new Vector2(60, -16), new Vector2(PracticeWidth, 120), UiSkin.PanelFill), UiSkin.Look.Panel);
            var root = practiceBar.transform;
            practiceMessage = PracticeText("操作提示", root, new Vector2(4, -124), new Vector2(PracticeWidth - 8, 38), 21, TextAnchor.MiddleLeft);
            practiceMessage.gameObject.AddComponent<Outline>().effectColor = new Color32(16, 25, 24, 255);
            for (int i = 0; i < PracticeSlots; i++)
            {
                var cell = UiSkin.Apply(Box("试炼槽 " + (i+1), root, new Vector2(PracticeSlotX(i), -7), new Vector2(PracticeSlotW, 106), Panel), UiSkin.Look.Slot, .85f);
                practiceSlot[i] = cell;
                // the branch colour (符巫姆 green, 乌斯塔 gold, 塔吉巴 red) along the top edge stands in for the old page tabs
                practiceStripe[i] = Box("流派色条", cell.transform, new Vector2(3, -2), new Vector2(PracticeSlotW - 6, 4), Color.white);
                practiceStripe[i].raycastTarget = false;
                practicePassive[i] = BuildPassiveMark(cell.transform, PracticeSlotW, false);
                // the icon fills the slot; the name only shows in the hover card (practiceTip)
                var art = Box("技能图标", cell.transform, new Vector2((PracticeSlotW - 88) / 2, -9), new Vector2(88, 88), Color.white);
                art.preserveAspect = true;
                practiceIcon[i] = art;
                practiceCd[i] = UiSkin.Apply(Box("冷却遮罩", cell.transform, Vector2.zero, new Vector2(PracticeSlotW, 0), new Color(0,0,0,.54f)), UiSkin.Look.Strip, .85f);
                practiceTime[i] = PracticeText("冷却", cell.transform, new Vector2(3, -14), new Vector2(PracticeSlotW-6, 41), 23, TextAnchor.MiddleCenter);
                practiceTime[i].fontStyle = FontStyle.Bold;
                practiceTime[i].gameObject.AddComponent<Outline>().effectColor = new Color32(15, 18, 22, 245);
                UiSkin.Apply(Box("键位底", cell.transform, new Vector2(5, -5), new Vector2(24, 24), new Color32(8, 20, 17, 210)), UiSkin.Look.Chip, .7f).raycastTarget = false;
                var key = PracticeText("快捷键", cell.transform, new Vector2(5, -5), new Vector2(24, 24), 17, TextAnchor.MiddleCenter);
                key.fontStyle = FontStyle.Bold; key.color = UiSkin.Accent;
                key.text = (i + 1).ToString();
                practiceName[i] = PracticeText("技能名", cell.transform, new Vector2(4, -66), new Vector2(PracticeSlotW-8, 37), 22, TextAnchor.MiddleCenter);
                practiceName[i].resizeTextForBestFit = true;
                practiceName[i].resizeTextMinSize = 16;
                practiceName[i].resizeTextMaxSize = 22;
                practiceName[i].gameObject.SetActive(false);
            }
            practiceTip = UiSkin.Apply(Box("试炼技能详情", root, new Vector2(0, -128), new Vector2(PracticeWidth, 80), new Color32(244, 236, 214, 250)), UiSkin.Look.Paper);
            tipName = PracticeText("技能名", practiceTip.transform, new Vector2(16, -5), new Vector2(320, 39), 25, TextAnchor.MiddleLeft);
            tipName.fontStyle = FontStyle.Bold; tipName.color = new Color32(32, 54, 52, 255);
            tipRoute = PracticeText("流派与阶次", practiceTip.transform, new Vector2(16, -43), new Vector2(320, 29), 18, TextAnchor.MiddleLeft);
            tipRoute.color = new Color32(73, 94, 86, 255);
            tipBody = PracticeText("操作与效果", practiceTip.transform, new Vector2(348, -4), new Vector2(PracticeWidth-365, 72), 21, TextAnchor.MiddleLeft);
            tipBody.color = new Color32(36, 54, 54, 255);
            tipBody.resizeTextForBestFit = true; tipBody.resizeTextMinSize = 16; tipBody.resizeTextMaxSize = 21;
            UiSkin.NoDrop(tipName); UiSkin.NoDrop(tipRoute); UiSkin.NoDrop(tipBody);
            practiceTip.gameObject.SetActive(false);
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
            practiceBar.rectTransform.anchoredPosition = new Vector2(60, top - 16);
            heroPanel.anchoredPosition = new Vector2(25, top + HeroPanelY);
            if (teamPanel) teamPanel.anchoredPosition = new Vector2(25, top + TeamPanelY);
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
            if (mouse == null || LanMenu.BlocksInput || (level.Story && level.Story.Showing))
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
                pressedSlot = -1;
            }
            return slot;
        }

        void UpdatePracticeBar()
        {
            var book = player.CampSkillBar;
            if (book == null) return;
            int hover = ReadPracticeMouse(book);
            int main = book.MainRoute;
            for (int i = 0; i < PracticeSlots; i++)
            {
                var card = book.At(i);
                var skill = card?.skill;
                int route = SkillLoadout.Route(i, main);
                practiceStripe[i].enabled = route >= 0;
                if (route >= 0) practiceStripe[i].color = SkillIconArt.Colors[route / 2];
                practicePassive[i].SetActive(skill?.passive == true);
                practiceIcon[i].sprite = card?.icon;
                practiceIcon[i].enabled = card?.icon;
                practiceName[i].text = card == null ? "" : string.IsNullOrEmpty(card.name) ? "待定" : card.name;
                practiceName[i].color = skill == null ? new Color32(161, 173, 162, 255) : Ink;
                bool recast = skill != null && RhinoMachines.CanAimDetonation(player, card.CommandId);
                float cd = skill?.CooldownLeft ?? 0f;
                bool casting = skill != null && player.CastingSkill == skill;
                bool active = skill != null && skill.cooldownOnEnd &&
                    ((player.rhinoRapid && player.rhinoRapid.IsUsing(skill)) || (player.rhinoGatling && player.rhinoGatling.IsUsing(skill)));
                practiceTime[i].text = card != null && book.Limited && skill == null ? "未习得" :
                    recast ? "再按瞄准" : casting ? "施法中" : cd > 0 ? Skill.CooldownText(cd) : active ? "生效中" : "";
                practiceTime[i].color = recast || casting || active ? new Color32(255, 222, 150, 255) :
                    skill == null ? new Color32(205, 212, 200, 255) : Color.white;
                practiceIcon[i].color = skill == null ? new Color(1f,1f,1f,.45f) :
                    cd > 0 && !recast ? new Color(.60f,.60f,.64f,1f) : Color.white;
                practiceCd[i].rectTransform.sizeDelta = new Vector2(PracticeSlotW, recast ? 0f : 106f * (skill?.CooldownFraction ?? 0f));
                bool pad = Gamepad.current != null && player.padSlot == i;
                practiceSlot[i].color = i == hover || pad || (skill != null && player.LastSkill == skill) ? new Color32(24, 92, 46, 255) : UiSkin.SlotFill;
            }
            if (noticeLeft > 0) noticeLeft -= Time.unscaledDeltaTime;
            practiceMessage.text = noticeLeft > 0 ? notice : "";
            var item = hover >= 0 ? book.At(hover) : null;
            practiceTip.gameObject.SetActive(item != null);
            if (item == null) return;
            tipName.text = string.IsNullOrEmpty(item.name) ? "待定" : item.name;
            tipRoute.text = item.skill?.passive == true ? item.origin + " · 被动" : item.origin;
            string command = GameSettings.ComboCommands ? SkillCommandCatalog.Label(item.CommandId) : "";
            string detail = string.IsNullOrEmpty(command) ? item.description : "搓招：" + command + "　" + item.description;
            if (item.skill == null)
                detail = book.Limited ? "尚未习得，按 P 打开「技能配置」用技能点学习。 " + detail : "此槽位尚未开放。";
            tipBody.text = detail;
        }
    }
}
