using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    public partial class LevelAutopilot
    {
        // 技能栏通用输入, through the devices (0.2.0 M6). UniversalInputChecks sets the controller's own press flags;
        // here the same inputs are pressed on a keyboard and a gamepad the Input System takes for real ones, so the
        // whole way from a key going down to the cast is covered: J+L and K+L, 空格 then L at the jump's peak with its
        // cue, K held and let go, J held and let go, keys 1-3; then on the pad X / Y with LB held, A then B at the peak,
        // Y held, RT, the left stick held in and pushed (5b), the D-pad and RB. A chord whose skill is not ready must leave its keys doing what they always do.
        // A physical controller (its own button layout, its dead zones) is still for a person to try.
        IEnumerator DeviceInputChecks()
        {
            yield return Until(() => p.State == PlayerState.Free, 2f);
            p.SwitchTo(0);
            yield return Settle();
            var bar = p.CampSkillBar;
            Check(bar != null, "devices: the hero has the nine-slot row");
            if (bar == null) yield break;

            bool god = Dev.God;
            float chordWindow = PlayerController.ChordWindow;
            var hero = p;
            // what the check changes goes back when it ends, and also when play mode is left half-way through it
            var devices = new TestDevices("Autopilot", () =>
            {
                PlayerController.ChordWindow = chordWindow;
                Dev.SetGod(god);
                if (hero) hero.keyboardEnabled = false;
            });
            var kb = devices.kb;
            var pad = devices.pad;
            Dev.SetGod(true);
            p.keyboardEnabled = true;
            try
            {
                yield return null;
                Check(Keyboard.current == kb && Gamepad.current == pad, "devices: the game reads the test keyboard and gamepad");
                yield return KeyboardInputs(bar, kb, chordWindow);
                yield return GamepadInputs(bar, pad);
                yield return RebindChecks(bar, kb, pad);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                yield return PauseDrag(bar);   // LanMenu.ShowPauseForChecks is dev-only
                yield return RowWithoutWords(bar);
#endif
            }
            finally
            {
                devices.Dispose();
            }
            yield return Settle();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 5d: in the 游戏菜单 the top strip shows all eight quick slots; a test mouse drags key 1's move onto the empty key 8
        // and back (the camp trial's keys are kept in PlayerPrefs: the second drag puts them as they were)
        IEnumerator PauseDrag(PracticeSkillBook bar)
        {
            int from = SkillLoadout.Cores, to = SkillLoadout.Cores + RunSkillGrowth.Keys - 1;
            string moved = bar.At(from)?.id, emptyBefore = bar.At(to)?.id;
            var mouse = InputSystem.AddDevice<Mouse>("Autopilot mouse");
            mouse.MakeCurrent();
            try
            {
                LanMenu.ShowPauseForChecks(true);
                yield return null; yield return null;
                var hud = FindAnyObjectByType<LevelHud>();
                Vector2? a = hud ? hud.SlotScreenPoint(from) : null, b = hud ? hud.SlotScreenPoint(to) : null;
                Check(LanMenu.ArrangingRow && a != null && b != null && moved != null && emptyBefore == null,
                    $"devices: paused, the top strip draws key 1 ({moved}) and the empty key 8 (paused {LanMenu.ArrangingRow}, at {a} and {b})");
                if (a == null || b == null || moved == null) yield break;
                IEnumerator Drag(Vector2 start, Vector2 end)
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = start }); yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = start }.WithButton(MouseButton.Left)); yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = end }.WithButton(MouseButton.Left)); yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = end }); yield return null;
                    yield return null;
                }
                yield return Drag(a.Value, b.Value);
                string onTo = bar.At(to)?.id, onFrom = bar.At(from)?.id;
                Check(onTo == moved && onFrom == null && p.CastingSkill == null,
                    $"devices: paused, dragging key 1's move onto the empty key 8 moves it there and casts nothing (key 8 {onTo}, key 1 {onFrom})");
                yield return Drag(b.Value, a.Value);
                Check(bar.At(from)?.id == moved && bar.At(to) == null, $"devices: dragged back, key 1 has {bar.At(from)?.id} again");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                LanMenu.ShowPauseForChecks(false);
            }
            yield return Settle();
        }
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 清点 装01–装05、装27–装31 (the lead 12-18): the row carries no words. A press on a move still cooling shakes its
        // cell (the denied sound) and puts no line under the row; a cell's text is only cooldown digits; a cast with a
        // wind-up lights the gold frame of its cell.
        IEnumerator RowWithoutWords(PracticeSkillBook bar)
        {
            var hud = FindAnyObjectByType<LevelHud>();
            if (!hud) { Check(false, "devices: the row has a HUD"); yield break; }
            yield return Until(() => p.State == PlayerState.Free && p.CastingSkill == null, 3f);
            int slot = -1, slow = -1;
            for (int i = SkillLoadout.Cores; i < PracticeSkillBook.Slots; i++)
            {
                var s = bar.At(i)?.skill;
                if (s == null || s.passive) continue;
                if (slot < 0) slot = i;
                if (slow < 0 && SkillCastTimings.Duration(p.Def.id, s) > 0f) slow = i;
            }
            if (slot < 0) { Check(false, "devices: the row has a move on a number key to press"); yield break; }
            var skill = bar.At(slot).skill;
            bool noCd = Dev.NoCooldown;
            Dev.NoCooldown = false;
            try
            {
                skill.BeginCooldown();
                int before = hud.DeniedSlots;
                p.PressSlot(slot);
                yield return null; yield return null;
                string text = hud.SlotText(slot), line = hud.NoticeShown;
                bool digits = !string.IsNullOrEmpty(text) && System.Text.RegularExpressions.Regex.IsMatch(text, @"^[0-9.]+$");
                Check(hud.DeniedSlots == before + 1 && hud.LastDeniedSlot == slot && string.IsNullOrEmpty(line) && digits,
                    $"devices: pressing a move that cools shakes its cell with no words (refused {hud.DeniedSlots - before}, slot {hud.LastDeniedSlot}/{slot}, line \"{line}\", cell \"{text}\")");
            }
            finally { Dev.NoCooldown = noCd; }
            skill.BeginCooldown(-999f);
            yield return Settle();
            if (slow < 0) yield break;
            yield return Until(() => p.State == PlayerState.Free && p.CastingSkill == null, 3f);
            bar.At(slow).skill.BeginCooldown(-999f);
            p.PressSlot(slow);
            yield return null; yield return null;
            bool working = p.CastingSkill != null && hud.SlotWorking(slow);
            string castText = hud.SlotText(slow);
            Check(working && string.IsNullOrEmpty(castText),
                $"devices: a move winding up lights its cell's gold frame, no 施法中 (casting {p.CastingSkill?.name}, frame {hud.SlotWorking(slow)}, cell \"{castText}\")");
            yield return Until(() => p.CastingSkill == null, 3f);
            yield return Settle();
        }
