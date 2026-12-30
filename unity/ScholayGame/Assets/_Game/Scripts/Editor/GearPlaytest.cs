// Every worn piece's effect in a solo maze room, one by one (GearFxCheck), then quits. The same as tools/unity do gearfx, without an open editor.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.GearPlaytest.Run
//   -campaign-progression -scholayDataPath <temporary folder>
// On the T420s: gh workflow run unity-nightly.yml --ref <branch> -f runner=t420 -f tests="gearfx"
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class GearPlaytest
    {
        const double Limit = 2100;
        static double startedAt;
        static bool begun;

        public static void Run()
        {
            LevelBuilder.Build();
            EditorSceneManager.OpenScene(LevelBuilder.LevelScene);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            LabAutopilot.Requested = LevelAutopilot.Requested = BossAutopilot.Requested = SupplyAutopilot.Requested = CampaignAutopilot.Requested = false;
            CampaignState.Reset();
            CampaignState.JumpTo(1, 1);   // the first maze room, not the camp: the camp has no maze to check
            StoryStage.AutoAdvanceSeconds = .3f;
            begun = false;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > Limit;
            if (!timeout && !GearFxCheck.Done)
            {
                if (!begun && EditorApplication.isPlaying && Time.timeSinceLevelLoad > 5f) begun = GearFxCheck.Start(Object.FindFirstObjectByType<LevelDirector>());
                return;
            }
            EditorApplication.update -= Watch;
            string report = GearFxCheck.Report;
            Debug.Log((timeout ? "[GearPlaytest] TIMEOUT" + (begun ? "" : " (the checks never started)") : "[GearPlaytest] finished") + "\n" + report);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            EditorApplication.Exit(!timeout && !report.Contains("FAIL ") ? 0 : 1);
        }
    }
}
