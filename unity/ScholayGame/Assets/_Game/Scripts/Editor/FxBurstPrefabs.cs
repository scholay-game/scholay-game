// Builds the particle prefabs of FxBurst (Resources/FxParticles) from the numbers below, so a look is changed here and
// rebuilt, not by hand in the inspector. Sheets: scripts/fx_loose_art.py (a row = one look, a column = one frame).
// CLI: tools/unity exec ScholayGame.EditorTools.FxBurstPrefabs.Build
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class FxBurstPrefabs
    {
        const string Dir = "Assets/_Game/Resources/FxParticles/";

        /// One layer: `sheet` cut into rows × frames cells. Angles in degrees from straight ahead; `spread` either side.
        class Layer
        {
            public string sheet; public int cell, rows, frames, scale = 1, z;
            public int min, max; public float at, over;                    // how many, and spread over how long
            public float lifeMin, lifeMax, angle, spread, slow, fast, fall, drag, around;
            public bool lit, flips; public Color ink = Color.white;
        }

        static readonly Color Dust = new Color(.52f, .43f, .34f), Grit = new Color(.6f, .52f, .43f), Steam = new Color(.56f, .53f, .5f, .8f);

        public static void Build()
        {
            // A hit: one lopsided splat, then iron filings thrown to one side, a few bursting again late.
            Make("hit", Splat(1, 0f), Streak("75", 75, 14, 0, 3, 2f, 4.6f), Streak("45", 45, 16, 2, 5, 2.4f, 6f),
                Streak("12", 12, 14, 2, 5, 2.6f, 6.6f), Streak("n25", -25, 12, 0, 3, 2f, 4.4f), Pops(0, 3, .06f, .16f, .45f));
            Make("hit-heavy", Splat(2, 0f), Streak("75", 75, 16, 1, 4, 3f, 6.2f), Streak("45", 45, 18, 4, 8, 3f, 8f),
                Streak("12", 12, 16, 4, 8, 3f, 8.6f), Streak("n25", -25, 14, 1, 4, 2.4f, 5.6f), Pops(1, 4, .06f, .2f, .6f));
            Crit();
            // An enemy going to dust: a few puffs of unequal size one after another, leaning the way it was hit, and scraps.
            Make("vanish", Puff(2, 0, 1, .03f, .08f, .1f, .8f), Puff(1, 6, 11, 0f, .2f, .3f, 2.6f),
                new Layer { sheet = "bit", cell = 8, rows = 5, frames = 4, z = 1, min = 4, max = 9, lifeMin = .35f, lifeMax = .75f, angle = 58, spread = 34, slow = 1.6f, fast = 4.4f, fall = 1.5f, drag = .6f, around = .2f, lit = true, flips = true });
            BuildBosses();
            Thopter();
            Plain("crit-back");
            AssetDatabase.SaveAssets();
            Debug.Log("[FxBurst] prefabs built");
        }

        /// A critical hit (主创 12-25 「暴击的特效要做好」; scripts/crit_art.py): a torn red gash, scraps and embers all flung the way
        /// the blow drives, no white and no wide flash. CLI: tools/unity exec ScholayGame.EditorTools.FxBurstPrefabs.BuildCrit
        public static void BuildCrit() { Crit(); Plain("crit-back"); AssetDatabase.SaveAssets(); Debug.Log("[FxBurst] critical hit built"); }

        static void Crit() => Make("crit",
            new Layer { sheet = "gash", cell = 48, rows = 7, frames = 5, scale = 2, z = 2, min = 1, max = 1, lifeMin = .2f, lifeMax = .27f },
            new Layer { sheet = "gash", cell = 48, rows = 7, frames = 5, z = 3, min = 0, max = 2, at = .05f, over = .08f, lifeMin = .16f, lifeMax = .24f, around = .3f },
            new Layer { sheet = "shred", cell = 12, rows = 8, frames = 4, scale = 2, z = 4, min = 1, max = 3, over = .03f, lifeMin = .36f, lifeMax = .62f, angle = 28, spread = 20, slow = 3.2f, fast = 7.4f, fall = 1.9f, drag = 1.1f, around = .08f },
            new Layer { sheet = "shred", cell = 12, rows = 8, frames = 4, z = 4, min = 5, max = 10, over = .06f, lifeMin = .28f, lifeMax = .6f, angle = 20, spread = 30, slow = 2.4f, fast = 9f, fall = 1.6f, drag = 1.4f, around = .12f },
            Ember("45", 40, 3, 6), Ember("12", 10, 4, 8), Pops(1, 3, .1f, .2f, .7f));
        static Layer Ember(string name, float angle, int min, int max)
        {
            var l = Streak(name, angle, 15, min, max, 3.6f, 9.6f);
            l.ink = new Color(1f, .74f, .5f);   // the streaks' white-hot heads down to amber
            return l;
        }

        /// What a boss throws off as it loses its temper (Enemy.RageFx), and the motes in 讲解员's light.
        public static void BuildBosses()
        {
            // one of the clouds of a ring of dust: low, outwards, rolling on
            Make("boss-dust", new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, scale = 2, z = 0, min = 1, max = 2, over = .1f, lifeMin = .5f, lifeMax = .85f, angle = 7, spread = 9, slow = 1.6f, fast = 4.2f, drag = 2.2f, fall = -.03f, around = .25f, lit = true, flips = true },
                new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, z = 1, min = 2, max = 4, at = .05f, over = .22f, lifeMin = .4f, lifeMax = .8f, angle = 14, spread = 18, slow = 1f, fast = 5f, drag = 2.6f, around = .3f, lit = true, flips = true },
                new Layer { sheet = "bit", cell = 8, rows = 5, frames = 4, z = 1, min = 0, max = 3, lifeMin = .3f, lifeMax = .6f, angle = 34, spread = 24, slow = 1.6f, fast = 4f, fall = 1.4f, drag = .4f, around = .2f, lit = true, flips = true });
            Make("screen-shards", new Layer { sheet = "shard", cell = 14, rows = 8, frames = 4, scale = 2, z = 1, min = 4, max = 8, over = .06f, lifeMin = .55f, lifeMax = 1f, angle = 52, spread = 40, slow = 2.4f, fast = 6f, fall = 1.3f, drag = .5f, around = .25f },
                new Layer { sheet = "shard", cell = 14, rows = 8, frames = 4, z = 2, min = 6, max = 12, over = .12f, lifeMin = .4f, lifeMax = .9f, angle = 60, spread = 65, slow = 1.4f, fast = 5.4f, fall = 1.1f, drag = .7f, around = .35f });
            Make("chips-fly", new Layer { sheet = "chip", cell = 32, rows = 1, frames = 6, z = 1, min = 3, max = 6, over = .12f, lifeMin = .7f, lifeMax = 1.05f, angle = 62, spread = 34, slow = 3.6f, fast = 7.2f, fall = 1.5f, drag = .2f, around = .25f, lit = true },
                new Layer { sheet = "die", cell = 32, rows = 1, frames = 8, z = 2, min = 0, max = 2, at = .04f, over = .1f, lifeMin = .8f, lifeMax = 1.1f, angle = 66, spread = 26, slow = 4f, fast = 7f, fall = 1.5f, drag = .2f, around = .2f, lit = true });
            Make("gavel-break", new Layer { sheet = "splinter", cell = 16, rows = 6, frames = 4, scale = 2, z = 1, min = 2, max = 4, over = .05f, lifeMin = .45f, lifeMax = .8f, angle = 56, spread = 44, slow = 2.2f, fast = 5.4f, fall = 1.4f, drag = .4f, around = .25f, lit = true },
                new Layer { sheet = "splinter", cell = 16, rows = 6, frames = 4, z = 2, min = 3, max = 8, over = .1f, lifeMin = .35f, lifeMax = .75f, angle = 64, spread = 60, slow = 1.6f, fast = 5f, fall = 1.2f, drag = .5f, around = .35f, lit = true },
                new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, z = 0, min = 1, max = 3, over = .08f, lifeMin = .35f, lifeMax = .7f, angle = 30, spread = 50, slow = .6f, fast = 2.2f, drag = 2.4f, fall = -.04f, around = .4f, lit = true, flips = true, ink = Dust });
            Make("stone-break", new Layer { sheet = "bit", cell = 8, rows = 5, frames = 4, scale = 2, z = 1, min = 3, max = 7, over = .05f, lifeMin = .4f, lifeMax = .8f, angle = 54, spread = 50, slow = 1.8f, fast = 5f, fall = 1.4f, drag = .4f, around = .35f, lit = true, flips = true, ink = Grit },
                new Layer { sheet = "bit", cell = 8, rows = 5, frames = 4, z = 2, min = 4, max = 9, over = .1f, lifeMin = .35f, lifeMax = .7f, angle = 62, spread = 62, slow = 1.4f, fast = 5.6f, fall = 1.2f, drag = .5f, around = .4f, lit = true, flips = true, ink = Grit },
                new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, scale = 2, z = 0, min = 1, max = 3, over = .08f, lifeMin = .4f, lifeMax = .8f, angle = 24, spread = 46, slow = .6f, fast = 2.6f, drag = 2.4f, fall = -.04f, around = .5f, lit = true, flips = true, ink = Dust });
            // a few grains off the stone where a blow rings off it
            Make("stone-tick", new Layer { sheet = "bit", cell = 8, rows = 5, frames = 4, z = 1, min = 2, max = 4, over = .03f, lifeMin = .2f, lifeMax = .45f, angle = 36, spread = 42, slow = 1.6f, fast = 4.4f, fall = 1.2f, drag = .5f, around = .06f, lit = true, flips = true, ink = Grit });
            // steam off stew; the same out of a yak's nostrils
            Make("steam-puff", new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, z = 0, min = 1, max = 2, over = .2f, lifeMin = .7f, lifeMax = 1.2f, angle = 84, spread = 16, slow = .5f, fast = 1.1f, drag = .7f, fall = -.05f, around = .15f, lit = true, flips = true, ink = Steam });
            Make("nose-steam", new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, z = 1, min = 2, max = 4, over = .1f, lifeMin = .3f, lifeMax = .6f, angle = -18, spread = 14, slow = 2.4f, fast = 4.6f, drag = 3f, fall = -.04f, around = .05f, lit = true, flips = true, ink = Steam });
            Make("brick-fly", new Layer { sheet = "brick", cell = 20, rows = 5, frames = 4, scale = 2, z = 1, min = 3, max = 6, over = .08f, lifeMin = .6f, lifeMax = 1f, angle = 44, spread = 34, slow = 3f, fast = 7.4f, fall = 1.5f, drag = .2f, around = .4f, lit = true },
                new Layer { sheet = "brick", cell = 20, rows = 5, frames = 4, z = 2, min = 4, max = 9, over = .12f, lifeMin = .4f, lifeMax = .9f, angle = 52, spread = 52, slow = 2f, fast = 7f, fall = 1.3f, drag = .3f, around = .5f, lit = true },
                new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, scale = 2, z = 0, min = 2, max = 4, over = .14f, lifeMin = .5f, lifeMax = .95f, angle = 20, spread = 40, slow = 1f, fast = 3.6f, drag = 2f, fall = -.04f, around = .6f, lit = true, flips = true, ink = Dust });
            // a crate goes to pieces
            Make("crate-break", new Layer { sheet = "crate", cell = 20, rows = 6, frames = 4, scale = 2, z = 1, min = 3, max = 6, over = .06f, lifeMin = .5f, lifeMax = .9f, angle = 58, spread = 48, slow = 2.4f, fast = 6f, fall = 1.4f, drag = .3f, around = .4f, lit = true },
                new Layer { sheet = "crate", cell = 20, rows = 6, frames = 4, z = 2, min = 4, max = 9, over = .1f, lifeMin = .35f, lifeMax = .8f, angle = 64, spread = 64, slow = 1.6f, fast = 5.4f, fall = 1.2f, drag = .4f, around = .5f, lit = true },
                new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, scale = 2, z = 0, min = 1, max = 3, over = .1f, lifeMin = .4f, lifeMax = .8f, angle = 26, spread = 48, slow = .6f, fast = 2.4f, drag = 2.4f, fall = -.04f, around = .5f, lit = true, flips = true, ink = Dust });
            // a blow that rings off a blade: a few hot chips, away from it
            Make("metal-tick", new Layer { sheet = "bit", cell = 8, rows = 5, frames = 4, z = 2, min = 4, max = 7, lifeMin = .16f, lifeMax = .34f, angle = 28, spread = 40, slow = 2.6f, fast = 6.5f, fall = 1.5f, drag = .5f, around = .12f, ink = new Color(1f, .78f, .42f) });
            // iron and buckles off what a crane drops
            Make("metal-fly", new Layer { sheet = "metal", cell = 16, rows = 6, frames = 4, scale = 2, z = 1, min = 2, max = 4, over = .05f, lifeMin = .45f, lifeMax = .8f, angle = 60, spread = 46, slow = 2.4f, fast = 5.6f, fall = 1.6f, drag = .3f, around = .35f, lit = true },
                new Layer { sheet = "metal", cell = 16, rows = 6, frames = 4, z = 2, min = 3, max = 7, over = .08f, lifeMin = .35f, lifeMax = .7f, angle = 68, spread = 62, slow = 1.6f, fast = 5f, fall = 1.4f, drag = .4f, around = .4f, lit = true });
            // bits of a dream that broke
            Make("dream-bits", new Layer { sheet = "dream", cell = 16, rows = 7, frames = 4, scale = 2, z = 1, min = 4, max = 8, over = .08f, lifeMin = .35f, lifeMax = .75f, angle = 62, spread = 74, slow = 1.2f, fast = 4.2f, fall = .7f, drag = .7f, around = .25f, lit = true });
            Make("beam-motes", new Layer { sheet = "mote", cell = 4, rows = 4, frames = 4, z = 1, min = 2, max = 5, over = .1f, lifeMin = .4f, lifeMax = .9f, angle = 80, spread = 70, slow = .15f, fast = .9f, drag = .8f, fall = -.04f, around = .7f });
        }

        /// 牛犀犀's 扑翼机 alone: the wind it throws along the floor to one side, a wisp of that while it hangs there, and its exhaust.
        /// CLI: tools/unity exec ScholayGame.EditorTools.FxBurstPrefabs.BuildThopter
        public static void BuildThopter()
        {
            Thopter();
            AssetDatabase.SaveAssets();
            Debug.Log("[FxBurst] thopter prefabs built");
        }

        static void Thopter()
        {
            Make("thopter-wash", Blown(2, 0, 2, .16f, 4f, 9f, .6f), Blown(1, 7, 12, .3f, 2.5f, 12f, 1.3f),
                new Layer { sheet = "bit", cell = 8, rows = 5, frames = 4, z = 1, min = 4, max = 8, over = .1f, lifeMin = .35f, lifeMax = .75f, angle = 24, spread = 18, slow = 2.5f, fast = 6.5f, fall = 1.4f, drag = .8f, around = .5f, lit = true, flips = true });
            // out of breath, and refusing to start: black smoke
            var soot = new Color(.17f, .16f, .16f, 1f);
            Make("thopter-smoke", new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, min = 1, max = 2, over = .05f, lifeMin = .5f, lifeMax = 1f, angle = 28, spread = 24, slow = .8f, fast = 2.2f, fall = -.12f, drag = 1.5f, around = .08f, lit = true, flips = true, ink = soot });
            Make("thopter-cough", new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, scale = 1, min = 5, max = 8, over = .12f, lifeMin = .5f, lifeMax = 1.1f, angle = 24, spread = 26, slow = 1f, fast = 4f, fall = -.12f, drag = 2.4f, around = .1f, lit = true, flips = true, ink = soot },
                new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, scale = 2, min = 0, max = 1, at = .04f, lifeMin = .6f, lifeMax = .9f, angle = 30, spread = 16, slow = 1f, fast = 2.2f, fall = -.1f, drag = 2f, lit = true, flips = true, ink = soot });
            Make("thopter-draft", Blown(1, 1, 3, .1f, .8f, 2.6f, .3f));
            Make("thopter-jet", new Layer { sheet = "streak12", cell = 16, rows = 4, frames = 5, z = 1, min = 1, max = 2, over = .05f, lifeMin = .1f, lifeMax = .22f, angle = 2, spread = 9, slow = 2.5f, fast = 5f, drag = 1f, around = .05f },
                new Layer { sheet = "smoke", cell = 32, rows = 8, frames = 7, min = 0, max = 1, at = .04f, lifeMin = .35f, lifeMax = .7f, angle = 14, spread = 16, slow = .8f, fast = 2f, fall = -.05f, drag = 1.6f, around = .06f, lit = true, flips = true });
        }
        static Layer Blown(int scale, int min, int max, float over, float slow, float fast, float around) => new()
            { sheet = "smoke", cell = 32, rows = 8, frames = 7, scale = scale, min = min, max = max, over = over, lifeMin = .4f, lifeMax = .85f, angle = 9, spread = 11, slow = slow, fast = fast, drag = 3f, fall = -.03f, around = around, lit = true, flips = true };

        static Layer Splat(int scale, float at, float slow = 1f) => new() { sheet = "splat", cell = 48, rows = 7, frames = 5, scale = scale, z = 2, min = 1, max = 1, at = at, lifeMin = .2f * slow, lifeMax = .27f * slow };
        static Layer Streak(string name, float angle, float spread, int min, int max, float slow, float fast, int scale = 1) => new()
            { sheet = "streak" + name, cell = 16, rows = 4, frames = 5, scale = scale, z = 1, min = min, max = max, over = .03f, lifeMin = .16f, lifeMax = .5f, angle = angle, spread = spread, slow = slow, fast = fast, fall = 1.1f, drag = 1.6f, around = .05f };
        static Layer Pops(int min, int max, float at, float over, float around) => new()
            { sheet = "pop", cell = 24, rows = 6, frames = 5, scale = 1, z = 3, min = min, max = max, at = at, over = over, lifeMin = .14f, lifeMax = .24f, around = around, angle = 30, spread = 40, slow = .2f, fast = 1.2f, flips = true };
        static Layer Puff(int scale, int min, int max, float at, float over, float around, float fast) => new()
            { sheet = "smoke", cell = 32, rows = 8, frames = 7, scale = scale, z = 0, min = min, max = max, at = at, over = over, lifeMin = .38f, lifeMax = .72f, angle = 48, spread = 64, slow = .3f, fast = fast, drag = 2.4f, fall = -.06f, around = around, lit = true, flips = true };

        static void Make(string name, params Layer[] layers)
        {
            var root = new GameObject(name);
            foreach (var l in layers) Add(root.transform, l);
            PrefabUtility.SaveAsPrefabAsset(root, Dir + name + ".prefab");
            Object.DestroyImmediate(root);
        }

        static void Add(Transform root, Layer l)
        {
            var go = new GameObject(l.sheet + " x" + l.scale);
            go.transform.SetParent(root, false);
            // the shape throws along its own right; its middle direction is `angle` up from straight ahead
            go.transform.localRotation = Quaternion.Euler(0f, 0f, l.angle);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = false; main.duration = Mathf.Max(.1f, l.at + l.over + .05f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(l.lifeMin, l.lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(l.slow, l.fast);
            main.startSize = l.cell * l.scale * FxBurst.Texel;
            main.startRotation = 0f; main.startColor = l.ink;
            main.gravityModifier = l.fall;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;
            var emission = ps.emission;
            emission.enabled = true; emission.rateOverTime = 0f;
            // spread over time in up to three uneven beats
            int beats = l.over > 0f && l.max > 1 ? 3 : 1;
            var bursts = new List<ParticleSystem.Burst>();
            for (int b = 0; b < beats; b++)
            {
                int lo = beats == 1 ? l.min : b == 0 ? (l.min + 1) / 2 : 0, hi = beats == 1 ? l.max : Mathf.Max(lo, Mathf.CeilToInt(l.max * (b == 0 ? .6f : .4f)));
                bursts.Add(new ParticleSystem.Burst(l.at + l.over * new[] { 0f, .38f, 1f }[b], new ParticleSystem.MinMaxCurve(lo, hi)));
            }
            emission.SetBursts(bursts.ToArray());
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = Mathf.Max(.001f, l.around); shape.radiusThickness = 1f;
            shape.arc = Mathf.Max(.1f, l.spread * 2f);
            shape.rotation = new Vector3(0f, 0f, -l.spread);
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = l.drag > 0f; drag.limit = 1000f; drag.dampen = 0f; drag.drag = l.drag;
            drag.multiplyDragByParticleSize = false; drag.multiplyDragByParticleVelocity = false;
            var frames = ps.textureSheetAnimation;
            frames.enabled = true; frames.mode = ParticleSystemAnimationMode.Grid;
            frames.numTilesX = l.frames; frames.numTilesY = l.rows;
            frames.animation = ParticleSystemAnimationType.SingleRow; frames.rowMode = ParticleSystemAnimationRowMode.Random;
            frames.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            frames.cycleCount = l.sheet is "bit" or "chip" or "die" or "shard" or "splinter" or "brick" or "shred" ? 2 : 1;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard; r.alignment = ParticleSystemRenderSpace.View;
            r.sharedMaterial = Ink(l.sheet, l.lit);
            r.sortingOrder = l.z; r.minParticleSize = 0f; r.maxParticleSize = 10f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// Pixels as drawn: no smoothing, no compression, no mipmaps.
        static void Plain(string sheet)
        {
            string at = Dir + sheet + ".png";
            var import = (TextureImporter)AssetImporter.GetAtPath(at);
            if (import.filterMode != FilterMode.Point || import.textureCompression != TextureImporterCompression.Uncompressed || import.mipmapEnabled)
            {
                import.filterMode = FilterMode.Point; import.textureCompression = TextureImporterCompression.Uncompressed;
                import.mipmapEnabled = false; import.npotScale = TextureImporterNPOTScale.None; import.alphaIsTransparency = true;
                import.SaveAndReimport();
            }
        }

        /// One material a sheet: smoke and scraps take the room's light, hot iron shines by itself (plain, nothing added).
        static Material Ink(string sheet, bool lit)
        {
            Plain(sheet);
            string at = Dir + sheet + ".png", path = Dir + sheet + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find(lit ? "Universal Render Pipeline/2D/Sprite-Lit-Default" : "Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (!m) AssetDatabase.CreateAsset(m = new Material(shader), path);
            m.shader = shader;
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(at);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
