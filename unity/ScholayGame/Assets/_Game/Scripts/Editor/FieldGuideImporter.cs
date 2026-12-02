using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    [ScriptedImporter(1, "scholaycodex")]
    public sealed class FieldGuideImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            var catalog = ScriptableObject.CreateInstance<FieldGuideCatalog>();
            JsonUtility.FromJsonOverwrite(File.ReadAllText(context.assetPath), catalog);
            foreach (var entry in catalog.entries)
            {
                if (string.IsNullOrEmpty(entry.artPath)) continue;
                context.DependsOnArtifact(entry.artPath);
                entry.art = AssetDatabase.LoadAssetAtPath<Sprite>(entry.artPath);
                if (!entry.art) context.LogImportWarning($"Missing portrait for {entry.id}: {entry.artPath}");
            }
            context.AddObjectToAsset("Catalog", catalog);
            context.SetMainObject(catalog);
        }
    }
}
