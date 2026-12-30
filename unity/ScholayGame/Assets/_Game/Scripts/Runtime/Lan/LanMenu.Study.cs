using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // 研习 (P / the pad's Select, B / D-pad up, the pause menu, or the button on the skill bar): spend 文献 / 数据 / 样本 on
    // the skill tree (six route cores, the main branch's middle A, B and ultimate), see the discipline bonuses, and drop
    // resources for a teammate. Open at any time, fights included (主创 2026-12-25: 在战斗过程中还是别禁用了); a new wave does
    // not close it, a hero that goes down or a story page does.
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
        bool pauseStudyReady;    // the pause menu's 研习 button as drawn: LAN plays on under the menu, so going down or getting up changes it

        /// 研习 would open now: a run with a backpack, the hero up, no story page, the room not being left.
        bool StudyReady => growthLevel && LocalGrowth != null && LocalAlive && !growthLevel.Completed && growthLevel.StudyOpen;

        RunSkillGrowth LocalGrowth => LanSession.InGame
            ? (LanWorld.DeveloperStudyRoom ? null : LanProgress.LocalGrowth)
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
            if (!growthLevel.StudyOpen) { GameAudio.Play(GameAudio.Cue.Denied); LevelHud.ShakeStudyBook(); return; }   // no words (the lead 12-18)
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
                if (pad?.dpad.up.wasPressedThisFrame == true && !KeyBinds.Taken("<Gamepad>/dpad/up")) { OpenStudy(); return page != Page.Playing; }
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
            bool toPlay = page == Page.Study && Bound(GameKey.Skills, KeyCode.P, pad);
            bool back = toPlay || KeyPressed(kb?.escapeKey, KeyCode.Escape) || pad?.buttonEast.wasPressedThisFrame == true;
            if (stale || back)
            {
                if (back) GameAudio.Play(GameAudio.Cue.UiBack);
                if (stale || toPlay) studyOrigin = Page.Playing;
                CloseGrowthPanel();
                return true;
            }
            string key = GrowthKey();
            if (key != growthKey) { growthKey = key; Draw(); }
            if (StudyShortcuts(kb, pad)) return true;
            Navigate(kb, pad);
            TrackStudyDetail();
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
            if (g.Occupies) { var have = g.bag.Attrs(); b.Append($"{have[0]:0}/{have[1]:0}/{have[2]:0},").Append(LanProgress.OutfitSwapOpen()); }
            return b.Append(LocalCurrency).Append(string.Join(",", g.SlotCommandsNow())).ToString();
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
            Act(ok, "");
        }

        /// The move the board has selected, with its growth.
        bool SelectedMove(out RunSkillGrowth growth, out int route, out int stage)
        {
            growth = LocalGrowth; route = stage = 0;
            if (growth == null || studySelected < 0 || studySelected >= studyNodes.Count) return false;
            (route, stage) = (studyNodes[studySelected].route, studyNodes[studySelected].stage);
            return true;
        }

        void ForgetSelected()
        {
            if (!SelectedMove(out _, out int route, out int stage)) return;
            bool ok = LanSession.InGame ? LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Forget, stage, route) :
                growthLevel && growthLevel.ForgetSoloSkill(route, stage);
            GameAudio.Play(ok ? GameAudio.Cue.UiBack : GameAudio.Cue.Denied);
            if (ok) Act(true, "");
        }

        /// The buttons beside the shown move by their own keys, so left and right are free to walk the rows (issue 435): 1-8 put
        /// it on that quick slot, R records its 搓招, Del forgets a level; on the pad Y, the left shoulder and X.
        bool StudyShortcuts(Keyboard kb, Gamepad pad)
        {
            if (page != Page.Study || listening || recordSlot >= 0) return false;
            for (int k = 0; k < RunSkillGrowth.Keys; k++)
                if (Bound(GameKey.Skill1 + k, KeyCode.Alpha1 + k, null)) { PlaceOn(k); return true; }
            if (pad?.buttonNorth.wasPressedThisFrame == true) { NextSlot(); return true; }
            if ((KeyPressed(kb?.rKey, KeyCode.R) || pad?.leftShoulder.wasPressedThisFrame == true) && commandButton && commandButton.gameObject.activeSelf) { StartRecording(); return true; }
            if (KeyPressed(kb?.deleteKey, KeyCode.Delete) || KeyPressed(kb?.backspaceKey, KeyCode.Backspace) || pad?.buttonWest.wasPressedThisFrame == true) { ForgetSelected(); return true; }
            return false;
        }

        /// 上技能栏: the selected learned middle or ultimate goes on the skill row's quick slots (number keys 1-8), the next
        /// one each press (a move off the row cannot be cast until it is put back on).
        void NextSlot()
        {
            var growth = LocalGrowth;
            if (growth == null || studySelected < 0 || studySelected >= studyNodes.Count) return;
            var n = studyNodes[studySelected];
            int node = RunSkillGrowth.Node(n.route, n.stage);
            if (n.stage == 0 || growth.Level(n.route, n.stage) <= 0) return;
            PlaceOn((growth.KeyOf(node) + 1) % RunSkillGrowth.Keys);
        }

        /// The selected learned middle or ultimate goes on quick slot `key`.
        void PlaceOn(int key)
        {
            var growth = LocalGrowth;
            if (growth == null || studySelected < 0 || studySelected >= studyNodes.Count) return;
            var n = studyNodes[studySelected];
            int node = RunSkillGrowth.Node(n.route, n.stage);
            if (n.stage == 0 || growth.Level(n.route, n.stage) <= 0) return;
            bool ok = LanSession.InGame ? LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Place, key, other: node) :
                growthLevel && growthLevel.PlaceSoloKey(key, node);
            if (ok) GameAudio.Play(GameAudio.Cue.Click);
            Act(ok, "");   // the gold key says where it went
            studyDetailShown = -1;
        }

        void DropResource(int resource)
        {
            bool ok = LanSession.InGame ? LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Drop, resource) :
                growthLevel && growthLevel.DropSoloResource(resource);
            Act(ok, "");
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

        /// `outX` / `outY` above 0: the page is in the stone kit, its frame reaching that far past the contents.
        RectTransform CenterPanel(RectTransform root, string name, float width, float height, float outX = 0, float outY = 0)
        {
            panel = Box(root, name, 0, 0, width, height);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            if (outX > 0 && RuneKit && RuneArt.Ready) RunePanelArt(outX, outY);
            else UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            return panel;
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

        // 技能板 itself is drawn in LanMenu.SkillBoard.cs.

        // Some field-guide entries describe the animation. The study cards also need the input that starts it.
        static string GrowthSkillDetail(string hero, int route, int stage, string id) => id switch
        {
            "rhino.tajriba.combo.core" => "扫腿起手，把敌人挑空，再用双蹄砸落。",
            RunSkillTuning.Capture => "掷球尝试收服敌人。收服的敌人变成傀儡，用它自己的招替你打。",
            RunSkillTuning.Cats => "召来脏辫狮子，走到敌人跟前一巴掌拍退。",
            RunSkillTuning.Dogs => "召来猎犬，跑到敌人跟前扑咬。",
            RunSkillTuning.Recall => "回收自己的随从。每只出门时会分身或变大。",
            RunSkillTuning.AncientIai => "J+L 居合：快速射出一支重箭，同时往后小跳一步。",
            _ => hero == "gorilla" ? BuckSpecialization.Get(route, stage).description : PracticeSkillBook.Detail(id)
        };

        // 交易, laid out like an MMO vendor window (WoW's merchant frame, MapleStory's two-pane shop): the trader's face in
        // the corner, his goods on the left (a click buys one), the backpack on the right with its counts in the slot
        // corners (a click sells one), each price as the 经费 icon and a number, red when it cannot be paid, and the
        // wallet at the bottom right. The name shows only under the pointer or the focus.
        const float TradeSlotSide = 84, TradeSlotStep = 102;
        static readonly Color PriceShort = new Color32(226, 92, 76, 255);
        readonly List<(RectTransform rect, int resource, bool buy)> tradeSlots = new();

        void DrawMerchant(RectTransform root)
        {
            const int width = 720, height = 380;
            CenterPanel(root, "部落商人", width, height, 50, 40);
            MerchantFace(30, 18, 80);   // his face, prices and icons only: no title, headings or names (第五张清单删字)
            PageLine(112, width);

            float buyLeft = 52, sellLeft = width / 2 + 22;
            Rule(panel, width / 2 - 1, 134, 2, 140, runePage ? StoneLine : UiSkin.RimSoft);
            tradeSlots.Clear();
            for (int r = 0; r < StudyResource.Count; r++) TradeSlot(r, true, buyLeft + r * TradeSlotStep, 156);
            for (int r = 0; r < StudyResource.Count; r++) TradeSlot(r, false, sellLeft + r * TradeSlotStep, 156);

            PageLine(292, width);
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
            StoneCell(frame, Color.clear);
            if (runePage) RuneArt.Over(frame, "底色", "selui-cell-shape", side * .74f, RuneArt.Backdrop, -side * .13f);
            var sprite = growthLevel && growthLevel.assets ? growthLevel.assets.Portrait(Merchant.Prefix) : null;
            if (!sprite) return;
            float rim = runePage ? side * .14f : 3, inner = side - 2 * rim, w = sprite.rect.width, h = sprite.rect.height;
            float scale = inner / (w * .36f);                       // a third of the figure's width around the head
            var window = Box(frame, "裁切", rim, rim, inner, inner);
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
            var frame = StoneCell(slot, Color.clear, runePage && !can);
            var button = slot.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            button.interactable = can;
            button.onClick.AddListener(() => { GameAudio.Play(GameAudio.Cue.Click); Trade(resource, buy); });
            var colors = button.colors;
            colors.highlightedColor = colors.selectedColor = new Color32(188, 221, 195, 255);
            colors.disabledColor = new Color32(150, 150, 140, 255);
            button.colors = colors;
            if (runePage) { button.transition = Selectable.Transition.None; slot.gameObject.AddComponent<HoverFocus>(); }

            var icon = Box(slot, "图标", 14, runePage ? 14 : 8, TradeSlotSide - 28, TradeSlotSide - 28).gameObject.AddComponent<Image>();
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
