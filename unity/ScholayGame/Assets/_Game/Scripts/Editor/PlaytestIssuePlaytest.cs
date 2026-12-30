// The fixes from the lead's play on a real machine (12-27, issues 431-444), played and filmed (PlaytestIssueCheck), then quits. Needs an
// empty -scholayDataPath and -campaign-progression; SCHOLAY_FILM=<directory> films it; -issue-hero <rhino|gorilla|zebra|giraffe>.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.PlaytestIssuePlaytest.Run -campaign-progression -scholayDataPath <empty dir>
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class PlaytestIssuePlaytest
    {
        static double startedAt;

        public static void Run()
        {
            EditorSceneManager.OpenScene(LanMenu.LobbyPath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            PlayModeWindow.SetCustomRenderingResolution(1280, 720, "1280x720");
            PlaytestIssueCheck.Requested = true;
            PlaytestIssueCheck.Done = false;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > 400;
            if (!PlaytestIssueCheck.Done && !timeout) return;
            EditorApplication.update -= Watch;
            PlaytestIssueCheck.Requested = false;
            Debug.Log(timeout ? "[Issues] TIMEOUT" : "[Issues] finished");
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            EditorApplication.Exit(!timeout && PlaytestIssueCheck.Report.Contains("STATUS OK") ? 0 : 1);
        }
    }
}
