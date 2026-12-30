// Renders the library effect clips (Resources/FxLib) to one PNG, a row per clip with Rhino standing at the left for scale
// and the pivot marked in red, so the imported sheets, sizes, pivots and blends can be checked without opening the
// editor. It also checks what the game relies on: every frame is cut and named fxlib-<id>-NN, resolves by that name
// (how co-op guests show a replicated frame), and a still sprite with a clip of the same name plays the clip
// through Fx.Spawn.
// CLI: Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.FxRenderCheck.Run
//        optional: -clips fx-hit,fx-dust  -frames 8  -out fxlib
// Output: <repo>/outputs/fx-render-check/<out>.png and <out>.txt (row order); exits with 1 when a check fails.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame.EditorTools
{
    public static class FxRenderCheck
    {
        const float Gap = 0.3f;
        static int failures;

        static string Arg(string name, string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-" + name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }

        static void Fail(string message)
        {
            failures++;
            Debug.LogError("[FxCheck] FAIL " + message);
        }

        static bool Compressed(TextureFormat f) =>
            f is TextureFormat.BC7 or TextureFormat.DXT5 or TextureFormat.DXT1 or TextureFormat.BC6H
                or TextureFormat.ASTC_4x4 or TextureFormat.ASTC_6x6 or TextureFormat.ASTC_8x8 or TextureFormat.ETC2_RGBA8;

        /// The particle prefabs (FxBurst) keep to the pixel rules: frames from a point-filtered sheet, nothing additive; and,
        /// all but the casting ones (Shaped), whole multiples of one texel, never turned, each ends by itself. A particle may
        /// change its size over its life anywhere since 主创 12-23 had the effects rebuilt with Unity's own features.
        static bool Shaped(string prefab) => prefab.StartsWith("cast-") || prefab.StartsWith("charge-");   // built by FxCastPrefabs

        static void Bursts()
        {
            var prefabs = Resources.LoadAll<GameObject>("FxParticles");
            if (prefabs.Length == 0) Fail("no particle prefabs in Resources/FxParticles");
            foreach (var prefab in prefabs)
                foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
                {
                    string at = $"FxParticles/{prefab.name}/{ps.name}: ";
                    var main = ps.main; var sheet = ps.textureSheetAnimation; var r = ps.GetComponent<ParticleSystemRenderer>();
                    var tex = r.sharedMaterial ? r.sharedMaterial.mainTexture : null;
                    bool shaped = Shaped(prefab.name);
                    if (!shaped && (main.loop || main.playOnAwake)) Fail(at + "loops or plays by itself");
                    if (!shaped && (ps.rotationOverLifetime.enabled || ps.rotationBySpeed.enabled || main.startRotation.constantMax != 0f)) Fail(at + "turns its pixels");
                    if (!tex) { Fail(at + "no sheet"); continue; }
                    if (tex.filterMode != FilterMode.Point) Fail(at + "sheet is not point filtered");
                    if (!sheet.enabled || tex.width % sheet.numTilesX != 0 || tex.height % sheet.numTilesY != 0) { Fail(at + "sheet does not divide into frames"); continue; }
                    float times = main.startSize.constant / (tex.width / sheet.numTilesX * FxBurst.Texel);
                    if (!shaped && (Mathf.Abs(times - Mathf.Round(times)) > .001f || times < .5f)) Fail(at + $"drawn at x{times:0.###}, not a whole multiple");
                    if (r.sharedMaterial.shader.name.Contains("Additive")) Fail(at + "adds light");
                }
        }

        public static void Run()
        {
            failures = 0;
            string dir = ProjectBootstrap.Root + "/Resources/FxLib";
            var ids = Arg("clips", "").Split(',').Where(s => s.Length > 0).ToArray();
            if (ids.Length == 0)
                ids = Directory.GetFiles(dir, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            int samples = Mathf.Max(1, int.Parse(Arg("frames", "8")));
            string outName = Arg("out", "fxlib");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Load after NewScene: opening a scene unloads assets nothing references yet.
            var rhino = AssetDatabase.LoadAssetAtPath<LayeredClip>(ProjectBootstrap.Root + "/Data/Actions/rhino-schoolbag-idle.asset");
            var holds = AssetDatabase.LoadAssetAtPath<HoldTable>(ProjectBootstrap.Root + "/Data/HoldTable.asset");
            float ppu = ProjectBootstrap.PixelsPerUnit;
            float rw = rhino ? rhino.body[0].rect.width / ppu : 0f, rh = rhino ? rhino.body[0].rect.height / ppu : 0f;
            var marker = SpriteFactory.Get(SpriteFactory.Kind.Square);
            var rows = new List<string>();
            float y = 0f, width = 0f;

            Bursts();
            foreach (var id in ids)
            {
                var clip = FxClip.Get(id);
                if (clip == null) { Fail($"{id}: FxClip.Get found no clip"); continue; }
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{id}.png");
                for (int i = 0; i < clip.frames.Length; i++)
                {
                    var f = clip.frames[i];
                    if (f.name != $"{FxClip.Prefix}{id}-{i:00}") Fail($"{id}: frame {i} is named {f.name}");
                    if (FxClip.Resolve(f.name) != f) Fail($"{id}: {f.name} does not resolve to itself");
                }
                if (!tex) Fail($"{id}: no sheet texture");
                else if (!Compressed(tex.format)) Fail($"{id}: sheet imported as {tex.format}, not compressed");
                if (GameSprites.Get(id))
                {
                    // a still sprite of the same name: Fx.Spawn plays the clip instead
                    var p = Fx.Spawn(SpriteFactory.Kind.Circle, new Vector3(-1000f, -1000f), Color.white, .2f, 1f, art: id);
                    var shown = p.GetComponent<SpriteRenderer>().sprite;
                    if (shown != clip.frames[clip.spawnFrom]) Fail($"{id}: Fx.Spawn shows {(shown ? shown.name : "nothing")}");
                    UnityEngine.Object.DestroyImmediate(p.gameObject);
                }
                var played = FxClip.Play(id, new Vector3(-1000f, -1000f), 0, width: 1.5f, seconds: .3f, hold: .1f, fade: .2f, grow: 1.2f);
                if (!played) Fail($"{id}: FxClip.Play returned nothing");
                else
                {
                    var sr0 = played.GetComponent<SpriteRenderer>();
                    if (sr0.sprite != clip.frames[0] || Mathf.Abs(sr0.bounds.size.x - 1.5f) > .01f)
                        Fail($"{id}: FxClip.Play shows {(sr0.sprite ? sr0.sprite.name : "nothing")} {sr0.bounds.size.x:0.00} wide");
                    UnityEngine.Object.DestroyImmediate(played.gameObject);
                }
                Debug.Log($"[FxCheck] {id}: {clip.frames.Length} frames at {clip.fps:0.#} fps ({clip.Seconds:0.00}s), " +
                          $"sheet {(tex ? $"{tex.width}x{tex.height} {tex.format} {tex.filterMode}" : "missing")}, " +
                          $"{(clip.additive ? "additive" : "alpha")}, contact {clip.contact}, Fx.Spawn from {clip.spawnFrom} x{clip.spawnLife:0.##}");

                // one row: Rhino for scale, then frames sampled across the run, each placed by its pivot
                var b0 = clip.frames[0].bounds;
                float rowH = Mathf.Max(b0.size.y, rh), x = 0f;
                if (rhino)
                {
                    var go = new GameObject("rhino " + id);
                    go.transform.position = new Vector3(rhino.body[0].pivot.x / ppu, y - rowH + rhino.body[0].pivot.y / ppu, 0);
                    var view = go.AddComponent<LayeredCharacterView>();
                    view.clip = rhino; view.frame = 0; view.holds = holds;
                    view.Apply();
                    x = rw + Gap;
                }
                int n = clip.frames.Length;
                var picks = Enumerable.Range(0, Mathf.Min(samples, n))
                    .Select(j => samples == 1 || n == 1 ? 0 : Mathf.RoundToInt(j * (n - 1f) / (Mathf.Min(samples, n) - 1))).Distinct();
                foreach (int i in picks)
                {
                    var f = clip.frames[i];
                    var b = f.bounds;   // relative to the pivot
                    var pos = new Vector3(x - b.min.x, y - rowH / 2f - b.center.y, 0);
                    var sr = new GameObject($"{id} {i}").AddComponent<SpriteRenderer>();
                    sr.sprite = f;
                    sr.transform.position = pos;
                    if (clip.additive && FxClip.Additive) sr.sharedMaterial = FxClip.Additive;
                    sr.sortingOrder = 10;
                    foreach (var (w, h) in new[] { (.18f, .02f), (.02f, .18f) })
                    {
                        var m = new GameObject("pivot").AddComponent<SpriteRenderer>();
                        m.sprite = marker; m.color = new Color(1f, .25f, .25f); m.sortingOrder = 20;
                        m.transform.position = pos;
                        m.transform.localScale = new Vector3(w / marker.bounds.size.x, h / marker.bounds.size.y, 1f);
                    }
                    x += b.size.x + Gap;
                }
                width = Mathf.Max(width, x);
                rows.Add($"{id}\t{clip.frames.Length} frames\t{clip.fps:0.#} fps\t{(clip.additive ? "additive" : "alpha")}");
                y -= rowH + Gap;
            }

            var size = new Vector2(width + Gap, -y + Gap);
            float scale = Mathf.Min(ppu, 4000f / Mathf.Max(1f, size.x), 4000f / Mathf.Max(1f, size.y));   // px per unit
            int pw = Mathf.Max(8, Mathf.CeilToInt(size.x * scale)), ph = Mathf.Max(8, Mathf.CeilToInt(size.y * scale));
            new GameObject("Global Light 2D").AddComponent<Light2D>().lightType = Light2D.LightType.Global;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = ph / 2f / scale;
            cam.aspect = (float)pw / ph;
            cam.transform.position = new Vector3(pw / 2f / scale - Gap / 2, -ph / 2f / scale + Gap / 2, -10);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x78, 0xA0, 0x96, 0xFF);   // mid lab teal, close to the room floor
            cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            // batch-mode rendering can bind the wrong texture when sprites batch together: one material per renderer
            foreach (var r in UnityEngine.Object.FindObjectsByType<SpriteRenderer>())
                r.sharedMaterial = new Material(r.sharedMaterial);

            var rt = new RenderTexture(pw, ph, 24, RenderTextureFormat.ARGB32);
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); }
            RenderTexture.active = rt;
            var shot = new Texture2D(pw, ph, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, pw, ph), 0, 0);
            shot.Apply();
            RenderTexture.active = null;
            var outPath = Path.GetFullPath(Path.Combine(Application.dataPath, $"../../../outputs/fx-render-check/{outName}.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllBytes(outPath, shot.EncodeToPNG());
            File.WriteAllLines(Path.ChangeExtension(outPath, ".txt"), rows);
            Debug.Log($"[FxCheck] wrote {outPath} ({pw}x{ph}, {ids.Length} clips, {scale:0.#} px per unit)");
            Debug.Log(failures == 0 ? $"[FxCheck] STATUS OK {ids.Length} clips" : $"[FxCheck] STATUS FAIL {failures} problem(s)");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }
}
