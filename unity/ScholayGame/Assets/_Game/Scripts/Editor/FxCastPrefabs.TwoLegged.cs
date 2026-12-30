// What 雅美's two bodies on two legs stir up (主创 12-24 「别太夸张」, 12-25): the wind of 白鹤镖客's kicks, the dust each of them lands in,
// what goes on stirring round their feet in 接招 and flies when they let go. The wisps are the painted ones of her ground wave
// (air-gust.png, scripts/cut_air.py), each thrown the way it was painted; the rest is dust, grit and a feather. Nothing glows.
// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.BuildTwoLegged
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static partial class FxCastPrefabs
    {
        public static void BuildTwoLegged() { TwoLegged(); AssetDatabase.SaveAssets(); Debug.Log("[FxCast] two-legged prefabs built"); }

        /// One wisp of air-gust.png: its row, where its middle starts, the way it goes (units a second), how often it is there.
        readonly struct Wisp
        {
            public readonly int row; public readonly Vector2 at, way; public readonly float chance, ink, wait;
            public Wisp(int row, float x, float y, float dx, float dy, float chance = 1f, float ink = .85f, float wait = 0f) { this.row = row; at = new Vector2(x, y); way = new Vector2(dx, dy); this.chance = chance; this.ink = ink; this.wait = wait; }
        }

        static readonly Color Air = new Color32(226, 230, 232, 255);

        static void TwoLegged()
        {
            var dusty = Fade(DustPale, Dust, DustDark, .15f);
            // the crane: one stroke of air along the leg, now and then a second
            Blown("crane-kick-low", new[] { new Wisp(16, .1f, .1f, 4.5f, .5f), new Wisp(17, .2f, -.12f, 5f, -.6f, .7f, .6f, .03f) }, Low("dust", 1, 3, .3f, 60, 20, dusty));
            Blown("crane-kick-level", new[] { new Wisp(9, .05f, 0f, 5.5f, -.1f), new Wisp(16, .1f, .2f, 4f, .6f, .6f, .55f, .03f) });
            Blown("crane-kick-high", new[] { new Wisp(10, .1f, 0f, 3.6f, 2.1f), new Wisp(16, -.1f, -.25f, 3.2f, .5f, .5f, .5f, .03f) }, Feathers(0, 1));
            Blown("crane-kick-air", new[] { new Wisp(6, .1f, .1f, 3.8f, -1.8f), new Wisp(17, .3f, -.2f, 4f, -.8f, .6f, .6f, .03f) });
            Blown("crane-stomp", new[] { new Wisp(6, -.15f, .75f, 1.8f, -2.4f), new Wisp(17, .5f, .1f, 4.2f, -.2f, .9f, .7f, .06f), new Wisp(13, -.5f, .1f, -2.6f, -.1f, .6f, .5f, .07f) },
                Low("dust", 3, 5, .5f, 150, 70, dusty), Grit(2, 5, 90, 60));
            Blown("crane-dive", new[] { new Wisp(2, .5f, .55f, 4.2f, -.6f), new Wisp(5, .7f, .25f, 3.6f, -.6f, .9f, .75f, .04f), new Wisp(14, -.7f, .3f, -2.2f, -.1f, .8f, .55f, .06f) },
                Low("dust", 3, 6, .5f, 140, 50, dusty), Feathers(2, 4));
            // it comes down light: two flat wisps off to the sides, not alike, and a little dust; a feather sometimes
            Blown("crane-land", new[] { new Wisp(17, .35f, .08f, 2.8f, -.1f, .95f, .6f), new Wisp(13, -.45f, .1f, -2.1f, -.05f, .75f, .45f, .04f) }, Low("dust", 2, 3, .34f, 170, 80, dusty), Feathers(0, 1));
            Blown("crane-hold", new[] { new Wisp(17, .3f, .08f, 1.3f, 0f, .55f, .34f), new Wisp(14, -.45f, .1f, -1f, 0f, .4f, .3f, .1f) }, Low("dust", 0, 2, .24f, 180, 90, dusty));
            Blown("crane-touch", new[] { new Wisp(16, 0f, .05f, 2.4f, .5f, .8f, .5f) }, Back(1, 3, Fade(Air, Sky, Slate)));
            Blown("crane-touch-l", new[] { new Wisp(7, 0f, .1f, 1.6f, -.5f, 1f, .7f) }, Back(3, 5, Fade(Air, Sky, Slate)), Feathers(0, 2));

            // the mantis keeps to the floor: grit its feet kick up, thrown behind it, and little dust
            Make("mantis-scuff", Low("dust", 2, 4, .34f, 70, 25, dusty), Grit(2, 4, 60, 35));
            Make("mantis-lunge", Low("dust", 4, 6, .5f, 60, 165, dusty), Low("wake", 2, 3, .34f, 40, 5, dusty, .1f), Grit(4, 8, 70, 150));
            Make("mantis-land", Low("dust", 3, 5, .42f, 40, 168, dusty), Low("ahead", 1, 2, .3f, 30, 8, dusty), Grit(3, 6, 150, 100));
            var back = Low("dust", 1, 2, .34f, 30, 172, dusty); var ahead = Low("ahead", 0, 1, .28f, 24, 6, dusty); back.radius = ahead.radius = .5f; back.thickness = ahead.thickness = .3f;   // at its two feet
            Make("mantis-hold", back, ahead, Grit(1, 3, 120, 90));
        }

        /// Dust that keeps to the floor: thin vapour in the floor's own colour, pushed out that way, soon slow, rising a little.
        static P Low(string name, int lo, int hi, float size, float arc, float aim, Gradient colour, float at = 0f) => new P { name = name, sheet = "smoke", cell = 32, rows = 8, frames = 7,
            bursts = new[] { (at, lo, hi) }, arc = arc, aim = aim, radius = .16f, lifeMin = .3f, lifeMax = .6f, slow = .5f, fast = 2.6f, drag = 3.4f, fall = -.03f, noise = .4f,
            sizeMin = size * 1.5f, sizeMax = size * 2.4f, colour = colour };
        static P Grit(int lo, int hi, float arc, float aim) => new P { name = "grit", sheet = "bit", cell = 8, rows = 5, frames = 4, z = 1, bursts = new[] { (0f, lo, hi) }, arc = arc, aim = aim, radius = .1f,
            lifeMin = .2f, lifeMax = .42f, slow = 1f, fast = 3.4f, drag = 1.6f, fall = 1.1f, sizeMin = .5f, sizeMax = 1f, colour = Fade(DustPale, Dust, DustDark, .7f) };

        static void Blown(string name, Wisp[] wisps, params P[] more) => Blown(name, Air, wisps, more);
        static void Blown(string name, Color air, Wisp[] wisps, params P[] more)
        {
            const int CellX = 240, CellY = 72, Columns = 5, Rows = 18;
            var root = new GameObject(name);
            var ink = FxWavePrefabs.Ink("air-gust", false);
            foreach (var w in wisps)
            {
                float fast = w.way.magnitude;
                var ps = FxWavePrefabs.Make(root.transform, "wisp " + w.row, w.way, w.at, ink, 0);
                var main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.2f, .3f); main.startDelay = new ParticleSystem.MinMaxCurve(w.wait, w.wait + .03f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(fast * .8f, fast * 1.25f);
                main.startSize3D = true; main.startSizeX = CellX * FxBurst.Texel; main.startSizeY = CellY * FxBurst.Texel; main.startSizeZ = 1f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(air.r, air.g, air.b, w.ink * .8f), new Color(air.r, air.g, air.b, w.ink));
                ps.emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) { probability = w.chance } });
                FxWavePrefabs.Frames(ps, Columns, Rows, w.row);
            }
            foreach (var l in more) Add(root.transform, l);
            PrefabUtility.SaveAsPrefabAsset(root, Dir + name + ".prefab");
            Object.DestroyImmediate(root);
        }
    }
}
