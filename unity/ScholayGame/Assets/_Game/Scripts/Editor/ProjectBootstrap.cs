// One-time project setup for Scholay Game. Safe to run again (idempotent).
// Menu: Scholay > Bootstrap Project
// Auto: runs once on the first editor load (while the WeaponLab scene doesn't exist yet).
// CLI:  Unity -batchmode -quit -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.ProjectBootstrap.Run
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ScholayGame.EditorTools
{
    public static class ProjectBootstrap
    {
        // Locked spec (see ANIMATIONS.md): sprites are shown 1:1 at a 1920x1080 reference resolution.
        public const int PixelsPerUnit = 100;
        public const int RefWidth = 1920;
        public const int RefHeight = 1080;
        public const string Root = "Assets/_Game";
        public const string LabScene = Root + "/Scenes/WeaponLab.unity";

        static readonly string[] Folders =
        {
            "Art/Characters", "Art/Weapons", "Art/Enemies", "Art/FX", "Art/Environment", "Art/UI",
            "Data/Characters", "Data/Weapons", "Data/Actions",
            "Prefabs", "Scenes", "Scripts/Runtime", "Scripts/Editor", "Audio",
        };

        [MenuItem("Scholay/Bootstrap Project")]
        public static void Run()
        {
            foreach (var f in Folders) Directory.CreateDirectory(Path.Combine(Root, f));
            AssetDatabase.Refresh();

            PlayerSettings.companyName = "Scholay Community";
            PlayerSettings.productName = "Scholay Tales Community";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.defaultScreenWidth = RefWidth;
            PlayerSettings.defaultScreenHeight = RefHeight;
            EditorSettings.defaultBehaviorMode = EditorBehaviorMode.Mode2D;

            CreateLabScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Bootstrap] done");
        }

        static void CreateLabScene()
        {
            if (File.Exists(LabScene))
            {
                Debug.Log("[Bootstrap] scene exists, keeping it: " + LabScene);
            }
            else
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = RefHeight / 2f / PixelsPerUnit; // 5.4
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color32(0xA4, 0xC1, 0xA6, 0xFF);
                camGo.transform.position = new Vector3(0, 0, -10);
                camGo.AddComponent<UniversalAdditionalCameraData>();
                var ppc = camGo.AddComponent<PixelPerfectCamera>();
                ppc.assetsPPU = PixelsPerUnit;
                ppc.refResolutionX = RefWidth;
                ppc.refResolutionY = RefHeight;
                ppc.gridSnapping = PixelPerfectCamera.GridSnapping.PixelSnapping;

                var light = new GameObject("Global Light 2D").AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Global;

                new GameObject("World");
                new GameObject("Actors");

                EditorSceneManager.SaveScene(scene, LabScene);
                Debug.Log("[Bootstrap] created " + LabScene);
            }

            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(LabScene, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != LabScene) scenes.Add(s);
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }

    [InitializeOnLoad]
    static class AutoBootstrap
    {
        static AutoBootstrap()
        {
            if (Application.isBatchMode || File.Exists(LanMenu.LobbyPath) || File.Exists(ProjectBootstrap.LabScene)) return;
            EditorApplication.delayCall += () =>
            {
                ProjectBootstrap.Run();
                EditorSceneManager.OpenScene(ProjectBootstrap.LabScene);
            };
        }
    }

    /// Import defaults for everything under Assets/_Game/Art: crisp pixels, no compression, no mips.
    public class ArtImportDefaults : AssetPostprocessor
    {
        const string Characters = ProjectBootstrap.Root + "/Art/Characters/";
        bool IsOriginalRhinoMotion => assetPath == Characters + "idle/idle.png" || assetPath == Characters + "walk/walk.png" || assetPath == Characters + "run/run.png" ||
            assetPath == Characters + "jump/jump.png" || assetPath == Characters + "rhino-walk-shoot/rhino-walk-shoot-body.png";

        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ProjectBootstrap.Root + "/Art/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spritePixelsPerUnit = ProjectBootstrap.PixelsPerUnit;
            bool launcherWalk = assetPath.StartsWith(Characters + "rhino-walk-shoot/");
            if (launcherWalk) ti.maxTextureSize = 4096;
            // Portraits are painted illustrations (scripts/codex_illustrations.py), not pixel art: smooth when scaled.
            bool painted = assetPath.StartsWith(ProjectBootstrap.Root + "/Art/UI/Portraits/");
            ti.filterMode = IsOriginalRhinoMotion || launcherWalk || painted ? FilterMode.Bilinear : FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
        }

        void OnPostprocessTexture(Texture2D texture)
        {
            if (!IsOriginalRhinoMotion) return;
            var pixels = texture.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                if (p.a == 0) continue;
                int rgb = (p.r << 16) | (p.g << 8) | p.b;
                // Original animation swatches -> matching swatches from rhino-idle-body.
                int color = rgb switch
                {
                    0x969392 => 0x969B99, 0x6E6E73 => 0x7F8483, 0x677575 => 0x767875, // skin
                    0xDF863F => 0xE37F2C, 0xA95B22 => 0xBC6325, 0x954E22 => 0xA44F0F, // cap
                    0xC97130 => 0xDC7A24,
                    0xF0DCB6 => 0xFAECCD, 0xEED5B8 => 0xEFE3CC, 0xC7B490 => 0xC4BFA4, // ivory
                    0x010205 => 0x000000, 0x02060A => 0x000000, // outline
                    _ => rgb
                };
                pixels[i] = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, p.a);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }
    }
}
