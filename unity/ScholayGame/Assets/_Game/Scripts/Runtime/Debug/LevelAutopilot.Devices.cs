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
        // Y held, RT, the D-pad and RB. A chord whose skill is not ready must leave its keys doing what they always do.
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
            }
            finally
            {
                devices.Dispose();
            }
            yield return Settle();
        }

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
            var rapid = Ready(bar, PlayerController.RapidSlot);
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
            var combo = Ready(bar, PlayerController.ComboSlot);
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
            var ride = Ready(bar, PlayerController.RideSlot);
            uses = ride?.Uses ?? 0;
            int apex = p.ApexCasts, cues = p.ApexCues;
            yield return Keys(kb, Key.Space);
            yield return Keys(kb);
            bool rising = p.State == PlayerState.Air && p.ApexCues == cues;
            yield return Until(() => p.ApexCues > cues, 1f);
            bool cued = p.ApexCues == cues + 1 && p.AtJumpPeak, flashed = p.View.flash > 0f;
            yield return Keys(kb, Key.L);
            yield return Keys(kb);
            yield return Until(() => ride == null || ride.Uses > uses, 2f);
            Check(ride != null && rising && cued && flashed && p.ApexCasts == apex + 1 && ride.Uses == uses + 1,
                $"devices: 空格 then L at the peak on the keyboard cast slot 1 {ride?.name}; the hero flashes and the cue sounds as the window opens, not before (rising without a cue {rising}, cue at the peak {cued}, flash {flashed}, apex +{p.ApexCasts - apex}, uses +{(ride?.Uses ?? 0) - uses})");
            yield return AfterRide();

            // ---- no cue for a skill that cannot start
            ride = Ready(bar, PlayerController.RideSlot);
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
            var tech = Ready(bar, PlayerController.TechniqueSlot);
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

            // ---- the main branch's A, B and ultimate (slots 7-9): no number keys any more, each casts from its 搓招
            // (the lead, 2026-12-11), the default ones here (SkillCommandCatalog), facing right
            int main = SkillLoadout.OpenRoute(p.Def.id);
            for (int i = 0; i < PlayerController.NumberKeys; i++)
            {
                p.Teleport(0f, 1.2f, 1f);
                yield return null;
                int slot = SkillLoadout.Cores + i;
                var skill = Ready(bar, slot);
                uses = skill?.Uses ?? 0;
                yield return Keys(kb, Key.Digit1 + i);
                yield return Keys(kb);
                yield return GameTime(.3f);
                bool digitQuiet = skill != null && skill.Uses == uses;
                string id = PracticeSkillBook.GuideId(p.Def.id, main, i + 1);
                SkillCommandCatalog.TryRule(id, out string directions, out char button);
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
                Check(skill != null && digitQuiet && skill.Uses == uses + 1,
                    $"devices: key {i + 1} casts nothing and the 搓招 {SkillCommandCatalog.Label(id)} casts slot {slot + 1} {skill?.name} (number key quiet {digitQuiet}, uses +{(skill?.Uses ?? 0) - uses})");
                yield return Until(() => !Busy(p), 6f);
                yield return Settle();
            }
        }

        IEnumerator GamepadInputs(PracticeSkillBook bar, Gamepad pad)
        {
            // ---- LB held, then X: J+L
            p.Teleport(0f, 1.2f, 1f);
            yield return null;
            var rapid = Ready(bar, PlayerController.RapidSlot);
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
            var combo = Ready(bar, PlayerController.ComboSlot);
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
            var ride = Ready(bar, PlayerController.RideSlot);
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
            var tech = Ready(bar, PlayerController.TechniqueSlot);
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
