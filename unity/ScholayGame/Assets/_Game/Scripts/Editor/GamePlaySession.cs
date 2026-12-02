using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame.EditorTools
{
    [InitializeOnLoad]
    static class GamePlaySession
    {
        static bool reloadLocked;

        static GamePlaySession()
        {
            if (!Application.isBatchMode) EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                var scene = SceneManager.GetActiveScene().path;
                if (reloadLocked || (scene != LanMenu.LobbyPath && scene != LevelBuilder.LevelScene)) return;
                // Gameplay objects bind to each other on scene startup. Keep this session intact
                // while scripts compile, then load the new assemblies as soon as play stops.
                EditorApplication.LockReloadAssemblies();
                reloadLocked = true;
            }
            else if (change == PlayModeStateChange.ExitingPlayMode && reloadLocked)
            {
                reloadLocked = false;
                EditorApplication.UnlockReloadAssemblies();
            }
        }
    }
}
