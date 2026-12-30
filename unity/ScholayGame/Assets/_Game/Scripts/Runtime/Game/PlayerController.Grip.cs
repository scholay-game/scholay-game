using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// Held in a boss's claw (讲解员机甲's 长臂擒拿, Enemy.Concierge.cs): whoever holds the hero says where it hangs; every key it
    /// presses is a struggle. Nothing else reaches it meanwhile. It hangs in its claw-hang pose (PlayerController.Lift.cs).
    public partial class PlayerController
    {
        float gripClock;
        /// In a claw now. Co-op guests are told (ActorFrame.rooted), so they do not walk their own copy ahead.
        internal bool Gripped { get; private set; }
        /// Keys pressed since the claw closed.
        internal int Struggles { get; private set; }

        internal bool Grip()
        {
            if (Gripped || !IsAlive || Invulnerable) return false;
            GetOffForLift();
            CancelSkillWindup();
            State = PlayerState.Free; seqIndex = -1; vx = vz = airVx = hover = 0f; airPunching = false; moveTime = 0f; Moving = false;
            Gripped = true; Struggles = 0; gripClock = 0f;
            return true;
        }

        /// Where the claw has it now: its feet hang at this height.
        internal void GripAt(float x, float depth, float height, float face)
        {
            if (!Gripped) return;
            body.x = Mathf.Clamp(x, minX, maxX); body.depth = depth; body.height = Mathf.Max(0f, height); facing = face;
        }

        /// The claw is open: it falls from where it hung (and nothing hits it for `safe` seconds).
        internal void Ungrip(float safe)
        {
            if (!Gripped) return;
            Gripped = false;
            invuln = Mathf.Max(invuln, safe);
            if (IsAlive && body.height > .05f) { State = PlayerState.Air; vz = 0f; airVx = 0f; }
        }

        void TickGrip()
        {
            var kb = keyboardEnabled ? Keyboard.current : null; var gp = keyboardEnabled ? Gamepad.current : null;
            if (keyboardEnabled && TouchPad.AnyDown || autoFirePress || autoMeleePress || autoDodgePress || autoJumpPress || autoBackHopPress || (kb != null && kb.anyKey.wasPressedThisFrame) ||
                (gp != null && (gp.buttonSouth.wasPressedThisFrame || gp.buttonEast.wasPressedThisFrame || gp.buttonWest.wasPressedThisFrame || gp.buttonNorth.wasPressedThisFrame))) Struggles++;
            autoFirePress = autoMeleePress = autoDodgePress = autoJumpPress = autoBackHopPress = false;
            ClearHeldAttack();
            gripClock += Time.deltaTime;
            if (!LiftPose(ClawHang, (int)(gripClock * 11f), true) && c.hurt) Frame(c.hurt, 0);
            Refresh();
        }
    }
}
