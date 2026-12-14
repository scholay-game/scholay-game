using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // Under the hero panel: the backpack (文献 / 数据 / 样本 / 经费) and the way into 研习. It glows while
    // the room is clear and a move can be studied. Click it, or press P (the pad's Select) or B (D-pad up).
    // The bottom hint row names P while the room is clear, and once a cleared room has a move the player can
    // afford, the message line under the skill bar says so (playtest 2026-12-04: nobody found B).
    public partial class LevelHud
    {
        Image studyWidget;
        Text studyText;
        string studyShown;
        // The backpack: an icon and a count for 文献, 数据, 样本, then 经费 (StudyResource.Icons). Without an icon the count
        // carries the old one-letter name instead. The frame's right bracket covers the last ~30 px of the box, so the row
        // ends by about x 225 even with four digits of 经费.
        const int BackpackItems = StudyResource.Count + 1;
        const float BackpackLeft = 62, BackpackStep = 38, BackpackIcon = 20;
        const string StudyLabel = "<b>研习P</b>", StudyReadyLabel = StudyLabel + "<color=#9BE37F><size=12>●</size></color>";
        readonly Text[] backpackCounts = new Text[BackpackItems];
        readonly string[] backpackPrefix = new string[BackpackItems];
        readonly int[] backpackShown = new int[BackpackItems];
        Text controlHint;
        string controlHintBase;
        string studyCue = "";
        internal const string StudyKeys = "P／十字键↑";   // B and the pad's Select open it too; the labels name P (the lead, 2026-12-07)
        internal const string StudyCueText = "已清场 · 按 " + StudyKeys + " 研习：用文献 / 数据 / 样本学新招、升级";

        void BuildStudyWidget()
        {
            studyWidget = UiSkin.Apply(Box("研习", combatRow, new Vector2(0, -RowHeight - 6), new Vector2(HeroPanelWidth, 40), Panel), UiSkin.Look.Panel, .7f);
            studyText = PracticeText("研习键", studyWidget.transform, new Vector2(10, 0), new Vector2(BackpackLeft - 10, 40), 16, TextAnchor.MiddleLeft);
            studyText.supportRichText = true;
            studyText.horizontalOverflow = HorizontalWrapMode.Overflow;   // one line: the ready dot never wraps away
            for (int i = 0; i < BackpackItems; i++)
            {
                bool funds = i == StudyResource.Count;
                float x = BackpackLeft + i * BackpackStep;
                var icon = Box(funds ? "经费" : StudyResource.Names[i], studyWidget.transform, new Vector2(x, -(40 - BackpackIcon) / 2),
                    new Vector2(BackpackIcon, BackpackIcon), Color.white);
                icon.sprite = GameSprites.Get(funds ? StudyResource.FundsIcon : StudyResource.Icons[i]);
                icon.preserveAspect = true; icon.raycastTarget = false; icon.enabled = icon.sprite;
                backpackPrefix[i] = icon.sprite ? "" : (funds ? "费" : StudyResource.Names[i].Substring(0, 1));
                var count = Label("数量", studyWidget.transform, new Vector2(x + BackpackIcon + 1, 0),
                    new Vector2(funds ? 36 : BackpackStep - BackpackIcon - 1, 40), funds ? 15 : 16, TextAnchor.MiddleLeft);
                count.font = UiSkin.UiFont;
                count.color = funds ? StudyResource.FundsColor : StudyResource.Colors[i];
                backpackCounts[i] = count;
                backpackShown[i] = -1;
            }
            studyWidget.gameObject.SetActive(false);
            BuildStudyAlert();
        }

        // Top right (the lead, 2026-12-11): a book with P on it shows while the backpack can pay for a move. It pulses
        // once the room is clear, when P opens 研习; during a fight it waits, dimmer. Click it like the backpack box.
        Image studyAlert;
        Text studyAlertKey;
        const float AlertSize = 60;

        void BuildStudyAlert()
        {
            studyAlert = UiSkin.Apply(Box("可研习提示", transform, new Vector2(1920 - 24 - AlertSize, -12), new Vector2(AlertSize, AlertSize), Panel), UiSkin.Look.Slot, .6f);
            var book = Box("图标", studyAlert.transform, new Vector2(8, -6), new Vector2(AlertSize - 16, AlertSize - 16), Color.white);
            book.sprite = GameSprites.Get("book-common");
            book.preserveAspect = true; book.raycastTarget = false;
            studyAlertKey = PracticeText("键", studyAlert.transform, new Vector2(0, -AlertSize + 22), new Vector2(AlertSize - 4, 22), 16, TextAnchor.LowerRight);
            studyAlertKey.fontStyle = FontStyle.Bold;
            studyAlertKey.horizontalOverflow = HorizontalWrapMode.Overflow;
            studyAlertKey.color = new Color32(155, 227, 127, 255);
            studyAlertKey.gameObject.AddComponent<Outline>().effectColor = new Color32(10, 14, 14, 255);
            studyAlertKey.text = "P";
            studyAlert.gameObject.SetActive(false);
        }

        void UpdateStudyAlert(RunSkillGrowth growth, bool open, bool lanTeam)
        {
            if (!studyAlert) return;
            bool can = growth != null && growth.AnyStudyable(growth.heroId);
            if (studyAlert.gameObject.activeSelf != can) studyAlert.gameObject.SetActive(can);
            if (!can) return;
            // in co-op the teammates' panels run to the right edge of the top row: the book sits just under them
            studyAlert.rectTransform.anchoredPosition = new Vector2(1920 - 24 - AlertSize, lanTeam ? -RowTop - RowHeight - 10 : -12);
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 4f);
            studyAlert.color = open ? Color.Lerp(Panel, new Color32(24, 92, 46, 255), pulse) : Panel;
            studyAlert.transform.localScale = Vector3.one * (open ? 1f + .05f * pulse : 1f);
            studyAlertKey.enabled = open;
            var mouse = Mouse.current;
            if (open && mouse != null && mouse.leftButton.wasPressedThisFrame && !LanMenu.BlocksInput &&
                RectTransformUtility.RectangleContainsScreenPoint(studyAlert.rectTransform, mouse.position.ReadValue(), practiceCamera))
                LanMenu.OpenStudyFromHud();
        }

        void ShowBackpack(int item, int value)
        {
            if (backpackShown[item] == value) return;
            backpackShown[item] = value;
            backpackCounts[item].text = backpackPrefix[item] + value;
        }

        internal static RunSkillGrowth LocalGrowth(LevelDirector level) =>
            LanSession.InGame ? (LanWorld.DeveloperStudyRoom ? null : LanProgress.LocalMember?.growth) : level ? level.SoloGrowth : null;

        internal static int LocalCurrency => LanSession.InGame ? LanProgress.LocalRun?.Currency ?? LanProgress.LocalMember?.currency ?? 0 : RunState.Current?.Currency ?? 0;

        void UpdateStudyWidget()
        {
            if (!studyWidget) return;
            var growth = LocalGrowth(level);
            studyWidget.gameObject.SetActive(growth != null);
            studyCue = "";
            UpdateStudyAlert(growth, growth != null && level.StudyOpen, teamPanel);
            if (growth == null) { ShowStudyKey(null); return; }
            bool open = level.StudyOpen;
            ShowStudyKey(open ? "P 研习" : "");
            bool ready = open && growth.AnyStudyable(growth.heroId);
            if (ready && level.Cleared && !level.Completed) studyCue = StudyCueText;
            string text = ready ? StudyReadyLabel : StudyLabel;
            if (text != studyShown) { studyShown = text; studyText.text = text; }
            for (int r = 0; r < StudyResource.Count; r++) ShowBackpack(r, growth.Held(r));
            ShowBackpack(StudyResource.Count, LocalCurrency);
            studyWidget.color = ready ? Color.Lerp(Panel, new Color32(24, 92, 46, 255), .5f + .5f * Mathf.Sin(Time.unscaledTime * 4f)) : Panel;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !LanMenu.BlocksInput &&
                RectTransformUtility.RectangleContainsScreenPoint(studyWidget.rectTransform, mouse.position.ReadValue(), practiceCamera))
                LanMenu.OpenStudyFromHud();
        }

        // The hint row's P entry: "P 技能配置" where P opens it (the camp trial); in a run P opens 研习 only once the room
        // is clear (LanMenu.OpenSkillsFromPlay), so the row says "P 研习" then and names no P key during a fight (the lead,
        // 2026-12-07). key: null keeps the row as built.
        void ShowStudyKey(string key)
        {
            if (!controlHint) return;
            controlHintBase ??= controlHint.text;
            string text = key == null ? controlHintBase : controlHintBase.Replace("P 技能配置", key).TrimEnd();
            if (controlHint.text != text) controlHint.text = text;
        }
    }
}
