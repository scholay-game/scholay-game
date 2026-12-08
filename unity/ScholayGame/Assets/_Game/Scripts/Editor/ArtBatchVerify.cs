// Renders every frame of the given clips, plus loose sprites matched by name prefix, to one PNG at game scale (1 px = 1 px),
// so a freshly generated art batch can be checked inside Unity without opening the editor.
// CLI: Unity -batchmode -quit -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.ArtBatchVerify.Render
//        -clips shieldmech-idle,shieldmech-attack -sprites affix-,item- -out batch0
//        optional: -weapon bow-leaf   draws that weapon in every clip that has a weapon slot (with the hold table)
// For a clip outside Data/Actions, pass its Resources key, e.g. BuckSkills/Clips/rig-shot.
// Output: <repo>/outputs/art-check/<out>.png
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
    public static class ArtBatchVerify
    {
        const float Gap = 0.25f;

        static string Arg(string name, string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-" + name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }

        public static void Render()
        {
            var clipIds = Arg("clips", "").Split(',').Where(s => s.Length > 0).ToArray();
            var prefixes = Arg("sprites", "").Split(',').Where(s => s.Length > 0).ToArray();
            var outName = Arg("out", "art-check");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Load after NewScene: opening a scene unloads assets nothing references yet.
            var weaponId = Arg("weapon", "");
            var weapon = weaponId.Length > 0
                ? AssetDatabase.LoadAssetAtPath<WeaponData>($"{ProjectBootstrap.Root}/Data/Weapons/{weaponId}.asset") : null;
            if (weaponId.Length > 0 && !weapon) Debug.LogError("[ArtCheck] missing weapon " + weaponId);
            var holds = AssetDatabase.LoadAssetAtPath<HoldTable>(ProjectBootstrap.Root + "/Data/HoldTable.asset");
            float ppu = ProjectBootstrap.PixelsPerUnit;
            float y = 0, width = 0;

            foreach (var id in clipIds)
            {
                var clip = id.Contains("/") ? Resources.Load<LayeredClip>(id) :
                    AssetDatabase.LoadAssetAtPath<LayeredClip>($"{ProjectBootstrap.Root}/Data/Actions/{id}.asset");
                if (!clip) { Debug.LogError("[ArtCheck] missing clip " + id); continue; }
                float cw = clip.body.Max(s => s.rect.width) / ppu, ch = clip.body.Max(s => s.rect.height) / ppu;
                for (int f = 0; f < clip.body.Length; f++)
                {
                    var go = new GameObject($"{id}_{f}");
                    var pivot = clip.body[f].pivot / ppu;   // pivot in units from the cell's bottom-left
                    go.transform.position = new Vector3(f * (cw + Gap) + pivot.x, y - ch + pivot.y, 0);
                    var view = go.AddComponent<LayeredCharacterView>();
                    view.clip = clip;
                    view.frame = f;
                    view.weapon = weapon;
                    view.holds = holds;
                    view.Apply();
                }
                width = Mathf.Max(width, clip.body.Length * (cw + Gap));
                y -= ch + Gap;
            }

            if (prefixes.Length > 0)
            {
                var dir = $"{ProjectBootstrap.Root}/Resources/Sprites";
                var sprites = Directory.GetFiles(dir, "*.png").Select(Path.GetFileNameWithoutExtension)
                    .Where(n => prefixes.Any(p => n.StartsWith(p))).OrderBy(n => n)
                    .Select(n => AssetDatabase.LoadAssetAtPath<Sprite>($"{dir}/{n}.png")).Where(s => s).ToList();
                float x = 0, rowH = sprites.Count > 0 ? sprites.Max(s => s.rect.height) / ppu : 0;
                foreach (var s in sprites)
                {
                    var sr = new GameObject(s.name).AddComponent<SpriteRenderer>();
                    sr.sprite = s;
                    sr.transform.position = new Vector3(x + s.bounds.extents.x - s.bounds.center.x, y - rowH / 2 - s.bounds.center.y, 0);
                    x += s.rect.width / ppu + Gap;
                }
                width = Mathf.Max(width, x);
                y -= rowH + Gap;
            }

            var bounds = new Vector2(width + Gap, -y + Gap);
            int pw = Mathf.Min(4096, Mathf.CeilToInt(bounds.x * ppu)), ph = Mathf.Min(4096, Mathf.CeilToInt(bounds.y * ppu));
            new GameObject("Global Light 2D").AddComponent<Light2D>().lightType = Light2D.LightType.Global;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = ph / 2f / ppu;
            cam.aspect = (float)pw / ph;
            cam.transform.position = new Vector3(pw / 2f / ppu - Gap / 2, -ph / 2f / ppu + Gap / 2, -10);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x78, 0xA0, 0x96, 0xFF);   // mid lab teal, close to the room floor
            cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            // batch-mode rendering can bind the wrong texture when sprites batch together: one material per renderer
            foreach (var sr in UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                sr.sharedMaterial = new Material(sr.sharedMaterial);

            var rt = new RenderTexture(pw, ph, 24, RenderTextureFormat.ARGB32);
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); }
            RenderTexture.active = rt;
            var tex = new Texture2D(pw, ph, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, pw, ph), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            var outPath = Path.GetFullPath(Path.Combine(Application.dataPath, $"../../../outputs/art-check/{outName}.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Debug.Log($"[ArtCheck] wrote {outPath} ({pw}x{ph}, {clipIds.Length} clips)");
        }
    }
}
