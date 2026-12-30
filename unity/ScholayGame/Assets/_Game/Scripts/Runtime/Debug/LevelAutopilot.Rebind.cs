using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ScholayGame
{
    public partial class LevelAutopilot
    {
        // 改键和自录搓招 (主创 12-26), through the devices: the key is listened for as the settings page does it, the old key goes
        // quiet and the new one acts, a key in use trades places, kept keys are refused, the written form reads back; then a
        // recorded four-direction 搓招 casts its slot's move and the slot's default no longer does. Nothing is saved.
        IEnumerator RebindChecks(PracticeSkillBook bar, Keyboard kb, Gamepad pad)
        {
            string wrote = KeyBinds.Written(), hero = p.Def.id;
            KeyBinds.Trying = true;
            try
            {
                KeyBinds.Load("");
                string heard = null;
                IEnumerator Hear(bool onPad, System.Action press)
                {
                    heard = null;
                    press();
                    for (int f = 0; f < 6 && heard == null; f++) { yield return null; heard = KeyBinds.Heard(onPad); }
                }
                yield return Hear(false, () => InputSystem.QueueStateEvent(kb, new KeyboardState(Key.U)));
                yield return Keys(kb);
                bool set = KeyBinds.Allowed(heard) && KeyBinds.Set(GameKey.Hop, false, heard) == null;
                Check(set && KeyBinds.Name(GameKey.Hop) == "U", $"rebind: the next key pressed becomes 闪避 (heard {heard ?? "nothing"}, now {KeyBinds.Name(GameKey.Hop)})");
                yield return Settle();
                bool newKey = false, oldKey = false;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.L));
                for (int f = 0; f < 6; f++) { yield return null; oldKey |= p.State != PlayerState.Free; }
                yield return Keys(kb);
                yield return Settle();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.U));
                for (int f = 0; f < 6; f++) { yield return null; newKey |= p.State != PlayerState.Free; }
                yield return Keys(kb);
                Check(newKey && !oldKey, $"rebind: U hops and L no longer does (U {newKey}, L {oldKey})");
                yield return Settle();

                var other = KeyBinds.Set(GameKey.Fire, false, "<Keyboard>/k");
                Check(other == GameKey.Melee && KeyBinds.Name(GameKey.Fire) == "K" && KeyBinds.Name(GameKey.Melee) == "J",
                    $"rebind: 射击 on 近战's key trades the two (with {other}, now {KeyBinds.Name(GameKey.Fire)} and {KeyBinds.Name(GameKey.Melee)})");
                Check(KeyBinds.Say("按住 J 蓄力，K 近战，空格起跳") == "按住 K 蓄力，J 近战，空格起跳", $"rebind: sentences name the player's keys (「{KeyBinds.Say("按住 J 蓄力，K 近战，空格起跳")}」)");
                Check(!KeyBinds.Allowed("<Keyboard>/escape") && !KeyBinds.Allowed("<Keyboard>/enter") && !KeyBinds.Allowed("<Gamepad>/start") && KeyBinds.Allowed("<Keyboard>/leftShift"),
                    "rebind: Esc, Enter and the pad's Start stay the menu's, Shift may be taken");

                yield return Hear(true, () => InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.RightShoulder)));
                yield return Buttons(pad);
                KeyBinds.Set(GameKey.Fire, true, heard);
                int shots = p.ShotsFired;
                yield return Settle();
                yield return Buttons(pad, GamepadButton.RightShoulder);
                yield return Buttons(pad);
                yield return Until(() => p.ShotsFired > shots, 1.5f);
                int byNew = p.ShotsFired - shots;
                yield return Settle();
                shots = p.ShotsFired;
                yield return Buttons(pad, GamepadButton.West);
                yield return Buttons(pad);
                yield return GameTime(.4f);
                Check(KeyBinds.Name(GameKey.Fire, true) == "RB" && byNew > 0 && p.ShotsFired == shots,
                    $"rebind: on the pad RB fires and X no longer does (heard {heard}, RB +{byNew}, X +{p.ShotsFired - shots})");

                string kept = KeyBinds.Written();
                KeyBinds.Load("");
                bool plain = KeyBinds.AllDefault(false) && KeyBinds.AllDefault(true);
                KeyBinds.Load(kept);
                Check(plain && KeyBinds.Written() == kept && KeyBinds.Name(GameKey.Hop) == "U" && KeyBinds.Name(GameKey.Fire, true) == "RB", "rebind: what was written down reads back the same");
                KeyBinds.Load("Fire|<Keyboard>/k\nHop|<Keyboard>/escape\nnonsense");
                Check(KeyBinds.AllDefault(false), "rebind: a written form with two actions on one key falls back to the defaults");
                KeyBinds.Load("");

                // ---- 录搓招
                var eight = SlotCommands.All(hero);
                Check(SkillCommandCatalog.Legal("UBDFK") && !SkillCommandCatalog.Legal("UUK") && SkillCommandCatalog.Decode(SkillCommandCatalog.Code("UBDFK")) == "UBDFK" &&
                    SlotCommands.Clash(SkillCommandCatalog.SlotDefaults, 5, "UDFJ") == 0,
                    "record: four directions are legal, twice the same is not, it goes to the host and back, a 搓招 ending like another slot's is refused");
                SlotCommands.Put(eight, 0, "UBDFK");
                SlotCommands.Save(hero, eight);
                int slot = SkillLoadout.Cores;
                IEnumerator Rub(string full)
                {
                    p.Teleport(0f, 1.2f, 1f);
                    yield return null;
                    foreach (char c in full.Substring(0, full.Length - 1))
                    {
                        yield return Keys(kb, c switch { 'U' => Key.W, 'D' => Key.S, 'F' => Key.D, _ => Key.A });
                        yield return Keys(kb);
                    }
                    yield return Keys(kb, full[full.Length - 1] == 'J' ? Key.J : Key.K);
                    yield return Keys(kb);
                }
                var skill = Ready(bar, slot);
                int uses = skill?.Uses ?? 0;
                yield return Rub("UBDFK");
                yield return Until(() => skill == null || skill.Uses > uses, 1.5f);
                bool mine = skill != null && skill.Uses == uses + 1;
                yield return Until(() => !Busy(p), 6f);
                yield return Settle();
                Ready(bar, slot);
                uses = skill?.Uses ?? 0;
                yield return Rub(SkillCommandCatalog.SlotDefaults[0]);
                yield return GameTime(.5f);
                Check(mine && skill.Uses == uses, $"record: the recorded 上、后、下、前 + K casts {skill?.name} and the old one no longer does ({mine}, +{(skill?.Uses ?? 0) - uses})");
                yield return Until(() => !Busy(p), 6f);
            }
            finally
            {
                KeyBinds.Load(wrote);
                KeyBinds.Trying = false;
                SlotCommands.Reread();
            }
            yield return Settle();
        }
    }
}
