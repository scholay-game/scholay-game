using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 游戏设置：声音、画面、键位、辅助四页，共用一块宽底板。键位页点一个键就能换（主创 12-26；LanMenu.Rebind）。
    public sealed partial class LanMenu
    {
        static readonly string[] SettingsTabs = { "声音", "画面", "键位", "辅助" };
        int settingsTab;

        void DrawSettings(RectTransform root)
        {
            panel = Box(root, "游戏设置", 0, 0, 1240, 692);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
            panel.anchoredPosition = Vector2.zero;
            if (RuneKit) RunePanelArt(0, 0);
            else UiSkin.Apply(panel.gameObject.AddComponent<Image>(), UiSkin.Look.Panel, 1.3f).color = UiSkin.PanelFill;
            var tabs = new Button[SettingsTabs.Length];
            var rows = new List<Selectable>();
            pictureKey = null;
            bool noKeys = PadInHand.Touch;   // in the fingers 键位 is where the buttons stand (LanMenu.TouchKeys)
            if (noKeys && settingsTab == 2) settingsTab = 0;
            for (int i = 0; i < SettingsTabs.Length; i++)
            {
                int tab = i;
                tabs[i] = TabButton(SettingsTabs[i], 64 + i * 146, 54, 138, () => { if (noKeys && tab == 2) { OpenTouchKeys(); return; } settingsTab = tab; keyNote = null; Draw(); }, i == settingsTab);
            }
            if (settingsTab == 0)
            {
                rows.Add(Volume("总音量", "Master volume", 156, GameAudio.MasterGain, GameAudio.SetMasterGain, GameAudio.Cue.Click));
                rows.Add(Volume("音乐", "Music volume", 248, GameAudio.MusicGain, v => GameAudio.SetGain(true, v)));
                rows.Add(Volume("音效", "Effects volume", 340, GameAudio.EffectsGain, v => GameAudio.SetGain(false, v), GameAudio.Cue.Click));
                rows.Add(Volume("人声", "Voice volume", 432, GameAudio.VoiceGain, GameAudio.SetVoiceGain, GameAudio.Cue.VoiceRhinoFire));
                if (Haptics.Offered)
                {   // 震动 (Haptics): a phone only; the choice is felt at once
                    Label(panel, "震动", 26, Cream, 310, 524, 110, 56);
                    var buzz = Button(GameSettings.Vibration switch { 0 => "关", 1 => "弱", _ => "强" }, 430, 527, 250,
                        () => { GameSettings.Vibration = (GameSettings.Vibration + 2) % 3; Haptics.Sample(); Draw(); }, height: 50, fontSize: 20);
                    buzz.name = "Vibration";   // a fixed name keeps the focus on it after the redraw
                    rows.Add(buzz);
                }
                // asset credits: the CC0 packs (optional, kept as thanks); our own effects and sounds need none
                var thanks = Label(panel, "素材鸣谢　特效: PVFX Foundry · Kenney　　音效: Kenney　　音乐: Juhani Junkala　　字体: Jersey 10", 15, Muted, 74, 594, 900, 30);
                thanks.alignment = TextAnchor.MiddleLeft;
            }
            else if (settingsTab == 1) { DrawPicture(tabs); return; }
            else if (settingsTab == 2) { DrawKeys(); KeysFoot(tabs); return; }
            else
            {
                // Direction combos on or off (GameSettings.ComboCommands); the skill bar casts either way.
                Label(panel, "连招", 26, Cream, 330, 232, 180, 56);
                rows.Add(Switch("Combo commands", 780, 235, GameSettings.ComboCommands, () => { GameSettings.ComboCommands = !GameSettings.ComboCommands; Draw(); }));
                // 连点辅助 (GameSettings.TapAssist): holding J or K taps a tap buff for the player; off, holding J charges.
                Label(panel, "连点辅助", 26, Cream, 330, 324, 180, 56);
                rows.Add(Switch("Tap assist", 780, 327, GameSettings.TapAssist, () => { GameSettings.TapAssist = !GameSettings.TapAssist; Draw(); }));
                // 伤害数字 (GameSettings.DamageNumbers): this player's own damage over the enemies, on this machine only.
                Label(panel, "伤害数字", 26, Cream, 330, 416, 180, 56);
                rows.Add(Switch("Damage numbers", 780, 419, GameSettings.DamageNumbers, () => { GameSettings.DamageNumbers = !GameSettings.DamageNumbers; Draw(); }));
                rows.Add(RecordsRow());   // 游玩记录 (Records/LanMenu.Records.cs)
            }
            var back = Button("返回", 1056, 588, 140, () => Show(settingsOrigin), height: 48, fontSize: 20);
            // top to bottom: the tabs, the page's rows, 返回
            rows.Add(back);
            for (int i = 0; i < tabs.Length; i++)
                tabs[i].navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = rows[0],
                    selectOnLeft = i > 0 ? tabs[i - 1] : null, selectOnRight = i + 1 < tabs.Length ? tabs[i + 1] : null };
            for (int i = 0; i < rows.Count; i++)
                rows[i].navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = i > 0 ? rows[i - 1] : tabs[settingsTab],
                    selectOnDown = i + 1 < rows.Count ? rows[i + 1] : null };
        }

        /// `heard`: the sound that says how loud it is now.
        Slider Volume(string label, string name, float y, float value, System.Action<float> set, GameAudio.Cue? heard = null)
        {
            Label(panel, label, 26, Cream, 310, y, 110, 56);
            var says = Label(panel, Mathf.RoundToInt(value * 100) + "%", 24, Gold, 894, y, 90, 56);
            return SliderBar(name, 430, y, 440, value, v =>
            {
                set(v);
                says.text = Mathf.RoundToInt(v * 100) + "%";
                if (heard.HasValue) GameAudio.Play(heard.Value);
            });
        }

        Slider SliderBar(string name, float x, float y, float width, float value, System.Action<float> changed)
        {
            var area = Box(panel, name, x, y, width, 56);
            area.gameObject.AddComponent<Image>().color = Color.clear;
            if (!Art(area, "selui-slider", 0, 12, width, 32).enabled)
                UiSkin.Apply(Box(area, "Track", 24, 25, width - 48, 6).gameObject.AddComponent<Image>(), UiSkin.Look.Track, .4f).color = UiSkin.TrackFill;
            var run = Box(area, "Run", 46, 28, width - 92, 0);
            var handle = Box(run, "Handle", 0, 0, 42, 42);
            var knob = handle.gameObject.AddComponent<Image>();
            if (!Framed(knob, "selui-knob").sprite) UiSkin.Apply(knob, UiSkin.Look.Meter, .9f).color = Gold;
            handle.pivot = new Vector2(.5f, .5f);
            handle.anchoredPosition = Vector2.zero;
            var slider = area.gameObject.AddComponent<Slider>();
            slider.transition = Selectable.Transition.None;
            slider.handleRect = handle;
            slider.targetGraphic = knob;
            slider.value = value;
            handle.sizeDelta = new Vector2(42, 42);
            slider.onValueChanged.AddListener(v => changed(v));
            return slider;
        }

        // ---------------------------------------------------------------- 键位

        /// One big key with what it does under it.
        void BigKey(float x, float y, string key, string does, float width = 56, bool gold = false)
        {
            var cap = Art(panel, gold ? "selui-key-on" : width > 100 ? "selui-key-wide" : "selui-key", x, y, width, 54);
            cap.gameObject.name = "键 " + key;
            var t = Label(cap.transform, key, key[0] >= 0x80 ? 19 : key.Length < 3 ? 24 : 18, BoardWhite, 0, 0, width, 41, true);
            t.alignment = TextAnchor.MiddleCenter;
            if (!string.IsNullOrEmpty(does)) Label(panel, does, 17, Gold, x - 40, y + 55, width + 80, 24).alignment = TextAnchor.MiddleCenter;
        }

        /// 「J + L」「按住 K」 as small caps and words, centred on x (or starting there). A word starts with ~.
        void Chord(float centre, float y, float size, string text, Transform parent = null, bool left = false)
        {
            var parts = text.Split(' ');
            float Wide(string p) => p[0] == '@' ? size * 1.3f : p[0] == '~' ? (p.Length - 1) * size * .62f + (p.Length > 2 ? 0 : size * .2f) : p.Length > 1 ? size * 2.1f : size * 1.08f;
            float total = 0;
            foreach (var p in parts) total += Wide(p) + 3;
            float x = left ? centre : centre - (total - 3) / 2;
            if (!parent) parent = panel;
            foreach (var p in parts)
            {
                float w = Wide(p);
                if (p[0] == '@') Art(parent, "touch-" + p.Substring(1), x, y - size * .15f, w, w);   // a button of the glass
                else if (p[0] == '~') Label(parent, p.Substring(1), Mathf.RoundToInt(size * .58f), Gold, x - 8, y, w + 16, size).alignment = TextAnchor.MiddleCenter;
                else
                {
                    var cap = Art(parent, p.Length > 1 ? "selui-key-wide" : "selui-key", x, y, w, size);
                    Label(cap.transform, p, Mathf.RoundToInt(size * (p.Length > 1 ? .5f : .58f)), BoardWhite, -6, 0, w + 12, size * .76f, p.Length == 1).alignment = TextAnchor.MiddleCenter;
                }
                x += w + 3;
            }
        }

        /// A gamepad button as a ring or pill, and what it does beside it.
        void PadKey(float x, float y, string key, string does)
        {
            float w = key.Length == 1 ? 30 : 22 + key.Length * (key[0] < 0x80 ? 9.5f : 16);
            var ring = Art(panel, "selui-padbtn", x, y, w, 30);
            ring.gameObject.name = "手柄 " + key;
            Label(ring.transform, key, 15, BoardWhite, 0, -1, w, 30, key[0] < 0x80).alignment = TextAnchor.MiddleCenter;
            Label(panel, does, 17, Gold, x + w + 8, y, 100, 30);
        }

        void DrawKeys()
        {
            const float top = 122, mid = 226;
            keyButtons.Clear();
            BindKey(142, mid, GameKey.Up, "");   // first: the way down from the tabs
            BigKey(64, top, "Esc", "菜单");
            for (int i = 0; i < 8; i++) BindKey(170 + i * 62, top, GameKey.Skill1 + i, "");
            Rule(panel, 172, top + 64, 488, 2, StoneLine); Rule(panel, 172, top + 58, 2, 8, StoneLine); Rule(panel, 658, top + 58, 2, 8, StoneLine);
            Label(panel, "技能栏", 17, Gold, 172, top + 67, 488, 24).alignment = TextAnchor.MiddleCenter;

            BindKey(78, mid + 62, GameKey.Left, ""); BindKey(142, mid + 62, GameKey.Down, "移动"); BindKey(206, mid + 62, GameKey.Right, "");
            BindKey(296, mid, GameKey.Interact, "互动"); BindKey(392, mid, GameKey.Ride, "上车/开箱"); BindKey(488, mid, GameKey.Skills, "技能"); BindKey(584, mid, GameKey.Gear, "装备"); BindKey(680, mid, GameKey.Map, "地图");
            BindKey(392, mid + 88, GameKey.Fire, "射击", gold: true); BindKey(488, mid + 88, GameKey.Melee, "近战", gold: true); BindKey(584, mid + 88, GameKey.Hop, "闪避", gold: true); BigKey(680, mid + 88, "回车", "打字");
            BindKey(78, mid + 166, GameKey.Jump, "跳", 250);
            Divider(panel, 70, 476, 690, 30);

            // the chords with the skill each one casts, for the hero in play (else the last one played)
            int hero = LocalStudyHero();
            if (!LanSession.ValidCharacter(hero)) hero = Mathf.Clamp(CampaignState.Current.soloCharacter, 0, CharacterDef.Roster.Count - 1);
            string heroId = CharacterDef.Roster[hero].id;
            int[] chords = { PlayerController.ComboSlot, PlayerController.TechniqueSlot, PlayerController.RapidSlot, PlayerController.ChargeSlot, PlayerController.RideSlot };
            for (int i = 0; i < chords.Length; i++)
            {
                float x = 138 + i * 136;
                string id = PracticeSkillBook.GuideId(heroId, chords[i], 0);
                Art(panel, "selui-frame", x - 40, 508, 80, 77);
                var icon = Box(panel, "技能图标", x - 27, 519, 54, 54).gameObject.AddComponent<Image>();
                icon.sprite = SkillIconArt.Get(id); icon.enabled = icon.sprite; icon.preserveAspect = true; icon.raycastTarget = false;
                Chord(x, 592, 29, CoreChord(chords[i]));
            }

            var line = Box(panel, "竖线", 796, 100, 2, 530).gameObject.AddComponent<Image>();
            line.color = new Color(StoneLine.r, StoneLine.g, StoneLine.b, .7f); line.raycastTarget = false;

            Art(panel, "selui-pad", 820, 120, 374, 235);
            void Face(float x, float y, string t) => Label(panel, t, 15, BoardWhite, x - 15, y - 15, 30, 30, true).alignment = TextAnchor.MiddleCenter;
            Face(1109, 181, "Y"); Face(1085, 203, "X"); Face(1133, 203, "B"); Face(1109, 226, "A");
            void Shoulder(float x, string t, string does)
            {
                Label(panel, t, 16, BoardWhite, x - 50, 78, 100, 20, true).alignment = TextAnchor.MiddleCenter;
                Label(panel, does, 16, Gold, x - 50, 97, 100, 20).alignment = TextAnchor.MiddleCenter;
            }
            Shoulder(862, "LT", PadDoes("<Gamepad>/leftTrigger")); Shoulder(1152, "RT", PadDoes("<Gamepad>/rightTrigger"));
            BindPad(822, 372, GameKey.Jump, "跳"); BindPad(918, 372, GameKey.Hop, "闪避"); BindPad(1014, 372, GameKey.Fire, "射击"); BindPad(1110, 372, GameKey.Melee, "近战");
            PadKey(822, 414, "左摇杆", "移动"); BindPad(1014, 414, GameKey.Aim, "按住选技能");
            PadKey(822, 456, "菜单键", "菜单"); BindPad(1014, 456, GameKey.Skills, "技能");
            BindPad(822, 498, GameKey.Map, "地图"); BindPad(1014, 498, GameKey.Gear, "装备");
            BindPad(822, 540, GameKey.Chord, "组合招", "+ " + KeyBinds.Name(GameKey.Fire, true) + " / " + KeyBinds.Name(GameKey.Melee, true)); BindPad(1014, 540, GameKey.Interact, "互动/上车");
        }
    }
}
