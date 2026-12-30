#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using UnityEngine;

namespace ScholayGame
{
    /// Each choice of 设置 · 画面 on and off (do graphicsshots k=<directory>, in the solo maze after shadowstage v=0): one
    /// stopped moment drawn every way, the same bursts thrown whole and halved, and how far the camera goes when it shakes.
    internal sealed class GraphicsShots : MonoBehaviour
    {
        static GraphicsShots running;

        internal static bool Start(LevelDirector level, string dir)
        {
            if (running || !level || !level.Player || string.IsNullOrEmpty(dir)) return false;
            Directory.CreateDirectory(dir);
            running = new GameObject("graphics shots").AddComponent<GraphicsShots>();
            running.StartCoroutine(running.Run(level.Player, dir));
            return true;
        }

        static IEnumerator Shot(string dir, string name)
        {
            for (int i = 0; i < 4; i++) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            for (int i = 0; i < 3; i++) yield return null;
        }

        /// The same handful of hits round the hero, .12 s old when the game stops.
        static IEnumerator Bursts(PlayerController hero)
        {
            Time.timeScale = 1f;
            yield return new WaitForSeconds(1.5f);   // the last ones are gone
            Random.InitState(1224);
            var at = hero.Center;
            FxBurst.Play("hit-heavy", at + new Vector3(1.8f, .3f), 1500);
            FxBurst.Play("crit", at + new Vector3(3.6f, .6f), 1500, light: 1.4f);
            Fx.Impact(at + new Vector3(-1.8f, .3f), Vector2.right, true, 1500, element: Element.Fire);
            Fx.Impact(at + new Vector3(-3.6f, .6f), Vector2.right, true, 1500, element: Element.Shock);
            Fx.Smoke(at + new Vector3(0f, 1.2f), 1f, 1500);
            yield return new WaitForSeconds(.12f);
            Time.timeScale = .0005f;   // as good as stopped: a machine redraws its shadow only while time runs
        }

        IEnumerator Run(PlayerController hero, string dir)
        {
            float speed = Time.timeScale;
            Enemy.AiPaused = true;
            GraphicsSettings.SetPreset(GraphicsSettings.Quality.High);
            yield return Bursts(hero);
            yield return Shot(dir, "影子-动作剪影");
            GraphicsSettings.SetShaped(false); yield return Shot(dir, "影子-椭圆"); GraphicsSettings.SetShaped(true);
            yield return Shot(dir, "光晕-开");
            GraphicsSettings.SetGlow(false); yield return Shot(dir, "光晕-关"); GraphicsSettings.SetGlow(true);
            foreach (var (value, name) in new[] { (0f, "最暗"), (.5f, "中间"), (1f, "最亮") }) { GraphicsSettings.SetBrightness(value); yield return Shot(dir, "亮度-" + name); }
            GraphicsSettings.SetBrightness(.5f);
            foreach (bool few in new[] { false, true })
            {
                GraphicsSettings.SetFewer(few);
                yield return Bursts(hero);
                int n = 0;
                foreach (var s in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)) n += s.particleCount;
                Debug.Log($"[GraphicsShots] fewer {few}: {n} particles in bursts, {FindObjectsByType<FxParticle>(FindObjectsSortMode.None).Length} loose ones");
                yield return Shot(dir, few ? "粒子-减半" : "粒子-全部");
            }
            foreach (var q in new[] { GraphicsSettings.Quality.High, GraphicsSettings.Quality.Medium, GraphicsSettings.Quality.Low })
            {
                GraphicsSettings.SetPreset(q);
                yield return Bursts(hero);
                yield return Shot(dir, "画质-" + (q == GraphicsSettings.Quality.High ? "高" : q == GraphicsSettings.Quality.Medium ? "中" : "低"));
            }
            GraphicsSettings.SetPreset(GraphicsSettings.Quality.High);
            Time.timeScale = 1f;
            for (int step = 0; step < 3; step++)
            {
                GraphicsSettings.SetShake(step);
                yield return new WaitForSecondsRealtime(.6f);
                GameFeel.Shake(.2f, .5f);
                var cam = Camera.main.transform;
                var home = cam.localPosition;
                float most = 0f;
                for (float t = 0f; t < .5f; t += Time.unscaledDeltaTime) { yield return new WaitForEndOfFrame(); most = Mathf.Max(most, ((Vector2)(cam.localPosition - home)).magnitude); }
                Debug.Log($"[GraphicsShots] shake step {step}: the camera went {most * 100f:0} px at 1080p");
            }
            GraphicsSettings.SetShake(0);
            Enemy.AiPaused = false;
            Time.timeScale = speed;
            Debug.Log("[GraphicsShots] done " + dir);
            Destroy(gameObject);
        }
    }
}
#endif
