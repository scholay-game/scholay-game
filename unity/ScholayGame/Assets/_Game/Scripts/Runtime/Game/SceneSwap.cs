using System;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// Loads the scene again for the next room. In the editor the call waits for the very end of the frame: a load asked for in
    /// Update starts Unity's loading thread at once, and a SpriteRenderer destroyed in that same frame (Destroy runs later in the
    /// frame) can then lock against it for good. The main thread hangs without a word: SpriteRenderer::MainThreadCleanup →
    /// AssetChangedNotifier → PersistentManager against LoadSceneOperation. 12-23: with sprites destroyed in the frame of the
    /// load the first load hung; from the end of the frame 150 of 150 went through. AssetChangedNotifier is the editor's own,
    /// so a built player loads at once, as before.
    internal static class SceneSwap
    {
        internal static void Again()
        {
#if UNITY_EDITOR
            pending = Load;
#else
            Load();
#endif
        }

        static void Load() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

#if UNITY_EDITOR
        static Action pending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            pending = null;
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.PostLateUpdate)) continue;
                var steps = new System.Collections.Generic.List<PlayerLoopSystem>(loop.subSystemList[i].subSystemList);
                steps.RemoveAll(x => x.type == typeof(SceneSwap));   // play mode without a domain reload
                steps.Add(new PlayerLoopSystem { type = typeof(SceneSwap), updateDelegate = Run });
                loop.subSystemList[i].subSystemList = steps.ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        static void Run()
        {
            var load = pending;
            pending = null;
            if (Application.isPlaying) load?.Invoke();
        }
#endif
    }
}
