// 12-28, three looks that were placeholders. 牛犀犀's 高速风暴 (was a grey ring with twenty sparks on it): a whirlwind, each breath of it a few
// streaks carried part of the way round him, the near side and the far side apart (RhinoStorm.Gust); no ring is ever whole. 雅美's 弓弦绊 (was one green sheet): the
// string, a hair of light, and the dust it whips up. 热烈's paper men and talisman: the scraps they leave as they go off.
// CLI: tools/unity exec ScholayGame.EditorTools.FxCastPrefabs.BuildStorm
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static partial class FxCastPrefabs
    {
        public static void BuildStorm() { Storm(); Trip(); Paper(); AssetDatabase.SaveAssets(); Debug.Log("[FxCast] storm, trip and paper prefabs built"); }

        static readonly Color StormDust = new Color32(178, 158, 134, 255), StormDark = new Color32(104, 90, 80, 255);

        /// Iron going round with the wind: short streaks of uneven length that cool from yellow to rust; some crack once more as they die.
        static P Irons(string name, int lo, int hi, float arc, float slow, float fast, float lifeMin, float lifeMax, float fall)
        {
            var crackle = new P { name = "crackle", bursts = new[] { (0f, 1, 3) }, lifeMin = .1f, lifeMax = .25f, slow = .5f, fast = 2.2f, drag = 2f, fall = .6f, sizeMin = .4f, sizeMax = .8f, colour = Fade(Spark, Iron, Rust) };
            return new P { name = name, z = 2, bursts = new[] { (0f, lo, hi) }, arc = arc, radius = .3f, lifeMin = lifeMin, lifeMax = lifeMax, slow = slow, fast = fast, drag = 1.2f, fall = fall, noise = 1.4f,
                trail = .4f, trailWidth = .6f, sizeMin = .5f, sizeMax = 1.2f, colour = Fade(Spark, Iron, Rust), size = Shrink(.3f), child = crackle, childChance = .3f };
        }

        static void Storm()
        {
            var dusty = Fade(DustPale, StormDust, StormDark, .25f);
            Color air = new Color32(226, 228, 226, 150), thin = new Color32(188, 192, 196, 105), gone = new Color32(150, 150, 152, 0);
            var breath = Fade(air, air, gone, .35f);
            // wide at the foot and narrow at the top, each streak a little nearer or farther than its fellows
            P Breath(float a, float up, float from, float over, float life, int hi, float width, float at) => new P { name = "air", z = -1, sweep = new Vector4(a, a * .36f, from, from + over), offset = new Vector2(0f, up),
                bursts = new[] { (at, 0, hi) }, radius = .16f, lifeMin = life, lifeMax = life, trail = .62f, trailWidth = width, sizeMin = .3f, sizeMax = .5f, colour = width > 1f ? breath : Fade(thin, air, gone, .4f) };
            P Embers(float a, float up, float from, float over, float life, int hi, float at) => new P { name = "iron", z = 2, sweep = new Vector4(a, a * .36f, from, from + over), offset = new Vector2(0f, up),
                bursts = new[] { (at, 0, hi), (at + .07f, 0, 2) }, radius = .35f, lifeMin = life, lifeMax = life, trail = .34f, trailWidth = .55f, sizeMin = .5f, sizeMax = 1.3f, noise = 1f, colour = Fade(Spark, Iron, Rust), size = Shrink(.35f),
                child = new P { name = "crackle", bursts = new[] { (0f, 1, 3) }, lifeMin = .1f, lifeMax = .25f, slow = .5f, fast = 2.4f, drag = 2f, fall = .6f, sizeMin = .4f, sizeMax = .8f, colour = Fade(Spark, Iron, Rust) }, childChance = .25f };
            P Dirt(float a, float from, float over, float life, int hi, float at) => new P { name = "dust", sheet = "smoke", cell = 32, rows = 8, frames = 7, turned = true, sweep = new Vector4(a, a * .36f, from, from + over), offset = new Vector2(0f, .08f),
                bursts = new[] { (at, 0, hi) }, radius = .3f, lifeMin = life, lifeMax = life, fall = -.03f, noise = .5f, sizeMin = .45f, sizeMax = .95f, colour = dusty };
            P Bits(float a, float from, float over, float life, float at) => new P { name = "grit", z = 1, sweep = new Vector4(a, a * .36f, from, from + over), offset = new Vector2(0f, .1f),
                bursts = new[] { (at, 0, 4) }, radius = .4f, lifeMin = life, lifeMax = life, noise = 1.2f, sizeMin = .5f, sizeMax = 1f, colour = Fade(StormDust, StormDust, StormDark, .4f) };
            foreach (bool near in new[] { true, false })
            {
                float o = near ? 180f : 0f;   // the near side runs from his left to his right, the far side back again
                Make(near ? "storm-near" : "storm-far",
                    Breath(3.5f, .12f, o - 12f, 176f, .5f, 2, 1.35f, 0f), Breath(3.1f, .45f, o + 30f, 150f, .42f, 2, .75f, .05f), Breath(2.6f, .95f, o - 25f, 190f, .44f, 2, 1.2f, .02f),
                    Breath(2.1f, 1.5f, o + 12f, 170f, .38f, 2, .85f, .08f), Breath(1.6f, 2.05f, o - 8f, 200f, .36f, 2, 1.05f, .04f),
                    Embers(3.3f, .3f, o - 5f, 140f, .36f, 3, 0f), Embers(2.5f, 1.1f, o + 40f, 150f, .34f, 3, .06f), Embers(1.8f, 1.8f, o + 5f, 170f, .33f, 2, .03f),
                    Dirt(3.4f, o + 5f, 120f, .62f, 5, 0f), Dirt(3f, o + 70f, 110f, .7f, 4, .06f), Bits(3.3f, o, 160f, .5f, .03f));
            }

            // let go: out over the floor and off into the room, more ahead than behind
            var roll = Low("dust", 7, 11, .62f, 60, 8, dusty); roll.slow = 2f; roll.fast = 7f; roll.radius = .8f; roll.lifeMin = .45f; roll.lifeMax = 1f;
            var back = Low("dust back", 4, 6, .5f, 50, 170, dusty); back.slow = 1.5f; back.fast = 5f; back.radius = .7f; back.lifeMin = .4f; back.lifeMax = .9f;
            Blown("storm-end", new[] { new Wisp(0, 1.1f, .15f, 8f, .2f, 1f, .9f), new Wisp(2, 1f, .7f, 6.4f, 1.8f, .9f, .75f, .03f), new Wisp(11, -1f, .05f, -6.4f, .1f, .9f, .7f, .02f), new Wisp(10, -.6f, .8f, -4.2f, 2.6f, .6f, .6f, .05f) },
                At(roll, 0f, -.4f), At(back, 0f, -.4f), Haze("haze", 3, 6, .7f, Fade(StormDust, StormDust, StormDark, .3f)),
                Irons("iron ahead", 14, 22, 100, 4f, 15f, .3f, .9f, .8f), Irons("iron up", 5, 9, 70, 4f, 11f, .4f, 1f, 1f), Aimed(Irons("iron back", 6, 11, 80, 3f, 11f, .3f, .8f, .8f), 170),
                Chunks("stones", 3, 6, 120, 50, 6.5f, .9f));
        }
        /// The way along the ellipse as speeds over the particle's life; each keeps to its own size of it.
        static void Sweep(ParticleSystem ps, P l)
        {
            const int Keys = 12;
            float from = l.sweep.z * Mathf.Deg2Rad, over = (l.sweep.w - l.sweep.z) * Mathf.Deg2Rad;
            Keyframe[] x0 = new Keyframe[Keys + 1], x1 = new Keyframe[Keys + 1], y0 = new Keyframe[Keys + 1], y1 = new Keyframe[Keys + 1];
            for (int i = 0; i <= Keys; i++)
            {
                float u = i / (float)Keys, a = from + over * u;
                float vx = -Mathf.Sin(a) * l.sweep.x * over / l.lifeMax, vy = Mathf.Cos(a) * l.sweep.y * over / l.lifeMax;
                x0[i] = new Keyframe(u, vx * .8f); x1[i] = new Keyframe(u, vx * 1.04f);
                y0[i] = new Keyframe(u, vy * .8f); y1[i] = new Keyframe(u, vy * 1.04f);
            }
            AnimationCurve Smooth(Keyframe[] k) { var c = new AnimationCurve(k); for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f); return c; }
            var v = ps.velocityOverLifetime;
            v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
            v.x = new ParticleSystem.MinMaxCurve(1f, Smooth(x0), Smooth(x1));
            v.y = new ParticleSystem.MinMaxCurve(1f, Smooth(y0), Smooth(y1));
            v.z = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 0f), AnimationCurve.Constant(0f, 1f, 0f));
            ps.transform.localPosition += new Vector3(Mathf.Cos(from) * l.sweep.x, Mathf.Sin(from) * l.sweep.y, 0f);
        }

        static P Aimed(P p, float aim) { p.aim = aim; return p; }

        /// Drawn from her foot to the right, 4.6 long (YamiPracticeMartial.SweepLength).
        static void Trip()
        {
            Color pale = new Color32(240, 246, 226, 255), leaf = new Color32(170, 200, 132, 255), dim = new Color32(96, 118, 82, 255);
            var dusty = Fade(DustPale, Dust, DustDark, .15f);
            P String(string name, float at, float y, float width) => new P { name = name, z = 1, offset = new Vector2(0f, y), bursts = new[] { (at, 1, 1) }, arc = 2f, lifeMin = .17f, lifeMax = .2f, slow = 25f, fast = 29f, drag = .8f,
                trail = .8f, trailWidth = width, sizeMin = .4f, sizeMax = .7f, colour = Fade(pale, leaf, dim, .7f) };
            P Puff(int i, float x) { var p = At(Low("dust " + i, 2, 5, .4f + .09f * (i % 2), 50, 14, dusty, .02f + x * .03f), x, -.04f); p.slow = 1f; p.fast = 3.4f; return p; }
            P Bits(int i, float x) { var p = At(Grit(1, 4, 60, 34), x, -.04f); p.name = "grit " + i; p.bursts = new[] { (.02f + x * .03f, 0, 4) }; return p; }
            Make("trip-string", String("string", 0f, 0f, .55f), String("string 2", .02f, .05f, .3f),
                Puff(0, .5f), Puff(1, 1.5f), Puff(2, 2.3f), Puff(3, 3.5f), Puff(4, 4.3f), Bits(0, .9f), Bits(1, 2.6f), Bits(2, 3.9f));
        }

        /// Torn paper, its edges burning, coming down slowly; a little ash and smoke.
        static void Paper()
        {
            Color paper = new Color32(236, 224, 160, 255), singed = new Color32(156, 98, 46, 255);
            Make("paper-scraps",
                new P { name = "scraps", sheet = "flake", cell = 8, rows = 5, frames = 4, z = 2, turned = true, bursts = new[] { (0f, 5, 9) }, radius = .12f, arc = 230, aim = 70, lifeMin = .5f, lifeMax = 1.1f, slow = .8f, fast = 4.4f,
                        drag = 3f, fall = .35f, noise = 1.1f, noiseFrequency = .7f, sizeMin = .7f, sizeMax = 1.5f, colour = Fade(paper, singed, AshDark, .75f) },
                new P { name = "sparks", z = 1, bursts = new[] { (0f, 2, 6) }, arc = 260, aim = 60, lifeMin = .15f, lifeMax = .4f, slow = 1.5f, fast = 5f, drag = 2.4f, fall = .6f, trail = .3f, trailWidth = .5f, sizeMin = .4f, sizeMax = .8f,
                        colour = Fade(Hot, Ember, Crust), size = Shrink(.3f) },
                Haze("smoke", 1, 3, .3f, Fade(Ash, Ash, AshDark, .3f)));
        }
    }
}
