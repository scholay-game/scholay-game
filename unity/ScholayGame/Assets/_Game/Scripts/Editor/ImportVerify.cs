// Renders imported clips + weapons to a PNG so the import can be checked without opening the editor.
// CLI: Unity -batchmode -quit -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.ImportVerify.ImportAndRender
// Output: <repo>/outputs/unity-import-check.png
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame.EditorTools
{
    public static class ImportVerify
    {
        [MenuItem("Scholay/Import + Render Check")]
        public static void ImportAndRender()
        {
            GameAssetImporter.ImportAll();
            Render();
        }

        public static void Render()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var holds = AssetDatabase.LoadAssetAtPath<HoldTable>(ProjectBootstrap.Root + "/Data/HoldTable.asset");
            var items = new (string clip, string weapon, int frame)[]
            {
                ("idle", null, 0),
                ("rhino-launcher-shoot", "launcher-tube", 0),
                ("rhino-launcher-shoot", "launcher-tube", 1),
                ("rhino-launcher-shoot", "launcher-tube", 2),
                ("rhino-dual-shoot", "cannon-classic", 1),
                ("pistol-shoot", null, 1),
            };
            float x = -8f;
            foreach (var (clipId, weaponId, frame) in items)
            {
                var clip = AssetDatabase.LoadAssetAtPath<LayeredClip>($"{ProjectBootstrap.Root}/Data/Actions/{clipId}.asset");
                if (!clip) { Debug.LogError("[Verify] missing clip " + clipId); continue; }
                var go = new GameObject(clipId);
                go.transform.position = new Vector3(x, -1.5f, 0);
                var view = go.AddComponent<LayeredCharacterView>();
                view.clip = clip;
                view.weapon = weaponId == null ? null : AssetDatabase.LoadAssetAtPath<WeaponData>($"{ProjectBootstrap.Root}/Data/Weapons/{weaponId}.asset");
                view.holds = holds;
                view.frame = frame;
                view.Apply();
                var m = view.MuzzleWorld();
                if (m.HasValue)
                {   // small marker at the muzzle, to check the anchor math
                    var mk = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    mk.transform.position = m.Value + Vector3.back;
                    mk.transform.localScale = Vector3.one * 0.08f;
                }
                x += 3.1f;
            }
            // ground line at the feet
            var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ground.transform.position = new Vector3(0, -1.5f - 0.02f, 1);
            ground.transform.localScale = new Vector3(19.2f, 0.04f, 1);

            new GameObject("Global Light 2D").AddComponent<Light2D>().lightType = Light2D.LightType.Global;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = ProjectBootstrap.RefHeight / 2f / ProjectBootstrap.PixelsPerUnit;
            cam.transform.position = new Vector3(0, 0, -10);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0xA4, 0xC1, 0xA6, 0xFF);
            cam.gameObject.AddComponent<UniversalAdditionalCameraData>();

            // Batch-mode rendering can bind the wrong texture when sprites are batched together;
            // give every renderer its own material so each sprite is drawn on its own.
            foreach (var sr in Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                sr.sharedMaterial = new Material(sr.sharedMaterial);

            var rt = new RenderTexture(ProjectBootstrap.RefWidth, ProjectBootstrap.RefHeight, 24, RenderTextureFormat.ARGB32);
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); }

            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            var outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/unity-import-check.png"));
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Debug.Log("[Verify] wrote " + outPath);
            EditorSceneManager.OpenScene(ProjectBootstrap.LabScene);
        }
    }
}
