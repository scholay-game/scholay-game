using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    public sealed partial class LanMenu
    {
        LevelDirector practicePickerLevel;
        Page partyMenuOrigin;
        int practicePickerOpenedFrame = -1;
        int practicePickerClosedFrame = -1;

        internal static bool OpenPracticeHeroPicker(LevelDirector level)
        {
            if (!instance || CampPractice == null || BlocksInput || !level || !level.CanManageSoloParty) return false;
            instance.BeginPartyMenu(level);
            return true;
        }

        void BeginPartyMenu(LevelDirector level)
        {
            partyMenuOrigin = page;
            practicePickerLevel = level;
            practicePickerOpenedFrame = Time.frameCount;
            focused[Page.PracticeHeroes] = level.Player.Def.displayName;
            var kb = Keyboard.current;
            confirmHeld = kb?.enterKey.isPressed == true || kb?.numpadEnterKey.isPressed == true ||
                kb?.spaceKey.isPressed == true || Gamepad.current?.buttonSouth.isPressed == true;
            Show(Page.PracticeHeroes);
        }

        void ClosePracticeHeroPicker()
        {
            practicePickerClosedFrame = Time.frameCount;
            practicePickerLevel = null;
            Show(partyMenuOrigin);
        }

        void ChangeRecruit(int index)
        {
            if (!practicePickerLevel || index == practicePickerLevel.Player.CharIndex) return;
            if (practicePickerLevel.ToggleRecruit(index)) Draw();
        }

        void ChoosePracticeHero(int index)
        {
            if (page != Page.PracticeHeroes || !practicePickerLevel || !practicePickerLevel.Player) return;
            if (CampPractice == null) { ChangeRecruit(index); return; }
            if (index == practicePickerLevel.Player.CharIndex || practicePickerLevel.TrySwitchPracticeHero(index))
                ClosePracticeHeroPicker();
            else if (status)
                status.text = "当前无法切换到这位角色";
        }

        void DrawPracticeHeroes(RectTransform root)
        {
            const int cardWidth = 181, gap = 14, inset = 28;
            int count = CharacterDef.Roster.Count;
            int width = inset * 2 + count * cardWidth + (count - 1) * gap;
            int current = practicePickerLevel.Player.CharIndex;
            panel = Box(root, "营地换人", 0, 0, width, 472);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            Label(panel, "营地队伍", 36, Cream, inset, 12, 470, 62, true);
            var back = Button("返回", width - inset - 92, 22, 92, ClosePracticeHeroPicker);
            Rule(panel, inset, 83, width - inset * 2, 1, Slate);

            var cards = new Button[count];
            var recruit = new Button[count];
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var hero = CharacterDef.Roster[i];
                var card = Box(panel, hero.displayName, inset + i * (cardWidth + gap), 102, cardWidth, 239);
                var paper = card.gameObject.AddComponent<Image>();
                paper.color = new Color32(236, 230, 206, 255);
                UiSkin.Apply(paper, UiSkin.Look.Paper, .9f);
                var button = card.gameObject.AddComponent<Button>();
                cards[i] = button;
                button.targetGraphic = paper;
                button.onClick.AddListener(() => { GameAudio.Play(GameAudio.Cue.Click); ChoosePracticeHero(index); });
                Portrait(card, hero.id, 27, 9, 127, 133);
                var caption = Rule(card, 0, 147, cardWidth, 92, Slate);
                Label(caption, hero.displayName, 26, Cream, 12, 7, cardWidth - 24, 40, true);
                Label(caption, hero.weaponName, 16, Muted, 13, 50, cardWidth - 26, 30);
                bool companion = CampaignState.Current.IsRecruited(i);
                string state = i == current ? "当前操控" : companion ? "同行" : "待命";
                var tag = Rule(card, 0, 0, 73, 27, i == current ? Gold : companion ? new Color32(141,201,159,255) : new Color32(184,187,174,255));
                Label(tag, state, 14, Ink, 6, 0, 61, 27, true).alignment = TextAnchor.MiddleCenter;
                if (i != current)
                {
                    recruit[i] = Button(companion ? "遣返" : "招募", inset + i * (cardWidth + gap), 352, cardWidth, () => ChangeRecruit(index));
                    recruit[i].name = "队籍 " + hero.displayName;
                }
            }

            for (int i = 0; i < count; i++)
            {
                cards[i].navigation = new Navigation {
                    mode = Navigation.Mode.Explicit, selectOnLeft = cards[(i + count - 1) % count],
                    selectOnRight = cards[(i + 1) % count], selectOnUp = back, selectOnDown = recruit[i]
                };
                if (recruit[i])
                    recruit[i].navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = cards[i],
                        selectOnLeft = cards[(i + count - 1) % count], selectOnRight = cards[(i + 1) % count] };
            }
            back.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = cards[current] };
            string controlsHint = CampPractice != null ? "← → 选择    E / Enter 换人    R 招募／遣返    Esc 返回" :
                "← → 选择    R / Enter 招募／遣返    Esc 返回";
            status = Label(panel, controlsHint, 16, Muted, inset, 408, 520, 40);
            if (Gamepad.current != null)
                Label(panel, "A 确认   X 招募／遣返   B 返回", 15, Muted, width - inset - 245, 408, 245, 40).alignment = TextAnchor.MiddleRight;
        }
    }
}
