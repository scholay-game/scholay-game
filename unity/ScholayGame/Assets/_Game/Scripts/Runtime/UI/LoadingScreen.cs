using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Covers every scene load: the next room, a restart, the trip from the lobby and back. The screen goes dark while
    /// the hero runs in the corner, the scene loads behind it, and it stays dark until frames come smoothly again, so the
    /// hitch of building a room never shows. Purely visual: nothing waits for it, and time and the AI run as usual.
    public sealed class LoadingScreen : MonoBehaviour
    {
        const float FadeIn = .25f, FadeOut = .3f, SettleLimit = 1.5f, Watchdog = 6f, QuickFrame = .025f;
        const int QuickFramesNeeded = 3;

        enum State { Hidden, Covering, Loading, Settling, Revealing }

        static LoadingScreen instance;
        static LayeredClip runner;

        State state = State.Hidden;
        Canvas canvas;
        CanvasGroup group;
        Image body, over;
        Text label;
        Action pendingLoad;
        LayeredClip shown;
        float alpha, since, frameClock;
        int frame, quick;

        /// From the moment a load is asked for until the new scene is uncovered.
        public static bool Showing => instance && instance.state != State.Hidden;

        /// The hero whose run cycle plays while loading: each level sets its own as it starts.
        public static void SetRunner(LayeredClip clip) { if (clip && clip.FrameCount > 0) runner = clip; }

        /// Fade to the loading screen, then run `load` (a SceneManager.LoadScene call). For solo moves, where a quarter
        /// second of fade costs nothing; asking again while it fades only replaces the load.
        public static void Load(Action load)
        {
            var s = Ensure();
            s.pendingLoad = load;
            if (s.state is State.Hidden or State.Revealing) s.Enter(State.Covering);
        }

        /// Cover the screen this very frame, for a caller that loads the scene itself right after (co-op room changes,
        /// which must not wait).
        public static void CoverNow()
        {
            var s = Ensure();
            s.pendingLoad = null;
            s.alpha = 1f;
            s.Enter(State.Loading);
            s.Apply();
        }

        static LoadingScreen Ensure()
        {
            if (instance) return instance;
            var go = new GameObject("LoadingScreen", typeof(RectTransform));
            DontDestroyOnLoad(go);
            instance = go.AddComponent<LoadingScreen>();
            instance.Build();
            return instance;
        }

        void Build()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;   // over the HUD, the menus and the story's own fade
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            gameObject.AddComponent<GraphicRaycaster>();   // swallows clicks on the menu underneath while covered
            group = gameObject.AddComponent<CanvasGroup>();

            var black = Child("Black", transform).gameObject.AddComponent<Image>();
            Stretch(black.rectTransform);
            black.color = Color.black;   // raycast target on purpose

            // bottom right: the hero running in place, "加载中" beside it
            body = Corner("Runner", new Vector2(-70, 60), new Vector2(210, 210));
            over = Corner("Runner over", new Vector2(-70, 60), new Vector2(210, 210));
            var font = UiSkin.GameFont ? UiSkin.GameFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label = Child("Label", transform).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = 30;
            label.color = UiSkin.InkDim;
            label.alignment = TextAnchor.MiddleRight;
            label.raycastTarget = false;
            var rt = label.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.anchoredPosition = new Vector2(-296, 140);
            rt.sizeDelta = new Vector2(400, 50);

            SceneManager.sceneLoaded += SceneLoaded;
            Enter(State.Hidden);
            Apply();
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            if (instance == this) instance = null;
        }

        void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (state is State.Covering or State.Loading)
            {   // a load from elsewhere can land while the fade is still running: cover fully and settle from here
                pendingLoad = null;
                alpha = 1f;
                Enter(State.Settling);
            }
        }

        void Enter(State next)
        {
            state = next;
            since = 0f;
            quick = 0;
            canvas.enabled = next != State.Hidden;
            if (next == State.Covering || next == State.Loading) StartRunner();
        }

        void Update()
        {
            if (state == State.Hidden) return;
            float dt = Time.unscaledDeltaTime;
            since += dt;
            switch (state)
            {
                case State.Covering:
                    alpha = Mathf.MoveTowards(alpha, 1f, dt / FadeIn);
                    if (alpha >= 1f)
                    {
                        var load = pendingLoad;
                        pendingLoad = null;
                        Enter(State.Loading);
                        load?.Invoke();
                    }
                    break;
                case State.Loading:
                    if (since > Watchdog) Enter(State.Revealing);   // nothing was loaded after all: give the screen back
                    break;
                case State.Settling:
                    // the first frames after a load are the slow ones: wait for a few quick ones in a row
                    quick = dt < QuickFrame ? quick + 1 : 0;
                    if (quick >= QuickFramesNeeded || since > SettleLimit) Enter(State.Revealing);
                    break;
                case State.Revealing:
                    alpha = Mathf.MoveTowards(alpha, 0f, dt / FadeOut);
                    if (alpha <= 0f) Enter(State.Hidden);
                    break;
            }
            Animate(dt);
            Apply();
        }

        void Apply()
        {
            group.alpha = alpha;
            group.blocksRaycasts = state != State.Hidden;
        }

        void StartRunner()
        {
            if (shown == runner && runner) return;
            shown = runner;
            frame = 0;
            frameClock = 0f;
            ShowFrame();
        }

        void Animate(float dt)
        {
            int dots = 1 + (int)(Time.unscaledTime * 3f) % 3;
            label.text = "加载中" + new string('·', dots);
            if (!shown) return;
            frameClock += dt;
            float hold = frame < shown.frameSeconds.Length && shown.frameSeconds[frame] > 0 ? shown.frameSeconds[frame] : .08f;
            if (frameClock < hold) return;
            frameClock -= hold;
            frame = (frame + 1) % shown.FrameCount;
            ShowFrame();
        }

        void ShowFrame()
        {
            bool has = shown && shown.FrameCount > 0;
            body.enabled = has;
            body.sprite = has ? shown.body[frame] : null;
            var top = has && frame < shown.over.Length ? shown.over[frame] : null;
            over.enabled = top;
            over.sprite = top;
        }

        Image Corner(string name, Vector2 offset, Vector2 size)
        {
            var image = Child(name, transform).gameObject.AddComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            return image;
        }

        static RectTransform Child(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
