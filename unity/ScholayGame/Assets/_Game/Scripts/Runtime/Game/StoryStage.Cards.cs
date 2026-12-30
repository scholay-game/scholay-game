using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// What the story draws over the room: the speaker's card, the 示波器's knocks and broadcasts, the achievement, the ring
    /// of a skip, the fade.
    public sealed partial class StoryStage
    {
        GameObject root, lineCard, prizeCard, scope;
        RectTransform canvasRect, faceWindow, box, barTop, barBottom;
        Image face, prize, fade, ring;
        Text speakerName, words, hint, waiting, prizeTitle, prizeText;
        RawImage wave;
        Texture2D waveArt;
        float bars, knockAt, knockFor = -1f;
        bool knockFlat;

        const float FaceSide = 384f;

        void Draw()
        {
            canvasRect = (RectTransform)transform;
            var font = UiSkin.GameFont ? UiSkin.GameFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root = Rect("剧情", transform, Vector2.zero, new Vector2(1920, 1080));
            barTop = Bar("上边"); barBottom = Bar("下边");

            lineCard = Rect("台词", root.transform, Vector2.zero, new Vector2(1920, 1080));
            box = (RectTransform)Rect("石板", lineCard.transform, Vector2.zero, new Vector2(1440, 206)).transform;
            UiSkin.Apply(box.gameObject.AddComponent<Image>(), UiSkin.Look.Panel).color = UiSkin.PanelFill;
            faceWindow = (RectTransform)Rect("近景", lineCard.transform, Vector2.zero, new Vector2(FaceSide, FaceSide)).transform;
            faceWindow.gameObject.AddComponent<RectMask2D>();
            face = NewImage("脸", faceWindow, Vector2.zero, new Vector2(FaceSide, FaceSide));
            face.preserveAspect = true;
            speakerName = NewText("名字", lineCard.transform, font, Vector2.zero, new Vector2(600, 44), 30, FontStyle.Bold, UiSkin.Accent);
            words = NewText("话", lineCard.transform, font, Vector2.zero, new Vector2(1040, 126), 33, FontStyle.Normal, UiSkin.Ink);
            words.lineSpacing = 1.15f;

            prizeCard = Rect("成就", root.transform, Vector2.zero, new Vector2(1920, 1080));
            var dim = Rect("暗", prizeCard.transform, Vector2.zero, Vector2.zero, true).AddComponent<Image>();
            dim.color = new Color(.02f, .025f, .02f, .82f); dim.raycastTarget = false;
            Overscan(dim.rectTransform);
            UiSkin.Apply(NewImage("框", prizeCard.transform, new Vector2(456, -120), new Vector2(1008, 780)), UiSkin.Look.Panel).color = UiSkin.PanelFill;
            prize = NewImage("图", prizeCard.transform, new Vector2(480, -144), new Vector2(960, 540));
            prize.preserveAspect = true;
            prizeTitle = NewText("题", prizeCard.transform, font, new Vector2(480, -704), new Vector2(960, 60), 42, FontStyle.Bold, UiSkin.Accent);
            prizeText = NewText("词", prizeCard.transform, font, new Vector2(560, -774), new Vector2(800, 100), 30, FontStyle.Normal, UiSkin.Ink);
            prizeTitle.alignment = prizeText.alignment = TextAnchor.UpperCenter;

            scope = Rect("敲击", root.transform, new Vector2(700, -690), new Vector2(520, 170));
            UiSkin.Apply(scope.AddComponent<Image>(), UiSkin.Look.Panel).color = new Color32(9, 20, 15, 245);
            waveArt = new Texture2D(240, 64, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            wave = Rect("波", scope.transform, new Vector2(20, -21), new Vector2(480, 128)).AddComponent<RawImage>();
            wave.texture = waveArt; wave.raycastTarget = false;

            hint = NewText("键", root.transform, font, Vector2.zero, new Vector2(400, 36), 22, FontStyle.Normal, UiSkin.InkDim);
            hint.alignment = TextAnchor.MiddleRight;
            waiting = NewText("等", root.transform, font, Vector2.zero, new Vector2(500, 36), 22, FontStyle.Normal, UiSkin.InkDim);
            waiting.alignment = TextAnchor.MiddleRight;

            ring = NewImage("跳过", root.transform, new Vector2(1796, -34), new Vector2(72, 72));
            ring.sprite = RingSprite();
            ring.type = Image.Type.Filled; ring.fillMethod = Image.FillMethod.Radial360; ring.fillOrigin = (int)Image.Origin360.Top;
            ring.color = UiSkin.Accent;
            var arrows = NewText("箭头", ring.transform, font, Vector2.zero, new Vector2(72, 72), 22, FontStyle.Bold, UiSkin.Ink);
            arrows.alignment = TextAnchor.MiddleCenter; arrows.text = "▶▶";

            // the fade covers everything here but the cards, and outlives the story (a room change keeps it black until the reload)
            var veil = Rect("幕", transform, Vector2.zero, Vector2.zero, true);
            Overscan((RectTransform)veil.transform);
            fade = veil.AddComponent<Image>();
            fade.color = Color.clear; fade.raycastTarget = false;
            veil.transform.SetAsFirstSibling();
            HideCards(); scope.SetActive(false); ShowHold(0f); PlaceBars();
        }

        RectTransform Bar(string name)
        {
            var bar = Rect(name, root.transform, Vector2.zero, Vector2.one).AddComponent<Image>();
            bar.color = Color.black; bar.raycastTarget = false;
            return bar.rectTransform;
        }

        const float BarHeight = 62f;
        /// How much of the screen's height one black bar takes.
        internal const float BarShare = BarHeight / 1080f;

        void PlaceBars()
        {
            const float Out = 540f, High = BarHeight;
            Place(barTop, new Vector2(-Out, Out), new Vector2(1920 + 2 * Out, Out + High * bars));
            Place(barBottom, new Vector2(-Out, -1080 + High * bars), new Vector2(1920 + 2 * Out, Out + High * bars));
        }

        void TickDrawing()
        {
            float want = Theatre ? 1f : 0f;
            if (!Mathf.Approximately(bars, want)) { bars = Mathf.MoveTowards(bars, want, Time.unscaledDeltaTime * 3f); PlaceBars(); }
            barTop.gameObject.SetActive(bars > 0f); barBottom.gameObject.SetActive(bars > 0f);
            TickWave();
        }

        void HideCards()
        {
            lineCard.SetActive(false); prizeCard.SetActive(false);
            hint.text = waiting.text = "";
            ScopeCloseUp.CloseOpen();
        }

        /// The key that goes on, and in co-op who it still waits for, in the corner of the card.
        void Corner(float right, float y)
        {
            hint.text = PadInHand.Touch ? "点一下" : KeyBinds.Name(GameKey.Fire) + (PadInHand.Now ? " / Enter / A" : " / Enter");
            Place(hint.rectTransform, new Vector2(right - 400, y), new Vector2(400, 32));
            Place(waiting.rectTransform, new Vector2(right - 820, y), new Vector2(500, 32));
        }

        internal void SetWaiting(string who)
        {
            if (waiting && (lineCard.activeSelf || prizeCard.activeSelf)) waiting.text = who ?? "";
        }

        void Say(StoryRow row)
        {
            if (row.type == "news")
            {
                ScopeCloseUp.Open(canvasRect, new ScopeNews.Item(ScopeNews.Kind.Broadcast, row.text, Time.unscaledTime), keys: false);
                Corner(1700, -1000);
                return;
            }
            lineCard.SetActive(true);
            bool left = Theatre.SpeakerOnLeft;
            var art = level.assets.Portrait(row.Who switch { "meerkatchief" => "meerkat", "guard" => "netguard", "apeknight" => "apeknight-guard", var id => id });
            Vector3 near = CloseUp(row.Who);
            if (!art && Theatre.One(row.Who) is { off: false } p)
            {   // nobody has drawn this face yet: the figure as it stands in the room
                art = Theatre.Figure(p); near = new Vector3(.5f, .5f, 1f);
            }
            face.sprite = art; face.enabled = art;
            float scale = 1f / near.z, side = FaceSide * scale;
            Place(face.rectTransform, new Vector2(FaceSide / 2f - near.x * side, -FaceSide / 2f + near.y * side), new Vector2(side, side));
            if (near.z >= 1f) Place(face.rectTransform, Vector2.zero, new Vector2(FaceSide, FaceSide));
            // on the right it looks into the picture: turned about its left edge, then moved back over
            var turned = face.rectTransform;
            turned.localScale = new Vector3(left ? 1f : -1f, 1f, 1f);
            if (!left) turned.anchoredPosition = new Vector2(FaceSide - turned.anchoredPosition.x, turned.anchoredPosition.y);

            float faceX = left ? 150f : 1920f - 150f - FaceSide, boxX = left ? 300f : 180f;
            float textX = !art ? boxX + 60f : left ? faceX + FaceSide + 24f : boxX + 60f;
            Place(box, new Vector2(boxX, -836), new Vector2(1440, 206));
            Place(faceWindow, new Vector2(faceX, -658), new Vector2(FaceSide, FaceSide));
            Place(speakerName.rectTransform, new Vector2(textX, -856), new Vector2(600, 44));
            Place(words.rectTransform, new Vector2(textX, -902), new Vector2(art ? 1130 : 1320, 126));
            speakerName.text = StoryScript.Main.NameOf(row.Who);
            words.text = row.text;
            words.fontSize = 33;   // a line a word too long is set a little smaller rather than broken
            float room = words.rectTransform.sizeDelta.x, long_ = words.preferredWidth;
            if (long_ > room && long_ < room * 1.14f) words.fontSize = Mathf.FloorToInt(33f * room / long_ - .2f);
            Corner(left ? 1716 : 1300, -856);
        }

        /// The middle of the face in the portrait (from its top left) and how much of the portrait the close-up shows. The
        /// ones drawn as busts (the four, kits, bigmeerkat, jiayi, student, gambler, apeknight-guard) are shown whole; these are
        /// whole figures.
        static Vector3 CloseUp(string who) => who switch
        {
            "tapir" => new Vector3(.62f, .19f, .46f),
            "ibis" => new Vector3(.57f, .2f, .5f),
            "meerkat" or "meerkatchief" => new Vector3(.5f, .22f, .48f),
            "mandrill" => new Vector3(.64f, .4f, .56f),
            "tapirmech" => new Vector3(.62f, .22f, .46f),
            "guard" => new Vector3(.56f, .25f, .46f),
            "liger" => new Vector3(.64f, .32f, .6f),
            _ => new Vector3(.5f, .5f, 1f),
        };

        void ShowAchievement(string id)
        {
            HideCards();
            var a = StoryScript.Main ? StoryScript.Main.Achievement(id) : null;
            StoryCollection.Unlock(id);
            prizeCard.SetActive(true);
            var art = a != null ? GameSprites.Get(a.image) : null;
            prize.sprite = art; prize.enabled = art;
            if (!art) Debug.LogError("[Story] missing picture of the achievement " + id);
            prizeTitle.text = a != null ? $"《{a.title}》" : "";
            prizeText.text = a?.text ?? "";
            Corner(1440, -860);
            GameAudio.Play(GameAudio.Cue.Clear);
        }

        void ShowHold(float share)
        {
            if (!ring) return;
            bool on = share > 0f;
            if (ring.gameObject.activeSelf != on) ring.gameObject.SetActive(on);
            ring.fillAmount = share;
        }

        static Sprite ringSprite;
        static Sprite RingSprite()
        {
            if (ringSprite) return ringSprite;
            const int N = 96;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float r = new Vector2(x - N / 2f + .5f, y - N / 2f + .5f).magnitude;
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(46f - r) * Mathf.Clamp01(r - 37f)));
                }
            tex.Apply();
            return ringSprite = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(.5f, .5f), 100f);
        }

        // ------------------------------------------------------------------ 示波器上的敲击

        /// The knocks on the scope's screen for `seconds`; `flat`: they stop, and the line stays straight.
        internal void Knocks(float seconds, bool flat)
        {
            knockAt = 0f; knockFor = Mathf.Max(1.5f, seconds); knockFlat = flat;
            scope.SetActive(true);
        }

        static readonly float[] Beats = { .15f, .38f, .95f, 1.18f, 1.75f, 1.98f, 2.55f, 2.78f };

        void TickWave()
        {
            if (knockFor < 0f) return;
            knockAt += Time.unscaledDeltaTime;
            if (knockAt > knockFor + .3f) { knockFor = -1f; scope.SetActive(false); return; }
            int w = waveArt.width, h = waveArt.height;
            var px = new Color32[w * h];
            var back = new Color32(9, 20, 15, 255); var grid = new Color32(20, 48, 36, 255); var line = new Color32(120, 240, 170, 255);
            for (int i = 0; i < px.Length; i++) px[i] = i % w % 24 == 0 || i / w % 16 == 0 ? grid : back;
            int was = h / 2;
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)w * knockFor;
                float y = 0f;
                if (t <= knockAt)
                    foreach (float b in Beats)
                        if (t > b && t < b + .22f && !(knockFlat && b > .9f)) y = Mathf.Sin((t - b) * 110f) * Mathf.Exp(-(t - b) * 16f);
                int at = h / 2 + Mathf.RoundToInt(y * (h / 2 - 4));
                if (t <= knockAt) for (int k = Mathf.Min(at, was); k <= Mathf.Max(at, was) + 1; k++) px[k * w + x] = line;
                was = at;
            }
            waveArt.SetPixels32(px); waveArt.Apply();
        }

        // ------------------------------------------------------------------ helpers

        static void Overscan(RectTransform rt)
        {   // past the 1920x1080 frame: a window that is not 16:9 shows more than that
            const float margin = 540;
            rt.offsetMin = new Vector2(-margin, -margin);
            rt.offsetMax = new Vector2(margin, margin);
        }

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
