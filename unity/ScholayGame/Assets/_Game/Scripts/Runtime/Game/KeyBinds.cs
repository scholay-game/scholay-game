using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ScholayGame
{
    /// What a key does in play. The order is only this machine's; nothing is saved or sent by number.
    internal enum GameKey
    {
        Up, Down, Left, Right, Fire, Melee, Hop, Jump, Interact, Ride,
        Skill1, Skill2, Skill3, Skill4, Skill5, Skill6, Skill7, Skill8,
        Skills, Gear, Map, Chord, Aim
    }

    /// 键位 (主创 12-26: 键盘手柄都可以自定义): the one place that knows which key or button does what. Each action is an Input System
    /// InputAction with a keyboard and a gamepad binding; the player's own is a binding override, listened for with the
    /// package's binding overrides (设置 → 键位, LanMenu.Rebind) and kept in PlayerPrefs. Play reads the bound control on the
    /// current device, so what a press means did not change. Menus keep their fixed keys (arrows, Enter, Esc, the pad's A and B).
    internal static class KeyBinds
    {
        static string PrefsKey => "game.key-binds.v1." + Hash128.Compute(LanProgress.DataPath);   // a test's data folder keeps its own
        const int Kb = 0, Pad = 1;

        sealed class Bind
        {
            internal GameKey key;
            internal string says;                       // what it does, in words, for the settings page
            internal InputAction action;
            internal string kbAlso, padAlso;            // a second fixed key, as long as no action has taken it
            internal readonly ButtonControl[] found = new ButtonControl[4];
            internal readonly InputDevice[] foundOn = new InputDevice[4];
            internal readonly int[] foundAt = { -1, -1, -1, -1 };
        }

        static readonly Dictionary<GameKey, Bind> binds = new();
        /// Counts up with every change: pictures of keys redraw when it moves.
        internal static int Version { get; private set; }

        static KeyBinds()
        {
            Add(GameKey.Up, "上", "w", null, "upArrow"); Add(GameKey.Down, "下", "s", null, "downArrow");
            Add(GameKey.Left, "左", "a", null, "leftArrow"); Add(GameKey.Right, "右", "d", null, "rightArrow");
            Add(GameKey.Fire, "射击", "j", "buttonWest", null, "rightTrigger");
            Add(GameKey.Melee, "近战", "k", "buttonNorth");
            Add(GameKey.Hop, "闪避", "l", "buttonEast");
            Add(GameKey.Jump, "跳", "space", "buttonSouth");
            Add(GameKey.Interact, "互动", "e", "leftTrigger");
            Add(GameKey.Ride, "上车/开箱", "f", null);      // on a gamepad it is the 互动 button (PadKeyOf)
            for (int i = 0; i < 8; i++) Add(GameKey.Skill1 + i, "技能 " + (i + 1), (i + 1).ToString(), null);
            Add(GameKey.Skills, "技能", "p", "select");
            Add(GameKey.Gear, "装备", "b", "dpad/left");
            Add(GameKey.Map, "地图", "m", "dpad/down");
            Add(GameKey.Chord, "组合招", null, "leftShoulder");
            Add(GameKey.Aim, "技能栏", null, "leftStickPress");
            Load(PlayerPrefs.GetString(PrefsKey, ""));
        }

        static void Add(GameKey key, string says, string kb, string pad, string kbAlso = null, string padAlso = null)
        {
            var action = new InputAction(key.ToString(), InputActionType.Button);
            action.AddBinding(kb == null ? "" : "<Keyboard>/" + kb);
            action.AddBinding(pad == null ? "" : "<Gamepad>/" + pad);
            binds[key] = new Bind { key = key, says = says, action = action,
                kbAlso = kbAlso == null ? null : "<Keyboard>/" + kbAlso, padAlso = padAlso == null ? null : "<Gamepad>/" + padAlso };
        }

        internal static string Says(GameKey key) => key == GameKey.Up || key == GameKey.Down || key == GameKey.Left || key == GameKey.Right ? "往" + binds[key].says : binds[key].says;

        /// A gamepad has one button for 互动 and 上车/开箱.
        static GameKey PadKeyOf(GameKey key) => key == GameKey.Ride ? GameKey.Interact : key;
        internal static bool Has(GameKey key, bool pad) => !string.IsNullOrEmpty(binds[pad ? PadKeyOf(key) : key].action.bindings[pad ? Pad : Kb].path);
        internal static string PathOf(GameKey key, bool pad) => binds[pad ? PadKeyOf(key) : key].action.bindings[pad ? Pad : Kb].effectivePath ?? "";
        internal static bool AtDefault(GameKey key, bool pad = false) => string.IsNullOrEmpty(binds[pad ? PadKeyOf(key) : key].action.bindings[pad ? Pad : Kb].overridePath);

        /// Some action's own binding sits on this path (the fixed second keys then stand back).
        internal static bool Taken(string path)
        {
            foreach (var b in binds.Values) if (b.action.bindings[Kb].effectivePath == path || b.action.bindings[Pad].effectivePath == path) return true;
            return false;
        }

        // ---------------------------------------------------------------- reading

        static ButtonControl Find(Bind b, int which, InputDevice device)
        {
            if (device == null) return null;
            if (b.foundOn[which] == device && b.foundAt[which] == Version) return b.found[which];
            string path = which switch { 0 => b.action.bindings[Kb].effectivePath, 1 => b.action.bindings[Pad].effectivePath, 2 => b.kbAlso, _ => b.padAlso };
            if (which > 1 && path != null && Taken(path)) path = null;
            b.foundOn[which] = device; b.foundAt[which] = Version;
            return b.found[which] = string.IsNullOrEmpty(path) ? null : InputControlPath.TryFindControl(device, path) as ButtonControl;
        }

        static bool Any(GameKey key, bool kb, bool pad, bool down)
        {
            static bool On(ButtonControl c, bool down) => c != null && (down ? c.wasPressedThisFrame : c.isPressed);
            if (kb && Keyboard.current is { } k)
            {
                var b = binds[key];
                if (On(Find(b, 0, k), down) || On(Find(b, 2, k), down)) return true;
            }
            if (pad && Gamepad.current is { } g)
            {
                var b = binds[PadKeyOf(key)];
                if (On(Find(b, 1, g), down) || On(Find(b, 3, g), down)) return true;
            }
            return false;
        }

        // the touch buttons count as the player's keyboard (TouchPad)
        static bool Touch(GameKey key, bool down) => TouchPad.Live && (down ? TouchPad.Down(key) : TouchPad.Held(key));

        /// The key went down this frame (`kb`, `pad`: on which device).
        internal static bool Down(GameKey key, bool kb = true, bool pad = true) => Any(key, kb, pad, true) || kb && Touch(key, true);
        internal static bool Held(GameKey key, bool kb = true, bool pad = true) => Any(key, kb, pad, false) || kb && Touch(key, false);

        /// The four walking keys as a direction, not yet clamped; or the touch stick.
        internal static Vector2 Walk()
        {
            var move = TouchPad.Stick;
            if (Held(GameKey.Left, pad: false)) move.x -= 1;
            if (Held(GameKey.Right, pad: false)) move.x += 1;
            if (Held(GameKey.Up, pad: false)) move.y += 1;
            if (Held(GameKey.Down, pad: false)) move.y -= 1;
            return move;
        }

        /// The number key (0-7) of a quick slot going down this frame, or -1.
        internal static int SkillDown()
        {
            int hit = -1;
            for (int i = 0; i < 8; i++) if (Down(GameKey.Skill1 + i, pad: false)) hit = i;
            return hit;
        }

        // ---------------------------------------------------------------- names

        static string NameOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "—";
            string name = path.Substring(path.IndexOf('/') + 1);
            if (path[1] == 'G')
                return name switch
                {
                    "buttonSouth" => "A", "buttonEast" => "B", "buttonWest" => "X", "buttonNorth" => "Y",
                    "leftShoulder" => "LB", "rightShoulder" => "RB", "leftTrigger" => "LT", "rightTrigger" => "RT",
                    "leftStickPress" => "L3", "rightStickPress" => "R3", "select" => "视图键", "start" => "菜单键",
                    "dpad/up" => "十字↑", "dpad/down" => "十字↓", "dpad/left" => "十字←", "dpad/right" => "十字→", _ => name,
                };
            switch (name)
            {
                case "space": return "空格"; case "upArrow": return "↑"; case "downArrow": return "↓"; case "leftArrow": return "←"; case "rightArrow": return "→";
                case "leftShift": return "左Shift"; case "rightShift": return "右Shift"; case "leftCtrl": return "左Ctrl"; case "rightCtrl": return "右Ctrl";
                case "leftAlt": return "左Alt"; case "rightAlt": return "右Alt"; case "backspace": return "退格"; case "capsLock": return "Caps"; case "tab": return "Tab";
                case "semicolon": return ";"; case "quote": return "'"; case "comma": return ","; case "period": return "."; case "slash": return "/"; case "backslash": return "\\";
                case "leftBracket": return "["; case "rightBracket": return "]"; case "minus": return "-"; case "equals": return "="; case "backquote": return "`";
                case "insert": return "Ins"; case "delete": return "Del"; case "home": return "Home"; case "end": return "End"; case "pageUp": return "PgUp"; case "pageDown": return "PgDn";
            }
            if (name.StartsWith("numpad", StringComparison.Ordinal))
                return "小" + name.Substring(6) switch { "Plus" => "+", "Minus" => "-", "Multiply" => "*", "Divide" => "/", "Period" => ".", "Equals" => "=", var n => n };
            return name.ToUpperInvariant();
        }

        /// The key's name as a key cap carries it.
        internal static string Name(GameKey key, bool pad = false) => !pad && PadInHand.Touch ? TouchName(key) : NameOf(PathOf(key, pad));

        /// On a phone in the fingers the sentences name the button on the glass; a skill's is its place there.
        static string TouchName(GameKey key) => key switch
        {
            GameKey.Fire => "射击", GameKey.Melee => "近战", GameKey.Hop => "闪避", GameKey.Jump => "跳", GameKey.Interact or GameKey.Ride => "互动",
            GameKey.Skills => "技能", GameKey.Gear => "装备", GameKey.Map => "小地图", >= GameKey.Skill1 and <= GameKey.Skill8 => (key - GameKey.Skill1 + 1).ToString(),
            _ => NameOf(PathOf(key, false)),
        };

        /// The same in at most two or so letters, for the small caps on the HUD.
        internal static string Short(GameKey key, bool pad = false)
        {
            string name = Name(key, pad);
            return name switch
            {
                "空格" => "空", "左Shift" or "右Shift" => "Sh", "左Ctrl" or "右Ctrl" => "Ct", "左Alt" or "右Alt" => "Al", "退格" => "退", "Caps" => "Cp", "Tab" => "Tb",
                "视图键" => "视", _ => name.StartsWith("十字", StringComparison.Ordinal) ? name.Substring(2) : name.Length > 3 ? name.Substring(0, 2) : name,
            };
        }

        /// The action a built-in key letter stands for in the game's own data (a 搓招 ends in J or K, the hints say E and F).
        internal static GameKey? OfLetter(char letter) => letter switch
        {
            'J' => GameKey.Fire, 'K' => GameKey.Melee, 'L' => GameKey.Hop, ' ' => GameKey.Jump, 'E' => GameKey.Interact, 'F' => GameKey.Ride,
            'P' => GameKey.Skills, 'B' => GameKey.Gear, 'M' => GameKey.Map, >= '1' and <= '8' => GameKey.Skill1 + (letter - '1'), _ => null,
        };

        /// A sentence written with the built-in keys (「按住 J 蓄力」), with the player's own keys in their place.
        internal static string Say(string text)
        {
            if (string.IsNullOrEmpty(text) || AllDefault(false) && !PadInHand.Touch) return text;
            static bool Latin(char c) => c < 0x80 && char.IsLetterOrDigit(c);
            var made = new StringBuilder(text.Length + 8);
            string space = Name(GameKey.Jump);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '空' && i + 1 < text.Length && text[i + 1] == '格') { made.Append(space); i++; continue; }
                bool alone = "JKLEFPM".IndexOf(text[i]) >= 0 && (i == 0 || !Latin(text[i - 1])) && (i + 1 == text.Length || !Latin(text[i + 1]));
                if (alone && OfLetter(text[i]) is { } key) made.Append(Name(key)); else made.Append(text[i]);
            }
            return made.ToString();
        }

        // ---------------------------------------------------------------- changing

        internal static bool AllDefault(bool pad)
        {
            foreach (var b in binds.Values) if (!string.IsNullOrEmpty(b.action.bindings[pad ? Pad : Kb].overridePath)) return false;
            return true;
        }

        static readonly HashSet<string> PadButtons = new() { "buttonSouth", "buttonEast", "buttonWest", "buttonNorth", "leftShoulder", "rightShoulder",
            "leftTrigger", "rightTrigger", "leftStickPress", "rightStickPress", "select", "dpad/up", "dpad/down", "dpad/left", "dpad/right" };
        // Esc and Enter open the menu and the chat, F2 and F3 are the test keys, the rest never reach a game
        static readonly HashSet<string> KeysKept = new() { "escape", "enter", "numpadEnter", "anyKey", "f2", "f3", "leftMeta", "rightMeta", "contextMenu", "printScreen", "scrollLock", "pause", "numLock", "IMESelected" };

        internal static bool Allowed(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path.StartsWith("<Gamepad>/", StringComparison.Ordinal)) return PadButtons.Contains(path.Substring(10));
            return path.StartsWith("<Keyboard>/", StringComparison.Ordinal) && !KeysKept.Contains(path.Substring(11));
        }

        /// `key` takes `path`; an action that had it takes this one's old key and is returned (null: nobody had it).
        internal static GameKey? Set(GameKey key, bool pad, string path)
        {
            if (!Allowed(path) || !Has(key, pad)) return null;
            key = pad ? PadKeyOf(key) : key;
            string old = PathOf(key, pad);
            if (old == path) return null;
            GameKey? other = null;
            foreach (var b in binds.Values)
                if (b.key != key && PathOf(b.key, pad) == path && (!pad || PadKeyOf(b.key) == b.key)) { other = b.key; break; }
            Override(binds[key], pad ? Pad : Kb, path);
            if (other is { } o) Override(binds[o], pad ? Pad : Kb, old);
            Store();
            return other;
        }

        static void Override(Bind b, int which, string path)
        {
            if (b.action.bindings[which].path == path) b.action.RemoveBindingOverride(which);
            else b.action.ApplyBindingOverride(which, path);
        }

        internal static void Reset(bool pad)
        {
            foreach (var b in binds.Values) b.action.RemoveBindingOverride(pad ? Pad : Kb);
            Store();
        }

        static void Store()
        {
            Version++;
            if (Trying) return;
            PlayerPrefs.SetString(PrefsKey, Written());
            PlayerPrefs.Save();
        }

        /// Only what the player changed, one per line: "Fire|<Keyboard>/u".
        internal static string Written()
        {
            var made = new StringBuilder();
            foreach (var b in binds.Values)
                for (int i = 0; i < 2; i++)
                    if (!string.IsNullOrEmpty(b.action.bindings[i].overridePath)) made.Append(b.key).Append('|').Append(b.action.bindings[i].overridePath).Append('\n');
            return made.ToString();
        }

        /// The written form back; a line this version does not know, or two actions on one key, falls back to the defaults.
        internal static void Load(string written)
        {
            foreach (var b in binds.Values) { b.action.RemoveBindingOverride(Kb); b.action.RemoveBindingOverride(Pad); }
            foreach (string line in (written ?? "").Split('\n'))
            {
                int cut = line.IndexOf('|');
                if (cut <= 0 || !Enum.TryParse(line.Substring(0, cut), out GameKey key) || !binds.TryGetValue(key, out var b)) continue;
                string path = line.Substring(cut + 1);
                bool pad = path.StartsWith("<Gamepad>", StringComparison.Ordinal);
                if (Allowed(path) && !string.IsNullOrEmpty(b.action.bindings[pad ? Pad : Kb].path)) Override(b, pad ? Pad : Kb, path);
            }
            foreach (bool pad in new[] { false, true })
            {
                var seen = new HashSet<string>();
                foreach (var b in binds.Values)
                    if (Has(b.key, pad) && PadOnly(b.key, pad) && !seen.Add(PathOf(b.key, pad)))
                    {
                        foreach (var x in binds.Values) x.action.RemoveBindingOverride(pad ? Pad : Kb);
                        break;
                    }
            }
            Version++;
        }
        static bool PadOnly(GameKey key, bool pad) => !pad || PadKeyOf(key) == key;

        /// For the checks: changes are made but not written down.
        internal static bool Trying;

        /// The next key (or gamepad button) going down, read the way play reads its keys, once a frame: its path, "" for Esc or the
        /// pad's Start (give up), null while nothing came. The package's own PerformInteractiveRebinding gave up at once on the
        /// office's x86 machines (12-26), on the keyboard and on the pad, where these reads work.
        internal static string Heard(bool pad)
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) return "";
            if (pad)
            {
                var g = Gamepad.current;
                if (g == null) return null;
                if (g.startButton.wasPressedThisFrame) return "";
                foreach (string name in PadButtons)
                    if (InputControlPath.TryFindControl(g, "<Gamepad>/" + name) is ButtonControl b && b.wasPressedThisFrame) return "<Gamepad>/" + name;
                return null;
            }
            if (kb == null) return null;
            foreach (var k in kb.allKeys) if (k.wasPressedThisFrame) return "<Keyboard>/" + k.name;
            return null;
        }
    }
}
