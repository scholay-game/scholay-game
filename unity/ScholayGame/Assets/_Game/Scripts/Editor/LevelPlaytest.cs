// Imports assets, builds Level01, runs it in play mode with LevelAutopilot and quits with its result.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.LevelPlaytest.Run
// Menu: Scholay > Run Level Playtest
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class LevelPlaytest
    {
        static double startedAt;
        static bool quitWhenDone;

        public static void Run() { Start(true); }

        [MenuItem("Scholay/Run Level Playtest")]
        static void RunInEditor() { Start(false); }

        /// Import + build the scene only (no play mode). Use with -quit.
        public static void ImportAndBuild()
        {
            GameAssetImporter.ImportAll();
            LevelBuilder.Build();
        }

        static void Start(bool quit)
        {
            quitWhenDone = quit;
            LevelBuilder.Build();
            EditorSceneManager.OpenScene(LevelBuilder.LevelScene);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            LabAutopilot.Requested = false;
            LevelAutopilot.Requested = true;
            LevelAutopilot.Done = false;
            var args = System.Environment.GetCommandLineArgs();   // -level-sections run,throw: those parts only (batch mode)
            int only = System.Array.IndexOf(args, "-level-sections");
            if (only >= 0 && only + 1 < args.Length) LevelAutopilot.Only = args[only + 1];
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > 900;
            if (!LevelAutopilot.Done && !timeout) return;
            EditorApplication.update -= Watch;
            LevelAutopilot.Requested = false;
            Debug.Log(timeout ? "[LevelPlaytest] TIMEOUT\n" + LevelAutopilot.Partial : "[LevelPlaytest] finished\n" + LevelAutopilot.Report);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            if (quitWhenDone)
                EditorApplication.Exit(!timeout && LevelAutopilot.Report.Contains("STATUS OK") && !LevelAutopilot.Report.Contains("FAIL") ? 0 : 1);
        }
    }
}
