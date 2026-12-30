using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace LilithMusic
{
    // Windows supplies a live, frosted view behind this window. Mix that
    // with the clear background without reading any desktop pixels back.
    sealed class Backdrop : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct QueueOptions { public int Size, ThreadType, Apartment; }

        [DllImport("CoreMessaging.dll")]
        static extern int CreateDispatcherQueueController(QueueOptions options, out IntPtr controller);

        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompositorDesktopInterop
        {
            void CreateDesktopWindowTarget(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
        }

        // One dispatcher queue and compositor for the application's STA.
        static DispatcherQueueController controller;
        static Compositor compositor;
        static void EnsureCompositor()
        {
            if (compositor != null) return;
            if (controller == null && DispatcherQueue.GetForCurrentThread() == null)
            {
                var opts = new QueueOptions { Size = Marshal.SizeOf(typeof(QueueOptions)), ThreadType = 2, Apartment = 2 };
                IntPtr ptr;
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(opts, out ptr));
                try { controller = (DispatcherQueueController)Marshal.GetObjectForIUnknown(ptr); }
                finally { Marshal.Release(ptr); }
            }
            compositor = new Compositor();
        }

        HwndSource window;
        DesktopWindowTarget target;
        SpriteVisual visual;
        CompositionBackdropBrush brush;
        CompositionRoundedRectangleGeometry shape;
        CompositionGeometricClip clip;
        bool failed;
        public bool Available { get { return !failed; } }
        public bool Active { get; private set; }
#if QA
        internal int TestMix { get { return Active ? (int)Math.Round(visual.Opacity * 100) : 0; } }
#endif

        void Create(int x, int y, int w, int h)
        {
            EnsureCompositor();
            var p = new HwndSourceParameters("Lilith Music Bar · Frost")
            {
                Width = w, Height = h, PositionX = x, PositionY = y,
                WindowStyle = unchecked((int)0x80000000),
                // A no-redirection window lets the compositor own every pixel.
                ExtendedWindowStyle = 0x082000A8
            };
            window = new HwndSource(p);
            if (!GlassLayer.Set(window.Handle, 17, 1)) // DWMWA_USE_HOSTBACKDROPBRUSH
                throw new InvalidOperationException();
            GlassLayer.Set(window.Handle, 34, unchecked((int)0xfffffffe));
            IntPtr ptr;
            ((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(window.Handle, true, out ptr);
            try { target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr); }
            finally { Marshal.Release(ptr); }
            brush = compositor.CreateHostBackdropBrush();
            shape = compositor.CreateRoundedRectangleGeometry();
            clip = compositor.CreateGeometricClip(shape);
            visual = compositor.CreateSpriteVisual();
            visual.Clip = clip;
            visual.Brush = brush;
            target.Root = visual;
        }

        public void Hide()
        {
            if (window != null) GlassLayer.HideSurface(window.Handle);
            Active = false;
        }

        public void Sync(IntPtr front, int amount, double panelWidth)
        {
            if (failed || front == IntPtr.Zero || amount <= 0) { Hide(); return; }
            try
            {
                var r = Dock.Bounds(front);
                if (r.W < 1 || r.H < 1) { Hide(); return; }
                if (window == null) Create(r.L, r.T, r.W, r.H);
                var size = new Vector2(r.W, r.H);
                if (visual.Size != size)
                {
                    shape.CornerRadius = new Vector2((float)(19 * r.W / panelWidth));
                    shape.Size = visual.Size = size;
                }
                float strength = amount / 100f;
                if (visual.Opacity != strength) visual.Opacity = strength;
                Active = GlassLayer.PlaceBelow(window.Handle, front, r.L, r.T, r.W, r.H);
            }
            catch
            {
                failed = true;
                Dispose();
            }
        }

        public void Dispose()
        {
            Hide();
            if (target != null) target.Dispose();
            if (visual != null) visual.Dispose();
            if (clip != null) clip.Dispose();
            if (shape != null) shape.Dispose();
            if (brush != null) brush.Dispose();
            if (window != null) window.Dispose();
            window = null;
            target = null;
            visual = null;
            clip = null;
            shape = null;
            brush = null;
        }
    }
}
