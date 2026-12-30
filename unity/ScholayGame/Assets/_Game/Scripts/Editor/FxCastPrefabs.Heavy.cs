// 巴克's heavy weapons (order 18, 主创 12-25: the drawings carry no fire and no electricity, the engine makes them): the iron crocodile's fire and the
// twin rails' lightning, the four-tube launcher's rockets. The fire comes in slices of FlameTick (BuckHeavyFx plays one a tick, each pouring evenly for as long as it lasts), so it is
// one unbroken stream here and on a co-op guest. Everything is thrown to the right; FxBurst mirrors it.
// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.BuildHeavy
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static partial class FxCastPrefabs
    {
        static readonly Color FireHeart = new Color32(255, 232, 150, 255), Fire = new Color32(250, 158, 46, 255), FireRed = new Color32(196, 62, 26, 255), FireDark = new Color32(88, 28, 22, 255);
        static readonly Color Soot = new Color32(44, 38, 38, 255), SootPale = new Color32(78, 68, 64, 255), Steam = new Color32(214, 218, 220, 255), SteamDim = new Color32(150, 154, 160, 255);
        static readonly Color Bolt = new Color32(226, 248, 255, 255), BoltBody = new Color32(92, 214, 246, 255), BoltDeep = new Color32(38, 74, 168, 255);

        public static void BuildHeavy() { Heavy(); AssetDatabase.SaveAssets(); Debug.Log("[FxCast] heavy weapon prefabs built"); }

        static void Heavy()
        {
            var grow = new AnimationCurve(new Keyframe(0f, .16f), new Keyframe(.3f, .55f), new Keyframe(.75f, 1f), new Keyframe(1f, .8f));
            // one slice of the stream: tight and pale at the teeth, rolling wider and redder, black where it burns out
            Make("croc-fire",
                Pour(Blaze("body", 1.5f, 2.3f, Color.white, FireLate), 58, 10.5f, 15.5f, .36f, .58f, 13, grow, 0),
                Pour(Blaze("lick", 1f, 1.6f, Color.white, Color.white), 44, 10f, 15.5f, .24f, .42f, 9, grow, 1),
                Pour(Puff("jet", 1.05f, Fade(FireHeart, FireHeart, Fire, .7f)), 46, 9f, 14f, .1f, .2f, 5, grow, 2),
                Pour(new P { name = "soot", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, sizeMin = 1.1f, sizeMax = 2.4f, colour = Fade(SootPale, Soot, Soot, .4f), offset = new Vector2(2.9f, .5f) },
                    20, 1.2f, 3.6f, .5f, .95f, 50, null, -1, -.22f, .8f),
                Pour(new P { name = "sparks", trail = .25f, trailWidth = .5f, sizeMin = .5f, sizeMax = 1f, colour = Fade(FireHeart, Fire, FireRed), size = Shrink(.3f) }, 26, 7f, 16f, .3f, .75f, 22, null, 3, .5f, 0f));
            // in the throat while he braces
            Make("croc-throat",
                Pour(Puff("glow", .5f, Fade(FireHeart, Fire, FireRed, .6f)), 34, .2f, 1.1f, .14f, .28f, 100, Shrink(.3f), 1, -.35f, .07f),
                Pour(new P { name = "sparks", sizeMin = .5f, sizeMax = .9f, colour = Fade(FireHeart, Fire, FireRed) }, 14, .5f, 2.2f, .15f, .35f, 80, null, 2, -.1f, .05f));
            // it lights: a short fat roll before the stream stands
            Make("croc-light",
                Burst(Blaze("roll", 1.1f, 1.9f, Color.white, FireLate), 5, 8, 2.5f, 8f, .22f, .42f, 46, grow, 2),
                Burst(new P { name = "sparks", trail = .3f, sizeMin = .5f, sizeMax = 1f, colour = Fade(FireHeart, Fire, FireRed) }, 6, 11, 4f, 11f, .2f, .5f, 60, null, 3));
            // the valve shut: a last cough, then smoke out between the teeth
            Make("croc-shut",
                Burst(Blaze("cough", .6f, 1.1f, Color.white, FireLate), 3, 5, 1.5f, 6f, .16f, .34f, 34, grow, 1),
                new P { name = "smoke", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, duration = .75f, rate = 20, radius = .2f, arc = 70, aim = 38, lifeMin = .5f, lifeMax = 1.05f, slow = .3f, fast = 1.3f,
                        drag = 1.6f, fall = -.12f, noise = .5f, noiseFrequency = .7f, sizeMin = .4f, sizeMax = .95f, colour = Fade(SootPale, Soot, Soot, .35f), offset = new Vector2(-.3f, 0f) });
            // against a wall it spreads up and down it
            Make("croc-wall",
                new P { name = "up", sheet = "blaze", cell = 48, rows = 8, frames = 8, turned = true, z = 1, duration = .2f, rate = 40, arc = 150, aim = 180, radius = .25f, lifeMin = .2f, lifeMax = .42f, slow = 1.5f, fast = 5f, drag = 2.4f,
                        fall = -.3f, noise = .8f, sizeMin = .9f, sizeMax = 1.7f, colour = Fade(Color.white, Color.white, FireLate, .7f), size = grow });
            // what burns on after it on the floor: one second of it, played again while the patch lasts
            Make("croc-floor",
                new P { name = "low", sheet = "tongue", cell = 24, rows = 8, frames = 8, flat = .26f, duration = 1f, rate = 24, radius = .68f, lifeMin = .28f, lifeMax = .6f, slow = 0f, fast = .15f, fall = -.02f,
                        sizeMin = .4f, sizeMax = .95f, colour = Fade(FireLow, FireLow, FireLate, .7f) },
                new P { name = "tongues", sheet = "tongue", cell = 24, rows = 8, frames = 8, z = 1, flat = .2f, duration = 1f, rate = 6, radius = .5f, lifeMin = .24f, lifeMax = .55f, fall = -.05f, offset = new Vector2(0f, .1f),
                        sizeMin = 1f, sizeMax = 1.6f, colour = Fade(FireLow, FireLow, FireLate, .7f) },
                new P { name = "wisp", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, z = -1, flat = .2f, duration = 1f, rate = 2.4f, radius = .4f, lifeMin = .6f, lifeMax = 1.1f, slow = .1f, fast = .5f, fall = -.12f, noise = .4f,
                        sizeMin = .35f, sizeMax = .75f, colour = Fade(SootPale, Soot, Soot, .3f), offset = new Vector2(0f, .3f) },
                new P { name = "sparks", z = 2, flat = .2f, duration = 1f, rate = 5, radius = .5f, arc = 120, aim = 90, lifeMin = .3f, lifeMax = .8f, slow = .4f, fast = 1.7f, fall = -.05f, noise = .9f, sizeMin = .5f, sizeMax = .9f, colour = Fade(FireHeart, Fire, FireRed) });

            // ---- the four-tube launcher: a rocket's tail, what it throws forward and back as it leaves, the smoking tubes, the blast
            // fire close behind it, then its own string of smoke, thin where it is new, swelling and drifting into the others'
            Make("rocket-wake",
                new P { name = "fire", sheet = "puff", cell = 32, rows = 6, frames = 6, turned = true, z = 1, loop = true, duration = 1f, perUnit = 16f, radius = .02f, lifeMin = .03f, lifeMax = .075f, slow = 0f, fast = .8f,
                        sizeMin = .22f, sizeMax = .46f, colour = Fade(FireHeart, Fire, FireRed, .6f), size = Shrink(.3f) },
                new P { name = "smoke", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, loop = true, duration = 1f, perUnit = 9f, radius = .04f, lifeMin = .55f, lifeMax = 1.25f, slow = .05f, fast = .5f, drag = 1.4f, fall = -.04f,
                        noise = .9f, noiseFrequency = .8f, sizeMin = .45f, sizeMax = 1.05f, colour = Fade(RocketSmoke, RocketSmokeDim, SootPale, .25f), size = grow },
                new P { name = "sparks", z = 2, loop = true, duration = 1f, perUnit = 1.1f, radius = .03f, lifeMin = .12f, lifeMax = .35f, slow = .4f, fast = 1.8f, drag = 1.4f, fall = .5f, noise = .8f,
                        sizeMin = .5f, sizeMax = .9f, colour = Fade(FireHeart, Fire, FireRed) });
            Make("quad-mouth",
                Burst(Puff("spit", .62f, Fade(FireHeart, Fire, FireRed, .6f)), 4, 7, 1.5f, 6.5f, .06f, .16f, 40, grow, 2),
                Burst(new P { name = "smoke", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, sizeMin = .4f, sizeMax = .85f, colour = Fade(RocketSmoke, RocketSmokeDim, SootPale, .25f) }, 2, 4, .6f, 3.2f, .3f, .7f, 100, grow, 1),
                Burst(new P { name = "sparks", trail = .25f, trailWidth = .5f, sizeMin = .5f, sizeMax = .9f, colour = Fade(FireHeart, Fire, FireRed) }, 2, 5, 3f, 9f, .1f, .3f, 70, null, 3));
            // out of the back, longer than at the front; where it meets the floor it runs along it
            Make("quad-back",
                Burst(Blaze("jet", .55f, 1.15f, Color.white, FireLate), 5, 8, 4f, 11f, .1f, .24f, 30, grow, 2),
                Burst(new P { name = "smoke", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, sizeMin = .8f, sizeMax = 1.9f, colour = Fade(RocketSmoke, RocketSmokeDim, SootPale, .3f), bounce = .15f }, 9, 14, 1.2f, 8f, .6f, 1.4f, 46, grow, 1),
                Burst(new P { name = "sparks", trail = .3f, trailWidth = .5f, sizeMin = .5f, sizeMax = 1f, fall = .7f, colour = Fade(FireHeart, Fire, FireRed) }, 3, 7, 4f, 12f, .15f, .45f, 50, null, 3));
            Make("quad-smoke",
                new P { name = "smoke", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, duration = .12f, bursts = new[] { (0f, 2, 4), (.06f, 1, 3) }, radius = .15f, arc = 70, aim = 62, lifeMin = .5f, lifeMax = 1.1f, slow = .2f, fast = .9f, drag = 1.2f, fall = -.14f,
                        noise = .5f, noiseFrequency = .7f, sizeMin = .45f, sizeMax = .95f, colour = Fade(RocketSmoke, RocketSmokeDim, SootPale, .3f), size = grow });
            // the blast: fire rolling out of one place, black smoke over it, earth and iron thrown, some of it burning
            Make("quad-blast",
                Burst(Puff("heart", 2.1f, Fade(FireHeart, FireHeart, Fire, .7f)), 5, 7, .2f, 2.4f, .1f, .2f, 360, null, 4),
                Burst(Blaze("fire", 1.7f, 3f, Color.white, FireLate), 19, 25, .6f, 4.6f, .26f, .52f, 360, grow, 2, .7f),
                Burst(new P { name = "smoke", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, fall = -.13f, sizeMin = 1.5f, sizeMax = 3.2f, colour = Fade(SootPale, SootPale, Soot, .35f) }, 26, 34, .5f, 4.4f, .9f, 2.1f, 360, grow, 1, .8f),
                Burst(new P { name = "sparks", trail = .3f, sizeMin = .5f, sizeMax = 1.1f, fall = .8f, colour = Fade(FireHeart, Fire, FireRed), size = Shrink(.3f) }, 18, 28, 4f, 15f, .25f, .8f, 300, null, 5, .2f),
                new P { name = "scrap", sheet = "bit", cell = 8, rows = 5, frames = 4, z = 5, bursts = new[] { (0f, 4, 8) }, arc = 150, aim = 90, radius = .3f, lifeMin = .5f, lifeMax = 1f, slow = 3f, fast = 9f, drag = .6f, fall = 1.7f, bounce = .3f, still = .6f,
                        sizeMin = 1.5f, sizeMax = 2.6f, colour = Fade(Chip, Chip, DarkSmoke, .8f) });
            Make("quad-pop",
                Burst(Blaze("fire", 1.1f, 1.9f, Color.white, FireLate), 5, 8, 1f, 6f, .18f, .4f, 360, grow, 2, .2f),
                Burst(new P { name = "smoke", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, fall = -.16f, sizeMin = 1f, sizeMax = 2.1f, colour = Fade(SootPale, SootPale, Soot, .3f) }, 5, 9, .6f, 3f, .7f, 1.5f, 360, grow, 1, .25f),
                Burst(new P { name = "sparks", trail = .3f, sizeMin = .5f, sizeMax = 1f, fall = .8f, colour = Fade(FireHeart, Fire, FireRed), size = Shrink(.3f) }, 5, 10, 4f, 12f, .2f, .55f, 360, null, 3));
            // under it: dust driven out along the floor, a burnt patch with embers in it
            Make("quad-floor",
                new P { name = "dust", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, z = 1, flat = .3f, bursts = new[] { (0f, 12, 18) }, radius = .7f, radial = 2.6f, lifeMin = .4f, lifeMax = .85f, slow = .8f, fast = 4.2f, drag = 2.6f, noise = .4f,
                        sizeMin = .7f, sizeMax = 1.5f, colour = Fade(Dusty, Dusty, SootPale, .3f), size = grow },
                new P { name = "burnt", sheet = "dot", z = -2, flat = .27f, bursts = new[] { (0f, 90, 130) }, radius = 1.25f, lifeMin = 1.1f, lifeMax = 2.2f, sizeMin = .9f, sizeMax = 2.8f, still = .01f, colour = Fade(Scorch, Scorch, ScorchPale, .6f) },
                new P { name = "ember", sheet = "dot", z = -1, flat = .25f, bursts = new[] { (0f, 10, 18) }, radius = 1.05f, lifeMin = .4f, lifeMax = 1.3f, sizeMin = .6f, sizeMax = 1.2f, colour = Fade(Spark, Iron, Rust) });

            // between the rails while they charge
            Zap("rail-crawl", new[] { Bolted(.76f, .26f, .1f, .035f, 1.6f, 1f, .5f, 1, 1) },
                new P { name = "motes", duration = .08f, bursts = new[] { (0f, 0, 2) }, radius = .16f, lifeMin = .12f, lifeMax = .3f, slow = .4f, fast = 1.8f, drag = 2f, noise = .8f, sizeMin = .5f, sizeMax = .9f, colour = Fade(Bolt, BoltBody, BoltDeep), offset = new Vector2(.45f, 0f) });
            // the shot itself, as long as it reaches: 14 (巴克's range, twice)
            Zap("rail-bolt", new[] { Bolted(14f, 1.9f, .36f, .045f, 9f, 2f, .17f, 4, 7), Bolted(9.5f, 1.3f, .2f, .04f, 3f, 1f, .4f, 2, 3) });
            Make("rail-muzzle",
                Burst(new P { name = "sparks", trail = .3f, sizeMin = .5f, sizeMax = 1.1f, colour = Fade(Bolt, BoltBody, BoltDeep), size = Shrink(.3f) }, 9, 16, 4f, 13f, .12f, .4f, 70, null, 2),
                Burst(new P { name = "iron", trail = .25f, sizeMin = .5f, sizeMax = 1f, colour = Fade(Spark, Iron, Rust), size = Shrink(.3f), fall = .9f }, 5, 10, 2f, 7f, .25f, .6f, 130, null, 3));
            // out of the coils once it has gone, and again as the rails close
            Make("rail-steam",
                new P { name = "steam", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, duration = .5f, rate = 38, radius = .2f, arc = 50, aim = 58, lifeMin = .45f, lifeMax = .95f, slow = .6f, fast = 2.2f, drag = 2.2f,
                        fall = -.1f, noise = .5f, noiseFrequency = .7f, sizeMin = .4f, sizeMax = 1.1f, colour = Fade(Steam, Steam, SteamDim, .25f) });
            // round a body it goes through
            Zap("rail-hit", new[] { Any(.95f, .5f, .26f, 0f), Any(.75f, .45f, .22f, .05f), Any(.6f, .4f, .2f, .1f) },
                Burst(new P { name = "sparks", trail = .3f, sizeMin = .5f, sizeMax = 1f, colour = Fade(Bolt, BoltBody, BoltDeep), size = Shrink(.3f), fall = .5f }, 5, 9, 2f, 8f, .14f, .42f, 160, null, 2));
            // where it runs out: it sprays, no ball of light
            Zap("rail-end", new[] { Any(.8f, .5f, .2f, 0f), Any(.6f, .4f, .22f, .04f) },
                Burst(new P { name = "spray", trail = .35f, sizeMin = .5f, sizeMax = 1.2f, colour = Fade(Bolt, BoltBody, BoltDeep), size = Shrink(.3f), fall = .5f }, 12, 20, 2.5f, 11f, .18f, .6f, 200, null, 2),
                Burst(new P { name = "scrap", sheet = "bit", cell = 8, rows = 5, frames = 4, sizeMin = .5f, sizeMax = .9f, colour = Fade(Chip, Chip, DarkSmoke, .7f), fall = 1.3f }, 2, 5, 1.5f, 5f, .25f, .55f, 220, null, 1));
            // a scorched spot of the floor still ticking
            Make("rail-floor",
                new P { name = "burnt", sheet = "dot", z = -2, flat = .17f, bursts = new[] { (0f, 26, 44) }, radius = .5f, lifeMin = 1f, lifeMax = 1.9f, sizeMin = .9f, sizeMax = 2.6f, still = .01f, colour = Fade(Scorch, Scorch, ScorchPale, .6f) },
                new P { name = "ember", sheet = "dot", z = -1, flat = .15f, bursts = new[] { (0f, 3, 7) }, radius = .34f, lifeMin = .3f, lifeMax = .8f, sizeMin = .6f, sizeMax = 1.1f, colour = Fade(Spark, Iron, Rust) },
                new P { name = "sparks", flat = .3f, bursts = new[] { (0f, 1, 4), (.16f, 0, 2), (.34f, 0, 2) }, radius = .3f, arc = 130, aim = 90, lifeMin = .14f, lifeMax = .4f, slow = .8f, fast = 3.4f, drag = 1.6f, fall = .9f, trail = .25f,
                        sizeMin = .5f, sizeMax = .9f, colour = Fade(Bolt, BoltBody, BoltDeep) },
                new P { name = "wisp", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, z = -1, bursts = new[] { (.05f, 0, 2), (.3f, 0, 1) }, radius = .2f, lifeMin = .5f, lifeMax = 1f, slow = .1f, fast = .5f, fall = -.12f, noise = .4f,
                        sizeMin = .3f, sizeMax = .6f, colour = Fade(SootPale, Soot, Soot, .3f) });
        }

        static readonly Color RocketSmoke = new Color32(236, 228, 214, 255), RocketSmokeDim = new Color32(178, 170, 160, 255), Dusty = new Color32(122, 104, 86, 255);
        static readonly Color FireLow = new Color32(232, 176, 160, 255), FireLate = new Color32(214, 128, 110, 255), Scorch = new Color32(26, 20, 20, 235), ScorchPale = new Color32(44, 34, 30, 235);
        /// Rolls of flame with their own colours (scripts/fx_heavy_art.py), flying right; never turned.
        static P Blaze(string name, float small, float large, Color from, Color to) => new P { name = name, sheet = "blaze", cell = 48, rows = 8, frames = 8, sizeMin = small, sizeMax = large, colour = Fade(from, from, to, .8f) };

        /// An even pour for one tick of the fire.
        static P Pour(P p, float rate, float slow, float fast, float lifeMin, float lifeMax, float arc, AnimationCurve size, int z, float fall = -.18f, float radius = .06f)
        {
            p.duration = .2f; p.rate = rate; p.slow = slow; p.fast = fast; p.lifeMin = lifeMin; p.lifeMax = lifeMax; p.arc = arc; p.z = z; p.fall = fall; p.radius = Mathf.Max(.02f, radius); p.drag = 1.7f; p.noise = .7f; p.noiseFrequency = .8f;
            if (size != null) p.size = size;
            if (p.name is "body" or "lick") p.bounce = .22f;   // along the floor where it meets it
            return p;
        }
        static P Burst(P p, int lo, int hi, float slow, float fast, float lifeMin, float lifeMax, float arc, AnimationCurve size, int z, float radius = .08f)
        {
            p.duration = .1f; p.bursts = new[] { (0f, lo, hi) }; p.slow = slow; p.fast = fast; p.lifeMin = lifeMin; p.lifeMax = lifeMax; p.arc = arc; p.z = z; p.radius = radius; p.drag = 2.2f; p.noise = .9f;
            if (size != null) p.size = size;
            return p;
        }

        struct B { public float length, height, seconds, again, thick, thin, jag, delay, leaves; public int strands, forks; public bool any; }
        static B Bolted(float length, float height, float seconds, float again, float thick, float thin, float jag, int strands, int forks) =>
            new() { length = length, height = height, seconds = seconds, again = again, thick = thick, thin = thin, jag = jag, strands = strands, forks = forks, leaves = .42f };
        static B Any(float length, float height, float seconds, float delay) => new() { length = length, height = height, seconds = seconds, again = .05f, thick = 2.4f, thin = 1f, jag = .5f, strands = 1, forks = 2, delay = delay, any = true };

        /// Bolts (PixelBolt) with particles round them. A bolt alone still wants a particle system for the pool to count by: one that throws nothing.
        static void Zap(string name, B[] bolts, params P[] layers)
        {
            var root = new GameObject(name);
            foreach (var l in layers) Add(root.transform, l);
            for (int i = 0; i < bolts.Length; i++)
            {
                var go = new GameObject("bolt " + i); go.transform.SetParent(root.transform, false);
                var b = go.AddComponent<PixelBolt>(); var s = bolts[i];
                b.length = s.length; b.height = s.height; b.seconds = s.seconds; b.again = s.again; b.thick = s.thick; b.thin = s.thin; b.jag = s.jag; b.strands = s.strands; b.forks = s.forks; b.delay = s.delay; b.anyAngle = s.any; b.leaves = s.leaves;
                b.material = AssetDatabase.LoadAssetAtPath<Material>(Dir + "bolt.mat");
                if (!b.material)
                {
                    b.material = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"));
                    AssetDatabase.CreateAsset(b.material, Dir + "bolt.mat");
                }
            }
            PrefabUtility.SaveAsPrefabAsset(root, Dir + name + ".prefab");
            Object.DestroyImmediate(root);
        }
    }
}
