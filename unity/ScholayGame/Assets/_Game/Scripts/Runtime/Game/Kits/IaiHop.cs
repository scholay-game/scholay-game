using UnityEngine;

namespace ScholayGame
{
    /// J+L 居合 (0.2.0 M3): every 居合 hops back a small step as it fires, shorter and lower than the L back-hop (about
    /// six tenths: Retreat back and Lift high, against the back-hop's 3.2 and .48). The clips play in place
    /// (game-assets/<clip>.json `m3.step_back`); the kit makes one of these when the move starts and calls Tick with the
    /// seconds since then, and this moves the hero back over the clip's step frames and lifts it over its hop frames.
    internal sealed class IaiHop
    {
        internal static float Retreat = 1.9f, Lift = .29f;

        readonly PlayerController hero;
        readonly float face, stepFrom, stepTo, hopFrom, hopTo, retreat, lift;
        float back;

        /// `step` and `hop` are the clip's first and last frames of the step back and of the hop (both inclusive).
        /// Another move's hop back (侧身挑弓) passes its own distance and height.
        internal IaiHop(PlayerController hero, LayeredClip clip, Vector2Int step, Vector2Int hop, float retreat = -1f, float lift = -1f)
        {
            this.hero = hero;
            face = hero.Facing;
            this.retreat = retreat >= 0f ? retreat : Retreat;
            this.lift = lift >= 0f ? lift : Lift;
            stepFrom = clip ? clip.FrameStart(step.x) : 0f;
            stepTo = clip ? clip.FrameStart(step.y + 1) : .3f;
            hopFrom = clip ? clip.FrameStart(hop.x) : 0f;
            hopTo = clip ? clip.FrameStart(hop.y + 1) : .3f;
        }

        /// How far back the hero has gone so far.
        internal float Back => back;

        internal void Tick(float seconds)
        {
            float next = retreat * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(stepFrom, stepTo, seconds));
            hero.Body.x = Mathf.Clamp(hero.Body.x - face * (next - back), hero.minX, hero.maxX);
            back = next;
            float u = Mathf.InverseLerp(hopFrom, hopTo, seconds);
            hero.Body.height = u > 0f && u < 1f ? lift * 4f * u * (1f - u) : 0f;
        }

        /// The move played to its end: the whole step back and on the floor. A move driven frame by frame stops ticking
        /// at its last frame before the end, which on a slow frame can fall short of the step's last frame.
        internal void Finish() => Tick(float.MaxValue);

        /// The move ended early (a hit, a cancel): back on the floor where it stands.
        internal void Land() => hero.Body.height = 0f;
    }
}