#endif

        // the keys are down from the next frame on, until the next call (no keys = all let go)
        static IEnumerator Keys(Keyboard kb, params Key[] keys)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(keys));
            yield return null;
        }

        static IEnumerator Buttons(Gamepad pad, float rightTrigger, params GamepadButton[] buttons)
        {
            var state = new GamepadState { rightTrigger = rightTrigger };
            foreach (var button in buttons) state = state.WithButton(button);
            InputSystem.QueueStateEvent(pad, state);
            yield return null;
        }

        static IEnumerator Buttons(Gamepad pad, params GamepadButton[] buttons) => Buttons(pad, 0f, buttons);

        // the left stick at `stick`, pushed in or not
        static IEnumerator Stick(Gamepad pad, Vector2 stick, bool pushedIn)
        {
            var state = new GamepadState { leftStick = stick };
            if (pushedIn) state = state.WithButton(GamepadButton.LeftStick);
            InputSystem.QueueStateEvent(pad, state);
            yield return null;
        }

        // out of the rhino's car again (空格+L drops him into the seat) and free for the next input
        IEnumerator AfterRide()
        {
            yield return GameTime(.3f);
            if (p.TryGetComponent<RhinoMachines>(out var machines))
            {
                RhinoMachines.LeaveSeat(p);
                Destroy(machines);
                yield return null;
            }
            yield return Settle();
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
        }

        IEnumerator KeyboardInputs(PracticeSkillBook bar, Keyboard kb, float chordWindowDefault)
        {
            // ---- J+L, both keys down in one frame
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var rapid = Ready(bar, p.TriggerSlot(PlayerController.RapidSlot));
            int uses = rapid?.Uses ?? 0, chords = p.ChordCasts;
            yield return Keys(kb, Key.J, Key.L);
            yield return Keys(kb);
            yield return Until(() => rapid == null || rapid.Uses > uses, 1.5f);
            Check(rapid != null && p.ChordCasts == chords + 1 && rapid.Uses == uses + 1,
                $"devices: J and L together on the keyboard cast slot 3 {rapid?.name} (chords +{p.ChordCasts - chords}, uses +{(rapid?.Uses ?? 0) - uses})");
            yield return Settle();

            // ---- the chord's skill not ready: L still hops back, and the hop carries no shot (on the skill row the
            // hop-and-shoot is the learned J+L only, the lead 2026-12-11)
            if (rapid != null) rapid.ReadyAt = Time.time + 30f;
            chords = p.ChordCasts;
            int hops = p.BackHops, shots = p.ShotsFired;
            uses = rapid?.Uses ?? 0;
            yield return Keys(kb, Key.J, Key.L);
            yield return Keys(kb);
            yield return Until(() => p.BackHops > hops && p.State != PlayerState.Air, 1.5f);
            Check(rapid != null && p.ChordCasts == chords && rapid.Uses == uses && p.BackHops == hops + 1 && p.ShotsFired == shots,
                $"devices: with {rapid?.name} on cooldown J+L is a plain back-hop with no shot (chords +{p.ChordCasts - chords}, hops +{p.BackHops - hops}, attacks +{p.ShotsFired - shots})");
            if (rapid != null) rapid.ReadyAt = 0f;
            yield return Settle();

            // ---- K+L one key after the other: K a frame ahead of L (frames can be longer than the window in batch runs)
            PlayerController.ChordWindow = .25f;
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var combo = Ready(bar, p.TriggerSlot(PlayerController.ComboSlot));
            uses = combo?.Uses ?? 0; chords = p.ChordCasts;
            yield return Keys(kb, Key.K);
            yield return Keys(kb, Key.K, Key.L);
            yield return Keys(kb);
            yield return Until(() => combo == null || combo.Uses > uses, 1.5f);
            Check(combo != null && p.ChordCasts == chords + 1 && combo.Uses == uses + 1,
                $"devices: K then L on the keyboard cast slot 6 {combo?.name} (chords +{p.ChordCasts - chords}, uses +{(combo?.Uses ?? 0) - uses})");
            PlayerController.ChordWindow = chordWindowDefault;
            yield return Settle();

            // ---- 空格 then L at the jump's peak, with the cue as the window opens
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var ride = Ready(bar, p.TriggerSlot(PlayerController.RideSlot));
            uses = ride?.Uses ?? 0;
            int apex = p.ApexCasts, cues = p.ApexCues;
            yield return Keys(kb, Key.Space);
            yield return Keys(kb);
            bool rising = p.State == PlayerState.Air && p.ApexCues == cues;
            yield return Until(() => p.ApexCues > cues, 1f);
            bool cued = p.ApexCues == cues + 1 && p.AtJumpPeak, white = p.View.flash > 0f;
            yield return Keys(kb, Key.L);
            yield return Keys(kb);
            yield return Until(() => ride == null || ride.Uses > uses, 2f);
            Check(ride != null && rising && cued && !white && p.ApexCasts == apex + 1 && ride.Uses == uses + 1,
                $"devices: 空格 then L at the peak on the keyboard cast slot 1 {ride?.name}; the cue sounds as the window opens, not before, and the hero keeps his colours (rising without a cue {rising}, cue at the peak {cued}, white {white}, apex +{p.ApexCasts - apex}, uses +{(ride?.Uses ?? 0) - uses})");
            yield return AfterRide();

            // ---- no cue for a skill that cannot start
            ride = Ready(bar, p.TriggerSlot(PlayerController.RideSlot));
            if (ride != null) ride.ReadyAt = Time.time + 30f;
            cues = p.ApexCues; apex = p.ApexCasts;
            yield return Keys(kb, Key.Space);
            yield return Keys(kb);
            yield return Until(() => p.AtJumpPeak, 1f);
            bool peak = p.AtJumpPeak;
            yield return Keys(kb, Key.L);
            yield return Keys(kb);
            yield return Until(() => p.State == PlayerState.Free && p.Body.height <= 0f, 2f);
            Check(ride != null && peak && p.ApexCues == cues && p.ApexCasts == apex,
                $"devices: with {ride?.name} on cooldown the peak gives no cue and L there casts nothing (peak {peak}, cues +{p.ApexCues - cues}, apex +{p.ApexCasts - apex})");
            if (ride != null) ride.ReadyAt = 0f;
            yield return Settle();

            // ---- K held, then let go: the 接招 stance and the plain technique core
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var tech = Ready(bar, p.TriggerSlot(PlayerController.TechniqueSlot));
            uses = tech?.Uses ?? 0;
            int holds = p.HoldCasts;
            yield return Keys(kb, Key.K);
            yield return Until(() => p.InCatchStance, 1f);
            bool stance = p.InCatchStance;
            yield return Keys(kb);
            yield return Until(() => tech == null || tech.Uses > uses, 1.5f);
            Check(tech != null && stance && p.HoldCasts == holds + 1 && tech.Uses == uses + 1 && p.LastCatch == CatchResult.Plain,
                $"devices: K held on the keyboard takes the 接招 stance and let go casts slot 5 {tech?.name} (stance {stance}, holds +{p.HoldCasts - holds}, uses +{(tech?.Uses ?? 0) - uses}, {p.LastCatch})");
            yield return Settle();

            // ---- J held, then let go: the charge fills and the charged attack goes out
            p.Teleport(0f, 1.2f, 1f);
            p.SetAmmo(p.Def.ammo);
            yield return null;
            shots = p.ShotsFired;
            yield return Keys(kb, Key.J);
            yield return Until(() => p.RangedChargeProgress >= 1f, 4f);
            float charge = p.RangedChargeProgress;
            yield return Keys(kb);
            yield return Until(() => p.ShotsFired > shots, 1.5f);
            Check(charge >= 1f && p.ShotsFired > shots,
                $"devices: J held on the keyboard charges to full and let go attacks (charge {charge:0.00}, attacks +{p.ShotsFired - shots})");
            yield return Settle();

            // ---- the quick slots (第 5 阶段): keys 1-8 cast them; the camp trial fills keys 1-3 with the main branch's A, B
            // and ultimate, and each also casts from its slot's 搓招 (5e: SkillCommandCatalog.SlotDefaults), facing right
            int main = SkillLoadout.OpenRoute(p.Def.id);
            for (int i = 0; i < 3; i++)
            {
                p.Teleport(0f, 1.2f, 1f);
                yield return null;
                int slot = SkillLoadout.Cores + i;
                var skill = Ready(bar, slot);
                uses = skill?.Uses ?? 0;
                yield return Keys(kb, Key.Digit1 + i);
                yield return Keys(kb);
                yield return Until(() => skill == null || skill.Uses > uses, 1.5f);
                bool digitCast = skill != null && skill.Uses == uses + 1;
                yield return Until(() => !Busy(p), 6f);
                yield return Settle();
                Ready(bar, slot);
                uses = skill?.Uses ?? 0;
                string id = PracticeSkillBook.GuideId(p.Def.id, main, SkillLoadout.PracticeStage(p.Def.id, i));
                // 5e: the 搓招 belongs to the slot (key i + 1's), not to the move
                string full = p.RunGrowth != null ? p.RunGrowth.SlotCommand(i) : SlotCommands.Of(p.Def.id, i);
                string directions = full.Substring(0, full.Length - 1); char button = full[full.Length - 1];
                p.Teleport(0f, 1.2f, 1f);
                yield return null;
                foreach (char c in directions)
                {
                    yield return Keys(kb, c switch { 'U' => Key.W, 'D' => Key.S, 'F' => Key.D, _ => Key.A });
                    yield return Keys(kb);
                }
                yield return Keys(kb, button == 'J' ? Key.J : Key.K);
                yield return Keys(kb);
                yield return Until(() => skill == null || skill.Uses > uses, 1.5f);
                Check(skill != null && digitCast && skill.Uses == uses + 1,
                    $"devices: key {i + 1} and its slot's 搓招 {SkillCommandCatalog.Words(full, "、")} both cast slot {slot + 1} {skill?.name} (key {digitCast}, 搓招 uses +{(skill?.Uses ?? 0) - uses})");
                yield return Until(() => !Busy(p), 6f);
                yield return Settle();
            }
            // key 8 on an empty quick slot casts nothing and leaves the hero free
            yield return Keys(kb, Key.Digit8);
            yield return Keys(kb);
            yield return GameTime(.3f);
            Check(bar.At(SkillLoadout.Count - 1)?.skill == null && p.CastingSkill == null && !Busy(p),
                "devices: key 8 on an empty quick slot casts nothing");
            yield return Settle();
        }

        IEnumerator GamepadInputs(PracticeSkillBook bar, Gamepad pad)
        {
            // ---- LB held, then X: J+L
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var rapid = Ready(bar, p.TriggerSlot(PlayerController.RapidSlot));
            int uses = rapid?.Uses ?? 0, chords = p.ChordCasts;
            yield return Buttons(pad, GamepadButton.LeftShoulder);
            bool idle = p.State == PlayerState.Free && p.ChordCasts == chords;
            yield return Buttons(pad, GamepadButton.LeftShoulder, GamepadButton.West);
            yield return Buttons(pad);
            yield return Until(() => rapid == null || rapid.Uses > uses, 1.5f);
            Check(rapid != null && idle && p.ChordCasts == chords + 1 && rapid.Uses == uses + 1,
                $"devices: LB held and X on the gamepad cast slot 3 {rapid?.name}; LB by itself does nothing ({idle}, chords +{p.ChordCasts - chords}, uses +{(rapid?.Uses ?? 0) - uses})");
            yield return Settle();

            // ---- LB held, then Y: K+L
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var combo = Ready(bar, p.TriggerSlot(PlayerController.ComboSlot));
            uses = combo?.Uses ?? 0; chords = p.ChordCasts;
            yield return Buttons(pad, GamepadButton.LeftShoulder);
            yield return Buttons(pad, GamepadButton.LeftShoulder, GamepadButton.North);
            yield return Buttons(pad);
            yield return Until(() => combo == null || combo.Uses > uses, 1.5f);
            Check(combo != null && p.ChordCasts == chords + 1 && combo.Uses == uses + 1,
                $"devices: LB held and Y on the gamepad cast slot 6 {combo?.name} (chords +{p.ChordCasts - chords}, uses +{(combo?.Uses ?? 0) - uses})");
            yield return Settle();

            // ---- A to jump, B at the peak: 空格+L
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var ride = Ready(bar, p.TriggerSlot(PlayerController.RideSlot));
            uses = ride?.Uses ?? 0;
            int apex = p.ApexCasts, cues = p.ApexCues;
            yield return Buttons(pad, GamepadButton.South);
            yield return Buttons(pad);
            yield return Until(() => p.ApexCues > cues, 1f);
            bool cued = p.ApexCues == cues + 1 && p.AtJumpPeak;
            yield return Buttons(pad, GamepadButton.East);
            yield return Buttons(pad);
            yield return Until(() => ride == null || ride.Uses > uses, 2f);
            Check(ride != null && cued && p.ApexCasts == apex + 1 && ride.Uses == uses + 1,
                $"devices: A then B at the peak on the gamepad cast slot 1 {ride?.name}, with the cue (cue at the peak {cued}, apex +{p.ApexCasts - apex}, uses +{(ride?.Uses ?? 0) - uses})");
            yield return AfterRide();

            // ---- Y held, then let go: 接招
            var tech = Ready(bar, p.TriggerSlot(PlayerController.TechniqueSlot));
            uses = tech?.Uses ?? 0;
            int holds = p.HoldCasts;
            yield return Buttons(pad, GamepadButton.North);
            yield return Until(() => p.InCatchStance, 1f);
            bool stance = p.InCatchStance;
            yield return Buttons(pad);
            yield return Until(() => tech == null || tech.Uses > uses, 1.5f);
            Check(tech != null && stance && p.HoldCasts == holds + 1 && tech.Uses == uses + 1 && p.LastCatch == CatchResult.Plain,
                $"devices: Y held on the gamepad takes the 接招 stance and let go casts slot 5 {tech?.name} (stance {stance}, holds +{p.HoldCasts - holds}, uses +{(tech?.Uses ?? 0) - uses}, {p.LastCatch})");
            yield return Settle();

            // ---- 手柄快捷施法 (5b): the left stick pushed in and held, pushed right, let go casts quick slot 3 (key 3); the
            // hero stands still while it aims; let go in the middle casts nothing
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            int keySlot = SkillLoadout.Cores + 2;
            var third = Ready(bar, keySlot);
            uses = third?.Uses ?? 0;
            float x0 = p.Body.x;
            yield return Stick(pad, Vector2.zero, true);
            for (int f = 0; f < 6; f++) yield return Stick(pad, Vector2.right, true);
            bool still = Mathf.Abs(p.Body.x - x0) < .05f && p.PadPointing == 2;
            var hud = FindAnyObjectByType<LevelHud>();
            int? lit = hud ? hud.PadGridLit : null;
            yield return Stick(pad, Vector2.right, false);
            yield return Stick(pad, Vector2.zero, false);
            yield return Until(() => third == null || third.Uses > uses, 1.5f);
            Check(third != null && still && third.Uses == uses + 1,
                $"devices: left stick held in, pushed right and let go casts quick slot 3 {third?.name}; the hero stands still while aiming (still {still}, uses +{(third?.Uses ?? 0) - uses})");
            yield return null;
            Check(lit == 2 && hud && hud.PadGridLit == null,
                $"devices: while the stick aims, the top strip's 九宫格 shows with cell 3 lit, and goes once let go (lit {lit}, after {hud?.PadGridLit})");
            yield return Until(() => !Busy(p), 6f);
            yield return Settle();
            third = Ready(bar, keySlot);
            uses = third?.Uses ?? 0;
            yield return Stick(pad, Vector2.zero, true);
            for (int f = 0; f < 4; f++) yield return Stick(pad, new Vector2(.2f, .1f), true);
            yield return Stick(pad, new Vector2(.2f, .1f), false);
            yield return Stick(pad, Vector2.zero, false);
            yield return GameTime(.3f);
            int[] dirs = { PlayerController.PadDirectionKey(Vector2.up), PlayerController.PadDirectionKey(new Vector2(1, 1)),
                PlayerController.PadDirectionKey(Vector2.right), PlayerController.PadDirectionKey(new Vector2(1, -1)),
                PlayerController.PadDirectionKey(Vector2.down), PlayerController.PadDirectionKey(new Vector2(-1, -1)),
                PlayerController.PadDirectionKey(Vector2.left), PlayerController.PadDirectionKey(new Vector2(-1, 1)) };
            Check(third != null && third.Uses == uses && p.CastingSkill == null && string.Join("", dirs) == "01234567" &&
                PlayerController.PadDirectionKey(new Vector2(.3f, .3f)) == -1,
                $"devices: let go in the middle casts nothing; up, up-right … up-left are quick slots 1-8 ({string.Join("", dirs)})");
            yield return Settle();

            // ---- RT held, then let go: the charged attack (X is the same button for the game; RT is the analogue one)
            p.Teleport(0f, 1.2f, 1f);
            p.SetAmmo(p.Def.ammo);
            yield return null;
            int shots = p.ShotsFired;
            yield return Buttons(pad, 1f);
            yield return Until(() => p.RangedChargeProgress >= 1f, 4f);
            float charge = p.RangedChargeProgress;
            yield return Buttons(pad);
            yield return Until(() => p.ShotsFired > shots, 1.5f);
            Check(charge >= 1f && p.ShotsFired > shots,
                $"devices: RT held on the gamepad charges to full and let go attacks (charge {charge:0.00}, attacks +{p.ShotsFired - shots})");
            yield return Settle();

            // ---- the D-pad and RB cast nothing any more: A, B and the ultimate are 搓招 only (the lead, 2026-12-11)
            {
                p.Teleport(0f, 1.2f, 1f);
                yield return null;
                var skill = Ready(bar, SkillLoadout.Cores);
                uses = skill?.Uses ?? 0;
                yield return Buttons(pad, GamepadButton.DpadRight);
                yield return Buttons(pad);
                yield return Buttons(pad, GamepadButton.RightShoulder);
                yield return Buttons(pad);
                yield return GameTime(.4f);
                Check(skill != null && skill.Uses == uses,
                    $"devices: the D-pad and RB on the gamepad cast no skill-row move ({skill?.name} uses +{(skill?.Uses ?? 0) - uses})");
                yield return Settle();
            }
        }
    }
}
