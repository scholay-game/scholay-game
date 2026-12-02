using UnityEngine;

namespace ScholayGame
{
    [DisallowMultipleComponent]
    public sealed partial class BuckSkillCombat : MonoBehaviour
    {
        internal PlayerController p;
        internal bool Active { get; private set; }
        internal bool CanCastSkill => Active && !MeleeActive && (!RangedBusy || CanSwitchRanged);
        internal int Slot { get; set; } = -1;
        bool guardFireHeld;
        internal void Bind(PlayerController player) { p = player; Active = true; }
        internal void ClearActions()
        {
            ReleasePracticeInput();
            ResetMelee();
            ResetFumbo();
        }
        internal void ReleasePracticeInput()
        {
            guardFireHeld = false;
            ReleaseRigTrigger();
            Slot = -1;
            CancelRangedSkill();
            EndMelee();
        }
        internal void Unbind() { if (Active) ClearActions(); Active = false; }

        internal bool Cast(int route, string id)
        {
            if (!CanCastSkill) return false;
            if (RangedBusy) CancelRangedSkill();
            p.CancelRangedInput();
            ReleaseRigTrigger();
            return route < 2 ? CastFumbo(id) : route < 4 ? CastRanged(id) : TryStartMelee(id);
        }

        internal void ClearHeld()
        {
            guardFireHeld = false;
            ReleaseRigTrigger();
            if (CanSwitchRanged) CancelRangedSkill();
        }

        internal bool FireEdge(bool pressed)
        {
            if (MeleeActive) { guardFireHeld = pressed; return true; }
            guardFireHeld = false;
            return ConsumeRangedFire(pressed) || RigFireEdge(pressed);
        }

        internal bool Advance(float dt, bool backHop, bool held, bool melee)
        {
            if (!p.IsAlive) { ClearActions(); return false; }
            TickFumbo(dt);
            TickMelee(dt, held || guardFireHeld, melee);
            TickRanged(dt);
            return MeleeActive || BlockRangedControl(backHop);
        }

        internal bool Pose(out LayeredClip clip, out int frame) =>
            MeleePose(out clip, out frame) || RangedPose(out clip, out frame) || FumboPose(out clip, out frame);
    }
}
