// Builds Level01 and runs LabAutopilot there without the campaign (room c1a, schoolbag Rhino, chapter 1 grunts), then quits with its result.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.LabPlaytest.Run
// Menu: Scholay > Run Lab Playtest (stays in the editor and stops play mode when done)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class LabPlaytest
    {
        static double startedAt;
        static bool quitWhenDone, campaignWas;

        public static void Run() { Start(true); }

        [MenuItem("Scholay/Run Lab Playtest")]
        static void RunInEditor() { Start(false); }

        static void Start(bool quit)
        {
            quitWhenDone = quit;
            LevelBuilder.Build();
            EditorSceneManager.OpenScene(LevelBuilder.LevelScene);
            // keep statics alive across entering play mode so the editor can read the result
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            LevelAutopilot.Requested = false;
            SupplyAutopilot.Requested = false;
            BossAutopilot.Requested = false;
            CampaignAutopilot.Requested = false;
            campaignWas = LevelDirector.UseCampaign;
            LevelDirector.UseCampaign = false;
            LabAutopilot.Requested = true;
            LabAutopilot.Done = false;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > 120;
            if (!LabAutopilot.Done && !timeout) return;
            EditorApplication.update -= Watch;
            LabAutopilot.Requested = false;
            LevelDirector.UseCampaign = campaignWas;
            Debug.Log(timeout ? "[Playtest] TIMEOUT" : "[Playtest] finished\n" + LabAutopilot.Report);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            if (quitWhenDone)
                EditorApplication.Exit(!timeout && LabAutopilot.Report.Contains("STATUS OK") && !LabAutopilot.Report.Contains("FAIL") ? 0 : 1);
        }
    }
}
