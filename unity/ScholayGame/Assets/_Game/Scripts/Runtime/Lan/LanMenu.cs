using System.Collections.Generic;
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

        enum Page { Home, Updates, Fresh, SoloSave, Solo, Browse, HostRun, Rooms, Address, Saves, Room, Playing, Pause, Settings, RouteMap, FieldGuide, RhinoSkills, PracticeHeroes, Study, Merchant, Gear, Camp, Link, TouchKeys }
        static LanMenu instance;
        CampaignState practice;
        internal static CampaignState CampPractice => instance ? instance.practice : null;
        public static bool BlocksInput => instance && (instance.page != Page.Playing || instance.practicePickerClosedFrame == Time.frameCount || instance.growthClosedFrame == Time.frameCount || instance.chatOpen);
        /// 触屏: the page open now has one to go back to (TouchPad's 返回).
        internal static bool CanGoBack => instance && (instance.chatOpen || instance.page is not (Page.Home or Page.Link or Page.Playing));
        /// 5d: on the 游戏菜单 page the top skill strip lays out all eight quick slots and the mouse drags moves between them.
        internal static bool ArrangingRow => instance && instance.page == Page.Pause;
        public static bool SoloPaused => instance && !LanSession.InGame &&
            (instance.IsPausePage(instance.page) || instance.growthClosedFrame == Time.frameCount || instance.chatPaused);
        Page page;
        Canvas canvas;
        RectTransform panel;
        Text status;
        Font font;
        string nickname, address = "", notice = "", viewKey;
        bool startPending, returnPending, startAtRhinoRange;
        float soloSpeed = 1;
        int listPage, soloChoice = -1;
        string hostSlot;       // 联机续玩页开着的那份存档（null: the list of saves）

        static readonly Color Ink = new Color32(22, 22, 19, 250);
        static readonly Color Cream = new Color32(234, 223, 201, 255);
        static readonly Color Muted = new Color32(164, 152, 131, 255);
        static readonly Color Gold = new Color32(207, 167, 103, 255);   // amber, as words on the stone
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
            StopCover(); HoldKeys(false);
            LanSession.Started -= OnStarted;
            SceneManager.sceneLoaded -= SceneLoaded;
            if (instance == this)
            {
                if (Finds(page)) LanSession.StopDiscovery();
                instance = null;
            }
        }

        void Start()
        {
            if (SceneManager.GetActiveScene().name != LobbyScene) return;
            var args = LaunchArgs.Get();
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
            bool quickStart = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            quickStart = args.Contains("-buck-range");
#endif
            if (quickStart) EnterSolo(CharacterDef.Roster.FindIndex(c => c.id == "gorilla"), true);
        }

        internal static void SetUpPracticeStart(PlayerController player, DepthBody nearTarget)
        {
            if (!instance || CampPractice == null) return;
            if (!instance.startAtRhinoRange || player.Kit is not RhinoKit) return;
            instance.startAtRhinoRange = false;
            player.Teleport(nearTarget.x - 1.8f, nearTarget.depth, 1f);
            player.Body.Sync();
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
                Show(LanSession.Active ? Page.Room : wasNetworkGame ? Page.Browse : Page.Home);   // Active: back in a room whose run has not started
                wasNetworkGame = false;
            }
        }

        void Update()
        {
            WatchPicture();
            SyncChat();
            if (startPending)
            {
                startPending = false;
                notice = "";
                Show(Page.Playing);
                LoadingScreen.CoverNow();   // co-op start: load at once, as before
                SceneManager.LoadScene(GameScene);
                return;
            }
            if (climbOutAt > 0f && Time.unscaledTime >= climbOutAt) ExitGame();
            if (SyncLink()) return;
            if (returnPending || ((page == Page.Playing || IsPausePage(page)) && wasNetworkGame && !LanSession.InGame))
            {
                returnPending = false;
                notice = wasNetworkGame ? LanSession.Status : "";
                LoadingScreen.CoverNow();
                SceneManager.LoadScene(LobbyScene);
                return;
            }
            if (LanSession.InGame) wasNetworkGame = true;
            FollowCommands();
            if (Capturing()) return;
            var kb = Keyboard.current;
            var pad = chatOpen ? null : Gamepad.current;
            if (SyncGrowthPanel(kb, pad)) return;
            if (PadOpensGear(pad)) { OpenGear(); return; }
            WatchModSlots();
            if (SyncGearPanel(kb, pad)) return;
            if (SyncCampPanel(kb, pad)) return;
            bool back = KeyPressed(kb?.escapeKey, KeyCode.Escape)
                || ((page == Page.Playing || page == Page.Pause) && pad?.startButton.wasPressedThisFrame == true)
                || (page != Page.Playing && pad?.buttonEast.wasPressedThisFrame == true);
            if (page != Page.Playing && !back) Navigate(kb, pad);
            // P opens 研习 for the hero in play (技能配置 in the camp trial) and closes it again
            // (gamepad: the View / Select button)
            if (!back && question == null && (Bound(GameKey.Skills, KeyCode.P, pad))) ToggleSkillsHotkey();
            if (back && page == Page.Playing && CampFlight.TakesEscape()) back = false;   // a skip, not the pause page
            if (back)
            {
                GameAudio.Play(page == Page.Playing ? GameAudio.Cue.UiPause : GameAudio.Cue.UiBack);
                var field = CurrentControl() as InputField;
                if (question != null) Answer(false);
                else if (field && field.isFocused) { field.DeactivateInputField(); CycleFocus(1); }
                else if (page == Page.Link) { }   // only its own buttons lead away from it
                else if (page == Page.TouchKeys) LeaveTouchKeys();
                else if (page == Page.Settings) Show(settingsOrigin);
                else if (page == Page.FieldGuide) Show(guideOrigin);
                else if (page == Page.RouteMap) Show(Page.Pause);
                else if (page == Page.RhinoSkills) LeaveSkillTree();
                else if (page == Page.PracticeHeroes) ClosePracticeHeroPicker();
                else if (page == Page.Playing) Show(Page.Pause);
                else if (page == Page.Pause) Show(Page.Playing);
                else if (page == Page.Saves && hostSlot != null) { hostSlot = null; Draw(); }
                else if (page == Page.Saves) Show(Page.HostRun);
                else if (page == Page.HostRun) Browse();
                else if (page == Page.Rooms) { if (LanSession.Connecting) LanSession.Leave(); Browse(); }
                else if (page == Page.Address) BackToRooms();
                else if (page == Page.Updates) Show(Page.Home);
                else if (page == Page.Fresh) LeaveFresh();   // a download goes on behind the first page
                else if (page == Page.SoloSave) Show(Page.Home);
                else if (page == Page.Solo) Show(SoloRunWaits ? Page.SoloSave : Page.Home);
                else if (page == Page.Room) { LanSession.Leave(); Browse(); }
                else if (page == Page.Browse) BackHome();
            }
            // 更新内容 breaks its own lines at the canvas's pixel size: a resized window gets them broken again
            if (page == Page.Updates && canvas && Mathf.Abs(canvas.scaleFactor - updatesScale) > .001f) Draw();
            SyncFresh();
            WatchTouchKeys();
            if (Finds(page) && LanSession.Active && !LanSession.Connecting) Show(Page.Room);
            if (page == Page.Room && !LanSession.Active && !LanSession.Connecting)
            {
                notice = LanSession.Status;
                Show(Page.Browse);
            }
            if (page == Page.Home && LanSession.HasLastRoom && !homeLooks) { homeLooks = true; homeSince = Time.unscaledTime; LanSession.Discover(); }
            if (page == Page.Home && LanSession.HasLastRoom && viewKey != HomeKey()) { Draw(); viewKey = HomeKey(); }
            if (page == Page.Room || Finds(page))
            {
                var key = page == Page.Room
                    ? string.Join("|", LanSession.Slots.Select(s => $"{s.seat}/{s.character}/{s.name}/{s.ready}/{s.online}")) + LanSession.CanStart
                    : string.Join("|", RoomsAround.Select(r => $"{r.address}/{r.port}/{r.players}/{r.inGame}/{r.name}/{r.version}")) + LanSession.Connecting;
                if (key != viewKey && !(CurrentControl() is InputField editing && editing.isFocused)) { Draw(); viewKey = key; }
                if (status) status.text = page == Page.Room ? RoomTrouble() : string.IsNullOrEmpty(notice) ? LanSession.Status : notice;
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
                question = null;
                GraphicsSettings.Settle(false);   // a window nobody confirmed
                if (page == Page.Home) StopCover();
                listPage = updatesPage = 0;
                if (Finds(next) && !Finds(page)) LanSession.Discover();
                else if (!Finds(next) && next != Page.Link && (Finds(page) || page == Page.Home)) LanSession.StopDiscovery();
                homeLooks = false;
                linkKey = null;
            }
            if (page == Page.Link && next != Page.Link) Freeze(false);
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
            if (PadInHand.Touch && size < 20)
            {   // a phone's glass is a hand wide: the small print two or three sizes up where its box has the room
                t.resizeTextForBestFit = true; t.resizeTextMinSize = Mathf.Min(size, 10); t.resizeTextMaxSize = Mathf.Min(20, size + 3);
            }
            return t;
        }

        Button Button(string value, float x, float y, float width, Action action, bool primary = false, bool enabled = true,
            float height = 44, int fontSize = 18)
        {
            var t = Box(panel, value, x, y, width, height);
            var bg = t.gameObject.AddComponent<Image>();
            bg.color = primary ? new Color32(18, 84, 40, 255) : Slate;  // primary: Rasta green, the rest near-black
            bool rune = runeSkin && GameSprites.Get("selui-btn");
            if (!rune) UiSkin.Apply(bg, primary ? UiSkin.Look.Tab : UiSkin.Look.Slot, .8f);
            var button = t.gameObject.AddComponent<Button>();
            if (rune) RuneButton(button, bg);
            if (runePage) { t.gameObject.AddComponent<HoverFocus>(); if (!enabled) bg.color = new Color(1, 1, 1, .55f); }
            button.targetGraphic = bg; button.interactable = enabled;
            if (PadInHand.Touch && height is >= 40 and < 56) bg.raycastPadding = new Vector4(0, -5, 0, -5);   // a thumb may land a little above or below; the lower rows stand too close together for it
            button.onClick.AddListener(() => { GameAudio.Play(GameAudio.Cue.Click); action(); });
            var label = Label(t, value, fontSize, primary && !runePage ? new Color32(246, 214, 120, 255) : Cream, 10, 0, width - 20, height, (primary && !runePage) || (runePage && fontSize * canvas.scaleFactor >= 20));   // bold smears at small sizes
            label.alignment = TextAnchor.MiddleCenter;
            if (!primary) UiSkin.Soft(label, 1.2f, .5f).font = font;
            if (!enabled) label.color = rune ? new Color32(128, 118, 101, 255) : new Color32(150,159,153,255);
            return button;
        }

        void Field(string value, string hint, int limit, float x, float y, float width, Action<string> changed)
        {
            var t = Box(panel, hint, x, y, width, 42);
            var bg = t.gameObject.AddComponent<Image>(); bg.color = new Color32(236, 232, 214, 255);
            if (runePage) Framed(bg, "selui-row"); else UiSkin.Apply(bg, UiSkin.Look.Paper, .7f);
            var input = t.gameObject.AddComponent<InputField>(); input.targetGraphic = bg;
            var label = Label(t, "", 18, Ink, runePage ? 34 : 12, 0, width - (runePage ? 62 : 24), 42);
            var placeholder = Label(t, hint, 16, new Color32(89, 104, 98, 255), runePage ? 34 : 12, 0, width - (runePage ? 62 : 24), 42);
            if (runePage) { label.color = Cream; placeholder.color = Muted; input.customCaretColor = true; input.caretColor = Gold; input.transition = Selectable.Transition.None; }
            input.textComponent = label; input.placeholder = placeholder;
            input.shouldActivateOnSelect = false;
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
            DrawPage();
            if (question != null && canvas.enabled) DrawQuestion((RectTransform)canvas.transform);
        }

        void DrawPage()
        {
            var root = (RectTransform)canvas.transform;
            if (lastDrawn == page) RememberFocus();
            asking = false;
            lastDrawn = page;
            foreach (Transform child in root) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            // The focus frame sat on one of those controls and goes with it. Destroy switches a hierarchy's components
            // off at once; a page redrawn after this frame's Update calls (from a coroutine) still has the old objects
            // in LateUpdate, and a frame moved from there to the new control stayed switched off and never drew again.
            focusFrame = null;
            status = null;
            runeSkin = runePage = false; focusArt = null; boardRoot = boardCam = boardCard = null; boardFull = null; boardName = boardRole = boardSchool = boardWeapon = boardText = null; boardHover = -1;
            canvas.enabled = page != Page.Playing;
            if (!canvas.enabled) return;
            var back = Box(root, "Background", 0, 0, 1, 1);
            Stretch(back);
            var bg = back.gameObject.AddComponent<Image>();
            if (page == Page.TouchKeys && settingsOrigin == Page.Pause) { bg.color = Color.clear; bg.raycastTarget = false; }   // the fight behind it, dimmed by TouchPad
            else if (IsPausePage(page) || (page == Page.Link && InGameScene)) bg.color = new Color(0.04f, 0.09f, 0.10f, 0.65f);
            else if (page == Page.Solo || page == Page.Room)
            {
                // 选角板: the four-hero picture fills the screen and the controls sit in a bar along the bottom
                bg.color = Ink;
                if (page == Page.Room) DrawRoom(root); else DrawSelect(root);
                RestoreFocus();
                return;
            }
            else if (page == Page.Home)
            {
                DrawCover(root, bg);
                Scrim(root, "Left shade", UiSkin.Fade.FromLeft, new Color(0, 0, 0, .28f));
            }
            else
            {
                bg.sprite = GameSprites.Get(CoverStill);
                bg.color = bg.sprite ? Color.white : Ink;
                var fit = back.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = 1376f / 768;
                // the picture is dark and quiet already: one even layer sets the panel off from it
                Scrim(root, "Dim", UiSkin.Fade.Flat, new Color(0, 0, 0, .4f));
            }
            if (page == Page.Link) { DrawLink(root); RestoreFocus(); return; }
            if (page == Page.Gear) { DrawGear(root); RestoreFocus(); return; }
            if (page == Page.Camp) { DrawCamp(root); RestoreFocus(); return; }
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
                    var cs = CampaignState.Current;
                    panel = cs.UsesMaze && !cs.restingAtCamp ? MazeMapView.DrawPage(root, cs, UnityEngine.Object.FindFirstObjectByType<LevelDirector>()?.Cleared == true) : CampaignRouteView.Draw(root, cs.Route());
                    runeSkin = runePage = RuneKit;
                    Button("返回", 772, 28, 108, () => Show(Page.Pause));
                }
                else if (page == Page.PracticeHeroes) DrawPracticeHeroes(root);
                else if (page == Page.RhinoSkills) DrawRhinoSkills(root);
                else DrawFieldGuide(root);
                RestoreFocus();
                return;
            }
            if (page == Page.TouchKeys) { DrawTouchKeys(root); RestoreFocus(); return; }
            if (page == Page.Settings) { DrawSettings(root); RestoreFocus(); return; }
            if (page == Page.Home) { DrawHome(root); RestoreFocus(); return; }
            panel = Box(root, "Lobby panel", 0, 0, 590, 606);
            panel.anchorMin = panel.anchorMax = new Vector2(0, 0.5f);  // left: the menu art keeps its heroes on the right
            panel.pivot = new Vector2(0, 0.5f); panel.anchoredPosition = new Vector2(78, 0);
            if (RuneKit) RunePanelArt(24, 34);
            else UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            string title = page switch
            {
                Page.HostRun => "开房", Page.Rooms => "加入", Page.Address => "找不到房间？", Page.Saves => "继续存档", Page.SoloSave => "单人游戏", Page.Updates => "更新内容", Page.Fresh => "有新版", Page.Pause => "游戏菜单", _ => "局域网合作"
            };
            Label(panel, title, 38, Cream, 34, 26, 522, 50, true).alignment = TextAnchor.MiddleCenter;
            Divider(panel, 75, 76, 440, 26);
            if (page == Page.Updates) Updates();
            else if (page == Page.Fresh) Fresh();
            else if (page == Page.SoloSave) SoloSave();
            else if (page == Page.Pause) PauseMenu();
            else if (page == Page.Browse) Browser();
            else if (page == Page.HostRun) HostRunPage();
            else if (page == Page.Rooms) RoomList();
            else if (page == Page.Address) AddressPage();
            else if (page == Page.Saves) Saves();
            if (Finds(page) || page == Page.Saves)
            {
                status = Label(panel, notice, 18, Gold, 180, 505, 236, 56);
                status.horizontalOverflow = HorizontalWrapMode.Wrap; status.verticalOverflow = VerticalWrapMode.Overflow;
            }
            else KeyRow(34, 541, 522, 48, 0, "↑ ↓ ← →", "Enter", "Esc");   // the keys as caps, no words (第五张清单)
            RestoreFocus();
        }

        /// 主页：左边一条窄石板，上面是标题、四个大按钮、两个小按钮；四个人在右边走。
        void DrawHome(RectTransform root)
        {
            panel = Box(root, "主页", 0, 0, 333, 673);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0, .5f);
            panel.anchoredPosition = new Vector2(34, 0);
            if (RuneKit) RunePanelArt(0, 0, .56f);
            else UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            // the full name on two lines. The font's Ⅰ is a bare stroke, so the numeral is drawn with its serifs
            UiSkin.Soft(Label(panel, "肖莱物语", 49, Cream, 33, 60, 220, 66, true), 2.5f, .8f).alignment = TextAnchor.MiddleCenter;
            Numeral(258, 75);
            UiSkin.Soft(Label(panel, "调　查", 30, Gold, 20, 121, 293, 40, true), 2, .8f).alignment = TextAnchor.MiddleCenter;
            Label(panel, "S C H O L A Y   T A L E S", 13, Muted, 20, 163, 293, 20).alignment = TextAnchor.MiddleCenter;
            var lines = new[] { Ochre, Amber, Pine };
            for (int i = 0; i < 3; i++) Rule(panel, 102 + i * 44, 190, 40, 4, lines[i]);
            const float x = 36.5f, w = 260;
            float h = 59, top = 214, step = 70;
            if (LanSession.HasLastRoom)
            {   // one more on top: the others stand closer
                ReturnButton(x, 200, w, 68);
                h = 51; top = 274; step = 57;
            }
            Button("单人游戏", x, top, w, OpenSolo, true, true, h, 23);
            Button("局域网合作", x, top + step, w, Browse, false, true, h, 23);
            Button("游戏设置", x, top + 2 * step, w, OpenSettings, false, true, h, 23);
            Button("图鉴", x, top + 3 * step, w, OpenFieldGuide, false, true, h, 23);
            float foot = LanSession.HasLastRoom ? 516 : 512;
            Button("更新内容", x, foot, 127, () => { listPage = 0; Show(Page.Updates); }, false, true, 48, 17);
            Button("退出游戏", x + 133, foot, 127, Application.Quit, false, true, 48, 17);
            // which package this is: version, CI build number and day, so a new download is easy to tell apart
            if (HasNews) Button("新版 " + GameUpdate.News.version, x, foot + 54, w, OpenFresh, true, true, 44, 19).GetComponentInChildren<Text>().color = Gold;
            Label(panel, BuildInfo.Line, 13, Muted, 20, HasNews ? foot + 101 : 580, 293, 24).alignment = TextAnchor.MiddleCenter;
        }

        void Numeral(float x, float y)
        {
            for (int shade = 1; shade >= 0; shade--)   // its shadow first, then the strokes
            {
                var colour = shade == 1 ? new Color(0, 0, 0, .7f) : Cream;
                float d = shade * 2.5f;
                Rule(panel, x + d, y + d, 18, 5, colour); Rule(panel, x + 6 + d, y + 5 + d, 6, 27, colour); Rule(panel, x + d, y + 32 + d, 18, 5, colour);
            }
        }

        void PauseMenu()
        {
            var top = Button("回到游戏", 34, 128, 522, () => Show(Page.Playing), true, true, 58, 22);
            var entries = new List<Button>();
            void Entry(string name, Action action, bool enabled = true)
            {
                int n = entries.Count;
                entries.Add(Button(name, 34 + n % 2 * 265, 206 + n / 2 * 70, 257, action, false, enabled, 54, 20));
            }
            var level = FindAnyObjectByType<LevelDirector>();
            var localLevel = LanSession.Active ? null : level;
            // a run opens 研习 once the room is clear; in the camp trial 技能配置 picks the main route on keys 7-9
            pauseStudyReady = StudyReady;
            if (LocalGrowth != null) Entry("研习", OpenStudy, pauseStudyReady);   // grey only while the hero is down or a story page is up
            else if (LocalStudyHero() >= 0) Entry("技能配置", () => OpenSkillTree(LocalStudyHero()));
            if (LocalGear != null) Entry("装备", OpenGear);
            if (level && level.CampaignMode && CampPractice == null) Entry("战役路线", () => Show(Page.RouteMap));
            if (localLevel && localLevel.CanManageSoloParty) Entry("队伍管理", () => BeginPartyMenu(localLevel));
            Entry("游戏设置", OpenSettings);
            Entry("图鉴", OpenFieldGuide);
            var leave = Button(LanSession.IsHost ? "关闭房间并回到大厅" : "返回主菜单", 34, 440, 522, AskToLeave, false, true, 54, 20);
            // up and down go row by row (the automatic pick skips a row whose near button is greyed)
            Button InRow(int row, int column)
            {
                if (row < 0) return top;
                if (row * 2 >= entries.Count) return leave;
                for (int c = 0; c < 2; c++)
                {
                    int i = row * 2 + (column + c) % 2;
                    if (i < entries.Count && entries[i].interactable) return entries[i];
                }
                return null;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                int other = i ^ 1;
                var beside = other < entries.Count && entries[other].interactable ? entries[other] : null;
                entries[i].navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = InRow(i / 2 - 1, i % 2) ?? top,
                    selectOnDown = InRow(i / 2 + 1, i % 2) ?? leave, selectOnLeft = beside, selectOnRight = beside };
            }
            top.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = InRow(0, 0) ?? leave };
            leave.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = InRow((entries.Count - 1) / 2, 0) ?? top };
        }

        /// A solo run was left unfinished (主创 12-20: 「下次要么选择继续游戏，要么选择重新开始」).
        static bool SoloRunWaits => CampaignState.HasSave && CampaignState.Current.HasRun;

        /// 单人游戏：有没打完的一局先选「继续游戏」或「重新开始」，没有就选角。
        void OpenSolo()
        {
            if (SoloRunWaits) Show(Page.SoloSave);
            else PickSoloHero();
        }

        void PickSoloHero()
        {
            soloChoice = CampaignState.HasSave ? Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1) : -1;
            Show(Page.Solo);
        }

        void SoloSave() => ResumeOrRestart(CampaignState.Current.AtRoomStart().Summary(), ContinueSolo,
            () => { CampaignState.GiveUpRun(); PickSoloHero(); }, () => Show(Page.Home));

        /// The page both kinds of save share: go on from the room, or lose this run and start at camp (asked once more).
        void ResumeOrRestart(string summary, Action resume, Action restart, Action back)
        {
            Label(panel, summary, 22, Cream, 34, 150, 520, 64);
            Button("继续游戏", 34, 240, 517, resume, true, true, 60, 22);
            Button("重新开始", 34, 316, 517, () => Ask("重新开始？", "这一局算失败，回营地，从第一章打。\n周目、营地和图鉴保留。", "重新开始", restart), false, true, 60, 22);
            Button("返回", 34, 492, 95, back);
        }

        string PlayerName()
        {
            string value = string.IsNullOrWhiteSpace(nickname) ? "玩家" : nickname.Trim();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (NameForChecks != null) return value;   // the player's own name on this machine stays as it is
#endif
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
            if (LanSession.Host(PlayerName(), saved, RoomPort)) { LanChat.Clear(); Show(Page.Room); }
            else { notice = LanSession.Status; LanProgress.Leave(); }
        }

        void Join(string ip, ushort port)
        {
            if (LanSession.Connecting) return;
            notice = ""; LanChat.Clear(); joining = ip = (ip ?? "").Trim();
            LanSession.Join(ip, PlayerName(), port);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static string NameForChecks;
        internal static ushort PortForChecks = 7777;
        internal static void RenameForChecks() { if (instance) instance.nickname = NameForChecks; }
        static ushort RoomPort => PortForChecks;
        /// A check keeps to its own two games: another room on the network is somebody's.
        static LanRoom[] RoomsAround => NameForChecks == null ? LanSession.Discovered : LanSession.Discovered.Where(r => r.port == PortForChecks).ToArray();
#else
        static LanRoom[] RoomsAround => LanSession.Discovered;
        const ushort RoomPort = 7777;
#endif

        internal static void StartSolo(int character) => EnterSolo(character, false);
        internal static void StartCampTrial(int character) => EnterSolo(character, true);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// UI review screenshots (UiShots): the P key during play.
        internal static void PressSkillsKeyForShots() { if (instance) instance.ToggleSkillsHotkey(); }
        /// 选角板 review: a room hosted with two saved teammates (offline) who already took 巴克 and 热烈, and the host on
        /// 牛犀犀, so the board shows the others' seat tags. tools/unity exec ScholayGame.LanMenu.HostRoomForShots
        internal static void HostRoomForShots()
        {
            if (!instance || LanSession.Active) return;
            int Hero(string id) => CharacterDef.Roster.FindIndex(h => h.id == id);
            var saved = new[]
            {
                new LanSlot { seat = 0, character = Hero("rhino"), playerId = LanSession.LocalPlayerId, name = instance.PlayerName() },
                new LanSlot { seat = 1, character = Hero("gorilla"), playerId = "shots-seat-2", name = "阿强" },
                new LanSlot { seat = 2, character = Hero("zebra"), playerId = "shots-seat-3", name = "小美" },
            };
            if (LanSession.Host(instance.PlayerName(), saved)) instance.Show(Page.Room);
        }
        /// The checks (LevelAutopilot.Devices, 5d): the 游戏菜单 page, or back to play.
        internal static void ShowPauseForChecks(bool open) { if (instance) instance.Show(open ? Page.Pause : Page.Playing); }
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
            LanChat.Clear();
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
                RunData.Load(CampaignState.Current.wallet);
                CampaignState.Current.Save();
            }
            if (instance) instance.Show(Page.Playing);
            LoadingScreen.Load(() => SceneManager.LoadScene(GameScene));
        }

        /// 继续游戏: straight into the room the run stands in, with its own hero.
        internal static void ContinueSolo()
        {
            if (SceneManager.GetActiveScene().name != LobbyScene || LanSession.Active) return;
            CampaignState.ContinueSolo();
            int hero = Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1);
            if (!DeveloperSkillAccess.Enabled) LanProgress.SetStudyRoutes(hero, LanProgress.StudyChoice(hero));
            LanSession.ClearLobbyStatus();
            if (instance) { instance.practice = null; instance.notice = ""; instance.Show(Page.Playing); }
            LoadingScreen.Load(() => SceneManager.LoadScene(GameScene));
        }

        internal static void LeaveCampPractice()
        {
            if (CampPractice != null) instance.ExitGame();
        }

        /// Leaving a co-op run is asked about first, with what it costs (主创 2026-12-25). Losing the connection costs nothing.
        void AskToLeave()
        {
            if (!LanSession.InGame) { ClimbOut(); return; }
            bool run = LanProgress.InRunNow;
            if (LanSession.IsHost) Ask("关掉房间？", "队友也会断开。这一局留在存档里，下次用「继续存档」接着打。", "关掉房间", ClimbOut);
            else if (run) Ask("退出这一局？", "退出就算放弃这一局：装备、学会的招和经费都没了，\n队伍回到营地以前进不来。", "放弃并退出", ClimbOut);
            else Ask("退出房间？", "现在在营地，退出不会丢东西。", "退出", ClimbOut);
        }

        float climbOutAt;   // the party is on the ladder out; the game goes back to the lobby then
        /// The pause page's way out: in a room of the run the heroes climb the ladder first (主创 12-20). Pressed again
        /// on the way up, it goes at once.
        void ClimbOut()
        {
            float wait = climbOutAt > 0f ? 0f : LanSession.Active ? LanWorld.ClimbOut() : SoloClimbOut();
            if (wait <= 0f) { ExitGame(); return; }
            climbOutAt = Time.unscaledTime + wait;
            Show(Page.Playing);
        }
        static float SoloClimbOut()
        {
            var level = FindAnyObjectByType<LevelDirector>();
            return level && level.CanClimbOut && level.Player && level.Player.IsAlive && !SkyLift.Holding(level.Player) ? level.ClimbAway() : 0f;
        }
        internal static void AskToLeaveForChecks() { if (instance) { instance.Show(Page.Pause); instance.AskToLeave(); } }
        internal static void ClimbOutForChecks() { if (instance) instance.ClimbOut(); }

        void ExitGame()
        {
            climbOutAt = 0f;
            if (LanSession.Active) LanSession.Leave();
            notice = ""; returnPending = true;
        }
    }
}
