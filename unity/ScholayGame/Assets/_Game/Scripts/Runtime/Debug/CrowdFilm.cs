#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    /// 怪物群对比录屏 (do film k=<dir>|<x>,<x>…): a fixed 20 frames a second of the game view into a folder of jpgs (960×540),
    /// while a test keyboard walks the hero right to each x in turn and stands there WaitSeconds; ffmpeg makes the clip. The hero is put out of harm's
    /// way (Dev.God) and does not hit back, so the crowd stays to be watched.
    internal sealed class CrowdFilm : MonoBehaviour
    {
        internal static bool Busy { get; private set; }

        const float WaitSeconds = 6f;
        float[] stops = { 12f };

        internal static void Start(string arg, float seconds)
        {
            if (Busy || string.IsNullOrEmpty(arg)) return;
            var parts = arg.Split('|');
            var go = new GameObject("crowd film");
            var film = go.AddComponent<CrowdFilm>();
            DontDestroyOnLoad(go);   // a film can go on through a room change
            if (parts.Length > 1) film.stops = System.Array.ConvertAll(parts[1].Split(','), s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
            film.StartCoroutine(film.Film(parts[0], seconds));
        }

        IEnumerator Film(string dir, float seconds)
        {
            Busy = true;
            var level = FindFirstObjectByType<LevelDirector>();
            int leg = 0; float standUntil = -1f;
            System.IO.Directory.CreateDirectory(dir);
            int frames = Mathf.RoundToInt(seconds * 20f);
            Time.captureFramerate = 20;
            Dev.SetGod(true);
            var rt = new RenderTexture(960, 540, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);   // the screenshot is encoded already
            var small = new Texture2D(960, 540, TextureFormat.RGB24, false);
            using (var devices = new TestDevices("crowd film"))
            {
                try
                {
                    for (int i = 0; i < frames; i++)
                    {
                        bool walk = false;
                        var hero = level ? level.Player : null;
                        if (hero && leg < stops.Length)
                        {
                            if (standUntil < 0f && hero.X < stops[leg]) walk = true;
                            else if (standUntil < 0f) standUntil = i / 20f + WaitSeconds;
                            else if (i / 20f >= standUntil) { leg++; standUntil = -1f; }
                        }
                        InputSystem.QueueStateEvent(devices.kb, walk ? new KeyboardState(UnityEngine.InputSystem.Key.D) : new KeyboardState());
                        yield return new WaitForEndOfFrame();
                        var full = ScreenCapture.CaptureScreenshotAsTexture();
                        Graphics.Blit(full, rt);
                        var was = RenderTexture.active; RenderTexture.active = rt;
                        small.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); small.Apply();
                        RenderTexture.active = was;
                        Destroy(full);
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"f{i:0000}.jpg"), small.EncodeToJPG(85));
                    }
                }
                finally
                {
                    InputSystem.QueueStateEvent(devices.kb, new KeyboardState());
                    Time.captureFramerate = 0;
                    Destroy(small); rt.Release();
                    Busy = false;
                    Debug.Log($"[CrowdFilm] {frames} frames in {dir}");
                }
            }
            Destroy(gameObject);
        }
    }
}
#endif
