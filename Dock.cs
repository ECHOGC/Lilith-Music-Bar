using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace LilithMusic
{
    internal enum DockState
    {
        Ready,
        Missing,
        FullScreen
    }

    // Keep the previous display state and geometry through brief focus changes
    // or a transient loss of the Dock HWND. Use Player.Now (monotonic seconds).

    internal sealed class VisibilityGate
    {
        bool first = true;
        double since;
        public bool Pending { get; private set; }
        public bool Visible { get; private set; }

        public bool Update(DockState state, double now)
        {
            bool show = state == DockState.Ready;
            if (first)
            {
                first = false;
                Visible = show;
            }

            if (show == Visible)
            {
                Pending = false;
                return Visible;
            }

            if (!Pending)
            {
                Pending = true;
                since = now;
            }

            double delay = show ? .22 : state == DockState.FullScreen ? .32 : .8;
            if (now - since >= delay)
            {
                Visible = show;
                Pending = false;
            }

            return Visible;
        }
    }

    internal static class Dock
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct R
        {
            public int L, T, Rt, B;
            public int W
            {
                get
                {
                    return Rt - L;
                }
            }

            public int H
            {
                get
                {
                    return B - T;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MI
        {
            public int size;
            public R monitor, work;
            public uint flags;
        }

        delegate bool EnumCB(IntPtr h, IntPtr l);
        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromPoint(System.Drawing.Point point, uint flags);
        [DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dx, out uint dy);

        public static bool ScreenAt(int x, int y, out R screen, out R usable, out double dpi)
        {
            var monitor = MonitorFromPoint(new System.Drawing.Point(x, y), 2);
            var info = new MI { size = Marshal.SizeOf(typeof(MI)) };
            bool ok = GetMonitorInfo(monitor, ref info);
            screen = info.monitor;
            usable = info.work;
            uint dx, dy;
            dpi = GetDpiForMonitor(monitor, 0, out dx, out dy) == 0 ? Math.Max(1, dx / 96.0) : 1;
            return ok && screen.W > 0 && screen.H > 0;
        }

        public static DockState VisibilityOn(R screen)
        {
            var focus = GetForegroundWindow();
            if (focus != IntPtr.Zero && IsWindowVisible(focus) && !IsIconic(focus)
                && Covers(Bounds(focus), screen) && BlocksDock(focus, Style(focus, -20).ToInt64()))
                return DockState.FullScreen;
            return DockState.Ready;
        }
        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumCB cb, IntPtr l);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr w);
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr h, out R r);
        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr w, uint flags);
        [DllImport("user32.dll")]
        static extern bool GetMonitorInfo(IntPtr h, ref MI m);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr w, System.Text.StringBuilder b, int n);
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr h, int prop, out int value, int n);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        static extern IntPtr Style(IntPtr h, int n);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        static extern IntPtr Style(IntPtr h, int n, IntPtr bits);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr z, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out System.Drawing.Point p);
        static IntPtr dock;
        static double nextSearch = 0;
        static uint expected;
        static uint lastPid;
        static double recheck;
        static bool lastWasPet;

        static bool IsPet(IntPtr window)
        {
            uint pid;
            if (GetWindowThreadProcessId(window, out pid) == 0 || pid == 0)
                return false;
            if (lastPid == pid && Player.Now < recheck)
                return lastWasPet;
            try
            {
                using (var p = Process.GetProcessById((int)pid))
                {
                    lastWasPet = String.Equals(p.ProcessName, "NoSlackPets", StringComparison.OrdinalIgnoreCase);
                }

                lastPid = pid;
                recheck = Player.Now + 5;
                return lastWasPet;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }

        static bool Covers(R window, R screen)
        {
            return window.L <= screen.L && window.T <= screen.T && window.Rt >= screen.Rt && window.B >= screen.B;
        }

        static bool BlocksDock(IntPtr window, long exStyle)
        {
            if ((exStyle & 0x20) != 0)
                return false; // WS_EX_TRANSPARENT
            var n = new System.Text.StringBuilder(96);
            GetClassName(window, n, 96);
            string cls = n.ToString();
            if (cls == "WorkerW" || cls == "Progman" || cls == "Shell_TrayWnd")
                return false;
            // NoSlackPets uses a monitor-sized Unity window. Interacting with the
            // pet can turn off click-through. Other Unity games still block the bar.
            return !IsPet(window);
        }

#if QA

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        public static void CheckVisibility(System.Text.StringBuilder log)
        {
            var g = new VisibilityGate();
            Require(g.Update(DockState.Ready, 0), "First valid Dock");
            for (int i = 1; i <= 500; i++)
            {
                double t = i;
                Require(g.Update(DockState.FullScreen, t) && g.Update(DockState.Ready, t + .13), "Focus pulse");
                Require(g.Update(DockState.Missing, t + .25) && g.Update(DockState.Missing, t + .72) && g.Update(DockState.Ready, t + .91), "Dock pulse");
            }

            Require(g.Update(DockState.FullScreen, 501) && !g.Update(DockState.FullScreen, 501.35), "Real fullscreen");
            Require(!g.Update(DockState.Ready, 502) && !g.Update(DockState.FullScreen, 502.12), "False return");
            Require(!g.Update(DockState.Ready, 503) && g.Update(DockState.Ready, 503.26), "Exit fullscreen");
            Require(g.Update(DockState.Missing, 504) && !g.Update(DockState.Missing, 504.82), "Persistent Dock loss");
            Require(!g.Update(DockState.Ready, 505) && g.Update(DockState.Ready, 505.3), "Dock restored");
            var cold = new VisibilityGate();
            Require(!cold.Update(DockState.Missing, 0) && !cold.Update(DockState.Ready, 2) && cold.Update(DockState.Ready, 2.25), "Delayed Dock startup");
            log.AppendLine("PASS visibility: 500 focus + 500 Dock pulses, sustained fullscreen, recovery, Dock loss and delayed startup");
            var probe = new Window
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -6400,
                Top = -5200,
                Width = 120,
                Height = 30
            };
            var other = new WindowInteropHelper(probe).EnsureHandle();
            Require(BlocksDock(other, 0) && !BlocksDock(other, 0x20), "Other process / click-through");
            Require(Covers(new R { L = -1920, T = 0, Rt = 0, B = 1080 }, new R { L = -1920, T = 0, Rt = 0, B = 1080 }) && !Covers(new R { L = 0, T = 47, Rt = 2560, B = 1380 }, new R { L = 0, T = 0, Rt = 2560, B = 1440 }), "Monitor bounds");
            log.AppendLine("PASS non-pet fullscreen, other monitor, normal maximized window and click-through");
            // Read the actual HWND but pass both input styles to BlocksDock. This does
            // not focus the pet, send input, or change any other window's style.
            IntPtr pet = IntPtr.Zero;
            foreach (var p in Process.GetProcessesByName("NoSlackPets"))
            {
                using (p)
                {
                    uint id = (uint)p.Id;
                    EnumWindows(delegate (IntPtr w, IntPtr unused)
                    {
                        uint pid;
                        GetWindowThreadProcessId(w, out pid);
                        if (pid != id || !IsWindowVisible(w))
                            return true;
                        var cls = new System.Text.StringBuilder(96);
                        GetClassName(w, cls, 96);
                        if (cls.ToString() != "UnityWndClass")
                            return true;
                        pet = w;
                        return false;
                    }, IntPtr.Zero);
                    if (pet != IntPtr.Zero)
                        break;
                }
            }

            if (pet != IntPtr.Zero)
            {
                MI mi = new MI
                {
                    size = Marshal.SizeOf(typeof(MI))
                };
                Require(GetMonitorInfo(MonitorFromWindow(pet, 2), ref mi), "Pet monitor");
                long style = Style(pet, -20).ToInt64();
                bool covers = Covers(Bounds(pet), mi.monitor);
                var gate = new VisibilityGate();
                Require(gate.Update(DockState.Ready, 0), "Start");
                for (int i = 1; i <= 200; i++)
                {
                    long sample = i % 2 == 0 ? style | 0x20 : style & ~0x20L;
                    bool blocked = BlocksDock(pet, sample);
                    Require(!blocked && gate.Update(blocked ? DockState.FullScreen : DockState.Ready, i * .55), "Pet focus cycle");
                }

                Require(BlocksDock(other, 0) && !BlocksDock(pet, style & ~0x20L), "Recheck cached PID");
                log.AppendLine("PASS live NoSlackPets HWND, UnityWndClass, covers monitor=" + covers + ", exStyle=0x" + style.ToString("x") + ", 200 simulated style switches + PID change");
            }
            else
                log.AppendLine("SKIP NoSlackPets window not found");
            probe.Close();
        }

