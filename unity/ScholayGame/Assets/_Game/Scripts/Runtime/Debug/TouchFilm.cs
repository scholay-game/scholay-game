#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ScholayGame
{
    /// Fingers for the touch buttons (TouchPad), put into the Input System as a screen would: the check that every button does what its
    /// key does, and a fight played by them for a film. On a phone: launch argument -touch-check or -touch-film (iPhone: SCHOLAY_ARGS).
    /// In the editor: DevApi ?a=touch&k=check|film|on|off, in a solo fight room.
    sealed partial class TouchFilm : MonoBehaviour
    {
        static TouchFilm running;
        readonly Dictionary<int, Vector2> down = new();
        readonly Dictionary<int, RectTransform> dots = new();
        int lastId = 9000, failed;
        Touchscreen screen;
        bool added, showDots;
        Canvas canvas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = LaunchArgs.Get();
            bool film = System.Array.IndexOf(args, "-touch-film") >= 0, check = System.Array.IndexOf(args, "-touch-check") >= 0;
            if (System.Array.IndexOf(args, "-haptic-cost") >= 0) Make().StartCoroutine(running.FromLobby(false, false, true));
            if (film || check) Make().StartCoroutine(running.FromLobby(check, film));
        }
        static TouchFilm Make()
        {
            if (running) DestroyImmediate(running.gameObject);   // now: its touchscreen goes with it
            var go = new GameObject("TouchFilm");
            DontDestroyOnLoad(go);
            return running = go.AddComponent<TouchFilm>();
        }

        internal static bool Do(string what)
        {
            if (what == "off") { TouchPad.End(); return true; }
            if (what == "motion") return TouchMotionCheck.Run() == "ok";
            TouchPad.Begin(); PadInHand.Touched();
            if (what != null && (what.StartsWith("tap") || what.StartsWith("hold")))
            {   // tap:Skills = that button; tap:.5,.4 = a point of the screen, from its lower left; hold = the same for five seconds
                string at = what.Substring(what.IndexOf(':') + 1); var xy = at.Split(',');
                if (xy.Length != 2 && TouchPad.At(at) == null) return false;
                var film = running ? running : Make();
                film.StartCoroutine(film.TapAt(at, xy, what[0] == 'h' ? 5f : .09f));
                return true;
            }
            if (what == "draw") { (running ? running : Make()).StartCoroutine(running.Steps(11)); return true; }   // 下 前 + 射击 on the stick
            if (what == "ready") { (running ? running : Make()).StartCoroutine(running.Ready()); return true; }
            if (what == "keys") { LanMenu.DevTouchKeys(); return true; }
            if (what == "sound") { LanMenu.DevSound(); return true; }
            if (what == "play") { LanMenu.DevPlay(); return true; }
            if (what != null && what.StartsWith("scheme")) { TouchPad.UseScheme(what[^1] - '1'); return true; }
            if (what != null && what.StartsWith("ring")) { (running ? running : Make()).StartCoroutine(running.Ring(what[^1] - '1', 5f)); return true; }
            if (what is "buzz" or "buzzdown" or "buzzcost") { Make().StartCoroutine(what == "buzz" ? running.Buzzes() : what == "buzzdown" ? running.BuzzDown() : running.BuzzCost()); return true; }
            if (what != null && what.StartsWith("story")) { Make().StartCoroutine(running.Tells(what.Substring(5).TrimStart(':'))); return true; }   // story:<dir for pictures>
            if (what is "check" or "film") Make().StartCoroutine(what == "check" ? running.Check() : running.Fight(24f));
            return true;
        }

        void Awake()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            screen = Touchscreen.current;
            if (screen == null) { screen = InputSystem.AddDevice<Touchscreen>("test touchscreen"); added = true; }
        }
        void OnDestroy() { if (added && screen.added) InputSystem.RemoveDevice(screen); }

        // ---------------------------------------------------------------- fingers

        void Send(int id, Vector2 at, UnityEngine.InputSystem.TouchPhase phase)
        {
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, position = at, phase = phase });
            if (!showDots) return;
            if (phase == UnityEngine.InputSystem.TouchPhase.Ended) { if (dots.Remove(id, out var gone)) Destroy(gone.gameObject); return; }
            if (!canvas) { canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 960; }
            if (!dots.TryGetValue(id, out var dot))
            {
                var image = new GameObject("手指", typeof(RectTransform)).AddComponent<Image>();
                image.transform.SetParent(transform, false); image.raycastTarget = false;
                image.sprite = GameSprites.Get("selui-disc"); image.color = new Color(1f, 1f, 1f, .55f);
                dot = dots[id] = image.rectTransform; dot.anchorMin = dot.anchorMax = Vector2.zero; dot.sizeDelta = Vector2.one * 56f * TouchPad.Unit;
            }
            dot.anchoredPosition = at;
        }
        int Down(Vector2 at) { int id = ++lastId; down[id] = at; Send(id, at, UnityEngine.InputSystem.TouchPhase.Began); return id; }
        int Down(string button) => Down(TouchPad.At(button) ?? Vector2.zero);
        void Move(int id, Vector2 at) { if (down.ContainsKey(id)) { down[id] = at; Send(id, at, UnityEngine.InputSystem.TouchPhase.Moved); } }
        void Up(int id) { if (down.Remove(id, out var at)) Send(id, at, UnityEngine.InputSystem.TouchPhase.Ended); }

        IEnumerator Tap(string button, float seconds = .07f)
        {
            var at = TouchPad.At(button);
            if (at == null) yield break;
            int id = Down(at.Value);
            yield return new WaitForSecondsRealtime(seconds);   // 菜单 stops the clock
            Up(id);
            yield return null;
        }
        IEnumerator TapAt(string button, string[] xy, float seconds)
        {
            yield return null;   // the game's own frame: outside it Screen is the editor window's
            int id = Down(xy.Length == 2 ? new Vector2(float.Parse(xy[0]) * Screen.width, float.Parse(xy[1]) * Screen.height) : TouchPad.At(button) ?? default);
            yield return new WaitForSecondsRealtime(seconds);
            Up(id);
        }
        /// 短滑: `from` pressed, then a quick little way towards `to` and held there a moment; `wait` seconds between, `off` degrees beside it.
        IEnumerator Slide(string from, string to = "Hop", float wait = .05f, float off = 0f, float stay = .15f)
        {
            Vector2 a = TouchPad.At(from) ?? default, b = TouchPad.At(to) ?? default;
            Vector2 way = Quaternion.Euler(0, 0, off) * (b - a).normalized * TouchPad.FlickPixels * 1.25f;
            int id = Down(a);
            yield return new WaitForSecondsRealtime(wait);
            for (int i = 1; i <= 2; i++) { Move(id, a + way * i / 2f); yield return null; }
            yield return new WaitForSeconds(stay);
            Up(id);
            yield return null;
        }
        /// The sliding key held towards quick slot `key` (0-7); `back`: to the middle again before the finger lifts.
        IEnumerator Ring(int key, float stay = .1f, bool back = false)
        {
            Vector2 a = TouchPad.At("Slide") ?? default, b = TouchPad.RingSpot(key);
            int id = Down(a); yield return null;
            for (int i = 1; i <= 3; i++) { Move(id, Vector2.Lerp(a, b, i / 3f)); yield return null; }
            yield return new WaitForSecondsRealtime(stay);
            if (back) { Move(id, a); yield return null; yield return null; }
            Up(id);
            yield return null;
        }
        /// For two machines (LanPlaytest.Touch): what it is, and what the host then counts (c a chord, h a held K, p at the jump's peak, j a full charge, s a skill).
        internal static readonly (string what, char counts)[] Plays = {
            ("长按J on the row", 'j'), ("射击 → 闪避 at once", 'c'), ("射击 → 闪避 after 0.14 s", 'c'), ("闪避 → 射击", 'c'), ("近战 → 闪避", 'c'), ("闪避 → 近战", 'c'),
            ("跳 → 闪避", 'p'), ("长按K on the row", 'h'), ("K+L on the row", 'c'), ("the sliding key", 's'), ("the row's last quick skill", 's'), ("下 前 + 射击", 's') };   // each quick slot once: one still in use is not cast again
        internal static void Play(int step) { var f = running ? running : Make(); PadInHand.Touched(); f.StartCoroutine(f.Steps(step)); }
        /// The `nth` filled quick slot after the first, or the last there is.
        static int Quick(int nth)
        {
            int found = 0; string all = "";
            for (int k = 0; k < 8; k++) if (TouchPad.HasSkill(k)) { all += " " + (k + 1); if (k > 0 && nth-- > 0) found = k; }
            Debug.Log($"[Touch] quick slots with a move:{all}; {found + 1} is pressed");
            return found;
        }
        IEnumerator Steps(int step)
        {
            yield return null;
            switch (step)
            {
                case 0: yield return Tap("Cell" + PlayerController.ChargeSlot); break;
                case 1: yield return Slide("Fire", wait: .03f); break;
                case 2: yield return Slide("Fire", wait: .14f); break;
                case 3: yield return Slide("Hop", "Fire", .08f); break;
                case 4: yield return Slide("Melee", wait: .12f); break;
                case 5: yield return Slide("Hop", "Melee", .12f); break;
                case 6: yield return Slide("Jump", wait: .06f); break;
                case 11:
                    var rest = TouchPad.At("Stick") ?? default; float reach = 105f * TouchPad.Unit;
                    int walk = Down(rest); yield return null; yield return null;
                    Move(walk, rest + new Vector2(14f, -reach)); yield return new WaitForSecondsRealtime(.1f);
                    Move(walk, rest + new Vector2(reach * .7f, -reach * .7f)); yield return null; yield return null;
                    Move(walk, rest + new Vector2(reach, -18f)); yield return new WaitForSecondsRealtime(.07f);
                    int fire = Down("Fire"); yield return new WaitForSecondsRealtime(.1f); Up(fire); Up(walk);
                    break;
                case 9: yield return Ring(Quick(1)); break;
                case 10: yield return Tap("Cell" + (SkillLoadout.Cores + Quick(9))); break;
                case 7: yield return Tap("Cell" + PlayerController.TechniqueSlot); break;
                case 8: yield return Tap("Cell" + PlayerController.ComboSlot); break;
            }
        }
        IEnumerator Ready()
        {
            var maze = CampaignState.Current;
            foreach (string cell in maze.MazeRoomCells()) if (maze.MazeCode(cell) == "王") { Order("mazejump", "k", cell); break; }
            yield return Room();
            Dev.God = true; Enemy.AiPaused = true; AllSkills();
            Debug.Log("[Touch] READY");
        }

        // ---------------------------------------------------------------- getting there

        static PlayerController Hero => LevelHud.Level ? LevelHud.Level.Player : null;
        static string Order(string action, params string[] pairs)
        {
            var q = new Dictionary<string, string> { ["a"] = action };
            for (int i = 0; i + 1 < pairs.Length; i += 2) q[pairs[i]] = pairs[i + 1];
            return DevApi.Handle("/api/do", q);
        }

        IEnumerator FromLobby(bool check, bool film, bool cost = false)
        {
            TouchPad.Begin();
            yield return new WaitForSecondsRealtime(8f);
            Order("campaign", "v", "1", "hero", "0");
            yield return Room();
            // the menu's start lands in the camp: from there to the chapter, and into its boss's room
            Order("campaign", "v", "1");
            yield return Room();
            var maze = CampaignState.Current;
            foreach (string cell in maze.MazeRoomCells()) if (maze.MazeCode(cell) == "王") { Order("mazejump", "k", cell); break; }
            yield return Room();
            if (check) yield return Check();
            if (film) yield return Fight(30f);
            if (cost) { yield return Tour(); yield return BuzzCost(); }
            Debug.Log("[Touch] DONE");
        }

        static IEnumerator Room()
        {
            yield return new WaitForSecondsRealtime(3f);
            for (float until = Time.realtimeSinceStartup + 60f; !TouchPad.Fighting && Time.realtimeSinceStartup < until;) yield return new WaitForSecondsRealtime(.5f);
            yield return new WaitForSecondsRealtime(3f);
        }

        /// Every move of the hero, the eight quick slots filled.
        static void AllSkills()
        {
            var level = LevelHud.Level; var growth = level ? level.SoloGrowth : null;
            if (growth == null) return;
            for (int n = 0; n < RunSkillGrowth.Nodes; n++) growth.levels[n] = Mathf.Max(1, growth.levels[n]);
            int key = 0;
            for (int n = 0; n < RunSkillGrowth.Nodes && key < 8; n++) if (n % RunSkillGrowth.Stages is 1 or 2) level.PlaceSoloKey(key++, n);
        }

        // ---------------------------------------------------------------- the check

        void Say(bool ok, string what) { if (!ok) failed++; Debug.Log("[Touch] " + (ok ? "PASS " : "FAIL ") + what); }

        IEnumerator Check()
        {
            failed = 0;
            bool god = Dev.God, paused = Enemy.AiPaused;
            Dev.God = true; Enemy.AiPaused = true;
            AllSkills();
            yield return new WaitForSeconds(.6f);
            var p = Hero;
            if (!p || !TouchPad.Fighting) { Say(false, "the buttons are up in a fight room"); yield break; }
            Say(true, "the buttons are up in a fight room");

            // the stick, with a second finger shooting
            p.Teleport(0f, p.Depth, 1f); yield return new WaitForSeconds(.2f);
            float x = p.X; int shots = p.ShotsFired;
            Vector2 rest = TouchPad.At("Stick") ?? default;
            int walk = Down(rest + new Vector2(30f, 20f)); yield return null;
            Move(walk, rest + new Vector2(150f, 26f) * TouchPad.Unit); yield return new WaitForSeconds(.4f);
            yield return Tap("Fire"); yield return new WaitForSeconds(.7f);   // 牛犀犀 winds the bat up first
            Say(p.X > x + .5f, $"the stick walks ({p.X - x:0.00})");
            Say(p.ShotsFired > shots, "射击 with the other thumb while walking");
            Up(walk); yield return new WaitForSeconds(.5f);
            x = p.X; yield return new WaitForSeconds(.2f);
            Say(Mathf.Abs(p.X - x) < .05f, "the finger up, he stands");

            // the base stays under a thumb that runs far off
            walk = Down(rest); yield return null; yield return null;
            var foot = TouchPad.StickFoot;
            Move(walk, rest + new Vector2(420f, 0f) * TouchPad.Unit); yield return new WaitForSeconds(.15f);
            Say((TouchPad.StickFoot - foot).magnitude < 1f, "the stick's base is not dragged along");
            Up(walk); yield return new WaitForSeconds(.4f);

            // 搓招 off the stick: 下 前 + 射击 is quick slot 1's; 前 held and 射击 is only a shot
            p.Teleport(0f, p.Depth, 1f); yield return new WaitForSeconds(.3f);
            string first = p.CommandSkillOf("DF", 'J'); float reach = 105f * TouchPad.Unit;
            walk = Down(rest); yield return null; yield return null;
            Move(walk, rest + new Vector2(14f, -reach)); yield return new WaitForSecondsRealtime(.1f);
            Move(walk, rest + new Vector2(reach * .7f, -reach * .7f)); yield return null; yield return null;
            Move(walk, rest + new Vector2(reach, -18f)); yield return new WaitForSecondsRealtime(.07f);
            int fire = Down("Fire"); string cast = null;
            for (float t = 0; t < .5f; t += Time.deltaTime) { cast ??= p.CastingSkill?.id; yield return null; }
            Up(fire); Up(walk);
            Say(first != null && cast == first, $"下 前 + 射击 casts quick slot 1 ({first}: {cast ?? "nothing"})");
            for (float t = 0; t < 4f && (p.CastingSkill != null || p.State != PlayerState.Free); t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(.4f);
            walk = Down(rest); yield return null; yield return null;
            Move(walk, rest + new Vector2(reach, 0f)); yield return new WaitForSeconds(.6f);
            fire = Down("Fire"); cast = null;
            for (float t = 0; t < .15f; t += Time.deltaTime) { cast ??= p.CastingSkill?.id; yield return null; }
            Up(fire); Up(walk); yield return new WaitForSeconds(.6f);
            Say(cast == null, "walking and 射击 is no 搓招");

            int hold = Down("Fire"); bool charging = false;
            for (float t = 0; t < .6f; t += Time.deltaTime) { charging |= p.IsChargingRanged; yield return null; }
            shots = p.ShotsFired; Up(hold); yield return new WaitForSeconds(.5f);
            Say(charging && p.ShotsFired > shots, "射击 held charges, let go it fires");

            yield return Tap("Jump"); yield return new WaitForSeconds(.1f);
            Say(p.State == PlayerState.Air, "跳"); yield return new WaitForSeconds(1f);
            var before = p.State; bool moved = false;
            yield return Tap("Hop"); for (float t = 0; t < .3f; t += Time.deltaTime) { moved |= p.State != PlayerState.Free; yield return null; }
            Say(moved, $"闪避 (from {before})"); yield return new WaitForSeconds(.9f);
            moved = false;
            yield return Tap("Melee"); for (float t = 0; t < .3f; t += Time.deltaTime) { moved |= p.State != PlayerState.Free; yield return null; }
            Say(moved, "近战"); yield return new WaitForSeconds(.8f);
            bool stance = false; hold = Down("Melee");
            for (float t = 0; t < .5f; t += Time.deltaTime) { stance |= p.InCatchStance; yield return null; }
            Up(hold); Say(stance, "近战 held: 接招"); yield return new WaitForSeconds(1.6f);

            void Cool() { foreach (var s in p.Skills) if (s != null) s.ReadyAt = 0f; p.ResetEvadeCooldown(); }
            IEnumerator Rest()
            {
                for (float t = 0; t < 9f && (p.CastingSkill != null || p.State != PlayerState.Free || t < .2f || !p.TriggerReady(PlayerController.ComboSlot) || !p.TriggerReady(PlayerController.TechniqueSlot)); t += Time.deltaTime) { Cool(); yield return null; }
                yield return new WaitForSeconds(.5f); Cool(); yield return null; yield return null;
            }
            yield return Rest();
            shots = p.ShotsFired; yield return Tap("Cell" + PlayerController.ChargeSlot);
            float took = 0f; string trail = ""; while (took < 3f && TouchPad.Automatic) { took += Time.deltaTime; string now = $"{p.State}{(p.RangedChargeProgress >= 0f ? "+charge" : "")}{(KeyBinds.Held(GameKey.Fire) ? "" : " J up")}"; if (!trail.EndsWith(now)) trail += $" {took:0.00} {now}"; yield return null; }
            yield return new WaitForSeconds(.5f);
            Say(p.ShotsFired > shots && p.LastRangedPower > 1.2f, $"长按 J on the row: charged full and let go after {took:0.00} s (power {p.LastRangedPower:0.0}, {p.ShotsFired - shots} shots;{trail}; {p.State})");
            yield return Rest(); yield return new WaitForSeconds(1f);
            shots = p.ShotsFired; yield return Tap("Cell" + PlayerController.ChargeSlot); yield return new WaitForSeconds(.5f);
            yield return Tap("Hop"); yield return new WaitForSeconds(1.2f);
            Say(p.ShotsFired == shots && !TouchPad.Automatic, $"闪避 breaks the charge off, no shot ({p.ShotsFired - shots}, {p.State})");
            foreach (var (from, to) in new[] { ("Fire", "Hop"), ("Hop", "Fire"), ("Melee", "Hop"), ("Hop", "Melee"), ("Jump", "Hop") })
                foreach (float wait in new[] { .03f, .17f })
                {
                    yield return Rest();
                    int casts = p.ChordCasts + p.ApexCasts; string hint = null, was = $"{p.State} cast {p.CastingSkill != null} J+L {p.TriggerReady(PlayerController.RapidSlot)} K+L {p.TriggerReady(PlayerController.ComboSlot)} air {p.TriggerReady(PlayerController.RideSlot, air: true)}", then = "";
                    var slide = StartCoroutine(Slide(from, to, wait));
                    for (float t = 0; t < .7f; t += Time.deltaTime) { hint ??= TouchPad.HintShown; string now = p.State + (p.CastingSkill != null ? "+cast" : "") + (p.TriggerReady(PlayerController.ComboSlot) ? "+kl" : ""); if (!then.EndsWith(now)) then += " " + now; yield return null; }
                    yield return slide;
                    Say(p.ChordCasts + p.ApexCasts == casts + 1 && hint == to, $"{from} → {to}, {wait:0.00} s after the press: the two together (its picture on {hint ?? "nothing"}; before: {was};{then})");
                }
            yield return Rest();
            int none = p.ChordCasts;
            yield return Slide("Fire", wait: .34f); yield return Rest();
            Say(p.ChordCasts == none, "射击 held first, then moved: only a charge");
            yield return Slide("Fire", off: 80f); yield return Rest(); yield return Slide("Melee", off: 100f); yield return Rest();
            Say(p.ChordCasts == none, "a slide some other way is none");
            var levels = LevelHud.Level.SoloGrowth.levels; int core = RunSkillGrowth.Node(PlayerController.RapidSlot, 0), had = levels[core];
            levels[core] = 0; yield return new WaitForSeconds(.3f); yield return Slide("Fire"); yield return Rest();
            Say(p.ChordCasts == none, "J+L not learned: the slide is only a shot"); levels[core] = had; yield return new WaitForSeconds(.3f);

            foreach (string kind in new[] { "Ring", "Cell", "Skill" })
            {
                if (kind == "Skill") { TouchPad.UseScheme(1); yield return null; }
                int right = 0; string wrong = "";
                for (int k = 0; k < 8; k++)
                {
                    int seen = -1; Cool();
                    var tap = StartCoroutine(kind == "Ring" ? Ring(k, .05f) : Tap(kind + (kind == "Cell" ? SkillLoadout.Cores + k : k + 1), .1f));
                    for (float t = 0; t < 1f && seen < 0; t += Time.deltaTime) { seen = KeyBinds.SkillDown(); yield return null; }
                    yield return tap;
                    if (seen == k) right++; else wrong += $" {k + 1}->{seen + 1}";
                    if (p.State != PlayerState.Free) yield return new WaitForSeconds(.3f);
                }
                Say(right == 8, $"{right} of 8 skills answer to {kind switch { "Ring" => "the sliding key", "Cell" => "the row", _ => "their own button" }}{wrong}");
            }
            TouchPad.UseScheme(0); yield return Rest();
            bool pressed = false; var cancel = StartCoroutine(Ring(2, .1f, true));
            for (float t = 0; t < .5f; t += Time.deltaTime) { pressed |= KeyBinds.SkillDown() >= 0; yield return null; }
            yield return cancel; Say(!pressed, "back to the middle: nothing is cast");

            // the row's six cores
            foreach (var (route, name) in new[] { (PlayerController.RapidSlot, "J+L"), (PlayerController.ComboSlot, "K+L"), (PlayerController.TechniqueSlot, "长按 K") })
            {
                yield return Rest();
                int Count() => p.ChordCasts + p.HoldCasts + p.ApexCasts;
                int casts = Count(); yield return Tap("Cell" + route); yield return new WaitForSeconds(1f);
                Say(Count() == casts + 1, name + " on the row: one tap casts it");
            }
            yield return Rest();
            int all = p.ChordCasts + p.HoldCasts + p.ApexCasts; yield return Tap("Cell" + PlayerController.SummonSlot); yield return new WaitForSeconds(.4f);
            Say(p.ChordCasts + p.HoldCasts + p.ApexCasts == all && p.State == PlayerState.Free, $"the passive on the row is only looked at ({p.State})");
            yield return Rest(); all = p.ApexCasts; yield return Tap("Cell" + PlayerController.RideSlot); yield return new WaitForSeconds(1f);
            Say(p.ApexCasts == all + 1, "空格+L on the row: one tap casts it"); yield return new WaitForSeconds(6f);

            yield return Keys();
            yield return new WaitForSeconds(1f);
            yield return Tap("Back"); yield return new WaitForSecondsRealtime(.4f);
            Say(LanMenu.BlocksInput && !TouchPad.Fighting, "菜单 opens the pause page and the buttons go");
            int close = Down("Back"); yield return null; yield return null; Up(close); yield return new WaitForSecondsRealtime(.4f);
            Say(!LanMenu.BlocksInput && TouchPad.Fighting, "返回 closes it and they are back");
            // a gamepad plugged in, a finger again, the gamepad used, the gamepad gone
            var gamepad = InputSystem.AddDevice<Gamepad>("test gamepad"); yield return new WaitForSecondsRealtime(.2f);
            Say(!TouchPad.Fighting && !PadInHand.Touch, "a gamepad plugged in: the buttons go");
            int back = Down(new Vector2(Screen.width * .5f, Screen.height * .5f)); yield return null; yield return null; Up(back); yield return new WaitForSecondsRealtime(.2f);
            Say(TouchPad.Fighting, "a finger on the glass: they are back");
            InputSystem.QueueStateEvent(gamepad, new GamepadState { leftStick = Vector2.right }); yield return null; yield return null;
            InputSystem.QueueStateEvent(gamepad, new GamepadState()); yield return new WaitForSecondsRealtime(.2f);
            Say(!TouchPad.Fighting, "the gamepad's stick: they go");
            InputSystem.RemoveDevice(gamepad); yield return new WaitForSecondsRealtime(.2f);
            Say(TouchPad.Fighting, "the gamepad unplugged: they are back");
            Dev.God = god; Enemy.AiPaused = paused;
            Debug.Log(failed == 0 ? "[Touch] CHECK PASS" : $"[Touch] CHECK FAIL {failed}");
        }

        /// 键位自定义: dragged by a finger, out of the glass, undone, saved, read again.
        IEnumerator Keys()
        {
            string kept = PlayerPrefs.GetString(TouchLayout.StoredUnder, "");
            LanMenu.DevTouchKeys(); yield return new WaitForSecondsRealtime(.4f);
            Say(TouchPad.Editing, "键位自定义 opens over the fight");
            Vector2 jump = TouchPad.At("Jump") ?? default;
            IEnumerator Drag(Vector2 from, Vector2 to)
            {
                int id = Down(from); yield return null; yield return null;
                for (int i = 1; i <= 6; i++) { Move(id, Vector2.Lerp(from, to, i / 6f)); yield return null; }
                Up(id); yield return null; yield return null; yield return new WaitForSecondsRealtime(.15f);
            }
            Vector2 want = jump + new Vector2(-30f, 190f) * TouchPad.Unit;
            yield return Drag(jump, want);
            Vector2 at = TouchPad.At("Jump") ?? default;
            Say((at - want).magnitude < 4f * TouchPad.Unit, "跳 stands where the finger let it go");
            yield return Drag(at, new Vector2(Screen.width * 1.2f, -300f));
            at = TouchPad.At("Jump") ?? default;
            Say(at.x < Screen.width - 78f * TouchPad.Unit && at.y >= 77f * TouchPad.Unit, "it cannot be dragged off the glass");
            Say(TouchPad.Edited.Overlaps(new Vector2(2005, 1080)).Count > 0, "on 射击 it is marked");
            TouchPad.Undo(); yield return null; TouchPad.Undo(); yield return new WaitForSecondsRealtime(.2f);
            Say(((TouchPad.At("Jump") ?? default) - jump).magnitude < 1f && !TouchPad.CanUndo, "撤销 takes both back");
            yield return Drag(jump, want);
            LanMenu.DevTouchKeys(save: true); yield return new WaitForSecondsRealtime(.5f);
            Say(!TouchPad.Editing && TouchPad.Fighting && ((TouchPad.At("Jump") ?? default) - want).magnitude < 4f * TouchPad.Unit, "saved, and so it stands in the fight");
            TouchPad.End(); yield return null; yield return null; TouchPad.Begin(); PadInHand.Touched(); yield return new WaitForSecondsRealtime(.3f);
            Say(((TouchPad.At("Jump") ?? default) - want).magnitude < 4f * TouchPad.Unit, "and after a new start");
            if (kept == "") PlayerPrefs.DeleteKey(TouchLayout.StoredUnder); else PlayerPrefs.SetString(TouchLayout.StoredUnder, kept);
            PlayerPrefs.Save();
            TouchPad.End(); yield return null; yield return null; TouchPad.Begin(); PadInHand.Touched(); yield return new WaitForSecondsRealtime(.5f);
        }

        // ---------------------------------------------------------------- the fight

        IEnumerator Fight(float seconds)
        {
            showDots = true;
            Dev.God = false;   // it takes the cooldowns away too: the hero is healed every frame instead
            AllSkills(); Order("spawn3"); Order("spawn3");
            yield return new WaitForSeconds(1f);
            var p = Hero; if (!p) yield break;
            Vector2 rest = TouchPad.At("Stick") ?? default;
            int thumb = -1, turn = 0; float reach = 110f * TouchPad.Unit;
            var hand = StartCoroutine(Hand());
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                if (p && p.IsAlive) p.Heal();
                if (!p || !TouchPad.Fighting) { if (thumb >= 0) { Up(thumb); thumb = -1; } p = Hero; yield return null; continue; }
                var foe = Nearest(p);
                Vector2 pull = default;
                if (foe)
                {
                    float dx = foe.Body.x - p.X, dd = foe.Body.depth - p.Depth, want = turn % 3 == 0 ? 1.4f : 4f;
                    if (Mathf.Abs(dd) > .3f) pull.y = Mathf.Sign(dd) * .7f;
                    if (Mathf.Abs(dx) > want) pull.x = Mathf.Sign(dx); else if (Mathf.Sign(dx) != p.Facing) pull.x = Mathf.Sign(dx) * .5f;
                }
                if (pull == default) { if (thumb >= 0) { Up(thumb); thumb = -1; } }
                else
                {
                    if (thumb < 0) thumb = Down(rest);
                    else Move(thumb, Vector2.MoveTowards(down[thumb], rest + pull.normalized * reach, reach * 9f * Time.deltaTime));
                }
                yield return null;
            }
            StopCoroutine(hand);
            foreach (int id in new List<int>(down.Keys)) Up(id);
            // last, what the buttons look like when none of them answers; in a dodge nothing fells him, so again until he is down
            for (float t = 0; t < 4f && p && p.IsAlive; t += .1f) { Order("down"); yield return new WaitForSeconds(.1f); }
            yield return new WaitForSeconds(1.6f);
            showDots = false;

            IEnumerator Hand()
            {   // the right thumb: shots, a blow, a charge, the two slides, a dodge, and each skill in turn
                foreach (string b in new[] { "Fire", "Melee" })
                {   // first both halves of each rim, one after the other: slid, then held
                    yield return Slide(b); yield return new WaitForSeconds(.9f);
                    yield return Tap(b, 2.2f); yield return new WaitForSeconds(1.2f);
                }
                while (true)
                {
                    if (Enemy.All.Count < 2) Order("spawn3");
                    if (TouchPad.Offering && !Nearest(p)) yield return Tap("Interact");
                    switch (turn % 12)
                    {
                        case 0: case 3: case 7: for (int i = 0; i < 3; i++) { yield return Tap("Melee"); yield return new WaitForSeconds(.16f); } break;
                        case 1: case 5: for (int i = 0; i < 3; i++) { yield return Tap("Fire"); yield return new WaitForSeconds(.14f); } break;
                        case 2: yield return Tap("Fire", 1.1f); break;
                        case 4: yield return Slide("Fire"); break;
                        case 6: yield return Tap("Hop"); break;
                        case 8: yield return Slide("Melee"); break;
                        case 9: yield return Tap("Jump"); yield return new WaitForSeconds(.2f); yield return Tap("Melee"); break;
                        default: break;
                    }
                    if (turn % 2 == 1) for (int k = 0; k < 8; k++) if (TouchPad.HasSkill((turn / 2 + k) % 8)) { int skill = (turn / 2 + k) % 8; yield return turn % 4 == 1 ? Ring(skill, .35f) : Tap("Cell" + (SkillLoadout.Cores + skill), .12f); break; }
                    turn++;
                    yield return new WaitForSeconds(.35f);
                }
            }
        }

        static Enemy Nearest(PlayerController p)
        {
            Enemy best = null; float near = float.MaxValue;
            foreach (var e in Enemy.All)
            {
                if (!e || e.hp <= 0) continue;
                float d = Mathf.Abs(e.Body.x - p.X) + Mathf.Abs(e.Body.depth - p.Depth);
                if (d < near) { near = d; best = e; }
            }
            return best;
        }
    }
}
#endif
