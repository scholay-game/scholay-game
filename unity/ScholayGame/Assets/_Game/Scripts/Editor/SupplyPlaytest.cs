// Builds Level01 and checks every buff-then-repeat skill with SupplyAutopilot (legacy room, no campaign), then quits.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.SupplyPlaytest.Run
// Menu: Scholay > Run Supply Playtest
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class SupplyPlaytest
    {
        static double startedAt;
        static bool quitWhenDone, campaignWas;

        public static void Run() { Start(true); }

        [MenuItem("Scholay/Run Supply Playtest")]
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
            CampaignAutopilot.Requested = false;
            campaignWas = LevelDirector.UseCampaign;
            LevelDirector.UseCampaign = false;
            SupplyAutopilot.Requested = true;
            SupplyAutopilot.Done = false;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > 1500;
            if (!SupplyAutopilot.Done && !timeout) return;
            EditorApplication.update -= Watch;
            SupplyAutopilot.Requested = false;
            LevelDirector.UseCampaign = campaignWas;
            Debug.Log(timeout ? "[SupplyPlaytest] TIMEOUT" : "[SupplyPlaytest] finished\n" + SupplyAutopilot.Report);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            if (quitWhenDone) EditorApplication.Exit(!timeout && SupplyAutopilot.Report.Contains("STATUS OK") ? 0 : 1);
        }
    }
}
