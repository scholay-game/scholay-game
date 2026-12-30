using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 打字聊天 (主创 2026-12-25): Enter opens the box in the bottom left corner, Enter sends, Enter on nothing or Esc shuts it. Sent lines
    /// stand there for some seconds and fade. Open, the last ten or so show and Up / Down / PageUp / PageDown / the wheel go back.
    /// In the room page Enter already confirms the hero under the focus, so there T (or a click on the box) opens it.
    public sealed partial class LanMenu
    {
        const float ChatWidth = 470, ChatRows = 236, ChatEntry = 44, ChatStays = 9f, ChatFades = 1.5f;
        const int ChatFont = 17, ChatClosedLines = 6;

        Canvas chatCanvas;
        RectTransform chatRoot, chatView, chatContent;
        GameObject chatFrame, chatOpener;
        ChatField chatField;
        Text chatCount;
        readonly List<(LanChatLine line, CanvasGroup group, float top, float height)> chatRows = new();
        bool chatOpen, chatPaused;
        int chatClosedFrame = -10, chatDrawn = -1;
        float chatSpeed = 1, chatScroll, chatHeight;
        string chatDrawnState;

        /// Somebody is typing: no key goes anywhere else.
        internal static bool Typing => instance && instance.chatOpen;
        /// Typing, or the key that shut the box is still this frame's.
        static bool ChatHasKeys => instance && (instance.chatOpen || Time.frameCount <= instance.chatClosedFrame + 1);

        bool ChatShows => page is Page.Playing or Page.Room or Page.Link;

        /// Enter is free here: in play, and not while a story, the scope or the flight waits for it.
        bool ChatMayOpen()
        {
            if (chatOpen || Time.frameCount <= chatClosedFrame + 1 || question != null || LoadingScreen.Dark) return false;
            if (page == Page.Room) return LanSession.Active;
            return page == Page.Playing && !BlocksInput && growthLevel && !(growthLevel.Story && growthLevel.Story.Showing) && !LanWorld.StoryVisible &&
                !MazeMiniMap.Steering && !CampFlight.Running;
        }

        void SyncChat()
        {
            LanChat.Tick();
            if (chatOpen && !ChatShows) CloseChat(false);
            if (chatOpen && TouchPad.Back) CloseChat(false);
            var kb = Keyboard.current;
            bool asked = kb != null && (page == Page.Room ? kb.tKey.wasPressedThisFrame : kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
            if ((asked || TouchPad.Chats) && ChatMayOpen()) OpenChat();
            // shut without a key, or the key's release never came (the window lost the focus)
            if (chatLingers && Time.unscaledTime > chatClosedAt + (chatKeyDown ? 5f : .2f)) chatLingers = false;
            if (!chatCanvas && (chatOpen || LanChat.Lines.Count > 0 || page == Page.Room)) BuildChat();
            if (!chatCanvas) return;
            chatCanvas.enabled = ChatShows;
            if (!ChatShows) return;
            if (chatOpen)
            {
                // a click beside it, or a page drawn anew underneath, took the focus: take it back
                var events = EventSystem.current;
                if (events && (events.currentSelectedGameObject != chatField.gameObject || !chatField.isFocused)) chatField.TakeFocus();
                float wheel = Mouse.current?.scroll.ReadValue().y ?? 0f;
                if (wheel != 0f) ScrollChat(Mathf.Sign(wheel) * 48);
                int left = LanChat.Longest - chatField.text.Length;
                chatCount.text = left <= 20 ? left.ToString() : "";
                chatField.PumpForChecks();
            }
            DrawChat();
        }

        void OpenChat()
        {
            if (!chatCanvas) BuildChat();
            chatOpen = true; chatScroll = 0;
            if (!LanSession.Active && page == Page.Playing) { chatPaused = true; chatSpeed = Time.timeScale; Time.timeScale = 0; }   // solo stands still, as under the skill board
            HoldKeys(true);
            chatField.Begin();
        }

        void CloseChat(bool send)
        {
            if (!chatOpen) return;
            string text = chatField.text;
            chatOpen = false; chatClosedFrame = Time.frameCount; chatScroll = 0;
            chatField.End();
            if (chatPaused) { chatPaused = false; Time.timeScale = chatSpeed; }
            LetKeysGo();
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            if (canvas && canvas.enabled && panel) RestoreFocus();
            if (!send) return;
            int hero = CampPractice != null ? CampPractice.soloCharacter : CampaignState.Current.soloCharacter;
            LanChat.Say(text, PlayerPrefs.GetString("lan.nickname", nickname), hero);
            if (LanChat.Lines.Count > 0 && LanChat.Lines[^1].mine && LanChat.Lines[^1].noted) TouchPad.Noted();
        }

        // ------------------------------------------------------------------ the keys
        // The game reads the keyboard in some thirty places. While somebody types, the keyboard's events are taken out before any of them
        // sees one; the text field has its own way to the letters (the window's events), which this does not touch. After the box is shut
        // the keys stay away until Enter and Esc are up again, so the press that shut it does nothing else.
        bool chatHeld, chatLingers, chatKeyDown;   // chatKeyDown: Enter or Esc, as the keyboard last said
        float chatClosedAt;

        void HoldKeys(bool hold)
        {
            chatLingers = chatKeyDown = false;
            if (hold)
                foreach (var device in InputSystem.devices)
                    if (device is Keyboard) InputSystem.ResetDevice(device);   // what was held down is let go
            if (hold == chatHeld) return;
            chatHeld = hold;
            if (hold) InputSystem.onEvent += TakeKeys; else InputSystem.onEvent -= TakeKeys;
        }
        void LetKeysGo() { chatLingers = true; chatClosedAt = Time.unscaledTime; }

        void TakeKeys(InputEventPtr e, InputDevice device)
        {
            if (device is not Keyboard kb) return;
            if (!chatOpen && !chatLingers) return;
            if (e.IsA<StateEvent>() || e.IsA<DeltaStateEvent>())
            {
                bool was = chatKeyDown;
                chatKeyDown = Down(kb.enterKey) || Down(kb.numpadEnterKey) || Down(kb.escapeKey);
                if (!chatOpen && was && !chatKeyDown) { chatLingers = false; return; }
            }
            e.handled = true;
            bool Down(UnityEngine.InputSystem.Controls.ButtonControl key) => key.ReadValueFromEvent(e, out float v) && v > .5f;
        }

        // ------------------------------------------------------------------ the box
        void BuildChat()
        {
            var root = new GameObject("聊天", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            chatCanvas = root.GetComponent<Canvas>();
            chatCanvas.renderMode = RenderMode.ScreenSpaceOverlay; chatCanvas.sortingOrder = 950;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            chatRoot = Box(root.transform, "聊天框", 0, 0, ChatWidth, ChatRows + ChatEntry + 34);

            chatFrame = Box(chatRoot, "底", 0, 0, 1, 1).gameObject;
            Stretch((RectTransform)chatFrame.transform);
            var fill = chatFrame.AddComponent<Image>(); fill.color = new Color32(27, 24, 20, 205);
            var edge = Box(chatFrame.transform, "石框", 0, 0, 1, 1); Stretch(edge);
            edge.offsetMin = new Vector2(-7, -7); edge.offsetMax = new Vector2(7, 7);
            var stone = edge.gameObject.AddComponent<Image>();
            stone.sprite = GameSprites.Get("selui-slab"); stone.type = Image.Type.Sliced; stone.fillCenter = false; stone.pixelsPerUnitMultiplier = 2.4f;
            stone.raycastTarget = false; stone.enabled = stone.sprite; stone.color = new Color(1, 1, 1, .92f);

            chatView = Box(chatRoot, "说过的话", 14, 12, ChatWidth - 28, ChatRows);
            chatView.gameObject.AddComponent<RectMask2D>();
            chatContent = Box(chatView, "内容", 0, 0, ChatWidth - 28, ChatRows);

            var entry = Box(chatRoot, "输入", 14, ChatRows + 20, ChatWidth - 28, ChatEntry - 6);
            var row = entry.gameObject.AddComponent<Image>(); row.color = new Color32(14, 13, 11, 235);
            Rule(entry, 0, ChatEntry - 8, ChatWidth - 28, 2, new Color32(125, 106, 76, 255));
            var typed = Label(entry, "", 18, Cream, 12, 0, ChatWidth - 90, ChatEntry - 6);
            chatCount = Label(entry, "", 15, Muted, ChatWidth - 74, 0, 34, ChatEntry - 6);
            chatCount.alignment = TextAnchor.MiddleRight;
            chatField = entry.gameObject.AddComponent<ChatField>();
            chatField.targetGraphic = row; chatField.transition = Selectable.Transition.None;
            chatField.navigation = new Navigation { mode = Navigation.Mode.None };
            chatField.textComponent = typed; chatField.characterLimit = LanChat.Longest;
            chatField.customCaretColor = true; chatField.caretColor = Gold; chatField.caretWidth = 2;
            chatField.selectionColor = new Color32(125, 98, 52, 190);
            // a phone's keyboard shows a pinyin word in the making with its own spaces: taking them out would break the word off (LanChat.Clean does it on sending)
            if (!TouchScreenKeyboard.isSupported) chatField.onValidateInput = (_, _, c) => LanChat.Drawable(c) ? c : '\0';
            chatField.Done = CloseChat; chatField.Scroll = ScrollChat;

            chatOpener = Box(chatRoot, "打字", 0, ChatRows + 22, 118, 40).gameObject;
            var plate = chatOpener.AddComponent<Image>(); Framed(plate, "selui-btn");
            var press = chatOpener.AddComponent<Button>(); press.targetGraphic = plate; press.navigation = new Navigation { mode = Navigation.Mode.None };
            press.onClick.AddListener(() => { if (ChatMayOpen()) OpenChat(); });
            bool finger = PadInHand.Touch;   // no key to name
            var key = Art(chatOpener.transform, "selui-key", 16, 8, 27, 24);
            key.gameObject.SetActive(!finger);
            Label(key.transform, "T", 14, BoardWhite, 0, 0, 27, 19, true).alignment = TextAnchor.MiddleCenter;
            var word = Label(chatOpener.transform, "打字", 17, Cream, finger ? 0 : 50, 0, finger ? 118 : 60, 40);
            if (finger) word.alignment = TextAnchor.MiddleCenter;
            chatDrawn = -1; chatLaid = ChatRows;
        }

        void ScrollChat(float by) => chatScroll = Mathf.Clamp(chatScroll + by, 0, Mathf.Max(0, chatHeight - Rows));

        void DrawChat()
        {
            bool room = page == Page.Room;
            // in the room page the bar along the bottom has the heroes' names: the box stands above it
            LayChat(room);
            if (chatFrame.activeSelf != chatOpen) chatFrame.SetActive(chatOpen);
            if (chatField.gameObject.activeSelf != chatOpen) chatField.gameObject.SetActive(chatOpen);
            if (chatOpener.activeSelf != (room && !chatOpen)) chatOpener.SetActive(room && !chatOpen);
            // a line on its way for too long says so
            string state = "";
            foreach (var line in LanChat.Lines) if (line.pending) state += line.Unsent ? "u" : "p";
            if (chatDrawn != LanChat.Version || state != chatDrawnState)
            {
                bool below = chatScroll > 0; float before = chatHeight;
                chatDrawn = LanChat.Version; chatDrawnState = state;
                FillChat();
                if (below) ScrollChat(chatHeight - before);   // reading further up: stay there
            }
            chatContent.anchoredPosition = new Vector2(0, chatHeight - Rows - chatScroll);
            for (int i = 0; i < chatRows.Count; i++)
            {
                var (line, group, _, _) = chatRows[i];
                if (!chatOpen) line.seen += Time.unscaledDeltaTime;
                float fade = Mathf.Clamp01((ChatStays + ChatFades - line.seen) / ChatFades);
                if (line.Unsent) fade = 1;   // stays until it is out
                group.alpha = chatOpen ? 1 : i < chatRows.Count - ChatClosedLines ? 0 : fade;
            }
        }

        const float ChatRoomBottom = 298;

        /// On a phone the system's keyboard, with the line it types on, takes the lower two thirds: the box is lower and stands at the top,
        /// right of the health bar. Shut, the lines stand under that bar, clear of the stick.
        static float Rows => PadInHand.Touch ? 150 : ChatRows;
        float chatLaid = ChatRows;

        void LayChat(bool room)
        {
            float rows = Rows;
            if (chatLaid != rows)
            {
                chatLaid = rows;
                chatRoot.sizeDelta = new Vector2(ChatWidth, rows + ChatEntry + 34);
                chatView.sizeDelta = new Vector2(ChatWidth - 28, rows);
                ((RectTransform)chatField.transform).anchoredPosition = new Vector2(14, -rows - 20);
                ((RectTransform)chatOpener.transform).anchoredPosition = new Vector2(0, -rows - 22);
                ScrollChat(0);
            }
            float left = Mathf.Max(24, Screen.safeArea.xMin / chatCanvas.scaleFactor + 8);
            bool top = PadInHand.Touch && (chatOpen || !room);
            chatRoot.anchorMin = chatRoot.anchorMax = chatRoot.pivot = new Vector2(0, top ? 1 : 0);
            float hud = (((RectTransform)chatCanvas.transform).rect.width - 1280) / 2;   // the health bar keeps to the 16:9 picture
            chatRoot.anchoredPosition = !top ? new Vector2(left, room ? ChatRoomBottom : 22) : chatOpen ? new Vector2(hud + 210, -10) : new Vector2(Mathf.Max(left, hud + 16), -76);
        }

        /// A line breaks at its spaces first, and Chinese has none: 「按 F 没反应…」 would break after the F with half the line empty. A space
        /// beside a Chinese character holds, one between English words breaks.
        static string Unbroken(string text)
        {
            var letters = text.ToCharArray();
            for (int i = 0; i < letters.Length; i++)
                if (letters[i] == ' ' && (i > 0 && letters[i - 1] > '\u2000' || i + 1 < letters.Length && letters[i + 1] > '\u2000')) letters[i] = '\u00A0';
            return new string(letters);
        }

        void FillChat()
        {
            foreach (Transform child in chatContent) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            chatRows.Clear();
            float top = 0, width = ChatWidth - 28;
            foreach (var line in LanChat.Lines)
            {
                bool unsent = line.Unsent;
                string called = line.name.Replace(' ', '\u00A0') + "：";
                var row = Box(chatContent, "一句", 0, top, width, 24);
                var group = row.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false;
                var shade = row.gameObject.AddComponent<Image>(); shade.color = new Color32(16, 15, 12, 120); shade.raycastTarget = false;
                var words = Label(row, called + Unbroken(line.text), ChatFont, unsent ? Muted : Cream, 8, 1, width - 16, 24);
                words.alignment = TextAnchor.UpperLeft; words.horizontalOverflow = HorizontalWrapMode.Wrap; words.verticalOverflow = VerticalWrapMode.Overflow;
                float height = Mathf.Ceil(words.preferredHeight) + 3;
                // the name once more over itself in its hero's colour: names and words are the players', so no markup is read in them
                var name = Label(row, called, ChatFont, HeroColor(line.character), 8, 1, width - 16, 24);
                name.alignment = TextAnchor.UpperLeft; name.horizontalOverflow = HorizontalWrapMode.Wrap; name.verticalOverflow = VerticalWrapMode.Overflow;
                if (unsent)
                {
                    var note = Label(row, "没发出去，连上了再发", 14, Amber, 8, height - 2, width - 16, 20);
                    note.name = "没发出去";
                    height += 20;
                }
                else if (line.mine && !LanSession.Active)
                {   // alone it is a note to us: whether it was taken down (主创 12-28)
                    var note = Label(row, line.noted ? "记下了" : "没记下：设置里的「游玩记录」关着", 14, line.noted ? Gold : Amber, 8, height - 2, width - 16, 20);
                    note.name = "记下了";
                    height += 20;
                }
                row.sizeDelta = new Vector2(width, height);
                chatRows.Add((line, group, top, height));
                top += height + 2;
            }
            chatHeight = top;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// The checks join by the session alone, with the home page still up.
        internal static void RoomPageForChecks() { if (instance && instance.page != Page.Room && LanSession.Active && !LanSession.InGame) instance.Show(Page.Room); }
        internal static string ChatTextForChecks => instance && instance.chatField ? instance.chatField.text : "";
        internal static void ChatScrollForChecks(float by) { if (instance && instance.chatOpen) instance.ScrollChat(by); }
#endif
    }

    /// The box one types in. Unity's own field sends on every Enter; here Enter, Esc and Space that belong to an input method (拼音)
    /// choosing its word are left to it: nothing is sent while a word is being put together, nor in the two frames after it.
    sealed class ChatField : InputField
    {
        internal Action<bool> Done;
        internal Action<float> Scroll;
        Event next = new Event();
        int composedFrame = -10, begunFrame;
        bool enterHeld, toEnd;

        internal void Begin()
        {
            gameObject.SetActive(true);
            text = ""; begunFrame = Time.frameCount; enterHeld = true; composedFrame = -10;
            TakeFocus();
        }
        internal void End() { DeactivateInputField(); text = ""; }

        internal void TakeFocus() { Select(); ActivateInputField(); toEnd = true; }

        protected override void LateUpdate()
        {
            // a phone: its own keyboard was put away. 完成 sends, anything else (its hide key, a tap beside it) throws the line away.
            if (m_Keyboard != null && m_Keyboard.status != TouchScreenKeyboard.Status.Visible)
            {
                bool send = m_Keyboard.status == TouchScreenKeyboard.Status.Done;
                if (send) text = m_Keyboard.text;
                Done?.Invoke(send);
                return;
            }
            base.LateUpdate();
            if (toEnd && isFocused) { toEnd = false; MoveTextEnd(false); }   // taking the focus selects everything
        }

        public override void OnUpdateSelected(BaseEventData data)
        {
            if (!isFocused) return;
            Pump();
            data.Use();
        }

        void Pump()
        {
            bool composing = Composition.Length > 0;
            if (composing) composedFrame = Time.frameCount;
            bool method = composing || Time.frameCount - composedFrame <= 2;
            if (enterHeld && Time.frameCount > begunFrame + 1) enterHeld = Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter);
            bool any = false;
            while (Pop())
            {
                if (next.rawType == EventType.KeyDown)
                {
                    any = true;
                    if (Key(next, composing, method)) { while (Pop()) { } return; }
                }
                else if (next.type is EventType.ValidateCommand or EventType.ExecuteCommand && next.commandName == "SelectAll") { SelectAll(); any = true; }
            }
            if (any || method) UpdateLabel();
        }

        /// True: this key ended the typing.
        bool Key(Event e, bool composing, bool method)
        {
            bool enter = e.keyCode is KeyCode.Return or KeyCode.KeypadEnter || e.character is '\n' or '\r' or (char)3;
            if (enter)
            {
                if (method || enterHeld) return false;
                Done?.Invoke(true); return true;
            }
            if (e.keyCode == KeyCode.Escape)
            {
                if (method) return false;
                Done?.Invoke(false); return true;
            }
            if (e.keyCode == KeyCode.Tab || e.character == '\t') return false;
            if (method && (e.keyCode == KeyCode.Space || e.character == ' ')) return false;
            if (composing && e.character == 0) return false;   // arrows and backspace go to the list of words
            if (method && e.character == 0 && e.modifiers == EventModifiers.None) return false;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow: Scroll?.Invoke(26); return false;
                case KeyCode.DownArrow: Scroll?.Invoke(-26); return false;
                case KeyCode.PageUp: Scroll?.Invoke(200); return false;
                case KeyCode.PageDown: Scroll?.Invoke(-200); return false;
            }
            ProcessEvent(e);
            return false;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// The checks type here: the word an input method is putting together, and keys as the window would send them.
        internal static string TestComposition;
        internal static readonly Queue<Event> TestKeys = new();
        static string Composition => TestComposition ?? Input.compositionString;
        bool Pop()
        {
            if (TestKeys.Count > 0) { next = new Event(TestKeys.Dequeue()); return true; }
            return Event.PopEvent(next);
        }
        internal void PumpForChecks() { if (isFocused && (TestKeys.Count > 0 || TestComposition != null)) Pump(); }
#else
        static string Composition => Input.compositionString;
        bool Pop() => Event.PopEvent(next);
        internal void PumpForChecks() { }
#endif
    }
}
