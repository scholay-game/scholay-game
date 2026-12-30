using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 改键和录搓招 (主创 12-26「搓招可自行录制，键盘手柄都可以实现自定义」). 设置 → 键位: press a key's cap, then the new key (KeyBinds.Heard);
    /// one already in use trades places. 技能板 → 录搓招: walk the directions and finish on J or K, as in a fighting game's training room.
    public sealed partial class LanMenu
    {
        bool listening;
        int listenFrom;   // the press that opened the cap is not the new key
        GameKey listenKey;
        bool listenPad;
        string keyNote;
        float listenUntil;
        int captureEnds = -1;

        /// The next key belongs to a cap or to the 搓招 being recorded: no menu key works meanwhile, nor on the frames right after.
        bool Capturing()
        {
            if (listening)
            {
                string path = Time.frameCount > listenFrom ? KeyBinds.Heard(listenPad) : null;
                if (page != Page.Settings || settingsTab != 2 || path == null && Time.unscaledTime > listenUntil) path = "";
                if (path != null) TakeKey(path);
                return true;
            }
            if (recordSlot >= 0) { TickRecording(); return true; }
            return Time.frameCount <= captureEnds;
        }

        void StartListening(GameKey key, bool pad)
        {
            if (listening) return;
            if (pad && Gamepad.current == null) { keyNote = "没接手柄"; GameAudio.Play(GameAudio.Cue.Denied); Draw(); return; }
            listenKey = key; listenPad = pad;
            keyNote = pad ? "按下新的手柄键，菜单键取消" : "按下新的键，Esc 取消";
            GameAudio.Play(GameAudio.Cue.Click);
            listenUntil = Time.unscaledTime + 5f;
            listening = true;
            listenFrom = Time.frameCount;
            Draw();
        }

        void TakeKey(string path)
        {
            listening = false;
            captureEnds = Time.frameCount + 2;
            if (path.Length == 0) keyNote = null;
            else if (!KeyBinds.Allowed(path)) { keyNote = "这个键不能用"; GameAudio.Play(GameAudio.Cue.Denied); }
            else
            {
                var other = KeyBinds.Set(listenKey, listenPad, path);
                keyNote = other is { } o ? $"「{KeyBinds.Says(listenKey)}」和「{KeyBinds.Says(o)}」互换了" : $"「{KeyBinds.Says(listenKey)}」换成 {KeyBinds.Name(listenKey, listenPad)}";
                GameAudio.Play(GameAudio.Cue.UiFocus);
            }
            if (page == Page.Settings) Draw();
        }

        // ---------------------------------------------------------------- the caps of 设置 → 键位

        readonly List<Button> keyButtons = new();

        Button Press(Image art, GameKey key, bool pad)
        {
            art.gameObject.name = (pad ? "手柄 " : "键 ") + key;
            art.raycastTarget = true;
            var b = art.gameObject.AddComponent<Button>();
            b.targetGraphic = art;
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => StartListening(key, pad));
            keyButtons.Add(b);
            return b;
        }

        bool ListensFor(GameKey key, bool pad) => listening && listenKey == key && listenPad == pad;

        /// One big key: the action's own key on it, what it does under it.
        void BindKey(float x, float y, GameKey key, string does, float width = 56, bool gold = false)
        {
            bool on = ListensFor(key, false);
            string name = on ? "…" : KeyBinds.Name(key);
            var cap = Art(panel, gold || on ? "selui-key-on" : width > 100 ? "selui-key-wide" : "selui-key", x, y, width, 54);
            Press(cap, key, false);
            Label(cap.transform, name, name.Length < 3 ? 24 : name.Length < 5 ? 18 : 14, BoardWhite, -6, 0, width + 12, 41, true).alignment = TextAnchor.MiddleCenter;
            if (!string.IsNullOrEmpty(does)) Label(panel, does, 17, Gold, x - 40, y + 55, width + 80, 24).alignment = TextAnchor.MiddleCenter;
        }

        void BindPad(float x, float y, GameKey key, string does, string after = "")
        {
            string name = ListensFor(key, true) ? "…" : KeyBinds.Name(key, true);
            float w = name.Length == 1 ? 30 : 22 + name.Length * (name[0] < 0x80 ? 9.5f : 16);
            var ring = Art(panel, "selui-padbtn", x, y, w, 30);
            Press(ring, key, true);
            Label(ring.transform, name, 15, BoardWhite, 0, -1, w, 30, name[0] < 0x80).alignment = TextAnchor.MiddleCenter;
            if (after != "") Label(panel, after, 15, BoardWhite, x + w + 4, y, 60, 30, true);
            Label(panel, does, 17, Gold, x + w + 8 + after.Length * 9f, y, 100, 30);
        }

        /// What the pad's shoulder button does now, for the picture.
        static string PadDoes(string path)
        {
            foreach (GameKey k in System.Enum.GetValues(typeof(GameKey)))
                if (k != GameKey.Ride && KeyBinds.Has(k, true) && KeyBinds.PathOf(k, true) == path) return KeyBinds.Says(k);
            return path == "<Gamepad>/rightTrigger" ? KeyBinds.Says(GameKey.Fire) : "";
        }

        /// 恢复默认, the note and 返回, and the ways between the caps.
        void KeysFoot(Button[] tabs)
        {
            var reset = Button("恢复默认", 888, 588, 150, () => { KeyBinds.Reset(false); KeyBinds.Reset(true); keyNote = "键盘和手柄都恢复默认了"; Draw(); }, !KeyBinds.AllDefault(false) || !KeyBinds.AllDefault(true), height: 48, fontSize: 20);
            var back = Button("返回", 1056, 588, 140, () => { keyNote = null; Show(settingsOrigin); }, height: 48, fontSize: 20);
            var says = Label(panel, keyNote ?? "点一个键就能换；换成别人在用的，两个互换", 16, keyNote == null ? Muted : Gold, 344, 398, 416, 40);
            says.alignment = TextAnchor.MiddleCenter;
            foreach (var b in keyButtons) b.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            reset.navigation = back.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            for (int i = 0; i < tabs.Length; i++)
                tabs[i].navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = keyButtons[0],
                    selectOnLeft = i > 0 ? tabs[i - 1] : null, selectOnRight = i + 1 < tabs.Length ? tabs[i + 1] : null };
        }

        // ---------------------------------------------------------------- 录搓招

        /// 触屏: the stick and the buttons stand over the page while a 搓招 is recorded (TouchPad).
        internal static bool RecordsMotion => instance && instance.recordSlot >= 0;
        int recordSlot = -1, recordAxes;
        string recordDirs = "", recordNote;
        float recordIdle;
        RectTransform recordRoot, recordRow;
        Text recordSays;

        /// 录搓招 for the slot the selected move sits on (the 搓招 belongs to the slot; a move off the row has none to record).
        void StartRecording()
        {
            var growth = LocalGrowth;
            if (growth == null || studySelected < 0 || studySelected >= studyNodes.Count) return;
            var n = studyNodes[studySelected];
            int slot = n.stage < 1 ? -1 : growth.KeyOf(RunSkillGrowth.Node(n.route, n.stage));
            if (slot < 0) { GameAudio.Play(GameAudio.Cue.Denied); return; }
            recordSlot = slot; recordAxes = 15;   // a direction still held from the menu starts nothing
            recordDirs = ""; recordNote = null; recordIdle = 0f;
            GameAudio.Play(GameAudio.Cue.Click);
            DrawRecording(growth.SlotCommand(slot));
        }

        void DrawRecording(string now)
        {
            const float w = 560, h = 286;
            recordRoot = Box(panel, "录搓招", 0, 0, BoardWidth, BoardHeight);
            var veil = recordRoot.gameObject.AddComponent<Image>();
            veil.color = new Color(.03f, .025f, .02f, .72f);   // also keeps the mouse off the page
            var box = Box(recordRoot, "录制框", (BoardWidth - w) / 2, (BoardHeight - h) / 2, w, h);
            RuneBack(box, 18, 18, .5f);
            Label(box, "录搓招", 26, Cream, 30, 20, 200, 40, true);
            var slot = Label(box, $"技能栏 {recordSlot + 1}", 18, Muted, w - 230, 20, 200, 40);
            slot.alignment = TextAnchor.MiddleRight;
            recordRow = Box(box, "录到的", 0, 82, w, 56);
            Chord(w / 2, 6, 44, MotionKeys(now), recordRow);
            recordSays = Label(box, "", 17, Muted, 30, 146, w - 60, 56);
            recordSays.alignment = TextAnchor.UpperCenter;
            recordSays.lineSpacing = 1.15f;
            bool pad = PadInHand.Now;
            bool glass = PadInHand.Touch;
            Chord(w / 2 - 130, 222, 30, (glass ? "@back" : pad ? "菜单键" : "Esc") + " ~取消", box);
            Chord(w / 2 + 110, 222, 30, (glass ? "@jump" : KeyCap(GameKey.Jump, pad)) + " ~全部恢复默认", box);
            SayRecording();
        }

        void SayRecording()
        {
            bool pad = PadInHand.Now;
            recordSays.text = recordNote ?? (PadInHand.Touch ? $"摇杆上滑 2 到 {SkillCommandCatalog.MaxDirections} 个方向，接着按射击或近战\n→ 是面朝的方向，← 是身后" : $"按 2 到 {SkillCommandCatalog.MaxDirections} 个方向，最后按 {KeyBinds.Name(GameKey.Fire, pad)} 或 {KeyBinds.Name(GameKey.Melee, pad)}\n→ 是面朝的方向，← 是身后");
            recordSays.color = recordNote == null ? Muted : CostShort;
        }

        void EndRecording(bool redraw)
        {
            recordSlot = -1;
            captureEnds = Time.frameCount + 1;
            if (recordRoot) { recordRoot.gameObject.SetActive(false); Destroy(recordRoot.gameObject); }
            recordRoot = null;
            if (redraw) studyDetailShown = -1;   // its keys are drawn again
        }

        void Refuse(string why)
        {
            recordDirs = ""; recordNote = why;
            GameAudio.Play(GameAudio.Cue.Denied);
            Clear(recordRow);
            SayRecording();
        }

        void TickRecording()
        {
            var growth = LocalGrowth;
            recordIdle += Time.unscaledDeltaTime;
            // the board was redrawn or closed under it, or nobody is there
            if (!recordRoot || page != Page.Study || growth == null || recordIdle > 20f) { EndRecording(true); return; }
            if (KeyPressed(Keyboard.current?.escapeKey, KeyCode.Escape) || Gamepad.current?.startButton.wasPressedThisFrame == true)
            {
                GameAudio.Play(GameAudio.Cue.UiBack);
                EndRecording(true);
                return;
            }
            string hero = growth.heroId;
            if (KeyBinds.Down(GameKey.Jump))
            {
                SlotCommands.Save(hero, (string[])SkillCommandCatalog.SlotDefaults.Clone());
                SlotCommands.FollowNow();
                GameAudio.Play(GameAudio.Cue.UiFocus);
                EndRecording(true);
                return;
            }
            if (PadInHand.Touch)
            {   // read as in play: the whole way the thumb went, when the button goes down
                string drawn = TouchMotion.Unpack(TouchPad.Motion(1f), out _), going = TouchPad.Drawing;
                char ends = KeyBinds.Down(GameKey.Fire) ? 'J' : KeyBinds.Down(GameKey.Melee) ? 'K' : '\0';
                if (ends != '\0') { recordIdle = 0f; recordDirs = drawn; FinishRecording(growth, ends); }
                else if (going != recordDirs && going.Length > 0)
                {
                    recordDirs = going; recordNote = null; recordIdle = 0f;
                    Clear(recordRow); Chord(280, 6, 44, MotionKeys(going), recordRow); SayRecording();
                }
                return;
            }
            var walk = KeyBinds.Walk() + (Gamepad.current?.leftStick.ReadValue() ?? Vector2.zero);
            int axes = PlayerController.CombatDirectionMask(walk, recordAxes), pressed = axes & ~recordAxes;
            recordAxes = axes;
            // as in play, two directions pressed in one frame are no step of a 搓招
            char step = pressed switch { 1 => 'U', 2 => 'D', 4 => 'F', 8 => 'B', _ => '\0' };
            if (step != '\0')
            {
                recordIdle = 0f;
                if (recordDirs.Length > 0 && recordDirs[recordDirs.Length - 1] == step) { Refuse("同一个方向不能连着按两次"); return; }
                if (recordDirs.Length >= SkillCommandCatalog.MaxDirections) { Refuse($"最多 {SkillCommandCatalog.MaxDirections} 个方向，重新来"); return; }
                recordDirs += step; recordNote = null;
                GameAudio.Play(GameAudio.Cue.UiFocus);
                Clear(recordRow);
                Chord(280, 6, 44, MotionKeys(recordDirs), recordRow);
                SayRecording();
            }
            char button = KeyBinds.Down(GameKey.Fire) ? 'J' : KeyBinds.Down(GameKey.Melee) ? 'K' : '\0';
            if (button == '\0') return;
            recordIdle = 0f;
            FinishRecording(growth, button);
        }

        void FinishRecording(RunSkillGrowth growth, char button)
        {
            string hero = growth.heroId;
            if (recordDirs.Length < 2) { Refuse("至少按 2 个方向"); return; }
            string motion = recordDirs + button;
            if (motion == "FDK") { Refuse("这一套留给 K+L 那招了"); return; }   // 莲华 and its like, with 连招 on
            var eight = growth.SlotCommandsNow();
            int clash = SlotCommands.Clash(eight, recordSlot, motion);
            if (clash >= 0) { Refuse($"和技能栏 {clash + 1} 的搓招分不开，换一套"); return; }
            SlotCommands.Put(eight, recordSlot, motion);
            SlotCommands.Save(hero, eight);
            SlotCommands.FollowNow();
            GameAudio.Play(GameAudio.Cue.Pickup);
            EndRecording(true);
        }

        /// The recorded 搓招 into this machine's run (solo save, or a request to the host).
        void FollowCommands()
        {
            var growth = LocalGrowth;
            int hero = growth == null ? -1 : LocalHeroIndex;
            if (!LanSession.ValidCharacter(hero)) return;
            SlotCommands.Follow(CharacterDef.Roster[hero].id, growth, (slot, motion) => LanSession.InGame ?
                LanProgress.TryLocalGrowth(LanProgress.GrowthAction.Command, slot, other: SkillCommandCatalog.Code(motion)) :
                growthLevel && growthLevel.SetSoloCommand(slot, motion));
        }

        /// A key for the small caps of Chord: whole when short, else its short form.
        static string KeyCap(GameKey key, bool pad = false)
        {
            string name = KeyBinds.Name(key, pad);
            return name.Length > 3 ? KeyBinds.Short(key, pad) : name;
        }

        /// The same on the glass: one button slid onto 闪避, or held.
        static string TouchChord(int route) => route switch
        {
            0 => "@jump ~→ @hop", 2 => "@fire ~→ @hop", 3 => "~按住 @fire", 4 => "~按住 @melee", 5 => "@melee ~→ @hop", _ => "",
        };

        /// How route `route`'s core is pressed, with the player's own keys; ~ marks a word.
        static string CoreChord(int route) => PadInHand.Touch ? TouchChord(route) : route switch
        {
            0 => $"{KeyCap(GameKey.Jump)} ~+ {KeyCap(GameKey.Hop)}", 2 => $"{KeyCap(GameKey.Fire)} ~+ {KeyCap(GameKey.Hop)}", 3 => "~按住 " + KeyCap(GameKey.Fire),
            4 => "~按住 " + KeyCap(GameKey.Melee), 5 => $"{KeyCap(GameKey.Melee)} ~+ {KeyCap(GameKey.Hop)}", _ => "",
        };
    }
}
