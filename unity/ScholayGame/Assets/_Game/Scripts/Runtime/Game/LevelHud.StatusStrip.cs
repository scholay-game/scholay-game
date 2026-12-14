using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // To the right of the hero panel (the lead, 2026-12-11): one strip of small icons for what is on the hero now.
    // First the moves at work (施法中, 生效中, 再按瞄准) on a gold cell, then the statuses (灼烧, 狂暴 ...) with their
    // stacks, then the moves cooling down with the seconds left and a shade that shrinks as they come back. The
    // moves are read off the skill row, which is no longer drawn but still kept up to date every frame (solo from the
    // hero, co-op from the seat's HUD row); the statuses come from the hero's StatusHost (solo and the LAN host).
    public partial class LevelHud
    {
        const int StatusCells = 14;
        const float StatusCell = 44, StatusGap = 4;
        static readonly Color StatusFill = new Color32(14, 22, 20, 210), StatusActive = new Color32(120, 92, 30, 230);
        RectTransform statusStrip;
        readonly Image[] statusBg = new Image[StatusCells], statusIcon = new Image[StatusCells], statusShade = new Image[StatusCells];
        readonly Text[] statusText = new Text[StatusCells];
        int statusUsed;

        void BuildStatusStrip()
        {
            statusStrip = new GameObject("状态栏", typeof(RectTransform)).GetComponent<RectTransform>();
            statusStrip.SetParent(combatRow, false);
            Place(statusStrip, new Vector2(HeroPanelWidth + PanelGap, -6), new Vector2(StatusCells * (StatusCell + StatusGap), StatusCell));
            for (int i = 0; i < StatusCells; i++)
            {
                var bg = UiSkin.Apply(Box("状态 " + (i + 1), statusStrip, new Vector2(i * (StatusCell + StatusGap), 0), new Vector2(StatusCell, StatusCell), StatusFill), UiSkin.Look.Slot, .5f);
                bg.raycastTarget = false;
                var icon = Box("图标", bg.transform, new Vector2(4, -4), new Vector2(StatusCell - 8, StatusCell - 8), Color.white);
                icon.preserveAspect = true; icon.raycastTarget = false;
                var shade = Box("冷却遮罩", bg.transform, Vector2.zero, new Vector2(StatusCell, 0), new Color(0, 0, 0, .58f));
                shade.raycastTarget = false;
                var text = PracticeText("数字", bg.transform, new Vector2(0, -StatusCell + 20), new Vector2(StatusCell - 3, 20), 15, TextAnchor.LowerRight);
                text.fontStyle = FontStyle.Bold;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.gameObject.AddComponent<Outline>().effectColor = new Color32(10, 14, 14, 255);
                statusBg[i] = bg; statusIcon[i] = icon; statusShade[i] = shade; statusText[i] = text;
                bg.gameObject.SetActive(false);
            }
        }

        void StatusCellShow(Sprite icon, Color fill, float shade, string text, Color textColor)
        {
            if (statusUsed >= StatusCells || !icon) return;
            int i = statusUsed++;
            statusBg[i].gameObject.SetActive(true);
            statusBg[i].color = fill;
            statusIcon[i].sprite = icon;
            statusIcon[i].color = shade > 0f ? new Color(.62f, .62f, .66f, 1f) : Color.white;
            statusShade[i].rectTransform.sizeDelta = new Vector2(StatusCell, StatusCell * Mathf.Clamp01(shade));
            statusText[i].text = text;
            statusText[i].color = textColor;
        }

        /// Fills the strip from the skill row just drawn (cooldowns and moves at work) and the hero's statuses.
        void UpdateStatusStrip(StatusHost statuses)
        {
            if (!statusStrip) return;
            statusUsed = 0;
            var gold = new Color32(255, 222, 150, 255);
            for (int i = 0; i < PracticeSlots; i++)
            {
                string t = practiceTime[i].text;
                if (t == "施法中" || t == "生效中" || t == "再按瞄准") StatusCellShow(practiceIcon[i].sprite, StatusActive, 0f, "", gold);
            }
            if (statuses != null)
                foreach (var (def, stacks, left) in statuses.Active)
                    StatusCellShow(GameSprites.Get("status-" + def.id), StatusFill, 0f,
                        def.maxStacks > 1 ? stacks.ToString() : left >= 1f ? Mathf.CeilToInt(left).ToString() : "", Color.white);
            for (int i = 0; i < PracticeSlots; i++)
            {
                float shade = practiceCd[i].rectTransform.sizeDelta.y / PracticeSlotH;
                string t = practiceTime[i].text;
                if (shade > 0f && t != "未习得") StatusCellShow(practiceIcon[i].sprite, StatusFill, shade, t, Color.white);
            }
            for (int i = statusUsed; i < StatusCells; i++)
                if (statusBg[i].gameObject.activeSelf) statusBg[i].gameObject.SetActive(false);
        }
    }
}
