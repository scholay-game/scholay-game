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

        // The tree (planning/四角色主流派局内成长.md, 单树骨架): one column per route, red to green as the design orders the
        // universal inputs (K+L, 长按K, J+L, 长按J, 被动, 空格+L), its core on top and its middle A, B and ultimate below.
        static readonly int[] TreeColumns = { 5, 4, 2, 3, 1, 0 };
        readonly List<(RectTransform rect, string hero, int route, int stage)> studyNodes = new();
        Text studyDetailName, studyDetailRoute, studyDetailBody, studyDetailCost;
        int studyDetailShown = -1;

        void DrawStudy(RectTransform root)
        {
            int heroIndex = LocalHeroIndex;
            if (!LanSession.ValidCharacter(heroIndex)) return;
            var hero = CharacterDef.Roster[heroIndex];
            int main = SkillLoadout.OpenRoute(hero.id);
            var growth = LocalGrowth;
            const int width = 1180, height = 668;
            CenterPanel(root, "研习", width, height);
            Portrait(panel, hero.id, 28, 14, 84, 84);
            Label(panel, "研习", 40, Cream, 128, 12, 260, 52, true);
            Label(panel, hero.displayName + "  ·  主修 " + PracticeSkillBook.BranchName(hero.id, main), 20, Muted, 130, 62, 420, 30);
            ResourceChips(width - 40 - 3 * ChipStep - FundsChipWidth, 30);
            Rule(panel, 37, 106, width - 74, 2, UiSkin.RimSoft);

            studyNodes.Clear();
            studyDetailShown = -1;
            const float left = 30, gap = 10, top = 114;
            float column = (width - 2 * left - 5 * gap) / TreeColumns.Length;
            for (int c = 0; c < TreeColumns.Length; c++)
            {
                int route = TreeColumns[c];
                float x = left + c * (column + gap);
                Rule(panel, x, top, column, 3, skillColors[route / 2]);
                var head = Label(panel, PlayerController.TriggerLabel(route) + "  " + PracticeSkillBook.BranchName(hero.id, route), 16,
                    route == main ? Gold : skillColors[route / 2], x + 2, top + 4, column - 4, 24, true);
                head.resizeTextForBestFit = true; head.resizeTextMinSize = 12; head.resizeTextMaxSize = 16;
                DrawStudyNode(hero.id, route, 0, growth, x, top + 30, column, 62);
                for (int stage = 1; stage < RunSkillGrowth.Stages; stage++)
                    DrawStudyNode(hero.id, route, stage, growth, x, top + 98 + (stage - 1) * 52, column, 48);
            }

            // the move under the mouse, else the one in focus (TrackStudyDetail)
            var paper = Rule(panel, 30, 372, width - 60, 92, Color.white);
            UiSkin.Apply(paper.GetComponent<Image>(), UiSkin.Look.Paper);
            studyDetailName = Label(paper, "", 20, pageInk, 12, 4, 520, 28, true);
            studyDetailRoute = Label(paper, "", 15, new Color32(78, 95, 88, 255), 540, 4, width - 60 - 552, 28);
            studyDetailRoute.alignment = TextAnchor.MiddleRight;
            studyDetailBody = Label(paper, "", 15, pageInk, 12, 32, width - 60 - 24, 36);
            studyDetailBody.verticalOverflow = VerticalWrapMode.Truncate;
            studyDetailCost = Label(paper, "", 15, pageInk, 12, 66, width - 60 - 24, 24, true);
            studyDetailCost.supportRichText = true;
            ShowStudyDetail(studyNodes.FindIndex(n => n.route == main && n.stage == 0));

            // Specialist bonuses from what has been spent, then the crossed disciplines.
            float y = 470;
            for (int r = 0; r < StudyResource.Count; r++)
            {
                int tier = growth.Tier(r);
                string bonus = tier == 0 ? $"再投入 {RunSkillGrowth.SpecialistStep - growth.Spent(r)} 份生效" : GrowthBonuses.Describe(r, tier);
                Label(panel, $"{StudyResource.Disciplines[r]}专精 {(tier == 0 ? "—" : "Lv" + tier)}", 19, StudyResource.Colors[r], 40 + r * 370, y, 160, 28, true);
                Label(panel, $"已投入 {growth.Spent(r)} · {bonus}", 16, Muted, 40 + r * 370, y + 26, 350, 26);
            }
            var crossings = new StringBuilder();
            foreach (var c in StudyResource.Crossings)
            {
                bool on = growth.Crossed(c.a, c.b);
                crossings.Append(crossings.Length > 0 ? "    " : "").Append(on ? "◆ " : "◇ ").Append(c.name)
                    .Append($"（{StudyResource.Names[c.a]}+{StudyResource.Names[c.b]} 各投入 {RunSkillGrowth.CrossingSpend}）· {GrowthBonuses.CrossingEffect(c.status)}");
            }
            var crossed = Label(panel, "交叉学科  " + crossings, 16, Cream, 40, y + 58, width - 80, 28);
            crossed.resizeTextForBestFit = true; crossed.resizeTextMinSize = 11; crossed.resizeTextMaxSize = 16;   // three crossings fit

            // Backpack: drop one on the floor for a teammate (anyone can pick it up).
            Rule(panel, 37, 568, width - 74, 2, UiSkin.RimSoft);
            Label(panel, "背包", 20, Cream, 40, 584, 60, 40, true);
            for (int r = 0; r < StudyResource.Count; r++)
            {
                int resource = r;
                Button($"丢下 1 {StudyResource.Names[r]}", 104 + r * 176, 582, 164, () => DropResource(resource),
                    enabled: growth.Held(r) > 0, height: 42, fontSize: 17);
            }
            Button("关闭", width - 170, 582, 130, CloseGrowthPanel, height: 42, fontSize: 17);
            growthHint = Label(panel, "点一招研习 · 初始招各花 1 份本学科资源；中级 A / B 各偏一种，终极三种都要；其他枝的中级和终极以后开放", 16, Muted, 40, 628, width - 80, 30);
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

        // One move of the tree; named by its guide ID so focus survives a redraw. Click to study when nothing blocks it.
        void DrawStudyNode(string hero, int route, int stage, RunSkillGrowth growth, float x, float y, float width, float height)
        {
            string id = PracticeSkillBook.GuideId(hero, route, stage);
            bool open = SkillLoadout.Playable(hero, route, stage);
            int rank = growth.Level(route, stage);
            bool maxed = rank >= RunSkillGrowth.MaxLevel;
            string block = growth.StudyBlock(hero, route, stage);
            var node = Box(panel, id, x, y, width, height);
            studyNodes.Add((node, hero, route, stage));
            var frame = UiSkin.Apply(node.gameObject.AddComponent<Image>(), UiSkin.Look.Slot);
            frame.color = open ? UiSkin.SlotFill : new Color32(58, 60, 56, 255);
            var button = node.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            button.interactable = block == null;
            button.onClick.AddListener(() => { GameAudio.Play(GameAudio.Cue.Click); StudyStage(route, stage); });
            var colors = button.colors;
            colors.highlightedColor = colors.selectedColor = new Color32(188, 221, 195, 255);
            colors.disabledColor = new Color32(150, 150, 140, 255);
            button.colors = colors;
            if (rank > 0) Rule(node, 3, 0, width - 6, 3, skillColors[route / 2]);   // learned: the branch colour on top

            float iconSize = height - 12;
            var icon = Box(node, "技能图标", 6, 6, iconSize, iconSize).gameObject.AddComponent<Image>();
            icon.sprite = SkillIconArt.Get(id); icon.preserveAspect = true; icon.raycastTarget = false;
            icon.enabled = icon.sprite;
            icon.color = rank > 0 ? Color.white : new Color(1, 1, 1, open ? .5f : .22f);
            float textX = iconSize + 12, textW = width - iconSize - 16;
            var name = Label(node, StudyMoveName(hero, route, stage), stage == 0 ? 17 : 15, open ? Cream : Muted, textX, 3, textW, height * .5f, true);
            name.resizeTextForBestFit = true; name.resizeTextMinSize = 11; name.resizeTextMaxSize = stage == 0 ? 17 : 15;
            string state = !open ? "未开放" : maxed ? $"Lv.{rank} 已满级" :
                block == null ? (rank == 0 ? "可学 " : $"Lv.{rank}→{rank + 1} ") + CostText(growth.NextRecipe(route, stage), growth) :
                rank > 0 ? $"Lv.{rank} · {block}" : block;
            var status = Label(node, state, 13, block == null ? UiSkin.Accent : Muted, textX, height * .5f, textW, height * .5f - 2);
            status.supportRichText = true;
            status.resizeTextForBestFit = true; status.resizeTextMinSize = 10; status.resizeTextMaxSize = 13;
        }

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
            var focus = index < 0 ? CurrentControl() : null;
            if (focus) index = studyNodes.FindIndex(n => n.rect && n.rect.gameObject == focus.gameObject);
            if (index >= 0) ShowStudyDetail(index);
        }

        void ShowStudyDetail(int index)
        {
            var growth = LocalGrowth;
            if (index == studyDetailShown || index < 0 || index >= studyNodes.Count || !studyDetailName || growth == null) return;
            studyDetailShown = index;
            var (_, hero, route, stage) = studyNodes[index];
            string id = PracticeSkillBook.GuideId(hero, route, stage);
            int rank = growth.Level(route, stage);
            bool open = SkillLoadout.Playable(hero, route, stage), maxed = rank >= RunSkillGrowth.MaxLevel;
            string level = !open ? "未开放" : rank == 0 ? "未习得 → Lv.1" : maxed ? $"Lv.{rank} · 已满级" : $"Lv.{rank} → Lv.{rank + 1}";
            studyDetailName.text = StudyMoveName(hero, route, stage) + "　" + level;
            string where = stage == 0 ? "用 " + PlayerController.TriggerLabel(route) + " 放" : "学会后放在 1–3 键";
            studyDetailRoute.text = $"{RhinoSpecialization.Branches[route / 2]}{(route % 2 == 0 ? " I" : " II")} · " +
                $"{PracticeSkillBook.BranchName(hero, route)} · {RhinoSpecialization.Stages[stage]} · {where}";
            string detail = GrowthSkillDetail(hero, route, stage, id);
            string effect = open ? RunSkillTuning.Describe(id, maxed ? rank : rank + 1, compare: !maxed) : "";
            studyDetailBody.text = string.IsNullOrEmpty(effect) ? detail : detail + "　" + effect;
            string block = growth.StudyBlock(hero, route, stage);
            studyDetailCost.text = !open ? "这一枝的中级和终极以后开放" : maxed ? "已满级" :
                "需要 " + CostText(growth.NextRecipe(route, stage), growth, paper: true) + "　" + (block ?? "可以研习");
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
