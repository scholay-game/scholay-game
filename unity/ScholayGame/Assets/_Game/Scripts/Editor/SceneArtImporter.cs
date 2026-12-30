// Imports painted rooms: game-assets/scenes/<room>/scene.json + PNGs -> Art/Scenes/<room>/*.png + Data/Scenes/<room>.asset
// Runs as part of GameAssetImporter.ImportAll.
//
// The rooms are painted in blocks of 5 x 5 pixels, or of 3 x 3 (scripts/room_grain.py). The sources spell every block out; Art/Scenes keeps one
// pixel per block (20 or 33.3 pixels per unit) wherever that loses nothing, a 25th or a 9th of the memory for the same picture on screen (ImportSprite).
//
// scene.json (world units, 100 px per unit):
// { "backdrop":   [{"png": "backdrop-left.png", "x": -9.6}],                 // left edge; bottom edge at the screen bottom
//   "overlays":   [{"png": "seam-pillar.png", "x": 14.4, "y": -1.6}],        // centre of the bottom edge
//   "props":      [{"png": "prop-tank.png", "x": 3.0, "depth": 3.0}],        // stands on the floor at that depth
//   "foreground": [{"png": "fg-fern.png", "x": -3.0, "parallax": 1.25}],     // x = where it sits when the camera looks at x
//                 {"png": "fg-lamp.png", "x": 8.0, "parallax": 1.3, "anchor": "top"}  // hangs from the top of the screen
//                 foreground "y": standing pieces: lift above the room's bottom; "top" pieces: their top above the screen's top
//   "lights":     [{"x", "y", "radius", "color", "intensity", "mode": steady|pulse|flicker,          // a lamp lit in the painting
//                   "spill_end": [x, y], "spill_widths": [at the lamp, at the end], "spill_gain",    // its light on the floor
//                   "follow": "fg-01.png",                                                           // painted on that foreground piece
//                   "stays": true}]                                                                  // a door's patch paints it again: lit with the door too
//   "outdoor": true,                                                         // the sky is above it (PlanePass shows the plane)
//   "foreground_fill": false,                                                // no mirrored repeats between the pieces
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
            RoomSpace.Use(null);   // measured with the standard floor, whatever was played last
            foreach (var dir in Directory.GetDirectories(root))
                if (File.Exists(Path.Combine(dir, "scene.json"))) ImportRoom(dir);
        }

        /// Only these rooms, and into Level01's list of rooms: a new room does not touch the others.
        internal static void ImportRooms(params string[] rooms)
        {
            RoomSpace.Use(null);
            foreach (var r in rooms) ImportRoom(Path.Combine(GameAssetImporter.SourceDir, "scenes", r));
            AssetDatabase.SaveAssets();
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(LevelBuilder.LevelScene);
            bool opened = !scene.isLoaded;
            if (opened) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(LevelBuilder.LevelScene, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var assets = scene.GetRootGameObjects().Select(go => go.GetComponentInChildren<GameAssets>(true)).First(a => a);
                var add = rooms.Select(r => AssetDatabase.LoadAssetAtPath<SceneArt>(RoomAsset(r))).Except(assets.rooms).ToArray();
                if (add.Length == 0) return;
                assets.rooms = assets.rooms.Concat(add).ToArray();
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save room registration");
            }
            finally { if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
        }

        /// New dialogue portraits registered in the level too: nothing else in it is touched.
        internal static void RegisterPortraits(params string[] names)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(LevelBuilder.LevelScene);
            bool opened = !scene.isLoaded;
            if (opened) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(LevelBuilder.LevelScene, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var assets = scene.GetRootGameObjects().Select(go => go.GetComponentInChildren<GameAssets>(true)).First(a => a);
                var add = names.Select(n => AssetDatabase.LoadAssetAtPath<Sprite>($"{GameAssetImporter.ArtPortraits}/{n}.png")).Where(p => p).Except(assets.portraits).ToArray();
                if (add.Length == 0) return;
                assets.portraits = assets.portraits.Concat(add).ToArray();
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save portrait registration");
            }
            finally { if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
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
                ? ImportSprite(dir, artDir, floorFile, Vector2.zero, true) : null;
            const string tileFile = "floor-tile.png";
            art.floorTile = File.Exists(Path.Combine(dir, tileFile)) ? ImportSprite(dir, artDir, tileFile, Vector2.zero) : null;
            art.floorTilePhase = art.floorTile ? TilePhase(Path.Combine(dir, tileFile)) : 0f;
            art.overlays = Pieces(meta["overlays"], dir, artDir, new Vector2(0.5f, 0));
            art.props = Pieces(meta["props"], dir, artDir, new Vector2(0.5f, 0));
            art.foreground = Pieces(meta["foreground"], dir, artDir, new Vector2(0.5f, 0), 0f);
            art.outdoor = (bool?)meta["outdoor"] ?? false;
            art.foregroundFill = (bool?)meta["foreground_fill"] ?? true;
            art.doorLamp = meta["door_lamp"] is JArray l ? new Vector2((float)l[0], (float)l[1]) : Vector2.zero;
            art.floorPeriod = art.perspectiveFloor || art.floorTile ? 0 : FloorPeriod(dir, meta);
            art.floorColor = FloorColor(dir, meta);
            ImportPlace(art, meta, dir, artDir);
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
                follow = (bool?)t["stays"] == true ? SceneArt.Glow.StaysWithDoor : ForegroundIndex(meta, (string)t["follow"], room) + 1,
                blocker = t["blocker"] is JArray edge ? new Vector3((float)edge[0], (float)edge[1], (float)edge[2]) : Vector3.zero,
            }).ToArray();
            art.emitters = (meta["emitters"] as JArray ?? new JArray()).Select(t => new SceneArt.Emitter
            {
                kind = (string)t["kind"],
                pos = new Vector2((float?)t["x"] ?? 0f, (float?)t["y"] ?? 0f),
                size = new Vector2((float?)t["w"] ?? 1f, (float?)t["h"] ?? 1f),
                order = (int?)t["order"] ?? 0,
            }).ToArray();
            ImportDressing(art, (string)meta["dressing"], dir);
            EditorUtility.SetDirty(art);
            Debug.Log($"[Import] scene {room}: {art.backdrop.Length} backdrop, {art.overlays.Length} overlays, {art.props.Length} props, " +
                      $"{art.foreground.Length} foreground, {art.dressing.Length} dressing, {art.critters.Length} critters, {art.lights.Length} lights, {art.emitters.Length} emitters, " +
                      (art.floorTile ? "tiled perspective floor" : art.perspectiveFloor ? "full-depth perspective floor" : $"floor rows repeat every {art.floorPeriod} px"));
        }

        /// A place that is one whole painting (the camp): scene.json's "space", "walk", "pieces", "water" (scripts/camp_scene.py).
        static void ImportPlace(SceneArt art, JObject meta, string dir, string artDir)
        {
            art.space = new SceneArt.Space();
            art.pieces = null; art.water = null; art.standing = new SceneArt.Standing[0]; art.walk = new byte[0]; art.walkWidth = art.walkHeight = 0;
            if (!(meta["space"] is JObject space)) return;
            art.space = new SceneArt.Space
            {
                width = (float)space["width"], height = (float)space["height"], front = (float)space["front"], back = (float)space["back"],
                ambient = (float?)space["ambient"] ?? 1f,
            };
            var floor = (JArray)meta["floor_color"];
            art.floorColor = new Color((float)floor[0], (float)floor[1], (float)floor[2], 1f);
            art.pieces = ImportSprite(dir, artDir, "pieces.png", Vector2.zero, true);
            art.standing = ((JArray)meta["pieces"]).Select(t => new SceneArt.Standing
            {
                name = (string)t["name"], rect = new Rect((float)t["rect"][0], (float)t["rect"][1], (float)t["rect"][2], (float)t["rect"][3]),
                x = (float)t["x"], y = (float)t["y"], foot = (float)t["foot"], frames = (int?)t["frames"] ?? 1, fps = (float?)t["fps"] ?? 0f,
                over = (int?)t["over"] ?? 0, when = (string)t["when"] ?? "", see = (bool?)t["see"] ?? false,
            }).ToArray();
            art.water = ImportSprite(dir, artDir, "water.png", Vector2.zero).texture;
            art.waterAt = new Vector2((float)meta["water_at"][0], (float)meta["water_at"][1]);
            var water = (TextureImporter)AssetImporter.GetAtPath($"{artDir}/water.png");
            if (water.sRGBTexture || water.filterMode != FilterMode.Point || water.alphaIsTransparency)
            {   // numbers, not colours
                water.sRGBTexture = false; water.filterMode = FilterMode.Point; water.alphaIsTransparency = false;
                water.SaveAndReimport();
            }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                tex.LoadImage(File.ReadAllBytes(Path.Combine(dir, "walk.png")));
                var px = tex.GetPixels32();   // bottom row first
                int w = art.walkWidth = tex.width, h = art.walkHeight = tex.height;
                art.walk = new byte[(w * h + 7) / 8];
                for (int i = 0; i < w * h; i++)
                    if (px[(h - 1 - i / w) * w + i % w].r > 127) art.walk[i >> 3] |= (byte)(1 << (i & 7));
            }
            finally { Object.DestroyImmediate(tex); }
        }

        /// "follow": "fg-01.png" on a light: the foreground piece that lamp is painted on (-1: none, the light stays put).
        static int ForegroundIndex(JObject meta, string png, string room)
        {
            if (string.IsNullOrEmpty(png)) return -1;
            int i = (meta["foreground"] as JArray ?? new JArray()).ToList().FindIndex(t => (string)t["png"] == png);
            if (i < 0) Debug.LogError($"[Import] scene {room}: a light follows {png}, which is not in its foreground");
            return i;
        }

        /// A chapter's floor clutter and critters (game-assets/dressing/<set>/set.json), shared by its rooms:
        /// {"items": [{"png", "kind": flat|stand|carcass}], "critters": [{"name", "kind": crawl|swarm|fly, "frames": [png ...]}]}.
        static void ImportDressing(SceneArt art, string set, string sceneDir)
        {
            art.dressing = new SceneArt.Piece[0];
            art.critters = new SceneArt.Critter[0];
            if (string.IsNullOrEmpty(set)) return;
            var src = Path.GetFullPath(Path.Combine(sceneDir, "..", "..", "dressing", set));
            var json = Path.Combine(src, "set.json");
            if (!File.Exists(json)) { Debug.LogWarning("[Import] missing dressing set " + json); return; }
            var dst = $"{ProjectBootstrap.Root}/Art/Dressing/{set}";
            Directory.CreateDirectory(dst);
            var meta = JObject.Parse(File.ReadAllText(json));
            art.dressing = (meta["items"] as JArray ?? new JArray()).Where(t => File.Exists(Path.Combine(src, (string)t["png"])))
                .Select(t => new SceneArt.Piece
                {
                    sprite = ImportSprite(src, dst, (string)t["png"], new Vector2(0.5f, 0f)),
                    anchor = (string)t["kind"] ?? "stand",
                }).ToArray();
            art.critters = (meta["critters"] as JArray ?? new JArray()).Select(t => new SceneArt.Critter
            {
                name = (string)t["name"],
                kind = (string)t["kind"] ?? "crawl",
                frames = (t["frames"] as JArray ?? new JArray()).Select(f => ImportSprite(src, dst, (string)f, new Vector2(0.5f, 0f))).ToArray(),
            }).ToArray();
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

        /// SceneArt.floorColor: the whole floor painting, or the floor rows of the first backdrop half where the ground is
        /// part of it (from the floor's front edge up to the wall's foot).
        static Color FloorColor(string dir, JObject meta)
        {
            string png = new[] { "perspective-floor.png", "floor-tile.png" }.FirstOrDefault(f => File.Exists(Path.Combine(dir, f)));
            bool inBackdrop = png == null;
            if (inBackdrop) png = meta["backdrop"] is JArray backdrop && backdrop.Count > 0 ? (string)backdrop[0]["png"] : null;
            if (png == null || !File.Exists(Path.Combine(dir, png))) return Color.clear;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(Path.Combine(dir, png)))) return Color.clear;
                var px = tex.GetPixels32();   // bottom row first
                int from = inBackdrop ? Mathf.RoundToInt((DepthBody.ArtFloorY + 5.4f) * GameConst.PPU) : 0;
                int to = inBackdrop ? Mathf.RoundToInt((PaintedRoom.WallBaseY + 5.4f) * GameConst.PPU) : tex.height;
                long r = 0, g = 0, b = 0, n = 0;
                for (int i = from * tex.width; i < Mathf.Min(to * tex.width, px.Length); i++)
                {
                    if (px[i].a < 128) continue;
                    r += px[i].r; g += px[i].g; b += px[i].b; n++;
                }
                if (n == 0) return Color.clear;
                float Mean(long sum) => Mathf.Round(sum / (n * 255f) * 1000f) / 1000f;
                return new Color(Mean(r), Mean(g), Mean(b), 1f);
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

        static SceneArt.Piece[] Pieces(JToken list, string srcDir, string artDir, Vector2 pivot, float defaultY = -5.4f)
        {
            var result = new List<SceneArt.Piece>();
            if (!(list is JArray arr)) return result.ToArray();
            foreach (JObject e in arr)
            {
                var png = (string)e["png"];
                var anchor = (string)e["anchor"] ?? "";
                var src = Path.Combine(srcDir, png);
                if (!File.Exists(src)) { Debug.LogWarning("[Import] missing scene png " + src); continue; }
                result.Add(new SceneArt.Piece
                {
                    sprite = ImportSprite(srcDir, artDir, png, anchor == "top" ? new Vector2(0.5f, 1f) : pivot, true),
                    x = (float?)e["x"] ?? 0f,
                    y = (float?)e["y"] ?? defaultY,
                    depth = (float?)e["depth"] ?? 0f,
                    parallax = (float?)e["parallax"] ?? 1f,
                    anchor = anchor,
                });
            }
            return result.ToArray();
        }

        static readonly int[] Blocks = { 5, 3 };   // screen pixels to a painted block, each way

        /// `blocks`: keep one pixel per painted block, if the whole picture lies on the grid of 5 or of 3 pixels (chapter 3's walls
        /// and floors do not: they are cut pixel by pixel). Not for floor-tile.png: PerspectiveFloor lays it at a slant, and there the
        /// smaller picture looks different. A floor stored whole is 4800 pixels wide and comes in at 4096, a little blurred.
        static Sprite ImportSprite(string srcDir, string artDir, string png, Vector2 pivot, bool blocks = false)
        {
            var src = Path.Combine(srcDir, png);
            var dst = $"{artDir}/{png}";
            var bytes = File.ReadAllBytes(src);
            byte[] small = null; int block = 1;
            if (blocks) foreach (int b in Blocks) if ((small = OnePixelPerBlock(bytes, b)) != null) { block = b; break; }
            if (!File.Exists(dst) || !SamePicture(small ?? bytes, File.ReadAllBytes(dst), small != null))
            {
                File.WriteAllBytes(dst, small ?? bytes);
                AssetDatabase.ImportAsset(dst);
            }
            ConfigureSprite(dst, pivot, GameConst.PPU / block);
            return AssetDatabase.LoadAssetAtPath<Sprite>(dst);
        }

        /// `packed`: written by OnePixelPerBlock. Another machine may pack the same pixels into other bytes, which is no reason to save the file again.
        static bool SamePicture(byte[] a, byte[] b, bool packed)
        {
            if (a.SequenceEqual(b)) return true;
            if (!packed) return false;
            Texture2D x = new Texture2D(2, 2, TextureFormat.RGBA32, false), y = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                return x.LoadImage(a) && y.LoadImage(b) && x.width == y.width && x.height == y.height
                    && x.GetPixels32().Select(Packed).SequenceEqual(y.GetPixels32().Select(Packed));
            }
            finally { Object.DestroyImmediate(x); Object.DestroyImmediate(y); }
        }
        static int Packed(Color32 c) => c.r | c.g << 8 | c.b << 16 | c.a << 24;

        /// The picture with one pixel for each block, as a PNG; null when some block is not all one colour (a clear one's hidden colour included).
        static byte[] OnePixelPerBlock(byte[] png, int block)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Texture2D small = null;
            try
            {
                if (!tex.LoadImage(png) || tex.width % block != 0 || tex.height % block != 0) return null;
                var px = tex.GetPixels32();
                int w = tex.width, sw = w / block, sh = tex.height / block;
                var kept = new Color32[sw * sh];
                bool clear = false;
                for (int i = 0; i < px.Length; i++)
                {
                    int x = i % w, y = i / w;
                    var first = px[(y - y % block) * w + x - x % block];
                    var p = px[i];
                    if (p.r != first.r || p.g != first.g || p.b != first.b || p.a != first.a) return null;
                    kept[y / block * sw + x / block] = p;
                    clear |= p.a < 255;
                }
                small = new Texture2D(sw, sh, clear ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
                small.SetPixels32(kept);
                return small.EncodeToPNG();
            }
            finally { Object.DestroyImmediate(tex); if (small) Object.DestroyImmediate(small); }
        }

        static void ConfigureSprite(string path, Vector2 pivot, float ppu)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            bool ok = ti.textureType == TextureImporterType.Sprite && ti.spriteImportMode == SpriteImportMode.Single
                      && Mathf.Approximately(ti.spritePixelsPerUnit, ppu) && s.spritePivot == pivot
                      && ti.textureCompression == TextureImporterCompression.Uncompressed && ti.maxTextureSize >= 4096;
            if (ok) return;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = ppu;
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
