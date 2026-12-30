using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScholayGame
{
    public sealed partial class LanMenu
    {
        const int GuideRows = 7;
        static readonly string[] GuideCategories = { "怪物", "物资与物品", "职业与流派", MapCategory, AchievementCategory };
        Page guideOrigin;
        FieldGuideCatalog guide;
        string guideCategory = GuideCategories[0];
        int guidePage, guideRow;
        readonly List<FieldGuideEntry[]> guidePages = new();

        /// Dev and screenshots: open the field guide on one category (怪物, 物资与物品, 职业与流派, 地图, 成就).
        internal static bool DevOpenGuide(string category)
        {
            if (!instance || System.Array.IndexOf(GuideCategories, category) < 0) return false;
            instance.guideCategory = category;
            instance.OpenFieldGuide();
            instance.PrepareGuidePages();
            instance.Draw();
            return true;
        }

        void OpenFieldGuide()
        {
            guideOrigin = page;
            if (!guide)
            {
                guide = Resources.Load<FieldGuideCatalog>("FieldGuide");
                PrepareGuidePages();
            }
            Show(Page.FieldGuide);
        }

        // Development browsing includes the entire editorial catalog, independently of player saves.
        void PrepareGuidePages()
        {
            guidePages.Clear();
            guidePage = guideRow = 0;
            if (!guide) return;
            var sections = guide.entries.Where(e => e.category == guideCategory).GroupBy(e => e.section);
            foreach (var section in sections)
            {
                var entries = section.ToArray();
                for (int offset = 0; offset < entries.Length; offset += GuideRows)
                    guidePages.Add(entries.Skip(offset).Take(GuideRows).ToArray());
            }
        }

        void TurnGuidePage(int offset)
        {
            guidePage = Mathf.Clamp(guidePage + offset, 0, guidePages.Count - 1);
            guideRow = 0;
            Draw();
        }

        void DrawFieldGuide(RectTransform root)
        {
            panel = Box(root, "Field guide", 0, 0, 1140, 638);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            if (RuneKit) RunePanelArt(50, 27);
            else UiSkin.Apply(panel.gameObject.AddComponent<UnityEngine.UI.Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            Label(panel, "肖莱图鉴", 34, Cream, 30, 30, 248, 58, true);
            for (int i = 0; i < GuideCategories.Length; i++)
            {
                string category = GuideCategories[i];
                TabButton(category, 290 + 138 * i, 38, 134, () =>
                {
                    guideCategory = category;
                    PrepareGuidePages();
                    Draw();
                }, guideCategory == category);
            }
            Button("返回", 991, 36, 121, () => Show(guideOrigin));
            Rule(panel, 26, 86, 1086, 1, Slate);
            if (guideCategory == MapCategory) { DrawCityMap(panel); return; }
            if (guideCategory == AchievementCategory) { DrawAchievements(panel); return; }
            if (guidePages.Count == 0)
            {
                Label(panel, "本分类暂无条目", 22, Muted, 30, 150, 475, 60);
                return;
            }

            var entries = guidePages[guidePage];
            var selected = entries[guideRow];
            Label(panel, selected.section, 23, Cream, 30, 108, 360, 48, true);
            for (int i = 0; i < entries.Length; i++)
            {
                int row = i;
                RowButton(PracticeSkillBook.GuideTitle(entries[i]), 30, 171 + i * 50, 352,
                    () => { guideRow = row; Draw(); }, i == guideRow);
            }
            Button("上一页", 30, 551, 100, () => TurnGuidePage(-1), enabled: guidePage > 0);
            var count = Label(panel, $"{guidePage + 1} / {guidePages.Count}", 18, Muted, 135, 551, 142, 44);
            count.alignment = TextAnchor.MiddleCenter;
            Button("下一页", 282, 551, 100, () => TurnGuidePage(1), enabled: guidePage + 1 < guidePages.Count);
            DrawGuideEntry(selected);
        }

        void DrawGuideEntry(FieldGuideEntry entry)
        {
            var paper = Rule(panel, 405, 106, 706, 474, new Color32(244, 236, 214, 255));
            UiSkin.Apply(paper.GetComponent<UnityEngine.UI.Image>(), UiSkin.Look.Paper);
            var textInk = new Color32(36, 54, 54, 255);
            var captionInk = new Color32(72, 93, 87, 255);
            int kindX = 28;
            if (entry.category == "职业与流派")
            {
                string[] parts = entry.id.Split('.');
                var seal = parts.Length > 1 ? SkillIconArt.Get(parts[1]) : null;
                if (seal)
                {
                    var mark = Box(paper, "职业符印", 28, 27, 26, 26).gameObject.AddComponent<UnityEngine.UI.Image>();
                    mark.sprite = seal;
                    mark.preserveAspect = true;
                    mark.raycastTarget = false;
                    kindX += 36;
                }
            }
            Label(paper, entry.kind, 19, captionInk, kindX, 20, 415, 40, true);
            Sprite displayArt = SkillIconArt.Get(entry.id) ?? entry.art;
            var title = Label(paper, PracticeSkillBook.GuideTitle(entry), 40, textInk, 26, 70, displayArt ? 408 : 650, 104, true);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 24;
            title.resizeTextMaxSize = 40;
            if (displayArt)
            {
                var image = Box(paper, "条目插画", 445, 10, 237, 190).gameObject.AddComponent<UnityEngine.UI.Image>();
                image.sprite = displayArt;
                image.preserveAspect = true;
                image.raycastTarget = false;
            }
            int ruleY = displayArt ? 209 : 175;
            Rule(paper, 28, ruleY, 650, 2, new Color32(184, 166, 119, 255));
            var body = Label(paper, PracticeSkillBook.GuideBody(entry), 22, textInk, 28, ruleY + 20, 648, 436 - ruleY);
            body.alignment = TextAnchor.UpperLeft;
            body.resizeTextForBestFit = true;
            body.resizeTextMinSize = 16;
            body.resizeTextMaxSize = 22;
            Label(panel, "开发期全部可见", 16, Muted, 406, 581, 420, 26);
        }
    }
}
