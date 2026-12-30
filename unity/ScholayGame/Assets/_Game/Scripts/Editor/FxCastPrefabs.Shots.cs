// 雅美's arrow, the mantis's shuriken and the crane's feathered dart (主创 12-25: ready-made pictures, everything round them by the engine's
// particles). For each: the thin tail it leaves in the air, and the hit. Game side: Runtime/Feel/ShotTrail.cs.
// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.BuildShots
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static partial class FxCastPrefabs
    {
        static readonly Color Leaf = new Color32(168, 232, 190, 255), Moss = new Color32(60, 134, 110, 255), Pale = new Color32(240, 255, 244, 255);
        static readonly Color Steel = new Color32(158, 180, 214, 255), Blued = new Color32(62, 76, 122, 255);
        static readonly Color Sky = new Color32(176, 196, 218, 255), Slate = new Color32(74, 84, 110, 255);

        public static void BuildShots() { Shots(); AssetDatabase.SaveAssets(); Debug.Log("[FxCast] shot prefabs built"); }

        /// They are arrows and thrown blades, not spells (主创 12-25 「别太夸张」): a thin tail of broken air, and at the hit a few sparks, chips or
        /// one feather beside the sparks every hit has. No glowing middle, no puff, no burst at the hand.
        static void Shots()
        {
            Make("arrow-wake", Breath(1f, Fade(Leaf, Leaf, Moss, .3f)), Curls(.9f, Fade(Leaf, Moss, Moss)));
            Make("star-wake", Breath(.8f, Fade(Steel, Steel, Blued, .3f)), Curls(1.3f, Fade(Steel, Blued, Blued)));
            Make("plume-wake", Breath(1f, Fade(Sky, Sky, Slate, .3f)), Curls(.9f, Fade(Sky, Slate, Slate)));
            var chips = Chunks("splinters", "splinter", 4, 2, 4, .6f, 120, 150); chips.sizeMin = .4f; chips.sizeMax = .7f;
            Make("arrow-hit", chips);
            Make("star-hit", Back(2, 5, Fade(White, Steel, Blued)));
            Make("plume-hit", Feathers(1, 2));
            // the bow drawn: a few motes that come in to the arrowhead, no ball of light (ChargeFeedback, hers only)
            Make("draw-hold", new P { name = "in", loop = true, duration = 1f, rate = 11, radius = .34f, thickness = .5f, lifeMin = .22f, lifeMax = .42f, radial = -1.1f, orbit = 1.6f, noise = .8f, trail = .35f, trailWidth = .5f,
                sizeMin = .4f, sizeMax = .8f, colour = Fade(Moss, Leaf, Pale), size = Shrink(.4f) });
        }

        static P Breath(float k, Gradient ink) => new P { name = "breath", sheet = "puff", cell = 32, rows = 6, frames = 6, turned = true, loop = true, duration = 1f, perUnit = 11f, radius = .012f * k,
            lifeMin = .05f, lifeMax = .17f, slow = 0f, fast = .5f, drag = 2f, noise = 1.4f, noiseFrequency = 1.2f, sizeMin = .04f * k, sizeMax = .1f * k, colour = ink, size = Shrink(.15f) };
        static P Curls(float perUnit, Gradient ink) => new P { name = "curls", z = 1, loop = true, duration = 1f, perUnit = perUnit, radius = .04f, lifeMin = .1f, lifeMax = .26f, slow = .3f, fast = 1.1f,
            drag = 1.8f, noise = 1.8f, trail = .5f, trailWidth = .5f, sizeMin = .4f, sizeMax = .7f, colour = ink, size = Shrink(.2f) };
        static P Feathers(int lo, int hi) => new P { name = "feathers", sheet = "feather", cell = 16, rows = 6, frames = 4, z = 2, bursts = new[] { (0f, lo, hi) }, arc = 200, radius = .08f, lifeMin = .45f, lifeMax = .9f,
            slow = .3f, fast = 1.6f, drag = 3f, fall = .22f, noise = 1f, noiseFrequency = .6f, sizeMin = .7f, sizeMax = 1f, colour = Fade(White, White, White, .75f) };
        static P Back(int lo, int hi, Gradient ink) => new P { name = "back", z = 1, bursts = new[] { (0f, lo, hi) }, arc = 130, aim = 180, lifeMin = .1f, lifeMax = .28f, slow = 1f, fast = 3.6f, drag = 2.4f, fall = 1f, noise = .9f, trail = .25f, trailWidth = .5f,
            sizeMin = .4f, sizeMax = .8f, colour = ink, size = Shrink(.3f) };
    }
}
