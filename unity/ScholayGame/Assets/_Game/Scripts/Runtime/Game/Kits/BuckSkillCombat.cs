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
        internal void Bind(PlayerController player) { p = player; Active = true; keptRead = false; }
        internal void ClearActions()
        {
            ReleasePracticeInput();
            ResetMelee();
            ResetFumbo();
            flamePatches.Clear();   // 喷火器's fire on the floor goes out with him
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
            if (!CanCastSkill || WornArmor && route is 2 or 3) return false;   // no guns in the two armours
            DropHeavy();
            if (RangedBusy) CancelRangedSkill();
            p.CancelRangedInput();
            ReleaseRigTrigger();
            return route < 2 ? CastFumbo(id) : route < 4 ? CastRanged(id) : TryStartMelee(id);
        }

        internal void ClearHeld()
        {
            guardFireHeld = false;
            ReleaseRigTrigger();
            if (CanSwitchRanged && RangedSkillId != "flamethrower") CancelRangedSkill();   // 喷火器 is not held (Ub, 12-21)
        }

        internal bool FireEdge(bool pressed)
        {
            if (MeleeActive) { guardFireHeld = pressed; return true; }
            guardFireHeld = false;
            return ConsumeRangedFire(pressed) || RigFireEdge(pressed) || ArmorFireEdge(pressed);
        }

        internal bool Advance(float dt, bool backHop, bool held, bool melee)
        {
            if (!p.IsAlive) { ForgetArmor(); ClearActions(); return false; }
            TickFumbo(dt);
            TickMelee(dt, held || guardFireHeld, melee);
            TickRanged(dt);
            return MeleeActive || BlockRangedControl(backHop);
        }

        internal bool Pose(out LayeredClip clip, out int frame) =>
            WornMovePose(out clip, out frame) || MeleePose(out clip, out frame) || RangedPose(out clip, out frame) || FumboPose(out clip, out frame)
            || RollPose(out clip, out frame);
    }
}
