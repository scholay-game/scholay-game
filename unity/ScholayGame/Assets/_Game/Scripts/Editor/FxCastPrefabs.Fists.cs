// 牛犀犀's fists (主创 12-25: the white star and the white pinwheel go): the air a blow pushes out ahead of it, painted wisps of
// air-gust.png thrown the way the fist went, the dust its feet and its weight raise, and grit and stones off the floor. One for each of
// 推山's six rounds, each heavier than the last; fist-jab for the small blows before it. Nothing glows, nothing is round.
// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.BuildFists
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static partial class FxCastPrefabs
    {
        public static void BuildFists() { Fists(); AssetDatabase.SaveAssets(); Debug.Log("[FxCast] fist prefabs built"); }

        static readonly Color Stone = new Color32(150, 138, 128, 255);
        static P At(P p, float x, float y) { p.offset = new Vector2(x, y); return p; }
        static P Chunks(string name, int lo, int hi, float arc, float aim, float fast, float big, float at = 0f) => new P { name = name, sheet = "rubble", cell = 16, rows = 6, frames = 4, z = 2, turned = true,
            bursts = new[] { (at, lo, hi) }, arc = arc, aim = aim, radius = .12f, lifeMin = .3f, lifeMax = .55f, slow = fast * .35f, fast = fast, drag = 1.1f, fall = 1.5f, sizeMin = .5f, sizeMax = big, colour = Fade(Stone, Stone, Stone, .75f) };

        static void Fists()
        {
            var dusty = Fade(DustPale, Dust, DustDark, .15f);
            const float floor = -.7f;   // played at the fist, .7 up
            Make("fist-step", Low("dust", 1, 3, .26f, 60, 165, dusty), Grit(1, 3, 60, 150));
            Blown("fist-jab", new[] { new Wisp(9, .35f, 0f, 5f, 0f, .75f, .5f), new Wisp(16, .3f, .08f, 4.4f, .3f, .7f, .5f, .02f) }, At(Low("puff", 0, 2, .16f, 50, 0, Fade(Air, Air, DustPale, .1f)), .1f, 0f));
            // 1 the straight: one level stroke, curled at its head
            Blown("fist-1", new[] { new Wisp(8, .55f, .06f, 5.2f, 0f, 1f, .8f), new Wisp(16, .3f, -.16f, 4f, -.1f, .7f, .5f, .03f) }, At(Low("dust", 1, 3, .28f, 50, 170, dusty), -1.3f, floor));
            // 2 the elbow, driven down a little
            Blown("fist-2", new[] { new Wisp(5, .5f, .02f, 4.6f, -.5f, 1f, .85f), new Wisp(9, .4f, .22f, 5f, .2f, .8f, .6f, .02f) }, At(Low("dust", 2, 3, .32f, 60, 168, dusty), -1.1f, floor), At(Grit(2, 4, 60, 150), -1.1f, floor));
            // 3 the shoulder: a blunt lump of air
            Blown("fist-3", new[] { new Wisp(7, .5f, .1f, 4.2f, -.1f, 1f, .95f), new Wisp(2, .5f, -.15f, 5f, .1f, .9f, .7f, .02f), new Wisp(17, .7f, -.45f, 4.4f, -.1f, .7f, .5f, .05f) },
                At(Low("dust", 2, 4, .4f, 60, 20, dusty), -.2f, floor), At(Low("wake", 2, 3, .34f, 50, 168, dusty), -1.2f, floor), At(Grit(3, 6, 80, 40), -.2f, floor));
            // 4 the low sweep: the floor's dust goes with the fist
            Blown("fist-4", new[] { new Wisp(3, 1.15f, .1f, 5.2f, 0f, 1f, .85f), new Wisp(17, .7f, -.08f, 5f, -.1f, .9f, .7f, .03f) },
                At(Low("dust", 4, 6, .46f, 40, 10, dusty), .1f, -.35f), At(Grit(4, 8, 60, 28), .1f, -.35f), At(Chunks("stones", 1, 3, 50, 35, 4.2f, .8f), .2f, -.35f));
            // 5 the uppercut: up and away
            Blown("fist-5", new[] { new Wisp(10, .25f, .3f, 2.6f, 3.4f, 1f, .95f), new Wisp(1, .95f, .2f, 3.4f, 2.4f, .9f, .75f, .03f), new Wisp(13, -.75f, -.95f, -2f, .1f, .6f, .45f, .04f) },
                At(Low("dust", 4, 6, .44f, 90, 60, dusty), -.3f, floor - .4f), At(Grit(4, 8, 60, 65), -.2f, floor - .4f), At(Chunks("stones", 2, 4, 50, 62, 5f, .9f), 0f, floor - .4f));
            // 6 both palms: the wall of air, and the floor gives under the stance
            Blown("fist-6", new[] { new Wisp(0, .95f, .12f, 6.4f, 0f, 1f, 1f), new Wisp(2, .7f, -.3f, 6f, -.2f, 1f, .85f, .02f), new Wisp(4, .8f, .42f, 5.6f, .7f, .9f, .7f, .05f), new Wisp(11, .7f, -.5f, 4.6f, 0f, .9f, .6f, .07f) },
                At(Low("dust", 7, 10, .56f, 34, 8, dusty), -.1f, floor), At(Low("wake", 4, 6, .5f, 60, 166, dusty), -1.3f, floor), At(Haze("haze", 2, 4, .5f, dusty), .6f, floor + .1f),
                At(Grit(8, 14, 70, 35), 0f, floor), At(Chunks("stones", 5, 8, 60, 38, 6.4f, 1.1f), .1f, floor), At(Chunks("heel", 1, 3, 50, 140, 3.4f, .8f, .03f), -1.2f, floor));
            // 莲华, each played at the foot. 1 the low sweep: all of it along the floor
            Blown("lotus-1", new[] { new Wisp(3, .75f, .12f, 4.8f, .2f, 1f, .85f), new Wisp(17, .5f, -.05f, 5f, -.1f, .9f, .6f, .03f) },
                At(Low("dust", 4, 6, .42f, 40, 12, dusty), -.1f, -.15f), At(Low("trail", 2, 3, .3f, 40, 30, dusty, .02f), -.8f, -.15f), At(Grit(3, 7, 60, 30), 0f, -.15f));
            // 2 the knee: up, close to him
            Blown("lotus-2", new[] { new Wisp(10, .45f, .45f, 2f, 3.2f, 1f, .85f), new Wisp(15, .55f, .1f, 2.4f, 2.2f, .8f, .6f, .03f) }, At(Low("dust", 2, 4, .32f, 80, 60, dusty), -.3f, -.75f), At(Grit(2, 4, 60, 70), -.2f, -.75f));
            // 3 the spinning kick: a long stroke off the foot, and what the whirl leaves behind him
            Blown("lotus-3", new[] { new Wisp(0, .6f, .05f, 5.2f, .3f, 1f, .9f), new Wisp(5, .5f, -.25f, 5f, -.7f, .85f, .65f, .03f), new Wisp(14, -1.5f, .35f, -2.6f, .8f, .8f, .5f, .02f) });
            // 4 both hooves come down: dust to both sides, not alike, stones, the air pushed off along the floor
            Blown("lotus-4", new[] { new Wisp(2, 1.25f, .22f, 5.4f, .1f, 1f, .85f, .02f), new Wisp(17, 1.3f, .02f, 5f, -.1f, .9f, .6f, .05f), new Wisp(13, -1.1f, .15f, -3.4f, .1f, .9f, .6f, .04f) },
                At(Low("dust", 7, 10, .56f, 40, 14, dusty), .5f, 0f), At(Low("back", 4, 6, .5f, 46, 164, dusty), -.6f, 0f), At(Haze("haze", 2, 4, .5f, dusty), .2f, .15f),
                At(Grit(7, 12, 130, 80), .2f, 0f), At(Chunks("stones", 5, 8, 70, 48, 6.2f, 1.1f), .55f, 0f), At(Chunks("stones back", 2, 4, 50, 125, 4.6f, .9f, .02f), -.5f, 0f));
            // 掀天, three rounds, each heavier. What throws them up, played .7 up in front of him: the hook's one stroke, the horn's broad heave off the
            // floor, the two fists' pillar
            Blown("lift-up-1", new[] { new Wisp(10, .15f, .35f, 1.5f, 4.2f, 1f, .9f), new Wisp(15, .05f, 0f, 1f, 3f, .8f, .6f, .03f) }, At(Low("dust", 2, 4, .34f, 80, 70, dusty), -.2f, floor), At(Grit(3, 6, 60, 70), -.1f, floor));
            Blown("lift-up-2", new[] { new Wisp(1, .3f, .1f, 1.7f, 4.8f, 1f, .95f), new Wisp(10, .05f, .55f, .6f, 4.4f, .9f, .75f, .03f), new Wisp(17, .5f, -.6f, 4f, .3f, .8f, .55f, .02f) },
                At(Low("dust", 4, 6, .42f, 70, 60, dusty), .1f, floor), At(Grit(5, 9, 60, 72), .2f, floor), At(Chunks("stones", 2, 4, 44, 70, 5f, .9f), .2f, floor));
            Blown("lift-up-3", new[] { new Wisp(1, .1f, .15f, .9f, 5.4f, 1f, 1f), new Wisp(10, .5f, .4f, 1.6f, 5f, 1f, .8f, .02f), new Wisp(15, -.15f, .1f, .1f, 4.4f, .9f, .65f, .04f) },
                At(Low("dust", 5, 7, .46f, 90, 75, dusty), .1f, floor), At(Grit(6, 11, 60, 80), .1f, floor), At(Chunks("stones", 3, 5, 44, 78, 5.6f, 1f), .1f, floor));
            // how they come down, played on the floor in front of him
            for (int n = 1; n <= 3; n++)
            {
                float k = n - 1;
                var air = new System.Collections.Generic.List<Wisp> { new(17, .45f, .08f, 4.4f + .7f * k, -.1f, 1f, .75f + .1f * k, .02f), new(13, -.8f, .12f, -2.6f - .5f * k, .1f, .8f, .55f, .04f) };
                if (n > 1) air.Add(new Wisp(2, .5f, .26f, 5f, .5f, .9f, .75f, .03f));
                if (n > 2) air.Add(new Wisp(11, -.7f, .4f, -3.2f, 1f, .9f, .6f, .05f));
                Blown("lift-down-" + n, air.ToArray(), At(Low("dust", 4 + 2 * n, 6 + 3 * n, .38f + .08f * n, 40, 14, dusty), .1f, 0f), At(Low("back", 2 + n, 3 + 2 * n, .34f + .07f * n, 46, 164, dusty), -.4f, 0f), At(Haze("haze", n, 2 + n, .5f, dusty), 0f, .12f),
                    At(Grit(3 + 3 * n, 6 + 4 * n, 130, 78), 0f, 0f), At(Chunks("stones", 1 + 2 * n, 3 + 2 * n, 70, 52, 4.2f + 1.1f * k, .85f + .15f * k), .1f, 0f), At(Chunks("stones back", k > 0 ? 2 : 0, 1 + n, 50, 122, 3.4f + .6f * k, .8f, .02f), -.3f, 0f));
            }
            // 万犀. The long arm swung round: air dragged after it from low behind to far ahead, dust off the floor all along
            Blown("wan-arc", new[] { new Wisp(3, .35f, -.12f, 5.4f, .5f, 1f, 1f), new Wisp(0, .9f, .1f, 6.4f, .2f, 1f, .95f, .02f), new Wisp(5, .5f, .36f, 5f, .5f, .9f, .7f, .04f), new Wisp(17, .6f, -.55f, 5.4f, -.1f, 1f, .7f, .03f) },
                At(Low("dust", 7, 10, .52f, 36, 9, dusty), -.1f, floor), At(Low("wake", 3, 5, .42f, 60, 166, dusty), -1.3f, floor), At(Grit(7, 12, 60, 26), 0f, floor), At(Chunks("stones", 3, 6, 50, 32, 6f, 1f), .1f, floor));
            // the rush's last, both fists up and out
            Blown("wan-burst", new[] { new Wisp(1, .45f, .15f, 4f, 3.8f, 1f, 1f), new Wisp(0, .6f, -.15f, 6f, 1.4f, 1f, .85f, .02f), new Wisp(10, .15f, .4f, 2.4f, 4f, .9f, .7f, .04f) },
                At(Low("dust", 6, 9, .5f, 50, 24, dusty), -.3f, -1.05f), At(Low("wake", 3, 5, .44f, 60, 164, dusty), -1.3f, -1.05f), At(Grit(7, 12, 60, 48), -.1f, -1.05f), At(Chunks("stones", 4, 7, 50, 50, 6.4f, 1.1f), 0f, -1.05f));
            // the fist into the floor: it breaks, and dust stands up for the herd to come out of
            Blown("wan-floor", new[] { new Wisp(2, .8f, .3f, 6.4f, .2f, 1f, .95f, .02f), new Wisp(17, .8f, .04f, 6f, -.1f, 1f, .8f, .04f), new Wisp(11, -1f, .35f, -4f, .6f, .9f, .65f, .04f), new Wisp(1, 1f, .6f, 2.4f, 3.6f, .9f, .7f, .03f) },
                At(Low("dust", 12, 16, .7f, 60, 24, dusty), .2f, 0f), At(Low("back", 6, 9, .56f, 50, 160, dusty), -.6f, 0f), At(Haze("haze", 5, 8, .7f, dusty), .3f, .25f),
                At(Grit(14, 22, 130, 78), .1f, 0f), At(Chunks("stones", 9, 13, 80, 52, 7.4f, 1.3f), .2f, 0f), At(Chunks("stones back", 3, 6, 50, 122, 5f, 1f, .02f), -.4f, 0f));
            // what each of the herd kicks up behind it
            Make("wan-herd", Low("dust", 3, 5, .46f, 70, 160, dusty), Haze("haze", 0, 2, .4f, dusty), Grit(3, 6, 60, 140), Chunks("stones", 0, 2, 50, 130, 3.6f, .8f));
            // the breath before: dust off the floor drawn round the feet, a strand or two of air
            var ring = Low("dust", 0, 0, .28f, 200, 90, dusty); ring.bursts = null; ring.loop = true; ring.duration = 1f; ring.rate = 13; ring.radius = .75f; ring.thickness = .3f; ring.slow = .1f; ring.fast = .5f; ring.radial = -1.1f; ring.fall = -.06f;
            var grains = Grit(0, 0, 160, 90); grains.bursts = null; grains.loop = true; grains.duration = 1f; grains.rate = 16; grains.radius = .7f; grains.slow = .5f; grains.fast = 1.6f; grains.fall = .15f; grains.lifeMax = .6f;
            Make("fist-gather", ring, grains);
        }
    }
}
