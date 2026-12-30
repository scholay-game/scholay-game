using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    // 装备 (C, or the pause menu): what the hero wears (two outfits of head, body, belt, legs, feet, one of them on; two to four
    // trinkets, two to six mods)
    // and carries, the three attributes and what they derive, and the chapter rules lit by two set pieces. Click a worn
    // piece to take it off; click a carried one to put it on (when its slot is full, then click the worn piece it should
    // replace). Solo pauses under it. Phase 3 of the dungeon plan (planning/地牢关卡与装备-2026-12-17.md §九).
    public sealed partial class LanMenu
    {
        int gearSelected = -1;     // a backpack piece waiting for the worn piece it should replace
        int gearFocus = -1;        // the piece whose details show: worn index, or 1000 + backpack index
        int gearSeenVersion = -1;
        Page gearOrigin;
        string gearHint = "";
        bool gearSelling;   // in the merchant's room: a click on the backpack sells the piece
        Text gearDetail;

        static readonly Color[] QualityColors =
        {
            new Color32(225, 225, 225, 255), new Color32(74, 222, 128, 255), new Color32(168, 85, 247, 255),
            new Color32(249, 115, 22, 255), new Color32(255, 236, 170, 255), new Color32(150, 30, 40, 255),
        };
        static readonly string[] QualityIds = { "common", "elite", "epic", "legend", "holy", "fallen" };

        internal static Color QualityColor(string q) { int k = System.Array.IndexOf(QualityIds, q); return k < 0 ? Color.white : QualityColors[k]; }

        internal static string QualityName(string q)
        {
            foreach (var x in DesignData.Current.gear.qualities) if (x.id == q) return x.name;
            return q;
        }

        LevelDirector GearLevel => FindAnyObjectByType<LevelDirector>();
        /// Solo: the hero's bag. Co-op: this seat's bag (on a guest, the copy from the host's last snapshot; a click is a
        /// request the host applies, LanProgress.TryLocalGear).
        GearBag LocalGear
        {
            get
            {
                if (LanSession.InGame) return LanProgress.LocalGear;
                var l = GearLevel; return l && l.Player ? l.Player.Gear : null;
            }
        }
        internal static GearBag LocalBag => instance ? instance.LocalGear : null;

        /// The hero played on this machine ("" when none).
        internal static string HeroHere => instance ? instance.LocalHeroId : "";

        string LocalHeroId
        {
            get
            {
                if (LanSession.InGame) { var m = LanProgress.LocalMember; return m != null && m.character >= 0 && m.character < CharacterDef.Roster.Count ? CharacterDef.Roster[m.character].id : ""; }
                var l = GearLevel; return l && l.Player && l.Player.Def != null ? l.Player.Def.id : "";
            }
        }

        // 换装会收回招 (issue 437): the change waits for a yes, with the moves it would take back named.
        sealed class GearAsk { public LanProgress.GearAction action; public int index, replace; public List<string> lost; }
        GearAsk gearAsk;
        bool gearSure;

        /// The moves a change of gear would take back, each with the level it ends on; none in the camp trial and before the maze.
        List<string> LostTo(LanProgress.GearAction action, int index, int replace)
        {
            var lost = new List<string>();
            var bag = LocalGear; var growth = LocalGrowth;
            if (bag == null || growth == null || !growth.Occupies || action == LanProgress.GearAction.Discard) return lost;
            var copy = JsonUtility.FromJson<GearBag>(JsonUtility.ToJson(bag));
            copy.RoomBoost = bag.RoomBoost;
            int version = GearBag.Version;
            bool done = action switch
            {
                LanProgress.GearAction.PutOn => copy.PutOn(index, LocalHeroId, replace),
                LanProgress.GearAction.TakeOff => copy.TakeOff(index),
                _ => SwapNow(copy),
            };
            GearBag.Version = version;
            if (!done) return lost;
            var learned = JsonUtility.FromJson<RunSkillGrowth>(JsonUtility.ToJson(growth));
            learned.bag = copy;
            var said = new HashSet<(int, int)>();
            var gone = learned.Trim();
            for (int i = gone.Count - 1; i >= 0; i--)
            {
                var (route, stage, level) = gone[i];
                if (said.Add((route, stage))) lost.Add(StudyMoveName(LocalHeroId, route, stage) + (level > 0 ? $"　降到 Lv.{level}" : "　忘掉"));
            }
            return lost;
        }

        void AnswerGear(bool yes)
        {
            var ask = gearAsk;
            gearAsk = null;
            if (yes && ask != null)
            {
                gearSure = true;
                try { GearSound(GearDo(ask.action, ask.index, ask.replace)); }
                finally { gearSure = false; }
                gearSelected = -1; gearFocus = -1;
            }
            else GameAudio.Play(GameAudio.Cue.UiBack);
            Draw();
        }

        void DrawGearAsk()
        {
            if (gearAsk == null) return;
            var page0 = panel;
            var cover = Box(page0, "遮罩", -400, -200, GearWidth + 800, GearHeight + 400).gameObject.AddComponent<Image>();
            cover.color = new Color(0, 0, 0, .72f);   // and nothing under it takes a click
            int rows = Mathf.Min(gearAsk.lost.Count, 8);
            float w = 440, h = 150 + rows * 30;
            var box = Box(page0, "收回确认", (GearWidth - w) / 2, (GearHeight - h) / 2, w, h);
            var back = box.gameObject.AddComponent<Image>();
            back.color = new Color32(26, 22, 18, 255);
            Rule(box, 0, 0, w, 2, StoneLine); Rule(box, 0, h - 2, w, 2, StoneLine); Rule(box, 0, 0, 2, h, StoneLine); Rule(box, w - 2, 0, 2, h, StoneLine);
            Label(box, "换下后属性不够，会收回：", 20, Cream, 28, 18, w - 56, 34, true);
            for (int i = 0; i < rows; i++)
                Label(box, i == 7 && gearAsk.lost.Count > 8 ? $"…共 {gearAsk.lost.Count} 招" : gearAsk.lost[i], 18, Gold, 44, 58 + i * 30, w - 72, 30);
            panel = box;
            var no = Button("不换", 28, h - 66, 180, () => AnswerGear(false), height: 46, fontSize: 20);
            var yes = Button("照样换", w - 208, h - 66, 180, () => AnswerGear(true), height: 46, fontSize: 20);
            panel = page0;
            no.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = yes, selectOnLeft = yes };
            yes.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = no, selectOnLeft = no };
            foreach (var other in page0.GetComponentsInChildren<Button>()) if (other != no && other != yes) other.interactable = false;
            no.Select();
        }

        /// Put on / take off / throw away: at once in solo (and saved), through the host in co-op.
        bool GearDo(LanProgress.GearAction action, int index, int replace = -1)
        {
            if (!gearSure && LostTo(action, index, replace) is { Count: > 0 } lost)
            {
                gearAsk = new GearAsk { action = action, index = index, replace = replace, lost = lost };
                return false;
            }
            if (LanSession.InGame) return LanProgress.TryLocalGear(action, index, replace);
            var bag = LocalGear;
            if (bag == null) return false;
            bool ok = action switch
            {
                LanProgress.GearAction.PutOn => bag.PutOn(index, LocalHeroId, replace),
                LanProgress.GearAction.TakeOff => bag.TakeOff(index),
                LanProgress.GearAction.Discard => LevelDirector.DropFromPack(Object.FindAnyObjectByType<LevelDirector>()?.Player, bag, index),   // 12-21: lands in front, anyone's
                LanProgress.GearAction.Swap => LanProgress.OutfitSwapOpen() && SwapNow(bag),
                _ => false,
            };
            if (ok) CampaignState.Current.Save();
            return ok;
        }

        static bool SwapNow(GearBag bag) { bag.Swap(); return true; }

        /// On a guest the page waits for the host's snapshot before it shows the change.
        /// A gear-page result without words (the lead 12-18): the click (or `good`) when it went, the denied sound when not.
        void GearSound(bool ok, GameAudio.Cue good = GameAudio.Cue.Click)
        {
            gearHint = "";
            GameAudio.Play(ok || gearAsk != null ? good : GameAudio.Cue.Denied);
        }

        internal static void OpenGearFromHud() { if (instance && instance.page == Page.Playing) instance.OpenGear(); }

        void OpenGear()
        {
            if (LocalGear == null) return;
            gearAsk = null;
            gearOrigin = page == Page.Pause ? Page.Pause : Page.Playing;
            gearSelected = -1; gearFocus = -1; gearHint = ""; gearSelling = false; gearTab = 0;
            ForgetGearPlace();
            if (page == Page.Playing) GameAudio.Play(GameAudio.Cue.UiPause);
            Show(Page.Gear);
        }

        /// Every frame: C opens the page from play, C / Esc / the pad's B close it; a change in the gear redraws it.
        bool SyncGearPanel(Keyboard kb, Gamepad pad)
        {
            if (page == Page.Playing)
            {
                if (LocalGear != null && Bound(GameKey.Gear, KeyCode.B, null)) { OpenGear(); return page != Page.Playing; }
                return false;
            }
            if (page != Page.Gear) return false;
            bool back = KeyPressed(kb?.escapeKey, KeyCode.Escape) || Bound(GameKey.Gear, KeyCode.B, null) || pad?.buttonEast.wasPressedThisFrame == true;
            if (gearAsk != null && LocalGear != null)
            {
                if (back) { AnswerGear(false); return true; }
                if (gearSeenVersion != GearBag.Version) { gearAsk = null; Draw(); return true; }
                Navigate(kb, pad);
                return true;
            }
            if (LocalGear == null || back)
            {
                if (back) GameAudio.Play(GameAudio.Cue.UiBack);
                Show(gearOrigin);
                return true;
            }
            WatchGearDevice(kb, pad);
            if (gearSeenVersion != GearBag.Version) Draw();
            if (StepGearTab(kb, pad)) return true;
            if (SwapOutfit(kb, pad)) return true;
            if (HoldGearDrop(kb, pad)) return true;
            Navigate(kb, pad);
            return true;
        }

        const float GearWidth = 940, GearHeight = 720, GearCell = 70, GearTop = 62, GearStep = GearCell + 8, PackStep = GearCell + 6;
        const int PackShown = GearBag.PackCap;

        void DrawGear(RectTransform root)
        {
            DrawGearPage(root);
            DrawGearAsk();
        }

        void DrawGearPage(RectTransform root)
        {
            gearSeenVersion = GearBag.Version;
            if (gearFocus < 0) gearPicked = -1;
            gearDrawnTab = gearTab;
            var bag = LocalGear;
            CenterPanel(root, "装备", GearWidth, GearHeight, 62, 34);
            if (PadInHand.Touch) panel.localScale = new Vector3(.89f, .89f, 1);   // its stone is taller than the screen: on a phone the whole of it stays on the glass
            Label(panel, "装备", 28, Cream, 34, 2, 200, 44, true);
            PageLine(52, GearWidth);
            Button("×", GearWidth - 76, 1, 46, () => Show(gearOrigin), height: 46, fontSize: 30);
            if (bag == null) return;
            string hero = LocalHeroId;
            var stall = GearLevel ? GearLevel.GearStall : null;
            if (!stall) gearSelling = false;
            else Button(gearSelling ? "不卖了" : "卖给商人", GearWidth - 260, 4, 170, () => { gearSelling = !gearSelling; gearSelected = -1;
                gearHint = ""; Draw(); }, height: 40, fontSize: 18);
            var worn = bag.worn;

            // ---- worn (主创 12-22): four columns of five. The first two are the outfits A and B, 帽衣带裤鞋 top to bottom: the one
            // on is lit, the other dimmed (its pieces give nothing; Tab / the pad's Y puts it on, never in a fight). The other two:
            // the trinkets 2×2 (the 3rd and 4th by the camp's level), the mods 2×3, a row a type (gear.json modTypes: 弹药, 弹头, 机件), its
            // second cell dark until the type's chapter is finished (主创 12-23).
            var g = DesignData.Current.gear;
            float wy = GearTop + 24;
            for (int c = 0; c < 2; c++)
            {
                bool on = c == bag.active;
                float x = 34 + c * GearStep;
                var lamp = Box(panel, "套" + c, x + GearCell / 2 - 7, GearTop + 4, 14, 14).gameObject.AddComponent<RawImage>();
                lamp.texture = PixelIcon(LampIcon); lamp.raycastTarget = false;
                lamp.color = on ? Gold : new Color(Muted.r, Muted.g, Muted.b, .45f);
                for (int r = 0; r < GearLoadout.Wear.Length; r++)
                {
                    string slot = GearLoadout.Wear[r];
                    float y = wy + r * GearStep;
                    if (on)
                    {
                        int k = worn.FindIndex(w => w.slot == slot);
                        if (k >= 0) GearSlotButton(worn[k], k, false, x, y, gearSelected >= 0 && SameSlot(gearSelected, worn[k]));
                        else EmptySlot(slot, 0, x, y, false);
                    }
                    else SpareSlot(bag.spare?.Find(w => w.slot == slot), slot, x, y);
                }
            }
            float ox = 34 + 2 * GearStep + 16;
            for (int n = 0; n < 4; n++)
                WornCell(bag, "trinket", n, ox + n % 2 * GearStep, wy + n / 2 * GearStep, bag.trinketCap);
            DrawMods(bag, ox, wy + 2 * GearStep);
            SwapHint(34, wy + 5 * GearStep + 2);

            // ---- backpack, or the compass (肖莱罗盘)
            float px = ox + 2 * GearStep + 22, py = GearTop;   // right half
            Button(gearCompass ? "背包" : "肖莱罗盘", GearWidth - 260 - (stall ? 186 : 0), 4, 170, () => { gearCompass = !gearCompass; Draw(); }, height: 40, fontSize: 18);
            if (gearCompass)
            {
                DrawCompass(px, py - 4, GearWidth - 34 - px, GearHeight - 128 - py);
                DrawGearFocus(bag, worn, hero);
                return;
            }
            float gy = GearTabRow(bag, px, py - 4);   // 总览 and one tab per slot (主创 12-21)
            const int perRow = 6;
            var shown = GearTabPieces(bag);
            for (int n = 0; n < shown.Count; n++)
                GearSlotButton(bag.pack[shown[n]], shown[n], true, px + n % perRow * PackStep, gy + n / perRow * PackStep, gearSelected == shown[n]);
            for (int n = shown.Count; n < GearBag.PackCap; n++)   // the backpack's free cells, as plain stone (30, 主创 12-22)
                if (gearTab == 0) StoneCell(Box(panel, "空格" + n, px + n % perRow * PackStep, gy + n / perRow * PackStep, GearCell, GearCell), Color.clear);

            // ---- attributes, derived stats, rules
            var a = bag.Attrs();
            var preview = FocusDiff(bag, worn);
            float ay = gy + 5 * PackStep;
            for (int k = 0; k < 3; k++)
            {
                var stone = Picture(panel, GameSprites.Get(PromptArt.AttrIcons[k]), px + k * 150, ay + 2, 26, 26, Color.white);
                var count = Label(panel, $"{a[k]:0}", 20, AttrColor(k), px + k * 150 + 32, ay, 110, 30, true);   // icon and number, no name (主创 12-21)
                // 符石光效 (主创 12-22): its light by its points, a change flashes, a step crossed rings; the piece looked at
                // pre-lights the stones it would change, its difference beside the count
                gearGlow[k] = RuneGlow.On(stone, "gear", k, count);
                gearGlow[k]?.Show(Mathf.Floor((float)a[k] + 1e-4f));
                gearDiff[k] = Label(panel, "", 16, AttrColor(k), px + k * 150 + 32 + 11 * $"{a[k]:0}".Length + 10, ay + 4, 60, 26, true);
            }
            ShowFocusDiff(preview);
            var sb = new StringBuilder();
            foreach (var d in g.derived)
            {
                double v = GearMath.Derived(g, d.id, a);
                if (v < 0.05) continue;
                if (sb.Length > 0) sb.Append("  ");
                sb.Append(d.name).Append(' ').Append(d.sign == "−" ? "" : "+").Append(v.ToString("0.#")).Append(d.unit);   // 冷却缩短 / 受伤减少 say the sign
            }
            foreach (var s in g.steps) if (a[s.attr] >= s.at) { if (sb.Length > 0) sb.Append("  "); sb.Append(StepText(s)); }
            var derived = Label(panel, sb.ToString(), 14, Cream, px, ay + 32, GearWidth - 34 - px, 58);
            derived.horizontalOverflow = HorizontalWrapMode.Wrap;
            var counts = bag.SetCounts();
            var rb = new StringBuilder();
            foreach (var r in g.rules) if (counts.TryGetValue(r.chapter, out var n) && n > 0)
                rb.Append(rb.Length > 0 ? "   " : "").Append(r.name).Append(' ').Append(n).Append('/').Append(GearCard.SetFull);
            Label(panel, rb.ToString(), 15, Gold, px, ay + 88, GearWidth - 34 - px, 22);   // the sets worn, 「惯性 3/5」 (主创 12-22); the how-to went (12-18)

            DrawGearFocus(bag, worn, hero);
        }

        void DrawGearFocus(GearBag bag, System.Collections.Generic.List<GearPiece> worn, string hero)
        {
            GearOwned focus = null;
            if (gearFocus >= 1000) { var pk = bag.Pack(); if (gearFocus - 1000 < pk.Count) focus = pk[gearFocus - 1000]; }
            else if (gearFocus >= 0 && gearFocus < worn.Count) { var l = bag.Loadout(); focus = l.Worn().Find(o => o.item.id == worn[gearFocus].id); }
            PageLine(GearHeight - 112, GearWidth);
            gearDetail = Label(panel, focus != null ? Describe(focus, hero) : GearHelp, 16, Cream, 34, GearHeight - 96, GearWidth - 68 - GearSetWidth - 20, 96);
            gearDetail.horizontalOverflow = HorizontalWrapMode.Wrap;
            gearDetail.alignment = TextAnchor.UpperLeft;
            gearDetail.supportRichText = true;
            if (!string.IsNullOrEmpty(gearHint)) Label(panel, gearHint, 16, Gold, 150, 8, 460, 32);
            gearSetRow = Box(panel, "套装", GearWidth - 34 - GearSetWidth, GearHeight - 102, GearSetWidth, 100);
            DrawGearSet(focus, bag);
            LightModRow(gearSelected >= 0 && gearSelected < bag.pack.Count ? DesignData.Current.Item(bag.pack[gearSelected].id)?.mod : focus?.item.mod);
            GearDropHint();
            GearTouchRow();
        }

        const float GearSetWidth = 470;

        /// What the piece looked at would do to 智力 / 技艺 / 体能 (符石预亮, 主创 12-22): a backpack piece put on (in place
        /// of what its slot wears; a trinket or mod only when a slot is free or the same kind is full), a worn piece taken off.
        /// Tried on a copy of the bag, so a set rule's points and the like count as they would.
        float[] FocusDiff(GearBag bag, System.Collections.Generic.List<GearPiece> worn, int focusAt)
        {
            var d = new float[3];
            if (bag == null || focusAt < 0) return d;
            var copy = JsonUtility.FromJson<GearBag>(JsonUtility.ToJson(bag));
            copy.RoomBoost = bag.RoomBoost;
            int version = GearBag.Version;
            bool done = focusAt >= 1000 ? copy.PutOn(focusAt - 1000, LocalHeroId) : focusAt < worn.Count && copy.TakeOff(focusAt);
            GearBag.Version = version;   // nothing changed in the real bag: counting the trial drew the page again every frame, and holding X never filled
            if (!done) return d;
            var a = bag.Attrs();
            var b = copy.Attrs();
            for (int k = 0; k < 3; k++) d[k] = Mathf.Round((float)b[k]) - Mathf.Round((float)a[k]);   // as the counts are written
            return d;
        }
        float[] FocusDiff(GearBag bag, System.Collections.Generic.List<GearPiece> worn) => FocusDiff(bag, worn, gearFocus);
        readonly RuneGlow[] gearGlow = new RuneGlow[3];
        readonly Text[] gearDiff = new Text[3];

        /// The dashed rings and +N / −N beside the counts for the piece looked at (moving the cursor does not redraw the page).
        void ShowFocusDiff(float[] d)
        {
            for (int k = 0; k < 3; k++)
            {
                if (gearGlow[k]) gearGlow[k].Preview(d[k]);
                if (!gearDiff[k]) continue;
                gearDiff[k].text = Mathf.Abs(d[k]) > .01f ? (d[k] > 0 ? "+" : "−") + Mathf.Abs(d[k]).ToString("0") : "";
                gearDiff[k].color = d[k] > 0 ? AttrColor(k) : (Color)new Color32(138, 106, 98, 255);
            }
        }

        /// A trinket or mod cell: the nth piece of that kind (for mods, of that type) worn, or an empty cell (grey stone past
        /// the `open` slots).
        void WornCell(GearBag bag, string slot, int nth, float x, float y, int open, string mod = null)
        {
            var worn = bag.worn;
            int k = -1, seen = 0;
            for (int w = 0; w < worn.Count; w++) if (worn[w].slot == slot && (mod == null || DesignData.Current.Item(worn[w].id)?.mod == mod) && seen++ == nth) { k = w; break; }
            if (k >= 0) GearSlotButton(worn[k], k, false, x, y, gearSelected >= 0 && SameSlot(gearSelected, worn[k]));
            else EmptySlot(slot + mod, nth, x, y, nth >= open);
        }

        /// A cell of the outfit that is not on: the piece dimmed (no button: Tab puts the outfit on to change it).
        void SpareSlot(GearPiece p, string slot, float x, float y)
        {
            var it = p != null ? DesignData.Current.Item(p.id) : null;
            if (it == null) { EmptySlot(slot, 0, x, y, false); MarkSpare(panel.GetChild(panel.childCount - 1)); return; }
            string q = string.IsNullOrEmpty(p.q) ? it.tier : p.q;
            var t = Box(panel, "备用" + it.name, x, y, GearCell, GearCell);
            StoneCell(t, runePage ? Color.clear : Inlay(QualityColor(q)));
            if (runePage) QualityFloor(t, q);
            var sprite = string.IsNullOrEmpty(it.icon) ? null : GameSprites.Get(it.icon);
            if (sprite)
            {
                var icon = Box(t, "图标", 12, 12, GearCell - 24, GearCell - 24).gameObject.AddComponent<Image>();
                icon.sprite = sprite; icon.preserveAspect = true; icon.raycastTarget = false;
            }
            MarkSpare(t);
        }

        static void MarkSpare(Transform cell)
        {
            var group = cell.gameObject.AddComponent<CanvasGroup>();
            group.alpha = .45f; group.interactable = false; group.blocksRaycasts = false;
        }

        /// Tab / the pad's Y under the two outfits: grey while a fight is on.
        void SwapHint(float x, float y)
        {
            if (PadInHand.Touch)
            {
                Button("换另一套", x, y + 2, 2 * GearStep - 8, SwapTo, enabled: LanProgress.OutfitSwapOpen(), height: 48);
                return;
            }
            var hint = Box(panel, "换装键", x, y, 2 * GearStep, 34);
            int before = panel.childCount;
            KeyRow(x, y, 56, 34, -1, "Tab");
            for (int k = panel.childCount - 1; k >= before; k--) panel.GetChild(k).SetParent(hint, true);
            var icon = Box(hint, "换", 62, 6, 22, 22).gameObject.AddComponent<RawImage>();
            icon.texture = PixelIcon(SwapIcon); icon.color = Muted; icon.raycastTarget = false;
            if (!LanProgress.OutfitSwapOpen())
                foreach (var gr in hint.GetComponentsInChildren<Graphic>()) gr.color = new Color(gr.color.r, gr.color.g, gr.color.b, gr.color.a * .35f);
        }

        /// Tab or the pad's Y: the other outfit goes on (the swap sound), or the denied sound in a fight.
        bool SwapOutfit(Keyboard kb, Gamepad pad)
        {
            if (!(KeyPressed(kb?.tabKey, KeyCode.Tab) || pad?.buttonNorth.wasPressedThisFrame == true)) return false;
            SwapTo();
            return true;
        }

        void SwapTo()
        {
            var bag = LocalGear;
            bool ok = bag != null && LanProgress.OutfitSwapOpen() && GearDo(LanProgress.GearAction.Swap, 0);
            GameAudio.Play(ok ? GameAudio.Cue.Pickup : gearAsk != null ? GameAudio.Cue.Click : GameAudio.Cue.Denied);
            gearSelected = -1; gearFocus = -1;
            Draw();
        }

        static readonly string[] LampIcon = { ".........", "...###...", "..#####..", ".#######.", ".#######.", ".#######.", "..#####..", "...###...", "........." };
        static readonly string[] SwapIcon = { "......#..", "#########", "......#..", ".........", ".........", "..#......", "#########", "..#......", "........." };   // two arrows

        const string GearHelp = "";   // the how-to went (the lead 12-18): the cells light, grey and sound instead

        void FocusGear(int f)
        {
            gearFocus = f;
            var bag = LocalGear;
            if (bag == null || !gearDetail) return;
            GearOwned o = null;
            if (f >= 1000) { var pack = bag.Pack(); if (f - 1000 < pack.Count) o = pack[f - 1000]; }
            else if (f >= 0 && f < bag.worn.Count) o = bag.Loadout().Worn().Find(x => x.item.id == bag.worn[f].id);
            gearDetail.text = o != null ? Describe(o, LocalHeroId) : GearHelp;
            DrawGearSet(o, bag);
            LightModRow(o?.item.mod);
            if (gearDropHint) gearDropHint.gameObject.SetActive(f >= 1000 && !gearCompass);
            ShowFocusDiff(FocusDiff(bag, bag.worn, f));
        }

        /// A quality's colour as a mineral: a little duller than the words beside it.
        static Color Inlay(Color c) { Color.RGBToHSV(c, out float h, out float s, out float v); return Color.HSVToRGB(h, s * .72f, v * .74f); }

        static Color AttrColor(int k) => SkillOccupancy.Colors[k];

        static string StepText(AttrStep s) => s.attr == "phys" && s.at == 15 ? "二段翻滚" : s.attr == "phys" && s.at == 30 ? "翻滚距离 +25%" : "暴击时，子弹属性早 1 枪触发";

        bool SameSlot(int packIndex, GearPiece on)
        {
            var bag = LocalGear;
            if (bag == null || packIndex < 0 || packIndex >= bag.pack.Count) return false;
            var it = DesignData.Current.Item(bag.pack[packIndex].id);
            return it != null && it.SamePlace(DesignData.Current.Item(on.id));
        }

        internal static string Describe(GearOwned o, string hero)
        {
            var it = o.item;
            var g = DesignData.Current.gear;
            var sb = new StringBuilder();
            string col = ColorUtility.ToHtmlStringRGB(QualityColor(o.q));
            sb.Append($"<color=#{col}><b>{it.name}</b> · {QualityName(o.q)}</color>");
            if (it.type == "affix") sb.Append($"  Lv{o.lv}/{System.Math.Max(1, it.maxLv)}");
            int attr = GearAttrs.Index(o.attr);
            if (attr >= 0) sb.Append($"   {GearAttrs.Names[attr]} +{GearMath.PointsOf(g, o):0}");
            if (!string.IsNullOrEmpty(it.hero) && it.hero != hero) sb.Append("   <color=#c06060>只有原主人能戴</color>");
            // the short line says a real cost itself; gear.json's `cost` stays on the desk (much of it is not in the game yet)
            string bonus = GearLine.Bonus(it), line = GearLine.Of(o, hero);
            if (bonus != "") sb.Append('\n').Append(bonus);
            if (line != "") sb.Append('\n').Append(line);
            return sb.ToString();
        }

        /// A thin stone rail with a set stone across the page.
        void PageLine(float y, float width)
        {
            if (runePage) Divider(panel, 34, y - 9, width - 68, 20);
            else Rule(panel, 34, y, width - 68, 2, UiSkin.RimSoft);
        }

        /// A locked one is grey stone, without a word.
        void EmptySlot(string kind, int nth, float x, float y, bool locked)
        {
            var slot = Box(panel, "空" + kind + nth, x, y, GearCell, GearCell);
            var stone = StoneCell(slot, Color.clear, locked);
            if (locked) { if (runePage) stone.color = new Color(.58f, .55f, .52f, 1); return; }   // darker than an open one (主创 12-23: 没开的只画暗)
            if (kind.StartsWith("mod") && ModType(kind.Substring(3)) is { } t) { TypeStone(slot, t, 30, .4f); return; }
            SlotSign(slot, kind, (GearCell - 36) / 2, (GearCell - 36) / 2, 36, new Color(Muted.r, Muted.g, Muted.b, .28f));   // what goes here, faint
        }

        void GearSlotButton(GearPiece p, int index, bool inPack, float x, float y, bool marked)
        {
            var it = DesignData.Current.Item(p.id);
            if (it == null) return;
            string q = string.IsNullOrEmpty(p.q) ? it.tier : p.q;
            var t = Box(panel, (inPack ? "背包" : "身上") + it.name, x, y, GearCell, GearCell);
            // the quality is the colour set in the cell's groove
            // the quality over the cell's whole floor, not a ring in its groove (主创 12-21)
            var bg = StoneCell(t, runePage ? Color.clear : Inlay(QualityColor(q)));
            if (runePage) QualityFloor(t, q);
            if (marked && runePage) GearCorners.On(t, GearChosen, false);   // waiting for the worn piece it replaces: the corners, steady
            else if (!runePage) bg.color = marked ? new Color32(70, 90, 60, 255) : UiSkin.SlotFill;
            var button = t.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            int idx = index;
            button.onClick.AddListener(() => { if (GearPick(inPack ? 1000 + idx : idx)) return; GameAudio.Play(GameAudio.Cue.Click); if (inPack) PackClicked(idx); else WornClicked(idx); });
            var colors = button.colors;
            colors.highlightedColor = colors.selectedColor = new Color32(188, 221, 195, 255);
            button.colors = colors;
            if (runePage) { button.transition = Selectable.Transition.None; t.gameObject.AddComponent<HoverFocus>(); }
            else
            {
                var strip = Box(t, "品质", 6, GearCell - 9, GearCell - 12, 4).gameObject.AddComponent<Image>();
                strip.color = QualityColor(q); strip.raycastTarget = false;
            }
            var sprite = string.IsNullOrEmpty(it.icon) ? null : GameSprites.Get(it.icon);
            if (sprite)
            {
                var icon = Box(t, "图标", 12, runePage ? 12 : 6, GearCell - 24, GearCell - 24).gameObject.AddComponent<Image>();
                icon.sprite = sprite; icon.preserveAspect = true; icon.raycastTarget = false;
            }
            else if (it.slot == "mod" && ModType(it.mod) is { } mt)   // until its icon is drawn: the type's stone, no name
                TypeStone(t, mt, 34, .95f);
            else
            {   // placeholder until the icon is in: the name on the slot
                var name = Label(t, it.name, 14, QualityColor(q), 4, 4, GearCell - 8, GearCell - 16);
                name.alignment = TextAnchor.MiddleCenter; name.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
            if (sprite) ModMark(t, it);
            if (!GearBag.Fits(it, LocalHeroId)) bg.color = runePage ? new Color32(214, 120, 104, 255) : new Color32(70, 40, 40, 255);
            // hovering or the keyboard / pad focus shows the piece's details
            var hover = t.gameObject.AddComponent<GearHover>();
            hover.onFocus = () => FocusGear(inPack ? 1000 + idx : idx);
        }

        void WornClicked(int index)
        {
            var bag = LocalGear;
            if (bag == null || index >= bag.worn.Count) return;
            if (gearSelected >= 0)
            {
                if (SameSlot(gearSelected, bag.worn[index]))
                {
                    bool ok = GearDo(LanProgress.GearAction.PutOn, gearSelected, index);
                    GearSound(ok);
                    gearSelected = -1; gearFocus = -1;
                    Draw();
                    return;
                }
                gearSelected = -1;
            }
            GearSound(GearDo(LanProgress.GearAction.TakeOff, index));
            gearFocus = -1;
            Draw();
        }

        void PackClicked(int index)
        {
            var bag = LocalGear;
            if (bag == null || index >= bag.pack.Count) return;
            var it = DesignData.Current.Item(bag.pack[index].id);
            string hero = LocalHeroId;
            var stall = GearLevel ? GearLevel.GearStall : null;
            if (gearSelling && stall)
            {
                int got = stall.Sell(index);
                GearSound(got >= 0, GameAudio.Cue.Bounty);
                gearFocus = -1;
                Draw();
                return;
            }
            if (!GearBag.Fits(it, hero) || bag.IsWorn(bag.pack[index].id)) { GearSound(false); Draw(); return; }
            int cap = bag.Cap(it);
            if (cap > 0 && (cap == 1 || bag.worn.FindAll(w => it.SamePlace(DesignData.Current.Item(w.id))).Count < cap))   // room, or a one-piece slot (swapped)
            {
                bool ok = GearDo(LanProgress.GearAction.PutOn, index);
                GearSound(ok); gearSelected = -1; gearFocus = -1; Draw(); return;
            }
            if (bag.IsWorn(bag.pack[index].id) || cap <= 0) { GearSound(false); Draw(); return; }
            gearSelected = gearSelected == index ? -1 : index;
            gearHint = "";   // the picked one stays lit until a worn piece is clicked
            Draw();
        }
    }

    /// Calls back when a gear slot gets the pointer or the keyboard / pad focus (the details line follows it).
    sealed class GearHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.ISelectHandler
    {
        internal System.Action onFocus;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e)
        {
            if (!GetComponent<HoverFocus>()) onFocus?.Invoke();   // on a stone page the pointer moves the focus, and the focus calls back: the lit cell is the one described
        }
        public void OnSelect(UnityEngine.EventSystems.BaseEventData e) => onFocus?.Invoke();
    }
}
