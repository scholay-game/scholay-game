using UnityEngine;

namespace ScholayGame
{
    /// The hero's part in 云梯 and 飞爪 (SkyLift): on the rope or in the claw the lift says which frame it shows; once it is
    /// back on its feet the rest of the landing plays as a gesture, which any input cuts short. The clips go by name
    /// (牛犀犀: rhino-schoolbag-ladder-climb, ...), so a co-op guest sees them from the host's snapshots. A hero without
    /// them keeps the pose it has.
    public partial class PlayerController
    {
        internal const string LadderClimb = "ladder-climb", LadderMount = "ladder-mount", LadderLand = "ladder-land",
            ClawGrab = "claw-grab", ClawHang = "claw-hang", ClawThrown = "claw-thrown";

        LayeredClip LiftClip(string name) => assets && Def != null ? LiftClip(assets, Def, name) : null;
        internal static LayeredClip LiftClip(GameAssets assets, CharacterDef def, string name) => assets.Clip($"{def.id}-{def.weaponId}-{name}", $"{def.id}-{name}");

        /// Through a door alone, into another room than the party's or back (co-op): what it called does not stay behind.
        internal void LeaveRoom()
        {
            PartSaddle();
            CancelSkillWindup();   // or the summon it was calling would come out in the room it has left
            Kit?.LeaveRoom();
            RhinoMachines.LeaveRoom(this);   // before it is moved, or getting off would put it back beside the car
        }

        /// Before the ladder takes it out of the room: down from a car, back out of a form or an aim.
        internal void GetOffForLift()
        {
            PartSaddle();
            RhinoMachines.LeaveSeat(this);
            if (Kit != null && (Kit.Concealed || Kit.OccupiesControls || Kit.Rooted || RhinoMachines.OnVehicle(this))) { Kit.Exit(); Kit.Enter(); }
            CancelRangedInput();
            ClearHeldAttack();
        }

        /// Show one frame of a lift clip; a looping one wraps. False when this hero has no such clip.
        internal bool LiftPose(string name, int frame, bool loop = false)
        {
            var clip = LiftClip(name);
            if (!clip) return false;
            gesture = null;
            showWeapon = Armed = false;
            if (Suit is { } suit && suit && suit.FumboArmor != null && suit.Pose(out var worn, out int now)) Frame(worn, now);   // 巴克 in an armour keeps it on
            else Frame(clip, loop ? (int)Mathf.Repeat(frame, clip.FrameCount) : frame);
            return true;
        }

        /// The ladder or the claw has let go: the clip runs on from `frame`, and the hero may already move.
        internal void LiftRelease(string name, int frame)
        {
            var clip = LiftClip(name);
            if (clip && IsAlive && State == PlayerState.Free)
            {
                gesture = clip;
                gestureRequestedAt = Time.time;
                anim.Play(clip, false, false, true, frame);
            }
            else if (IsAlive && c.idle) anim.Play(c.idle, true, false, true);
        }

        /// The claw is on its way: the fall goes on to its last frame (the hero takes no other update while it is held).
        internal void LiftFall(float dt)
        {
            if (!c.death) return;
            if (anim.Clip != c.death) Frame(c.death, c.death.FrameCount - 1);   // a co-op hero that was crawling lies down
            else anim.Tick(dt, 1.35f);
        }
    }
}
