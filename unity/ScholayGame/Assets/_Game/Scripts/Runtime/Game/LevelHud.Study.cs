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
        Image studyWidget, studyBook, studyLit, studyAlertLit;
        const float StudyBookX = 10;
        static float studyBookShake;
        readonly float[] backpackBump = new float[BackpackItems];

        /// 清场后才能研习 without words: the book in the backpack box and the one in the corner shake.
        internal static void ShakeStudyBook() => studyBookShake = .3f;

        /// PlayerController.Signal: 'r' = a study pile picked up (its counter bumps), 'h' = 祝圣 (the holy chime).
        void HudSignal(char kind, int value)
        {
            if (kind == 'r' && value >= 0 && value < BackpackItems) backpackBump[value] = .35f;
            else if (kind == 'h') GameAudio.Play(GameAudio.Cue.HolyBless);
            Signals++;
        }

        internal int Signals { get; private set; }   // for the checks
        // The backpack: an icon and a count for 文献, 数据, 样本, then 经费 (StudyResource.Icons). Without an icon the count
        // carries the old one-letter name instead. The four stand with the same gap between them, however long their counts are.
        const int BackpackItems = StudyResource.Count + 1;
        const float BackpackLeft = 58, BackpackRight = HeroPanelWidth - 12, BackpackIcon = 20;
        readonly Text[] backpackCounts = new Text[BackpackItems];
        readonly string[] backpackPrefix = new string[BackpackItems];
        readonly int[] backpackShown = new int[BackpackItems];
        readonly Image[] backpackIcons = new Image[BackpackItems];
        int backpackMode = -1;
        readonly RuneGlow[] backpackGlow = new RuneGlow[StudyResource.Count];   // 符石光效 on 智 技 体 (主创 12-22)   // 0: 文献 / 数据 / 样本 held; 1 (学招改占用): what is free of 智力 / 技艺 / 体能
        Text controlHint;
        string controlHintBase;
        internal const string StudyKeys = "P／十字键↑";   // B and the pad's Select open it too; the labels name P (the lead, 2026-12-07)

        void BuildStudyWidget()
        {
            studyWidget = Box("研习", combatRow, new Vector2(0, -SecondRow), new Vector2(HeroPanelWidth, StudyRowHeight), Panel);
            if (RuneArt.Dress(studyWidget, "selui-slab", 46)) RuneArt.Over(studyWidget.transform, "底", "selui-slab-field", 46, Color.white).transform.SetAsFirstSibling();
            else UiSkin.Apply(studyWidget, UiSkin.Look.Panel, .7f);
            // 研习 as the book and its P keycap, no word (the lead 12-18, 清点 装32); the two shine when a move can be studied
            var light = Box("能学新招", studyWidget.transform, new Vector2(5, -4), new Vector2(50, StudyRowHeight - 8), Color.clear);
            light.raycastTarget = false;
            studyLit = RuneArt.Over(light.transform, "亮槽", "selui-cell-lit", StudyRowHeight - 8, Color.clear);
            studyBook = Box("研习书", studyWidget.transform, new Vector2(StudyBookX, -9), new Vector2(22, 22), Color.white);
            studyBook.sprite = GameSprites.Get("book-common"); studyBook.preserveAspect = true; studyBook.raycastTarget = false;
            studyKeyCap = KeyCapImage(studyWidget.transform, 'P', new Vector2(StudyBookX + 23, -12));
            for (int i = 0; i < BackpackItems; i++)
            {
                bool funds = i == StudyResource.Count;
                var icon = Box(funds ? "经费" : StudyResource.Names[i], studyWidget.transform, new Vector2(BackpackLeft, -(StudyRowHeight - BackpackIcon) / 2),
                    new Vector2(BackpackIcon, BackpackIcon), Color.white);
                icon.sprite = GameSprites.Get(funds ? StudyResource.FundsIcon : StudyResource.Icons[i]);
                icon.preserveAspect = true; icon.raycastTarget = false; icon.enabled = icon.sprite;
                backpackIcons[i] = icon;
                backpackPrefix[i] = icon.sprite ? "" : (funds ? "费" : StudyResource.Names[i].Substring(0, 1));
                var count = Vital.Bold(this, "数量", studyWidget.transform, Vector2.zero, new Vector2(20, StudyRowHeight), 17, TextAnchor.MiddleLeft);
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
        Image studyKeyCap;
        const float AlertSize = 60;
        /// Where the book's right side is: the 示波器's left side, a gap between, when it hangs there (主创 12-21: the book never
        /// covers it), else the screen's edge. Asked each frame: the scope is built before this HUD, so it cannot tell it.
        float StudyAlertRight => MazeMiniMap.Shown is { } map ? map.BookRight : 1920 - BlockEdge;
        /// The book's top: level with the middle of the block at the top left and the scope beside it.
        float StudyAlertTop => BlockLift - BlockTop - (BlockHeight - AlertSize) / 2f;

        void BuildStudyAlert()
        {
            studyAlert = Box("可研习提示", transform, new Vector2(StudyAlertRight - AlertSize, StudyAlertTop), new Vector2(AlertSize, AlertSize), Panel);
            if (RuneArt.Dress(studyAlert, "selui-cell", AlertSize)) studyAlertLit = RuneArt.Over(studyAlert.transform, "亮槽", "selui-cell-lit", AlertSize, Color.clear);
            else UiSkin.Apply(studyAlert, UiSkin.Look.Slot, .6f);
            var book = Box("图标", studyAlert.transform, new Vector2(10, -10), new Vector2(AlertSize - 20, AlertSize - 20), Color.white);
            book.sprite = GameSprites.Get("book-common");
            book.preserveAspect = true; book.raycastTarget = false;
            studyAlertKey = PracticeText("键", studyAlert.transform, new Vector2(0, -AlertSize + 22), new Vector2(AlertSize - 4, 22), 16, TextAnchor.LowerRight);
            studyAlertKey.fontStyle = FontStyle.Bold;
            studyAlertKey.horizontalOverflow = HorizontalWrapMode.Overflow;
            studyAlertKey.color = RuneArt.Amber;
            studyAlertKey.gameObject.AddComponent<Outline>().effectColor = new Color32(10, 14, 14, 255);
            studyAlertKey.text = KeyBinds.Short(GameKey.Skills);
            studyAlert.gameObject.SetActive(false);
        }

        void UpdateStudyAlert(RunSkillGrowth growth, bool open)
        {
            if (!studyAlert) return;
            bool can = growth != null && growth.AnyStudyable(growth.heroId);
            TouchPad.CanLearn = can;
            can &= !TouchPad.InUse;   // on the glass its own button breathes
            if (studyAlert.gameObject.activeSelf != can) studyAlert.gameObject.SetActive(can);
            if (!can) return;
            studyAlert.rectTransform.anchoredPosition = new Vector2(StudyAlertRight - AlertSize, StudyAlertTop);
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 4f);
            // 主创 12-21: it blinks while a move can be learned: a short bright flash every 0.9 s once P opens 研习 (the room
            // is clear), a slower and fainter one in a fight, where P opens it as well (12-25)
            bool calm = open && level.EnemiesAlive == 0;
            float period = calm ? .9f : 1.8f, t = Mathf.Repeat(Time.unscaledTime, period) / period;
            float flash = t < .18f ? Mathf.Sin(t / .18f * Mathf.PI) : 0f;
            if (studyAlertLit) studyAlertLit.color = new Color(1, 1, 1, calm ? Mathf.Max(.25f + .45f * pulse, flash) : .55f * flash);
            else studyAlert.color = calm ? Color.Lerp(Panel, new Color32(24, 92, 46, 255), pulse) : Panel;
            studyAlert.transform.localScale = Vector3.one * (calm ? 1f + .05f * pulse : 1f);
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
            SpreadBackpack();
        }

        /// The same gap between all four, whatever their counts' width.
        void SpreadBackpack()
        {
            const float near = 2;   // between an icon and its count
            float used = 0;
            foreach (var count in backpackCounts) used += BackpackIcon + near + count.preferredWidth;
            float gap = Mathf.Max(3, (BackpackRight - BackpackLeft - used) / (BackpackItems - 1)), x = BackpackLeft;
            for (int i = 0; i < BackpackItems; i++)
            {
                backpackIcons[i].rectTransform.anchoredPosition = new Vector2(x, backpackIcons[i].rectTransform.anchoredPosition.y);
                x += BackpackIcon + near;
                backpackCounts[i].rectTransform.anchoredPosition = Vector2.right * x;
                x += backpackCounts[i].preferredWidth + gap;
            }
        }

        internal static RunSkillGrowth LocalGrowth(LevelDirector level) =>
            LanSession.InGame ? (LanWorld.DeveloperStudyRoom ? null : LanProgress.LocalGrowth) : level ? level.SoloGrowth : null;

        internal static int LocalCurrency => LanSession.InGame ? LanProgress.LocalRun?.Currency ?? LanProgress.LocalMember?.currency ?? 0 : RunState.Current?.Currency ?? 0;

        void UpdateStudyWidget()
        {
            if (!studyWidget) return;
            var growth = LocalGrowth(level);
            studyWidget.gameObject.SetActive(growth != null);
            UpdateStudyAlert(growth, growth != null && level.StudyOpen);
            if (growth == null) { ShowStudyKey(null); return; }
            bool open = level.StudyOpen;
            ShowStudyKey(open ? "P 研习" : "");
            bool ready = open && growth.AnyStudyable(growth.heroId);
            // the book shakes when P is refused, and every counter just added to bumps up
            if (studyBookShake > 0f) studyBookShake -= Time.unscaledDeltaTime;
            float shake = studyBookShake > 0f ? Mathf.Sin(Time.unscaledTime * 70f) * 3f : 0f;
            studyBook.rectTransform.anchoredPosition = new Vector2(StudyBookX + shake, -9);
            if (studyAlert) studyAlert.rectTransform.anchoredPosition += new Vector2(shake, 0f);
            for (int r = 0; r < BackpackItems; r++)
            {
                if (backpackBump[r] > 0f) backpackBump[r] -= Time.unscaledDeltaTime;
                float k = Mathf.Max(0f, backpackBump[r]) / .35f;
                backpackIcons[r].transform.localScale = Vector3.one * (1f + .45f * k);
                backpackCounts[r].transform.localScale = Vector3.one * (1f + .25f * k);
            }
            int mode = growth.Occupies ? 1 : 0;
            if (mode != backpackMode)
            {
                backpackMode = mode;
                for (int r = 0; r < StudyResource.Count; r++)
                {
                    // 智 技 体 as pictures, not letters (清点 装32; stand-ins until their icons are drawn)
                    backpackIcons[r].sprite = GameSprites.Get(mode == 1 ? PromptArt.AttrIcons[r] : StudyResource.Icons[r]);
                    backpackIcons[r].enabled = backpackIcons[r].sprite;
                    backpackPrefix[r] = backpackIcons[r].sprite ? "" : mode == 1 ? GearAttrs.Names[r].Substring(0, 1) : StudyResource.Names[r].Substring(0, 1);
                    backpackCounts[r].color = mode == 1 ? SkillOccupancy.Colors[r] : StudyResource.Colors[r];
                    backpackShown[r] = -1;
                }
            }
            if (mode == 1)
            {
                var a = growth.bag.Attrs();
                var used = growth.Used;
                for (int r = 0; r < StudyResource.Count; r++)
                {
                    ShowBackpack(r, Mathf.Max(0, Mathf.FloorToInt((float)(a[r] - used[r]) + 1e-4f)));
                    // the light goes by the stone's whole points (what the gear gives), the count says what is free of it
                    backpackGlow[r] ??= RuneGlow.On(backpackIcons[r], "hud", r, spread: 1.7f);   // tighter: the counts stand close
                    backpackGlow[r]?.Show(Mathf.Floor((float)a[r] + 1e-4f));
                }
            }
            else
            {
                for (int r = 0; r < StudyResource.Count; r++) ShowBackpack(r, growth.Held(r));
                foreach (var glow in backpackGlow) if (glow) glow.Hide();
            }
            ShowBackpack(StudyResource.Count, LocalCurrency);
            if (studyLit) studyLit.color = new Color(1, 1, 1, ready ? .5f + .5f * Mathf.Sin(Time.unscaledTime * 4f) : 0f);
            else studyWidget.color = ready ? Color.Lerp(Panel, new Color32(24, 92, 46, 255), .5f + .5f * Mathf.Sin(Time.unscaledTime * 4f)) : Panel;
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
