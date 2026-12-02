using System;
using UnityEngine;

namespace ScholayGame
{
    /// A melee stance (ISkillSupply): the skill only enters the stance; holding or mashing K then plays one
    /// round of the stance's combo string after another until the rounds or the time run out, and the
    /// cooldown starts then. Letting go of K leaves the hero in the stance, free to walk. Another stance of
    /// the same route replaces this one (its cooldown starts at once).
    internal sealed class ComboStance : MonoBehaviour, ISkillSupply
    {
        const float MashWindow = .3f;   // a K press this recent counts as holding K
        PlayerController p;
        Skill skill;
        string group;
        int capacity, remaining;
        float expires, lastPress = float.NegativeInfinity;
        Func<bool> startRound, roundBusy;

        public bool SupplyActive => skill != null;
        public int SupplyRemaining => remaining;
        public int SupplyCapacity => capacity;
        public bool SupplyExpiring => skill != null && expires - Time.time <= 3f;
        public string SupplyLabel => $"剩 {remaining} 轮";
        internal bool IsUsing(Skill s) => skill != null && s != null && skill.id == s.id;

        /// rounds: how many combo strings the stance holds. startRound plays one string and says whether it
        /// started; roundBusy says whether a string is still playing.
        internal static bool Begin(PlayerController p, Skill skill, string group, int rounds, float seconds,
            Func<bool> startRound, Func<bool> roundBusy)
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
            stance.expires = Time.time + seconds;
            stance.startRound = startRound;
            stance.roundBusy = roundBusy;
            stance.lastPress = float.NegativeInfinity;
            skill.ReadyAt = 0f;
            p.Say($"{skill.name} · 按住或连按 K 出招");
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
            if (busy || remaining <= 0) return meleePressed;
            bool wants = p.MeleeButtonHeld || Time.time - lastPress < MashWindow;
            if (!wants || p.State != PlayerState.Free) return false;
            if (!startRound()) return false;
            remaining--;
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
        // gate), holding K swings again on the same beat as mashing it.
        const float MeleeRepeatSeconds = .24f;
        float nextMeleeRepeat;
        bool MeleeHoldRepeat()
        {
            bool buff = Kit is YamiKit yami && yami.Practice && yami.Practice.MeleeBuffActive
                || Kit is WizardKit wizard && wizard.Practice && wizard.Practice.MeleeBuffActive;
            if (!buff || !MeleeButtonHeld || State is not (PlayerState.Free or PlayerState.Melee) || TryGetComponent<ComboStance>(out var s) && s.SupplyActive)
            { nextMeleeRepeat = Time.time + MeleeRepeatSeconds; return false; }
            if (Time.time < nextMeleeRepeat) return false;
            nextMeleeRepeat = Time.time + MeleeRepeatSeconds;
            return true;
        }

        public bool autoMeleeHeld;   // automated playtest: K held
        internal int MeleeSwings { get; private set; }
        internal bool MeleeButtonHeld => autoMeleeHeld || keyboardEnabled && (UnityEngine.InputSystem.Keyboard.current?.kKey.isPressed == true ||
            UnityEngine.InputSystem.Gamepad.current?.buttonNorth.isPressed == true);
    }
}
