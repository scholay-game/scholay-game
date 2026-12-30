#if (UNITY_ANDROID || UNITY_IOS) && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// Phone test builds only: once a second, how fast the game runs and how much memory it holds, to
    /// persistentDataPath/mobile-probe.csv and to the device log ("[MobileProbe]").
    sealed class MobileProbe : MonoBehaviour
    {
        const float Every = 1f;
        ProfilerRecorder system, total, graphics, textures;
        StreamWriter file;
        float since, worst;
        int frames;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            // a phone player runs at 30 unless told otherwise
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            var go = new GameObject("MobileProbe");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<MobileProbe>();
            if (System.Array.IndexOf(LaunchArgs.Get(), "-probe-tour") >= 0 ||
                !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PROBE_TOUR")) ||
                File.Exists(Path.Combine(Application.persistentDataPath, "probe-tour"))) probe.StartCoroutine(probe.Tour());
        }

        /// Launch argument -probe-tour (iPhone: PROBE_TOUR=1, or a file probe-tour beside the csv): lobby, then fights and bosses of chapters 1, 4 and 6 by developer commands, a picture
        /// (probe-<step>.png beside the csv) and a mark in the log at each step, so both phones run the same thing.
        IEnumerator Tour()
        {
            yield return new WaitForSecondsRealtime(12f);
            yield return Mark("lobby");
            bool god = false;
            foreach (int chapter in new[] { 1, 4, 6 })
            {
                Do("campaign", "v", chapter.ToString(), "hero", "0");
                yield return new WaitForSecondsRealtime(25f);
                if (!god) { Do("god"); god = true; }
                yield return Mark("c" + chapter + "-room");
                Do("spawn3"); Do("spawn3");
                yield return new WaitForSecondsRealtime(20f);
                yield return Mark("c" + chapter + "-mobs");
                Do("killall"); Do("boss");
                yield return new WaitForSecondsRealtime(25f);
                yield return Mark("c" + chapter + "-boss");
            }
            Debug.Log("[MobileProbe] TOUR DONE");
        }

        static void Do(string action, params string[] pairs)
        {
            var q = new Dictionary<string, string> { ["a"] = action };
            for (int i = 0; i + 1 < pairs.Length; i += 2) q[pairs[i]] = pairs[i + 1];
            string answer;
            try { answer = DevApi.Handle("/api/do", q); } catch (System.Exception e) { answer = e.Message; }
            Debug.Log("[MobileProbe] do " + action + ": " + answer);
        }

        IEnumerator Mark(string step)
        {
            Debug.Log("[MobileProbe] STEP " + step);
            file?.WriteLine("# " + step);
            // on a phone the name is taken from persistentDataPath
            ScreenCapture.CaptureScreenshot("probe-" + step + ".png");
            yield return new WaitForSecondsRealtime(3f);
        }

        void OnEnable()
        {
            ProfilerRecorder Memory(string counter) => ProfilerRecorder.StartNew(ProfilerCategory.Memory, counter);
            system = Memory("System Used Memory"); total = Memory("Total Used Memory");
            graphics = Memory("Gfx Used Memory"); textures = Memory("Texture Memory");
            file = new StreamWriter(Path.Combine(Application.persistentDataPath, "mobile-probe.csv"), false) { AutoFlush = true };
            file.WriteLine("t,scene,fps,worst_ms,system_mb,total_mb,gfx_mb,texture_mb,battery");
            Debug.Log($"[MobileProbe] {SystemInfo.deviceModel}, {SystemInfo.operatingSystem}, RAM {SystemInfo.systemMemorySize} MB, " +
                      $"{SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}, screen {Screen.width}x{Screen.height}, " +
                      $"max texture {SystemInfo.maxTextureSize}");
            Application.lowMemory += Low;
        }

        void OnDisable()
        {
            Application.lowMemory -= Low;
            system.Dispose(); total.Dispose(); graphics.Dispose(); textures.Dispose();
            file?.Dispose(); file = null;
        }

        static void Low() => Debug.LogWarning("[MobileProbe] LOW MEMORY warning from the system");

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            since += dt; frames++; worst = Mathf.Max(worst, dt);
            if (since < Every) return;
            string line = string.Format(CultureInfo.InvariantCulture, "{0:0},{1},{2:0.0},{3:0.0},{4:0},{5:0},{6:0},{7:0},{8:0.00}",
                Time.realtimeSinceStartup, SceneManager.GetActiveScene().name, frames / since, worst * 1000f,
                Mb(system), Mb(total), Mb(graphics), Mb(textures), SystemInfo.batteryLevel);
            file?.WriteLine(line);
            Debug.Log("[MobileProbe] " + line);
            since = worst = 0f; frames = 0;
        }

        static float Mb(ProfilerRecorder r) => r.Valid ? r.LastValue / (1024f * 1024f) : -1f;
    }
}
#endif
