using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Covers every scene load: the next room, a restart, the trip from the lobby and back. The screen shows
    /// one full-screen card (a bestiary, story or background picture with a title and a line, kept in the design desk's
    /// 加载卡) while the hero runs in the corner; the scene loads behind it, and it stays covered until frames come smoothly again, so the
    /// hitch of building a room never shows. Purely visual: nothing waits for it, and time and the AI run as usual.
    public sealed class LoadingScreen : MonoBehaviour
    {
        const float FadeIn = .25f, FadeOut = .3f, SettleLimit = 1.5f, Watchdog = 6f, QuickFrame = .025f;
        const int QuickFramesNeeded = 3;

        enum State { Hidden, Covering, Loading, Settling, Revealing }

        static LoadingScreen instance;
        static LayeredClip runner;
        static readonly System.Random dice = new System.Random();   // its own: UnityEngine.Random drives the rooms' seeds

        /// The card on screen, or the one fetched for the next load.
        internal static LoadingCard Card => instance ? instance.card : null;

        State state = State.Hidden;
        Canvas canvas;
        CanvasGroup group;
        Image body, over;
        Action pendingLoad;
        LayeredClip shown;
        float alpha, since, frameClock;
        int frame, quick;

        LoadingCard card;
        ResourceRequest fetching;
        GameObject cardRoot;
        Image picture;
        AspectRatioFitter pictureFit;
        Text title, line;

        /// From the moment a load is asked for until the new scene is uncovered.
        public static bool Showing => instance && instance.state != State.Hidden;

        /// The screen still hides most of the room (云梯 waits for it, so that the way in is seen).
        internal static bool Dark => instance && instance.state != State.Hidden && instance.alpha > .6f;

        /// The hero whose run cycle plays while loading: each level sets its own as it starts.
        public static void SetRunner(LayeredClip clip) { if (clip && clip.FrameCount > 0) runner = clip; }

        /// Fade to the loading screen, then run `load` (a SceneManager.LoadScene call). For solo moves, where a quarter
        /// second of fade costs nothing; asking again while it fades only replaces the load.
        public static void Load(Action load)
        {
            var s = Ensure();
            s.pendingLoad = load;
            // Settling too: a key pressed in the lobby as soon as it is back must not be lost
            if (s.state is State.Hidden or State.Revealing or State.Settling) s.Enter(State.Covering);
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

            BuildCard();
            // bottom right: the hero running in place
            body = Corner("Runner", new Vector2(-60, 46), new Vector2(150, 150));
            over = Corner("Runner over", new Vector2(-60, 46), new Vector2(150, 150));

            SceneManager.sceneLoaded += SceneLoaded;
            state = State.Hidden;
            canvas.enabled = false;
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
            if (next == State.Covering || next == State.Loading) { StartRunner(); CheckCard(); }
            if (next == State.Hidden) NextCard();   // fetched now, so the next load finds its picture ready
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
            ShowCard();
            Animate(dt);
            Apply();
        }

        void Apply()
        {
            group.alpha = alpha;
            group.blocksRaycasts = state != State.Hidden;
        }

        // ------------------------------------------------------------ the card
        void BuildCard()
        {
            cardRoot = Child("Card", transform).gameObject;
            Stretch((RectTransform)cardRoot.transform);
            cardRoot.AddComponent<RectMask2D>();
            picture = Child("Picture", cardRoot.transform).gameObject.AddComponent<Image>();
            picture.raycastTarget = false;
            // fills the screen at any shape, cut at the edges; on a wide screen more off the bottom than off the heads
            picture.rectTransform.pivot = new Vector2(.5f, .7f);
            pictureFit = picture.gameObject.AddComponent<AspectRatioFitter>();
            pictureFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            var shade = Child("Shade", cardRoot.transform).gameObject.AddComponent<Image>();
            Stretch(shade.rectTransform);
            shade.sprite = UiSkin.FadeSprite(UiSkin.Fade.FromBottom);
            shade.color = new Color(0, 0, 0, .88f);
            shade.raycastTarget = false;
            title = Words("Title", 132, 64, 52, FontStyle.Bold, UiSkin.Accent);
            line = Words("Line", 66, 56, 32, FontStyle.Normal, UiSkin.Ink);
            cardRoot.SetActive(false);
        }

        Text Words(string name, float bottom, float height, int size, FontStyle style, Color color)
        {
            var text = Child(name, cardRoot.transform).gameObject.AddComponent<Text>();
            UiSkin.Soft(text);
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.LowerLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = Vector2.zero;
            rt.offsetMin = new Vector2(90, bottom);
            rt.offsetMax = new Vector2(-320, bottom + height);   // clear of the runner
            return text;
        }

        static (int run, int chapter) Reached()
        {
            var s = CampaignState.Current;
            return s == null ? (1, 1) : (s.playthrough, s.FurthestChapter);
        }

        /// Draw a card the player may see, never the one just shown while there is another, and fetch its picture.
        void NextCard()
        {
            var (run, chapter) = Reached();
            Fetch(Draw(DesignData.Current.loading.cards, card?.id, run, chapter));
        }

        internal static LoadingCard Draw(LoadingCard[] cards, string last, int run, int chapter)
        {
            var open = Array.FindAll(cards, c => c.OpenAt(run, chapter));
            if (open.Length > 1) open = Array.FindAll(open, c => c.id != last);
            return open.Length > 0 ? open[dice.Next(open.Length)] : null;
        }

        void Fetch(LoadingCard next)
        {
            card = next;
            cardRoot.SetActive(false);
            fetching = card != null ? Resources.LoadAsync<Sprite>("Sprites/" + card.picture) : null;
        }

        /// Dev: one card up for a few seconds (the watchdog takes it down), with nothing loading behind it.
        internal static bool Preview(string id)
        {
            var wanted = Array.Find(DesignData.Current.loading.cards, c => c.id == id);
            if (wanted == null || Showing) return false;
            var s = Ensure();
            s.alpha = 1f;
            s.Enter(State.Loading);
            s.Fetch(wanted);
            return true;
        }

        /// As a load begins: the card drawn after the last one still has to fit (a new game starts over at chapter 1).
        void CheckCard()
        {
            var (run, chapter) = Reached();
            if (card == null || !card.OpenAt(run, chapter)) NextCard();
            ShowCard();
        }

        /// Puts the card up once its picture is in. Nothing waits for it: until then the screen is plain black.
        void ShowCard()
        {
            if (fetching == null || !fetching.isDone || state == State.Hidden) return;
            var sprite = fetching.asset as Sprite;
            fetching = null;
            if (!sprite) { Debug.LogWarning($"[Loading] card {card.id}: no picture Sprites/{card.picture}"); return; }
            picture.sprite = sprite;
            pictureFit.aspectRatio = sprite.rect.width / sprite.rect.height;
            title.text = card.title;
            line.text = card.text;
            cardRoot.SetActive(true);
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
