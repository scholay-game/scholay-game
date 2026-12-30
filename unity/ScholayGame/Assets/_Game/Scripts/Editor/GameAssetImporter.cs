// Imports the asset pipeline output (repo/game-assets) into the Unity project.
// Menu: Scholay > Import Game Assets
// CLI:  Unity -batchmode -quit -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.GameAssetImporter.ImportAll
//
// game-assets/<id>.json (+ <id>.png, or <id>-body.png and <id>-over.png)  -> Data/Actions/<id>.asset (LayeredClip)
// game-assets/weapons/<id>.json + .png                                     -> Data/Weapons/<id>.asset (WeaponData)
// game-assets/holds.json                                                   -> Data/HoldTable.asset
// game-assets/scenes/<room>/scene.json + PNGs                              -> Data/Scenes/<room>.asset (SceneArtImporter)
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class GameAssetImporter
    {
        const float PPU = GameConst.PPU;
        const string ArtChars = ProjectBootstrap.Root + "/Art/Characters";
        const string ArtWeapons = ProjectBootstrap.Root + "/Art/Weapons";
        const string DataActions = ProjectBootstrap.Root + "/Data/Actions";
        const string DataWeapons = ProjectBootstrap.Root + "/Data/Weapons";
        const string HoldPath = ProjectBootstrap.Root + "/Data/HoldTable.asset";

        public static string SourceDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../game-assets"));

        [MenuItem("Scholay/Import Game Assets")]
        public static void ImportAll()
        {
            var src = SourceDir;
            if (!Directory.Exists(src)) { Debug.LogError("[Import] missing " + src); return; }
            foreach (var d in new[] { ArtChars, ArtWeapons, DataActions, DataWeapons }) Directory.CreateDirectory(d);

            // 1) copy files (only when changed, to avoid needless reimports)
            var clips = new List<(string id, JObject meta, string[] pngs)>();
            foreach (var json in Directory.GetFiles(src, "*.json"))
            {
                var id = Path.GetFileNameWithoutExtension(json);
                if (id == "holds") continue;
                var clip = CopyAction(src, id);
                if (clip.pngs != null) clips.Add(clip);
            }
            var weapons = new List<(string id, JObject meta, string png)>();
            var wsrc = Path.Combine(src, "weapons");
            if (Directory.Exists(wsrc))
                foreach (var json in Directory.GetFiles(wsrc, "*.json"))
                {
                    var id = Path.GetFileNameWithoutExtension(json);
                    var png = Path.Combine(wsrc, id + ".png");
                    if (!File.Exists(png)) continue;
                    var dst = ArtWeapons + "/" + id + ".png";
                    CopyIfChanged(png, dst);
                    var meta = JObject.Parse(File.ReadAllText(json));
                    if (meta["layers"] is JObject layers)
                        foreach (var layer in new[] { "behind_body", "in_front" })
                        {
                            string filename = (string)layers[layer];
                            CopyIfChanged(Path.Combine(wsrc, filename), ArtWeapons + "/" + filename);
                        }
                    weapons.Add((id, meta, dst));
                }
            AssetDatabase.Refresh();

            // 2) slice + build data assets
            foreach (var (id, meta, pngs) in clips) BuildClip(id, meta, pngs);
            foreach (var (id, meta, png) in weapons) BuildWeapon(id, meta, png);
            foreach (var (id, meta, _) in weapons) LinkVariants(id, meta);   // second pass: every WeaponData exists now
            ImportPortraits(Path.Combine(src, "portraits"));
            ImportSprites(Path.Combine(src, "sprites"));
            SceneArtImporter.ImportAll(src);
            BuildHolds(Path.Combine(src, "holds.json"));
            AssetDatabase.SaveAssets();
            CharacterAtlases.Sync();
            Debug.Log($"[Import] done: {clips.Count} clips, {weapons.Count} weapons");
        }

        static (string id, JObject meta, string[] pngs) CopyAction(string src, string id)
        {
            var metadata = JObject.Parse(File.ReadAllText(Path.Combine(src, id + ".json")));
            bool layered = (bool?)metadata["whole_frame"] != true && File.Exists(Path.Combine(src, id + "-body.png"));
            var names = layered ? new[] { id + "-body.png", id + "-over.png" } : new[] { id + ".png" };
            if (!names.All(n => File.Exists(Path.Combine(src, n)))) { Debug.LogWarning("[Import] no png for " + id); return default; }
            string dir = ArtChars + "/" + id;
            Directory.CreateDirectory(dir);
            if (layered && Blank(Path.Combine(src, names[1])))
            {   // nothing is drawn over the body in this action: no sheet for it (it would be loaded whole, as large as the body's)
                AssetDatabase.DeleteAsset(dir + "/" + names[1]);
                names = new[] { names[0] };
            }
            var dst = names.Select(n => dir + "/" + n).ToArray();
            for (int i = 0; i < names.Length; i++) CopyIfChanged(Path.Combine(src, names[i]), dst[i]);
            return (id, metadata, dst);
        }

        // Import only the reviewed clips, preserving the scene's existing references and other art.
        public static void ImportActions(string[] ids)
        {
            var clips = ids.Distinct().Select(id => CopyAction(SourceDir, id)).ToList();
            if (clips.Any(c => c.pngs == null)) throw new InvalidDataException("Missing reviewed action atlas");
            AssetDatabase.Refresh();
            foreach (var (id, meta, pngs) in clips) BuildClip(id, meta, pngs);
            AssetDatabase.SaveAssets();
            CharacterAtlases.Sync();
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(LevelBuilder.LevelScene);
            bool opened = !scene.isLoaded;
            if (opened) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(LevelBuilder.LevelScene, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var assets = scene.GetRootGameObjects().Select(go => go.GetComponentInChildren<GameAssets>(true)).First(a => a);
                var additions = clips.Select(c => AssetDatabase.LoadAssetAtPath<LayeredClip>($"{DataActions}/{c.id}.asset"))
                    .Except(assets.clips).ToArray();
                if (additions.Length == 0) return;
                assets.clips = assets.clips.Concat(additions).ToArray();
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save action registration");
            }
            finally
            {
                if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// True when no pixel of the picture shows.
        internal static bool Blank(string png)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!t.LoadImage(File.ReadAllBytes(png))) return false;
                foreach (var c in t.GetPixels32()) if (c.a != 0) return false;
                return true;
            }
            finally { Object.DestroyImmediate(t); }
        }

        static void CopyIfChanged(string from, string to)
        {
            if (File.Exists(to) && File.ReadAllBytes(from).SequenceEqual(File.ReadAllBytes(to))) return;
            File.Copy(from, to, true);
        }

        // ---------- clips ----------
        static void BuildClip(string id, JObject m, string[] pngs)
        {
            int cw = (int)m["cell_w"], ch = (int)m["cell_h"], n = (int)m["frames"];
            float ax = (float)m["anchor_x"], fy = (float)m["feet_y"];
            var pivot = new Vector2(ax / cw, (ch - fy) / ch);
            var sheets = pngs.Select(p => SliceSheet(p, id, cw, ch, n, pivot)).ToArray();

            var clip = LoadOrCreate<LayeredClip>($"{DataActions}/{id}.asset");
            clip.id = id;
            clip.body = sheets[0];
            clip.over = sheets.Length > 1 ? sheets[1] : new Sprite[0];
            float ms = m["frame_ms"] != null ? (float)m["frame_ms"] : 90f;
            clip.frameSeconds = m["frame_durations_ms"] is JArray exposures && exposures.Count == n
                ? exposures.Select(value => (float)value / 1000f).ToArray()
                : Enumerable.Repeat(ms / 1000f, n).ToArray();
            clip.near = Track(m["proxies"]?["near"], n, ax, fy);
            clip.far = Track(m["proxies"]?["far"], n, ax, fy);
            clip.castReleaseFrame = (int?)m["cast_release_frame"] ?? 0;
            clip.projectileReleaseFrame = (int?)m["projectile_release_frame"] ?? -1;
            clip.chargeHoldFrame = (int?)m["charge_hold_frame"] ?? -1;
            clip.impactFrame = (int?)m["impact_frame"] ?? -1;
            clip.airFrame = (int?)m["air_frame"] ?? -1;
            clip.downFrame = (int?)m["down_frame"] ?? -1;
            clip.riseFrame = (int?)m["rise_frame"] ?? -1;
            Vector2[] Muzzles(JToken token) => token is JArray tips && tips.Count == n
                ? tips.Select(tip => new Vector2(((float)tip[0] - ax) / PPU, (fy - (float)tip[1]) / PPU)).ToArray()
                : System.Array.Empty<Vector2>();
            clip.bakedMuzzle = Muzzles(m["baked_muzzle"]);
            clip.bakedMuzzleLower = Muzzles(m["baked_muzzle_lower"]);
            var shells = m["shell_poses"];
            clip.firstShellPoses = shells?["first"]?.ToObject<int[]>() ?? System.Array.Empty<int>();
            clip.nextShellPoses = shells?["next"]?.ToObject<int[]>() ?? System.Array.Empty<int>();
            clip.settleShellPoses = shells?["settle"]?.ToObject<int[]>() ?? System.Array.Empty<int>();
            clip.weaponVariant = m["weapon_variant"] is JArray wv && wv.Count == n
                ? wv.Select(v => v.Type == JTokenType.Null ? "" : (string)v).ToArray()
                : new string[0];
            EditorUtility.SetDirty(clip);
        }

        static ProxyTrack Track(JToken t, int n, float ax, float fy)
        {
            var tr = new ProxyTrack();
            if (t == null) return tr;
            var grip = (JArray)(t["rear_hand"] ?? t["rear_grip"]);
            tr.present = grip != null && grip.Count == n;
            if (!tr.present) return tr;
            // frames without a weapon are null in the JSON
            System.Func<JToken, Vector2> local = p => p == null || p.Type == JTokenType.Null
                ? Vector2.zero
                : new Vector2(((float)p[0] - ax) / PPU, (fy - (float)p[1]) / PPU);
            tr.grip = grip.Select(local).ToArray();
            tr.frontGrip = t["front_grip"] is JArray fg ? fg.Select(local).ToArray() : new Vector2[0];
            tr.angle = ((JArray)t["angle"]).Select(a => a.Type == JTokenType.Null ? 0f : (float)a).ToArray();
            tr.visible = grip.Select(p => p.Type != JTokenType.Null).ToArray();
            return tr;
        }

        static Sprite[] SliceSheet(string path, string id, int cw, int ch, int n, Vector2 pivot)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.maxTextureSize = Mathf.Max(ti.maxTextureSize, Mathf.NextPowerOfTwo(Mathf.Max(cw * n, ch)));
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Multiple;
            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dp = factory.GetSpriteEditorDataProviderFromObject(ti);
            dp.InitSpriteEditorDataProvider();
            var oldIds = dp.GetSpriteRects().GroupBy(r => r.name).ToDictionary(g => g.Key, g => g.First().spriteID);
            var stem = Path.GetFileNameWithoutExtension(path);
            var rects = new SpriteRect[n];
            for (int i = 0; i < n; i++)
            {
                var name = $"{stem}_{i}";
                rects[i] = new SpriteRect
                {
                    name = name,
                    spriteID = oldIds.TryGetValue(name, out var gid) ? gid : GUID.Generate(),
                    rect = new Rect(i * cw, 0, cw, ch),
                    alignment = SpriteAlignment.Custom,
                    pivot = pivot,
                };
            }
            dp.SetSpriteRects(rects);
            var names = dp.GetDataProvider<ISpriteNameFileIdDataProvider>();
            names?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
            dp.Apply();
            ti.SaveAndReimport();
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
                .OrderBy(s => int.Parse(s.name.Substring(s.name.LastIndexOf('_') + 1))).ToArray();
        }

        // ---------- weapons ----------
        static void BuildWeapon(string id, JObject m, string path)
        {
            float w = (float)m["w"], h = (float)m["h"];
            float gx = (float)m["grip"][0], gy = (float)m["grip"][1];
            var pivot = new Vector2(gx / w, (h - gy) / h);
            var wd = LoadOrCreate<WeaponData>($"{DataWeapons}/{id}.asset");
            wd.id = id;
            wd.holdId = (string)m["hold_id"];
            wd.sprite = ImportWeaponSprite(path, pivot);
            var layers = m["layers"] as JObject;
            wd.behindBody = layers == null ? null : ImportWeaponSprite(ArtWeapons + "/" + (string)layers["behind_body"], pivot);
            wd.inFront = layers == null ? null : ImportWeaponSprite(ArtWeapons + "/" + (string)layers["in_front"], pivot);
            wd.coversNearHand = (bool?)m["covers_near_hand"] ?? false;
            wd.muzzle = new Vector2(((float)m["muzzle"][0] - gx) / PPU, (gy - (float)m["muzzle"][1]) / PPU);
            wd.hasFrontGrip = m["front_grip"] is JArray;
            if (wd.hasFrontGrip) wd.frontGrip = new Vector2(((float)m["front_grip"][0] - gx) / PPU, (gy - (float)m["front_grip"][1]) / PPU);
            EditorUtility.SetDirty(wd);
        }

        static Sprite ImportWeaponSprite(string path, Vector2 pivot)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static void LinkVariants(string id, JObject m)
        {
            var wd = AssetDatabase.LoadAssetAtPath<WeaponData>($"{DataWeapons}/{id}.asset");
            if (!wd) return;
            wd.variants.Clear();
            if (m["variants"] is JObject vs)
                foreach (var p in vs.Properties())
                {
                    var target = AssetDatabase.LoadAssetAtPath<WeaponData>($"{DataWeapons}/{(string)p.Value}.asset");
                    if (!target) { Debug.LogWarning($"[Import] {id}: variant '{p.Name}' -> missing weapon {(string)p.Value}"); continue; }
                    wd.variants.Add(new WeaponVariant { name = p.Name, weapon = target });
                }
            EditorUtility.SetDirty(wd);
        }

        // ---------- portraits (HUD) ----------
        public const string ArtPortraits = ProjectBootstrap.Root + "/Art/UI/Portraits";

        internal static void ImportPortraits(string dir)
        {
            if (!Directory.Exists(dir)) return;
            Directory.CreateDirectory(ArtPortraits);
            var copied = new List<string>();
            foreach (var png in Directory.GetFiles(dir, "*.png"))
            {
                var dst = ArtPortraits + "/" + Path.GetFileName(png);
                CopyIfChanged(png, dst);
                copied.Add(dst);
            }
            AssetDatabase.Refresh();
            foreach (var path in copied)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                if (ti.spriteImportMode == SpriteImportMode.Single) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.SaveAndReimport();
            }
        }

        // ---------- loose sprites: icons, props, projectiles (loaded by name with GameSprites.Get) ----------
        public const string ResSprites = ProjectBootstrap.Root + "/Resources/Sprites";

        internal static void ImportSprites(string dir, string only = "*.png")
        {
            if (!Directory.Exists(dir)) return;
            Directory.CreateDirectory(ResSprites);
            var copied = new List<string>();
            foreach (var png in Directory.GetFiles(dir, only))
            {
                var dst = ResSprites + "/" + Path.GetFileName(png);
                CopyIfChanged(png, dst);
                copied.Add(dst);
            }
            AssetDatabase.Refresh();
            foreach (var path in copied)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                if (ti.textureType == TextureImporterType.Sprite && ti.spriteImportMode == SpriteImportMode.Single && !ti.mipmapEnabled) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.spritePixelsPerUnit = GameConst.PPU;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
            Debug.Log($"[Import] {copied.Count} loose sprites");
        }

        // ---------- holds ----------
        static void BuildHolds(string path)
        {
            var table = LoadOrCreate<HoldTable>(HoldPath);
            table.entries.Clear();
            if (File.Exists(path))
                foreach (var p in JObject.Parse(File.ReadAllText(path)).Properties())
                {
                    if (p.Name.StartsWith("_") || !p.Name.Contains("/")) continue;
                    var parts = p.Name.Split('/');
                    var v = (JObject)p.Value;
                    table.entries.Add(new HoldEntry
                    {
                        clip = parts[0], weapon = parts[1],
                        offsetPixels = new Vector2((float?)v["x"] ?? 0, (float?)v["y"] ?? 0),
                        angle = (float?)v["a"] ?? 0, scale = (float?)v["s"] ?? 1,
                    });
                }
            EditorUtility.SetDirty(table);
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a) return a;
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }
    }
}
