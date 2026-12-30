using System;
using UnityEngine;

namespace ScholayGame
{
    /// A melee stance (ISkillSupply): the skill only enters the stance; each tap of K then plays one round of
    /// the stance's combo string (a tap during a round waits PlayerController.TapBuffer after it ends; with
    /// 连点辅助 holding K repeats). The cooldown starts when the rounds or the time run out. Between rounds the
    /// hero stays in the stance, free to walk. Another stance of
    /// the same route replaces this one (its cooldown starts at once).
    internal sealed class ComboStance : MonoBehaviour, ISkillSupply
    {
        PlayerController p;
        Skill skill;
        string group;
        int capacity, remaining, goldMask;
        float expires, lastPress = float.NegativeInfinity, idleLimit, idleFrom;
        Func<bool> startRound, roundBusy;

        public bool SupplyActive => skill != null;
        public int SupplyRemaining => remaining;
        public int SupplyCapacity => capacity;
        public bool SupplyExpiring => skill != null && expires - Time.time <= 3f;
        public string SupplyLabel => $"剩 {remaining} 轮";
        /// Rounds drawn gold over the head (bit i: round i), such as a string's finisher.
        internal int GoldMask => goldMask;
        internal bool IsUsing(Skill s) => skill != null && s != null && skill.id == s.id;
        /// The round (0-based) a startRound call is starting: read inside startRound, before the round is spent. 0 with no
        /// stance on. SegmentMotions picks the round's body motion by it.
        internal static int RoundOf(PlayerController p) =>
            p && p.TryGetComponent<ComboStance>(out var s) && s.skill != null ? Mathf.Max(0, s.capacity - s.remaining) : 0;

        /// rounds: how many combo strings the stance holds. startRound plays one string and says whether it
        /// started; roundBusy says whether a string is still playing.
        internal static bool Begin(PlayerController p, Skill skill, string group, int rounds, float seconds,
            Func<bool> startRound, Func<bool> roundBusy, int goldMask = 0, float idle = 0f)
        {
            if (!p || !p.IsAlive || skill == null || skill.CooldownLeft > 0f) return false;
            var stance = p.GetComponent<ComboStance>() ?? p.gameObject.AddComponent<ComboStance>();
            if (stance.skill != null)
            {
                if (stance.skill.id == skill.id || stance.group != group) return false;
                stance.End();
            }
            stance.p = p;
            stance.skill = skill;
            stance.group = group;
            stance.capacity = stance.remaining = rounds;
            stance.goldMask = goldMask;
            stance.expires = Time.time + seconds;
            stance.startRound = startRound;
            stance.roundBusy = roundBusy;
            stance.lastPress = float.NegativeInfinity;
            stance.idleLimit = idle;   // > 0: this long with no round playing and none started ends the stance (犀牛乱撞)
            stance.idleFrom = Time.time;
            skill.ReadyAt = 0f;
            return true;
        }

        /// Called every frame before the normal melee. Returns true when this frame's K press started a round
        /// (so the normal melee must not also swing).
        internal bool Tick(bool meleePressed)
        {
            if (skill == null) return false;
            bool busy = roundBusy();
            if (!p || !p.IsAlive || Time.time >= expires || remaining <= 0 && !busy) { End(); return false; }
            if (meleePressed) lastPress = Time.time;
            if (busy) idleFrom = Time.time;
            else if (idleLimit > 0f && Time.time - idleFrom > idleLimit && Time.time - lastPress > PlayerController.TapBuffer) { End(); return false; }
            if (busy || remaining <= 0) return meleePressed;
            bool wants = Time.time - lastPress <= PlayerController.TapBuffer || p.TapAssist && p.MeleeButtonHeld;
            if (!wants || p.State != PlayerState.Free) return false;
            if (!startRound()) return false;
            p.MoveNow = skill.id;   // its hits are this move's again (PlayMoves)
            SkillMoments.Segment(p, skill.id, capacity - remaining, capacity);   // 每段回调 (美术的特效接口)
            remaining--;
            lastPress = float.NegativeInfinity;
            return true;
        }

        void End()
        {
            if (skill != null) skill.BeginCooldown();
            skill = null;
            remaining = 0;
        }

        internal static void Withdraw(PlayerController p)
        {
            if (p && p.TryGetComponent<ComboStance>(out var s)) s.End();
        }

        void OnDisable() => End();
    }

    public partial class PlayerController
    {
        // While a melee buff lasts (Yami's 形意拳, 无影腿, 黑手; Relie's palms, fist sequences and trigram
        // gate), each K tap is one swing; with 连点辅助 holding K swings again on the same beat.
        const float MeleeRepeatSeconds = .24f;
        float nextMeleeRepeat;
        bool MeleeHoldRepeat()
        {
            bool buff = Kit is YamiKit yami && yami.Practice && yami.Practice.MeleeBuffActive
                || Kit is WizardKit wizard && wizard.Practice && wizard.Practice.MeleeBuffActive;
            if (!buff || !TapAssist || !MeleeButtonHeld || State is not (PlayerState.Free or PlayerState.Melee) || TryGetComponent<ComboStance>(out var s) && s.SupplyActive)
            { nextMeleeRepeat = Time.time + MeleeRepeatSeconds; return false; }
            if (Time.time < nextMeleeRepeat) return false;
            nextMeleeRepeat = Time.time + MeleeRepeatSeconds;
            return true;
        }

        public bool autoMeleeHeld;   // automated playtest: K held
        internal int MeleeSwings { get; private set; }
        internal bool MeleeButtonHeld => autoMeleeHeld || (keyboardEnabled ? KeyBinds.Held(GameKey.Melee) : NetworkMeleeHeld);

        /// A tap that arrives while a tap buff cannot fire yet (cadence, a round still playing) waits this long.
        internal const float TapBuffer = .15f;
        public bool autoTapAssist;            // automated playtest: 连点辅助 on without touching the player's settings
        internal bool NetworkTapAssist;       // LAN: the seat's own 连点辅助 setting, sent with its input
        /// 连点辅助 for this hero: the local player's setting, or the one a LAN seat sent.
        internal bool TapAssist => autoTapAssist || (LanSeat >= 0 && LanSession.InGame ? NetworkTapAssist : keyboardEnabled && GameSettings.TapAssist);
    }
}
