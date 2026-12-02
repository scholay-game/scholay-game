using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Plays the story script (StoryScript) on the HUD canvas.
    /// Cards: the shot's panel full screen and up to three lines under it, each with its speaker's face and name.
    /// Dialogue (interlude rooms, fights): one line at a time in a box along the bottom, the room still in view.
    /// Steps queue up: a page waits for J / Enter / Space / A; an action (a fade, darts, a room change) runs and holds
    /// the screen for a moment. While anything is queued the player's input is off and enemies stand still.
    /// In co-op the host plays it and every seat confirms a page (LanWorld.StoryTick); guests draw the host's page from
    /// their own copy of the script (ShowRemote), so only the page key travels.
    public class StoryCard : MonoBehaviour
    {
        public static float AutoAdvanceSeconds;   // > 0: pages turn themselves (automated playtests)
        /// Every page key and action shown since the last reset, in order (playtests read it).
        internal static readonly List<string> Log = new List<string>();

        public bool Showing => steps.Count > 0;
        /// Steps finished, pages and actions alike (LAN numbers what it waits on with this).
        public int Shown { get; private set; }
        internal StoryPage CurrentPage => Showing ? steps.Peek().page : null;
        internal float FadeAlpha => fade ? fade.color.a : 0f;

        sealed class Step { public StoryPage page; public Action run; public float hold; public string label; public bool started; }
        readonly Queue<Step> steps = new Queue<Step>();

        GameAssets assets;
        PlayerController player;
        GameObject root, cardGroup, dialogueGroup, placeholder;
        Image dim, panel, face, fade;
        RawImage backdrop;
        RenderTexture[] blur;
        readonly Image[] chips = new Image[StoryPage.CardLines];
        readonly Text[] rows = new Text[StoryPage.CardLines];
        Text kicker, title, placeholderText, speakerName, words, hint, waiting;
        float shownFor, fadeFrom, fadeTo, fadeTime, fadeLength;
        bool locked, aiWasPaused;
        string remoteKey;

        const string Gold = "#ECB828", Teal = "#7FE0C8", Muted = "#ACA692", Soft = "#CFC8AF";

        // the card's art at its own pixel size (1280x720 panels), and the rows of lines under it
        static readonly Vector2 PanelAt = new Vector2(320, -28), PanelSize = new Vector2(1280, 720);
        static float RowY(int i) => -852 - i * 72;
        static readonly Color CardBlack = new Color(.03f, .035f, .03f, 1f), BackdropTint = new Color(.42f, .42f, .42f, 1f);
        // the blurred backdrop: the art shrunk in steps and grown back in steps (each one bilinear), which reads as a
        // soft blur without the blocky look of stretching a few pixels over the whole screen at once
        static readonly Vector2Int[] BlurSteps =
        {
            new Vector2Int(320, 180), new Vector2Int(80, 45), new Vector2Int(40, 22), new Vector2Int(160, 90), new Vector2Int(640, 360)
        };

        public void Init(GameAssets a, PlayerController p)
        {
            assets = a; player = p;
            if (p && p.Level) p.Level.PracticeHeroChanged += SetPlayer;
            var font = UiSkin.GameFont ? UiSkin.GameFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            root = Rect("StoryCard", transform, Vector2.zero, Vector2.zero, true);
            dim = root.AddComponent<Image>();
            dim.color = new Color(0.05f, 0.06f, 0.05f, 0.9f);
            dim.raycastTarget = false;

            // card: the shot's art at its own size over a blurred, darkened copy of itself that fills the screen (no empty
            // sides, nothing of the room showing through); under it the kicker, the title and up to three lines
            cardGroup = Rect("Card", root.transform, Vector2.zero, Vector2.zero, true);
            backdrop = Rect("Backdrop", cardGroup.transform, Vector2.zero, Vector2.zero, true).AddComponent<RawImage>();
            backdrop.raycastTarget = false;
            Overscan(backdrop.rectTransform, true);
            Shade(cardGroup.transform, "Left shade", new Vector2(0, 0), false);
            Shade(cardGroup.transform, "Right shade", new Vector2(1920, 0), true);
            panel = NewImage("Panel", cardGroup.transform, PanelAt, PanelSize);
            panel.preserveAspect = true;
            var drop = panel.gameObject.AddComponent<Shadow>();
            drop.effectColor = new Color(0, 0, 0, .6f);
            drop.effectDistance = new Vector2(0, -10);
            placeholder = Rect("Placeholder", cardGroup.transform, PanelAt, PanelSize);
            var slot = placeholder.AddComponent<Image>();
            UiSkin.Apply(slot, UiSkin.Look.Slot).color = UiSkin.SlotFill;
            slot.raycastTarget = false;
            placeholderText = NewText("Shot", placeholder.transform, font, new Vector2(120, -190), new Vector2(1040, 340), 30,
                                      FontStyle.Normal, UiSkin.InkDim);
            placeholderText.alignment = TextAnchor.MiddleCenter;
            var pending = NewText("Pending", placeholder.transform, font, new Vector2(26, -668), new Vector2(400, 36), 20,
                                  FontStyle.Normal, new Color32(120, 114, 98, 255));
            pending.text = "插图待补";
            kicker = NewText("Kicker", cardGroup.transform, font, new Vector2(PanelAt.x, -760), new Vector2(PanelSize.x, 30), 21,
                             FontStyle.Normal, UiSkin.Accent);
            title = NewText("Title", cardGroup.transform, font, new Vector2(PanelAt.x, -786), new Vector2(PanelSize.x, 56), 40,
                            FontStyle.Bold, UiSkin.Ink);
            for (int i = 0; i < rows.Length; i++)
            {
                chips[i] = NewImage("Face" + i, cardGroup.transform, new Vector2(PanelAt.x, RowY(i)), new Vector2(60, 60));
                chips[i].preserveAspect = true;
                rows[i] = NewText("Line" + i, cardGroup.transform, font, new Vector2(PanelAt.x + 76, RowY(i)),
                                  new Vector2(PanelSize.x - 76, 70), 29, FontStyle.Normal, UiSkin.Ink);
                rows[i].supportRichText = true;
                rows[i].lineSpacing = 1.1f;
            }

            // dialogue: a box along the bottom edge, below the floor, so whoever is talking stays in view. An opaque strip
            // under it, down to the bottom of the screen, hides the HUD's control hints and room line (input is locked
            // while it shows)
            dialogueGroup = Rect("Dialogue", root.transform, new Vector2(0, -896), new Vector2(1920, 184));
            var strip = Rect("Underlay", dialogueGroup.transform, Vector2.zero, Vector2.zero, true).AddComponent<Image>();
            strip.color = new Color32(10, 12, 10, 255);
            strip.raycastTarget = false;
            Overscan(strip.rectTransform, false);
            UiSkin.Apply(NewImage("Box", dialogueGroup.transform, new Vector2(40, -8), new Vector2(1840, 168)), UiSkin.Look.Panel)
                .color = UiSkin.PanelFill;
            face = NewImage("Face", dialogueGroup.transform, new Vector2(56, -24), new Vector2(136, 136));
            face.preserveAspect = true;
            speakerName = NewText("Name", dialogueGroup.transform, font, new Vector2(212, -22), new Vector2(600, 42), 30,
                                  FontStyle.Bold, UiSkin.Accent);
            words = NewText("Words", dialogueGroup.transform, font, new Vector2(212, -62), new Vector2(1420, 104), 32,
                            FontStyle.Normal, UiSkin.Ink);
            words.supportRichText = true;
            words.lineSpacing = 1.15f;

            hint = NewText("Hint", root.transform, font, Vector2.zero, new Vector2(400, 36), 22, FontStyle.Normal, UiSkin.InkDim);
            hint.alignment = TextAnchor.MiddleRight;
            waiting = NewText("Waiting", root.transform, font, Vector2.zero, new Vector2(900, 36), 22, FontStyle.Normal, UiSkin.InkDim);
            root.SetActive(false);

            // the fade covers the room and the HUD and outlives the story (a room change keeps it black until the reload)
            var veil = Rect("StoryFade", transform, Vector2.zero, Vector2.zero, true);
            Overscan((RectTransform)veil.transform, true);
            fade = veil.AddComponent<Image>();
            fade.color = new Color(0, 0, 0, 0);
            fade.raycastTarget = false;
            veil.transform.SetAsLastSibling();
        }

        void SetPlayer(PlayerController next) { player = next; }

        void OnDestroy()
        {
            if (player && player.Level) player.Level.PracticeHeroChanged -= SetPlayer;
            if (locked) Enemy.AiPaused = aiWasPaused;
            if (blur != null)
                foreach (var rt in blur) if (rt) { rt.Release(); Destroy(rt); }
        }

        // ------------------------------------------------------------------ queue

        /// Queue pages to read.
        public void Play(IEnumerable<StoryPage> pages)
        {
            foreach (var p in pages) if (p != null) steps.Enqueue(new Step { page = p });
            Kick();
        }

        /// Queue an action: it runs when the story reaches it, then holds the screen for `hold` seconds.
        public void Then(Action run, float hold = 0f, string label = null)
        {
            steps.Enqueue(new Step { run = run, hold = hold, label = label });
            Kick();
        }

        void Kick()
        {
            if (steps.Count == 0) return;
            if (!locked)
            {
                locked = true;
                aiWasPaused = Enemy.AiPaused;
                Enemy.AiPaused = true;
                if (player && !LanSession.Active) player.keyboardEnabled = false;
            }
            var step = steps.Peek();
            if (!step.started) Begin(step);
        }

        void Begin(Step step)
        {
            step.started = true;
            shownFor = 0;
            if (step.page != null)
            {
                Render(step.page);
                Log.Add(step.page.Key);
                return;
            }
            root.SetActive(false);
            if (!string.IsNullOrEmpty(step.label)) Log.Add("!" + step.label);
            step.run?.Invoke();
        }

        /// Confirm the page on screen (actions go on by themselves).
        internal void Advance()
        {
            if (steps.Count == 0 || steps.Peek().page == null) return;
            Finish();
        }

        /// Dev and tests: finish the step on screen whatever it is (an action not yet run runs now).
        internal void Skip()
        {
            if (steps.Count == 0) return;
            var step = steps.Peek();
            if (!step.started) Begin(step);
            Finish();
        }

        void Finish()
        {
            steps.Dequeue();
            Shown++;
            if (steps.Count > 0)
            {
                var next = steps.Peek();
                if (next.page != null) GameAudio.Play(GameAudio.Cue.UiPage);
                Begin(next);
                return;
            }
            root.SetActive(false);
            if (locked)
            {
                locked = false;
                Enemy.AiPaused = aiWasPaused;
                if (player && !LanSession.Active) player.keyboardEnabled = true;
            }
        }

        void Update()
        {
            TickFade();
            if (LanMenu.SoloPaused || steps.Count == 0) return;
            var step = steps.Peek();
            if (!step.started) Begin(step);
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);   // the first frame after a scene load can take a second
            if (step.page == null)
            {
                if ((step.hold -= dt) <= 0) Finish();
                return;
            }
            if (LanSession.Active) return;   // co-op: LanWorld.StoryTick turns the page once every seat confirmed
            shownFor += dt;
            if (shownFor < 0.35f) return;    // do not skip a page with the key press that opened the room
            var kb = Keyboard.current; var gp = Gamepad.current;
            bool next = (kb != null && (kb.jKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                        || (gp != null && gp.buttonSouth.wasPressedThisFrame)
                        || (AutoAdvanceSeconds > 0 && shownFor >= AutoAdvanceSeconds);
            if (next) Advance();
        }

        // ------------------------------------------------------------------ fade

        /// Darken (1) or clear (0) the whole screen over `seconds`.
        internal void FadeTo(float alpha, float seconds)
        {
            fadeFrom = FadeAlpha; fadeTo = alpha; fadeTime = 0; fadeLength = Mathf.Max(0.01f, seconds);
        }

        /// LAN guests follow the host's fade.
        internal void SetFade(float alpha)
        {
            fadeLength = 0;
            if (fade) fade.color = new Color(0, 0, 0, alpha);
        }

        void TickFade()
        {
            if (fadeLength <= 0 || !fade) return;
            fadeTime += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float t = Mathf.Clamp01(fadeTime / fadeLength);
            fade.color = new Color(0, 0, 0, Mathf.Lerp(fadeFrom, fadeTo, t * t * (3f - 2f * t)));
            if (t >= 1f) fadeLength = 0;
        }

        // ------------------------------------------------------------------ LAN guests

        /// Draw the host's page (null or empty: nothing on screen) and who the table still waits for.
        internal void ShowRemote(string key, string waitingFor)
        {
            if (key != remoteKey)
            {
                remoteKey = key;
                var page = StoryPage.FromKey(key);
                if (page != null) Render(page);
                else root.SetActive(false);
            }
            if (root.activeSelf) waiting.text = string.IsNullOrEmpty(waitingFor) ? "" : "等待：" + waitingFor;
        }

        /// The host shows who has not confirmed yet.
        internal void SetWaiting(string waitingFor)
        {
            if (waiting && root && root.activeSelf) waiting.text = string.IsNullOrEmpty(waitingFor) ? "" : "等待：" + waitingFor;
        }

        // ------------------------------------------------------------------ drawing

        void Render(StoryPage page)
        {
            root.SetActive(true);
            // over the rest of the HUD (the skill row and the route strip are built after the story); the fade sits just
            // under it, so a line can still be read over a darkened room
            if (fade) fade.transform.SetAsLastSibling();
            root.transform.SetAsLastSibling();
            if (page.achievement != null) StoryCollection.Unlock(page.achievement);
            waiting.text = "";
            hint.text = Gamepad.current != null ? "J / 回车 / A 继续" : "J / 回车 继续";
            if (page.IsCard) RenderCard(page);
            else RenderDialogue(page);
        }

        void RenderCard(StoryPage page)
        {
            cardGroup.SetActive(true);
            dialogueGroup.SetActive(false);
            dim.color = CardBlack;
            // on the title row, right-aligned with the art (the bottom-right corner belongs to DevMode's F1 label)
            Place(hint.rectTransform, new Vector2(PanelAt.x + PanelSize.x - 400, -796), new Vector2(400, 32));
            Place(waiting.rectTransform, new Vector2(PanelAt.x + 440, -796), new Vector2(420, 32));

            string panelId, desc;
            var lines = new List<StoryLine>();
            if (page.achievement != null)
            {
                var a = StoryScript.Main ? StoryScript.Main.Achievement(page.achievement) : null;
                panelId = a?.image; desc = a?.art ?? "";
                kicker.text = page.Kicker;
                title.text = a != null ? $"《{a.title}》" : page.achievement;
                if (a != null) lines.Add(new StoryLine { kind = "line", speaker = "narrator", text = $"「{a.text}」" });
            }
            else
            {
                var scene = page.Scene;
                var shot = page.Shot;
                panelId = shot?.panel; desc = shot?.desc ?? "";
                kicker.text = page.Kicker;
                title.text = page.Segment?.key == "wake" ? "醒来" : scene?.ShortTitle ?? page.sceneId;
                lines.AddRange(page.Lines());
            }
            var art = string.IsNullOrEmpty(panelId) ? null : GameSprites.Get(panelId);
            panel.sprite = art;
            panel.enabled = art;
            placeholder.SetActive(!art);
            placeholderText.text = desc;
            var blurred = Blurred(art);
            backdrop.texture = blurred;
            backdrop.color = blurred ? BackdropTint : CardBlack;

            for (int i = 0; i < rows.Length; i++)
            {
                var line = i < lines.Count ? lines[i] : null;
                rows[i].text = line == null ? "" : CardRow(line);
                var sprite = line == null ? null : Face(line);
                chips[i].sprite = sprite;
                chips[i].enabled = sprite;
                // narration and lines without a face start where the face would be
                Place(rows[i].rectTransform, new Vector2(PanelAt.x + (sprite ? 76 : 0), RowY(i)),
                      new Vector2(PanelSize.x - (sprite ? 76 : 0), 70));
            }
        }

        /// The art shrunk to a few pixels and grown back (BlurSteps): a soft blur of the same colours. Kept in this card's
        /// render textures (one card shows at a time).
        Texture Blurred(Sprite art)
        {
            if (!art) return null;
            if (blur == null)
            {
                blur = new RenderTexture[BlurSteps.Length];
                for (int i = 0; i < blur.Length; i++)
                    blur[i] = new RenderTexture(BlurSteps[i].x, BlurSteps[i].y, 0)
                        { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "StoryBlur" + i };
            }
            var tex = art.texture;
            var r = art.textureRect;
            var active = RenderTexture.active;
            Graphics.Blit(tex, blur[0], new Vector2(r.width / tex.width, r.height / tex.height),
                          new Vector2(r.x / tex.width, r.y / tex.height));
            for (int i = 1; i < blur.Length; i++) Graphics.Blit(blur[i - 1], blur[i]);
            RenderTexture.active = active;
            return blur[blur.Length - 1];
        }

        /// Let a full-screen layer reach past the 1920x1080 frame. On a screen taller or wider than 16:9 the HUD moves its
        /// edge rows (the skill row, the room line) out into the margin, and the card, the fade and the dialogue strip
        /// must still cover them. The dialogue strip only reaches sideways and down (`up` false).
        static void Overscan(RectTransform rt, bool up)
        {
            const float margin = 540;
            rt.offsetMin = new Vector2(-margin, -margin);
            rt.offsetMax = new Vector2(margin, up ? margin : 0);
        }

        /// A dark vignette down one side of the card, clearing towards the art (mirrored for the right side).
        static void Shade(Transform parent, string name, Vector2 topLeft, bool mirror)
        {
            var image = NewImage(name, parent, topLeft, new Vector2(PanelAt.x + 100, 1080));
            image.sprite = UiSkin.FadeSprite(UiSkin.Fade.FromLeft);
            image.color = new Color(0, 0, 0, .85f);
            if (mirror) image.rectTransform.localScale = new Vector3(-1, 1, 1);
        }

        void RenderDialogue(StoryPage page)
        {
            cardGroup.SetActive(false);
            dialogueGroup.SetActive(true);
            dim.color = new Color(0, 0, 0, 0.18f);
            // on the name row: the bottom-right corner belongs to DevMode's F1 label
            Place(hint.rectTransform, new Vector2(1440, -922), new Vector2(400, 32));
            Place(waiting.rectTransform, new Vector2(860, -922), new Vector2(560, 32));

            StoryLine line = null;
            foreach (var l in page.Lines()) { line = l; break; }
            var sprite = line == null ? null : Face(line);
            face.sprite = sprite;
            face.enabled = sprite;
            speakerName.text = line == null || line.IsNarration ? "" : line.name;
            words.text = line == null ? "" : line.IsStage ? $"<color={Muted}>（{line.text}）</color>"
                : line.speaker == "narrator" ? $"<color={Soft}>{line.text}</color>"
                : line.speaker == "log" ? $"<color={Teal}>{line.text}</color>" : line.text;
            bool faced = sprite;
            Place(speakerName.rectTransform, new Vector2(faced ? 212 : 76, -22), new Vector2(600, 42));
            Place(words.rectTransform, new Vector2(faced ? 212 : 76, string.IsNullOrEmpty(speakerName.text) ? -44 : -62),
                  new Vector2(faced ? 1420 : 1556, 104));
        }

        static string CardRow(StoryLine line)
        {
            if (line.IsStage) return $"<color={Muted}>（{line.text}）</color>";
            if (line.speaker == "narrator") return $"<color={Soft}>{line.text}</color>";
            if (string.IsNullOrEmpty(line.name)) return line.text;   // the meerkats: sounds, no name
            return $"<color={(line.speaker == "log" ? Teal : Gold)}>{line.name}</color>　{line.text}";
        }

        Sprite Face(StoryLine line)
        {
            if (line.IsNarration || string.IsNullOrEmpty(line.speaker) || line.speaker == "log" || !assets) return null;
            return assets.Portrait(line.speaker);
        }

        // ------------------------------------------------------------------ helpers

        static GameObject Rect(string name, Transform parent, Vector2 topLeft, Vector2 size, bool stretch = false)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            if (stretch) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
            else Place(rt, topLeft, size);
            return go;
        }

        static Image NewImage(string name, Transform parent, Vector2 topLeft, Vector2 size)
        {
            var image = Rect(name, parent, topLeft, size).AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        static Text NewText(string name, Transform parent, Font font, Vector2 topLeft, Vector2 size, int fontSize, FontStyle style, Color color)
        {
            var t = Rect(name, parent, topLeft, size).AddComponent<Text>();
            t.font = font; t.fontSize = fontSize; t.fontStyle = style; t.color = color;
            t.alignment = TextAnchor.UpperLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static void Place(RectTransform rt, Vector2 topLeft, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = topLeft;
            rt.sizeDelta = size;
        }
    }
}
