using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 选角板（单人选角和联机队伍准备）：一整张四人插画（像素化，game-assets/sprites/select-*.png）铺满画面。
    /// 点亮的人是原色加一圈描边光，其他人变暗变灰。鼠标悬停在人身上、键盘或手柄把焦点放到下面的名字上都会点亮；
    /// 点人或在名字上按确认就是选定。联机时别人选走的人半亮，描边是那个主角的颜色。
    /// 每人一张抠好的原色图（select-hero-*，按插画遮罩切出，可读，用来判断鼠标点到谁）和一张白色描边（select-rim-*，代码上色）。
    public sealed partial class LanMenu
    {
        // drawn back to front in the picture: 雅美 behind, then 巴克, 牛犀犀 in front on the left, 热烈 in front on the right
        static readonly string[] boardDepth = { "giraffe", "gorilla", "rhino", "zebra" };
        // left to right in the picture: the order of the name buttons under it
        static readonly string[] boardOrder = { "rhino", "giraffe", "gorilla", "zebra" };
        // one line under the name (draft wording, to be settled by the lead)
        static readonly Dictionary<string, string> boardRoles = new()
        {
            ["rhino"] = "近战猛将 · 球棒打出铁花，冲进人堆连打",
            ["gorilla"] = "重火力 · 双管霰弹枪，贴脸一枪轰飞一片",
            ["giraffe"] = "远程射手 · 叶子弓，远远点射",
            ["zebra"] = "魔法师 · 桃木剑放符纸",
        };
        // the close-up for each hero: the point of the picture to bring in (fraction from its top-left) and how far in
        static readonly Dictionary<string, Vector3> boardShots = new()
        {
            ["rhino"] = new Vector3(.22f, .40f, 1.32f), ["giraffe"] = new Vector3(.38f, .20f, 1.42f),
            ["gorilla"] = new Vector3(.53f, .30f, 1.28f), ["zebra"] = new Vector3(.74f, .35f, 1.32f),
        };
        // the heroes standing left in the picture get the card on the right, so it never covers their face
        static bool CardOnRight(string id) => id == "rhino" || id == "giraffe";
        // where on screen the close-up puts the hero: beside the card
        static Vector2 ShotView(string id) => new Vector2(CardOnRight(id) ? .34f : .66f, .42f);
        static readonly Color BoardGold = new Color32(255, 208, 72, 255);
        // by hero, whoever plays it (主创 12-22: 「按照所选的角色定死」; co-op never has a hero twice): 牛犀犀 gold, 巴克 red, 雅美 green, 热烈 sky blue
        static readonly Color[] HeroColors =
        {
            new Color32(255, 208, 72, 255), new Color32(236, 72, 72, 255),
            new Color32(84, 210, 120, 255), new Color32(96, 176, 255, 255),
        };

        /// The colour a player has everywhere: the board, the chat, the HUD's faces.
        internal static Color SeatColor(int seat) => HeroColor(HeroOf(seat));
        static Color HeroColor(int hero) => LanSession.ValidCharacter(hero) ? HeroColors[hero % HeroColors.Length] : Cream;
        /// The hero this seat plays; -1 before one is chosen.
        internal static int HeroOf(int seat) => System.Array.Find(LanSession.Slots, s => s != null && s.seat == seat)?.character ?? -1;

        RectTransform boardRoot;
        Image boardFull;
        readonly Image[] boardHero = new Image[4], boardRim = new Image[4];
        readonly int[] boardTakenBy = { -1, -1, -1, -1 };
        int boardHover = -1, boardShown = -2;
        // how far each layer has faded in, kept across redraws so choosing a hero (which redraws the page) does not flash
        readonly float[] boardHeroA = new float[4], boardRimA = new float[4];
        float boardFullA = 1;
        Text boardName, boardRole, boardSchool, boardWeapon, boardText;
        RectTransform boardCam, boardCard;
        // the camera: how far in, and the picture's offset as a fraction of its size; kept across redraws
        float camZoom = 1;
        Vector2 camShift;

        static int HeroIndex(string id) => CharacterDef.Roster.FindIndex(h => h.id == id);

        // A mouse lying still says nothing: it speaks from when it moves until the focus moves without it.
        bool mouseLeads;
        Vector2 mouseWas;
        GameObject focusWas;
        float boardSeen;   // the board was up a moment ago: what the mouse did on another page does not count
        void WhoLeads()
        {
            var at = UnityEngine.InputSystem.Mouse.current?.position.ReadValue() ?? mouseWas;
            var focus = UnityEngine.EventSystems.EventSystem.current ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (Time.unscaledTime - boardSeen > .5f) { mouseWas = at; focusWas = focus; mouseLeads = false; }
            boardSeen = Time.unscaledTime;
            if ((at - mouseWas).sqrMagnitude > 9) mouseLeads = true;
            else if (focus != focusWas) mouseLeads = false;
            mouseWas = at; focusWas = focus;
        }

        /// The hero the board lights: under the mouse, else the name button the focus is on, else the one chosen.
        int BoardLit()
        {
            if (boardHover >= 0 && mouseLeads) return boardHover;
            var control = CurrentControl();
            if (control)
            {
                int focus = CharacterDef.Roster.FindIndex(h => h.displayName == control.name);
                if (focus >= 0) return focus;
            }
            return BoardChosen();
        }

        /// The hero the camera closes in on: the name the focus is on, else the one chosen (not the mouse: the picture
        /// moving under the pointer would hand the hover from one hero to the next).
        int BoardCameraHero()
        {
            var control = CurrentControl();
            if (control)
            {
                int focus = CharacterDef.Roster.FindIndex(h => h.displayName == control.name);
                if (focus >= 0) return focus;
            }
            return BoardChosen();
        }

        int BoardChosen()
        {
            if (page == Page.Solo) return soloChoice;
            return MySlot?.character ?? -1;
        }

        bool BoardCanChoose(int hero)
        {
            if (page == Page.Solo) return true;
            return MySlot != null && boardTakenBy[hero] < 0 && !LanSession.RosterLocked;   // ready already: another hero takes that back
        }

        void BoardChoose(int hero)
        {
            if (hero < 0 || !BoardCanChoose(hero)) return;
            GameAudio.Play(GameAudio.Cue.Click);
            // the focus goes to the hero's name: the camera and the card follow the focus, and a mouse click on the
            // picture would otherwise leave them on the name the keyboard was last on
            if (page == Page.Solo) { soloChoice = hero; Draw(); }
            else if (hero != BoardChosen()) LanSession.Configure(hero);   // the same again takes no ready back
            // in a room the next step is the big button: two confirms and a player is ready
            string name = page == Page.Room ? RoomGo : CharacterDef.Roster[hero].displayName;
            focused[page] = name;
            var tab = panel ? panel.GetComponentsInChildren<Button>().FirstOrDefault(t => t.name == name && t.IsInteractable()) : null;
            if (tab) tab.Select();
        }

        /// The picture and its layers, filling the screen behind the bottom bar. False when the art is missing.
        bool DrawSelectBoard(RectTransform root)
        {
            var full = GameSprites.Get("select-board");
            var dim = GameSprites.Get("select-board-dim");
            if (!full || !dim) return false;
            boardRoot = Box(root, "选角插画", 0, 0, 1, 1);
            Stretch(boardRoot);
            var fit = boardRoot.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = full.rect.width / full.rect.height;
            boardCam = Box(boardRoot, "镜头", 0, 0, 1, 1);
            Stretch(boardCam);
            boardCam.pivot = new Vector2(.5f, .5f);
            PlaceCamera();
            Layer("暗底", dim, false);
            boardFull = Layer("原色", full, false);
            boardFull.color = new Color(1, 1, 1, boardFullA);
            foreach (var id in boardDepth)
            {
                int hero = HeroIndex(id);
                if (hero < 0) continue;
                var cut = Layer(id, GameSprites.Get("select-hero-" + id), true);
                var rim = Layer(id + " 描边", GameSprites.Get("select-rim-" + id), false);
                boardHero[hero] = cut; boardRim[hero] = rim;
                if (!cut) continue;
                cut.color = new Color(1, 1, 1, boardHeroA[hero]);
                if (rim) rim.color = new Color(1, 1, 1, 0);   // AnimateBoard gives it its colour
                // only the hero's own pixels catch the mouse (the cutout's texture is readable)
                cut.alphaHitTestMinimumThreshold = .5f;
                var events = cut.gameObject.AddComponent<EventTrigger>();
                On(events, EventTriggerType.PointerEnter, () => { if (boardHover != hero) { boardHover = hero; GameAudio.Play(GameAudio.Cue.UiFocus); } });
                On(events, EventTriggerType.PointerExit, () => { if (boardHover == hero) boardHover = -1; });
                On(events, EventTriggerType.PointerClick, () => BoardChoose(hero));
            }
            boardShown = -2;
            return true;

            Image Layer(string name, Sprite sprite, bool hits)
            {
                if (!sprite) return null;
                var t = Box(boardCam, name, 0, 0, 1, 1);
                Stretch(t);
                var image = t.gameObject.AddComponent<Image>();
                image.sprite = sprite; image.raycastTarget = hits;
                return image;
            }

            static void On(EventTrigger events, EventTriggerType type, System.Action action)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(_ => action());
                events.triggers.Add(entry);
            }
        }

        /// Fades the layers toward who is lit and taken; called every frame while the board is up.
        void AnimateBoard()
        {
            WhoLeads();
            int lit = BoardLit(), own = page == Page.Room ? BoardChosen() : -1;
            float k = 1 - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            float pulse = .78f + .22f * Mathf.Sin(Time.unscaledTime * 4f);
            boardFullA = Mathf.Lerp(boardFullA, lit < 0 ? 1 : 0, k);
            if (boardFull) boardFull.color = new Color(1, 1, 1, boardFullA);
            for (int i = 0; i < boardHero.Length; i++)
            {
                bool on = i == lit, taken = boardTakenBy[i] >= 0 || i == own;
                boardHeroA[i] = Mathf.Lerp(boardHeroA[i], on ? 1 : taken ? .62f : 0, k);
                boardRimA[i] = Mathf.Lerp(boardRimA[i], on ? pulse : taken ? .75f : 0, k);
                if (boardHero[i]) boardHero[i].color = new Color(1, 1, 1, boardHeroA[i]);
                if (boardRim[i])
                {
                    var c = on ? BoardGold : taken ? HeroColor(i) : BoardGold;
                    boardRim[i].color = new Color(c.r, c.g, c.b, boardRimA[i]);
                }
            }
            // 运镜: ease toward the close-up of the hero switched to, with a slow drift so the shot never stands still
            int shot = BoardCameraHero();
            float zoom = 1; Vector2 shift = Vector2.zero;
            if (shot >= 0 && boardShots.TryGetValue(CharacterDef.Roster[shot].id, out var at))
            {
                zoom = at.z * (1 + .012f * Mathf.Sin(Time.unscaledTime * .7f));
                // picture point (x, y from top-left) to the view point, in fractions of the picture's size (y up)
                var view = ShotView(CharacterDef.Roster[shot].id);
                shift = new Vector2((view.x - .5f) - (at.x - .5f) * zoom, (.5f - view.y) - (.5f - at.y) * zoom);
                float room = (zoom - 1) / 2;   // never pull an edge of the picture into view
                shift = new Vector2(Mathf.Clamp(shift.x, -room, room), Mathf.Clamp(shift.y, -room, room));
            }
            float ease = 1 - Mathf.Exp(-4.5f * Time.unscaledDeltaTime);
            camZoom = Mathf.Lerp(camZoom, zoom, ease);
            camShift = Vector2.Lerp(camShift, shift, ease);
            PlaceCamera();
            // the card stands on the side away from the hero in the shot
            if (boardCard)
            {
                bool right = shot >= 0 && CardOnRight(CharacterDef.Roster[shot].id);
                var side = new Vector2(right ? 1 : 0, 1);
                if (boardCard.anchorMin != side)
                {
                    boardCard.anchorMin = boardCard.anchorMax = boardCard.pivot = side;
                    boardCard.anchoredPosition = new Vector2(right ? -36 : 36, -30);
                }
            }

            if (lit == boardShown) return;
            boardShown = lit;
            var hero = lit >= 0 ? CharacterDef.Roster[lit] : null;
            if (boardCard) boardCard.gameObject.SetActive(hero != null || page == Page.Solo);
            if (boardName) boardName.text = hero != null ? hero.displayName : "选择角色";
            if (boardRole)
            {
                string role = hero != null && boardRoles.TryGetValue(hero.id, out var r) ? r : "";
                role = hero != null ? role : "";
                boardRole.text = string.Join("\n", Wrap(role, boardRole.rectTransform.rect.width - 4, boardRole.fontSize));
            }
            // the role's one line is all the board says (第五张清单): where they come from, the weapon and the long
            // lines on who they are are gone (the field guide keeps who they are)
            if (boardSchool) boardSchool.text = "";
            if (boardWeapon) boardWeapon.text = "";
            if (boardText) boardText.text = "";
        }

        void PlaceCamera()
        {
            if (!boardCam || !boardRoot) return;
            var size = boardRoot.rect.size;
            boardCam.localScale = new Vector3(camZoom, camZoom, 1);
            boardCam.anchoredPosition = new Vector2(camShift.x * size.x, camShift.y * size.y);
        }

        // 选角页和别的页面同一套符文石（selui-*，LanMenu.Rune.cs）：说明卡、名字牌、分隔线、操作栏、按钮三态、座位牌
        bool runeSkin;

        /// A part of the kit on `image`, at the image's height: ends as drawn, the stretch between them repeats.
        static Image Framed(Image image, string sprite)
        {
            var art = GameSprites.Get(sprite);
            if (!art) return image;
            image.sprite = art; image.color = Color.white;
            image.type = art.border == Vector4.zero ? Image.Type.Simple : Image.Type.Tiled;
            image.pixelsPerUnitMultiplier = art.rect.height / Mathf.Max(1, image.rectTransform.rect.height);
            return image;
        }

        /// A button in the kit: the focus lights its groove in amber (LightFocus), the groove goes ochre while pressed.
        void RuneButton(Button button, Image bg)
        {
            Framed(bg, "selui-btn");
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                pressedSprite = GameSprites.Get("selui-btn-down"), disabledSprite = GameSprites.Get("selui-btn"),
            };
        }

        /// The card beside the hero in the shot: name on its plate, school, divider, role, weapon, a few lines.
        void DrawHeroCard(RectTransform root)
        {
            boardCard = Box(root, "角色说明", 36, 30, 370, 226);
            if (RuneKit) RuneBack(boardCard, 8, 8, .5f);
            else
            {
                var bg = boardCard.gameObject.AddComponent<Image>();
                bg.raycastTarget = false;
                UiSkin.Apply(bg, UiSkin.Look.Panel, 1.1f).color = new Color(.05f, .05f, .05f, .82f);
            }
            var plate = Box(boardCard, "名字牌", 22, 26, 326, 56).gameObject.AddComponent<Image>();
            plate.raycastTarget = false;
            plate.enabled = Framed(plate, "selui-banner").sprite;
            boardName = Label(boardCard, "", 36, Cream, 22, 24, 326, 58, true);
            boardName.alignment = TextAnchor.MiddleCenter;
            UiSkin.Soft(boardName, 2f, .8f);
            boardSchool = Label(boardCard, "", 16, Gold, 30, 88, 310, 24);
            boardSchool.alignment = TextAnchor.MiddleCenter;
            Divider(boardCard, 30, 110, 310, 24);
            boardRole = Label(boardCard, "", 18, Cream, 34, 140, 302, 52);
            boardRole.alignment = TextAnchor.UpperLeft;
            boardWeapon = Label(boardCard, "", 16, Muted, 34, 196, 302, 26);
            boardText = Label(boardCard, "", 17, Cream, 34, 230, 302, 112);
            boardText.alignment = TextAnchor.UpperLeft;
            boardText.horizontalOverflow = HorizontalWrapMode.Wrap;
            boardText.lineSpacing = 1.2f;
        }

        /// 单人选角：插画铺满，左上是名字和一句定位，底下一条操作栏。联机的房间页是 DrawRoom.
        void DrawSelect(RectTransform root)
        {
            for (int i = 0; i < boardTakenBy.Length; i++) boardTakenBy[i] = -1;
            bool art = DrawSelectBoard(root);
            if (!art)
            {
                var plain = Box(root, "选角底色", 0, 0, 1, 1);
                Stretch(plain);
                plain.gameObject.AddComponent<Image>().color = Ink;
            }
            Scrim(root, "Top shade", UiSkin.Fade.FromTop, new Color(0, 0, 0, .55f));
            Scrim(root, "Bottom shade", UiSkin.Fade.FromBottom, new Color(0, 0, 0, .8f));

            // top left: the card on the lit hero (name, role, school, weapon, a few lines)
            DrawHeroCard(root);

            panel = Box(root, "选角操作栏", 0, 0, 1000, 150);
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, 0);
            panel.pivot = new Vector2(.5f, 0); panel.anchoredPosition = new Vector2(0, 16);
            if (RuneKit) RuneBack(panel, 14, 12, .42f);
            else UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.1f).color = new Color(.06f, .065f, .06f, .9f);
            runeSkin = runePage = RuneKit;   // the buttons below are drawn in the kit

            // the four names, left to right as they stand in the picture; focus lights the hero, confirm chooses
            const float tabsX = 24, tabW = 138, tabStep = 150;
            for (int k = 0; k < boardOrder.Length; k++)
            {
                int hero = HeroIndex(boardOrder[k]);
                if (hero < 0) continue;
                bool chosen = BoardChosen() == hero;
                var name = Button(CharacterDef.Roster[hero].displayName, tabsX + k * tabStep, 18, tabW, () => BoardChoose(hero),
                    chosen, BoardCanChoose(hero) || chosen);
                if (chosen && runePage) { Reskin(name, "selui-btn-on"); name.GetComponentInChildren<Text>().color = BoardWhite; }   // chosen: pine in the groove
            }
            Button("出发", 640, 18, 160, () => StartSolo(soloChoice), true, soloChoice >= 0);
            Button("营地试炼", 814, 18, 162, () => EnterSolo(soloChoice, true), false, soloChoice >= 0);
            Button("技能配置", 640, 80, 160, () => OpenSkillTree(soloChoice), enabled: soloChoice >= 0);
            Button("返回", 814, 80, 162, () => Show(SoloRunWaits ? Page.SoloSave : Page.Home));
            KeyRow(24, 80, 590, 44, -1, "← →", "Enter", "Esc");
        }
    }
}
