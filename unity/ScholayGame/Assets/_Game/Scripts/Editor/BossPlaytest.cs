// Builds Level01 and fights every boss of BossCatalog with BossAutopilot (legacy room, no campaign), then quits.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.BossPlaytest.Run [-bosses prince,difa]
// Menu: Scholay > Run Boss Playtest
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class BossPlaytest
    {
        static double startedAt;
        static bool quitWhenDone, campaignWas;

        public static void Run() { Start(true); }

        [MenuItem("Scholay/Run Boss Playtest")]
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
            BossAutopilot.Only = "";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-bosses") BossAutopilot.Only = args[i + 1];
            BossAutopilot.Requested = true;
            BossAutopilot.Done = false;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > 1500;
            if (!BossAutopilot.Done && !timeout) return;
            EditorApplication.update -= Watch;
            BossAutopilot.Requested = false;
            LevelDirector.UseCampaign = campaignWas;
            Debug.Log(timeout ? "[BossPlaytest] TIMEOUT" : "[BossPlaytest] finished\n" + BossAutopilot.Report);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            if (quitWhenDone) EditorApplication.Exit(!timeout && BossAutopilot.Report.Contains("STATUS OK") ? 0 : 1);
        }
    }
}
