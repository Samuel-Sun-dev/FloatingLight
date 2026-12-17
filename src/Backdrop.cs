using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace TickerGlass
{
    // The compositor samples the desktop behind this window, clipped to its curved outline.
    internal sealed class Backdrop : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct QueueOptions { public int Size, ThreadType, Apartment; }
        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopInterop
        {
            void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool onTop, out IntPtr result);
        }
        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options, out IntPtr controller);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int val, int size);
        [StructLayout(LayoutKind.Sequential)]
        struct Rectangle { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateWindowEx(
            uint ex, string cls, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr module, IntPtr create);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rectangle rect);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, int flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        readonly IntPtr front, plate;
        readonly HwndSource source;
        bool syncing;
        static IntPtr queue;
        static Compositor compositor;
        DesktopWindowTarget target;
        SpriteVisual visual;
        CompositionRoundedRectangleGeometry outline;

        public Backdrop(IntPtr hwnd)
        {
            front = hwnd;
            source = HwndSource.FromHwnd(front);
            // Composition targets sit above the WPF pixels. Use a non-activating,
            // click-through backing window immediately below the interactive one.
            const uint noActivate = 0x08000000, toolWindow = 0x80, transparent = 0x20, noBitmap = 0x00200000;
            plate = CreateWindowEx(noActivate | toolWindow | transparent | noBitmap, "STATIC", "", 0x80000000,
                0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (plate == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                Attach(plate);
                source.AddHook(OnMessage);
                Sync();
            }
            catch { DestroyWindow(plate); throw; }
        }

        void Attach(IntPtr hwnd)
        {
            int enable = 1;
            Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd, 17, ref enable, 4)); // DWMWA_USE_HOSTBACKDROPBRUSH
            if (queue == IntPtr.Zero)
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QueueOptions { Size = 12, ThreadType = 2 }, out queue));
            if (compositor == null) compositor = new Compositor();
            IntPtr raw;
            ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(hwnd, false, out raw);
            try { target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(raw); }
            finally { Marshal.Release(raw); }
            visual = compositor.CreateSpriteVisual();
            outline = compositor.CreateRoundedRectangleGeometry();
            visual.Clip = compositor.CreateGeometricClip(outline);
            visual.Brush = compositor.CreateHostBackdropBrush();
            target.Root = visual;
        }

        IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x47 || msg == 6 || msg == 0x18) Sync(); // position, activation or visibility
            if (msg == 2) ShowWindow(plate, 0);
            return IntPtr.Zero;
        }

        void Sync()
        {
            if (syncing) return;
            syncing = true;
            try
            {
                Rectangle r;
                if (!IsWindowVisible(front) || IsIconic(front) || !GetWindowRect(front, out r)) { ShowWindow(plate, 0); return; }
                int top = GetWindowLong(front, -20) & 8;
                if (top != (GetWindowLong(plate, -20) & 8))
                    SetWindowPos(plate, new IntPtr(top == 0 ? -2 : -1), 0, 0, 0, 0, 0x13);
                SetWindowPos(plate, front, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x50);
            }
            finally { syncing = false; }
        }

        public void SetBlurOpacity(double opacity) { visual.Opacity = (float)opacity; }

        public void Resize(double width, double height, double scale, double zoom)
        {
            visual.Size = outline.Size = new Vector2((float)(width * scale), (float)(height * scale));
            outline.CornerRadius = new Vector2((float)(22 * scale * zoom));
        }

        public void Dispose()
        {
            try
            {
                if (!source.IsDisposed) source.RemoveHook(OnMessage);
                target.Root = null;
                visual.Dispose();
                outline.Dispose();
                target.Dispose();
            }
            finally { DestroyWindow(plate); }
        }
    }
}
