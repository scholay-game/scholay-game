using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScholayGame
{
    /// Build smoke test, only active when the player is started with `-smoke-shot <png path>`:
    /// waits for the level to settle, fires a few shots, saves a screenshot and quits.
    /// `-smoke-dev` additionally opens the developer panel and hit boxes (development builds only).
    /// Example: ScholayGame.app/Contents/MacOS/ScholayGame -screen-fullscreen 0 -smoke-shot /tmp/shot.png -smoke-dev
    public class SmokeShot : MonoBehaviour
    {
        string path;
        bool dev;
        bool releaseSmoke;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-smoke-shot");
            bool release = Array.IndexOf(args, "-release-smoke") >= 0;
            if (!release && (i < 0 || i + 1 >= args.Length)) return;
            int data = Array.IndexOf(args, "-scholayDataPath");
            if (release && (data < 0 || data + 1 >= args.Length || !Path.IsPathRooted(args[data + 1])))
            {
                Debug.LogError("[ReleaseSmoke] A disposable -scholayDataPath is required.");
                Application.Quit(1);
                return;
            }
            Application.runInBackground = true;   // the test window may not get focus; the game pauses without focus otherwise
            var s = new GameObject("SmokeShot").AddComponent<SmokeShot>();
            s.releaseSmoke = release;
            if (!release) s.path = args[i + 1];
            s.dev = Array.IndexOf(args, "-smoke-dev") >= 0;
            DontDestroyOnLoad(s.gameObject);
        }

        IEnumerator Start()
        {
            if (releaseSmoke)
            {
                yield return RunReleaseSmoke();
                yield break;
            }
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == LanMenu.LobbyScene)
            {
                LanMenu.StartSolo(0);
                yield return null;
            }
            Debug.Log($"[SmokeShot] started, dev mode available: {Dev.Available}");
            yield return new WaitForSecondsRealtime(2.5f);
            var level = FindFirstObjectByType<LevelDirector>();
            var p = level ? level.Player : null;
            Debug.Log($"[SmokeShot] level {(level ? "ok" : "MISSING")}, player {(p ? p.Def.displayName : "MISSING")}, enemies {(level ? level.EnemiesAlive : -1)}");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (dev)
            {   // the panel lives in its own window now: check its server answers from inside the built game
                Dev.ShowHitboxes = true;
                string url = DevServer.Url, got = null;
                var t = System.Threading.Tasks.Task.Run(() => { using (var wc = new System.Net.WebClient { Encoding = System.Text.Encoding.UTF8 }) got = wc.DownloadString(url + "api/state"); });
                float until = Time.realtimeSinceStartup + 4f;
                while (!t.IsCompleted && Time.realtimeSinceStartup < until) yield return null;
                Debug.Log($"[SmokeShot] dev panel server {url}: {(got != null && got.Contains("\"player\"") ? "ok" : "NO ANSWER")} ({got?.Length ?? 0} bytes)");
            }
#endif
            if (p)
            {   // a couple of shots so the screenshot shows the weapon out
                p.keyboardEnabled = false;
                p.autoFirePress = true;
                yield return new WaitForSeconds(Mathf.Max(.12f, p.FireInterval));
                p.autoFirePress = true;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-smoke-blur") >= 0)
            {   // show the hit blur at full strength in the screenshot
                GameFeel.BlurSeconds = 5f;
                GameFeel.Blur(0.3f);
            }
            yield return new WaitForSecondsRealtime(0.15f);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(1.5f);
            Debug.Log($"[SmokeShot] screenshot {(File.Exists(path) ? "saved" : "MISSING")}: {path}");
            Application.Quit(0);
        }

        IEnumerator RunReleaseSmoke()
        {
            if (SceneManager.GetActiveScene().name != LanMenu.LobbyScene || !FindFirstObjectByType<LanMenu>())
            {
                Debug.LogError("[ReleaseSmoke] The release did not start in the lobby.");
                Application.Quit(1);
                yield break;
            }

            // Practice follows the menu's normal scene transition without persisting solo route preferences.
            LanMenu.StartCampTrial(0);
            float deadline = Time.realtimeSinceStartup + 60f;
            while (SceneManager.GetActiveScene().name != LanMenu.GameScene && Time.realtimeSinceStartup < deadline)
                yield return null;

            yield return null; // allow the loaded level to complete its first Start and Update
            var level = FindFirstObjectByType<LevelDirector>();
            if (SceneManager.GetActiveScene().name != LanMenu.GameScene || !level || !level.Story ||
                !level.Player || level.Player.Def == null || !level.Player.IsAlive)
            {
                Debug.LogError("[ReleaseSmoke] The gameplay scene or its player did not initialize.");
                Application.Quit(1);
                yield break;
            }
            Debug.Log("[ReleaseSmoke] PASS lobby, gameplay scene and player");
            Application.Quit(0);
        }
    }
}
