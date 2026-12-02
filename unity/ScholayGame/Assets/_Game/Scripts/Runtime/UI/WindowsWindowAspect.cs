#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace ScholayGame
{
    internal static class WindowsWindowAspect
    {
        const int Width = GameWindowAspect.AspectWidth, Height = GameWindowAspect.AspectHeight;
        const int GwlStyle = -16, WsCaption = 0x00c00000;
        const uint WmClose = 0x0010, WmSizing = 0x0214, WmGetMinMaxInfo = 0x0024, WmNcDestroy = 0x0082;
        const uint WmWindowPosChanging = 0x0046, SwpNoSize = 0x0001;
        const uint WmEnterSizeMove = 0x0231, WmExitSizeMove = 0x0232;
        const uint KeepZOrderAndFocus = 0x0004 | 0x0010;
        static readonly WindowProc Procedure = HandleMessage;
        static readonly UIntPtr SubclassId = new UIntPtr(1);
        static readonly EnumProc FindPlayer = FindPlayerWindow;
        static IntPtr window;
        static bool dragging;
        static int minScale = 1;

        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            public int left, top, right, bottom;
            public int W => right - left;
            public int H => bottom - top;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct WindowPosition
        {
            public IntPtr window, insertAfter;
            public int x, y, width, height;
            public uint flags;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Point { public int x, y; }
        [StructLayout(LayoutKind.Sequential)]
        struct MinMaxInfo { public Point reserved, maxSize, maxPosition, minTrackSize, maxTrackSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo { public int size; public Rect monitor, work; public uint flags; }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp, UIntPtr id, UIntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate bool EnumProc(IntPtr hwnd, IntPtr pid);
        [DllImport("user32")] static extern bool EnumWindows(EnumProc callback, IntPtr arg);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32")] static extern uint GetCurrentProcessId();
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
        [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("comctl32", ExactSpelling = true)] static extern bool SetWindowSubclass(IntPtr hwnd, WindowProc callback, UIntPtr id, UIntPtr data);
        [DllImport("comctl32", ExactSpelling = true)] static extern bool RemoveWindowSubclass(IntPtr hwnd, WindowProc callback, UIntPtr id);
        [DllImport("comctl32", ExactSpelling = true)] static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp);
        [DllImport("user32", EntryPoint = "PostMessageW")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp);
        [DllImport("user32")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32")] static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

        [AOT.MonoPInvokeCallback(typeof(EnumProc))]
        static bool FindPlayerWindow(IntPtr hwnd, IntPtr pid)
        {
            GetWindowThreadProcessId(hwnd, out uint owner);
            if (owner != (uint)pid.ToInt64()) return true;
            var name = new StringBuilder(64);
            GetClassName(hwnd, name, name.Capacity);
            if (name.ToString() != "UnityWndClass") return true;
            window = hwnd;
            return false;
        }

        internal static void Ensure()
        {
            if (window == IntPtr.Zero || !IsWindow(window))
            {
                window = IntPtr.Zero;
                dragging = false;
                minScale = 1;
                EnumWindows(FindPlayer, new IntPtr(GetCurrentProcessId()));
                if (window == IntPtr.Zero) return;
                if (!SetWindowSubclass(window, Procedure, SubclassId, UIntPtr.Zero))
                {
                    window = IntPtr.Zero;
                    return;
                }
            }
            // A saved resolution, a DPI transition, or Windows Snap can size the window without WM_SIZING.
            if (dragging || IsIconic(window) || !Windowed(window) || !ReadFrame(window, out var outer, out int borderW, out int borderH)) return;
            int clientW = outer.W - borderW, clientH = outer.H - borderH;
            if (clientW <= 0 || clientH <= 0 || (long)clientW * Height == (long)clientH * Width) return;
            if (IsZoomed(window) && GetMaximum(window, borderW, borderH, out var max, out _)) outer = max;
            else
            {
                int k = Math.Max(minScale, NearestScale(clientW, clientH));
                outer.right = outer.left + borderW + k * Width;
                outer.bottom = outer.top + borderH + k * Height;
            }
            SetWindowPos(window, IntPtr.Zero, outer.left, outer.top, outer.W, outer.H, KeepZOrderAndFocus);
        }

        internal static void Release()
        {
            if (window != IntPtr.Zero && IsWindow(window))
                RemoveWindowSubclass(window, Procedure, SubclassId);
            window = IntPtr.Zero;
            dragging = false;
        }

        static bool Windowed(IntPtr hwnd) => (GetWindowLongPtr(hwnd, GwlStyle).ToInt64() & WsCaption) == WsCaption;

        static bool ReadFrame(IntPtr hwnd, out Rect outer, out int borderW, out int borderH)
        {
            borderW = borderH = 0;
            if (!GetWindowRect(hwnd, out outer) || !GetClientRect(hwnd, out var client)) return false;
            borderW = outer.W - client.W;
            borderH = outer.H - client.H;
            return borderW >= 0 && borderH >= 0;
        }

        static int NearestScale(int w, int h) => Math.Max(1, (w * Width + h * Height + (Width * Width + Height * Height) / 2) /
            (Width * Width + Height * Height));

        static void ConstrainDrag(IntPtr hwnd, int edge, IntPtr ptr)
        {
            if (!ReadFrame(hwnd, out _, out int bx, out int by)) return;
            var rect = Marshal.PtrToStructure<Rect>(ptr);
            int w = rect.W - bx, h = rect.H - by;
            // Side drags follow the pointer on that axis. Corner drags follow the closest
            // point on the 16:9 line and preserve the diagonally opposite screen position.
            int k = edge == 1 || edge == 2 ? (w + Width / 2) / Width :
                edge == 3 || edge == 6 ? (h + Height / 2) / Height : NearestScale(w, h);
            k = Math.Max(minScale, k);
            int width = k * Width + bx, height = k * Height + by;
            if (edge == 1 || edge == 4 || edge == 7) rect.left = rect.right - width;
            else rect.right = rect.left + width;
            if (edge == 3 || edge == 4 || edge == 5) rect.top = rect.bottom - height;
            else rect.bottom = rect.top + height;
            Marshal.StructureToPtr(rect, ptr, false);
        }

        static bool GetMaximum(IntPtr hwnd, int bx, int by, out Rect rect, out Rect monitor)
        {
            var info = new MonitorInfo { size = Marshal.SizeOf<MonitorInfo>() };
            rect = monitor = default;
            if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info)) return false;
            int k = Math.Min((info.work.W - bx) / Width, (info.work.H - by) / Height);
            if (k <= 0) return false;
            monitor = info.monitor;
            int w = k * Width + bx, h = k * Height + by;
            rect.left = info.work.left + (info.work.W - w) / 2;
            rect.top = info.work.top + (info.work.H - h) / 2;
            rect.right = rect.left + w;
            rect.bottom = rect.top + h;
            return true;
        }

        [AOT.MonoPInvokeCallback(typeof(WindowProc))]
        static IntPtr HandleMessage(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp, UIntPtr id, UIntPtr data)
        {
            if (msg == WmClose || msg == WmNcDestroy)
            {
                // Unity can tear down Mono while processing a close. Let the native
                // window receive that message after this managed callback has returned.
                bool removed = RemoveWindowSubclass(hwnd, Procedure, id);
                window = IntPtr.Zero;
                dragging = false;
                if (msg == WmClose && removed && PostMessage(hwnd, msg, wp, lp)) return IntPtr.Zero;
                return DefSubclassProc(hwnd, msg, wp, lp);
            }
            if (msg == WmSizing && Windowed(hwnd))
            {
                ConstrainDrag(hwnd, wp.ToInt32(), lp);
                return new IntPtr(1);
            }
            if (msg == WmEnterSizeMove) dragging = true;
            if (msg == WmExitSizeMove) dragging = false;
            var result = DefSubclassProc(hwnd, msg, wp, lp);
            // Shell snaps and programmatic window changes can arrive while Unity's frame loop
            // is suspended in the background. Constrain the actual proposed client in that message.
            if (msg == WmWindowPosChanging && !dragging && Windowed(hwnd) && !IsIconic(hwnd) &&
                ReadFrame(hwnd, out _, out int frameW, out int frameH))
            {
                var position = Marshal.PtrToStructure<WindowPosition>(lp);
                int w = position.width - frameW, h = position.height - frameH;
                if ((position.flags & SwpNoSize) == 0 && w > 0 && h > 0 && (long)w * Height != (long)h * Width)
                {
                    int scale = Math.Max(minScale, NearestScale(w, h));
                    position.width = frameW + scale * Width;
                    position.height = frameH + scale * Height;
                    Marshal.StructureToPtr(position, lp, false);
                }
            }
            if (msg == WmGetMinMaxInfo && Windowed(hwnd) && ReadFrame(hwnd, out _, out int bx, out int by)
                && GetMaximum(hwnd, bx, by, out var max, out var monitor))
            {
                var size = Marshal.PtrToStructure<MinMaxInfo>(lp);
                size.maxSize = new Point { x = max.W, y = max.H };
                size.maxPosition = new Point { x = max.left - monitor.left, y = max.top - monitor.top };
                minScale = Math.Max(1, Math.Max((size.minTrackSize.x - bx + Width - 1) / Width,
                    (size.minTrackSize.y - by + Height - 1) / Height));
                size.minTrackSize = new Point { x = bx + minScale * Width, y = by + minScale * Height };
                Marshal.StructureToPtr(size, lp, false);
            }
            return result;
        }
    }
}
#endif
