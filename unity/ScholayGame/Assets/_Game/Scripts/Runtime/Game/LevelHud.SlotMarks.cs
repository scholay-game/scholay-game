using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    // The skill row without words (the lead 12-18, 清点 装27–装31): under a cell stand the keys that cast it, as pictures (a
    // quick slot's 搓招, a core's keys; ui-key-blank with the key on it; 空格 a wide cap; 长按 a bar filling under the cap; a
    // passive nothing), on the cell only the icon and a quick slot's number (主创 12-23). A move at work (casting, active, 再按瞄准) a gold frame that breathes, and only
    // the cooldown seconds stay as digits. A press that does nothing shakes the cell with the denied sound.
    public partial class LevelHud
    {
        const float KeyCap = 17f, ShakeSeconds = .28f;
        static readonly Color32 CapInk = new(242, 228, 190, 255), WorkGold = new(255, 222, 150, 255);
        readonly Image[] practiceHold = new Image[PracticeSlots];
        readonly CanvasGroup[] practiceWorkFrame = new CanvasGroup[PracticeSlots];
        /// What each cell is doing, for the status strip and the checks (no longer read off the cell's text).
        readonly bool[] practiceWorking = new bool[PracticeSlots], practiceUnlearned = new bool[PracticeSlots];
        readonly float[] practiceShake = new float[PracticeSlots], practiceFlash = new float[PracticeSlots];
        // 搓招跟着槽走 (5e, 第四张清单第 15、16 条): a move landing on a quick slot takes that slot's 搓招, so the cell flashes
        // white with a chime, no words; a move learned with all eight slots full lights up past the row's end and folds away
        readonly string[] slotMoveSeen = new string[PracticeSlots];
        int slotFrames, offRowSeen = -1;
        Image offRowPop;
        float offRowLeft;
        const float FlashSeconds = .45f, OffRowSeconds = 1.3f;

        /// The keys that cast row slot `slot`: ' ' is the space bar; hold = 长按; "" = a passive (no keycap).
        internal static (string keys, bool hold) TriggerKeys(int slot) => SkillLoadout.CoreRoute(slot) switch
        {
            0 => (" L", false), 1 => ("", false), 2 => ("JL", false), 3 => ("J", true), 4 => ("K", true), 5 => ("KL", false),
            _ => ((slot - SkillLoadout.Cores + 1).ToString(), false),
        };

        Image KeyCapImage(Transform parent, char key, Vector2 at, float size = KeyCap)
        {
            // the player's own key for that letter (KeyBinds); the wide cap is the space bar's own
            string says = KeyBinds.OfLetter(key) is { } bound ? KeyBinds.Short(bound) : key.ToString();
            bool bar = says == "空";
            float w = key == ' ' ? KeyGlyphSpace : size;
            var cap = Box("键帽 " + (key == ' ' ? "空格" : key.ToString()), parent, at, new Vector2(w, size), Color.white);
            cap.sprite = GameSprites.Get("ui-key-blank");
            if (size < KeyCap) cap.type = Image.Type.Sliced;   // its 1 px rim stays whole
            cap.raycastTarget = false;
            if (key != ' ' || !bar)
            {
                var letter = PracticeText("键", cap.transform, new Vector2(0, -1), new Vector2(w, size - 2), size < KeyCap ? 10 : 11, TextAnchor.MiddleCenter);
                letter.fontStyle = FontStyle.Bold; letter.color = CapInk;
                letter.horizontalOverflow = HorizontalWrapMode.Overflow;
                letter.verticalOverflow = VerticalWrapMode.Overflow;   // a line is taller than the small cap
                letter.text = says;
                if (says.Length > 1) letter.fontSize -= 3;
            }
            return cap;
        }

        // The keys under the cells, one row for all 14 (主创 12-23 「玩家需要知道这些槽位已经设置好的搓招」「右侧组合键的也用这个样式」):
        // a quick slot's 搓招 (the over-head echo's arrows, then J or K), a core's keys; there whether or not the slot holds a
        // move, on a dark plate so it reads on any room. Drawn facing right, as on the 技能板, whichever way he faces.
        const float KeyGlyph = 12f, KeyGlyphGap = 1f, KeyGlyphSpace = 21f, KeyRowTop = PracticeSlotH + 2f, KeyRowHigh = KeyGlyph + 4f;
        /// What hangs under the strip (teammates, the notice) starts below the keys.
        const float UnderSkillRow = KeyRowTop + KeyRowHigh + 3f;
        readonly RectTransform[] slotMotion = new RectTransform[RunSkillGrowth.Keys];
        readonly string[] slotMotionShown = new string[RunSkillGrowth.Keys];

        /// The key row of slot `slot`: U D F B arrows, any other letter its keycap, ' ' the space bar; `hold` a bar under it.
        RectTransform BuildKeyRow(int slot, string keys, bool hold)
        {
            float Wide(char k, float g) => k == ' ' ? KeyGlyphSpace : g;
            // a recorded 搓招 may have five steps (SkillCommandCatalog.Legal): smaller, never wider than the cell
            float glyph = Mathf.Min(KeyGlyph, (PracticeSlotW - (keys.Length - 1) * KeyGlyphGap) / keys.Length), width = -KeyGlyphGap;
            foreach (char k in keys) width += Wide(k, glyph) + KeyGlyphGap;
            float left = (PracticeSlotW - width) / 2f, x = left, top = -(KeyRowHigh - glyph) / 2f + (hold ? 1f : 0f);
            var plate = Box("按键", practiceSlot[slot].transform, new Vector2(0, -KeyRowTop), new Vector2(PracticeSlotW, KeyRowHigh), new Color32(8, 14, 12, 190));
            plate.raycastTarget = false;
            foreach (char k in keys)
            {
                if ("UDFB".IndexOf(k) < 0) KeyCapImage(plate.transform, k, new Vector2(x, top), glyph);
                else
                {
                    var art = DamageNumbers.GlyphArt(k switch { 'U' => '8', 'D' => '2', 'B' => '4', _ => '6' }, out float angle, out bool mirrored);
                    float box = glyph * 56f / 52f;   // the arrow fills 52 of its picture's 56 px
                    var arrow = Box("方向 " + k, plate.transform, Vector2.zero, new Vector2(box, box), Color.white);
                    arrow.sprite = GameSprites.Get(art);
                    arrow.raycastTarget = false;
                    var rt = arrow.rectTransform;
                    rt.pivot = new Vector2(.5f, .5f);   // turned about its middle
                    rt.anchoredPosition = new Vector2(x + glyph / 2f, top - glyph / 2f);
                    rt.localRotation = Quaternion.Euler(0f, 0f, angle);
                    rt.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
                }
                x += Wide(k, glyph) + KeyGlyphGap;
            }
            if (hold)
            {
                var bar = Box("长按条", plate.transform, new Vector2(left, top - glyph - 1f), new Vector2(width, 2), WorkGold);
                bar.raycastTarget = false;
                bar.type = Image.Type.Filled; bar.fillMethod = Image.FillMethod.Horizontal;
                practiceHold[slot] = bar;
            }
            return plate.rectTransform;
        }

        /// For the checks: slot `slot`'s cell shows a move's icon (false: an empty stone).
        internal bool SlotIconShown(int slot) => slot >= 0 && slot < PracticeSlots && practiceIcon[slot] && practiceIcon[slot].enabled && practiceIcon[slot].sprite;

        /// Quick slot `key`'s 搓招 (directions UDFB, then J or K), redrawn only when it changes.
        void ShowSlotMotion(int key, string motion)
        {
            if (slotMotionShown[key] == motion) return;
            slotMotionShown[key] = motion;
            if (slotMotion[key]) { slotMotion[key].gameObject.SetActive(false); Destroy(slotMotion[key].gameObject); slotMotion[key] = null; }
            if (string.IsNullOrEmpty(motion)) return;
            slotMotion[key] = BuildKeyRow(SkillLoadout.Cores + key, motion, false);
        }

        /// For the checks: the 搓招 drawn under quick slot `key` (0-7), or null while there is none on screen.
        internal string SlotMotionShown(int key) =>
            key >= 0 && key < slotMotion.Length && slotMotion[key] && slotMotion[key].gameObject.activeInHierarchy ? slotMotionShown[key] : null;

        /// A gold frame round the cell that breathes while the move is at work.
        void BuildWorkFrame(Transform cell, int slot)
        {
            var holder = new GameObject("施法金框", typeof(RectTransform), typeof(CanvasGroup));
            holder.transform.SetParent(cell, false);
            Place((RectTransform)holder.transform, Vector2.zero, new Vector2(PracticeSlotW, PracticeSlotH));
            const float t = 3f;
            if (!RuneArt.Over(holder.transform, "亮槽", "selui-cell-lit", PracticeSlotH, Color.white)) foreach (var (pos, size) in new[] {
                (Vector2.zero, new Vector2(PracticeSlotW, t)), (new Vector2(0, -PracticeSlotH + t), new Vector2(PracticeSlotW, t)),
                (Vector2.zero, new Vector2(t, PracticeSlotH)), (new Vector2(PracticeSlotW - t, 0), new Vector2(t, PracticeSlotH)) })
                Box("边", holder.transform, pos, size, WorkGold).raycastTarget = false;
            var group = holder.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false; group.interactable = false; group.alpha = 0f;
            practiceWorkFrame[slot] = group;
        }

        readonly RectTransform[] slotKeys = new RectTransform[PracticeSlots];
        int keysDrawn = -1;

        /// The player changed a key (KeyBinds): the caps on the strip and the P beside the book are drawn again.
        void RedrawKeys()
        {
            if (keysDrawn == KeyBinds.Version) return;
            bool first = keysDrawn < 0;
            keysDrawn = KeyBinds.Version;
            if (first) return;
            System.Array.Clear(slotMotionShown, 0, slotMotionShown.Length);
            for (int slot = 0; slot < PracticeSlots; slot++)
            {
                if (!slotKeys[slot]) continue;
                slotKeys[slot].gameObject.SetActive(false); Destroy(slotKeys[slot].gameObject);
                var (keys, hold) = TriggerKeys(slot);
                slotKeys[slot] = slot >= SkillLoadout.Cores ? KeyCapImage(practiceSlot[slot].transform, keys[0], new Vector2(2f, -PracticeSlotH + KeyCap + 1f)).rectTransform : BuildKeyRow(slot, keys, hold);
            }
            if (studyKeyCap)
            {
                Destroy(studyKeyCap.gameObject);
                studyKeyCap = KeyCapImage(studyWidget.transform, 'P', new Vector2(StudyBookX + 23, -12));
            }
            if (studyAlertKey) studyAlertKey.text = KeyBinds.Short(GameKey.Skills);
        }

        void BuildSlotMarks(Transform cell, int slot)
        {
            practiceLit[slot] = RuneArt.Over(cell, "指着的亮槽", "selui-cell-lit", PracticeSlotH, Color.white);
            practiceFlashArt[slot] = RuneArt.Over(cell, "新招闪白", "selui-cell-shape", PracticeSlotH, Color.white);
            RuneArt.Alpha(practiceLit[slot], 0f); RuneArt.Alpha(practiceFlashArt[slot], 0f);
            var (keys, hold) = TriggerKeys(slot);
            if (slot >= SkillLoadout.Cores) slotKeys[slot] = KeyCapImage(cell, keys[0], new Vector2(2f, -PracticeSlotH + KeyCap + 1f)).rectTransform;   // its number, in the corner
            else if (keys.Length > 0) slotKeys[slot] = BuildKeyRow(slot, keys, hold);
            BuildWorkFrame(cell, slot);
        }

        /// Per frame, after the cell's state is known.
        void UpdateSlotMarks(int i, bool working, bool unlearned)
        {
            if (TouchPad.Live)
            {   // 触屏: the skills stand on their buttons, with the cooldown, and the strip is put away
                var (keys, hold) = TriggerKeys(i);
                float cooling = practiceIcon[i].enabled ? practiceCd[i].rectTransform.sizeDelta.y / PracticeArt : 0f;
                TouchPad.ShowCell(i, practiceIcon[i].enabled ? practiceIcon[i].sprite : null, i < SkillLoadout.Cores && keys.Length == 0, cooling, practiceTime[i].text, working,
                    i >= SkillLoadout.Cores ? slotMotionShown[i - SkillLoadout.Cores] : keys, hold);
                // the cores count down on the rim of the button that casts them too
                if (i < SkillLoadout.Cores && keys.Length > 0) TouchPad.ShowCore(keys[0] == 'J' ? GameKey.Fire : keys[0] == 'K' ? GameKey.Melee : GameKey.Jump, keys.Length > 1, cooling);
                bool strip = !TouchPad.InUse;
                if (practiceSlot[i].gameObject.activeSelf != strip) practiceSlot[i].gameObject.SetActive(strip);
            }
            practiceWorking[i] = working;
            practiceUnlearned[i] = unlearned;
            if (practiceWorkFrame[i]) practiceWorkFrame[i].alpha = working ? .55f + .45f * Mathf.Sin(Time.unscaledTime * 7f) : 0f;
            if (practiceHold[i]) practiceHold[i].fillAmount = Mathf.Repeat(Time.unscaledTime * .8f, 1.25f) / 1.25f;
            if (practiceFlash[i] > 0f)
            {
                practiceFlash[i] -= Time.unscaledDeltaTime;
                float flash = Mathf.Clamp01(practiceFlash[i] / FlashSeconds);
                if (practiceFlashArt[i]) RuneArt.Alpha(practiceFlashArt[i], flash * .85f);
                else practiceSlot[i].color = Color.Lerp(practiceSlot[i].color, Color.white, flash);
            }
            if (practiceShake[i] > 0f)
            {
                practiceShake[i] -= Time.unscaledDeltaTime;
                var rt = practiceSlot[i].rectTransform;
                float k = Mathf.Max(0f, practiceShake[i]) / ShakeSeconds;
                rt.anchoredPosition += new Vector2(Mathf.Sin(Time.unscaledTime * 70f) * 4f * k, 0f);
            }
        }

        /// The move on quick slot `i` this frame (null: none or not learned): a new one flashes the cell with a chime.
        void NoteSlotMove(int i, string id, bool learned)
        {
            if (i == 0) slotFrames++;
            if (i < SkillLoadout.Cores) return;
            string now = learned ? id : null;
            if (slotMoveSeen[i] == now) return;
            slotMoveSeen[i] = now;
            if (now == null || slotFrames <= 2) return;   // the row's first frames only fill in
            practiceFlash[i] = FlashSeconds;
            TouchPad.Flash(i);
            GameAudio.Play(GameAudio.Cue.Bounty);
            SlotFlashes++;
        }

        /// Moves learned past the eighth (off the row, 搓招 only): a new one's icon lights past the row's end and folds away.
        void UpdateOffRow(RunSkillGrowth growth)
        {
            int newest = -1, count = 0;
            if (growth?.levels != null)
                for (int node = 0; node < RunSkillGrowth.Nodes && node < growth.levels.Length; node++)
                    if (node % RunSkillGrowth.Stages > 0 && growth.levels[node] > 0 && growth.KeyOf(node) < 0) { count++; newest = node; }
            int seen = offRowSeen;
            offRowSeen = count;
            if (seen >= 0 && count > seen && slotFrames > 2 && newest >= 0 && growth != null)
            {
                if (!offRowPop)
                {
                    offRowPop = Box("栏外新招", practiceSlot[SkillLoadout.Cores].transform.parent, Vector2.zero, new Vector2(PracticeSlotW, PracticeSlotH), Color.white);
                    offRowPop.raycastTarget = false; offRowPop.preserveAspect = true;
                }
                offRowPop.sprite = SkillIconArt.Get(PracticeSkillBook.GuideId(growth.heroId, newest / RunSkillGrowth.Stages, newest % RunSkillGrowth.Stages));
                offRowPop.rectTransform.anchoredPosition = new Vector2(PracticeWidth + 16 + (padGrid && padGrid.gameObject.activeSelf ? 3 * PadGridStep + 8 : 0), 0f);
                offRowLeft = OffRowSeconds;
                GameAudio.Play(GameAudio.Cue.Magic);
                OffRowPops++;
            }
            if (!offRowPop) return;
            if (offRowLeft > 0f) offRowLeft -= Time.unscaledDeltaTime;
            float t = 1f - Mathf.Clamp01(offRowLeft / OffRowSeconds);   // 0 → 1: pops, holds, shrinks into the row's end
            offRowPop.gameObject.SetActive(offRowLeft > 0f && offRowPop.sprite);
            float scale = t < .2f ? Mathf.Lerp(.6f, 1.15f, t / .2f) : t < .7f ? 1.15f : Mathf.Lerp(1.15f, 0f, (t - .7f) / .3f);
            offRowPop.rectTransform.localScale = Vector3.one * scale;
            offRowPop.color = new Color(1f, 1f, 1f, t < .7f ? 1f : 1f - (t - .7f) / .3f);
        }

        /// For the checks: cells flashed for a new move, and off-the-row moves shown.
        internal int SlotFlashes { get; private set; }
        internal int OffRowPops { get; private set; }

        /// A press that did nothing (PlayerController.Deny): the cell shakes, the denied (or, broken off, the block) sound.
        void DenySlot(int slot, bool interrupted)
        {
            GameAudio.Play(interrupted ? GameAudio.Cue.Block : GameAudio.Cue.Denied);
            if (slot >= 0 && slot < PracticeSlots) practiceShake[slot] = ShakeSeconds;
            TouchPad.Deny(slot);
            Haptics.Play(Buzz.Deny);
            DeniedSlots++;
            LastDeniedSlot = slot;
        }

        /// For the checks: how many presses were refused (shakes), and the last one's slot.
        internal int DeniedSlots { get; private set; }
        internal int LastDeniedSlot { get; private set; } = -1;
        internal bool SlotWorking(int slot) => slot >= 0 && slot < PracticeSlots && practiceWorking[slot];
        internal string NoticeShown => practiceMessage ? practiceMessage.text : null;
        internal string SlotText(int slot) => slot >= 0 && slot < PracticeSlots && practiceTime[slot] ? practiceTime[slot].text : null;
    }
}
