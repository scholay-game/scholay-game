using System.IO;
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Skill effect layers (Resources/SkillFx/<layer>/NN.png, see planning/特效制作规范.md): sprites at 100 px per unit
    /// (drawn at final size, never scaled), pivot on the layer's anchor from <layer>.json, smooth filtering (the layers are
    /// painted light and rock, not pixel art), no compression and no mipmaps.
    sealed class SkillFxImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/SkillFx/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 100f;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.alphaIsTransparency = true;
            ti.maxTextureSize = 2048;
            var settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = Pivot(Path.GetDirectoryName(assetPath));
            settings.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(settings);
        }

        static Vector2 Pivot(string layerDir)
        {
            string json = layerDir + ".json";
            if (!File.Exists(json)) return new Vector2(.5f, 0f);
            var meta = JsonUtility.FromJson<Meta>(File.ReadAllText(json));
            return meta.pivot != null && meta.pivot.Length == 2 ? new Vector2(meta.pivot[0], meta.pivot[1]) : new Vector2(.5f, 0f);
        }

        [System.Serializable] class Meta { public float[] pivot; }
    }
}
