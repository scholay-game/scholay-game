using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    // Co-op: host and guests draw the same skill row and health bar from the local seat's HUD row
    // (LanWorld.LocalSeatHud), which the host builds for every seat. A click is sent like a number key.
    public partial class LevelHud
    {
        int lanNoticeSeq;

        void UpdateLan()
        {
            if (!practiceBar) return;
            var h = LanWorld.LocalSeatHud;
            float health = h == null ? 1f : Mathf.Clamp01(h.hp / (float)Mathf.Max(1, h.maxHp));
            hpFill.color = health < .3f ? HpLow : Hp;
            ShowHero(LocalHero(), h?.hp ?? 1, h?.maxHp ?? 1);
            UpdateTeam();
            waveText.text = level.RoomLabel + (level.Cleared ? "已清场 · 全队到右侧出口" :
                level.TotalWaves > 0 ? $"第 {Mathf.Max(1, level.Wave)}/{level.TotalWaves} 波 · 剩余 {level.EnemiesAlive}" : "右侧出口出发");
            practiceExitTip.alpha = 1f;
            UpdateLanPracticeBar(h);
        }

        void UpdateLanPracticeBar(LanWorld.SeatHud h)
        {
            int count = h?.guideIds?.Length ?? 0;
            int hover = ReadLanMouse();
            float age = LanWorld.LocalHudAge;
            for (int i = 0; i < PracticeSlots; i++)
            {
                string guide = i < count ? h.guideIds[i] : null;
                string native = i < count ? h.skillIds[i] : null;
                bool exists = !string.IsNullOrEmpty(guide) || !string.IsNullOrEmpty(native);
                bool learned = !string.IsNullOrEmpty(native);
                int route = -1;
                if (!string.IsNullOrEmpty(guide)) PracticeSkillBook.TryFind(guide.Split('.')[0], guide, out route, out _);
                practiceStripe[i].enabled = route >= 0;
                if (route >= 0) practiceStripe[i].color = SkillIconArt.Colors[route / 2];
                practicePassive[i].SetActive(learned && h.passive != null && i < h.passive.Length && h.passive[i]);
                var icon = SkillIconArt.Get(guide) ?? (learned ? GameSprites.Get("skill-" + native.Replace('.', '-')) : null);
                practiceIcon[i].sprite = icon;
                practiceIcon[i].enabled = icon;
                bool recast = learned && h.rearm != null && i < h.rearm.Length && h.rearm[i];
                float cd = learned && h.cooldowns != null && i < h.cooldowns.Length ? Mathf.Max(0f, h.cooldowns[i] - age) : 0f;
                float total = learned && h.cooldownLengths != null && i < h.cooldownLengths.Length ? h.cooldownLengths[i] : 0f;
                practiceTime[i].text = exists && !learned ? (h.fullBook ? "" : "未习得") :
                    recast ? "再按瞄准" : cd > 0 ? Skill.CooldownText(cd) : "";
                practiceTime[i].color = recast ? new Color32(255, 222, 150, 255) : learned ? Color.white : new Color32(205, 212, 200, 255);
                practiceIcon[i].color = !learned ? new Color(1f, 1f, 1f, .45f) : cd > 0 && !recast ? new Color(.60f, .60f, .64f, 1f) : Color.white;
                practiceCd[i].rectTransform.sizeDelta = new Vector2(PracticeSlotW, recast || total <= 0f ? 0f : 106f * Mathf.Clamp01(cd / total));
                bool pad = Gamepad.current != null && h != null && h.slot == i;
                practiceSlot[i].color = i == hover || pad || (learned && h.lastSlot == i) ? new Color32(24, 92, 46, 255) : UiSkin.SlotFill;
            }
            if (h != null && h.noticeSeq != lanNoticeSeq)
            {
                lanNoticeSeq = h.noticeSeq;
                notice = h.notice; noticeLeft = 1.6f;
            }
            if (noticeLeft > 0) noticeLeft -= Time.unscaledDeltaTime;
            practiceMessage.text = noticeLeft > 0 ? notice : "";
            string hovered = hover >= 0 && hover < count ? h.guideIds[hover] : null;
            string hoveredNative = hover >= 0 && hover < count ? h.skillIds[hover] : null;
            bool show = !string.IsNullOrEmpty(hovered) || !string.IsNullOrEmpty(hoveredNative);
            practiceTip.gameObject.SetActive(show);
            if (!show) return;
            string name = h.skillNames?[hover];
            tipName.text = string.IsNullOrEmpty(name) ? "待定" : name;
            string origin = "";
            if (!string.IsNullOrEmpty(hovered) && PracticeSkillBook.TryFind(hovered.Split('.')[0], hovered, out int r, out int stage))
                origin = PracticeSkillBook.BranchName(hovered.Split('.')[0], r) + " · " + RhinoSpecialization.Stages[stage];
            bool passive = h.passive != null && hover < h.passive.Length && h.passive[hover];
            tipRoute.text = passive ? origin + " · 被动" : origin;
            string description = string.IsNullOrEmpty(hovered) ? "" : PracticeSkillBook.Detail(hovered);
            string command = GameSettings.ComboCommands && !string.IsNullOrEmpty(hovered) ? SkillCommandCatalog.Label(hovered) : "";
            string detail = string.IsNullOrEmpty(command) ? description : "搓招：" + command + "　" + description;
            if (string.IsNullOrEmpty(hoveredNative))
                detail = h.fullBook ? "此槽位尚未开放。" : "尚未习得，按 P 打开「技能配置」用技能点学习。 " + detail;
            tipBody.text = detail;
        }

        int ReadLanMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null || LanMenu.BlocksInput || LanWorld.StoryVisible)
            {
                ResetPracticePointer();
                return -1;
            }
            int slot = HitPractice(practiceSlot, mouse.position.ReadValue());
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
                pressedSlot = -1;
            }
            return slot;
        }
    }
}
