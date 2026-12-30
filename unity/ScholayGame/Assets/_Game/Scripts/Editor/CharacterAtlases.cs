using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace ScholayGame.EditorTools
{
    /// The action sheets of one character packed into Sprite Atlas pages: a sheet is mostly empty cell around a small
    /// drawing, and a page keeps only the drawn part of each frame. One atlas per character (the name before the first
    /// hyphen of the action id), so that a character's pages can later be loaded apart from everyone else's.
    /// Pixels are untouched on a computer: point sampled, uncompressed, no rotation, nothing bled into the gaps.
    public static class CharacterAtlases
    {
        const string Dir = ProjectBootstrap.Root + "/Art/CharacterAtlases";
        const string Characters = ProjectBootstrap.Root + "/Art/Characters";
        const string Actions = ProjectBootstrap.Root + "/Data/Actions";
        const int Page = 2048;   // measured 12-23: 2048 pages come to 1345 MB for all characters, 4096 pages to 1466 MB (the last page of each atlas is rounded up)

        /// Which atlas an action's sheets go into.
        internal static string Group(string action) => action.Split('-')[0];

        /// Puts the sheets every action draws from into its character's atlas; GameAssetImporter calls it after an import.
        /// Only sheets an action uses: an old sheet left lying in a folder stays out.
        [MenuItem("Scholay/Pack Character Atlases")]
        public static void Sync()
        {
            Directory.CreateDirectory(Dir);
            var groups = new SortedDictionary<string, List<string>>();
            var left = new List<string>();
            foreach (var asset in Directory.GetFiles(Actions, "*.asset"))
            {
                var clip = AssetDatabase.LoadAssetAtPath<LayeredClip>(asset.Replace('\\', '/'));
                if (!clip) continue;
                foreach (var sprite in clip.body.Concat(clip.over))
                {
                    string sheet = sprite ? AssetDatabase.GetAssetPath(sprite) : null;
                    if (string.IsNullOrEmpty(sheet) || !sheet.StartsWith(Characters + "/", System.StringComparison.Ordinal)) continue;
                    if (!Plain(sheet)) { if (!left.Contains(sheet)) left.Add(sheet); continue; }
                    if (!groups.TryGetValue(Group(clip.name), out var list)) groups[Group(clip.name)] = list = new List<string>();
                    if (!list.Contains(sheet)) list.Add(sheet);
                }
            }
            int made = 0, changed = 0;
            foreach (var (name, folders) in groups)
            {
                string path = Dir + "/" + name + ".spriteatlasv2";
                var want = folders.OrderBy(f => f, System.StringComparer.Ordinal).Select(f => (Object)AssetDatabase.LoadAssetAtPath<Texture2D>(f)).Where(o => o).ToArray();
                bool fresh = !File.Exists(path);
                var atlas = fresh ? new SpriteAtlasAsset() : SpriteAtlasAsset.Load(path);
                if (!fresh)
                {
                    var has = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                    var now = has ? has.GetPackables() : new Object[0];
                    if (now.Length == want.Length && now.Intersect(want).Count() == want.Length) continue;
                    atlas.Remove(now);
                    changed++;
                }
                else made++;
                atlas.Add(want);
                SpriteAtlasAsset.Save(atlas, path);
                AssetDatabase.ImportAsset(path);
                if (fresh) Settings(path);
            }
            foreach (string file in Directory.GetFiles(Dir, "*.spriteatlasv2"))
                if (AssetImporter.GetAtPath(file.Replace('\\', '/')) is SpriteAtlasImporter importer && Phone(importer)) importer.SaveAndReimport();
            // a character with no actions left
            foreach (var file in Directory.GetFiles(Dir, "*.spriteatlasv2"))
                if (!groups.ContainsKey(Path.GetFileNameWithoutExtension(file))) AssetDatabase.DeleteAsset(file.Replace('\\', '/'));
            Debug.Log($"[CharacterAtlases] {groups.Count} atlases over {groups.Sum(g => g.Value.Count)} sheets, {made} new, {changed} changed"
                + (left.Count > 0 ? $"; {left.Count} sheets stay as they are (not point sampled, or imported smaller than drawn): {string.Join(", ", left.Select(Path.GetFileNameWithoutExtension))}" : ""));
        }

        /// A page holds a sheet's pixels as they are. A sheet the importer shrinks or smooths is not shown as drawn
        /// today, and would look different from a page: it stays out.
        static bool Plain(string sheet)
        {
            if (AssetImporter.GetAtPath(sheet) is not TextureImporter importer || importer.filterMode != FilterMode.Point) return false;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(sheet);
            importer.GetSourceTextureWidthAndHeight(out int w, out int h);
            return texture && texture.width == w && texture.height == h && importer.textureCompression == TextureImporterCompression.Uncompressed;
        }

        static void Settings(string path)
        {
            var importer = (SpriteAtlasImporter)AssetImporter.GetAtPath(path);
            importer.includeInBuild = true;
            importer.packingSettings = new SpriteAtlasPackingSettings { enableRotation = false, enableTightPacking = false, enableAlphaDilation = false, padding = 2 };
            importer.textureSettings = new SpriteAtlasTextureSettings { filterMode = FilterMode.Point, generateMipMaps = false, readable = false, sRGB = true };
            var platform = importer.GetPlatformSettings("DefaultTexturePlatform");
            platform.maxTextureSize = Page;
            platform.textureCompression = TextureImporterCompression.Uncompressed;
            platform.format = TextureImporterFormat.RGBA32;
            importer.SetPlatformSettings(platform);
            Phone(importer);
            importer.SaveAndReimport();
        }

        /// The pages on a phone: compressed like every other picture there (PhoneTextures).
        static bool Phone(SpriteAtlasImporter importer)
        {
            bool changed = false;
            foreach (string name in PhoneTextures.Platforms)
            {
                var phone = importer.GetPlatformSettings(name);
                if (phone.overridden && phone.format == PhoneTextures.Format && phone.maxTextureSize == Page && phone.compressionQuality == PhoneTextures.Quality) continue;
                phone.overridden = true;
                phone.maxTextureSize = Page;
                phone.format = PhoneTextures.Format;
                phone.compressionQuality = PhoneTextures.Quality;
                importer.SetPlatformSettings(phone);
                changed = true;
            }
            return changed;
        }

        /// What the pages weigh against the sheets they replace (logs one line per atlas and a total).
        public static void Report()
        {
            var preview = typeof(SpriteAtlasExtensions).GetMethod("GetPreviewTextures", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            long allSheets = 0, allPages = 0; int pagesN = 0;
            var lines = new List<string>();
            foreach (var file in Directory.GetFiles(Dir, "*.spriteatlasv2").OrderBy(f => f))
            {
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(file.Replace('\\', '/'));
                if (!atlas) continue;
                long sheets = 0;
                foreach (var sheet in atlas.GetPackables())
                    if (sheet is Texture2D t) sheets += (long)t.width * t.height * 4;
                var pages = preview != null ? (Texture2D[])preview.Invoke(null, new object[] { atlas }) : new Texture2D[0];
                long packed = pages.Sum(t => (long)t.width * t.height * 4);
                allSheets += sheets; allPages += packed; pagesN += pages.Length;
                lines.Add($"{atlas.name}\t{atlas.spriteCount}\t{sheets / 1048576f:0.0}\t{packed / 1048576f:0.0}\t{string.Join(" ", pages.Select(t => t.width + "x" + t.height))}");
            }
            File.WriteAllText("Temp/character-atlases.tsv", "atlas\tsprites\tsheets MB\tpages MB\tpages\n" + string.Join("\n", lines) + "\n");
            Debug.Log($"[CharacterAtlases] sheets {allSheets / 1048576f:0.0} MB -> {pagesN} pages {allPages / 1048576f:0.0} MB (Temp/character-atlases.tsv)");
        }
    
        /// Every frame in every atlas against the drawing it came from, pixel by pixel: what the page holds must be the
        /// sheet's pixels, and nothing drawn may be left outside it. Logs a total and the worst frames; false = differences.
        public static bool Verify()
        {
            long frames = 0, same = 0, wrong = 0, lost = 0; int worstAlpha = 0;
            var worst = new List<string>();
            var files = new Dictionary<string, (Color32[] px, int w, int h)>();
            foreach (var file in Directory.GetFiles(Dir, "*.spriteatlasv2").OrderBy(f => f))
            {
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(file.Replace('\\', '/'));
                if (!atlas) continue;
                var originals = new Dictionary<string, Sprite>();
                foreach (var sheet in atlas.GetPackables())
                    foreach (var sprite in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(sheet)).OfType<Sprite>())
                    {
                        if (originals.ContainsKey(sprite.name)) { wrong++; worst.Add(atlas.name + ": two frames are called " + sprite.name); }
                        originals[sprite.name] = sprite;
                    }
                var packed = new Sprite[atlas.spriteCount];
                atlas.GetSprites(packed);
                var pages = new Dictionary<Texture2D, Color32[]>();
                files.Clear();
                foreach (var s in packed)
                {
                    string name = s.name.Replace("(Clone)", "");
                    if (!originals.TryGetValue(name, out var o)) { wrong++; worst.Add(atlas.name + ": no original for " + name); continue; }
                    string path = AssetDatabase.GetAssetPath(o);
                    if (!files.TryGetValue(path, out var sheet))
                    {
                        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        t.LoadImage(File.ReadAllBytes(path));
                        files[path] = sheet = (t.GetPixels32(), t.width, t.height);
                        Object.DestroyImmediate(t);
                    }
                    if (!pages.TryGetValue(s.texture, out var page)) pages[s.texture] = page = Read(s.texture);
                    int pw = s.texture.width;
                    var at = s.textureRect; var off = s.textureRectOffset; var r = o.rect;
                    int ax = Mathf.RoundToInt(at.x), ay = Mathf.RoundToInt(at.y), aw = Mathf.RoundToInt(at.width), ah = Mathf.RoundToInt(at.height);
                    int ox = Mathf.RoundToInt(off.x), oy = Mathf.RoundToInt(off.y);
                    int rx = Mathf.RoundToInt(r.x), ry = Mathf.RoundToInt(r.y), rw = Mathf.RoundToInt(r.width), rh = Mathf.RoundToInt(r.height);
                    long bad = 0, out_ = 0;
                    for (int y = 0; y < rh; y++)
                        for (int x = 0; x < rw; x++)
                        {
                            var a = sheet.px[(ry + y) * sheet.w + rx + x];
                            int u = x - ox, v = y - oy;
                            if (u < 0 || v < 0 || u >= aw || v >= ah) { if (a.a != 0) { out_++; worstAlpha = Mathf.Max(worstAlpha, a.a); } continue; }
                            var b = page[(ay + v) * pw + ax + u];
                            if (a.a != b.a || (a.a != 0 && (a.r != b.r || a.g != b.g || a.b != b.b))) bad++;
                        }
                    frames++;
                    if (bad == 0 && out_ == 0) same++;
                    else { wrong += bad; lost += out_; if (worst.Count < 12) worst.Add($"{name}: {bad} differ, {out_} left out (frame {rw}x{rh}, kept {aw}x{ah} at {ox},{oy})"); }
                }
            }
            Debug.Log($"[CharacterAtlases] verify: {frames} frames, {same} identical; pixels that differ {wrong}, drawn pixels left out {lost} (strongest alpha {worstAlpha})\n" + string.Join("\n", worst));
            return frames > 0 && same == frames;
        }

        static Color32[] Read(Texture2D page)
        {
            var rt = RenderTexture.GetTemporary(page.width, page.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var filter = page.filterMode;
            Graphics.Blit(page, rt);
            var was = RenderTexture.active; RenderTexture.active = rt;
            var copy = new Texture2D(page.width, page.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, page.width, page.height), 0, 0); copy.Apply();
            RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
            var px = copy.GetPixels32();
            Object.DestroyImmediate(copy);
            return px;
        }
}
}
