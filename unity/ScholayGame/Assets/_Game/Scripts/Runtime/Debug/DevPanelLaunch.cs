using System;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
#endif

namespace ScholayGame
{
    public static class DevPanelLaunch
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static event Action EditorOpen;
        public static readonly int Port;
        public static readonly int ParentId;
        public static bool IsTool => ParentId > 0;
        static Process panel;

        static DevPanelLaunch()
        {
            if (Application.isEditor) return;
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-scholay-dev-panel");
            if (i < 0 || i + 2 >= args.Length) return;
            if (int.TryParse(args[i + 1], out int port) && port > 0 && port < 65536 &&
                int.TryParse(args[i + 2], out int parent) && parent > 0)
            {
                Port = port;
                ParentId = parent;
            }
        }

        public static void Open()
        {
            if (Application.isEditor) { EditorOpen?.Invoke(); return; }
            if (IsTool || !Uri.TryCreate(DevServer.Url, UriKind.Absolute, out var address)) return;
            try
            {
                if (panel != null && !panel.HasExited) { Focus(panel.Id); return; }
                panel?.Dispose();
                using (var game = Process.GetCurrentProcess())
                {
                    string log = Path.Combine(Application.temporaryCachePath, "DevPanel-" + game.Id + ".log");
                    panel = Process.Start(new ProcessStartInfo
                    {
                        FileName = game.MainModule.FileName,
                        Arguments = "-scholay-dev-panel " + address.Port + " " + game.Id +
                            " -screen-fullscreen 0 -screen-width 860 -screen-height 720 -noaudio -job-worker-count 2 -logFile \"" + log + "\"",
                        UseShellExecute = false
                    });
                }
            }
            catch (Exception e) { UnityEngine.Debug.LogError("开发者面板启动失败：" + e.Message); }
        }

        public static void ClosedGame()
        {
            // The tool watches its owner, including exits that skip Unity's shutdown hooks.
            panel?.Dispose();
            panel = null;
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        delegate bool EnumWindow(IntPtr hwnd, IntPtr arg);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindow callback, IntPtr arg);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int len);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int command);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr hwnd, string title);

        static IntPtr PlayerWindow(int processId)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out uint pid);
                if (pid != processId || !IsWindowVisible(window)) return true;
                var name = new System.Text.StringBuilder(64);
                GetClassName(window, name, name.Capacity);
                if (name.ToString() != "UnityWndClass") return true;
                found = window;
                return false;
            }, IntPtr.Zero);
            return found;
        }
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        const string Objc = "/usr/lib/libobjc.A.dylib";
        [DllImport(Objc)] static extern IntPtr objc_getClass(string name);
        [DllImport(Objc)] static extern IntPtr sel_registerName(string name);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr obj, IntPtr sel);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr SendPid(IntPtr obj, IntPtr sel, int value);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)]
        static extern bool Activate(IntPtr obj, IntPtr sel, UIntPtr options);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern IntPtr MakeString(IntPtr obj, IntPtr sel, string value);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] static extern void SetTitle(IntPtr obj, IntPtr sel, IntPtr value);
#endif

        public static bool TitleTool()
        {
            string title = "Scholay · 开发者面板  [" + ParentId + "]";
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            using (var process = Process.GetCurrentProcess())
            {
                IntPtr handle = PlayerWindow(process.Id);
                if (handle == IntPtr.Zero || !SetWindowText(handle, title)) return false;
                SetForegroundWindow(handle);
                return true;
            }
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            IntPtr app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            IntPtr window = Send(app, sel_registerName("mainWindow"));
            if (window == IntPtr.Zero) return false;
            IntPtr value = MakeString(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), title);
            SetTitle(window, sel_registerName("setTitle:"), value);
            IntPtr current = Send(objc_getClass("NSRunningApplication"), sel_registerName("currentApplication"));
            Activate(current, sel_registerName("activateWithOptions:"), (UIntPtr)3);
            return true;
#else
            return true;
#endif
        }

        static void Focus(int processId)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            IntPtr hwnd = PlayerWindow(processId);
            if (hwnd == IntPtr.Zero) return;
            if (IsIconic(hwnd)) ShowWindowAsync(hwnd, 9);
            SetForegroundWindow(hwnd);
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            IntPtr app = SendPid(objc_getClass("NSRunningApplication"), sel_registerName("runningApplicationWithProcessIdentifier:"), processId);
            if (app != IntPtr.Zero) Activate(app, sel_registerName("activateWithOptions:"), (UIntPtr)3);
#endif
        }
#else
        public static bool IsTool => false;
#endif
    }
}
