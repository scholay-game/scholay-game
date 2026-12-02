using System.IO;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Library effect sheets (Resources/FxLib/<clip>.png, made by scripts/build_fxlib.py): a plain texture that FxClip
    /// cuts into frames at runtime from <clip>.json, so the importer makes no sprites. Kept at its own size (no
    /// power-of-two rounding, no mipmaps) and compressed; the builder puts every cell on 4-pixel blocks, so a
    /// compression block never mixes two frames. Painted light and smoke filter smoothly; pixel-art clips stay sharp.
    sealed class FxLibImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/FxLib/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = false;
            ti.filterMode = Pixel(Path.ChangeExtension(assetPath, ".json")) ? FilterMode.Point : FilterMode.Bilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.sRGBTexture = true;
            ti.isReadable = false;
            ti.maxTextureSize = 4096;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        static bool Pixel(string json) => File.Exists(json) && JsonUtility.FromJson<Meta>(File.ReadAllText(json)).pixel;

        [System.Serializable] class Meta { public bool pixel; }
    }
}
