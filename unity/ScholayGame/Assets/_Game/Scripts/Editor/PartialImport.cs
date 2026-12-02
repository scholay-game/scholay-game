// Imports only part of game-assets, for checkouts that do not hold every source file.
// CLI: Unity -batchmode -quit -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.PartialImport.Run [-rooms] [-actions id,id]
using UnityEditor;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class PartialImport
    {
        public static void Run()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-rooms") SceneArtImporter.ImportAll(GameAssetImporter.SourceDir);
                if (args[i] == "-actions" && i + 1 < args.Length) GameAssetImporter.ImportActions(args[i + 1].Split(','));
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PartialImport] done");
        }
    }
}
