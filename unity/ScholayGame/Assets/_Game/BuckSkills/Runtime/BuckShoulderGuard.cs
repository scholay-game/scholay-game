using UnityEngine;

namespace ScholayGame
{
    /// 铁山靠's guard, 沉肩架臂 (长按 K, PlayerController.Catch): he steps out and folds his arms behind the lowered shoulder,
    /// swells and settles while K stays down, and is shoved back on his heels by a blow he takes in it (硬扛). Pictures only.
    public partial class BuckSkillCombat
    {
        LayeredClip guardIn, guardHold, guardJolt;
        float guardAt = float.NegativeInfinity, joltAt = float.NegativeInfinity;
        int blowsSeen;

        internal (LayeredClip clip, int frame)? ShoulderGuard(float held)
        {
            guardIn ??= p.assets.Clip("gorilla-shoulder-guard"); guardHold ??= p.assets.Clip("gorilla-shoulder-hold"); guardJolt ??= p.assets.Clip("gorilla-shoulder-jolt");
            if (!guardIn || !guardHold || !guardJolt) return null;
            if (Time.time - guardAt > .2f) { blowsSeen = p.TankedBlows; joltAt = float.NegativeInfinity; }   // a new stance
            guardAt = Time.time;
            if (p.TankedBlows != blowsSeen) { blowsSeen = p.TankedBlows; joltAt = Time.time; }
            float shoved = Time.time - joltAt, stepped = guardIn.FrameStart(guardIn.FrameCount), back = guardJolt.FrameStart(guardJolt.FrameCount);
            if (shoved < back) return (guardJolt, guardJolt.FrameAt(shoved));
            if (held < stepped) return (guardIn, guardIn.FrameAt(held));
            return (guardHold, guardHold.FrameAt(Mathf.Repeat(Mathf.Min(held - stepped, shoved - back), guardHold.FrameStart(guardHold.FrameCount))));   // from the settled drawing, after the step in as after a shove
        }

        /// Let go out of the guard: the charge's first drawing stands upright, so the low one stays until he steps out.
        bool FromGuard => meleeMove == MeleeMove.Shoulder && meleeFrame == 0 && guardIn && Time.time - meleeClock - guardAt < .2f;
    }
}
