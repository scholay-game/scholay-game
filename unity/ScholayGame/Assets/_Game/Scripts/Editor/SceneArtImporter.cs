// Imports painted rooms: game-assets/scenes/<room>/scene.json + PNGs -> Art/Scenes/<room>/*.png + Data/Scenes/<room>.asset
// Runs as part of GameAssetImporter.ImportAll.
//
// scene.json (world units, 100 px per unit):
// { "backdrop":   [{"png": "backdrop-left.png", "x": -9.6}],                 // left edge; bottom edge at the screen bottom
//   "overlays":   [{"png": "seam-pillar.png", "x": 14.4, "y": -1.6}],        // centre of the bottom edge
//   "props":      [{"png": "prop-tank.png", "x": 3.0, "depth": 3.0}],        // stands on the floor at that depth
//   "foreground": [{"png": "fg-fern.png", "x": -3.0, "parallax": 1.25}],     // x = where it sits when the camera looks at x
//   "door_lamp":  [36.6, 1.42] }
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class SceneArtImporter
    {
        const string ArtScenes = ProjectBootstrap.Root + "/Art/Scenes";
        const string DataScenes = ProjectBootstrap.Root + "/Data/Scenes";
        public static string RoomAsset(string room) => $"{DataScenes}/{room}.asset";

        public static void ImportAll(string sourceDir)
        {
            var root = Path.Combine(sourceDir, "scenes");
            if (!Directory.Exists(root)) return;
            foreach (var dir in Directory.GetDirectories(root))
                if (File.Exists(Path.Combine(dir, "scene.json"))) ImportRoom(dir);
        }

        static void ImportRoom(string dir)
        {
            var room = Path.GetFileName(dir);
            var meta = JObject.Parse(File.ReadAllText(Path.Combine(dir, "scene.json")));
            var artDir = $"{ArtScenes}/{room}";
            Directory.CreateDirectory(artDir);
            Directory.CreateDirectory(DataScenes);

            var art = AssetDatabase.LoadAssetAtPath<SceneArt>(RoomAsset(room));
            if (!art) { art = ScriptableObject.CreateInstance<SceneArt>(); AssetDatabase.CreateAsset(art, RoomAsset(room)); }

            art.backdrop = Pieces(meta["backdrop"], dir, artDir, new Vector2(0, 0));
            const string floorFile = "perspective-floor.png";
            art.perspectiveFloor = File.Exists(Path.Combine(dir, floorFile))
                ? ImportSprite(dir, artDir, floorFile, Vector2.zero) : null;
            const string tileFile = "floor-tile.png";
            art.floorTile = File.Exists(Path.Combine(dir, tileFile)) ? ImportSprite(dir, artDir, tileFile, Vector2.zero) : null;
            art.floorTilePhase = art.floorTile ? TilePhase(Path.Combine(dir, tileFile)) : 0f;
            art.overlays = Pieces(meta["overlays"], dir, artDir, new Vector2(0.5f, 0));
            art.props = Pieces(meta["props"], dir, artDir, new Vector2(0.5f, 0));
            art.foreground = Pieces(meta["foreground"], dir, artDir, new Vector2(0.5f, 0));
            art.doorLamp = meta["door_lamp"] is JArray l ? new Vector2((float)l[0], (float)l[1]) : Vector2.zero;
            art.floorPeriod = art.perspectiveFloor || art.floorTile ? 0 : FloorPeriod(dir, meta);
            art.lights = (meta["lights"] as JArray ?? new JArray()).Select(t => new SceneArt.Glow
            {
                pos = new Vector2((float)t["x"], (float)t["y"]),
                radius = (float)t["radius"],
                intensity = (float)t["intensity"],
                color = new Color((float)t["color"][0], (float)t["color"][1], (float)t["color"][2]),
                mode = (string)t["mode"] ?? "steady",
                spillEnd = t["spill_end"] is JArray end ? new Vector2((float)end[0], (float)end[1]) : Vector2.zero,
                spillWidths = t["spill_widths"] is JArray widths ? new Vector2((float)widths[0], (float)widths[1]) : Vector2.zero,
                spillGain = (float?)t["spill_gain"] ?? 0f,
                blocker = t["blocker"] is JArray edge ? new Vector3((float)edge[0], (float)edge[1], (float)edge[2]) : Vector3.zero,
            }).ToArray();
            art.emitters = (meta["emitters"] as JArray ?? new JArray()).Select(t => new SceneArt.Emitter
            {
                kind = (string)t["kind"],
                pos = new Vector2((float?)t["x"] ?? 0f, (float?)t["y"] ?? 0f),
                size = new Vector2((float?)t["w"] ?? 1f, (float?)t["h"] ?? 1f),
                order = (int?)t["order"] ?? 0,
            }).ToArray();
            EditorUtility.SetDirty(art);
            Debug.Log($"[Import] scene {room}: {art.backdrop.Length} backdrop, {art.overlays.Length} overlays, {art.props.Length} props, " +
                      $"{art.foreground.Length} foreground, {art.lights.Length} lights, {art.emitters.Length} emitters, " +
                      (art.floorTile ? "tiled perspective floor" : art.perspectiveFloor ? "full-depth perspective floor" : $"floor rows repeat every {art.floorPeriod} px"));
        }

        /// Re-import only the painted rooms (Scholay > Import Scenes), e.g. after the floor measurement changed.
        [MenuItem("Scholay/Import Scenes")]
        public static void ImportScenes()
        {
            ImportAll(GameAssetImporter.SourceDir);
            AssetDatabase.SaveAssets();
        }

        /// The vertical period (px) of the floor pattern just behind the floor's front edge, so PaintedRoom can repeat the
        /// strip in front of it without a seam. Measured on the layer the player sees there: a full-width floor overlay
        /// standing on the screen bottom (the camp's ground) if the room has one, else the first backdrop half.
        /// Offset for PerspectiveFloor's texture so the wall base lands on the tile's calmest row (least horizontal edge
        /// nearby), away from grout joints and lane lines.
        static float TilePhase(string png)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(png))) return 0f;
                int w = tex.width, h = tex.height;
                var px = tex.GetPixels();   // row 0 = bottom = UV v 0
                var edge = new float[h];
                for (int y = 0; y < h; y++)
                {
                    int up = (y + 1) % h; float sum = 0f;
                    for (int x = 0; x < w; x++) sum += Mathf.Abs(px[y * w + x].grayscale - px[up * w + x].grayscale);
                    edge[y] = sum / w;
                }
                int reach = Mathf.Max(2, h / 24), best = 0; float bestScore = float.MaxValue;
                for (int y = 0; y < h; y++)
                {
                    float score = 0f;
                    for (int k = -reach; k <= reach; k++) score += edge[(y + k + h) % h];
                    if (score < bestScore) { bestScore = score; best = y; }
                }
                float back = DepthBody.DepthAt(PaintedRoom.WallBaseY) / PerspectiveFloor.TileDepth;
                return Mathf.Repeat((best + 0.5f) / h - back, 1f);
            }
            finally { Object.DestroyImmediate(tex); }
        }

        static int FloorPeriod(string dir, JObject meta)
        {
            JObject floor = null;
            if (meta["overlays"] is JArray overlays)
                foreach (JObject o in overlays)
                    if (Mathf.Approximately((float?)o["y"] ?? -5.4f, -5.4f) && ((string)o["png"] ?? "").StartsWith("floor")) { floor = o; break; }
            if (floor == null && meta["backdrop"] is JArray backdrop && backdrop.Count > 0) floor = (JObject)backdrop[0];
            var png = floor != null ? Path.Combine(dir, (string)floor["png"]) : null;
            if (png == null || !File.Exists(png)) return 0;

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(png))) return 0;
                var px = tex.GetPixels32();   // bottom row first
                int w = tex.width, h = tex.height;
                float bottom = (float?)floor["y"] ?? -5.4f;
                int front = Mathf.RoundToInt((DepthBody.ArtFloorY - bottom) * GameConst.PPU);   // rows below the front edge
                // the floor rows behind the edge: up to just under the wall base (258 px), while the layer is opaque there
                int band = 0;
                while (band < 258 && front + band < h && RowAlpha(px, w, front + band) > 200f) band++;
                if (band < 20) return 5;   // a flat strip (the camp's ground right at the edge): any short repeat is seamless
                int best = 125; float bestScore = float.MaxValue;
                for (int period = 25; period < 200; period += 5)   // one art pixel is 5 px; tile rows are 60-65 px
                {
                    int n = band - period;
                    if (n < 15) break;
                    double cost = 0;
                    for (int r = 0; r < n; r++) cost += RowDiff(px, w, front + r, front + r + period);
                    cost /= n;
                    // the junction: the row at the front edge is followed by the strip's first row, which in the art
                    // follows the row one period further back
                    double junction = RowDiff(px, w, front + period, front);
                    float score = (float)(cost + 0.3 * junction);
                    if (score < bestScore) { bestScore = score; best = period; }
                }
                return best;
            }
            finally { Object.DestroyImmediate(tex); }
        }

        static float RowAlpha(Color32[] px, int w, int row)
        {
            long sum = 0;
            for (int x = 0, i = row * w; x < w; x++, i++) sum += px[i].a;
            return sum / (float)w;
        }

        /// Mean absolute RGB difference between two rows (0-255 scale).
        static double RowDiff(Color32[] px, int w, int a, int b)
        {
            long sum = 0;
            for (int x = 0, i = a * w, j = b * w; x < w; x++, i++, j++)
                sum += System.Math.Abs(px[i].r - px[j].r) + System.Math.Abs(px[i].g - px[j].g) + System.Math.Abs(px[i].b - px[j].b);
            return sum / (3.0 * w);
        }

        static SceneArt.Piece[] Pieces(JToken list, string srcDir, string artDir, Vector2 pivot)
        {
            var result = new List<SceneArt.Piece>();
            if (!(list is JArray arr)) return result.ToArray();
            foreach (JObject e in arr)
            {
                var png = (string)e["png"];
                var src = Path.Combine(srcDir, png);
                if (!File.Exists(src)) { Debug.LogWarning("[Import] missing scene png " + src); continue; }
                result.Add(new SceneArt.Piece
                {
                    sprite = ImportSprite(srcDir, artDir, png, pivot),
                    x = (float?)e["x"] ?? 0f,
                    y = (float?)e["y"] ?? -5.4f,
                    depth = (float?)e["depth"] ?? 0f,
                    parallax = (float?)e["parallax"] ?? 1f,
                });
            }
            return result.ToArray();
        }

        static Sprite ImportSprite(string srcDir, string artDir, string png, Vector2 pivot)
        {
            var src = Path.Combine(srcDir, png);
            var dst = $"{artDir}/{png}";
            if (!File.Exists(dst) || !File.ReadAllBytes(src).SequenceEqual(File.ReadAllBytes(dst)))
            {
                File.Copy(src, dst, true);
                AssetDatabase.ImportAsset(dst);
            }
            ConfigureSprite(dst, pivot);
            return AssetDatabase.LoadAssetAtPath<Sprite>(dst);
        }

        static void ConfigureSprite(string path, Vector2 pivot)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            bool ok = ti.textureType == TextureImporterType.Sprite && ti.spriteImportMode == SpriteImportMode.Single
                      && Mathf.Approximately(ti.spritePixelsPerUnit, GameConst.PPU) && s.spritePivot == pivot
                      && ti.textureCompression == TextureImporterCompression.Uncompressed && ti.maxTextureSize >= 4096;
            if (ok) return;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = GameConst.PPU;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 4096;
            ti.alphaIsTransparency = true;
            ti.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivot;
            s.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(s);
            ti.SaveAndReimport();
        }
    }
}
