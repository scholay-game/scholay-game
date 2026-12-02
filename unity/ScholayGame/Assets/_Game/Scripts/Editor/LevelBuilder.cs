// Builds the first playable level scene (Level01): camera, light, the GameAssets lookup and the LevelDirector.
// Everything else (room, player, enemies, HUD) is created at runtime by LevelDirector.
// Menu: Scholay > Build Level 01     CLI: -executeMethod ScholayGame.EditorTools.LevelBuilder.Build
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ScholayGame.EditorTools
{
    public static class LevelBuilder
    {
        const string Root = ProjectBootstrap.Root;
        public const string LevelScene = Root + "/Scenes/Level01.unity";

        [MenuItem("Scholay/Build Level 01")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = ProjectBootstrap.RefHeight / 2f / ProjectBootstrap.PixelsPerUnit;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x37, 0x59, 0x53, 0xFF);
            camGo.transform.position = new Vector3(0, 0, -10);
            camGo.AddComponent<UniversalAdditionalCameraData>();
            var ppc = camGo.AddComponent<PixelPerfectCamera>();
            ppc.assetsPPU = ProjectBootstrap.PixelsPerUnit;
            ppc.refResolutionX = ProjectBootstrap.RefWidth;
            ppc.refResolutionY = ProjectBootstrap.RefHeight;
            ppc.gridSnapping = PixelPerfectCamera.GridSnapping.PixelSnapping;

            new GameObject("Global Light 2D").AddComponent<Light2D>().lightType = Light2D.LightType.Global;

            var go = new GameObject("Level");
            var assets = go.AddComponent<GameAssets>();
            assets.clips = LoadAll<LayeredClip>(Root + "/Data/Actions");
            assets.weapons = LoadAll<WeaponData>(Root + "/Data/Weapons");
            assets.portraits = AssetDatabase.FindAssets("t:Sprite", new[] { GameAssetImporter.ArtPortraits })
                .Select(g => AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(g))).Where(s => s).ToArray();
            assets.holds = AssetDatabase.LoadAssetAtPath<HoldTable>(Root + "/Data/HoldTable.asset");
            assets.flashMaterial = FlashMaterial();
            assets.room = AssetDatabase.LoadAssetAtPath<SceneArt>(SceneArtImporter.RoomAsset(LevelDirector.RoomId));
            assets.rooms = LoadAll<SceneArt>(Root + "/Data/Scenes");
            go.AddComponent<LevelDirector>().assets = assets;

            EditorSceneManager.SaveScene(scene, LevelScene);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != LevelScene && s.path != LanMenu.LobbyPath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(LevelScene, true));
            scenes.Insert(0, new EditorBuildSettingsScene(LanMenu.LobbyPath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"[LevelBuilder] built {LevelScene}: {assets.clips.Length} clips, {assets.weapons.Length} weapons, {assets.portraits.Length} portraits");
        }

        static T[] LoadAll<T>(string folder) where T : Object =>
            AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { folder })
                .Select(g => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(g))).Where(a => a).ToArray();

        static Material FlashMaterial()
        {
            const string path = Root + "/Art/FX/SpriteFlash.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;
            m = new Material(Shader.Find("Scholay/SpriteFlash"));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
