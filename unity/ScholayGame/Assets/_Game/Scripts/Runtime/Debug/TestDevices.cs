using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ScholayGame
{
    /// A keyboard and a gamepad the Input System takes for real ones, for the checks that press keys: both are made
    /// current, and input is read whether or not the window has the focus. Dispose removes them, puts the input
    /// settings back and runs `restore`. A holder object does the same when play mode ends half-way through a check:
    /// a coroutine's finally block never runs then, and the two devices used to stay behind in the open editor.
    sealed class TestDevices : IDisposable
    {
        public readonly Keyboard kb;
        public readonly Gamepad pad;
        readonly InputSettings.BackgroundBehavior background;
#if UNITY_EDITOR
        readonly InputSettings.EditorInputBehaviorInPlayMode editorInput;
#endif
        readonly Action restore;
        GameObject holder;
        bool disposed;

        public TestDevices(string name, Action restore = null)
        {
            this.restore = restore;
            var settings = InputSystem.settings;
            background = settings.backgroundBehavior;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            editorInput = settings.editorInputBehaviorInPlayMode;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            kb = InputSystem.AddDevice<Keyboard>(name + " keyboard");
            pad = InputSystem.AddDevice<Gamepad>(name + " gamepad");
            kb.MakeCurrent();
            pad.MakeCurrent();
            holder = new GameObject(name + " devices");
            UnityEngine.Object.DontDestroyOnLoad(holder);
            holder.AddComponent<Holder>().owner = this;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (kb.added) InputSystem.RemoveDevice(kb);
            if (pad.added) InputSystem.RemoveDevice(pad);
            var settings = InputSystem.settings;
            settings.backgroundBehavior = background;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = editorInput;
#endif
            restore?.Invoke();
            if (holder) UnityEngine.Object.Destroy(holder);
            holder = null;
        }

        sealed class Holder : MonoBehaviour
        {
            public TestDevices owner;

            void OnDestroy()
            {
                if (owner == null) return;
                owner.holder = null;   // it is going already
                owner.Dispose();
            }
        }
    }
}
