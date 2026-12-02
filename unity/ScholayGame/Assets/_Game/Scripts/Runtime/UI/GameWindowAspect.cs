#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX)
using UnityEngine;

namespace ScholayGame
{
    internal sealed class GameWindowAspect : MonoBehaviour
    {
        internal const int AspectWidth = 16;
        internal const int AspectHeight = 9;
        double nextCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.isBatchMode || DevPanelLaunch.IsTool) return;
            var owner = new GameObject("Game window");
            DontDestroyOnLoad(owner);
            owner.AddComponent<GameWindowAspect>();
        }

        void LateUpdate()
        {
            // Fullscreen transitions can replace the native window. Let the OS constrain
            // interactive resizing and periodically reattach if Unity recreates its window.
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextCheck) return;
            nextCheck = now + 0.5;
#if UNITY_STANDALONE_WIN
            WindowsWindowAspect.Ensure();
#else
            MacWindowAspect.Ensure();
#endif
        }

#if UNITY_STANDALONE_WIN
        void OnApplicationQuit() => WindowsWindowAspect.Release();
        void OnDestroy() => WindowsWindowAspect.Release();
#endif
    }
}
#endif
