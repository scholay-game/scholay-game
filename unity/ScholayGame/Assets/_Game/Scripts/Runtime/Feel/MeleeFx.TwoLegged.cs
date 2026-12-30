using UnityEngine;

namespace ScholayGame
{
    /// The K blows of 雅美's two bodies on two legs (主创 12-24 「别太夸张」; 12-25). 螳螂忍者's hooked claws leave a short bent cut, the library's
    /// (FxLib claw-*) in the colour of its shell; 白鹤镖客's legs leave no blade light, only air, painted wisps thrown by Unity's
    /// particles (FxCastPrefabs.TwoLegged). No two sides alike, no glow. Drawn on every machine from the one swing, like the others.
    internal sealed partial class MeleeFx
    {
        /// Swing.stage of 接招 let go, after the four of the chain.
        internal const int LetGoStage = 4;
        static readonly Color Shell = new Color32(234, 222, 202, 225), Low = new Color32(206, 188, 164, 215);

        static void TwoLegged(Swing s)
        {
            float f = s.facing < 0 ? -1f : 1f, k = s.growth > 0f ? s.growth : 1f;
            Color Dyed(Color c) => s.tint.a > 0f ? Color.Lerp(c, s.tint, .7f) : c;
            // widths are the clips' own, so that their pixels are as big as the particles'. ahead and up from the feet; the clips were drawn cutting to the right
            void Cut(string clip, float ahead, float up, float width, float angle, float seconds, Color ink, int first = 0, float drift = .5f, int over = 0) =>
                FxClip.Play(clip, s.origin + new Vector3(ahead * f, up), s.order + over, width: width * k, angle: angle * f, flip: f < 0f, tint: Dyed(ink), seconds: seconds, first: first,
                    fade: .05f, velocity: new Vector2(drift * f, 0f));
            void Blow(string name, float ahead, float up) =>
                FxBurst.Play(name, s.origin + new Vector3(ahead * f, up), s.order, left: f < 0f, tint: s.tint.a > 0f ? s.tint : null);

            if (s.style == MeleeStyle.CraneLeg)
            {
                if (s.air) Blow("crane-kick-air", .7f, .55f);
                else switch (s.stage)
                {
                    case 0: Blow("crane-kick-low", .75f, .35f); break;
                    case 1: Blow("crane-kick-level", .85f, .95f); break;
                    case 2: Blow("crane-kick-high", .75f, 1.25f); break;
                    case 3: Blow("crane-stomp", .8f, .1f); break;
                    default: Blow("crane-dive", 0f, .1f); break;
                }
                return;
            }
            if (s.air) { Cut("claw-reap", .75f, .7f, 1.36f, -38f, .24f, Shell); return; }
            switch (s.stage)
            {
                case 0: Cut("claw-reap", .95f, 1.15f, 1.36f, -8f, .24f, Shell); break;
                case 1: Cut("claw-low", .85f, .38f, 1.96f, 0f, .24f, Shell); break;
                case 2: Cut("claw-sweep", .5f, .22f, 1.68f, 0f, .26f, Low, drift: 0f); Blow("mantis-scuff", .8f, .05f); break;
                case 3:   // both claws apart: the far one is the smaller and a moment behind
                    Cut("claw-reap", 1.05f, .95f, 1.36f, -20f, .26f, Shell, first: 1, drift: .9f);
                    Cut("claw-reap", .1f, 1.2f, 1.36f, 128f, .3f, Low, drift: -.5f, over: -9);
                    break;
                default:
                    // it springs back at once: the cut is whole from its first moment, and by the claw
                    Cut("claw-low", .5f, .4f, 1.96f, 4f, .22f, Shell, first: 1, drift: -1.2f); Blow("mantis-lunge", -.1f, .05f);
                    break;
            }
        }

        static void TwoLeggedContact(MeleeStyle style, Vector3 point, float facing, bool heavy, int order, float grow)
        {
            bool left = facing < 0f;
            if (style == MeleeStyle.CraneLeg) { FxBurst.Play(heavy ? "crane-touch-l" : "crane-touch", point, order, left: left); return; }
            FxClip.Play("claw-marks", point, order, width: .8f * grow, angle: Random.Range(-24f, 18f), flip: left, tint: Shell, seconds: heavy ? .3f : .22f);
            FxBurst.Play("star-hit", point, order + 1, left: left);
        }
    }
}
