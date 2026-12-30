using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ScholayGame
{
    /// Which device the player uses: the one it pressed something on last. The prompts draw that one's keys; a gamepad that
    /// is only plugged in changes nothing.
    internal static class PadInHand
    {
        static bool pad, touch;
        internal static bool Now => Gamepad.current != null && !Touch && (pad || Keyboard.current == null);
        /// A phone in the hands, played with the fingers (TouchPad): so from the start, until a gamepad is plugged in or used,
        /// and again from the next touch.
        internal static bool Touch => touch && TouchPad.Live;
        internal static void Touched() { touch = true; pad = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            pad = false; touch = true;
            InputSystem.onDeviceChange -= Plugged;
            InputSystem.onDeviceChange += Plugged;
            InputSystem.onAfterUpdate -= Look;
            InputSystem.onAfterUpdate += Look;
        }

        static void Plugged(InputDevice device, InputDeviceChange change)
        {
            if (!TouchPad.Live || device is not Gamepad) return;
            if (change is InputDeviceChange.Added or InputDeviceChange.Reconnected) { pad = true; touch = false; }
            else if (change is InputDeviceChange.Removed or InputDeviceChange.Disconnected) Touched();
        }

        static void Look()
        {
            var kb = Keyboard.current; var mouse = Mouse.current; var gp = Gamepad.current;
            if (pad) { if (kb?.anyKey.isPressed == true || mouse?.leftButton.isPressed == true || mouse?.rightButton.isPressed == true) pad = false; }
            else if (gp != null && Used(gp) && kb?.anyKey.isPressed != true) { pad = true; touch = false; }
        }

        static bool Used(Gamepad gp)
        {
            if (gp.leftStick.ReadValue().magnitude > .5f || gp.rightStick.ReadValue().magnitude > .5f) return true;
            foreach (var c in gp.allControls) if (c is ButtonControl { isPressed: true } b && !b.synthetic) return true;
            return false;
        }
    }
}
