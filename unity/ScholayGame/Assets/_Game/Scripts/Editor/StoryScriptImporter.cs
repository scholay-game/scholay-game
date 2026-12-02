using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    /// Story.scholaystory (written by planning/export_story.py from planning/剧情脚本.md) -> StoryScript.
    [ScriptedImporter(1, "scholaystory")]
    public sealed class StoryScriptImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            var script = ScriptableObject.CreateInstance<StoryScript>();
            JsonUtility.FromJsonOverwrite(File.ReadAllText(context.assetPath), script);
            if (script.scenes.Length == 0) context.LogImportWarning("Story file has no scenes: " + context.assetPath);
            context.AddObjectToAsset("Story", script);
            context.SetMainObject(script);
        }
    }
}
