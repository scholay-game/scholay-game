using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Phones only: every picture that is stored uncompressed is imported as ASTC 4x4, a quarter of the memory (approved
    /// 2026-12-28 from outputs/2026-12-28-贴图压缩样品). Computer imports do not pass here. New pictures follow by
    /// themselves; a phone import writes the setting into .meta files, which are not to be committed. The character pages
    /// are not textures of their own: CharacterAtlases gives each atlas the same format in its settings.
    sealed class PhoneTextures : AssetPostprocessor
    {
        internal const TextureImporterFormat Format = TextureImporterFormat.ASTC_4x4;
        internal const int Quality = 100;
        internal static readonly string[] Platforms = { "Android", "iPhone" };

        /// After the importers that set a folder's own rules.
        public override int GetPostprocessOrder() => 1000;

        void OnPreprocessTexture()
        {
            var target = context.selectedBuildTarget;
            if (target != BuildTarget.Android && target != BuildTarget.iOS) return;
            if (!assetPath.StartsWith(ProjectBootstrap.Root + "/") || assetPath.StartsWith(ProjectBootstrap.Root + "/AppIcon/")) return;
            var ti = (TextureImporter)assetImporter;
            // packed into pages, which are compressed as a whole: compressing the sheet first would do it twice
            if (assetPath.StartsWith(ProjectBootstrap.Root + "/Art/Characters/") && ti.filterMode == FilterMode.Point) return;
            // story pictures wait until the lead has seen samples of them compressed (2026-12-28)
            if (assetPath.StartsWith(ProjectBootstrap.Root + "/Resources/Sprites/story-")) return;
            // read by code or holding numbers instead of colours: exact values matter
            if (ti.isReadable || !ti.sRGBTexture || ti.textureCompression != TextureImporterCompression.Uncompressed) return;
            var phone = ti.GetPlatformTextureSettings(target == BuildTarget.iOS ? "iPhone" : "Android");
            phone.overridden = true;
            phone.maxTextureSize = ti.maxTextureSize;
            phone.format = Format;
            phone.compressionQuality = Quality;
            ti.SetPlatformTextureSettings(phone);
        }
    }
}
