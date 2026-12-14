using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    /// The lobby is a separate scene so browsing LAN games never advances the single-player save.
    public sealed partial class LanMenu : MonoBehaviour
    {
        public const string LobbyPath = "Assets/_Game/Scenes/LanLobby.unity";
        public const string LobbyScene = "LanLobby";
        public const string GameScene = "Level01";

        enum Page { Home, Updates, SoloSave, Solo, Browse, Saves, Room, Playing, Pause, Settings, RouteMap, FieldGuide, RhinoSkills, PracticeHeroes, Study, Merchant }
        static LanMenu instance;
        CampaignState practice;
        internal static CampaignState CampPractice => instance ? instance.practice : null;
        public static bool BlocksInput => instance && (instance.page != Page.Playing || instance.practicePickerClosedFrame == Time.frameCount || instance.growthClosedFrame == Time.frameCount);
        public static bool SoloPaused => instance && !LanSession.InGame &&
            (instance.IsPausePage(instance.page) || instance.growthClosedFrame == Time.frameCount);
        Page page;
        Canvas canvas;
        RectTransform panel;
        Text status;
        Font font;
        string nickname, address = "", notice = "", viewKey;
        bool startPending, returnPending, startInVajra, startAtRhinoRange;
        float soloSpeed = 1;
        int listPage, soloChoice = -1;
        bool confirmNewSolo;   // 单人存档页：确认「新的冒险」会清空当前进度
        const int RowsPerPage = 4;

        static readonly Color Ink = new Color32(22, 22, 19, 250);
        static readonly Color Cream = new Color32(238, 228, 204, 255);
        static readonly Color Muted = new Color32(170, 164, 144, 255);
        static readonly Color Gold = new Color32(214, 166, 46, 255);
        static readonly Color Slate = new Color32(30, 31, 27, 255);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (DevPanelLaunch.IsTool) return;
            string scene = SceneManager.GetActiveScene().name;
            if (!instance && (scene == LobbyScene || scene == GameScene))
                new GameObject("Scholay Lobby").AddComponent<LanMenu>();
        }

        void Awake()
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
            nickname = PlayerPrefs.GetString("lan.nickname", Environment.UserName);
            font = UiSkin.UiFont;
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject("Menu", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            // A direct launch of Level01 already created the stand-alone HUD event system.
            var existingEvents = FindAnyObjectByType<EventSystem>();
            var eventRoot = existingEvents ? existingEvents.gameObject :
                new GameObject("Lobby Input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventRoot.transform.SetParent(transform, false);
            // Keep pointer and text-entry events in uGUI. A single path dispatches menu moves and
            // confirmation so one Enter cannot also activate the default button on the next page.
            eventRoot.GetComponent<EventSystem>().sendNavigationEvents = false;
            LanSession.Started += OnStarted;
            SceneManager.sceneLoaded += SceneLoaded;
            if (SceneManager.GetActiveScene().name == GameScene)
            {
                growthLevel = FindAnyObjectByType<LevelDirector>();
                Show(Page.Playing);
            }
            else
            {
                LobbyCamera();
                Show(Page.Home);
            }
        }

        void OnDestroy()
        {
            LanSession.Started -= OnStarted;
            SceneManager.sceneLoaded -= SceneLoaded;
            if (instance == this)
            {
                if (page == Page.Browse) LanSession.StopDiscovery();
                instance = null;
            }
        }

        void Start()
        {
            if (SceneManager.GetActiveScene().name != LobbyScene) return;
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("-yami-camp"))
            {
                EnterSolo(CharacterDef.Roster.FindIndex(c => c.id == "giraffe"), true);
                return;
            }
            if (args.Contains("-rhino-camp"))
            {
                startAtRhinoRange = true;
                EnterSolo(CharacterDef.Roster.FindIndex(c => c.id == "rhino"),true);
                return;
            }
            startInVajra = args.Contains("-buck-vajra");
            bool quickStart = startInVajra;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            quickStart |= args.Contains("-buck-range");
#endif
            if (quickStart) EnterSolo(CharacterDef.Roster.FindIndex(c => c.id == "gorilla"), true);
        }

        internal static void SetUpPracticeStart(PlayerController player, DepthBody nearTarget)
        {
            if (!instance || CampPractice == null) return;
            bool rhino = instance.startAtRhinoRange && player.Kit is RhinoKit;
            var buck = player.Kit as BuckKit;
            if (!rhino && (!instance.startInVajra || buck == null)) return;
            instance.startAtRhinoRange = instance.startInVajra = false;
            player.Teleport(nearTarget.x - 1.8f, nearTarget.depth, 1f);
            player.Body.Sync();
            buck?.PrepareVajraPractice();
            Debug.Log($"[Camp] {player.Def.id} ready at training range, {player.Skills.Count(s => s != null)} skills equipped");
        }

        static void LobbyCamera()
        {
            if (Camera.main) return;
            var cam = new GameObject("Lobby Camera", typeof(Camera)).GetComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Ink;
            cam.cullingMask = 0;
        }

        void OnStarted() { wasNetworkGame = true; startPending = true; }

        void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            growthLevel = scene.name == GameScene ? FindAnyObjectByType<LevelDirector>() : null;
            if (scene.name == LobbyScene)
            {
                practice = null;
                LobbyCamera();
                Show(wasNetworkGame ? Page.Browse : Page.Home);
                wasNetworkGame = false;
            }
        }

        void Update()
        {
            if (startPending)
            {
                startPending = false;
                notice = "";
                Show(Page.Playing);
                LoadingScreen.CoverNow();   // co-op start: load at once, as before
                SceneManager.LoadScene(GameScene);
                return;
            }
            if (returnPending || ((page == Page.Playing || IsPausePage(page)) && wasNetworkGame && !LanSession.InGame))
            {
                returnPending = false;
                notice = wasNetworkGame ? LanSession.Status : "";
                LoadingScreen.CoverNow();
                SceneManager.LoadScene(LobbyScene);
                return;
            }
            if (LanSession.InGame) wasNetworkGame = true;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (SyncGrowthPanel(kb, pad)) return;
            bool back = KeyPressed(kb?.escapeKey, KeyCode.Escape)
                || ((page == Page.Playing || page == Page.Pause) && pad?.startButton.wasPressedThisFrame == true)
                || (page != Page.Playing && pad?.buttonEast.wasPressedThisFrame == true);
            if (page != Page.Playing && !back) Navigate(kb, pad);
            // P opens 研习 for the hero in play (技能配置 in the camp trial) and closes it again
            // (gamepad: the View / Select button)
            if (!back && (KeyPressed(kb?.pKey, KeyCode.P) || pad?.selectButton.wasPressedThisFrame == true)) ToggleSkillsHotkey();
            if (back)
            {
                GameAudio.Play(page == Page.Playing ? GameAudio.Cue.UiPause : GameAudio.Cue.UiBack);
                var field = CurrentControl() as InputField;
                if (field && field.isFocused) { field.DeactivateInputField(); CycleFocus(1); }
                else if (page == Page.Settings) Show(settingsOrigin);
                else if (page == Page.FieldGuide) Show(guideOrigin);
                else if (page == Page.RouteMap) Show(Page.Pause);
                else if (page == Page.RhinoSkills) LeaveSkillTree();
                else if (page == Page.PracticeHeroes) ClosePracticeHeroPicker();
                else if (page == Page.Playing) Show(Page.Pause);
                else if (page == Page.Pause) Show(Page.Playing);
                else if (page == Page.Saves) Show(Page.Browse);
                else if (page == Page.Updates) Show(Page.Home);
                else if (page == Page.SoloSave && confirmNewSolo) { confirmNewSolo = false; Draw(); }
                else if (page == Page.SoloSave) Show(Page.Home);
                else if (page == Page.Solo) Show(CampaignState.HasSave ? Page.SoloSave : Page.Home);
                else if (page == Page.Room) { LanSession.Leave(); Browse(); }
                else if (page == Page.Browse) { LanSession.Leave(); notice = ""; Show(Page.Home); }
            }
            // 更新内容 breaks its own lines at the canvas's pixel size: a resized window gets them broken again
            if (page == Page.Updates && canvas && Mathf.Abs(canvas.scaleFactor - updatesScale) > .001f) Draw();
            if (page == Page.Browse && LanSession.Active && !LanSession.Connecting) Show(Page.Room);
            if (page == Page.Room && !LanSession.Active && !LanSession.Connecting)
            {
                notice = LanSession.Status;
                Show(Page.Browse);
            }
            if (page == Page.Room || page == Page.Browse)
            {
                var key = page == Page.Room
                    ? string.Join("|", LanSession.Slots.Select(s => $"{s.seat}/{s.character}/{s.name}/{s.ready}/{s.online}")) + LanSession.CanStart
                    : string.Join("|", LanSession.Discovered.Select(r => $"{r.address}/{r.port}/{r.players}/{r.inGame}/{r.name}/{PingText(r)}")) + LanSession.Connecting + LanSession.CanReconnect;
                if (key != viewKey && !(CurrentControl() is InputField editing && editing.isFocused)) { Draw(); viewKey = key; }
                if (status) status.text = string.IsNullOrEmpty(notice) ? LanSession.Status : notice;
            }
        }
        bool wasNetworkGame;

        internal static void RefreshRouteIfOpen()
        {
            if (instance && instance.page == Page.RouteMap) instance.Draw();
        }

        void Show(Page next)
        {
            if (IsPausePage(page) && !IsPausePage(next) && !wasNetworkGame) Time.timeScale = soloSpeed;
            if (IsPausePage(next) && !IsPausePage(page) && !LanSession.InGame)
            {
                soloSpeed = Time.timeScale;
                Time.timeScale = 0;
            }
            if (next != page)
            {
                RememberFocus();
                listPage = updatesPage = 0;
                if (next == Page.Browse) LanSession.Discover();
                else if (page == Page.Browse) LanSession.StopDiscovery();
            }
            page = next;
            viewKey = null;
            Draw();
        }

        RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
        {
            var t = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent, false);
            t.anchorMin = t.anchorMax = t.pivot = new Vector2(0, 1);
            t.anchoredPosition = new Vector2(x, -y);
            t.sizeDelta = new Vector2(width, height);
            return t;
        }

        static void Stretch(RectTransform t)
        {
            t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one;
            t.offsetMin = t.offsetMax = Vector2.zero;
        }

        Text Label(Transform parent, string value, int size, Color color, float x, float y,
            float width, float height, bool bold = false)
        {
            var t = Box(parent, "Text", x, y, width, height).gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.text = value; t.color = color;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = TextAnchor.MiddleLeft;
            t.raycastTarget = false;
            t.supportRichText = false;
            return t;
        }

        Button Button(string value, float x, float y, float width, Action action, bool primary = false, bool enabled = true,
            float height = 44, int fontSize = 18)
        {
            var t = Box(panel, value, x, y, width, height);
            var bg = t.gameObject.AddComponent<Image>();
            bg.color = primary ? new Color32(18, 84, 40, 255) : Slate;  // primary: Rasta green, the rest near-black
            UiSkin.Apply(bg, primary ? UiSkin.Look.Tab : UiSkin.Look.Slot, .8f);
            var button = t.gameObject.AddComponent<Button>();
            button.targetGraphic = bg; button.interactable = enabled;
            button.onClick.AddListener(() => { GameAudio.Play(GameAudio.Cue.Click); action(); });
            var label = Label(t, value, fontSize, primary ? new Color32(246, 214, 120, 255) : Cream, 10, 0, width - 20, height, primary);
            label.alignment = TextAnchor.MiddleCenter;
            if (!primary) UiSkin.Soft(label, 1.2f, .5f).font = font;
            if (!enabled) label.color = new Color32(150,159,153,255);
            return button;
        }

        void Volume(bool music, float y)
        {
            Label(panel, music ? "音乐" : "音效", 17, Muted, 34, y, 72, 40);
            var area = Box(panel, music ? "Music volume" : "Effects volume", 108, y, 216, 40);
            area.gameObject.AddComponent<Image>().color = Color.clear;
            var track = Box(area, "Track", 8, 17, 200, 6);
            UiSkin.Apply(track.gameObject.AddComponent<Image>(), UiSkin.Look.Track, .4f).color = UiSkin.TrackFill;
            var handle = Box(track, "Handle", 0, 0, 16, 16);
            UiSkin.Apply(handle.gameObject.AddComponent<Image>(), UiSkin.Look.Meter, .9f).color = Gold;
            handle.pivot = new Vector2(.5f, .5f);
            handle.anchoredPosition = Vector2.zero;
            var slider = area.gameObject.AddComponent<Slider>();
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.value = music ? GameAudio.MusicGain : GameAudio.EffectsGain;
            var label = Label(panel, Mathf.RoundToInt(slider.value * 100) + "%", 16, Cream, 338, y, 62, 40);
            slider.onValueChanged.AddListener(v =>
            {
                GameAudio.SetGain(music, v);
                label.text = Mathf.RoundToInt(v * 100) + "%";
                if (!music) GameAudio.Play(GameAudio.Cue.Click);
            });
        }

        // Direction combos on or off (GameSettings.ComboCommands); the skill bar casts either way.
        void ComboToggle(float y)
        {
            Label(panel, "连招", 17, Muted, 34, y, 72, 40);
            bool on = GameSettings.ComboCommands;
            var toggle = Button(on ? "开启" : "关闭", 108, y, 120, () => { GameSettings.ComboCommands = !GameSettings.ComboCommands; Draw(); }, on);
            toggle.name = "Combo commands";   // a fixed name keeps the focus on it after the redraw
            Label(panel, on ? "方向键 + J/K 放技能" : "只用技能栏的按键放技能", 15, Muted, 242, y, 300, 40);
        }

        // 连点辅助 (GameSettings.TapAssist): holding J or K taps a tap buff for the player; off, holding J charges.
        void TapAssistToggle(float y)
        {
            Label(panel, "连点辅助", 17, Muted, 34, y, 72, 40);
            bool on = GameSettings.TapAssist;
            var toggle = Button(on ? "开启" : "关闭", 108, y, 120, () => { GameSettings.TapAssist = !GameSettings.TapAssist; Draw(); }, on);
            toggle.name = "Tap assist";
            Label(panel, on ? "按住 J/K 自动连点" : "点一下出一招，按住 J 蓄力", 15, Muted, 242, y, 300, 40);
        }

        void Field(string value, string hint, int limit, float x, float y, float width, Action<string> changed)
        {
            var t = Box(panel, hint, x, y, width, 42);
            var bg = t.gameObject.AddComponent<Image>(); bg.color = new Color32(236, 232, 214, 255);
            UiSkin.Apply(bg, UiSkin.Look.Paper, .7f);
            var input = t.gameObject.AddComponent<InputField>(); input.targetGraphic = bg;
            var label = Label(t, "", 18, Ink, 12, 0, width - 24, 42);
            var placeholder = Label(t, hint, 16, new Color32(89, 104, 98, 255), 12, 0, width - 24, 42);
            input.textComponent = label; input.placeholder = placeholder;
            input.characterLimit = limit; input.text = value;
            input.onValueChanged.AddListener(s => changed(s));
        }

        void Scrim(RectTransform root, string name, UiSkin.Fade fade, Color color)
        {
            var layer = Box(root, name, 0, 0, 1, 1);
            Stretch(layer);
            var img = layer.gameObject.AddComponent<Image>();
            img.sprite = UiSkin.FadeSprite(fade);
            img.color = color;
            img.raycastTarget = false;
        }

        void Draw()
        {
            var root = (RectTransform)canvas.transform;
            if (lastDrawn == page) RememberFocus();
            lastDrawn = page;
            foreach (Transform child in root) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            // The focus frame sat on one of those controls and goes with it. Destroy switches a hierarchy's components
            // off at once; a page redrawn after this frame's Update calls (from a coroutine) still has the old objects
            // in LateUpdate, and a frame moved from there to the new control stayed switched off and never drew again.
            focusFrame = null;
            status = null;
            canvas.enabled = page != Page.Playing;
            if (!canvas.enabled) return;
            var back = Box(root, "Background", 0, 0, 1, 1);
            Stretch(back);
            var bg = back.gameObject.AddComponent<Image>();
            if (IsPausePage(page)) bg.color = new Color(0.04f, 0.09f, 0.10f, 0.65f);
            else
            {
                bg.sprite = GameSprites.Get("menu-bg") ?? GameSprites.Get("story-intro1");
                bg.color = bg.sprite ? Color.white : Ink;
                var fit = back.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = 16f / 9f;
                // Scrims between the picture and the UI, back to front: dim the whole picture, darken the left side the
                // panel sits on, and close the top and bottom edges, so the menu reads as a layer above the art.
                Scrim(root, "Dim", UiSkin.Fade.Flat, new Color(0, 0, 0, .38f));
                Scrim(root, "Left shade", UiSkin.Fade.FromLeft, new Color(0, 0, 0, .8f));
                Scrim(root, "Bottom shade", UiSkin.Fade.FromBottom, new Color(0, 0, 0, .7f));
                Scrim(root, "Top shade", UiSkin.Fade.FromTop, new Color(0, 0, 0, .45f));
            }
            if (page == Page.Study || page == Page.Merchant)
            {
                if (page == Page.Study) DrawStudy(root); else DrawMerchant(root);
                RestoreFocus();
                return;
            }
            if (page == Page.RouteMap || page == Page.FieldGuide || page == Page.RhinoSkills || page == Page.PracticeHeroes)
            {
                if (page == Page.RouteMap)
                {
                    panel = CampaignRouteView.Draw(root, CampaignState.Current.Route());
                    Button("返回", 772, 28, 108, () => Show(Page.Pause));
                }
                else if (page == Page.PracticeHeroes) DrawPracticeHeroes(root);
                else if (page == Page.RhinoSkills) DrawRhinoSkills(root);
                else DrawFieldGuide(root);
                RestoreFocus();
                return;
            }
            panel = Box(root, "Lobby panel", 0, 0, 590, 606);
            panel.anchorMin = panel.anchorMax = new Vector2(0.06f, 0.5f);  // left: the menu art keeps its heroes on the right
            panel.pivot = new Vector2(0, 0.5f); panel.anchoredPosition = Vector2.zero;
            UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            // Rasta stripe under the title: green, yellow, red
            Rule(panel, 34, 99, 520, 3, UiSkin.RastaGreen);
            Rule(panel, 34, 102, 520, 3, UiSkin.RastaYellow);
            Rule(panel, 34, 105, 520, 3, UiSkin.RastaRed);
            string title = page switch
            {
                Page.Home => "肖莱物语", Page.Settings => "游戏设置", Page.Room => "队伍准备", Page.Saves => "继续合作战役",
                Page.SoloSave => "单人游戏", Page.Updates => "更新内容", Page.Solo => "选择角色", Page.Pause => "游戏菜单", _ => "局域网合作"
            };
            bool home = page == Page.Home;
            Label(panel, title, home ? 58 : 41, Cream, 34, home ? 6 : 18, 520, home ? 70 : 80, true).alignment = TextAnchor.MiddleCenter;
            if (home)
            {
                // the English name, small and spaced, between the title and the Rasta stripe
                Label(panel, "S C H O L A Y     T A L E S", 18, Gold, 34, 70, 520, 26).alignment = TextAnchor.MiddleCenter;
                // a centred column of large buttons that fills the panel down to its frame (no key-hint line on this page)
                const float w = 470, x = (590 - w) / 2, h = 68, step = 84;
                const int size = 27;
                Button("单人游戏", x, 136, w, OpenSolo, true, true, h, size);
                Button("局域网合作", x, 136 + step, w, Browse, false, true, h, size);
                Button("游戏设置", x, 136 + 2 * step, w, OpenSettings, false, true, h, size);
                Button("图鉴", x, 136 + 3 * step, w, OpenFieldGuide, false, true, h, size);
                Button("更新内容", x, 136 + 4 * step + 24, (w - 14) / 2, () => { listPage = 0; Show(Page.Updates); }, false, true, h, size);
                Button("退出游戏", x + (w + 14) / 2, 136 + 4 * step + 24, (w - 14) / 2, Application.Quit, false, true, h, size);
                // which package this is: version, CI build number and day, so a new download is easy to tell apart
                Label(panel, BuildInfo.Line, 15, Muted, 34, 568, 520, 28).alignment = TextAnchor.MiddleCenter;
            }
            else if (page == Page.Updates) Updates();
            else if (page == Page.SoloSave) SoloSave();
            else if (page == Page.Solo)
            {
                Label(panel, "选择主角出发。想带队友时，可在营地招募。", 19, Muted, 34, 108, 520, 42);
                for (int i = 0; i < CharacterDef.Roster.Count; i++)
                {
                    int character = i;
                    var choice = Button(CharacterDef.Roster[i].displayName, 34 + i % 2 * 266, 156 + i / 2 * 62, 251,
                        () => { soloChoice = character; Draw(); }, soloChoice == character);
                    Portrait(choice.transform, CharacterDef.Roster[i].id, 9, 2, 48, 40);
                }
                if (soloChoice >= 0) ShowCharacter(root, CharacterDef.Roster[soloChoice]);
                Button("出发", 34, 336, 251, () => StartSolo(soloChoice), true, soloChoice >= 0);
                Button("营地试炼", 300, 336, 251, () => EnterSolo(soloChoice, true), false, soloChoice >= 0);
                Button("技能配置",34,397,251,()=>OpenSkillTree(soloChoice), enabled: soloChoice >= 0);
                Button("返回", 34, 492, 95, () => Show(CampaignState.HasSave ? Page.SoloSave : Page.Home));
            }
            else if (page == Page.Pause)
            {
                Label(panel, LanSession.InGame ? "联机战斗仍在进行" : "", 19, Muted, 34, 93, 510, 42);
                Button("回到游戏", 34, 166, 290, () => Show(Page.Playing), true);
                Button("游戏设置", 34, 224, 290, OpenSettings);
                var level = FindAnyObjectByType<LevelDirector>();
                if (level && level.CampaignMode && CampPractice == null)
                    Button("战役路线", 342, 224, 178, () => Show(Page.RouteMap));
                Button("图鉴", 34, 282, 290, OpenFieldGuide);
                var localLevel = LanSession.Active ? null : level;
                if (localLevel && localLevel.CanManageSoloParty)
                    Button("队伍管理", 342, 282, 178, () => BeginPartyMenu(localLevel));
                // a run opens 研习 once the room is clear; in the camp trial 技能配置 picks the main route on keys 7-9
                pauseStudyReady = StudyReady;
                if (LocalGrowth != null) Button(growthLevel && growthLevel.StudyOpen ? "研习" : "清场后可研习",34,340,290,OpenStudy, enabled: pauseStudyReady);
                else if (LocalStudyHero() >= 0) Button("技能配置",34,340,290,()=>OpenSkillTree(LocalStudyHero()));
                Button(LanSession.IsHost ? "关闭房间并回到大厅" : "返回主菜单", 34, 418, 290, ExitGame);
            }
            else if (page == Page.Settings)
            {
                Volume(true, 165); Volume(false, 225);
                ComboToggle(285); TapAssistToggle(338);
                Button("返回", 34, 408, 140, () => Show(settingsOrigin));
                // asset credits: the CC0 packs (optional, kept as thanks); our own effects and sounds need none
                Label(panel, "素材鸣谢　特效: PVFX Foundry · Kenney\n" +
                    "音效: Kenney　　音乐: Juhani Junkala", 13, Muted, 34, 466, 522, 58)
                    .alignment = TextAnchor.MiddleCenter;
            }
            else if (page == Page.Browse) Browser();
            else if (page == Page.Saves) Saves();
            else Room();
            if (page == Page.Browse || page == Page.Room || page == Page.Saves)
                status = Label(panel, notice, 15, Gold, 34, 552, 526, 45);
            if (page != Page.Browse && page != Page.Saves && page != Page.Room && page != Page.Home)
                Label(panel, page == Page.Settings ? "↑ ↓  选择      ← →  调整      Enter  切换      Esc  返回" :
                    page == Page.Home ? "方向键  选择      Enter  确认      Tab  切换焦点" : "方向键  选择      Enter  确认      Esc  返回", 16, Muted, 34, 537, 522, 48).alignment = TextAnchor.MiddleCenter;
            RestoreFocus();
        }

        /// 单人游戏：有存档时先选「继续冒险」或「新的冒险」，没有存档直接选角。
        void OpenSolo()
        {
            confirmNewSolo = false;
            if (CampaignState.HasSave) Show(Page.SoloSave);
            else { soloChoice = -1; Show(Page.Solo); }
        }

        void SoloSave()
        {
            string summary = CampaignState.Current.Summary();
            if (!confirmNewSolo)
            {
                Label(panel, "当前存档", 17, Muted, 34, 118, 520, 30);
                Label(panel, summary, 22, Cream, 34, 150, 520, 64);
                Button("继续冒险", 34, 240, 517, () =>
                {
                    soloChoice = Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1);
                    Show(Page.Solo);
                }, true, true, 60, 22);
                Button("新的冒险", 34, 316, 517, () => { confirmNewSolo = true; Draw(); }, false, true, 60, 22);
                Button("返回", 34, 492, 95, () => Show(Page.Home));
            }
            else
            {
                Label(panel, "开始新的冒险？", 24, Cream, 34, 122, 520, 40);
                Label(panel, $"当前进度（{summary}）和局内成长会被清空，从一周目营地重新开始。\n图鉴和已获得的成就卡保留。旧存档会另存一份备份。",
                    18, Muted, 34, 168, 520, 96);
                Button("取消", 34, 300, 251, () => { confirmNewSolo = false; Draw(); }, true);
                Button("清空并重新开始", 300, 300, 251, () =>
                {
                    CampaignState.StartOver();
                    confirmNewSolo = false;
                    soloChoice = -1;
                    Show(Page.Solo);
                });
            }
        }

        void Browse()
        {
            if (page == Page.Home) LanSession.ClearLobbyStatus();
            notice = "";
            Show(Page.Browse);
        }

        void Browser()
        {
            Label(panel, "玩家名", 16, Muted, 34, 100, 80, 40);
            Field(nickname, "玩家名", 24, 120, 100, 431, s => nickname = s);
            Button("新建战役", 34, 161, 164, () => Host(null), true, !LanSession.Connecting);
            Button("继续存档", 209, 161, 164, () => Show(Page.Saves), false, !LanSession.Connecting);
            Button("刷新房间", 384, 161, 167, () => { notice = ""; LanSession.Discover(); });
            var rooms = LanSession.Discovered;
            if (rooms.Length == 0) Label(panel, "未发现房间，可输入房主的局域网 IP 加入。", 17, Muted, 34, 215, 515, 56);
            int offset = Math.Min(listPage * RowsPerPage, Math.Max(0, rooms.Length - 1));
            for (int i = offset; i < Math.Min(rooms.Length, offset + RowsPerPage); i++)
            {
                var room = rooms[i];
                string state = room.inGame ? "战役中" : "准备中";
                Button($"{room.name}    {room.players}/4    {state}    {room.address}{PingText(room)}", 34, 220 + (i - offset) * 47,
                    517, () => Join(room.address, room.port), false, !LanSession.Connecting);
            }
            Field(address, "房主 IP，例如 192.168.1.10", 45, 34, 422, 336, s => address = s);
            Button("加入", 380, 422, 171, () => Join(address.Trim(), 7777), true, !LanSession.Connecting);
            Button("返回", 34, 492, 95, () => { LanSession.Leave(); notice = ""; Show(Page.Home); });
            if (rooms.Length > RowsPerPage)
                Button("下一页", 143, 492, 95, () => { listPage = (listPage + 1) % ((rooms.Length + 3) / 4); Draw(); });
            if (LanSession.CanReconnect)
                Button("重新连接", 380, 492, 171, () => { notice = ""; LanSession.Reconnect(); }, false, !LanSession.Connecting);
        }

        /// Coarse round trip for a room row (steps of 10 ms, so the list is not redrawn on every ping).
        static string PingText(LanRoom room) =>
            room.ping < 0 ? "" : room.ping < 10 ? "  <10ms" : $"  {Math.Min(999, room.ping / 10 * 10)}ms";

        void Saves()
        {
            var saves = LanProgress.ListSlots();
            if (saves.Length == 0) Label(panel, "还没有合作战役存档。", 19, Muted, 34, 137, 510, 48);
            for (int i = listPage * RowsPerPage; i < Math.Min(saves.Length, (listPage + 1) * RowsPerPage); i++)
            {
                string slot = saves[i];
                Button(slot, 34, 130 + (i % RowsPerPage) * 58, 517, () => Host(slot));
            }
            Button("返回", 34, 492, 95, Browse);
            if (saves.Length > RowsPerPage)
                Button("下一页", 142, 492, 95, () => { listPage = (listPage + 1) % ((saves.Length + 3) / 4); Draw(); });
        }

        string PlayerName()
        {
            string value = string.IsNullOrWhiteSpace(nickname) ? "玩家" : nickname.Trim();
            PlayerPrefs.SetString("lan.nickname", value);
            return value;
        }

        void Host(string slot)
        {
            notice = "";
            string save = slot ?? ("战役-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4));
            if (!LanProgress.HostLoad(save))
            {
                notice = "无法读取合作战役存档。" + LanProgress.LastError;
                if (status) status.text = notice;
                return;
            }
            var saved = LanProgress.Roster.Select(m => new LanSlot { seat = m.seat, character = m.character,
                playerId = m.playerId, name = m.name }).ToArray();
            if (LanSession.Host(PlayerName(), saved)) Show(Page.Room);
            else { notice = LanSession.Status; LanProgress.Leave(); }
        }

        void Join(string ip, ushort port)
        {
            notice = "";
            LanSession.Join(ip, PlayerName(), port);
        }

        void Room()
        {
            Label(panel, (LanSession.IsHost ? "房主地址  " + LanSession.LocalAddress : "已加入房间") + "     版本 " + Application.version,
                16, Muted, 34, 115, 525, 28);
            var slots = LanSession.Slots;
            var mine = slots.FirstOrDefault(s => s.seat == LanSession.LocalSeat);
            foreach (var s in slots)
            {
                string who = s.seat == LanSession.LocalSeat ? "（我）" : "";
                string state = !s.online ? "离线" : s.ready ? "已准备" : "未准备";
                string character = s.character >= 0 && s.character < CharacterDef.Roster.Count ? CharacterDef.Roster[s.character].displayName : "待选角";
                Label(panel, $"{s.seat + 1}   {s.name}{who}    ·    {character}    ·    {state}", 20, Cream, 34, 149 + 37 * s.seat, 517, 35);
            }
            Label(panel, "选择角色", 16, Muted, 34, 306, 517, 31);
            for (int i = 0; i < CharacterDef.Roster.Count; i++)
            {
                int character = i;
                bool available = !slots.Any(s => s.seat != LanSession.LocalSeat && s.character == character);
                Button(CharacterDef.Roster[i].displayName, 34 + i * 132, 348, 121,
                    () => LanSession.Configure(character), mine != null && mine.character == i,
                    available && mine != null && !LanSession.RosterLocked && (!mine.ready || LanSession.IsHost));
            }
            var ready = Button(mine != null && mine.ready ? "取消准备" : "准备", 34, 429, 165,
                () => LanSession.Ready(mine == null || !mine.ready), true, mine != null && mine.character >= 0);
            ready.name = "准备开关";   // focus survives a roster redraw while the visible action changes
            if (LanSession.IsHost) Button("出发", 211, 429, 165, () => LanSession.StartGame(), true, LanSession.CanStart);
            Button("离开房间", 34, 492, 120, () => { LanSession.Leave(); Browse(); });
            if (mine != null) Button("技能配置",382,429,169,()=>OpenSkillTree(mine.character), enabled: mine.character >= 0);
        }

        internal static void StartSolo(int character) => EnterSolo(character, false);
        internal static void StartCampTrial(int character) => EnterSolo(character, true);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// UI review screenshots (UiShots): the P key during play.
        internal static void PressSkillsKeyForShots() { if (instance) instance.ToggleSkillsHotkey(); }
        /// UI review screenshots (UiShots): 技能配置 opened from the pause menu, or back to play.
        internal static void ShowSkillTreeForShots(int hero, bool open)
        {
            if (!instance) return;
            if (!open) { instance.Show(Page.Playing); return; }
            instance.Show(Page.Pause);
            instance.OpenSkillTree(hero);
        }
#endif

        static void EnterSolo(int character, bool practice)
        {
            if (SceneManager.GetActiveScene().name != LobbyScene || LanSession.Active || !LanSession.ValidCharacter(character)) return;
            if (practice && !instance) return;
            if (!practice && !DeveloperSkillAccess.Enabled) LanProgress.SetStudyRoutes(character, LanProgress.StudyChoice(character));
            LanSession.ClearLobbyStatus();
            if (instance)
            {
                instance.practice = practice ? new CampaignState { soloCharacter = character } : null;
                instance.notice = "";
            }
            if (!practice)
            {
                CampaignState.Current.soloCharacter = character;
                CampaignState.Current.RestAtCamp();
                CampaignState.Current.Save();
            }
            if (instance) instance.Show(Page.Playing);
            LoadingScreen.Load(() => SceneManager.LoadScene(GameScene));
        }

        internal static void LeaveCampPractice()
        {
            if (CampPractice != null) instance.ExitGame();
        }

        void ExitGame()
        {
            if (LanSession.Active) LanSession.Leave();
            notice = ""; returnPending = true;
        }
    }
}
