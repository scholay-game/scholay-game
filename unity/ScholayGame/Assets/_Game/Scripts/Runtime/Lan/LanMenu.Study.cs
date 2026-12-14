using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // 研习 (P / the pad's Select, B / D-pad up, the pause menu, or the button on the skill bar): spend 文献 / 数据 / 样本 on
    // the skill tree (six route cores, the main branch's middle A, B and ultimate), see the discipline bonuses, and drop
    // resources for a teammate. Open whenever the room has no live enemy (the lead, 2026-12-07: 有敌人的时候禁用).
    // 交易 (E at the merchant): sell one for 10 经费, buy one for 20. Solo pauses under both; LAN does not.
    public sealed partial class LanMenu
    {
        LevelDirector growthLevel;
        int growthClosedFrame = -1;
        string growthKey;
        Text growthHint;
        int tradeFloat;          // the last trade's 经费 change (+10 / −20), shown rising from the wallet by the redraw it causes
        float tradeFloatAt;
        Page studyOrigin;        // where 关闭 / Esc / B leave 研习 for: play, or the pause menu it was opened from
        bool pauseStudyReady;    // the pause menu's 研习 button as drawn: LAN plays on under the menu, so a teammate's clear relights it

        /// 研习 would open now: a run with a backpack, the hero up, the room clear (no live enemy, no story page), not being left.
        bool StudyReady => growthLevel && LocalGrowth != null && LocalAlive && !growthLevel.Completed && growthLevel.StudyOpen;

        RunSkillGrowth LocalGrowth => LanSession.InGame
            ? (LanWorld.DeveloperStudyRoom ? null : LanProgress.LocalMember?.growth)
            : growthLevel ? growthLevel.SoloGrowth : null;

        int LocalHeroIndex => LanSession.InGame ? LanProgress.LocalMember?.character ?? -1 :
            growthLevel && growthLevel.Player ? growthLevel.Player.CharIndex : -1;

        static int LocalCurrency => LevelHud.LocalCurrency;

        bool LocalAlive => LanSession.InGame ? (LanWorld.LocalSeatHud?.hp ?? 0) > 0 : growthLevel && growthLevel.Player && growthLevel.Player.IsAlive;

        internal static void OpenStudyFromHud() { if (instance && instance.page == Page.Playing) instance.OpenStudy(); }
        internal static void OpenMerchant(LevelDirector level)
        {
            if (!instance || instance.page != Page.Playing || instance.LocalGrowth == null) return;
            instance.growthLevel = level;
            instance.growthKey = null;
            instance.tradeFloat = 0;
            GameAudio.Play(GameAudio.Cue.UiPause);
            instance.Show(Page.Merchant);
        }

        void OpenStudy()
        {
            if (!growthLevel || LocalGrowth == null || !LocalAlive || growthLevel.Completed) return;
            if (!growthLevel.StudyOpen) { growthLevel.LocalNotice("清场后才能研习"); return; }
            growthKey = null;
            studyOrigin = page == Page.Pause ? Page.Pause : Page.Playing;
            if (page == Page.Playing) GameAudio.Play(GameAudio.Cue.UiPause);
            Show(Page.Study);
        }

        void CloseGrowthPanel()
        {
            growthClosedFrame = Time.frameCount;
            growthKey = null;
            Show(page == Page.Study ? studyOrigin : Page.Playing);
        }

        // Called every frame, also under the solo pause. Opens the panel from play, closes it when it no longer
        // applies, and redraws when the backpack changes (a LAN guest waits for the host's inventory).
        bool SyncGrowthPanel(Keyboard kb, Gamepad pad)
        {
            if (page == Page.Playing)
            {
                if (KeyPressed(kb?.bKey, KeyCode.B) || pad?.dpad.up.wasPressedThisFrame == true) { OpenStudy(); return page != Page.Playing; }
                return false;
            }
            if (page == Page.Pause)
            {
                if (LocalGrowth != null && StudyReady != pauseStudyReady) Draw();
                return false;
            }
            if (page != Page.Study && page != Page.Merchant) return false;
            bool stale = !growthLevel || LocalGrowth == null || !LocalAlive || LanWorld.StoryVisible || (growthLevel.Story && growthLevel.Story.Showing) ||
                (page == Page.Study ? !growthLevel.StudyOpen : !MerchantInReach());
            // P (the pad's Select) toggles 研习 from play, so it goes straight back to the game
            bool toPlay = page == Page.Study && (KeyPressed(kb?.pKey, KeyCode.P) || pad?.selectButton.wasPressedThisFrame == true);
            bool back = toPlay || KeyPressed(kb?.escapeKey, KeyCode.Escape) || pad?.buttonEast.wasPressedThisFrame == true ||
                (page == Page.Study && KeyPressed(kb?.bKey, KeyCode.B));
            if (stale || back)
            {
                if (back) GameAudio.Play(GameAudio.Cue.UiBack);
                if (stale || toPlay) studyOrigin = Page.Playing;
                CloseGrowthPanel();
                return true;
            }
            string key = GrowthKey();
            if (key != growthKey) { growthKey = key; Draw(); }
            Navigate(kb, pad);
            TrackStudyDetail();
            TrackMerchantTip();
            return true;
        }

        bool MerchantInReach()
        {
            if (LanSession.InGame)
                return LanWorld.TrySeatState(LanSession.LocalSeat, out var at, out _, out _) && Merchant.Near(new Vector2(at.x, at.y));
            var p = growthLevel ? growthLevel.Player : null;
            return p && Merchant.Near(new Vector2(p.X, p.Depth));
        }

        string GrowthKey()
        {
            var g = LocalGrowth;
            var b = new StringBuilder();
            for (int node = 0; node < RunSkillGrowth.Nodes; node++) b.Append(g.Level(node / RunSkillGrowth.Stages, node % RunSkillGrowth.Stages)).Append(',');
            for (int r = 0; r < StudyResource.Count; r++) b.Append(g.Held(r)).Append('/').Append(g.Spent(r)).Append(',');
            return b.Append(LocalCurrency).ToString();
        }

        void Act(bool accepted, string done)
        {
            if (!accepted) { if (growthHint) growthHint.text = "没有成功，可再试一次"; return; }
            if (growthHint) growthHint.text = LanSession.InGame && !LanSession.IsHost ? "等待房主确认…" : done;
        }

        void StudyStage(int route, int stage)
        {
            bool ok = LanSession.InGame ? LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Study, stage, route) :
                growthLevel && growthLevel.StudySoloSkill(route, stage);
            Act(ok, "研习完成");
        }

        /// 换搓招: the selected middle move or ultimate takes the next 搓招 in SkillCommandCatalog.Choices.
        void NextCommand()
        {
            var growth = LocalGrowth;
            if (growth == null || studySelected < 0 || studySelected >= studyNodes.Count) return;
            var n = studyNodes[studySelected];
            if (n.stage < 1 || n.route != SkillLoadout.OpenRoute(n.hero)) return;
            int choice = (System.Array.IndexOf(SkillCommandCatalog.Choices, growth.Command(n.stage)) + 1) % SkillCommandCatalog.Choices.Length;
            bool ok = LanSession.InGame ? LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Command, n.stage, other: choice) :
                growthLevel && growthLevel.SetSoloCommand(n.stage, choice);
            if (ok) GameAudio.Play(GameAudio.Cue.Click);
            Act(ok, "搓招已换");
            studyDetailShown = -1;   // redraw the 按法 line
        }

        void DropResource(int resource)
        {
            bool ok = LanSession.InGame ? LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Drop, resource) :
                growthLevel && growthLevel.DropSoloResource(resource);
            Act(ok, "已丢在脚下，谁都能捡");
        }

        void Trade(int resource, bool buy)
        {
            bool ok = LanSession.InGame ? LanProgress.TryLocalGrowth(buy ? LanProgress.GrowthAction.Buy : LanProgress.GrowthAction.Sell, resource) :
                growthLevel && growthLevel.TradeSolo(resource, buy);
            if (ok)
            {
                tradeFloat = buy ? -Merchant.BuyPrice : Merchant.SellPrice;
                tradeFloatAt = Time.unscaledTime;
                GameAudio.Play(GameAudio.Cue.Pickup);
            }
            Act(ok, "");   // the counts and the rising number say what happened; text only for a failure or a LAN guest's wait
        }

        RectTransform CenterPanel(RectTransform root, string name, float width, float height)
        {
            panel = Box(root, name, 0, 0, width, height);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            return panel;
        }

        // What the hero carries, icon and number only, as on the HUD's backpack row (the study panel's top right).
        const float ChipStep = 84, FundsChipWidth = 120;
        void ResourceChips(float x, float y)
        {
            var g = LocalGrowth;
            for (int r = 0; r < StudyResource.Count; r++)
                Chip(StudyResource.Icons[r], g.Held(r).ToString(), StudyResource.Colors[r], x + r * ChipStep, y, ChipStep - 6, 34, 22, 30, StudyResource.Names[r]);
            Chip(StudyResource.FundsIcon, LocalCurrency.ToString(), Gold, x + 3 * ChipStep, y, FundsChipWidth, 34, 22, 30, "经费");
        }

        // An item's icon (StudyResource.Icons) in front of its bold label; where the icon is missing the label starts with `name`.
        Text Chip(string icon, string text, Color color, float x, float y, float width, float height, int size, float side, string name = null)
        {
            var sprite = GameSprites.Get(icon);
            float shift = 0;
            if (sprite)
            {
                var image = Box(panel, "图标", x, y + (height - side) / 2, side, side).gameObject.AddComponent<Image>();
                image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;
                shift = side + 4;
            }
            else if (name != null) text = name + " " + text;
            return Label(panel, text, size, color, x + shift, y, width - shift, height, true);
        }

        // 技能板 (the lead, 2026-12-11): laid out like the design desk's hero tree. On the left the tree grows up from the
        // hero at the bottom: the six route cores (基) on their universal inputs, then the main route's middle A and B
        // (中) side by side, then its ultimate (终) on top. Only the moves that open in a run are drawn (the other routes'
        // middles and ultimates are left out, not greyed). On the right the move in view: its animation looping, how to
        // press it, what it does, its level and recipe, and a 研习 button. The HUD has no skill row any more, so this is
        // where a player looks up and learns their inputs. Columns keep the design's order of the universal inputs
        // (K+L, 长按K, J+L, 长按J, 被动, 空格+L).
        static readonly int[] TreeColumns = { 5, 4, 2, 3, 1, 0 };
        readonly List<(RectTransform rect, string hero, int route, int stage)> studyNodes = new();
        Text studyDetailName, studyDetailLevel, studyDetailRoute, studyDetailKeys, studyDetailBody, studyDetailCost;
        Image studyPreview;
        Button studyButton, commandButton;
        Text studyButtonLabel;
        int studyDetailShown = -1, studySelected = -1, studyPreviewFrame;
        string studySelectedId;
        LayeredClip studyPreviewClip;
        float studyPreviewClock;
        GameObject studyFocusSeen;

        // the menu canvas is 1280 x 720 (LanMenu's CanvasScaler)
        const int StudyWidth = 1240, StudyHeight = 700;
        const float TreeLeft = 58, TreeRight = 780, TreeGap = 8, DetailLeft = 796, DetailWidth = 420, DetailTop = 104;
        const float UltTop = 104, MiddleTop = 226, CoreTop = 348, CardHeight = 96, RootTop = 468;

        void DrawStudy(RectTransform root)
        {
            int heroIndex = LocalHeroIndex;
            if (!LanSession.ValidCharacter(heroIndex)) return;
            var hero = CharacterDef.Roster[heroIndex];
            int main = SkillLoadout.OpenRoute(hero.id);
            var growth = LocalGrowth;
            CenterPanel(root, "研习", StudyWidth, StudyHeight);
            Portrait(panel, hero.id, 24, 12, 72, 72);
            Label(panel, "技能板", 34, Cream, 108, 8, 300, 46, true);
            Label(panel, hero.displayName + "  ·  主修 " + PracticeSkillBook.BranchName(hero.id, main), 18, Muted, 110, 52, 460, 28);
            ResourceChips(StudyWidth - 32 - 3 * ChipStep - FundsChipWidth, 26);
            Rule(panel, 30, 92, StudyWidth - 60, 2, UiSkin.RimSoft);

            studyNodes.Clear();
            studyDetailShown = -1;
            // the main route's column is twice as wide, so its A and B fit side by side with their names
            float unit = (TreeRight - TreeLeft - (TreeColumns.Length - 1) * TreeGap) / (TreeColumns.Length + 1);
            float Width(int c) => TreeColumns[c] == main ? 2 * unit : unit;
            float Left(int c) { float x = TreeLeft; for (int i = 0; i < c; i++) x += Width(i) + TreeGap; return x; }
            float Center(int c) => Left(c) + Width(c) / 2;
            // the tiers' names down the left edge, as on the desk
            Label(panel, "终", 18, Gold, 28, UltTop + CardHeight / 2 - 14, 26, 28, true);
            Label(panel, "中", 18, Gold, 28, MiddleTop + CardHeight / 2 - 14, 26, 28, true);
            Label(panel, "基", 18, Gold, 28, CoreTop + CardHeight / 2 - 14, 26, 28, true);

            // the hero at the root, and the branches up to each core
            float bus = CoreTop + CardHeight + 12, rootX = (TreeLeft + TreeRight) / 2;
            Rule(panel, Center(0), bus, Center(TreeColumns.Length - 1) - Center(0), 2, UiSkin.RimSoft);
            Rule(panel, rootX - 1, bus, 2, RootTop - bus, UiSkin.RimSoft);
            var rootChip = Box(panel, "根", rootX - 90, RootTop, 180, 36);
            UiSkin.Apply(rootChip.gameObject.AddComponent<Image>(), UiSkin.Look.Chip).color = UiSkin.SlotFill;
            Portrait(rootChip, hero.id, 8, 3, 30, 30);
            Label(rootChip, hero.displayName, 17, Cream, 44, 0, 130, 36, true);

            var cards = new Dictionary<(int route, int stage), Button>();
            for (int c = 0; c < TreeColumns.Length; c++)
            {
                int route = TreeColumns[c];
                float x = Left(c), column = Width(c), mid = Center(c);
                Color branch = skillColors[route / 2];
                Rule(panel, mid - 1, CoreTop + CardHeight, 2, bus - CoreTop - CardHeight, branch);
                cards[(route, 0)] = DrawStudyNode(hero.id, route, 0, main, growth, x, CoreTop, column, CardHeight);
                if (!SkillLoadout.Playable(hero.id, route, 1)) continue;
                // the main route: A and B side by side above its core, the ultimate on top
                float half = (column - 6) / 2;
                for (int stage = 1; stage <= 2; stage++)
                {
                    float hx = x + (stage - 1) * (half + 6);
                    Rule(panel, hx + half / 2 - 1, MiddleTop + CardHeight, 2, CoreTop - MiddleTop - CardHeight, branch);
                    Rule(panel, hx + half / 2 - 1, UltTop + CardHeight, 2, MiddleTop - UltTop - CardHeight, branch);
                    cards[(route, stage)] = DrawStudyNode(hero.id, route, stage, main, growth, hx, MiddleTop, half, CardHeight);
                }
                cards[(route, 3)] = DrawStudyNode(hero.id, route, 3, main, growth, x, UltTop, column, CardHeight);
            }
            DrawStudyDetailPane();   // first: the cards' navigation points at its buttons
            LinkStudyNodes(cards, main);
            int keep = studySelectedId == null ? -1 : studyNodes.FindIndex(n => n.rect.name == studySelectedId);
            SelectStudyNode(keep >= 0 ? keep : studyNodes.FindIndex(n => n.route == main && n.stage == 0));

            // Specialist bonuses from what has been spent, then the crossed disciplines (under the tree).
            float y = 516, w = (TreeRight - 30) / StudyResource.Count;
            Rule(panel, 30, y - 6, TreeRight - 30, 2, UiSkin.RimSoft);
            for (int r = 0; r < StudyResource.Count; r++)
            {
                int tier = growth.Tier(r);
                string bonus = tier == 0 ? $"再投入 {RunSkillGrowth.SpecialistStep - growth.Spent(r)} 份生效" : GrowthBonuses.Describe(r, tier);
                Label(panel, $"{StudyResource.Disciplines[r]}专精 {(tier == 0 ? "—" : "Lv" + tier)}", 16, StudyResource.Colors[r], 32 + r * w, y, 200, 24, true);
                var said = Label(panel, $"已投入 {growth.Spent(r)} · {bonus}", 14, Muted, 32 + r * w, y + 22, w - 10, 22);
                said.resizeTextForBestFit = true; said.resizeTextMinSize = 10; said.resizeTextMaxSize = 14;
            }
            var crossings = new StringBuilder();
            foreach (var c in StudyResource.Crossings)
            {
                bool on = growth.Crossed(c.a, c.b);
                crossings.Append(crossings.Length > 0 ? "    " : "").Append(on ? "◆ " : "◇ ").Append(c.name)
                    .Append($"（{StudyResource.Names[c.a]}+{StudyResource.Names[c.b]} 各投入 {RunSkillGrowth.CrossingSpend}）· {GrowthBonuses.CrossingEffect(c.status)}");
            }
            var crossed = Label(panel, "交叉学科  " + crossings, 14, Cream, 32, y + 48, TreeRight - 36, 40);
            crossed.horizontalOverflow = HorizontalWrapMode.Wrap;
            crossed.resizeTextForBestFit = true; crossed.resizeTextMinSize = 9; crossed.resizeTextMaxSize = 14;   // three crossings fit

            // Backpack: drop one on the floor for a teammate (anyone can pick it up).
            Rule(panel, 30, 604, StudyWidth - 60, 2, UiSkin.RimSoft);
            Label(panel, "背包", 18, Cream, 32, 614, 56, 38, true);
            for (int r = 0; r < StudyResource.Count; r++)
            {
                int resource = r;
                Button($"丢下 1 {StudyResource.Names[r]}", 92 + r * 150, 614, 140, () => DropResource(resource),
                    enabled: growth.Held(r) > 0, height: 38, fontSize: 15);
            }
            Button("关闭", StudyWidth - 140, 614, 110, CloseGrowthPanel, height: 38, fontSize: 15);
            growthHint = Label(panel, "点一招在右边看动作和按法，再按「研习」学会或升级（再点一次同一招也行）· 初始招各花 1 份本学科资源；中级 A / B 各偏一种，终极三种都要",
                14, Muted, 32, 656, StudyWidth - 64, 36);
            growthHint.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        /// Keyboard and pad: up the tree and down again, along the cores sideways, between A and B.
        void LinkStudyNodes(Dictionary<(int route, int stage), Button> cards, int main)
        {
            Button At(int route, int stage) => cards.TryGetValue((route, stage), out var b) ? b : null;
            for (int c = 0; c < TreeColumns.Length; c++)
            {
                int route = TreeColumns[c];
                var core = At(route, 0);
                if (!core) continue;
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnLeft = c > 0 ? At(TreeColumns[c - 1], 0) : null;
                nav.selectOnRight = c + 1 < TreeColumns.Length ? At(TreeColumns[c + 1], 0) : null;
                nav.selectOnUp = At(route, 1) ?? At(route, 3);
                nav.selectOnDown = studyButton;
                core.navigation = nav;
            }
            Button a = At(main, 1), b = At(main, 2), ult = At(main, 3), mainCore = At(main, 0);
            if (a) a.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = b, selectOnUp = ult, selectOnDown = mainCore };
            if (b) b.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = a, selectOnUp = ult, selectOnDown = mainCore };
            if (ult) ult.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = a ?? b ?? mainCore, selectOnRight = commandButton };
            if (b) { var nb = b.navigation; nb.selectOnRight = commandButton; b.navigation = nb; }
            if (studyButton) studyButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = commandButton, selectOnLeft = mainCore };
            // 换搓招 answers for the move last focused on the tree: left goes back to it
            if (commandButton) commandButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = studyButton, selectOnLeft = ult ?? b ?? mainCore };
        }

        void DrawStudyDetailPane()
        {
            var paper = Box(panel, "招式详情", DetailLeft, DetailTop, DetailWidth, 446);
            var bg = paper.gameObject.AddComponent<Image>();
            UiSkin.Apply(bg, UiSkin.Look.Slot, .9f).color = new Color32(22, 30, 28, 240);
            bg.raycastTarget = false;
            studyDetailName = Label(paper, "", 22, Cream, 14, 6, DetailWidth - 28, 30, true);
            studyDetailName.resizeTextForBestFit = true; studyDetailName.resizeTextMinSize = 14; studyDetailName.resizeTextMaxSize = 22;
            studyDetailLevel = Label(paper, "", 15, Gold, 14, 36, DetailWidth - 28, 22, true);
            studyDetailRoute = Label(paper, "", 13, Muted, 14, 58, DetailWidth - 28, 20);
            studyDetailKeys = Label(paper, "", 17, UiSkin.Accent, 14, 80, DetailWidth - 140, 26, true);
            studyDetailKeys.resizeTextForBestFit = true; studyDetailKeys.resizeTextMinSize = 12; studyDetailKeys.resizeTextMaxSize = 17;
            var stage = Box(paper, "动作", 14, 110, DetailWidth - 28, 180);
            var stageBg = stage.gameObject.AddComponent<Image>();
            stageBg.color = new Color32(10, 16, 15, 255); stageBg.raycastTarget = false;
            studyPreview = Box(stage, "动作帧", 8, 6, DetailWidth - 44, 168).gameObject.AddComponent<Image>();
            studyPreview.preserveAspect = true; studyPreview.raycastTarget = false;
            studyDetailBody = Label(paper, "", 15, Cream, 14, 296, DetailWidth - 28, 100);
            studyDetailBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            studyDetailBody.verticalOverflow = VerticalWrapMode.Truncate;
            studyDetailBody.resizeTextForBestFit = true; studyDetailBody.resizeTextMinSize = 10; studyDetailBody.resizeTextMaxSize = 15;
            studyDetailCost = Label(paper, "", 14, Cream, 14, 398, DetailWidth - 28, 44);
            studyDetailCost.horizontalOverflow = HorizontalWrapMode.Wrap;
            studyDetailCost.supportRichText = true;
            studyButton = Button("研习", DetailLeft, DetailTop + 454, DetailWidth, () =>
            {
                if (studySelected >= 0 && studySelected < studyNodes.Count)
                {
                    var n = studyNodes[studySelected];
                    StudyStage(n.route, n.stage);
                }
            }, primary: true, height: 44, fontSize: 19);
            studyButton.name = "研习按钮";
            commandButton = Button("换搓招", DetailLeft + DetailWidth - 118, DetailTop + 78, 104, NextCommand, height: 30, fontSize: 14);
            commandButton.name = "换搓招";
            studyButtonLabel = studyButton.GetComponentInChildren<Text>();
        }

        static string StudyMoveName(string hero, int route, int stage)
        {
            var slots = PracticeSkillBook.RouteEntry(hero, route)?.slotNames;
            return slots != null && stage < slots.Length && !string.IsNullOrEmpty(slots[stage]) ? slots[stage] :
                PracticeSkillBook.Name(PracticeSkillBook.GuideId(hero, route, stage));
        }

        // `paper`: the cream detail strip washes the bright resource colours out, so it gets darker ink.
        static string CostText(int[] cost, RunSkillGrowth growth, bool paper = false)
        {
            var b = new StringBuilder();
            for (int r = 0; r < StudyResource.Count; r++)
            {
                if (cost[r] <= 0) continue;
                Color ink = growth.Held(r) < cost[r] ? (Color)(paper ? new Color32(112, 112, 104, 255) : new Color32(150, 150, 140, 255)) :
                    paper ? Color.Lerp(StudyResource.Colors[r], Color.black, .45f) : StudyResource.Colors[r];
                b.Append(b.Length > 0 ? " " : "").Append($"<color=#{ColorUtility.ToHtmlStringRGB(ink)}>{StudyResource.Names[r]} {cost[r]}</color>");
            }
            return b.ToString();
        }

        // One move of the tree, a card named by its guide ID so focus and the selection survive a redraw: the input that
        // casts it along the top (the core's universal input, a middle or ultimate's number key once it is on one), the
        // icon, the name and a short state. A click selects it; a click on the selected one (Enter, the pad's A) studies it.
        Button DrawStudyNode(string hero, int route, int stage, int main, RunSkillGrowth growth, float x, float y, float width, float height)
        {
            string id = PracticeSkillBook.GuideId(hero, route, stage);
            int rank = growth.Level(route, stage);
            bool maxed = rank >= RunSkillGrowth.MaxLevel;
            string block = growth.StudyBlock(hero, route, stage);
            var node = Box(panel, id, x, y, width, height);
            int index = studyNodes.Count;
            studyNodes.Add((node, hero, route, stage));
            var frame = UiSkin.Apply(node.gameObject.AddComponent<Image>(), UiSkin.Look.Slot);
            frame.color = rank > 0 ? UiSkin.SlotFill : new Color32(46, 50, 46, 255);
            var button = node.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            button.onClick.AddListener(() =>
            {
                GameAudio.Play(GameAudio.Cue.Click);
                if (studySelected == index) StudyStage(route, stage);
                else SelectStudyNode(index);
            });
            var colors = button.colors;
            colors.highlightedColor = colors.selectedColor = new Color32(188, 221, 195, 255);
            button.colors = colors;
            Color branch = skillColors[route / 2];
            if (rank > 0) Rule(node, 3, 0, width - 6, 3, branch);   // learned: the branch colour on top

            string keys = StudyKeys(hero, route, stage, main, growth, short_: true);
            var key = Label(node, keys, 12, UiSkin.Accent, 3, 4, width - 6, 16, true);
            key.alignment = TextAnchor.MiddleCenter;
            key.resizeTextForBestFit = true; key.resizeTextMinSize = 9; key.resizeTextMaxSize = 12;
            const float iconSize = 42;
            var icon = Box(node, "技能图标", (width - iconSize) / 2, 20, iconSize, iconSize).gameObject.AddComponent<Image>();
            icon.sprite = SkillIconArt.Get(id); icon.preserveAspect = true; icon.raycastTarget = false;
            icon.enabled = icon.sprite;
            icon.color = rank > 0 ? Color.white : new Color(1, 1, 1, .55f);
            var name = Label(node, StudyMoveName(hero, route, stage), 13, rank > 0 ? Cream : Muted, 3, 63, width - 6, 17, true);
            name.alignment = TextAnchor.MiddleCenter;
            name.resizeTextForBestFit = true; name.resizeTextMinSize = 8; name.resizeTextMaxSize = 13;
            string state = maxed ? "满级" : rank > 0 ? $"Lv.{rank}" + (block == null ? " 可升" : "") : block == null ? "可学" : "未学";
            var status = Label(node, state, 11, block == null && !maxed ? UiSkin.Accent : Muted, 3, 79, width - 6, 14);
            status.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        /// How a move is cast, in words: a core's universal input, a middle or ultimate's number key (once learned it
        /// sits on one of 1-3, in the order the run gave it). short_: for the card's top line.
        static string StudyKeys(string hero, int route, int stage, int main, RunSkillGrowth growth, bool short_)
        {
            if (stage == 0) return short_ ? PlayerController.TriggerLabel(route) :
                PlayerController.TriggerLabel(route) + "　" + PlayerController.TriggerHint(route);
            // A, B and the ultimate: 搓招 only (the lead, 2026-12-11), the player's choice from 换搓招 or the default
            string id = PracticeSkillBook.GuideId(hero, route, stage);
            string label = SkillCommandCatalog.Label(id, route == main ? growth.Command(stage) : null).Replace("、", short_ ? "" : " ");
            if (short_) label = label.Replace(" + ", "+").Replace("前", "→").Replace("后", "←").Replace("上", "↑").Replace("下", "↓");
            return short_ ? label : "搓招 " + label;
        }

        void SelectStudyNode(int index)
        {
            if (index < 0 || index >= studyNodes.Count) return;
            studySelected = index;
            studySelectedId = studyNodes[index].rect.name;
            for (int i = 0; i < studyNodes.Count; i++)
                if (studyNodes[i].rect && studyNodes[i].rect.TryGetComponent<Image>(out var frame))
                    frame.transform.localScale = i == index ? new Vector3(1.04f, 1.04f, 1f) : Vector3.one;
            ShowStudyDetail(index);
        }

        // The pointer over a move shows it on the right; keyboard or pad focus selects it; otherwise the selection shows.
        void TrackStudyDetail()
        {
            if (page != Page.Study || studyNodes.Count == 0) return;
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
            if (focused != studyFocusSeen && !(mouse != null && mouse.leftButton.isPressed))
            {
                studyFocusSeen = focused;
                int f = focused ? studyNodes.FindIndex(n => n.rect && n.rect.gameObject == focused) : -1;
                if (f >= 0 && f != studySelected) SelectStudyNode(f);
            }
            ShowStudyDetail(index >= 0 ? index : studySelected);
            TickStudyPreview();
        }

        void ShowStudyDetail(int index)
        {
            var growth = LocalGrowth;
            if (index == studyDetailShown || index < 0 || index >= studyNodes.Count || !studyDetailName || growth == null) return;
            studyDetailShown = index;
            var (_, hero, route, stage) = studyNodes[index];
            string id = PracticeSkillBook.GuideId(hero, route, stage);
            int main = SkillLoadout.OpenRoute(hero);
            int rank = growth.Level(route, stage);
            bool maxed = rank >= RunSkillGrowth.MaxLevel;
            studyDetailName.text = StudyMoveName(hero, route, stage);
            studyDetailLevel.text = rank == 0 ? "未习得" : maxed ? $"Lv.{rank} · 已满级" : $"Lv.{rank}";
            studyDetailRoute.text = $"{RhinoSpecialization.Branches[route / 2]}{(route % 2 == 0 ? " I" : " II")} · " +
                $"{PracticeSkillBook.BranchName(hero, route)} · {RhinoSpecialization.Stages[stage]}";
            studyDetailKeys.text = "按法：" + StudyKeys(hero, route, stage, main, growth, short_: false);
            string detail = GrowthSkillDetail(hero, route, stage, id);
            string effect = RunSkillTuning.Describe(id, maxed ? rank : rank + 1, compare: !maxed && rank > 0);
            studyDetailBody.text = string.IsNullOrEmpty(effect) ? detail : detail + "\n" + effect;
            string block = growth.StudyBlock(hero, route, stage);
            studyDetailCost.text = maxed ? "已满级" :
                "需要 " + CostText(growth.NextRecipe(route, stage), growth) + "\n" + (block ?? "可以研习");
            bool selectedShown = index == studySelected;
            if (commandButton) commandButton.gameObject.SetActive(selectedShown && stage > 0 && route == main);
            if (studyButton)
            {
                studyButton.interactable = selectedShown && block == null && !maxed;
                if (studyButtonLabel) studyButtonLabel.text = !selectedShown ? "点一下选中这一招" : maxed ? "已满级" :
                    rank == 0 ? "研习（学会）" : $"研习（Lv.{rank} → Lv.{rank + 1}）";
            }
            studyPreviewClip = SkillPreview.Clip(growthLevel ? growthLevel.assets : null, id);
            studyPreviewFrame = 0; studyPreviewClock = 0f;
            if (studyPreview)
            {
                studyPreview.sprite = studyPreviewClip ? studyPreviewClip.body[0] : SkillIconArt.Get(id);
                studyPreview.enabled = studyPreview.sprite;
                // a move with no animation yet shows its icon, smaller
                studyPreview.rectTransform.localScale = studyPreviewClip ? Vector3.one : new Vector3(.6f, .6f, 1f);
            }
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

        // Some field-guide entries describe the animation. The study cards also need the input that starts it.
        static string GrowthSkillDetail(string hero, int route, int stage, string id) => id switch
        {
            "rhino.tajriba.combo.core" => "扫腿起手，把敌人挑空，再用双蹄砸落。",
            RunSkillTuning.Capture => "掷球尝试收服敌人。收服的随从会发射飞弹。",
            RunSkillTuning.Cats => "召来小猫，用飞弹自动攻击敌人。",
            RunSkillTuning.Dogs => "召来猎犬，用飞弹自动攻击敌人。",
            RunSkillTuning.Recall => "回收自己的随从。每只出门时会分身或变大。",
            RunSkillTuning.AncientIai => "J+L 居合：快速射出一支重箭，同时往后小跳一步。",
            RunSkillTuning.TrackingArrow => "获得 15 支追踪箭。每点一下远攻键跃起射一支。",
            RunSkillTuning.ArrowRain => "方向键调整箭雨落点，再按远攻或近战键确认。",
            RunSkillTuning.SwordStorm => "用光剑封住强敌，随后降下群剑和雷击。",
            _ => hero == "gorilla" ? BuckSpecialization.Get(route, stage).description : PracticeSkillBook.Detail(id)
        };

        // 交易, laid out like an MMO vendor window (WoW's merchant frame, MapleStory's two-pane shop): the trader's face in
        // the corner, his goods on the left (a click buys one), the backpack on the right with its counts in the slot
        // corners (a click sells one), each price as the 经费 icon and a number, red when it cannot be paid, and the
        // wallet at the bottom right. The name shows only under the pointer or the focus.
        const float TradeSlotSide = 84, TradeSlotStep = 102;
        static readonly Color PriceShort = new Color32(226, 92, 76, 255);
        readonly List<(RectTransform rect, int resource, bool buy)> tradeSlots = new();
        Text tradeTip;
        int tradeTipShown = -1;

        void DrawMerchant(RectTransform root)
        {
            const int width = 720, height = 380;
            CenterPanel(root, "部落商人", width, height);
            MerchantFace(30, 18, 80);
            Label(panel, "部落商人", 30, Cream, 126, 34, 260, 48, true);
            Rule(panel, 37, 112, width - 74, 2, UiSkin.RimSoft);

            float buyLeft = 52, sellLeft = width / 2 + 22;
            Label(panel, "购买", 20, Muted, buyLeft, 120, 120, 30, true);
            Label(panel, "出售", 20, Muted, sellLeft, 120, 120, 30, true);
            Rule(panel, width / 2 - 1, 126, 2, 152, UiSkin.RimSoft);
            tradeSlots.Clear();
            tradeTipShown = -1;
            for (int r = 0; r < StudyResource.Count; r++) TradeSlot(r, true, buyLeft + r * TradeSlotStep, 156);
            for (int r = 0; r < StudyResource.Count; r++) TradeSlot(r, false, sellLeft + r * TradeSlotStep, 156);

            Rule(panel, 37, 292, width - 74, 2, UiSkin.RimSoft);
            tradeTip = Label(panel, "", 18, Cream, 44, 300, 260, 48);
            tradeTip.supportRichText = true;
            growthHint = Label(panel, "", 16, Muted, 300, 300, 190, 48);   // a failure, or a LAN guest waiting for the host
            growthHint.alignment = TextAnchor.MiddleRight;
            float walletX = width - 206;
            Chip(StudyResource.FundsIcon, LocalCurrency.ToString(), Gold, walletX, 302, 160, 44, 26, 36, "经费");
            if (tradeFloat != 0 && Time.unscaledTime - tradeFloatAt < 2f)
            {
                var rise = Label(panel, (tradeFloat > 0 ? "+" : "−") + Mathf.Abs(tradeFloat), 22, tradeFloat > 0 ? StudyResource.Colors[StudyResource.Texts] : PriceShort,
                    walletX - 66, 306, 60, 36, true);
                rise.alignment = TextAnchor.MiddleRight;
                UiRise.Launch(rise);
            }
            tradeFloat = 0;
            Button("×", width - 76, 30, 46, CloseGrowthPanel, height: 46, fontSize: 30);   // after the slots, so the focus opens on a trade
        }

        // The trader's portrait (a full figure, as the HUD and story use it) cut down to his head, in a slot frame.
        void MerchantFace(float x, float y, float side)
        {
            var frame = Box(panel, "商人头像", x, y, side, side);
            UiSkin.Apply(frame.gameObject.AddComponent<Image>(), UiSkin.Look.Slot).color = UiSkin.SlotFill;
            var sprite = growthLevel && growthLevel.assets ? growthLevel.assets.Portrait(Merchant.Prefix) : null;
            if (!sprite) return;
            float inner = side - 6, w = sprite.rect.width, h = sprite.rect.height;
            float scale = inner / (w * .36f);                       // a third of the figure's width around the head
            var window = Box(frame, "裁切", 3, 3, inner, inner);
            window.gameObject.AddComponent<RectMask2D>();
            var face = Box(window, "脸", inner / 2 - w * .5f * scale, inner / 2 - h * .16f * scale, w * scale, h * scale).gameObject.AddComponent<Image>();
            face.sprite = sprite; face.raycastTarget = false;
        }

        // One trade: the item in a slot (click, Enter or the pad's A trades one) and its price under it.
        void TradeSlot(int resource, bool buy, float x, float y)
        {
            int held = LocalGrowth.Held(resource);
            bool can = buy ? LocalCurrency >= Merchant.BuyPrice : held > 0;
            var slot = Box(panel, (buy ? "买" : "卖") + StudyResource.Names[resource], x, y, TradeSlotSide, TradeSlotSide);   // a fixed name keeps the focus across the redraw
            tradeSlots.Add((slot, resource, buy));
            var frame = UiSkin.Apply(slot.gameObject.AddComponent<Image>(), UiSkin.Look.Slot);
            frame.color = UiSkin.SlotFill;
            var button = slot.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            button.interactable = can;
            button.onClick.AddListener(() => { GameAudio.Play(GameAudio.Cue.Click); Trade(resource, buy); });
            var colors = button.colors;
            colors.highlightedColor = colors.selectedColor = new Color32(188, 221, 195, 255);
            colors.disabledColor = new Color32(150, 150, 140, 255);
            button.colors = colors;

            var icon = Box(slot, "图标", 10, 8, TradeSlotSide - 20, TradeSlotSide - 20).gameObject.AddComponent<Image>();
            icon.sprite = GameSprites.Get(StudyResource.Icons[resource]);
            icon.preserveAspect = true; icon.raycastTarget = false; icon.enabled = icon.sprite;
            icon.color = new Color(1, 1, 1, can ? 1f : .22f);   // as the study tree greys a locked move (the canvas blends in linear space)
            if (!icon.sprite) Label(slot, StudyResource.Names[resource], 20, StudyResource.Colors[resource], 0, 0, TradeSlotSide, TradeSlotSide, true).alignment = TextAnchor.MiddleCenter;
            if (!buy)   // the backpack's count in the corner, as an MMO bag shows a stack
            {
                var count = Label(slot, held.ToString(), 20, held > 0 ? Cream : Muted, 4, TradeSlotSide - 30, TradeSlotSide - 10, 28, true);
                count.alignment = TextAnchor.LowerRight;
                UiSkin.Soft(count, 1.4f, .9f).font = font;
            }
            int price = buy ? Merchant.BuyPrice : Merchant.SellPrice;
            Chip(StudyResource.FundsIcon, price.ToString(), can ? Gold : buy ? PriceShort : Muted, x + 14, y + TradeSlotSide + 6, TradeSlotSide - 8, 30, 20, 24, "经费");
        }

        // MMO tooltips, kept to one line: the slot under the mouse (even a greyed one), else the one in focus.
        void TrackMerchantTip()
        {
            if (page != Page.Merchant || !tradeTip || tradeSlots.Count == 0) return;
            int index = -1;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                var at = mouse.position.ReadValue();
                for (int i = 0; i < tradeSlots.Count && index < 0; i++)
                    if (tradeSlots[i].rect && RectTransformUtility.RectangleContainsScreenPoint(tradeSlots[i].rect, at, null)) index = i;
            }
            if (index < 0)
            {
                var focus = CurrentControl();
                if (focus) index = tradeSlots.FindIndex(s => s.rect && s.rect.gameObject == focus.gameObject);
            }
            if (index == tradeTipShown) return;
            tradeTipShown = index;
            if (index < 0) { tradeTip.text = ""; return; }
            var (_, resource, buy) = tradeSlots[index];
            tradeTip.text = $"<color=#{ColorUtility.ToHtmlStringRGB(StudyResource.Colors[resource])}>{StudyResource.Names[resource]}</color>　{(buy ? "买一份" : "卖一份")}";
        }
    }

    // A label that rises a little and fades out on unscaled time (solo trades happen under the pause): the wallet's +10 / −20.
    sealed class UiRise : MonoBehaviour
    {
        const float Life = .9f, Height = 22f;
        Text text;
        RectTransform rect;
        Vector2 from;
        float age;

        internal static void Launch(Text text)
        {
            var rise = text.gameObject.AddComponent<UiRise>();
            rise.text = text;
            rise.rect = (RectTransform)text.transform;
            rise.from = rise.rect.anchoredPosition;
        }

        void Update()
        {
            age += Time.unscaledDeltaTime;
            if (age >= Life) { Destroy(gameObject); return; }
            float t = age / Life;
            rect.anchoredPosition = from + new Vector2(0, Height * (1 - (1 - t) * (1 - t)));
            var c = text.color; c.a = Mathf.Clamp01((Life - age) * 3f); text.color = c;
        }
    }
}
