#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace ScholayGame
{
    internal static class MacWindowAspect
    {
        const string ObjC = "/usr/lib/libobjc.A.dylib";
        const string SystemLibrary = "/usr/lib/libSystem.B.dylib";
        const ulong Resizable = 1UL << 3;
        const ulong FullScreen = 1UL << 14;
        static readonly Size Target = new Size(GameWindowAspect.AspectWidth, GameWindowAspect.AspectHeight);

        [StructLayout(LayoutKind.Sequential)]
        struct Size
        {
            internal double width, height;
            internal Size(double w, double h) { width = w; height = h; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public double x, y; public Size size; }

        static readonly IntPtr PlayerWindow = objc_getClass("PlayerWindow");
        static readonly IntPtr Application = objc_getClass("NSApplication");
        static readonly IntPtr Shared = sel_registerName("sharedApplication");
        static readonly IntPtr Main = sel_registerName("mainWindow");
        static readonly IntPtr IsKindOfClass = sel_registerName("isKindOfClass:");
        static readonly IntPtr StyleMask = sel_registerName("styleMask");
        static readonly IntPtr ContentView = sel_registerName("contentView");
        static readonly IntPtr InLiveResize = sel_registerName("inLiveResize");
        static readonly IntPtr Bounds = sel_registerName("bounds");
        static readonly IntPtr ContentAspectRatio = sel_registerName("contentAspectRatio");
        static readonly IntPtr SetContentAspectRatio = sel_registerName("setContentAspectRatio:");
        static readonly IntPtr SetContentSize = sel_registerName("setContentSize:");

        // dispatch_get_main_queue() is a C macro returning the address of this exported object.
        static readonly IntPtr MainQueue = dlsym(new IntPtr(-2), "_dispatch_main_q");
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void DispatchWork(IntPtr context);
        static readonly DispatchWork ApplyOnMain = OnMainQueue;
        static int pending;

        internal static void Ensure()
        {
            if (Screen.fullScreenMode != FullScreenMode.Windowed) return;
            if (pthread_main_np() != 0) Apply();
            else if (MainQueue != IntPtr.Zero && Interlocked.Exchange(ref pending, 1) == 0)
                dispatch_async_f(MainQueue, IntPtr.Zero, ApplyOnMain);
        }

        [AOT.MonoPInvokeCallback(typeof(DispatchWork))]
        static void OnMainQueue(IntPtr context)
        {
            try { Apply(); }
            finally { Interlocked.Exchange(ref pending, 0); }
        }

        static void Apply()
        {
            var window = SendObject(SendObject(Application, Shared), Main);
            if (window == IntPtr.Zero || PlayerWindow == IntPtr.Zero || !IsA(window, IsKindOfClass, PlayerWindow)) return;
            if ((SendBits(window, StyleMask) & (FullScreen | Resizable)) != Resizable) return;

            var ratio = SendSize(window, ContentAspectRatio);
            if (ratio.height <= 0 || Math.Abs(ratio.width * Target.height - ratio.height * Target.width) > .0001)
                SetSize(window, SetContentAspectRatio, Target);

            var view = SendObject(window, ContentView);
            if (view == IntPtr.Zero || SendBool(view, InLiveResize)) return;
            // CGRect occupies 32 bytes. Intel returns it through a hidden output pointer, arm64 in registers.
            Rect bounds;
            if (RuntimeInformation.ProcessArchitecture == Architecture.X64) SendRectIntel(out bounds, view, Bounds);
            else bounds = SendRectArm(view, Bounds);
            var current = bounds.size;
            if (current.width <= 0 || current.height <= 0) return;
            double scale = Math.Min(current.width / Target.width, current.height / Target.height);
            var fitted = new Size(Target.width * scale, Target.height * scale);
            // Cocoa constrains dragging, but restored frames and system zoom can set the size programmatically.
            if (current.width - fitted.width > .75 || current.height - fitted.height > .75)
                SetSize(window, SetContentSize, fitted);
        }

        [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
        [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr SendObject(IntPtr target, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern ulong SendBits(IntPtr target, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] static extern bool IsA(IntPtr target, IntPtr selector, IntPtr cls);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] static extern bool SendBool(IntPtr target, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern Size SendSize(IntPtr target, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SetSize(IntPtr target, IntPtr selector, Size size);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern Rect SendRectArm(IntPtr target, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend_stret")] static extern void SendRectIntel(out Rect result, IntPtr target, IntPtr selector);
        [DllImport(SystemLibrary)] static extern int pthread_main_np();
        [DllImport(SystemLibrary)] static extern IntPtr dlsym(IntPtr handle, string symbol);
        [DllImport(SystemLibrary)] static extern void dispatch_async_f(IntPtr queue, IntPtr context, DispatchWork work);
    }
}
#endif
