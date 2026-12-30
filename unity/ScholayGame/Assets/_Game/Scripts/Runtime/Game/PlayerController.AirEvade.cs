using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    // 空中 L 是规避招 (the lead, 2026-12-18, planning 第一百四十段): 空格+L at the jump's peak makes the hero invulnerable
    // from the cast until the move is over. Holding L keeps the move going, letting go ends it early:
    //   牛犀犀  in the 老爷车: invulnerable while L is held (J still shoots); letting go ends the invulnerability, the car
    //          drives on as before
    //   巴克    the wings hold him up while L is held; letting go folds them and he drops
    //   雅美    the archerfish stays under the floor while L is held (the arrows steer it); letting go jets her out
    //   热烈    the lantern fish stays under the floor while L is held (the arrows steer it); letting go bites
    // A tap still shows the move for EvadeMinSeconds; no hold lasts past EvadeMaxSeconds. The next 空格+L waits
    // EvadeCooldown after the evade ends, on top of the skill's own cooldown. A LAN guest sends L held with its moves
    // (LanWorld, coop25); the host judges the invulnerability.
    public partial class PlayerController
    {
        // tunable in the developer panel (Tuning, group global)
        internal static float EvadeMinSeconds = .2f, EvadeMaxSeconds = 3f, EvadeCooldown = 2f, EvadeBurrowSpeed = 4f;

        public bool autoHopHeld;   // automated playtest: L held
        /// A LAN guest's L, as the host last heard it.
        internal bool NetworkHopHeld { get; set; }
        internal bool HopButtonHeld => autoHopHeld || (keyboardEnabled
            ? KeyBinds.Held(GameKey.Hop)
            : NetworkHopHeld);

        float evadeFrom = -1f, evadeReadyAt = float.NegativeInfinity;
        /// The frame's arrows, for the moves that steer under the floor.
        internal Vector2 EvadeSteer { get; private set; }
        internal bool Evading => evadeFrom >= 0f;
        internal float EvadeSeconds => Evading ? Time.time - evadeFrom : 0f;
        /// Asked by the kits each frame: keep the move going (L still held, or the tap's shortest showing).
        internal bool EvadeHeld => Evading && (EvadeSeconds < EvadeMinSeconds || HopButtonHeld && EvadeSeconds < EvadeMaxSeconds);
        /// For tests.
        internal int Evades { get; private set; }
        internal float LastEvadeSeconds { get; private set; }
        internal bool EvadeCoolingDown => Time.time < evadeReadyAt;

        void BeginEvade()
        {
            evadeFrom = Time.time;
            Evades++;
        }

        internal void EndEvade()
        {
            if (!Evading) return;
            LastEvadeSeconds = EvadeSeconds;
            evadeFrom = -1f;
            evadeReadyAt = Time.time + EvadeWait;
        }

        /// EvadeCooldown, shorter with the evade 挂钩.
        internal float EvadeWait => EvadeCooldown * Mathf.Max(0f, 1f - GearAdds("evade") / 100f);

        /// For tests: the next 空格+L need not wait out EvadeCooldown.
        internal void ResetEvadeCooldown() => evadeReadyAt = float.NegativeInfinity;

        void SampleEvadeSteer(Vector2 move) => EvadeSteer = move;

        /// Every frame: the evade ends with the move it rides on.
        void TickEvade()
        {
            if (!Evading) return;
            if (!IsAlive || State == PlayerState.Dead || !EvadeMoveRunning()) EndEvade();
        }

        bool EvadeMoveRunning()
        {
            if (EvadeSeconds < .1f || CastingSkill != null) return true;   // the cast is still starting, or winding up
            switch (Kit)
            {
                case RhinoKit:
                    return EvadeHeld && RhinoMachines.OnVehicle(this);
                case BuckKit buck:
                    return buck.Combat && buck.Combat.WingsOut;
                case YamiKit yami:
                    return yami.Practice && yami.Practice.Diving;
                case WizardKit wizard:
                    return wizard.Practice && wizard.Practice.Burrowing;
                default:
                    return EvadeHeld;
            }
        }
    }
}
