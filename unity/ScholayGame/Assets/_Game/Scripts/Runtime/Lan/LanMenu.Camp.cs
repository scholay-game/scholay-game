using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // The camp's pages, opened by E at their place (CampPoint, CampChief): pictures and numbers, hardly any words.
    // 族长: the camp's levels one after the other, and the scope's. 柜台: the gear of each
    // chapter, dark until this player has seen it, then in its quality's colour, a little dimmer until it is in the drop pool.
    // 档案帐篷: this playthrough's chapters and the achievements (a click shows one large). 石圈: the
    // four heroes' compasses, what each move needs and takes. Each belongs to the player who opened it, also in co-op.
    public sealed partial class LanMenu
    {
        internal enum CampPage { Chief, Market, Archive, Compass }
        CampPage campPage;
        int campTab, campShift, campOpenedFrame = -1;
        LevelDirector campLevel;
        Text campLine;
        StoryAchievement campPicture;   // the achievement being looked at, null: the shelf

        internal static bool OpenCampPage(CampPoint.Kind kind) => OpenCamp(kind switch
            { CampPoint.Kind.Market => CampPage.Market, CampPoint.Kind.Archive => CampPage.Archive, _ => CampPage.Compass });

        internal static bool OpenCamp(CampPage which)
        {
            if (!instance || instance.page != Page.Playing || BlocksInput) return false;
            var m = instance;
            m.campPage = which;
            m.campLevel = FindAnyObjectByType<LevelDirector>();
            m.campTab = which == CampPage.Market ? 1 : which == CampPage.Compass && m.campLevel && m.campLevel.Player ? Mathf.Max(0, m.campLevel.Player.CharIndex) : 0;
            m.campShift = 0; m.campPicture = null; m.campOpenedFrame = Time.frameCount;
            if (which == CampPage.Compass) m.focused[Page.Camp] = "罗盘 " + CharacterDef.Roster[m.campTab].id;
            else m.focused.Remove(Page.Camp);
            GameAudio.Play(GameAudio.Cue.UiPause);
            m.Show(Page.Camp);
            return true;
        }

        /// The camp page open now, for the checks; null when there is none.
        internal static CampPage? CampPageOpen => instance && instance.page == Page.Camp ? instance.campPage : null;

        /// Every frame: E (the key that opened it), Esc and the pad's B go back one step.
        bool SyncCampPanel(Keyboard kb, Gamepad pad)
        {
            if (page != Page.Camp) return false;
            if (Time.frameCount == campOpenedFrame) return true;
            bool back = KeyPressed(kb?.escapeKey, KeyCode.Escape) || Bound(GameKey.Interact, KeyCode.E, null) || pad?.buttonEast.wasPressedThisFrame == true;
            if (!Camp.Here || back)
            {
                GameAudio.Play(GameAudio.Cue.UiBack);
                if (Camp.Here && campPicture != null) { campPicture = null; Draw(); return true; }
                growthClosedFrame = Time.frameCount;   // the closing press does nothing in the world
                Show(Page.Playing);
                return true;
            }
            Navigate(kb, pad);
            return true;
        }

        void DrawCamp(RectTransform root)
        {
            campLine = null;
            switch (campPage)
            {
                case CampPage.Chief: DrawChief(root); break;
                case CampPage.Market: DrawMarket(root); break;
                case CampPage.Archive: if (campPicture != null) DrawPicture(root); else DrawArchive(root); break;
                default: DrawCompasses(root); break;
            }
        }

        void CampClose(float width) => Button("×", width - 76, 18, 46, () => { growthClosedFrame = Time.frameCount; Show(Page.Playing); }, height: 46, fontSize: 30);

        Image Picture(Transform parent, Sprite sprite, float x, float y, float width, float height, Color color)
        {
            var image = Box(parent, "图", x, y, width, height).gameObject.AddComponent<Image>();
            image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false; image.enabled = sprite; image.color = color;
            return image;
        }

        /// A painting that fills the hole of a stone cell; what is too wide or too tall is cut off.
        void Painting(RectTransform cell, Sprite art)
        {
            const float rim = 11;
            float wide = cell.sizeDelta.x - 2 * rim, tall = cell.sizeDelta.y - 2 * rim;
            var hole = Box(cell, "画框", rim, rim, wide, tall);
            hole.gameObject.AddComponent<RectMask2D>();
            float scale = Mathf.Max(wide / art.rect.width, tall / art.rect.height), w = art.rect.width * scale, h = art.rect.height * scale;
            Picture(hole, art, (wide - w) / 2, (tall - h) / 2, w, h, Color.white);
        }

        /// A stone cell that is a button: the camp pages' cells. `inlay` is the colour in its groove, a `locked` one is grey stone.
        /// `press` null: it only takes the focus.
        RectTransform Cell(string name, float x, float y, float width, float height, Color inlay, bool locked, System.Action press, System.Action focus = null, RectTransform on = null)
        {
            var cell = Box(on ? on : panel, name, x, y, width, height);
            var frame = StoneCell(cell, inlay, locked);
            var button = cell.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            if (press != null) button.onClick.AddListener(() => press());
            if (runePage) { button.transition = Selectable.Transition.None; cell.gameObject.AddComponent<HoverFocus>(); }
            else
            {
                var colors = button.colors;
                colors.highlightedColor = colors.selectedColor = new Color32(188, 221, 195, 255);
                colors.disabledColor = Color.white;
                button.colors = colors;
            }
            if (focus != null) cell.gameObject.AddComponent<GearHover>().onFocus = focus;
            return cell;
        }

        /// The pine field behind what is chosen on a page.
        static void Chosen(RectTransform cell)
        {
            float side = cell.sizeDelta.y;
            RuneArt.Over(cell, "选中", "selui-cell-shape", side * .74f, new Color32(62, 108, 88, 255), -side * .13f);
        }

        static readonly Color[] RouteColors = { Pine, Amber, Ochre };   // 符巫姆, 乌斯塔, 塔吉巴
        static readonly Color CampFaint = new(1f, 1f, 1f, .28f);
        const float CampOutX = 62, CampOutY = 34;   // the stone frame past the contents

        // ------------------------------------------------------------------ 族长

        void DrawChief(RectTransform root)
        {
            const float width = 760, height = 430, cell = 116, step = 132;
            CenterPanel(root, "族长", width, height, CampOutX, CampOutY);
            Chip(PromptArt.CoinSprite, ScholayCoins.Balance.ToString(), Gold, 40, 22, 200, 44, 28, 38, "肖莱币");
            PageLine(76, width);
            for (int level = 2; level <= CampLevels.Max; level++)
            {
                int n = level;
                UpgradeCell("营地 " + n, CampLevels.Icon(n), n, CampLevels.Level, CampLevels.PriceOf(n), 50 + (n - 2) * step, 96, cell, () => CampChief.BuyLevel());
            }
            PageLine(262, width);
            // the scope's own three levels, sold apart from the camp's (主创 12-20)
            for (int level = 1; level <= ScopeUpgrade.Max; level++)
            {
                int n = level;
                UpgradeCell("示波器 " + n, n == 3 ? "ui-scope-warn-1" : "ui-scope-lv" + n, n, ScopeUpgrade.Bought, ScopeUpgrade.PriceOf(n), 50 + (n - 1) * step, 280, 96, () => CampChief.BuyScope());
            }
            CampClose(width);   // last, so the focus opens on the page
        }

        /// One thing the chief sells: bought (pine in the groove, no price), the next one (its price, red when it is too much), later ones grey stone.
        void UpgradeCell(string name, string icon, int level, int have, int price, float x, float y, float side, System.Action buy)
        {
            bool owned = level <= have, next = level == have + 1;
            var cell = Cell(name, x, y, side, side, owned ? Pine : Color.clear, !owned && !next, next ? () => { buy(); Draw(); } : null);
            cell.GetComponent<Button>().interactable = next;
            Picture(cell, GameSprites.Get(icon), 17, 16, side - 34, side - 34, owned || next ? Color.white : CampFaint);
            var number = Label(cell, level.ToString(), 22, owned ? Gold : next ? Cream : Muted, side - 42, side - 43, 26, 28, true);
            UiSkin.Soft(number, 1.4f, .9f).font = font;
            number.alignment = TextAnchor.LowerRight;
            if (!owned) Chip(PromptArt.CoinSprite, price.ToString(), !next ? Muted : ScholayCoins.Balance >= price ? Gold : PriceShort, x + side / 2 - 40, y + side + 4, 100, 28, 20, 24, "肖莱币");
        }

        // ------------------------------------------------------------------ 集市柜台

        void DrawMarket(RectTransform root)
        {
            const float width = 980, height = 620, cell = 92, step = 101;
            const int perRow = 9;
            CenterPanel(root, "柜台", width, height, CampOutX, CampOutY);
            for (int ch = 1; ch <= Campaign.Chapters.Length + 1; ch++)
            {
                int tab = ch > Campaign.Chapters.Length ? 0 : ch;   // the last one: the mods of no chapter
                Button(tab == 0 ? "◆" : tab.ToString(), 36 + (ch - 1) * 74, 20, 62, () => { campTab = tab; Draw(); }, campTab == tab, height: 44, fontSize: 24);
            }
            PageLine(76, width);
            var seen = CampSave.Current.gearSeen;
            var pool = CampaignState.Current.gearUnlocked;
            int k = 0;
            foreach (var it in DesignData.Current.gear.items)
            {
                if (it.chapter != campTab) continue;
                var item = it;
                bool unlocked = pool != null && pool.Contains(it.id), known = unlocked || seen.Contains(it.id);
                float x = 36 + k % perRow * step, y = 94 + k / perRow * step;
                k++;
                // its quality over the whole floor and the four corners when chosen, as on the gear page (主创 12-21: 可以一起改);
                // what was never seen is in grey stone
                string q = it.tier;
                var slot = Cell(it.id, x, y, cell, cell, runePage || !known ? Color.clear : Inlay(QualityColor(q)), !known, null, () => { if (campLine) campLine.text = known ? Describe(Shown(item), LocalHeroId) : ""; });
                if (runePage && known) QualityFloor(slot, q);
                Box(slot, "角选", 0, 0, 0, 0);   // takes the corners when focused, seen or not
                var art = string.IsNullOrEmpty(it.icon) ? null : GameSprites.Get(it.icon);
                if (art) Picture(slot, art, 13, 13, cell - 26, cell - 26, unlocked ? Color.white : known ? new Color(1, 1, 1, .75f) : new Color(0, 0, 0, .8f));
                else if (known) Label(slot, it.name, 14, QualityColor(q), 4, 4, cell - 8, cell - 16).alignment = TextAnchor.MiddleCenter;
            }
            PageLine(height - 122, width);
            campLine = Label(panel, "", 17, Cream, 38, height - 114, width - 76, 100);
            campLine.horizontalOverflow = HorizontalWrapMode.Wrap;
            campLine.supportRichText = true;
            CampClose(width);   // last, so the focus opens on the page
        }

        static GearOwned Shown(GearItem it) => new GearOwned(it, "");

        // ------------------------------------------------------------------ 档案帐篷

        void DrawArchive(RectTransform root)
        {
            const float width = 1060, height = 640, thumb = 190, thumbH = 107;
            CenterPanel(root, "档案", width, height, CampOutX, CampOutY);
            var s = CampaignState.Current;
            // the board: this playthrough's chapters, lit when they are done
            for (int ch = 1; ch <= Campaign.Chapters.Length; ch++)
            {
                bool done = s.Seen($"{s.playthrough}-C{ch}") || s.chapter > ch || (s.chapter == 0 && s.nextChapter > ch);
                var box = Box(panel, "章 " + ch, 36 + (ch - 1) * 58, 14, 50, 50);
                StoneCell(box, done ? Pine : Color.clear, !done);
                Label(box, ch.ToString(), 22, done ? Gold : Muted, 0, 0, 50, 50, true).alignment = TextAnchor.MiddleCenter;
            }
            PageLine(76, width);

            AchievementWall(panel, 36, 96, width - 72, height - 126, a => { campPicture = a; Draw(); });
            CampClose(width);   // last, so the focus opens on the page
        }

        /// All the achievements on one wall, five to a row: the picture of one that is owned (a click shows it large), an empty
        /// cell for one still to come. The archive tent and the field guide both hang it.
        void AchievementWall(RectTransform on, float left, float top, float width, float height, System.Action<StoryAchievement> open)
        {
            const int perRow = 5; const float gap = 12;
            var all = StoryScript.Main ? StoryScript.Main.achievements : System.Array.Empty<StoryAchievement>();
            int rows = Mathf.Max(1, (all.Length + perRow - 1) / perRow);
            float w = (width - gap * (perRow - 1)) / perRow, h = Mathf.Min(w * 9f / 16f, (height - gap * (rows - 1)) / rows);
            for (int i = 0; i < all.Length; i++)
            {
                var a = all[i];
                bool owned = StoryCollection.Has(a.id);
                var cell = Cell("成就 " + a.id, left + i % perRow * (w + gap), top + i / perRow * (h + gap), w, h, Color.clear, !owned, owned ? () => open(a) : null, on: on);
                cell.GetComponent<Button>().interactable = owned;
                if (!owned) continue;
                if (GameSprites.Get(a.image) is { } photo && photo) Painting(cell, photo);
                else Label(cell, $"《{a.title}》", 18, Cream, 6, 0, w - 12, h).alignment = TextAnchor.MiddleCenter;
            }
        }

        /// One achievement large: its picture and words. Confirm closes it.
        void DrawPicture(RectTransform root)
        {
            const float width = 960, height = 640;
            CenterPanel(root, "成就", width, height, CampOutX, CampOutY);
            PictureOf(panel, campPicture, 8, width, height, () => { campPicture = null; Draw(); });
        }

        void PictureOf(RectTransform on, StoryAchievement a, float top, float width, float height, System.Action close)
        {
            float h = height - 168 - top, w = h * 16f / 9f;   // the words and the button stay below it
            Picture(on, GameSprites.Get(a.image), (width - w) / 2, top, w, h, Color.white);
            Label(on, $"《{a.title}》", 26, Gold, 68, top + h + 6, width - 136, 38, true).alignment = TextAnchor.MiddleCenter;
            var words = Label(on, a.text, 21, Cream, 68, top + h + 44, width - 136, 60);
            words.alignment = TextAnchor.UpperCenter; words.horizontalOverflow = HorizontalWrapMode.Wrap;
            Button("×", width / 2 - 40, height - 62, 80, close, true, height: 44, fontSize: 22);
        }

        // ------------------------------------------------------------------ 石圈罗盘

        void DrawCompasses(RectTransform root)
        {
            const float width = 1120, height = 640, size = 440, cell = 62;
            CenterPanel(root, "罗盘", width, height, CampOutX, CampOutY);
            for (int i = 0; i < CharacterDef.Roster.Count; i++)
            {
                int index = i;
                var def = CharacterDef.Roster[i];
                var face = Cell("罗盘 " + def.id, 36 + i * 84, 2, 74, 74, Color.clear, false, () => { campTab = index; Draw(); });
                if (campTab == i) Chosen(face); else RuneArt.Over(face, "底色", "selui-cell-shape", 55, new Color32(44, 52, 47, 255), -9.6f);
                Portrait(face, def.id, 10, 10, 54, 54);
            }
            PageLine(90, width);
            string hero = CharacterDef.Roster[campTab].id;
            int main = SkillLoadout.OpenRoute(hero);
            var rect = Box(panel, "肖莱罗盘", 60, 130, size, size);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition += new Vector2(size / 2, -size / 2);
            var compass = ScholayCompass.Build(rect);
            compass.Set(default, null, main);
            CompassNames(rect, compass, hero, main, size, 16);
            // the six routes' moves: the icon, the attribute it needs, what it takes of each (the compass draws the focused one)
            for (int route = 0; route < RunSkillGrowth.Routes; route++)
            {
                float y = 104 + route * 82;
                for (int stage = 0; stage < RunSkillGrowth.Stages; stage++)
                {
                    float x = 560 + stage * 134;
                    string id = PracticeSkillBook.GuideId(hero, route, stage);
                    int node = route * RunSkillGrowth.Stages + stage;
                    var slot = Cell(id, x, y, cell, cell, RouteColors[route / 2], false, null, () =>
                    {
                        if (compass) compass.Set(default, new[] { node }, main);
                        if (campLine) campLine.text = PracticeSkillBook.Name(id);
                    });
                    Picture(slot, SkillIconArt.Get(id), 8, 8, cell - 16, cell - 16, Color.white);
                    var take = SkillOccupancy.Take(route, stage, 1, out int needAttr, out double need);
                    if (needAttr >= 0)
                    {
                        Picture(panel, GameSprites.Get(PromptArt.AttrIcons[needAttr]), x + cell + 4, y, 22, 22, Color.white);
                        Label(panel, $"{need:0}", 17, SkillOccupancy.Colors[needAttr], x + cell + 28, y - 2, 36, 26, true);
                    }
                    float at = y + 26;
                    for (int a = 0; a < 3; a++)
                    {
                        if (take[a] <= 0) continue;
                        Label(panel, $"−{take[a]:0}", 14, SkillOccupancy.Colors[a], x + cell + 6 + (at > y + 44 ? 28 : 0), at > y + 44 ? y + 44 : at, 30, 20);
                        at += 18;
                    }
                }
            }
            campLine = Label(panel, "", 20, Cream, 60, height - 60, size, 36, true);
            campLine.alignment = TextAnchor.MiddleCenter;
            CampClose(width);   // last, so the focus opens on the page
        }
    }
}
