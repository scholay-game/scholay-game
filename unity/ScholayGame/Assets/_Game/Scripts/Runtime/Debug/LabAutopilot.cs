using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ScholayGame
{
    /// Automated playtest for the weapon lab: fires, empties the magazine, reloads, turns around,
    /// captures screenshots to <repo>/outputs/unity-lab/ and writes a report. Only runs when Requested.
    public class LabAutopilot : MonoBehaviour
    {
        public static bool Requested;
        public static bool Done;
        public static string Report = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested) return;
            Done = false;
            new GameObject("LabAutopilot").AddComponent<LabAutopilot>();
        }

        string outDir;
        readonly StringBuilder log = new StringBuilder();

        IEnumerator Start()
        {
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../outputs/unity-lab"));
            Directory.CreateDirectory(outDir);
            yield return new WaitForSecondsRealtime(0.6f);
            var player = FindFirstObjectByType<LabShooterController>();
            var dummyGo = GameObject.Find("Dummy");
            var backGo = GameObject.Find("DummyBack");
            var dummy = dummyGo ? dummyGo.GetComponent<Hittable>() : null;
            var back = backGo ? backGo.GetComponent<Hittable>() : null;
            if (!player || !dummy || !back) { Finish("FAIL: player or dummies missing"); yield break; }
            Capture("00_ready");

            // one shot: fire frame, hit-stop frame, aftermath
            int h0 = dummy.hits;
            Check(player.TryFire(), "first shot fired");
            yield return null;
            Capture("01_fire");
            float t = 0;
            while (dummy.hits == h0 && t < 1.5f) { t += Time.unscaledDeltaTime; yield return null; }
            Check(dummy.hits == h0 + 1, "bullet hit the dummy");
            Check(Time.timeScale == 0f, "hit-stop froze time");
            Capture("02_hitstop");
            yield return new WaitForSecondsRealtime(0.2f);
            Check(Time.timeScale == 1f, "time resumed after hit-stop");
            Capture("03_after_hit");

            // empty the magazine
            for (int i = 0; i < 20 && player.Ammo > 0; i++)
            {
                while (!player.TryFire()) yield return null;
                yield return new WaitForSecondsRealtime(0.03f);
            }
            yield return new WaitForSecondsRealtime(0.8f);
            Check(player.Ammo == 0, "magazine empty after " + player.ShotsFired + " shots");
            Check(dummy.hits == player.ShotsFired, $"every shot hit ({dummy.hits}/{player.ShotsFired}), damage {dummy.totalDamage}");
            Check(back.hits == 0, "dummy on another depth line was never hit");
            Capture("04_empty");

            // firing on empty starts the reload
            player.TryFire();
            Check(player.Reloading, "empty fire starts reload");
            yield return new WaitForSecondsRealtime(0.4f);
            Capture("05_reloading");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(player.Ammo == player.feel.ammo && !player.Reloading, "reloaded to " + player.Ammo);

            // walk up to the back dummy's depth line and shoot it
            player.autoMove = new Vector2(0, 1);
            t = 0;
            while (player.Body.depth < back.Depth - 0.05f && t < 3f) { t += Time.unscaledDeltaTime; yield return null; }
            player.autoMove = Vector2.zero;
            Check(Mathf.Abs(player.Body.depth - back.Depth) <= player.feel.depthTolerance, $"walked to depth {player.Body.depth:0.00}");
            int backBefore = back.hits, frontBefore = dummy.hits;
            while (!player.TryFire()) yield return null;
            yield return new WaitForSecondsRealtime(0.6f);
            Check(back.hits == backBefore + 1 && dummy.hits == frontBefore, "shot on the back line hits only the back dummy");
            Capture("07_back_line");

            // turn around and shoot away from the dummies
            player.autoMove = new Vector2(-1, 0);
            yield return new WaitForSecondsRealtime(0.35f);
            player.autoMove = Vector2.zero;
            Check(player.transform.localScale.x < 0, "faces left after moving left");
            int hitsBefore = dummy.hits + back.hits;
            while (!player.TryFire()) yield return null;
            yield return null;
            Capture("06_face_left_fire");
            yield return new WaitForSecondsRealtime(0.6f);
            Check(dummy.hits + back.hits == hitsBefore, "shot to the left does not hit the dummies on the right");
            Finish("OK");
        }

        void Check(bool ok, string what) => log.AppendLine((ok ? "PASS " : "FAIL ") + what);

        void Finish(string status)
        {
            log.AppendLine("STATUS " + status);
            Report = log.ToString();
            File.WriteAllText(Path.Combine(outDir, "report.txt"), Report);
            Debug.Log("[Autopilot]\n" + Report);
            Done = true;
        }

        void Capture(string name)
        {
            var cam = Camera.main;
            var rt = new RenderTexture(ProjectSize.W, ProjectSize.H, 24, RenderTextureFormat.ARGB32);
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev; }
            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            rt.Release();
        }

        static class ProjectSize { public const int W = 1920, H = 1080; }
    }
}
