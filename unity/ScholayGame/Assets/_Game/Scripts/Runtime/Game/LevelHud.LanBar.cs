using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    // Co-op: host and guests draw the same skill row and health bar from the local seat's HUD row
    // (LanWorld.LocalSeatHud), which the host builds for every seat. A click is sent like a number key; a drag from one
    // number key to another asks the host to trade their moves (LanProgress.GrowthAction.Arrange).
    public partial class LevelHud
    {
        int lanNoticeSeq;

        void UpdateLan()
        {
            if (!practiceBar) return;
            var h = LanWorld.LocalSeatHud;
            LanWorld.SeatStatus(LanSession.LocalSeat, out var now);
            ShowHero(LocalHero(), h?.hp ?? 1, h?.maxHp ?? 1, now.shield, now.rescue, QuickCheats.LocalLocked, now.suit);
            UpdateTeam();
            string exit = LanProgress.Campaign.FirstChapterPracticeRoom ? "已清场 · 全队集合，进入右上方出口" : "已清场 · 全队到右侧出口";
            waveText.text = level.RoomLabel + (level.Cleared ? exit :
                level.TotalWaves > 0 ? $"第 {Mathf.Max(1, level.Wave)}/{level.TotalWaves} 波 · 剩余 {level.EnemiesAlive}" : "右侧出口出发");
            practiceExitTip.alpha = 1f;
            UpdateLanPracticeBar(h);
            UpdateStudyWidget();
        }

        void UpdateLanPracticeBar(LanWorld.SeatHud h)
        {
            int count = h?.guideIds?.Length ?? 0;
            int hover = ReadLanMouse();
            float age = LanWorld.LocalHudAge;
            LayoutSkillRow(i => i < count && !string.IsNullOrEmpty(h.skillIds[i]), LanProgress.LocalGrowth);
            int pointing = LanWorld.LocalPadPointing;
            ShowPadGrid(pointing, LanWorld.LocalPadAiming);
            for (int i = 0; i < PracticeSlots; i++)
            {
                string guide = i < count ? h.guideIds[i] : null;
                string native = i < count ? h.skillIds[i] : null;
                bool exists = !string.IsNullOrEmpty(guide) || !string.IsNullOrEmpty(native);
                bool learned = !string.IsNullOrEmpty(native);
                int route = -1;
                if (!string.IsNullOrEmpty(guide)) PracticeSkillBook.TryFind(guide.Split('.')[0], guide, out route, out _);
                practiceStripe[i].enabled = learned && route >= 0;
                if (route >= 0) practiceStripe[i].color = RouteColor(route);
                bool passiveSlot = learned && h.passive != null && i < h.passive.Length && h.passive[i];
                practicePassive[i].SetActive(passiveSlot);
                var icon = SkillIconArt.Get(guide) ?? (learned ? GameSprites.Get("skill-" + native.Replace('.', '-')) : null);
                practiceIcon[i].sprite = icon;
                practiceIcon[i].enabled = learned && icon;
                bool recast = learned && h.rearm != null && i < h.rearm.Length && h.rearm[i];
                float cd = learned && h.cooldowns != null && i < h.cooldowns.Length ? Mathf.Max(0f, h.cooldowns[i] - age) : 0f;
                float total = learned && h.cooldownLengths != null && i < h.cooldownLengths.Length ? h.cooldownLengths[i] : 0f;
                practiceTime[i].text = recast || !learned ? "" : Skill.CooldownText(cd);   // digits only (SlotMarks)
                practiceTime[i].color = Color.white;
                practiceIcon[i].color = cd > 0 && !recast ? new Color(.60f, .60f, .64f, 1f) : Color.white;
                practiceCd[i].rectTransform.sizeDelta = new Vector2(PracticeArt, recast || total <= 0f ? 0f : PracticeArt * Mathf.Clamp01(cd / total));
                bool pad = pointing >= 0 && i == SkillLoadout.Cores + pointing;
                bool held = i == pressedSlot && Dragging(pressedSlot, hover);
                LightSlot(i, i == hover || pad || held, learned && h.lastSlot == i);
                NoteSlotMove(i, guide, learned);
                UpdateSlotMarks(i, recast, exists && !learned && !h.fullBook);
            }
            UpdateOffRow(LanProgress.LocalGrowth);
            if (h != null && h.noticeSeq != lanNoticeSeq)
            {
                lanNoticeSeq = h.noticeSeq;
                if (PlayerController.ReadDeny(h.notice, out int denied, out bool broke)) DenySlot(denied, broke);
                else if (PlayerController.ReadSignal(h.notice, out char kind, out int value)) HudSignal(kind, value);
                else { notice = h.notice; noticeLeft = 1.6f; }
            }
            if (noticeLeft > 0) noticeLeft -= Time.unscaledDeltaTime;
            practiceMessage.text = noticeLeft > 0 ? notice : "";   // the standing 已清场 cue stays gone (2026-12-11)
            UpdateStatusStrip(StatusesOf(h));
        }

        int ReadLanMouse()
        {
            var mouse = Mouse.current;
            bool arranging = LanMenu.ArrangingRow;
            if (!LevelHud.ShowSkillRow || mouse == null || (LanMenu.BlocksInput && !arranging) || LanWorld.StoryVisible)
            {
                ResetPracticePointer();
                return -1;
            }
            int slot = HitPractice(practiceSlot, mouse.position.ReadValue());
            if (arranging)
            {   // 暂停里只换位置，不放招（联机不停时间，换位照样经过房主）
                if (mouse.leftButton.wasPressedThisFrame) pressedSlot = slot;
                if (mouse.leftButton.wasReleasedThisFrame)
                {
                    if (Dragging(pressedSlot, slot) && LanCanArrange(LanWorld.LocalSeatHud) &&
                        LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Arrange, pressedSlot - SkillLoadout.Cores, other: slot - SkillLoadout.Cores))
                        GameAudio.Play(GameAudio.Cue.Click);
                    pressedSlot = -1;
                }
                return slot;
            }
            if (mouse.leftButton.wasPressedThisFrame)
            {
                var h = LanWorld.LocalSeatHud;
                if (slot >= 0 && h?.rearm != null && slot < h.rearm.Length && h.rearm[slot])
                {   // aiming a vehicle's detonation needs the button still held when the host reads it
                    LanWorld.PressHudSlot(slot);
                    pressedSlot = -1;
                    return slot;
                }
                pressedSlot = slot;
            }
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                if (slot >= 0 && pressedSlot == slot) LanWorld.PressHudSlot(slot);
                else if (Dragging(pressedSlot, slot) && LanCanArrange(LanWorld.LocalSeatHud) &&
                    LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Arrange, pressedSlot - SkillLoadout.Cores, other: slot - SkillLoadout.Cores))
                    GameAudio.Play(GameAudio.Cue.Click);
                pressedSlot = -1;
            }
            return slot;
        }

        // The number keys follow this seat's run (the host keeps the order); a developer room shows the full book instead.
        static bool LanCanArrange(LanWorld.SeatHud h) => h != null && !h.fullBook && LanProgress.LocalMember?.growth != null;
    }
}
