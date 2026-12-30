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
        internal static LevelDirector Level { get; private set; }
        Font font;
        Image portrait, hpFill;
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
        GameObject bossRoot; Image bossHp, bossPoise; Text bossHpText;
        RectTransform bossSecond; Image bossSecondHp;   // 猿骑士's horse
        bool bossWasDown; float bossBrokeAt = float.NegativeInfinity;
        const float BossBarW = 720, BossRail = 32;   // the channel, and the frame's end stones past it
        string notice; float noticeLeft;
        const float SlotW = 64, SlotH = 64, SlotGap = 4;
        Image kitPanel, kitFill; Text kitText;
        RunState shownRun; bool runDirty = true;
        int shownChar = -1;
        float bannerLeft;
        static readonly Color Panel = new Color32(18, 19, 17, 228), Empty = new Color32(52, 53, 47, 255),
            Hp = RuneArt.Pine, HpLow = RuneArt.Ochre, Ink = new Color32(238, 230, 208, 255);

        public void Init(LevelDirector l, GameAssets a)
        {
            level = Level = l; assets = a;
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

        void OnNotice(string msg)
        {
            if (PlayerController.ReadDeny(msg, out int slot, out bool interrupted)) { DenySlot(slot, interrupted); return; }
            if (PlayerController.ReadSignal(msg, out char kind, out int value)) { HudSignal(kind, value); return; }
            notice = msg; noticeLeft = 1.6f;
        }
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

        /// Boss bar under the action bar: the beast stone, health, and the thin poise meter under it in the same channel (empty =
        /// knocked down). No words (the lead, 12-19): the name is only in the field guide; 狂暴 is the bar turning bright red and
        /// pulsing, 破防 the bar flashing white (the boss's own break sound plays with it); move names are gone.
        void BuildBossBar()
        {
            const float high = 74, beast = 84, rim = high * .285f, left = beast - 14;   // the channel between the rails, and where the frame starts under the beast
            bossRoot = new GameObject("BossBar", typeof(RectTransform));
            bossRoot.transform.SetParent(transform, false);
            float width = left + BossBarW + 2 * BossRail;
            Place((RectTransform)bossRoot.transform, new Vector2((1920 - width) / 2, -136), new Vector2(width, beast));
            float top = -(beast - high) / 2 - rim, x = left + BossRail;
            Image Run(string name, float y, float tall, Color color)
            {
                var run = Box(name, bossRoot.transform, new Vector2(x, y), new Vector2(BossBarW, tall), color);
                if (GameSprites.Get("selui-bar-mineral") is { } mineral)
                {
                    run.sprite = mineral; run.type = Image.Type.Tiled;
                    run.pixelsPerUnitMultiplier = mineral.rect.height / tall;
                }
                return run;
            }
            float channel = high - 2 * rim + 4;
            Box("HpBg", bossRoot.transform, new Vector2(x - 6, top + 2), new Vector2(BossBarW + 12, channel), new Color32(16, 14, 12, 255));
            bossHp = Run("Hp", top + 2, channel - 9, BossCalm);
            bossPoise = Run("Poise", top + 2 - channel + 7, 7, RuneArt.Amber);
            RuneArt.Dress(Box("HpFrame", bossRoot.transform, new Vector2(left, -(beast - high) / 2), new Vector2(BossBarW + 2 * BossRail, high), Color.clear), "selui-great", high);
            RuneArt.Dress(Box("Plate", bossRoot.transform, Vector2.zero, new Vector2(beast, beast), Panel), "selui-beast", beast);
            // the second bar hangs under the frame, shorter and in bone, the horse's head before it
            const float secondW = BossBarW * .56f, secondH = 16;
            var second = Box("Second", bossRoot.transform, new Vector2(x + 52, -(beast + high) / 2 + 2), new Vector2(secondW + 10, secondH + 10), new Color32(16, 14, 12, 255));
            bossSecond = second.rectTransform; secondFull = secondW;
            bossSecondHp = Box("SecondHp", bossSecond, new Vector2(5, -5), new Vector2(secondW, secondH), new Color32(196, 176, 132, 255));
            if (GameSprites.Get("selui-bar-mineral") is { } bone) { bossSecondHp.sprite = bone; bossSecondHp.type = Image.Type.Tiled; bossSecondHp.pixelsPerUnitMultiplier = bone.rect.height / secondH; }
            Box("SecondPlate", bossSecond, new Vector2(-62, 6), new Vector2(64, 44), new Color32(16, 14, 12, 255));
            var head = Box("SecondHead", bossSecond, new Vector2(-62, 9), new Vector2(62, 46), Color.white);
            if (FxClip.Get("ape-horse-head") is { } horse) { head.sprite = horse.frames[0]; head.preserveAspect = true; } else head.enabled = false;
            bossSecond.gameObject.SetActive(false);
            bossHpText = Vital.Bold(this, "HpText", bossRoot.transform, new Vector2(x, top + 3), new Vector2(BossBarW, channel - 9), 22, TextAnchor.MiddleCenter);
            bossRoot.SetActive(false);
        }

        void UpdateBossBar()
        {
            var b = Enemy.Boss;
            if (b) ShowBoss(b.Name, b.hp, b.maxHp, Enemy.BossBaseline ? 0f : b.Poise / (float)Mathf.Max(1, b.poiseMax), b.Hasted, b.State == EnemyState.Down, b.CurrentMoveName);
            else if (LanWorld.ReplicaBoss(out string name, out int hp, out int maxHp, out float poise, out bool enraged, out bool down, out string move))
                ShowBoss(name, hp, maxHp, poise, enraged, down, move);   // a co-op guest draws the host's boss the same way
            else if (bossRoot.activeSelf) bossRoot.SetActive(false);
            ShowSecond(b ? b.SecondBar : LanWorld.ReplicaSecondBar());
            ThinOverHead();
        }
        float secondFull;
        void ShowSecond(float share)
        {
            if (bossSecond.gameObject.activeSelf != share > 0f) bossSecond.gameObject.SetActive(share > 0f);
            if (share > 0f) bossSecondHp.rectTransform.sizeDelta = new Vector2(secondFull * share, bossSecondHp.rectTransform.sizeDelta.y);
        }

        CanvasGroup bossFade;
        /// A boss as tall as the bar is high up has its head behind it: the bar turns thin (35%) until the head is out again.
        void ThinOverHead()
        {
            if (!bossRoot.activeSelf) return;
            if (!bossFade) bossFade = bossRoot.AddComponent<CanvasGroup>();
            bool over = false; var eye = Camera.main;
            if (eye)
            {
                var corners = new Vector3[4]; ((RectTransform)bossRoot.transform).GetWorldCorners(corners);
                var canvas = bossRoot.GetComponentInParent<Canvas>().rootCanvas; var by = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                Vector2 a = eye.ScreenToWorldPoint(RectTransformUtility.WorldToScreenPoint(by, corners[0])), b = eye.ScreenToWorldPoint(RectTransformUtility.WorldToScreenPoint(by, corners[2]));
                if (bossSecond.gameObject.activeSelf) { bossSecond.GetWorldCorners(corners); a.y = Mathf.Min(a.y, eye.ScreenToWorldPoint(RectTransformUtility.WorldToScreenPoint(by, corners[0])).y); }
                float more = bossFade.alpha < .9f ? .25f : 0f;   // out by a little before it comes back: no flicker at the edge
                var bar = Rect.MinMaxRect(a.x - more, a.y - more, b.x + more, b.y + more);
                over = Enemy.Boss ? Enemy.Boss.HeadBehind(bar) : LanWorld.ReplicaBossHead(out var head) && head.Overlaps(bar);
            }
            bossFade.alpha = Mathf.MoveTowards(bossFade.alpha, over ? .35f : 1f, Time.unscaledDeltaTime * 4f);
        }

        void ShowBoss(string name, int hp, int maxHp, float poise, bool enraged, bool down, string move)
        {
            if (!bossRoot.activeSelf) bossRoot.SetActive(true);
            bossHp.rectTransform.sizeDelta = new Vector2(BossBarW * Mathf.Clamp01(hp / (float)Mathf.Max(1, maxHp)), bossHp.rectTransform.sizeDelta.y);
            if (down && !bossWasDown) bossBrokeAt = Time.unscaledTime;
            bossWasDown = down;
            Color bar = enraged ? Color.Lerp(BossEnraged, BossEnragedHot, .5f + .5f * Mathf.Sin(Time.unscaledTime * 7f)) : BossCalm;
            float broke = Time.unscaledTime - bossBrokeAt;
            if (broke < BossBreakFlash) bar = Color.Lerp(bar, Color.white, Mathf.PingPong(broke * 4f / BossBreakFlash, 1f));
            bossHp.color = bar;
            bossPoise.rectTransform.sizeDelta = new Vector2(BossBarW * Mathf.Clamp01(poise), bossPoise.rectTransform.sizeDelta.y);
            bossHpText.text = $"{Mathf.Max(0, hp)} / {maxHp}";
        }

        static readonly Color BossCalm = new Color32(150, 62, 52, 255), BossEnraged = new Color32(222, 30, 26, 255),
            BossEnragedHot = new Color32(255, 84, 60, 255);
        const float BossBreakFlash = .5f;   // two white flashes as the guard breaks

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
            bool pad = PadInHand.Now;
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

        public void Banner(string text, float seconds, bool shared = true)
        {
            banner.text = text; bannerLeft = seconds;
            if (shared) LanWorld.ShareBanner(text, seconds);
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
            // the diamond alone says 被动 (no word, the lead 12-18)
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
            // 主创 12-21 「都去掉」: no status line in play, for any hero (CharacterKit.Title is left for dev tools)
            if (kitPanel.gameObject.activeSelf) kitPanel.gameObject.SetActive(false);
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
            hpText.text = $"{player.Hp}/{player.maxHp}";
            waveText.text = level.RoomLabel + (level.Completed ? "关卡完成" : level.Cleared ? ClearedExitHint
                : $"第 {Mathf.Max(1, level.Wave)}/{level.TotalWaves} 波 · 剩余 {level.EnemiesAlive}");
        }

        void Update()
        {
            TickCheats();
            banner.enabled = !LanMenu.BlocksInput;
            if (!LanMenu.SoloPaused && bannerLeft > 0 && (bannerLeft -= Time.unscaledDeltaTime) <= 0) banner.text = "";
            if (LanSession.Active)
            {
                UpdateLan();
                UpdateBossBar();
                return;
            }
            if (!player) return;
            if (practiceBar)
            {
                ShowHero(player.Def, player.Hp, player.maxHp, player.ShieldHp, 0f, QuickCheats.LocalLocked, player.SuitHealth);
                bool nearExit = Camp.Here ? CampPad.SoloAboard : player.X >= LevelDirector.ExitX - 4f;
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
                float health = Mathf.Clamp01(player.Hp / (float)Mathf.Max(1, player.maxHp));
                hpFill.color = HealthColor(health, QuickCheats.LocalLocked);
                UpdateCharacterPanel(health);
                UpdateActionBar();
            }
            UpdateBossBar();
        }
    }
}
