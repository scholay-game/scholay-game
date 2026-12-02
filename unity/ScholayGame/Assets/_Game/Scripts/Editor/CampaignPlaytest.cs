// Builds Level01 and walks the whole campaign with CampaignAutopilot (every room of all three playthroughs), then quits.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.CampaignPlaytest.Run
// Menu: Scholay > Run Campaign Playtest
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class CampaignPlaytest
    {
        static double startedAt;
        static bool quitWhenDone;

        public static void Run() { Start(true); }

        [MenuItem("Scholay/Run Campaign Playtest")]
        static void RunInEditor() { Start(false); }

        static void Start(bool quit)
        {
            quitWhenDone = quit;
            LevelBuilder.Build();
            EditorSceneManager.OpenScene(LevelBuilder.LevelScene);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            LabAutopilot.Requested = false;
            LevelAutopilot.Requested = false;
            CampaignAutopilot.Requested = true;
            CampaignAutopilot.Done = false;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > 1800;   // three journeys with every scene read
            if (!CampaignAutopilot.Done && !timeout) return;
            EditorApplication.update -= Watch;
            CampaignAutopilot.Requested = false;
            Debug.Log(timeout ? "[CampaignPlaytest] TIMEOUT" : "[CampaignPlaytest] finished\n" + CampaignAutopilot.Report);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            if (quitWhenDone) EditorApplication.Exit(!timeout && CampaignAutopilot.Report.Contains("STATUS OK") ? 0 : 1);
        }
    }
}
