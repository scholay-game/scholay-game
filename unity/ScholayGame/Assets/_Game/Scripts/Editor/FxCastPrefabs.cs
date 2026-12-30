// The casting effects as particle prefabs (主创 12-23: the symmetric casting effects are the most frequent, and they do not
// use the engine). Unlike FxBurstPrefabs' thrown frames, these lean on the particle system itself: emission shapes that
// are arcs turned at random each play, speed / size / colour over the particle's life, noise, trails, sub-emitters that
// crackle when a spark dies, and sheet animation with a random row. Sheets: scripts/fx_cast_art.py (white; coloured here).
// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.Build
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static partial class FxCastPrefabs
    {
        const string Dir = "Assets/_Game/Resources/FxParticles/";

        /// One particle system. A name starting with "~" is turned to a random angle every play (FxBurstPlayer).
        class P
        {
            public string name, sheet = "dot"; public int cell = 4, rows = 4, frames = 4, z;
            public bool loop; public float duration = .3f, rate, perUnit;   // perUnit: so many for every unit it is carried along
            public (float at, int lo, int hi)[] bursts;
            public float lifeMin = .2f, lifeMax = .4f, slow, fast, sizeMin = 1f, sizeMax = 1f, fall, drag;
            public float radius = .02f, thickness = 1f, flat, arc = 360f, aim;   // a circle's arc; aim: its middle, degrees from ahead
            public float radial, orbit, noise, noiseFrequency = 1.4f;       // pull to the middle (< 0), swirl, wobble
            public float trail, trailWidth = 1f;                            // a trail this share of the life long; 0: none
            public bool turned;                                             // each picture at its own angle
            public Gradient colour; public AnimationCurve size;
            public Vector4 sweep;                                           // carried along a piece of an ellipse in its life: half width, half height, from and to in degrees
            public Vector2 offset;                                          // away from the burst's own place, before it is turned
            public float bounce, still;                                     // > 0: lands on the floor the burst is told of (FxBurst.Play) and keeps this much; still: its pictures run out at this share of its life
            public P child; public float childChance = 1f;                  // born where a particle of this one dies
        }

        static readonly Color White = Color.white;
        static readonly Color Gold = new Color32(255, 214, 128, 255), Mint = new Color32(196, 240, 222, 255), Ember = new Color32(255, 150, 54, 255);
        static readonly Color Ice = new Color32(130, 224, 245, 255), Violet = new Color32(150, 118, 232, 255), Hot = new Color32(255, 226, 131, 255);

        static readonly Color Rime = new Color32(236, 248, 255, 255), Frost = new Color32(142, 206, 244, 255), Deep = new Color32(58, 122, 204, 255);
        /// 雅美's homing darts as the white giraffe (YamiFormMoves): what trails behind the small head, hanging or in flight, and one going to pieces.
        /// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.BuildDarts
        public static void BuildDarts() { Darts(); AssetDatabase.SaveAssets(); Debug.Log("[FxCast] dart prefabs built"); }
        static void Darts()
        {
            var crackle = new P { name = "crackle", bursts = new[] { (0f, 1, 2) }, lifeMin = .1f, lifeMax = .24f, slow = .4f, fast = 1.6f, drag = 2f, colour = Fade(White, Frost, Deep) };
            // left hanging in the air by the way it goes, so the tail is whole at any speed: a cold bright core that thins out, ribbons that waver off it, grains that sink
            Make("frost-wake",
                new P { name = "heart", sheet = "puff", cell = 32, rows = 6, frames = 6, turned = true, z = 1, loop = true, duration = 1f, rate = 22, perUnit = 9, radius = .02f, lifeMin = .1f, lifeMax = .27f,
                        sizeMin = .15f, sizeMax = .34f, colour = Fade(Rime, Frost, Deep, .4f), size = Shrink(.2f) },
                new P { name = "ribbons", loop = true, duration = 1f, rate = 10, perUnit = 2.6f, radius = .05f, lifeMin = .22f, lifeMax = .45f, slow = .3f, fast = 1.2f, drag = 2f, noise = 1.6f, trail = .6f,
                        sizeMin = .5f, sizeMax = 1.25f, colour = Fade(Rime, Frost, Deep), size = Shrink(.2f), child = crackle, childChance = .2f },
                new P { name = "grains", loop = true, duration = 1f, rate = 9, perUnit = 3, radius = .1f, lifeMin = .3f, lifeMax = .75f, slow = .1f, fast = .7f, drag = 1.4f, fall = .16f, noise = .9f, noiseFrequency = .8f,
                        sizeMin = .5f, sizeMax = 1f, colour = Fade(White, Frost, Deep), size = Shrink(.1f) });
            Make("frost-hit",
                new P { name = "~glint", sheet = "glint", cell = 32, rows = 6, frames = 5, z = 2, bursts = new[] { (0f, 1, 1) }, lifeMin = .12f, lifeMax = .2f, radius = .06f, sizeMin = .9f, sizeMax = 1.3f, turned = true, colour = Fade(White, Rime, Frost, .7f) },
                Body("~body", 2, 3, .55f, .1f, .16f, .28f, Fade(Rime, Frost, Deep, .5f)),
                Scraps("shards", 4, 8, .9f, Fade(Rime, Frost, Deep), 150, 20),
                new P { name = "through", z = 1, bursts = new[] { (0f, 6, 11), (.04f, 1, 5) }, arc = 120, lifeMin = .18f, lifeMax = .45f, slow = 1.6f, fast = 6f, drag = 2.6f, fall = .9f, noise = 1.2f, trail = .4f,
                        sizeMin = .5f, sizeMax = 1.25f, colour = Fade(White, Frost, Deep), size = Shrink(.3f), child = crackle, childChance = .4f });
        }

        public static void Build()
        {
            Darts(); Shots();
            // The white flash of a spell landing (was spell-flash, a round sheet): three sizes; the caller's colour dyes it.
            Flash("cast-flash-s", 1, .7f);
            Flash("cast-flash", 1, 1f);
            Flash("cast-flash-l", 2, 1.5f);
            // J held: sparks drawn in from all round to the muzzle, never the same ring twice.
            Make("charge-hold",
                Flame("flame", 18, .14f, .7f, 3f, Fade(Ice, Ice, Violet, .45f)),
                Flame("heart", 9, .05f, .4f, 3f, Fade(White, White, Ice, .45f), 1),
                new P { name = "in", loop = true, duration = 1f, rate = 60, radius = .8f, thickness = .4f, lifeMin = .3f, lifeMax = .55f, radial = -2.4f, orbit = 2.8f,
                        noise = 1f, trail = .75f, sizeMin = .5f, sizeMax = 1.25f, colour = Fade(Violet, Ice, White), size = Shrink(.4f) },
                new P { name = "core", loop = true, duration = 1f, rate = 18, radius = .07f, lifeMin = .07f, lifeMax = .16f, sizeMin = .75f, sizeMax = 1.5f,
                        noise = .3f, colour = Fade(White, Ice, Violet), size = Shrink(.2f) });
            Release("charge-release", 1f);
            Release("charge-release-l", 1.5f);
            Impact("charge-impact", 1, 1f);
            Impact("charge-impact-l", 2, 1.45f);
            Shatter("charge-stone", 1f);
            Shatter("charge-stone-l", 1.4f);
            Splash("charge-lava", 1f);
            Splash("charge-lava-l", 1.4f);
            Snap("charge-vine", 1f);
            Snap("charge-vine-l", 1.4f);
            // What falls from 热烈's doors of light as they go (WizardPractice.Gates.cs plays several across the sheet): a few leaves
            // drifting down off 木之灵's; ash and a spark or two off the burning edge of 火焰之门.
            Make("gate-leaves",
                new P { name = "leaves", sheet = "leaf", cell = 16, rows = 6, frames = 8, bursts = new[] { (0f, 1, 3), (.1f, 1, 3), (.28f, 0, 2) }, radius = .75f, lifeMin = 1.1f, lifeMax = 2.3f,
                        slow = .1f, fast = .9f, drag = 2.6f, fall = .3f, noise = 1f, noiseFrequency = .5f, colour = Fade(White, White, White, .8f) });
            Make("gate-ash",
                new P { name = "ash", sheet = "flake", cell = 8, rows = 5, frames = 4, bursts = new[] { (0f, 2, 5), (.12f, 0, 3) }, radius = .3f, lifeMin = .7f, lifeMax = 1.5f, slow = .1f, fast = .8f,
                        drag = 2.6f, fall = .2f, noise = 1f, noiseFrequency = .7f, colour = Fade(AshHot, Ash, AshDark, .6f) },
                new P { name = "sparks", z = 1, bursts = new[] { (0f, 0, 3), (.08f, 0, 2) }, radius = .2f, lifeMin = .35f, lifeMax = .9f, slow = .2f, fast = 1.5f, drag = 1.4f, fall = .4f,
                        noise = 1.1f, sizeMin = .5f, sizeMax = 1f, colour = Fade(Hot, Ember, Crust), size = Shrink(.2f) });
            // A move's wind-up at the chest (was cast-magic / -ranged / -martial, round swirls): streaks spiral in while it lasts.
            Gather("cast-gather-magic", Gold, new Color32(255, 246, 214, 255), 2.4f, .5f);
            Gather("cast-gather-ranged", Mint, White, 3.6f, .35f);
            Gather("cast-gather-martial", Ember, Hot, 2.9f, .8f);
            AssetDatabase.SaveAssets();
            Debug.Log("[FxCast] prefabs built");
        }

        /// Lumps off puff.png: the body of a flash or flame. size 1 = 32 px.
        static P Puff(string name, float size, Gradient colour) => new P { name = name, sheet = "puff", cell = 32, rows = 6, frames = 6, turned = true,
            sizeMin = size * .7f, sizeMax = size * 1.2f, colour = colour };
        /// Scraps thrown out with the sparks: small lumps of no fixed shape, some fat, some slivers.
        static P Scraps(string name, int lo, int hi, float k, Gradient colour, float arc = 360f, float aim = 0f)
        {
            var p = Puff(name, .26f, colour);
            p.sizeMin = .14f; p.sizeMax = .42f; p.z = 1; p.bursts = new[] { (0f, lo, hi) }; p.arc = arc; p.aim = aim;
            p.lifeMin = .25f; p.lifeMax = .6f; p.slow = 1.2f * k; p.fast = 5f * k; p.drag = 2.6f; p.fall = .7f; p.noise = .8f;
            return p;
        }

        static void Flash(string name, int glint, float k)
        {
            var crackle = new P { name = "crackle", bursts = new[] { (0f, 1, 3) }, lifeMin = .1f, lifeMax = .22f, slow = .6f, fast = 2.2f * k, drag = 2f, sizeMin = .75f, sizeMax = 1f, colour = Fade(White, White, White) };
            Make(name,
                new P { name = "~glint", sheet = "glint", cell = 32, rows = 6, frames = 5, z = 2, bursts = new[] { (0f, 1, 1), (.05f, 0, 1) }, lifeMin = .16f, lifeMax = .26f,
                        radius = .1f * k, sizeMin = glint * 1.3f, sizeMax = glint * 1.7f, turned = true, colour = Fade(White, White, White, .7f) },
                Body("~body", 2, 3, .9f * k * glint, .16f * k, .22f, .36f, Fade(White, White, White, .5f)),
                Scraps("~scraps", Mathf.RoundToInt(3 * k), Mathf.RoundToInt(6 * k), k, Fade(White, White, White), 200),
                new P { name = "~sparks", z = 1, bursts = new[] { (0f, Mathf.RoundToInt(8 * k), Mathf.RoundToInt(13 * k)), (.04f, 2, Mathf.RoundToInt(6 * k)) }, arc = 170, lifeMin = .2f, lifeMax = .46f,
                        slow = 1.8f * k, fast = 7f * k, drag = 3.4f, fall = .22f, noise = 1.6f, trail = .4f, sizeMin = .75f, sizeMax = 1.25f, colour = Fade(White, White, White), size = Shrink(.3f),
                        child = crackle, childChance = .4f },
                new P { name = "~sparks 2", z = 1, bursts = new[] { (.02f, 3, Mathf.RoundToInt(8 * k)) }, arc = 90, sizeMin = .75f, sizeMax = 1.25f, lifeMin = .18f, lifeMax = .4f, slow = 3f * k, fast = 7.5f * k, drag = 3.8f,
                        fall = .12f, noise = .6f, trail = .5f, colour = Fade(White, White, White), size = Shrink(.3f) },
                new P { name = "motes", duration = .2f, bursts = new[] { (0f, 4, Mathf.RoundToInt(8 * k)), (.1f, 2, Mathf.RoundToInt(5 * k)) }, radius = .3f * k, lifeMin = .4f, lifeMax = .9f, slow = .2f, fast = 1.2f,
                        drag = 1.5f, fall = -.18f, noise = 1.3f, noiseFrequency = .9f, sizeMin = .75f, sizeMax = 1.25f, colour = Fade(White, White, White), size = Shrink(.1f) });
        }

        static void Release(string name, float k) => Make(name,
            new P { name = "glint", sheet = "glint", cell = 32, rows = 6, frames = 5, z = 2, bursts = new[] { (0f, 1, 1) }, lifeMin = .14f, lifeMax = .2f, radius = .04f, sizeMin = 1.3f * k, sizeMax = 1.6f * k, turned = true, colour = Fade(White, Ice, Violet, .7f) },
            Body("body", 2, 3, .8f * k, .12f, .18f, .3f, Fade(White, Ice, Violet, .5f)),
            Scraps("scraps", Mathf.RoundToInt(3 * k), Mathf.RoundToInt(6 * k), 1.6f * k, Fade(White, Ice, Violet), 50),
            new P { name = "jet", z = 1, bursts = new[] { (0f, Mathf.RoundToInt(10 * k), Mathf.RoundToInt(16 * k)), (.03f, 3, Mathf.RoundToInt(8 * k)) }, arc = 54, lifeMin = .14f, lifeMax = .36f, slow = 4f * k, fast = 11f * k,
                    drag = 3.4f, noise = 1.3f, trail = .55f, sizeMin = .75f, sizeMax = 1.25f, colour = Fade(White, Ice, Violet), size = Shrink(.3f) },
            new P { name = "kick", sizeMax = 1.25f, bursts = new[] { (0f, 3, Mathf.RoundToInt(7 * k)) }, arc = 130, aim = 180, lifeMin = .2f, lifeMax = .45f, slow = .8f, fast = 2.8f, drag = 2.4f, fall = .5f, noise = 1f,
                    colour = Fade(Ice, Violet, Violet), size = Shrink(.2f) });

        static void Impact(string name, int glint, float k)
        {
            var crackle = new P { name = "crackle", bursts = new[] { (0f, 2, 3) }, lifeMin = .1f, lifeMax = .24f, slow = .8f, fast = 2.8f, drag = 2f, colour = Fade(White, Hot, Violet) };
            Make(name,
                new P { name = "~glint", sheet = "glint", cell = 32, rows = 6, frames = 5, z = 2, bursts = new[] { (0f, 1, 1), (.06f, 0, 1) }, lifeMin = .18f, lifeMax = .28f, radius = .14f * k,
                        sizeMin = glint * 1.3f, sizeMax = glint * 1.7f, turned = true, colour = Fade(White, Ice, Violet, .7f) },
                Body("~body", 3, 4, 1f * k * glint, .2f * k, .24f, .4f, Fade(White, Ice, Violet, .5f)),
                Scraps("scraps", Mathf.RoundToInt(4 * k), Mathf.RoundToInt(8 * k), 1.3f * k, Fade(White, Ice, Violet), 170),
                new P { name = "through", z = 1, bursts = new[] { (0f, Mathf.RoundToInt(11 * k), Mathf.RoundToInt(18 * k)), (.05f, 3, Mathf.RoundToInt(9 * k)) }, arc = 150, lifeMin = .22f, lifeMax = .6f,
                        slow = 2.4f * k, fast = 9f * k, drag = 2.4f, fall = .9f, noise = 1.5f, trail = .45f, sizeMin = .75f, sizeMax = 1.25f, colour = Fade(White, Ice, Violet), size = Shrink(.3f),
                        child = crackle, childChance = .45f },
                new P { name = "back", sizeMax = 1.25f, bursts = new[] { (0f, 3, Mathf.RoundToInt(8 * k)) }, arc = 110, aim = 180, lifeMin = .2f, lifeMax = .45f, slow = 1.2f, fast = 3.6f, drag = 2.2f, fall = .8f, noise = .8f,
                        trail = .3f, colour = Fade(Hot, Ice, Violet), size = Shrink(.3f) },
                new P { name = "motes", duration = .25f, bursts = new[] { (0f, 5, 9), (.12f, 2, 6) }, radius = .35f * k, lifeMin = .45f, lifeMax = 1f, slow = .2f, fast = 1.1f, drag = 1.4f, fall = -.15f,
                        noise = 1.3f, noiseFrequency = .9f, colour = Fade(Ice, Violet, Violet), size = Shrink(.1f) });
        }

        static readonly Color DustPale = new Color32(206, 184, 154, 255), Dust = new Color32(152, 130, 108, 255), DustDark = new Color32(94, 80, 72, 255);
        static readonly Color Shade = new Color32(200, 190, 184, 255);   // the chips are not lit by the room: as dark as the boulder looks in one
        static readonly Color AshHot = new Color32(150, 58, 30, 255), Ash = new Color32(74, 64, 60, 255), AshDark = new Color32(40, 36, 36, 255);
        static readonly Color LavaPale = new Color32(255, 226, 70, 255), Lava = new Color32(255, 128, 20, 255), Crust = new Color32(112, 26, 16, 255);

        /// The earth spirit's boulder landing: it comes apart in chips that tumble to the floor, in a cloud of dust. Nothing glows.
        static void Shatter(string name, float k) => Make(name,
            Body("~dust", 3, 5, 1.05f * k, .26f * k, .34f, .62f, Fade(DustPale, Dust, DustDark, .35f)),
            Chunks("chips", "rubble", 4, Mathf.RoundToInt(7 * k), Mathf.RoundToInt(11 * k), k, 110, 50),
            Chunks("chips back", "rubble", 4, 2, Mathf.RoundToInt(5 * k), .7f * k, 80, 135),
            Scraps("scraps", Mathf.RoundToInt(5 * k), Mathf.RoundToInt(10 * k), 1.2f * k, Fade(DustPale, Dust, DustDark), 190, 20),
            new P { name = "grit", bursts = new[] { (0f, Mathf.RoundToInt(12 * k), Mathf.RoundToInt(20 * k)) }, arc = 150, aim = 55, radius = .12f, lifeMin = .25f, lifeMax = .55f, slow = 1.5f * k, fast = 6.5f * k,
                    drag = 2f, fall = 1.6f, sizeMin = .75f, sizeMax = 1.5f, colour = Fade(DustPale, Dust, DustDark), size = Shrink(.5f) },
            Haze("haze", 3, 6, .6f * k, Fade(Dust, Dust, DustDark, .3f)));

        /// The wood spirit's lash landing: the vine snaps into bits, thorns and leaves, the leaves drifting down last.
        static void Snap(string name, float k)
        {
            var leaves = Chunks("leaves", "vine-bit", 4, Mathf.RoundToInt(3 * k), Mathf.RoundToInt(7 * k), .6f * k, 170, 70);
            leaves.lifeMin = .55f; leaves.lifeMax = 1f; leaves.fall = .35f; leaves.drag = 2.4f; leaves.noise = .9f; leaves.sizeMax = 1.2f * k;
            Make(name,
                Body("~dust", 2, 4, .8f * k, .2f * k, .26f, .5f, Fade(DustPale, Dust, DustDark, .35f)),
                Chunks("bits", "vine-bit", 4, Mathf.RoundToInt(8 * k), Mathf.RoundToInt(13 * k), k, 115, 45),
                Chunks("bits back", "vine-bit", 4, 2, Mathf.RoundToInt(5 * k), .7f * k, 80, 135),
                leaves,
                Scraps("scraps", Mathf.RoundToInt(4 * k), Mathf.RoundToInt(8 * k), 1.2f * k, Fade(new Color32(168, 180, 72, 255), new Color32(110, 126, 36, 255), new Color32(58, 70, 24, 255)), 190, 20));
        }

        /// The fire spirit's glob landing: it splashes, the drops crust over as they fall, a few embers rise.
        static void Splash(string name, float k)
        {
            var spit = new P { name = "spit", bursts = new[] { (0f, 1, 3) }, lifeMin = .12f, lifeMax = .28f, slow = .5f, fast = 1.8f, fall = .8f, colour = Fade(LavaPale, Lava, Crust) };
            var drops = Chunks("drops", "glob", 5, Mathf.RoundToInt(7 * k), Mathf.RoundToInt(12 * k), k, 120, 45);
            drops.child = spit; drops.childChance = .5f;
            Make(name,
                Body("~heart", 2, 3, .85f * k, .1f, .16f, .28f, Fade(LavaPale, LavaPale, Lava, .5f), 2),
                Body("~body", 3, 5, 1.1f * k, .24f * k, .26f, .46f, Fade(Lava, Lava, Crust, .5f)),
                drops, Chunks("drops back", "glob", 5, 2, Mathf.RoundToInt(5 * k), .7f * k, 80, 135),
                Scraps("scraps", Mathf.RoundToInt(5 * k), Mathf.RoundToInt(9 * k), 1.3f * k, Fade(LavaPale, Lava, Crust), 180, 20),
                new P { name = "spray", z = 1, bursts = new[] { (0f, Mathf.RoundToInt(8 * k), Mathf.RoundToInt(14 * k)) }, arc = 120, aim = 35, lifeMin = .22f, lifeMax = .5f, slow = 2.4f * k, fast = 7.5f * k,
                        drag = 2.4f, fall = 1.3f, noise = .5f, trail = .4f, sizeMin = .75f, sizeMax = 1.5f, colour = Fade(LavaPale, Lava, Crust), size = Shrink(.3f) },
                new P { name = "embers", bursts = new[] { (0f, 3, 6), (.12f, 2, 6) }, radius = .3f * k, lifeMin = .5f, lifeMax = 1.1f, slow = .2f, fast = 1f, drag = 1.4f, fall = -.18f,
                        noise = 1.2f, noiseFrequency = .9f, colour = Fade(LavaPale, Lava, Crust), size = Shrink(.1f) });
        }

        /// Pictures of 16 px with their own colours, thrown and falling: rubble.png, glob.png, vine-bit.png.
        static P Chunks(string name, string sheet, int frames, int lo, int hi, float k, float arc, float aim) => new P { name = name, sheet = sheet, cell = 16, rows = 6, frames = frames, z = 3,
            bursts = new[] { (0f, lo, hi) }, arc = arc, aim = aim, radius = .14f * k, lifeMin = .35f, lifeMax = .65f, slow = 1.4f * k, fast = 5f * k, drag = 1.2f, fall = 1.3f,
            sizeMin = 1f, sizeMax = 1.75f * k, colour = sheet == "rubble" ? Fade(Shade, Shade, Shade, .75f) : Fade(White, White, White, .75f) };
        /// Dust that hangs on after the blow.
        static P Haze(string name, int lo, int hi, float size, Gradient colour)
        {
            var p = Puff(name, size, colour);
            p.bursts = new[] { (.05f, lo, hi) }; p.radius = .4f; p.lifeMin = .5f; p.lifeMax = .95f; p.slow = .2f; p.fast = 1f; p.drag = 1.6f; p.fall = -.05f;
            return p;
        }

        static void Gather(string name, Color body, Color heart, float orbit, float rise) => Make(name,
            Flame("flame", 34, .5f, 1.45f, orbit, Fade(body, body, Color.Lerp(body, new Color(.3f, .08f, .06f), .55f), .5f)),
            Flame("heart", 16, .2f, .85f, orbit, Fade(White, heart, body, .45f), 1),
            new P { name = "in", loop = true, duration = 1f, rate = 80, radius = 1.3f, thickness = .4f, lifeMin = .34f, lifeMax = .65f, radial = -2.6f, orbit = orbit, noise = 1f, trail = .75f,
                    sizeMin = .5f, sizeMax = 1.25f, colour = Fade(body, body, heart), size = Shrink(.35f) },
            new P { name = "rise", loop = true, duration = 1f, rate = 20, radius = .7f, lifeMin = .5f, lifeMax = .95f, slow = .1f, fast = .6f, fall = -rise, noise = 1.2f, noiseFrequency = .9f,
                    sizeMin = .5f, sizeMax = 1f, colour = Fade(heart, body, body), size = Shrink(.1f) },
            new P { name = "core", loop = true, duration = 1f, rate = 22, radius = .1f, lifeMin = .08f, lifeMax = .18f, sizeMin = .75f, sizeMax = 1.5f, noise = .4f, colour = Fade(White, heart, body), size = Shrink(.2f) });

        /// One go of lumps at the middle of a flash.
        static P Body(string name, int lo, int hi, float size, float radius, float lifeMin, float lifeMax, Gradient colour, int z = 1)
        {
            var p = Puff(name, size, colour);
            p.z = z; p.bursts = new[] { (0f, lo, hi) }; p.radius = radius; p.lifeMin = lifeMin; p.lifeMax = lifeMax; p.slow = .2f; p.fast = 1.4f; p.drag = 3f;
            return p;
        }
        /// A looping knot of flame lumps, swirling and licking upward: what gives a wind-up its weight.
        static P Flame(string name, float rate, float radius, float size, float orbit, Gradient colour, int z = 0)
        {
            var p = Puff(name, size, colour);
            p.z = z; p.loop = true; p.duration = 1f; p.rate = rate; p.radius = radius; p.lifeMin = .28f; p.lifeMax = .5f;
            p.orbit = orbit * .8f; p.radial = -.5f; p.fall = -.5f; p.noise = .7f; p.size = Shrink(.55f);
            return p;
        }

        /// Start, middle and end colour; seen fully until `hold` of the life, then fading out.
        static Gradient Fade(Color a, Color b, Color c, float hold = .55f)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, .4f), new GradientColorKey(c, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, hold), new GradientAlphaKey(0f, 1f) });
            return g;
        }
        static AnimationCurve Shrink(float to) => new(new Keyframe(0f, 1f), new Keyframe(.5f, .85f), new Keyframe(1f, to));

        static void Make(string name, params P[] layers)
        {
            var root = new GameObject(name);
            foreach (var l in layers) if (l != null) Add(root.transform, l);
            PrefabUtility.SaveAsPrefabAsset(root, Dir + name + ".prefab");
            Object.DestroyImmediate(root);
        }

        static ParticleSystem Add(Transform parent, P l, bool sub = false)
        {
            var go = new GameObject(l.name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(l.offset, Quaternion.Euler(0f, 0f, l.aim));
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = true;   // every play its own dice
            var main = ps.main;
            main.playOnAwake = false; main.loop = l.loop; main.duration = l.duration;
            main.startLifetime = new ParticleSystem.MinMaxCurve(l.lifeMin, l.lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(l.slow, l.fast);
            main.startSize = new ParticleSystem.MinMaxCurve(l.cell * l.sizeMin * FxBurst.Texel, l.cell * l.sizeMax * FxBurst.Texel);
            main.startRotation = l.turned ? new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f) : 0f;
            main.gravityModifier = l.fall;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 160;
            var emission = ps.emission;
            emission.enabled = !sub || l.bursts != null; emission.rateOverTime = l.rate; emission.rateOverDistance = l.perUnit;
            if (l.bursts != null)
            {
                var bursts = new List<ParticleSystem.Burst>();
                foreach (var b in l.bursts) bursts.Add(new ParticleSystem.Burst(b.at, new ParticleSystem.MinMaxCurve(b.lo, b.hi)));
                emission.SetBursts(bursts.ToArray());
            }
            var shape = ps.shape;
            shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = Mathf.Max(.001f, l.radius); shape.radiusThickness = l.thickness;
            if (l.flat > 0f) shape.scale = new Vector3(1f, l.flat, 1f);   // lying on the floor
            shape.arc = l.arc; shape.arcMode = ParticleSystemShapeMultiModeValue.Random;
            shape.rotation = new Vector3(0f, 0f, -l.arc * .5f);
            if (l.drag > 0f)
            {
                var drag = ps.limitVelocityOverLifetime;
                drag.enabled = true; drag.limit = 1000f; drag.dampen = 0f; drag.drag = l.drag;
                drag.multiplyDragByParticleSize = false; drag.multiplyDragByParticleVelocity = false;
            }
            if (l.radial != 0f || l.orbit != 0f)
            {   // pulled to the middle while swirling round it: each particle at its own pace
                var v = ps.velocityOverLifetime;
                v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
                v.x = new ParticleSystem.MinMaxCurve(0f, 0f); v.y = new ParticleSystem.MinMaxCurve(0f, 0f); v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                v.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f); v.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f);
                v.orbitalZ = new ParticleSystem.MinMaxCurve(l.orbit * .45f, l.orbit * 1.3f);
                v.radial = new ParticleSystem.MinMaxCurve(l.radial * 1.25f, l.radial * .7f);
            }
            if (l.sweep.x > 0f) Sweep(ps, l);
            if (l.noise > 0f)
            {
                var noise = ps.noise;
                noise.enabled = true; noise.strength = l.noise; noise.frequency = l.noiseFrequency; noise.scrollSpeed = .8f;
                noise.octaveCount = 2; noise.quality = ParticleSystemNoiseQuality.Medium; noise.damping = true;
            }
            if (l.colour != null) { var c = ps.colorOverLifetime; c.enabled = true; c.color = l.colour; }
            if (l.size != null) { var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, l.size); }
            var frames = ps.textureSheetAnimation;
            frames.enabled = true; frames.mode = ParticleSystemAnimationMode.Grid;
            frames.numTilesX = l.frames; frames.numTilesY = l.rows;
            frames.animation = ParticleSystemAnimationType.SingleRow; frames.rowMode = ParticleSystemAnimationRowMode.Random;
            frames.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            if (l.still > 0f)
            {
                frames.cycleCount = 2;
                frames.frameOverTime = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f, 0f, 1f / l.still), new Keyframe(l.still, .999f, 1f / l.still, 0f), new Keyframe(1f, .999f, 0f, 0f)));
            }
            if (l.bounce > 0f)
            {
                var ground = parent.Find(FxBurstPlayer.Ground);
                if (!ground) { ground = new GameObject(FxBurstPlayer.Ground).transform; ground.SetParent(parent, false); }
                var hits = ps.collision;
                hits.enabled = true; hits.type = ParticleSystemCollisionType.Planes; hits.mode = ParticleSystemCollisionMode.Collision3D;
                hits.SetPlane(0, ground); hits.bounce = new ParticleSystem.MinMaxCurve(l.bounce * .6f, l.bounce); hits.dampen = .45f; hits.lifetimeLoss = 0f; hits.radiusScale = .3f;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard; r.alignment = ParticleSystemRenderSpace.View;
            r.sharedMaterial = Ink(l.sheet);
            r.sortingOrder = l.z; r.minParticleSize = 0f; r.maxParticleSize = 10f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (l.sheet == "glint") r.flip = new Vector3(.5f, 0f, 0f);
            if (l.trail > 0f)
            {
                var t = ps.trails;
                t.enabled = true; t.mode = ParticleSystemTrailMode.PerParticle; t.ratio = 1f;
                t.lifetime = new ParticleSystem.MinMaxCurve(l.trail * .2f, l.trail);
                t.minVertexDistance = .03f; t.worldSpace = true; t.dieWithParticles = false; t.sizeAffectsWidth = false;
                t.inheritParticleColor = true; t.textureMode = ParticleSystemTrailTextureMode.Stretch;
                // each trail its own thickness, a hair to a fat stroke (with the lengths above: needles, dashes, ribbons), swelling just behind the head
                t.widthOverTrail = new ParticleSystem.MinMaxCurve(l.trailWidth,
                    new AnimationCurve(new Keyframe(0f, .02f), new Keyframe(.25f, .025f), new Keyframe(1f, 0f)),
                    new AnimationCurve(new Keyframe(0f, .07f), new Keyframe(.2f, .13f), new Keyframe(1f, 0f)));
                var fade = new Gradient();
                fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(.9f, 0f), new GradientAlphaKey(0f, 1f) });
                t.colorOverTrail = fade;
                r.trailMaterial = Ink("line");
            }
            if (l.child != null)
            {
                var born = Add(go.transform, l.child, true);
                var subs = ps.subEmitters;
                subs.enabled = true;
                subs.AddSubEmitter(born, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritColor, l.childChance);
            }
            return ps;
        }

        static Material Ink(string sheet)
        {
            string at = Dir + sheet + ".png";
            var import = (TextureImporter)AssetImporter.GetAtPath(at);
            if (import.filterMode != FilterMode.Point || import.textureCompression != TextureImporterCompression.Uncompressed || import.mipmapEnabled)
            {
                import.filterMode = FilterMode.Point; import.textureCompression = TextureImporterCompression.Uncompressed;
                import.mipmapEnabled = false; import.npotScale = TextureImporterNPOTScale.None; import.alphaIsTransparency = true;
                import.SaveAndReimport();
            }
            string path = Dir + sheet + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (!m) AssetDatabase.CreateAsset(m = new Material(shader), path);
            else if (sheet is not ("splinter" or "bit" or "smoke")) m.shader = shader;   // the splinters stay lit by the room: FxBurstPrefabs built them so
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(at);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
