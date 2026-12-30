// 雅美's ground wave in a beast's body (hold K, YamiFormMoves.AirPulse) as a particle prefab: every gust of the painting is a
// particle system of its own (Unity turns no picture, so a gust keeps the angle it was painted at), pushed out from the feet
// and slowed by the air. Each play leaves some out and rolls new speeds and lengths of life. Sheet: scripts/cut_air.py.
// CLI: tools/unity exec ScholayGame.EditorTools.FxWavePrefabs.Build
using System;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class FxWavePrefabs
    {
        const string Dir = "Assets/_Game/Resources/FxParticles/";
        [Serializable] class Gust { public float x, y, dx, dy; public int size; }
        [Serializable] class Sheet { public int cellX, cellY, rows, frames; public Gust[] gusts; }

        const float Drag = 5.5f, Pushed = .34f;   // how fast the air slows; the share of its way out that a gust is seen to travel

        public static void Build()
        {
            var s = JsonUtility.FromJson<Sheet>(System.IO.File.ReadAllText("../../game-assets/forms-pixellab/design/giraffe-air.json"));
            var root = new GameObject("air-pulse");
            var ink = Ink("air-gust", false);
            for (int i = 0; i < s.rows; i++)
            {
                var g = s.gusts[i]; var way = new Vector2(g.dx, g.dy); float far = way.magnitude * Pushed;
                var ps = Make(root.transform, "gust " + i, way, new Vector2(g.x, g.y) - way * Pushed, ink, 0);
                var main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.44f, .64f); main.startDelay = new ParticleSystem.MinMaxCurve(0f, .07f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(far * Drag * .85f, far * Drag * 1.25f);
                main.startSize3D = true; main.startSizeX = s.cellX * FxBurst.Texel; main.startSizeY = s.cellY * FxBurst.Texel; main.startSizeZ = 1f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, .7f), Color.white);
                ps.emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1, (short)(g.size > 1400 ? 1 : 2), 1, .1f) { probability = .84f } });
                if (g.size <= 1400) { var shape = ps.shape; shape.arc = 16f; shape.rotation = new Vector3(0f, 0f, -8f); shape.radius = .3f; }
                Frames(ps, s.frames, s.rows, i);
            }
            // what the air picks up on its way: low vapour and grains of rime, more to one side than the other
            Kicked(root.transform, "smoke", 32, 8, 7, 3, 6, new Color(.72f, .8f, .88f, .55f), .5f, .8f, 1f, 2.6f, -.02f);
            Kicked(root.transform, "bit", 8, 5, 4, 3, 7, new Color(.78f, .9f, 1f, 1f), .3f, .55f, 1.6f, 4f, .5f);
            PrefabUtility.SaveAsPrefabAsset(root, Dir + "air-pulse.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            Drawn(s, ink);
            AssetDatabase.SaveAssets();
            Debug.Log("[FxBurst] air-pulse, air-draw built");
        }

        /// K charging: the same gusts the other way, short ones only, drawn in over the floor to its hooves and gone there.
        static void Drawn(Sheet s, Material ink)
        {
            var root = new GameObject("air-draw");
            for (int i = 0; i < s.rows; i++)
            {
                var g = s.gusts[i]; if (g.size > 1400) continue;
                var way = new Vector2(g.dx, g.dy); float far = way.magnitude * .8f;
                var ps = Make(root.transform, "gust " + i, -way, new Vector2(g.x, g.y) * .72f, ink, 0);
                var main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.2f, .32f); main.startDelay = new ParticleSystem.MinMaxCurve(0f, .06f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(far * 1.6f, far * 2.6f);
                main.startSize3D = true; main.startSizeX = s.cellX * FxBurst.Texel; main.startSizeY = s.cellY * FxBurst.Texel; main.startSizeZ = 1f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, .45f), new Color(1f, 1f, 1f, .8f));
                var drag = ps.limitVelocityOverLifetime; drag.enabled = false;
                ps.emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) { probability = .4f } });
                Frames(ps, s.frames, s.rows, i);
                var f = ps.textureSheetAnimation; f.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .6f, 1f, 0f));
            }
            PrefabUtility.SaveAsPrefabAsset(root, Dir + "air-draw.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        internal static ParticleSystem Make(Transform root, string name, Vector2 way, Vector2 from, Material ink, int z)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false); go.transform.localPosition = from;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = false; main.duration = .2f; main.maxParticles = 16; main.startRotation = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission; emission.enabled = true; emission.rateOverTime = 0f;
            var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = .04f; shape.arc = 4f; shape.rotation = new Vector3(0f, 0f, -2f);
            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true; drag.limit = 1000f; drag.dampen = 0f; drag.drag = Drag; drag.multiplyDragByParticleSize = false; drag.multiplyDragByParticleVelocity = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard; r.alignment = ParticleSystemRenderSpace.View; r.sharedMaterial = ink; r.sortingOrder = z;
            r.minParticleSize = 0f; r.maxParticleSize = 10f; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        internal static void Frames(ParticleSystem ps, int columns, int rows, int row)
        {
            var f = ps.textureSheetAnimation;
            f.enabled = true; f.mode = ParticleSystemAnimationMode.Grid; f.numTilesX = columns; f.numTilesY = rows; f.animation = ParticleSystemAnimationType.SingleRow;
            f.rowMode = row < 0 ? ParticleSystemAnimationRowMode.Random : ParticleSystemAnimationRowMode.Custom; f.rowIndex = Mathf.Max(0, row); f.cycleCount = 1;
            // out quickly, whole for a moment, then a longer end
            f.frameOverTime = new ParticleSystem.MinMaxCurve(1f, row < 0 ? AnimationCurve.Linear(0f, 0f, 1f, 1f) :
                new AnimationCurve(new Keyframe(0f, 0f, 2.6f, 2.6f), new Keyframe(.28f, .42f, 1f, 1f), new Keyframe(1f, .999f, .8f, .8f)));
        }

        static void Kicked(Transform root, string sheet, int cell, int rows, int columns, int min, int max, Color ink, float brief, float lasting, float slow, float fast, float fall)
        {
            var ps = Make(root, sheet, Vector2.right, Vector2.zero, Ink(sheet, true), 1);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(brief, lasting); main.startSpeed = new ParticleSystem.MinMaxCurve(slow, fast);
            main.startSize = cell * FxBurst.Texel; main.startColor = ink; main.gravityModifier = fall; main.duration = .4f;
            ps.emission.SetBursts(new[] { new ParticleSystem.Burst(.08f, (short)(min / 2), (short)(max / 2)), new ParticleSystem.Burst(.2f, (short)(min - min / 2), (short)(max - max / 2)) });
            var shape = ps.shape; shape.radius = 4.9f; shape.radiusThickness = .5f; shape.arc = 360f; shape.rotation = Vector3.zero; shape.scale = new Vector3(1f, .27f, 1f);
            Frames(ps, columns, rows, -1);
        }

        internal static Material Ink(string sheet, bool lit)
        {
            string at = Dir + sheet + ".png", path = Dir + sheet + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;   // the shared sheets keep theirs (FxBurstPrefabs)
            var import = (TextureImporter)AssetImporter.GetAtPath(at);
            import.textureType = TextureImporterType.Sprite; import.spriteImportMode = SpriteImportMode.Single;
            import.filterMode = FilterMode.Point; import.textureCompression = TextureImporterCompression.Uncompressed;
            import.mipmapEnabled = false; import.npotScale = TextureImporterNPOTScale.None; import.alphaIsTransparency = true; import.maxTextureSize = 2048;
            import.SaveAndReimport();
            m = new Material(Shader.Find(lit ? "Universal Render Pipeline/2D/Sprite-Lit-Default" : "Universal Render Pipeline/2D/Sprite-Unlit-Default")) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(at) };
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
