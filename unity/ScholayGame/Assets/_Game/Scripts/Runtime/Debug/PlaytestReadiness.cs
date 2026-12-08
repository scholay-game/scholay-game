#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    internal static class PlaytestReadiness
    {
        internal static IEnumerator Room(string room, LevelDirector previous = null)
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < deadline)
            {
                var level = Object.FindFirstObjectByType<LevelDirector>();
                if (SceneManager.GetActiveScene().name == LanMenu.GameScene && level && level != previous &&
                    level.CurrentRoom == room && level.Player && level.Story && !LoadingScreen.Showing)
                {
                    if (level.Story.Showing) level.Story.Skip();
                    else if (level.Player.keyboardEnabled) yield break;
                }
                yield return null;
            }
            string message = $"Timed out waiting for controllable room {room} in {SceneManager.GetActiveScene().name}";
            Debug.LogError(message);
            Application.Quit(1);
            throw new System.TimeoutException(message);
        }
    }
}
#endif
