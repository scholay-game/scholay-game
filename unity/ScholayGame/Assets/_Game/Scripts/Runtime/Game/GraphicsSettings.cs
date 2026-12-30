using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScholayGame
{
    /// 画面 (主创 12-24): the ten choices of the settings page's picture tab, kept on this machine and applied at once. In
    /// co-op each player has their own. Only a player's own copy reads and writes them (Kept): development and test runs
    /// start from the defaults, open their own windows and leave no record, so a release and a development build no longer
    /// share the size of a window.
    internal static class GraphicsSettings
    {
        internal enum Quality { Low, Medium, High, Custom }

        const string Key = "graphics.";
        /// Heights offered besides the display's own (0).
        static readonly int[] Heights = { 1080, 900, 720 };
        /// A phone keeps to a number of its own: told nothing it runs at 30 (主创 12-28 「改成 60 帧」), and 30 is there to save the battery.
        static bool Phone => Application.isMobilePlatform;
        static readonly int[] Caps = Application.isMobilePlatform ? new[] { 60, 30 } : new[] { 60, 120, 0 };   // 0: none
        static readonly float[] Shakes = { 1f, .4f, 0f };

        static bool full = true, sync = true, glow = true, fewer, shaped = true;
        static int height, cap = 60, shake;
        static float brightness = .5f;

        // ---------------------------------------------------------------- the choices

        /// In a player the window's real state: Alt+Enter and the Mac's green button change it too.
        internal static bool Fullscreen => Windows ? Screen.fullScreen : full;
        internal static int Height => height;
        internal static bool VSync => sync && !Phone;
        internal static int FrameCap => cap;
        internal static bool Glow => glow;
        internal static bool FewerParticles => fewer;
        internal static bool ShapedShadows => shaped;
        internal static int ShakeStep => shake;
        /// 0 to 1, .5 as the game is drawn.
        internal static float Brightness => brightness;
        /// What the camera's shake is multiplied by.
        internal static float ShakeScale => Shakes[shake];

        /// Every step keeps the silhouettes (主创 12-27 「留动作剪影」); the ellipse is only the row 影子 now.
        internal static Quality Preset => !shaped ? Quality.Custom
            : glow && !fewer ? Quality.High
            : glow ? Quality.Medium
            : fewer ? Quality.Low : Quality.Custom;

        internal static void SetPreset(Quality q)
        {
            if (q == Quality.Custom) return;
            shaped = true; glow = q != Quality.Low; fewer = q != Quality.High;
            Look(); Save();
        }
        internal static void SetGlow(bool on) { glow = on; Look(); Save(); }
        internal static void SetFewer(bool on) { fewer = on; Look(); Save(); }
        internal static void SetShaped(bool on) { shaped = on; Look(); Save(); }
        internal static void SetShake(int step) { shake = Mathf.Clamp(step, 0, Shakes.Length - 1); Save(); }
        internal static void SetVSync(bool on) { sync = on; Pace(); Save(); }
        internal static void SetCap(int frames) { cap = frames; Pace(); Save(); }
        internal static void SetBrightness(float value) { brightness = Mathf.Clamp01(value); BrightnessVeil.Show(brightness); Save(); }
        internal static int NextCap() => Caps[(Array.IndexOf(Caps, cap) + 1) % Caps.Length];
        internal static int NextShake() => (shake + 1) % Shakes.Length;

        /// How many of n loose particles are drawn: all, or every other one.
        internal static int Some(int n) => fewer ? (n + 1) / 2 : n;

        // ---------------------------------------------------------------- applying

        static void Look()
        {
            FloorShadow.Kind = shaped ? 2 : 1;
            SceneAmbience.ShowGlow(glow);
        }

        static void Pace()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync || cap == 0 ? -1 : cap;
        }

        /// A build with a window of its own (not the editor, not a batch run).
        static bool Windows => !Application.isEditor && !Application.isBatchMode;

        /// This run is a player's own. A development build becomes one with -graphics-settings, under keys of its own.
        internal static bool Kept { get; private set; }
        static string prefix = Key;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Start()
        {
            // the editor may keep the last run's
            full = sync = glow = shaped = true; fewer = false; height = 0; cap = 60; shake = 0; brightness = .5f; trying = false;
            Look();
            var args = Environment.GetCommandLineArgs();
            bool asked = Array.IndexOf(args, "-graphics-settings") >= 0;
            Kept = Windows && !DevPanelLaunch.IsTool && Array.IndexOf(args, "-release-smoke") < 0 && (asked || !Debug.isDebugBuild);
            prefix = Debug.isDebugBuild ? "dev." + Key : Key;
            if (!Kept) return;
            full = Get("fullscreen", 1) == 1; sync = Get("vsync", 1) == 1; glow = Get("glow", 1) == 1;
            fewer = Get("fewer", 0) == 1; shaped = Get("silhouette", 1) == 1;   // a new name: 中 and 低 used to write the ellipse under "shaped"
            height = Get("height", 0); if (Array.IndexOf(Heights, height) < 0) height = 0;
            cap = Get("cap", 60); if (Array.IndexOf(Caps, cap) < 0) cap = 60;
            shake = Mathf.Clamp(Get("shake", 0), 0, Shakes.Length - 1);
            brightness = Mathf.Clamp01(PlayerPrefs.GetFloat(prefix + "brightness", .5f));
            Look(); Pace(); BrightnessVeil.Show(brightness);
            // a size given on the command line stands
            if (!Array.Exists(args, a => a.StartsWith("-screen-", StringComparison.Ordinal)))
            {
                int w = Get("window.w", 0), h = Get("window.h", 0);
                if (!full && w > 0 && h > 0) Size(w, h, false); else Window();
            }
            Application.quitting += Remember;
        }

        static int Get(string name, int otherwise) => PlayerPrefs.GetInt(prefix + name, otherwise);

        static void Save()
        {
            if (!Kept || trying) return;
            void Set(string name, int value) => PlayerPrefs.SetInt(prefix + name, value);
            Set("fullscreen", full ? 1 : 0); Set("vsync", sync ? 1 : 0); Set("glow", glow ? 1 : 0);
            Set("fewer", fewer ? 1 : 0); Set("silhouette", shaped ? 1 : 0);
            Set("height", height); Set("cap", cap); Set("shake", shake);
            PlayerPrefs.SetFloat(prefix + "brightness", brightness);
            PlayerPrefs.Save();
        }

        /// On the way out: how the window was left (dragged to a size, or switched outside the page).
        static void Remember()
        {
            if (trying) return;   // never confirmed: the last confirmed one stays on record
            full = Screen.fullScreen;
            PlayerPrefs.SetInt(prefix + "window.w", full ? 0 : Screen.width);
            PlayerPrefs.SetInt(prefix + "window.h", full ? 0 : Screen.height);
            Save();
        }

        // ---------------------------------------------------------------- the window

        /// The heights this display has room for: its own first.
        internal static List<int> HeightsHere()
        {
            var list = new List<int> { 0 };
            foreach (int h in Heights) if (h < Display.main.systemHeight || !Windows) list.Add(h);
            return list;
        }

        internal static int NextHeight()
        {
            var here = HeightsHere();
            return here[(here.IndexOf(height) + 1) % here.Count];
        }

        static void Window()
        {
            int sw = Mathf.Max(1, Display.main.systemWidth), sh = Mathf.Max(1, Display.main.systemHeight);
            if (full)
            {   // the display's own shape at every height, so nothing is stretched
                int h = height == 0 ? sh : Mathf.Min(height, sh);
                Size(Mathf.RoundToInt((float)sw * h / sh), h, true);
            }
            else
            {   // a 16:9 window (GameWindowAspect) that leaves room for the title bar and the taskbar
                float most = Mathf.Min(sh * .88f, sw * .96f * 9f / 16f);
                int h = Mathf.RoundToInt(height == 0 ? most : Mathf.Min(height, most));
                Size(Mathf.RoundToInt(h * 16f / 9f), h, false);
            }
        }

        static void Size(int w, int h, bool whole)
        {
            if (!Windows) return;
            if (Screen.width == w && Screen.height == h && Screen.fullScreen == whole) return;
            Screen.SetResolution(w, h, whole ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        // ---------------------------------------------------------------- trying a window for ten seconds

        internal const float TrialSeconds = 10f;
        static bool trying, wasFull;
        static int wasHeight, wasW, wasH;
        static float trialEnds;
        internal static bool Trying => trying;
        internal static int TrialLeft => Mathf.Max(0, Mathf.CeilToInt(trialEnds - Time.realtimeSinceStartup));

        internal static void Try(bool whole, int h)
        {
            wasFull = Fullscreen; wasHeight = height; wasW = Screen.width; wasH = Screen.height;
            trying = true; trialEnds = Time.realtimeSinceStartup + TrialSeconds;
            full = whole; height = h;
            Window();
        }

        /// Keeps the tried window, or goes back to the one before it.
        internal static void Settle(bool keep)
        {
            if (!trying) return;
            trying = false;
            if (keep) { Save(); return; }
            full = wasFull; height = wasHeight;
            if (full) Window(); else Size(wasW, wasH, false);   // the size it had been dragged to
        }
    }

    /// 亮度: one rectangle over the finished picture, the pages and prompts included, that multiplies it. Gone at the middle.
    internal sealed class BrightnessVeil : MonoBehaviour
    {
        /// The light at the slider's ends, in stops either way.
        const float Stops = .8f;
        static BrightnessVeil veil;
        Material material;

        internal static float Gain(float value) => Mathf.Pow(2f, (value - .5f) * 2f * Stops);

        internal static void Show(float value)
        {
            bool on = Mathf.Abs(value - .5f) > .004f;
            if (!on) { if (veil) veil.enabled = false; return; }
            if (!veil)
            {
                var shader = Resources.Load<Shader>("BrightnessVeil");
                if (!shader) return;
                var go = new GameObject("Brightness");
                DontDestroyOnLoad(go);
                veil = go.AddComponent<BrightnessVeil>();
                veil.useGUILayout = false;
                veil.material = new Material(shader);
            }
            veil.enabled = true;
            veil.material.SetFloat("_Gain", Gain(value));
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.depth = -30000;   // after every other prompt
            Graphics.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture, material);
        }
    }
}
