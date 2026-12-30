using UnityEngine;

namespace ScholayGame
{
    /// What a hero does with the rod, its back to the camera and the water in front of it.
    internal enum FishAct
    {
        Turn,    // out with the rod and round to the water; only once, when the hero starts
        Throw,   // back over the shoulder and out; from Wait's pose to Wait's pose, so every further cast begins here
        Wait,    // loops
        Nibble,  // a false bite: the rod's tip dips, an ear twitches; back in Wait's pose
        Miss,    // an empty pull, the rod straight; back in Wait's pose
        Bite,    // the start, then its last frames loop until the key comes
        Lift,    // both hands up, the rod bending; ends in Fight's first frame
        Fight,   // loops
        Land,    // low, then both hands overhead: the fish flies over the hero and lands behind it; back in Wait's pose
        ReelIn,  // Turn played backwards: round to the side view again and the rod away
    }

    /// The hero's part in 钓鱼. The game sets Fishing, shows each act by its own clock (FishPose) and hangs the line from
    /// FishTip. The clips go by name (牛犀犀: rhino-schoolbag-fish-wait, ...), so a co-op guest sees them from the host's
    /// snapshots; the rod is painted into their frames and its tip is measured in each one (baked_muzzle in the clip's json).
    public partial class PlayerController
    {
        internal const int FishReleaseFrame = 4,  // Throw: the rod is down and the float flies
                           FishOutFrame = 4,      // Land: the fish leaves the water
                           FishOverFrame = 6,     // Land: the rod is past the head and lets the fish fly
                           FishBiteLoop = 2;      // Bite: the loop starts here

        /// The hero is fishing: it takes no input and shows what FishPose says.
        internal bool Fishing { get; private set; }

        LayeredClip FishClip(FishAct act) => LiftClip(act switch
        {
            FishAct.Turn or FishAct.ReelIn => "fish-turn",
            FishAct.Throw => "fish-throw",
            FishAct.Wait => "fish-wait",
            FishAct.Nibble => "fish-nibble",
            FishAct.Miss => "fish-miss",
            FishAct.Bite => "fish-bite",
            FishAct.Lift => "fish-lift",
            FishAct.Land => "fish-land",
            _ => "fish-fight",
        });

        /// False when this hero has no fishing clips yet (it then keeps its side view).
        internal bool BeginFishing()
        {
            if (!FishClip(FishAct.Turn) || !IsAlive) return false;
            GetOffForLift();   // down from a car, out of a form or an aim
            return Fishing = true;
        }

        internal void EndFishing()
        {
            if (!Fishing) return;
            Fishing = false;
            if (IsAlive && c.idle) anim.Play(c.idle, true, false, true);
        }

        /// How long the act takes; a looping one: once round.
        internal float FishSeconds(FishAct act)
        {
            var clip = FishClip(act);
            return clip ? clip.FrameStart(clip.FrameCount) : 0f;
        }

        /// Seconds into the act at which `frame` begins (FishReleaseFrame, FishOutFrame, FishOverFrame).
        internal float FishMoment(FishAct act, int frame) => FishClip(act) is { } clip ? clip.FrameStart(frame) : 0f;

        /// Show `act` as it stands `seconds` after it began.
        internal void FishPose(FishAct act, float seconds)
        {
            var clip = FishClip(act);
            if (!clip) return;
            float whole = clip.FrameStart(clip.FrameCount), start = clip.FrameStart(FishBiteLoop);
            int frame = clip.FrameAt(act switch
            {
                FishAct.Wait or FishAct.Fight => Mathf.Repeat(seconds, whole),
                FishAct.Bite when seconds >= whole => start + Mathf.Repeat(seconds - whole, whole - start),
                FishAct.ReelIn => Mathf.Max(0f, whole - .001f - seconds),
                _ => seconds,
            });
            gesture = null;
            showWeapon = Armed = false;
            Frame(clip, frame);
        }

        /// The rod's tip in the frame on screen: where the line hangs.
        internal Vector3 FishTip
        {
            get
            {   // the clip is drawn smaller toward the wall, but only just before rendering (DepthScaleDriver)
                return FishTipOf(view, body) ?? Center;
            }
        }

        /// The same of any drawn hero, a guest's copy of one too; null while its frame has no rod.
        internal static Vector3? FishTipOf(LayeredCharacterView view, DepthBody body)
        {
            if (!view || !body || !view.clip || !view.clip.id.Contains("-fish-") || view.MuzzleWorld() is not { } tip) return null;
            var foot = body.transform.position;
            return foot + (tip - foot) * (body.scaled ? 1f : DepthBody.Scale(body.depth));
        }

        internal void FaceWater(float side) => facing = side < 0f ? -1f : 1f;
    }
}
