using UnityEngine;

namespace ScholayGame
{
    /// 巴克's heavy weapons as he handles them (order 18, 主创 12-25): the iron crocodile that breathes fire, the twin rails and the four-tube launcher. Out from behind his back and
    /// braced within the set-up, held through what it does to him, put away; a back hop takes the crocodile along. Drawn only: when it burns, when it
    /// fires and whom it reaches are BuckRangedCombat's, reckoned from the same place as ever. Fire and lightning are the engine's (BuckHeavyFx) and
    /// leave from the point the picture gives for each frame (LayeredClip.bakedMuzzle; of the rails also the near end of the gap, bakedMuzzleLower).
    public sealed partial class BuckSkillCombat
    {
        LayeredClip heavyDraw, heavyHold, heavyOff, heavyHop;
        string heavyId;
        float heavyShutAt = float.PositiveInfinity;
        int heavyShots;
        bool heavyHopped;
        BuckRocket.Flight volley;
        int rocketsOut;

        static bool IsHeavy(string id) => id is "flamethrower" or "rail-cannon" or "science-cannon";
        static float HeavySetup(string id) => id == "science-cannon" ? .48f : UbSetup;

        /// The three seconds in beats of .06 s: thrown back, his weight against it, low again; the second time he is held back longer, the third he gives less.
        static readonly int[] FlameBeats = {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            1, 2, 3, 4, 5, 4, 3, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            0, 1, 6, 7, 8, 9, 10, 11, 12, 11, 12, 13, 14 };

        /// It crawls between the rails themselves: no swirl of sparks at the muzzle as for a held shot (PlayerController.ChargeLook).
        internal bool RailCharging => RangedSkillId == "rail-cannon";
        bool HeavyDrawn => IsHeavy(RangedSkillId) && heavyId == RangedSkillId && heavyDraw && heavyHold;

        void TakeOutHeavy(string id)
        {
            string name = id switch { "flamethrower" => "gorilla-croc", "rail-cannon" => "gorilla-twin", _ => "gorilla-quad" };
            heavyId = id; heavyShutAt = float.PositiveInfinity;
            heavyDraw = p.assets.Clip(name + "-draw"); heavyHold = p.assets.Clip(name + (id == "flamethrower" ? "-spray" : "-fire"));
            heavyOff = p.assets.Clip(name + "-off"); heavyHop = p.assets.Clip(name + "-hop");
        }

        void HeavyPose(out LayeredClip clip, out int frame)
        {
            if (RangedRounds == 0)
            {
                clip = heavyDraw;
                frame = Mathf.Min(clip.FrameCount - 1, clip.FrameAt(RangedElapsed / HeavySetup(RangedSkillId) * clip.FrameStart(clip.FrameCount)));
                return;
            }
            clip = heavyHold;
            frame = RangedSkillId == "flamethrower"
                ? FlameBeats[Mathf.Clamp((int)((RangedElapsed - UbSetup) * FlameBeats.Length / FlameSeconds), 0, FlameBeats.Length - 1)]
                : clip.FrameAt(RangedElapsed - HeavySetup(RangedSkillId));
            frame = Mathf.Clamp(frame, 0, clip.FrameCount - 1);
        }

        /// Where on the picture he is drawn with it leaves; near: the end of the rails' gap by the coils, the nozzles at the back of the launcher.
        Vector3 HeavyMouth(bool near = false)
        {
            HeavyPose(out var clip, out int frame);
            var points = near && clip.bakedMuzzleLower?.Length == clip.FrameCount ? clip.bakedMuzzleLower : clip.HasBakedWeapon ? clip.bakedMuzzle : null;
            Vector2 at = points != null ? points[frame] : new Vector2(.7f, .75f);
            var scale = p.View.transform.lossyScale;
            return Floor.Point(p.X + rangedFacing * at.x * Mathf.Abs(scale.x), p.Depth, p.Body.height + at.y * Mathf.Abs(scale.y));
        }

        void TickHeavy(float dt)
        {
            if (RangedSkillId == "flamethrower")
            {
                if (HeavyDrawn && RangedRounds == 0) BuckHeavyFx.Throat(p, HeavyMouth(), rangedFacing, RangedElapsed, dt);
                return;
            }
            if (RangedSkillId == "science-cannon")
            {   // one tube after the other; knocked out of it, the rest stay in
                float since = RangedElapsed - rangedNext;
                for (; RangedRounds > 0 && rocketsOut < BuckRocket.Count && since >= BuckRocket.Leaves[rocketsOut]; rocketsOut++)
                {
                    var mouth = HeavyDrawn ? HeavyMouth() : Muzzle(rangedFacing, 2);
                    GameAudio.Action(GameAudio.Cue.RocketFly, p.X, 1f + .04f * rocketsOut);
                    BuckRocket.Fly(volley, rocketsOut, mouth, rangedFacing, p.Body.SortingOrder + 9);
                    BuckHeavyFx.Away(p, mouth, HeavyDrawn ? HeavyMouth(true) : p.Center, rangedFacing, rocketsOut);
                }
                if (HeavyDrawn && RangedRounds > 0) BuckHeavyFx.Tubes(p, HeavyMouth(), rangedFacing, since, dt);
                return;
            }
            if (RangedRounds == 0) BuckHeavyFx.Charge(p, HeavyDrawn ? HeavyMouth(true) : Muzzle(rangedFacing, 2), rangedFacing, RangedElapsed, dt, rangedNext);
            else if (HeavyDrawn) BuckHeavyFx.Cool(p, HeavyMouth(true), rangedFacing, RangedElapsed - rangedNext, dt);
        }

        /// It has done its work, or a back hop broke it off: he still has it in his hands.
        void ShutHeavy()
        {
            if (!HeavyDrawn || !p) return;
            if (RangedSkillId == "flamethrower" && RangedRounds > 0) BuckHeavyFx.Shut(p, HeavyMouth(), rangedFacing);
            if (!heavyOff || p.State != PlayerState.Free || RangedRounds == 0 && RangedElapsed < .2f) return;
            heavyShutAt = Time.time; heavyShots = p.ShotsFired; heavyHopped = false;
        }

        bool Busy(int shots) => p.Moving || MeleeActive || actionClip != null || armor != null || p.ShotsFired != shots || p.RangedChargeProgress > 0f || p.InCatchStance || p.CastingSkill != null;

        /// Shut and away with it, after the hop if he hops with it. The first thing he does ends it for good.
        bool PuttingHeavyAway(out LayeredClip clip, out int frame)
        {
            clip = null; frame = 0;
            if (heavyShutAt > 1e9f) return false;
            float hop = p.BackHopAge, t = Time.time - heavyShutAt, squat = heavyHopped ? .13f : 0f;
            if (hop >= 0f && heavyHop && !Busy(heavyShots) && (heavyHopped || t < .3f))
            {   // held through the whole hop; down again it goes on from there
                heavyHopped = true; heavyShutAt = Time.time;
                clip = heavyHop; frame = PlayerController.BackHopFrame(hop, clip.FrameCount);
                return true;
            }
            if (p.State != PlayerState.Free || Busy(heavyShots) || t - squat >= heavyOff.FrameStart(heavyOff.FrameCount)) { heavyShutAt = float.PositiveInfinity; return false; }
            if (heavyHopped && t < squat)
            {
                clip = heavyHop; frame = Mathf.Min(clip.FrameCount - 1, 8 + (int)(t / .065f));
                return true;
            }
            clip = heavyOff; frame = Mathf.Min(clip.FrameCount - 1, clip.FrameAt(t - squat));
            return true;
        }
    }
}
