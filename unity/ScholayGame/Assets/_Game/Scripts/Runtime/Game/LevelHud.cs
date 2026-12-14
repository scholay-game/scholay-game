using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// Level HUD. The solo campaign, the camp trial and co-op use the one skill row (keys 1-9, LevelHud.PracticeBar)
    /// with a slim health bar; the legacy test room keeps the portrait panel and the paged action bar (keys 1-0).
    /// Also: wave / enemies left, a centre banner, the boss bar and the controls hint.
    public partial class LevelHud : MonoBehaviour
    {
        LevelDirector level; GameAssets assets; PlayerController player;
        Font font;
        Image portrait, hpFill, humanHpFill;
        Text nameText, hpText, waveText, banner, runText;
        // action bar
        readonly List<Image> tabBg = new List<Image>();
        readonly List<Image> slotBg = new List<Image>(), slotIcon = new List<Image>(), slotCd = new List<Image>();
        readonly List<Text> slotName = new List<Text>(), slotCount = new List<Text>(), slotCdText = new List<Text>();
        readonly List<Text> slotKey = new List<Text>();
        readonly List<GameObject> slotPassive = new List<GameObject>();
        Image wavePanel, infoPanel;
        CanvasGroup practiceExitTip;
        float exitTipUntil;
        bool nearPracticeExit;
        float actionBarWidth;
        bool buckLayout;
        Text infoText;
        // boss bar
        GameObject bossRoot; Image bossHp, bossPoise; Text bossName, bossHpText;
        const float BossBarW = 660;
        string notice; float noticeLeft;
        const float SlotW = 64, SlotH = 64, SlotGap = 4;
        Image kitPanel, kitFill; Text kitText;
        RunState shownRun; bool runDirty = true;
        int shownChar = -1;
        float bannerLeft;
        static readonly Color Panel = new Color32(18, 19, 17, 228), Empty = new Color32(52, 53, 47, 255),
            Hp = new Color32(56, 168, 78, 255), HpLow = new Color32(206, 52, 46, 255), Ink = new Color32(238, 230, 208, 255);

        public void Init(LevelDirector l, GameAssets a)
        {
            level = l; assets = a;
            font = UiSkin.Font;
            bool practice = LanMenu.CampPractice != null && !LanSession.Active;
            // the one-row skill bar (keys 1-9) covers the solo campaign, the camp trial and co-op (host and guests alike)
            bool campBar = practice || level.SoloCampaign || LanSession.Active || DeveloperSkillAccess.Enabled;
            if (campBar)
            {
                BuildHeroPanel();
                BuildPracticeBar();
                if (LanSession.Active) BuildTeamPanel();
            }
            else
            {
                BuildCharacterPanel();
                BuildActionBar();
            }
            BuildBossBar();
            float waveW = level.CampaignMode ? 640 : 330;
            var wavePos = new Vector2(1920 - 32 - waveW, campBar ? -963 : -28);
            wavePanel = UiSkin.Apply(Box("WavePanel", transform, wavePos, new Vector2(waveW, 56), Panel), UiSkin.Look.Panel);
            waveText = Label("Wave", wavePanel.transform, Vector2.zero, new Vector2(waveW, 56), 26, TextAnchor.MiddleCenter);
            if (campBar)
            {
                // Keep the longer co-op and fork exit prompts inside the right-hand status frame.
                Place(waveText.rectTransform, new Vector2(14, -6), new Vector2(waveW - 28, 44));
                waveText.horizontalOverflow = HorizontalWrapMode.Wrap;
                waveText.verticalOverflow = VerticalWrapMode.Truncate;
                waveText.resizeTextForBestFit = true;
                waveText.resizeTextMinSize = 17;
                waveText.resizeTextMaxSize = 26;
                practiceExitTip = wavePanel.gameObject.AddComponent<CanvasGroup>();
                practiceExitTip.blocksRaycasts = false;
                practiceExitTip.interactable = false;
                waveText.text = practice ? "营地试炼 · 右侧出口返回大厅" : "无主之地 · 右侧出口继续探险";
                exitTipUntil = Time.unscaledTime + 3f;
            }

            // Keep the announcement between the side panels, even for a long two-line instruction.
            banner = Label("Banner", transform, new Vector2(425, -235), new Vector2(1070, 190), 92, TextAnchor.MiddleCenter);
            banner.horizontalOverflow = HorizontalWrapMode.Wrap;
            banner.verticalOverflow = VerticalWrapMode.Truncate;
            banner.resizeTextForBestFit = true;
            banner.resizeTextMinSize = 28;
            banner.resizeTextMaxSize = 92;
            banner.fontStyle = FontStyle.Bold; banner.color = new Color32(255, 236, 184, 255);
            var o = banner.gameObject.AddComponent<Outline>();
            o.effectColor = new Color32(58, 30, 12, 255); o.effectDistance = new Vector2(3, -3);
            UiSkin.Soft(banner, 7f, .45f);
            banner.text = "";

            var hintBg = Box("HintBg", transform, new Vector2(0, -1080 + 52), new Vector2(1920, 52), new Color32(9, 22, 19, 185));
            var hintRule = Box("HintRule", transform, new Vector2(0, -1080 + 52), new Vector2(1920, 2), new Color32(222, 186, 112, 120));
            var hint = controlHint = Label("Hint", transform, new Vector2(32, -1080 + 50), new Vector2(1860, 48), 21, TextAnchor.MiddleLeft);
            hint.color = UiSkin.InkDim;
            hint.text = "WASD 移动   点 J 普攻 / 按住 J 蓄力增程，松开发射   K 近战   L 后跳，可接一次攻击   方向+L 闪避   空格 跳   U 技能 I 消耗品 O 装备   1-0 选择";
            if (practiceBar) hint.text = "WASD 移动    J 远攻    K 近战    L 后跳／方向＋L 翻滚    空格 跳跃    学会的招式和按法看技能板    P 技能配置";
            if (campBar)
            {   // the lead, 2026-12-11: no controls row, no room / wave panel at the bottom right on the play HUD. Both are
                // still built and kept up to date underneath (checks read them); only drawing stops.
                hintBg.enabled = hintRule.enabled = hint.enabled = false;
                foreach (var g in wavePanel.GetComponentsInChildren<Graphic>(true)) g.enabled = false;
            }
            level.PracticeHeroChanged += SetPlayer;
            SetPlayer(level.Player);
            if (LanWorld.PendingBanner(out string pending, out float left)) Banner(pending, left);
        }

        void BuildCharacterPanel()
        {
            var panel = UiSkin.Apply(Box("Panel", transform, new Vector2(32, -28), new Vector2(520, 150), Panel), UiSkin.Look.Panel);
            UiSkin.Apply(Box("PortraitBg", panel.transform, new Vector2(12, -12), new Vector2(126, 126), new Color32(118, 150, 124, 255)), UiSkin.Look.Slot, .8f);
            portrait = Box("Portrait", panel.transform, new Vector2(15, -15), new Vector2(120, 120), Color.white);
            portrait.preserveAspect = true;
            nameText = Label("Name", panel.transform, new Vector2(152, -10), new Vector2(360, 36), 28, TextAnchor.UpperLeft);
            nameText.fontStyle = FontStyle.Bold;
            UiSkin.Apply(Box("HpBg", panel.transform, new Vector2(150, -50), new Vector2(354, 30), UiSkin.TrackFill), UiSkin.Look.Track);
            hpFill = UiSkin.Apply(Box("HpFill", panel.transform, new Vector2(152, -52), new Vector2(350, 26), Hp), UiSkin.Look.Meter);
            humanHpFill = Box("PreservedHumanHp", panel.transform, new Vector2(152, -80), new Vector2(350, 4), Hp);
            humanHpFill.gameObject.SetActive(false);
            hpText = Label("HpText", panel.transform, new Vector2(152, -50), new Vector2(350, 28), 20, TextAnchor.MiddleCenter);

            // run row: 经费 / 器械 / 试剂
            var runPanel = UiSkin.Apply(Box("RunPanel", transform, new Vector2(32, -190), new Vector2(600, 44), Panel), UiSkin.Look.Panel, .7f);
            runText = Label("Run", runPanel.transform, new Vector2(14, 0), new Vector2(580, 44), 22, TextAnchor.MiddleLeft);
            // kit row: the current character's signature mechanic (rage / chamber / owls / loaded rounds)
            kitPanel = UiSkin.Apply(Box("KitPanel", transform, new Vector2(32, -242), new Vector2(600, 40), Panel), UiSkin.Look.Panel, .7f);
            kitFill = UiSkin.Apply(Box("KitFill", kitPanel.transform, new Vector2(4, -32), new Vector2(0, 5), Color.white), UiSkin.Look.Meter, .3f);
            kitText = Label("Kit", kitPanel.transform, new Vector2(14, -2), new Vector2(580, 34), 21, TextAnchor.MiddleLeft);
        }

        void SetPlayer(PlayerController next)
        {
            if (player) player.Notice -= OnNotice;
            player = next;
            // in co-op the notices come with the seat's HUD row (LanWorld.LocalSeatHud), the same way for host and guests
            if (player && !LanSession.Active) player.Notice += OnNotice;
            ResetPracticePointer();
            notice = "";
            noticeLeft = 0f;
        }

        void OnDestroy()
        {
            if (level) level.PracticeHeroChanged -= SetPlayer;
            if (player) player.Notice -= OnNotice;
            if (shownRun != null) shownRun.Changed -= MarkRunDirty;
        }

        void OnNotice(string msg) { notice = msg; noticeLeft = 1.6f; }
        internal void LocalNotice(string msg) => OnNotice(msg);

        static readonly string[] PageNames = { "U\n技能", "I\n消耗品", "O\n装备" };

        void BuildActionBar()
        {
            // one row along the top, between the character panel (left) and the wave counter (right):
            // three page tabs, then the ten slots; the description / notice line sits just under it
            const float TabW = 72, Gap = 4;
            float slotsW = 10 * SlotW + 9 * SlotGap, total = 3 * TabW + 2 * Gap + 10 + slotsW;
            float x0 = 552 + (1558 - 552 - total) / 2, top = -28;
            for (int i = 0; i < 3; i++)
            {
                var t = UiSkin.Apply(Box("Tab" + i, transform, new Vector2(x0 + i * (TabW + Gap), top), new Vector2(TabW, SlotH), Panel), UiSkin.Look.Tab, .8f);
                var l = Label("TabText", t.transform, Vector2.zero, new Vector2(TabW, SlotH), 18, TextAnchor.MiddleCenter);
                l.text = PageNames[i];
                tabBg.Add(t);
            }
            float sx = x0 + 3 * TabW + 2 * Gap + 10;
            actionBarWidth = total;
            infoPanel = UiSkin.Apply(Box("InfoBg", transform, new Vector2(x0, top - SlotH - 6), new Vector2(total, 32), new Color32(12, 12, 10, 200)), UiSkin.Look.Strip, .6f);
            infoText = Label("Info", infoPanel.transform, new Vector2(12, 0), new Vector2(total - 24, 32), 18, TextAnchor.MiddleLeft);
            for (int i = 0; i < 10; i++)
            {
                var bg = UiSkin.Apply(Box("ActionSlot" + i, transform, new Vector2(sx + i * (SlotW + SlotGap), top), new Vector2(SlotW, SlotH), Panel), UiSkin.Look.Slot, .7f);
                slotPassive.Add(BuildPassiveMark(bg.transform, SlotW, true));
                var icon = Box("Icon", bg.transform, new Vector2(12, -3), new Vector2(SlotW - 24, SlotH - 22), new Color(0, 0, 0, 0));
                icon.preserveAspect = true;
                var name = Label("Name", bg.transform, new Vector2(1, -SlotH + 18), new Vector2(SlotW - 2, 17), 12, TextAnchor.MiddleCenter);
                var nameOutline = name.gameObject.AddComponent<Outline>();
                nameOutline.effectColor = new Color32(12, 30, 24, 255); nameOutline.effectDistance = new Vector2(1.5f, -1.5f);
                var cd = UiSkin.Apply(Box("Cooldown", bg.transform, new Vector2(0, 0), new Vector2(SlotW, 0), new Color(0, 0, 0, 0.55f)), UiSkin.Look.Strip, .7f);
                var cdText = Label("CdText", bg.transform, Vector2.zero, new Vector2(SlotW, SlotH), 22, TextAnchor.MiddleCenter);
                cdText.fontStyle = FontStyle.Bold;
                UiSkin.Apply(Box("KeyChip", bg.transform, new Vector2(2, -2), new Vector2(17, 17), new Color32(8, 20, 17, 200)), UiSkin.Look.Chip, .5f).raycastTarget = false;
                var key = Label("Key", bg.transform, new Vector2(2, -2), new Vector2(17, 17), 13, TextAnchor.MiddleCenter);
                key.text = ((i + 1) % 10).ToString(); key.color = new Color32(160, 190, 170, 255);
                slotKey.Add(key);
                var cnt = Label("Count", bg.transform, new Vector2(SlotW - 34, -SlotH + 22), new Vector2(31, 20), 16, TextAnchor.LowerRight);
                slotBg.Add(bg); slotIcon.Add(icon); slotName.Add(name); slotCd.Add(cd); slotCdText.Add(cdText); slotCount.Add(cnt);
            }
        }

        /// Boss bar under the action bar: crown plate with the name, health, and the thin poise meter (empty = knocked down).
        void BuildBossBar()
        {
            bossRoot = new GameObject("BossBar", typeof(RectTransform));
            bossRoot.transform.SetParent(transform, false);
            Place((RectTransform)bossRoot.transform, new Vector2(600, -136), new Vector2(910, 84));
            var plate = Box("Plate", bossRoot.transform, new Vector2(0, 0), new Vector2(214, 84), Color.white);
            plate.sprite = GameSprites.Get("ui-plate-boss");
            if (!plate.sprite) plate.color = Panel;
            bossName = Label("Name", plate.transform, new Vector2(86, -22), new Vector2(118, 40), 21, TextAnchor.MiddleLeft);
            bossName.fontStyle = FontStyle.Bold;
            UiSkin.Apply(Box("HpBg", bossRoot.transform, new Vector2(226, -18), new Vector2(BossBarW + 8, 38), UiSkin.TrackFill), UiSkin.Look.Track);
            bossHp = UiSkin.Apply(Box("Hp", bossRoot.transform, new Vector2(230, -22), new Vector2(BossBarW, 30), new Color32(176, 52, 46, 255)), UiSkin.Look.Meter);
            if (UiSkin.FrameSprite("uikit-bar") is { } barFrame)  // the drawn frame sits over the meter, so the meter reads as filling it
            {
                var frame = Box("HpFrame", bossRoot.transform, new Vector2(222, -14), new Vector2(BossBarW + 16, 46), Color.white);
                frame.sprite = barFrame; frame.type = Image.Type.Sliced; frame.pixelsPerUnitMultiplier = 1.4f; frame.raycastTarget = false;
            }
            bossHpText = Label("HpText", bossRoot.transform, new Vector2(230, -22), new Vector2(BossBarW, 30), 20, TextAnchor.MiddleCenter);
            UiSkin.Apply(Box("PoiseBg", bossRoot.transform, new Vector2(226, -58), new Vector2(BossBarW + 8, 14), UiSkin.TrackFill), UiSkin.Look.Track, .45f);
            bossPoise = UiSkin.Apply(Box("Poise", bossRoot.transform, new Vector2(230, -61), new Vector2(BossBarW, 8), new Color32(206, 168, 84, 255)), UiSkin.Look.Meter, .3f);
            bossRoot.SetActive(false);
        }

        void UpdateBossBar()
        {
            var b = Enemy.Boss;
            if (b) ShowBoss(b.Name, b.hp, b.maxHp, b.Poise / (float)Mathf.Max(1, b.poiseMax), b.Enraged, b.State == EnemyState.Down, b.CurrentMoveName);
            else if (LanWorld.ReplicaBoss(out string name, out int hp, out int maxHp, out float poise, out bool enraged, out bool down, out string move))
                ShowBoss(name, hp, maxHp, poise, enraged, down, move);   // a co-op guest draws the host's boss the same way
            else if (bossRoot.activeSelf) bossRoot.SetActive(false);
        }

        void ShowBoss(string name, int hp, int maxHp, float poise, bool enraged, bool down, string move)
        {
            if (!bossRoot.activeSelf) bossRoot.SetActive(true);
            bossHp.rectTransform.sizeDelta = new Vector2(BossBarW * Mathf.Clamp01(hp / (float)Mathf.Max(1, maxHp)), 30);
            bossHp.color = enraged ? new Color32(214, 98, 44, 255) : new Color32(176, 52, 46, 255);
            bossPoise.rectTransform.sizeDelta = new Vector2(BossBarW * Mathf.Clamp01(poise), 8);
            bossName.text = name;
            bossHpText.text = $"{Mathf.Max(0, hp)} / {maxHp}" + (enraged ? "  狂暴" : "") + (down ? "  破防！" : "") + (!string.IsNullOrEmpty(move) ? "  · " + move : "");
        }

        static readonly Color TabOn = new Color32(214, 166, 46, 255), TabText = new Color32(20, 20, 17, 255), Clear = new Color(0, 0, 0, 0);

        static string BuckSlotName(Skill skill) => skill.id switch {
            "buck.origin-12" => "Origin-12", "buck.ts-12" => "TS-12",
            "buck.one-hand-flip" => "披挂腿", "buck.inch-punch" => "寸拳", _ => skill.name
        };

        void UpdateBuckLayout()
        {
            bool active = player.Kit is BuckKit buck && buck.Specialization >= 0;
            if (buckLayout == active) return;
            buckLayout = active;
            const float right = 1920f - 32f;
            float barLeft = infoPanel.rectTransform.anchoredPosition.x;
            float barEnd = barLeft + actionBarWidth;
            float waveWidth = active ? right - barEnd - 20f : level.CampaignMode ? 640f : 330f;
            float waveHeight = active ? SlotH : 56f;
            Place(wavePanel.rectTransform, new Vector2(right - waveWidth, -28), new Vector2(waveWidth, waveHeight));
            Place(waveText.rectTransform, new Vector2(active ? 8f : 0f, 0), new Vector2(waveWidth - (active ? 16f : 0f), waveHeight));
            waveText.fontSize = active ? 21 : 26;
            waveText.horizontalOverflow = active ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            waveText.verticalOverflow = active ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            waveText.resizeTextMinSize = 16;
            waveText.resizeTextMaxSize = 21;
            waveText.resizeTextForBestFit = active;

            float infoWidth = active ? right - barLeft : actionBarWidth;
            float infoHeight = active ? 36f : 32f;
            infoPanel.rectTransform.sizeDelta = new Vector2(infoWidth, infoHeight);
            infoText.rectTransform.sizeDelta = new Vector2(infoWidth - 24f, infoHeight);
            infoText.horizontalOverflow = active ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            infoText.verticalOverflow = active ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            infoText.resizeTextMinSize = 15;
            infoText.resizeTextMaxSize = 18;
            infoText.resizeTextForBestFit = active;
            for (int i = 0; i < slotName.Count; i++)
            {
                slotKey[i].fontSize = active ? 17 : 14;
                slotKey[i].color = active ? Ink : new Color32(160, 190, 170, 255);
            }
        }

        void UpdateActionBar()
        {
            UpdateBuckLayout();
            int page = player.Page;
            for (int i = 0; i < tabBg.Count; i++)
            {
                tabBg[i].color = i == page ? TabOn : Panel;
                tabBg[i].GetComponentInChildren<Text>().color = i == page ? TabText : Ink;
            }
            var run = RunState.Current;
            var skills = player.Skills;
            bool pad = Gamepad.current != null;
            string info = null;
            // slot names only show for the slot under the mouse; the icon says the rest
            int hovered = -1;
            if (Mouse.current != null)
            {
                var cam = GetComponentInParent<Canvas>()?.worldCamera;
                var mouse = Mouse.current.position.ReadValue();
                for (int i = 0; i < slotBg.Count; i++)
                    if (RectTransformUtility.RectangleContainsScreenPoint(slotBg[i].rectTransform, mouse, cam)) { hovered = i; break; }
            }
            for (int i = 0; i < 10; i++)
            {
                string name = "", count = "", cdText = "", art = null; float cd = 0f; Color icon = Clear; bool selected = false, dim = false;
                bool passive = false;
                Sprite skillIcon = null;
                int nameSize = 12;
                if (page == PlayerController.PageSkills)
                {
                    if (SkillLoadout.Unlearned(player, i) is string locked)
                    {   // an open-route stage still to learn: greyed out, as on the camp skill bar
                        skillIcon = SkillIconArt.Get(locked);
                        name = PracticeSkillBook.Name(locked);
                        cdText = "未习得";
                        dim = true;
                    }
                    else if (skills != null && i < skills.Count && skills[i] != null)
                    {
                        var sk = skills[i];
                        skillIcon = SkillIconArt.Get(SkillCastTimings.GuideId(player.Def.id, sk));
                        passive = sk.passive;
                        name = buckLayout ? BuckSlotName(sk) : sk.name;
                        if (buckLayout) nameSize = sk.id == "buck.origin-12" ? 13 : 15;
                        art = "skill-" + sk.id.Replace('.', '-'); icon = player.Kit != null ? (Color)Color.Lerp(player.Kit.GaugeColor, Panel, 0.55f) : Empty;
                        cd = sk.CooldownFraction;
                        cdText = Skill.CooldownText(sk.CooldownLeft);
                        dim = sk.blocked?.Invoke() != null;
                        selected = sk == player.LastSkill;
                        if (selected || (info == null && i == 0)) info = sk.Describe();
                    }
                }
                else if (page == PlayerController.PageConsumables)
                {
                    if (run != null)
                    {
                        var (d, n) = run.Reagents[i];
                        if (d != null)
                        {
                            name = d.name; art = "item-" + d.id; count = n.ToString(); icon = Color.Lerp(d.color, Panel, 0.35f);
                            selected = i == run.SelectedReagent && pad;
                            if (selected || info == null) info = $"{d.name}：{d.Describe()}";
                        }
                    }
                }
                else if (run != null && i < run.Treasures.Count)
                {
                    var t = run.Treasures[i];
                    name = t.name; art = "item-" + t.id; icon = Color.Lerp(t.color, Panel, 0.35f);
                    selected = i == player.SelectedEquipment;
                    if (selected) info = $"{t.name}：{t.Describe()}";
                }
                slotName[i].text = name;
                slotName[i].enabled = i == hovered;
                slotPassive[i].SetActive(passive);
                slotName[i].fontSize = nameSize;
                slotName[i].color = dim ? new Color32(150, 170, 160, 255) : Ink;
                slotCount[i].text = count;
                var sp = skillIcon ?? GameSprites.Get(art);
                slotIcon[i].sprite = sp;
                slotIcon[i].color = sp ? (dim ? new Color(1f, 1f, 1f, 0.45f) : Color.white) : icon;
                slotCd[i].rectTransform.sizeDelta = new Vector2(SlotW, SlotH * cd);
                slotCdText[i].text = cdText;
                bool padHere = pad && i == player.padSlot;
                slotBg[i].color = selected ? new Color32(24, 92, 46, 235) : padHere ? new Color32(30, 66, 40, 235) : Panel;
            }
            if (info == null)
                info = page == PlayerController.PageSkills ? "这个角色还没有技能"
                     : page == PlayerController.PageConsumables ? "还没有消耗品（打怪、开箱子获得）"
                     : run != null && run.Treasures.Count > 0 ? "按 1-0 查看装备说明" : "还没有装备";
            if (noticeLeft > 0 && (noticeLeft -= Time.unscaledDeltaTime) > 0) { infoText.text = notice; infoText.color = new Color32(255, 214, 150, 255); }
            else
            {
                infoText.text = info; infoText.color = Ink;
            }
        }

        public void Banner(string text, float seconds)
        {
            banner.text = text; bannerLeft = seconds;
            LanWorld.ShareBanner(text, seconds);
        }

        GameObject BuildPassiveMark(Transform parent, float width, bool small)
        {
            var group = new GameObject("被动标记", typeof(RectTransform));
            group.transform.SetParent(parent, false);
            Place((RectTransform)group.transform, Vector2.zero, new Vector2(width, small ? SlotH : PracticeSlotH));
            float edge = small ? 29f : 35f;
            var diamond = Box("菱形底框", group.transform, Vector2.zero, new Vector2(edge, edge), new Color32(179, 161, 100, 255));
            var frame = diamond.rectTransform;
            frame.pivot = new Vector2(.5f, .5f);
            frame.anchoredPosition = new Vector2(width * .5f, small ? -23f : -34f);
            frame.localEulerAngles = new Vector3(0f, 0f, 45f);
            var inset = Box("底色", frame, new Vector2(2f,-2f), new Vector2(edge-4f,edge-4f), new Color32(67, 67, 55, 255));
            diamond.raycastTarget = inset.raycastTarget = false;
            float tagWidth = small ? 26f : 35f;
            var tag = PracticeText("被动", group.transform, new Vector2(width-tagWidth-3f, -1f),
                new Vector2(tagWidth, small ? 17f : 27f), small ? 11 : 15, TextAnchor.MiddleRight);
            tag.text = "被动";
            tag.color = new Color32(242, 220, 153, 255);
            group.SetActive(false);
            return group;
        }

        Image Box(string name, Transform parent, Vector2 topLeft, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            Place((RectTransform)go.transform, topLeft, size);
            return img;
        }

        Text Label(string name, Transform parent, Vector2 topLeft, Vector2 size, int fontSize, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = font; t.fontSize = fontSize; t.color = Ink; t.alignment = anchor; t.raycastTarget = false;
            UiSkin.Soft(t, fontSize >= 24 ? 2f : 1.3f, .6f);
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            Place((RectTransform)go.transform, topLeft, size);
            return t;
        }

        static void Place(RectTransform rt, Vector2 topLeft, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = topLeft;
            rt.sizeDelta = size;
        }

        void UpdateRunRow()
        {
            var run = RunState.Current;
            if (run != shownRun)
            {
                if (shownRun != null) shownRun.Changed -= MarkRunDirty;
                shownRun = run;
                if (run != null) run.Changed += MarkRunDirty;
                runDirty = true;
            }
            if (!runDirty || run == null) return;
            runDirty = false;
            var parts = new List<string> { $"经费 {run.Currency}" };
            if (run.LastLost > 0) parts.Add($"上次回营清零 {run.LastLost}");
            if (run.Treasures.Count > 0)
            {
                var names = new List<string>();
                foreach (var t in run.Treasures) names.Add(t.name);
                parts.Add("器械 " + string.Join("·", names));
            }
            runText.text = string.Join("    ", parts);
        }

        void MarkRunDirty() { runDirty = true; }

        void UpdateKitRow()
        {
            var kit = player.Kit;
            string title = kit?.Title;
            kitPanel.gameObject.SetActive(!string.IsNullOrEmpty(title));
            if (string.IsNullOrEmpty(title)) return;
            kitText.text = title;
            float f = kit.GaugeFraction;
            kitFill.rectTransform.sizeDelta = new Vector2(f >= 0 ? 592 * Mathf.Clamp01(f) : 0, 5);
            kitFill.color = kit.GaugeColor;
        }


        string ClearedExitHint => level.CampaignMode && CampaignState.Current.FirstChapterPracticeRoom
            ? "已清场 · 从右上方出口前进" : "已清场 · 去右侧出口";

        void UpdateCharacterPanel(float health)
        {
            if (shownChar != player.CharIndex)
            {
                shownChar = player.CharIndex;
                var def = player.Def;
                portrait.sprite = assets.Portrait(def.id);
                portrait.enabled = portrait.sprite;
                nameText.text = $"{def.displayName} · {def.weaponName}";
            }
            UpdateRunRow();
            UpdateKitRow();
            hpFill.rectTransform.sizeDelta = new Vector2(350 * health, 26);
            int humanHp = player.PreservedHumanHp;
            humanHpFill.gameObject.SetActive(humanHp > 0);
            if (humanHp > 0)
                humanHpFill.rectTransform.sizeDelta = new Vector2(350f * humanHp / player.maxHp, 4);
            hpText.text = PlayerController.HealthText(player.Hp, player.maxHp, humanHp);
            waveText.text = level.RoomLabel + (level.Completed ? "关卡完成" : level.Cleared ? ClearedExitHint
                : $"第 {Mathf.Max(1, level.Wave)}/{level.TotalWaves} 波 · 剩余 {level.EnemiesAlive}");
        }

        void Update()
        {
            banner.enabled = !LanMenu.BlocksInput;
            if (!LanMenu.SoloPaused && bannerLeft > 0 && (bannerLeft -= Time.unscaledDeltaTime) <= 0) banner.text = "";
            if (LanSession.Active)
            {
                UpdateLan();
                UpdateBossBar();
                return;
            }
            if (!player) return;
            float health = Mathf.Clamp01(player.Hp / (float)Mathf.Max(1, player.maxHp));
            hpFill.color = health < .3f ? HpLow : player.PreservedHumanHp > 0 ? BuckKit.Vajra.aura : Hp;
            if (practiceBar)
            {
                ShowHero(player.Def, player.Hp, player.maxHp);
                bool nearExit = player.X >= LevelDirector.ExitX - 4f;
                if (nearExit && !nearPracticeExit) exitTipUntil = Time.unscaledTime + 3f;
                nearPracticeExit = nearExit;
                if (!level.SoloCampaignCamp && LanMenu.CampPractice == null)
                {
                    waveText.text = level.RoomLabel + (level.Completed ? "关卡完成" : level.Cleared ? ClearedExitHint :
                        $"第 {Mathf.Max(1, level.Wave)}/{level.TotalWaves} 波 · 剩余 {level.EnemiesAlive}");
                    practiceExitTip.alpha=1f;
                }
                else practiceExitTip.alpha = Mathf.Clamp01((exitTipUntil - Time.unscaledTime) / .45f);
                UpdatePracticeBar();
                UpdateStudyWidget();
            }
            else
            {
                UpdateCharacterPanel(health);
                UpdateActionBar();
            }
            UpdateBossBar();
        }
    }
}