#endif

        public static void NonActivating(Window own)
        {
            IntPtr h = new WindowInteropHelper(own).Handle;
            Style(h, -20, new IntPtr(Style(h, -20).ToInt64() | 0x08000080));
        }

        public static R Bounds(IntPtr h)
        {
            R r;
            GetWindowRect(h, out r);
            return r;
        }

        public static bool Position(Window own, int x, int y, int w, int h)
        {
            IntPtr hwnd = new WindowInteropHelper(own).Handle;
            if (hwnd == IntPtr.Zero)
                return false;
            var before = Bounds(hwnd);
            if (before.L != x || before.T != y || before.W != w || before.H != h)
                return SetWindowPos(hwnd, new IntPtr(-1), x, y, w, h, 0x0010 | 0x0200);
            return false;
        }

        static bool Valid(IntPtr w, out R rect, out R screen)
        {
            rect = new R();
            screen = new R();
            uint pid;
            int cloak;
            if (w == IntPtr.Zero || !IsWindowVisible(w) || IsIconic(w) || GetWindowThreadProcessId(w, out pid) == 0 || pid != expected)
                return false;
            if (DwmGetWindowAttribute(w, 14, out cloak, 4) == 0 && cloak != 0)
                return false;
            if (!GetWindowRect(w, out rect) || rect.H < 22 || rect.H > 160 || rect.W < 680)
                return false;
            MI m = new MI
            {
                size = Marshal.SizeOf(typeof(MI))
            };
            if (!GetMonitorInfo(MonitorFromWindow(w, 2), ref m))
                return false;
            screen = m.monitor;
            return Math.Abs(rect.T - screen.T) <= 4 && rect.W >= screen.W * .90;
        }

        public static DockState Locate(out R rect, out double scale)
        {
            R screen;
            scale = 1;
            if (!Valid(dock, out rect, out screen))
            {
                if (Player.Now < nextSearch)
                    return DockState.Missing;
                nextSearch = Player.Now + .45;
                dock = IntPtr.Zero;
                foreach (var p in Process.GetProcessesByName("Microsoft.CmdPal.UI"))
                {
                    using (p)
                    {
                        expected = (uint)p.Id;
                        IntPtr fallback = IntPtr.Zero;
                        EnumWindows(delegate (IntPtr w, IntPtr unused)
                        {
                            R test, sc;
                            if (!Valid(w, out test, out sc))
                                return true;
                            var name = new System.Text.StringBuilder(128);
                            GetClassName(w, name, 128);
                            if (name.ToString() != "WinUIDesktopWin32WindowClass")
                                return true;
                            if (sc.L == 0 && sc.T == 0)
                            {
                                dock = w;
                                return false;
                            }

                            fallback = w;
                            return true;
                        }, IntPtr.Zero);
                        if (dock == IntPtr.Zero)
                            dock = fallback;
                        if (dock != IntPtr.Zero)
                            break;
                    }
                }

                if (!Valid(dock, out rect, out screen))
                    return DockState.Missing;
            }

            nextSearch = 0;
            scale = Math.Max(1, GetDpiForWindow(dock) / 96.0);
            var focus = GetForegroundWindow();
            if (focus != IntPtr.Zero && focus != dock && IsWindowVisible(focus) && !IsIconic(focus) && Covers(Bounds(focus), screen) && BlocksDock(focus, Style(focus, -20).ToInt64()))
                return DockState.FullScreen;
            return DockState.Ready;
        }
    }
}
