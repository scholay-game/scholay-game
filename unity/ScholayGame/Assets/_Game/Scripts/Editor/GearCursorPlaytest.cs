// The pad's cursor on the gear page (GearCursorCheck), then quits. Needs an empty -scholayDataPath and -campaign-progression.
// CLI (no -quit!): Unity -batchmode -projectPath unity/ScholayGame -executeMethod ScholayGame.EditorTools.GearCursorPlaytest.Run -campaign-progression -scholayDataPath <empty dir>
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScholayGame.EditorTools
{
    public static class GearCursorPlaytest
    {
        static double startedAt;

        public static void Run()
        {
            EditorSceneManager.OpenScene(LanMenu.LobbyPath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            PlayModeWindow.SetCustomRenderingResolution(1280, 720, "1280x720");
            GearCursorCheck.Requested = true;
            GearCursorCheck.Done = false;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Watch;
            EditorApplication.update += Watch;
            EditorApplication.EnterPlaymode();
        }

        static void Watch()
        {
            bool timeout = EditorApplication.timeSinceStartup - startedAt > 240;
            if (!GearCursorCheck.Done && !timeout) return;
            EditorApplication.update -= Watch;
            GearCursorCheck.Requested = false;
            Debug.Log(timeout ? "[GearCursorPlaytest] TIMEOUT" : "[GearCursorPlaytest] finished");
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            EditorApplication.Exit(!timeout && GearCursorCheck.Report.Contains("STATUS OK") ? 0 : 1);
        }
    }
}
