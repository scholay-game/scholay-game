// Walks the single-player save pages of the lobby (SoloSaveProbe), then quits. Needs an empty -scholayDataPath.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.SoloSavePlaytest.Run -scholayDataPath <empty dir>
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class SoloSavePlaytest
    {
        static double startedAt;

        public static void Run()
        {
            EditorSceneManager.OpenScene(LanMenu.LobbyPath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            PlayModeWindow.SetCustomRenderingResolution(1280, 720, "1280x720");   // as players see it: a batch run opens at 640×480, where the board's close-up leaves 热烈's face off the screen
            SoloSaveProbe.Requested = true;
            SoloSaveProbe.Done = false;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > 900;
            if (!SoloSaveProbe.Done && !timeout) return;
            EditorApplication.update -= Watch;
            SoloSaveProbe.Requested = false;
            Debug.Log(timeout ? "[SoloSavePlaytest] TIMEOUT" : "[SoloSavePlaytest] finished");
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            EditorApplication.Exit(!timeout && SoloSaveProbe.Report.Contains("STATUS OK") ? 0 : 1);
        }
    }
}
