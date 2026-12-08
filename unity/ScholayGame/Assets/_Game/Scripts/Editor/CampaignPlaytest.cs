// Builds Level01 and walks the whole campaign with CampaignAutopilot (every room of all three playthroughs), then quits.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.CampaignPlaytest.Run
//   -scholayDataPath <temporary folder> [-campaign-progression] [-campaign-hero 0-3] [-campaign-until-chapter n]
// Real-combat statistics for one playthrough (0.2.0 M4; the report's CHAPTER rows, see planning/二周目数值台账.md):
//   ... CampaignPlaytest.Run -scholayDataPath <temporary folder> -campaign-progression -campaign-real -campaign-cycle 2
//   [-campaign-hero 0-3] [-campaign-chapter 0-8] [-campaign-until-chapter n] [-campaign-max-deaths 3]
//   [-campaign-bosses prince,difa] (chapters 1 and 2 draw their boss at random: name them to compare runs)
// Walk on from an older save (0.2.0 M6): put a copy of it in the data folder as campaign.json and add -campaign-continue
//   [-campaign-until-cycle 2] [-campaign-real]; the report says what the save held and what the game loaded from it.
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
            // -campaign-continue compares the loaded save with the file as an earlier version left it: read it before the game can touch it
            CampaignAutopilot.SaveBefore = System.IO.File.Exists(CampaignState.SavePath) ? System.IO.File.ReadAllText(CampaignState.SavePath) : null;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            // three journeys with every scene read; one journey of real fights (with its defeats) takes longer
            bool timeout = EditorApplication.timeSinceStartup - startedAt > CampaignAutopilot.TimeLimit;
            if (!CampaignAutopilot.Done && !timeout) return;
            EditorApplication.update -= Watch;
            CampaignAutopilot.Requested = false;
            Debug.Log(timeout ? "[CampaignPlaytest] TIMEOUT" : "[CampaignPlaytest] finished\n" + CampaignAutopilot.Report);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            if (quitWhenDone) EditorApplication.Exit(!timeout && CampaignAutopilot.Report.Contains("STATUS OK") ? 0 : 1);
        }
    }
}
