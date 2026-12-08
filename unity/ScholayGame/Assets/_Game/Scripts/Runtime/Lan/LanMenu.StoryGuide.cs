using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// The field guide's story pages: the city map (《肖莱市政设施总图》) and the achievement cards.
    /// The map is found in the council archive (1-C5); the districts the heroes have cleared light up, the computing
    /// centre's unexplored half gets a question mark on the second journey (2-C4) and is filled in, with the trunk
    /// cable to the hub under the church, after the hidden area (3-C4). It follows the open campaign (the solo save,
    /// or the host's voyage in co-op); achievements are this player's, across every save (StoryCollection).
    public sealed partial class LanMenu
    {
        const string MapCategory = "地图", AchievementCategory = "成就";

        // paper coordinates of each chapter's district (x, y, width, height)
        static readonly Rect[] Districts =
        {
            new Rect(40, 64, 230, 100), new Rect(300, 64, 230, 100), new Rect(560, 64, 230, 100),
            new Rect(40, 216, 150, 110), new Rect(440, 216, 220, 110), new Rect(800, 216, 230, 110),
        };
        static readonly Rect HiddenHalf = new Rect(190, 216, 150, 110), Hub = new Rect(800, 350, 230, 90);
        static readonly Color MapInk = new Color32(36, 54, 54, 255), MapFaint = new Color32(120, 112, 92, 255),
            Lit = new Color32(46, 86, 60, 255), Unlit = new Color32(214, 202, 168, 255), Cable = new Color32(178, 30, 38, 255);

        static bool ChapterCleared(CampaignState s, int chapter)
        {
            for (int p = 1; p <= Campaign.Playthroughs; p++) if (s.Seen($"{p}-C{chapter}")) return true;
            return false;
        }

        void DrawCityMap(RectTransform panel)
        {
            var s = CampaignState.Current;
            var paper = Rule(panel, 26, 106, 1086, 490, new Color32(244, 236, 214, 255));
            UiSkin.Apply(paper.GetComponent<Image>(), UiSkin.Look.Paper);
            if (!s.Seen("1-C5"))
            {
                var none = Label(paper, "还没有拿到这座城的总图。", 24, MapFaint, 0, 200, 1086, 60);
                none.alignment = TextAnchor.MiddleCenter;
                return;
            }
            bool blank = s.Seen("2-C4"), revealed = s.Seen("3-C4");
            var heading = Label(paper, "《肖莱市政设施总图》", 26, MapInk, 0, 14, 1086, 40, true);
            heading.alignment = TextAnchor.MiddleCenter;

            if (revealed)
            {   // the trunk cable: out of the hidden half, under the council hall, down to the hub under the church
                float turn = HiddenHalf.xMax + 48, under = Hub.center.y - 2;   // below the council hall's district
                Rule(paper, HiddenHalf.xMax, HiddenHalf.center.y - 2, 50, 4, Cable);
                Rule(paper, turn, HiddenHalf.center.y - 2, 4, under - HiddenHalf.center.y + 6, Cable);
                Rule(paper, turn, under, Hub.x - turn, 4, Cable);
            }
            for (int i = 0; i < Districts.Length; i++)
            {
                var chapter = Campaign.Chapter(i + 1);
                bool lit = ChapterCleared(s, i + 1) || (i + 1 == 4 && revealed);
                District(paper, Districts[i], chapter.place, lit ? $"第 {i + 1} 章" : "未到过", lit);
            }
            if (revealed) District(paper, HiddenHalf, "墙后", "活体算力", true);
            else
            {
                var half = Rule(paper, HiddenHalf.x, HiddenHalf.y, HiddenHalf.width, HiddenHalf.height, new Color32(236, 228, 204, 255));
                var mark = Label(half, blank ? "？" : "", 54, Cable, 0, 0, HiddenHalf.width, HiddenHalf.height, true);
                mark.alignment = TextAnchor.MiddleCenter;
            }
            if (revealed) District(paper, Hub, "教堂地下 · 中枢", "活体算力的总闸", true);
            var note = Label(paper, revealed ? "主干线缆：墙后 → 会堂底下 → 教堂地下的中枢" :
                blank ? "算力中心的另一半还是空白。" : "走过的地方会亮起来。", 19, MapFaint, 30, 448, 740, 32);
            note.alignment = TextAnchor.MiddleLeft;
        }

        void District(RectTransform paper, Rect at, string name, string detail, bool lit)
        {
            var box = Rule(paper, at.x, at.y, at.width, at.height, lit ? Lit : Unlit);
            var title = Label(box, name, 21, lit ? Cream : MapFaint, 8, 14, at.width - 16, 40, true);
            title.alignment = TextAnchor.MiddleCenter;
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 14; title.resizeTextMaxSize = 21;
            var line = Label(box, detail, 16, lit ? new Color32(206, 222, 196, 255) : MapFaint, 8, 54, at.width - 16, 32);
            line.alignment = TextAnchor.MiddleCenter;
        }

        void DrawAchievements(RectTransform panel)
        {
            StoryCollection.RestoreSoloFinaleReward();
            var all = StoryScript.Main ? StoryScript.Main.achievements : null;
            if (all == null || all.Length == 0)
            {
                Label(panel, "本分类暂无条目", 22, Muted, 30, 150, 475, 60);
                return;
            }
            for (int i = 0; i < all.Length; i++)
            {
                var a = all[i];
                bool owned = StoryCollection.Has(a.id);
                float x = 30 + i * 268;
                var card = Rule(panel, x, 112, 248, 470, new Color32(244, 236, 214, 255));
                UiSkin.Apply(card.GetComponent<Image>(), UiSkin.Look.Paper);
                var art = owned ? GameSprites.Get(a.image) : null;
                if (art)
                {
                    var picture = Box(card, "成就插图", 14, 14, 220, 300).gameObject.AddComponent<Image>();
                    picture.sprite = art; picture.preserveAspect = true; picture.raycastTarget = false;
                }
                else
                {
                    var slot = Rule(card, 14, 14, 220, 300, owned ? new Color32(46, 86, 60, 255) : new Color32(214, 202, 168, 255));
                    var hint = Label(slot, owned ? a.art : "？", owned ? 18 : 64, owned ? Cream : MapFaint, 12, 0, 196, 300, !owned);
                    hint.alignment = TextAnchor.MiddleCenter;
                    hint.horizontalOverflow = HorizontalWrapMode.Wrap;
                }
                var name = Label(card, owned ? $"《{a.title}》" : "尚未获得", 24, MapInk, 14, 326, 220, 44, true);
                name.alignment = TextAnchor.MiddleCenter;
                var words = Label(card, owned ? a.text : "", 19, MapFaint, 14, 376, 220, 80);
                words.alignment = TextAnchor.UpperCenter;
                words.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
        }
    }
}
