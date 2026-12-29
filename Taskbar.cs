using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using R = LilithMusic.Dock.R;

namespace LilithMusic
{
    // Read-only placement. The shell owns its entire taskbar, including any gap.
    internal static class Taskbar
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

        sealed class Sample
        {
            public IntPtr Handle;
            public R Bar, Slot;
            public int Tray;
            public double Scale, Started;
            public bool Stable;
        }

        static volatile Sample latest;
        static int busy;

        static bool Same(R a, R b)
        {
            return a.L == b.L && a.T == b.T && a.Rt == b.Rt && a.B == b.B;
        }

        static int Px(double scale, int units) { return (int)Math.Ceiling(scale * units); }

        // Sweep the union of occupied intervals, including nested and overlapping controls.
        // Leave space for Widgets, the tray, and a button appearing between two samples.
        static R Gap(R bar, int tray, double scale, List<R> occupied)
        {
            int left = bar.L + Px(scale, 232);
            int right = Math.Min(bar.Rt - Px(scale, 240), tray - Px(scale, 20));
            int pad = Px(scale, 36);
            int min = Px(scale, 288);
            R best = new R();
            occupied.Sort(delegate(R a, R b) { return a.L.CompareTo(b.L); });
            for (int i = 0; i <= occupied.Count && left < right; i++)
            {
                int end = i == occupied.Count ? right : Math.Min(right, occupied[i].L - pad);
                if (end - left >= min && end - left >= best.W)
                    best = new R { L = left, Rt = end, T = bar.T + 2, B = bar.B - 2 };
                if (i < occupied.Count) left = Math.Max(left, occupied[i].Rt + pad);
            }
            return best;
        }

        // Never request text, names, values, icons or automation patterns. Read one
        // batch of cached properties on an MTA worker, then discard the elements.
        static R Measure(Sample s)
        {
            var root = AutomationElement.FromHandle(s.Handle);
            var request = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            request.Add(AutomationElement.BoundingRectangleProperty);
            request.Add(AutomationElement.ControlTypeProperty);
            request.Add(AutomationElement.IsOffscreenProperty);
            AutomationElementCollection controls;
            using (request.Activate())
                controls = root.FindAll(TreeScope.Descendants, Automation.ControlViewCondition);

            var occupied = new List<R>();
            R bar = s.Bar;
            int appButtons = 0;
            bool sawTray = s.Tray < bar.Rt;
            foreach (AutomationElement item in controls)
            {
                var info = item.Cached;
                if (info.IsOffscreen) continue;
                var rect = info.BoundingRectangle;
                if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0 || rect.Bottom <= bar.T
                    || rect.Top >= bar.B || rect.Right <= bar.L || rect.Left >= bar.Rt) continue;
                var type = info.ControlType;
                // The task list and full-width shell hosts include their empty background.
                if (rect.Width >= bar.W * .50 && (type == ControlType.Pane || type == ControlType.Group
                    || type == ControlType.ToolBar || type == ControlType.List || type == ControlType.Custom))
                    continue;
                var r = new R { L = (int)Math.Floor(rect.Left), Rt = (int)Math.Ceiling(rect.Right) };
                occupied.Add(r);
                if (type != ControlType.Button && type != ControlType.ListItem
                    && type != ControlType.SplitButton && type != ControlType.CheckBox) continue;
                if (r.L >= bar.Rt - Px(s.Scale, 160)) sawTray = true;
                if (r.W >= Px(s.Scale, 20) && r.Rt <= Math.Min(s.Tray, bar.Rt - Px(s.Scale, 240)))
                    appButtons++;
            }
            // A partial accessibility tree can look like a very large free space.
            if (!sawTray || appButtons < 2) return new R();
            return Gap(bar, s.Tray, s.Scale, occupied);
        }

        static void Refresh(Sample s, Sample previous)
        {
            try
            {
                s.Slot = Measure(s);
                s.Stable = s.Slot.W > 0 && previous != null && Same(previous.Slot, s.Slot);
            }
            catch (Exception) { /* Explorer restarted or its accessibility provider is unavailable. */ }
            finally
            {
                latest = s;
                Interlocked.Exchange(ref busy, 0);
            }
        }

        public static bool TryLocate(out R bar, out R slot, out bool inside)
        {
            bar = slot = new R();
            inside = false;
            IntPtr h = FindWindow("Shell_TrayWnd", null);
            int cloaked;
            if (h == IntPtr.Zero || !IsWindowVisible(h)
                || (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0)) return false;
            bar = Dock.Bounds(h);
            R screen, work;
            double scale;
            if (!Dock.ScreenAt(bar.L + bar.W / 2, bar.T + bar.H / 2, out screen, out work, out scale)
                || bar.W < screen.W * .90 || bar.H < Px(scale, 24) || bar.H > Px(scale, 128)) return false;
            bool bottom = Math.Abs(bar.B - screen.B) <= 2;
            if (!bottom && Math.Abs(bar.T - screen.T) > 2) return false;

            // Safe default while Explorer settles, or if UI Automation is slow/unavailable.
            int margin = Px(scale, 6), height = Px(scale, 36);
            int y = bottom ? Math.Min(work.B, bar.T) - margin - height : Math.Max(work.T, bar.B) + margin;
            if (y < work.T || y + height > work.B || work.W <= margin * 2) return false;
            slot = new R { L = work.L + margin, Rt = work.Rt - margin, T = y, B = y + height };
            IntPtr notify = FindWindowEx(h, IntPtr.Zero, "TrayNotifyWnd", null);
            int tray = bar.Rt;
            if (notify != IntPtr.Zero && IsWindowVisible(notify))
            {
                R bounds = Dock.Bounds(notify);
                if (bounds.W > 0 && bounds.T < bar.B && bounds.B > bar.T)
                    tray = Math.Min(tray, bounds.L);
            }
            double now = Player.Now;
            var old = latest;
            if (old != null && (old.Handle != h || !Same(old.Bar, bar) || old.Tray != tray
                || old.Scale != scale || now - old.Started > 1.6)) old = null;
            if (old != null && old.Stable)
            {
                slot = old.Slot;
                inside = true;
            }
            if ((old == null || now - old.Started >= .4) && Interlocked.CompareExchange(ref busy, 1, 0) == 0)
            {
                var next = new Sample { Handle = h, Bar = bar, Tray = tray, Scale = scale, Started = now };
                ThreadPool.QueueUserWorkItem(delegate { Refresh(next, old); });
            }
            return true;
        }

#if QA
        public static void Check()
        {
            R bar = new R { L = -1920, Rt = 0, T = 1032, B = 1080 };
            var spans = new List<R> {
                new R { L = -1120, Rt = -800 }, new R { L = -1380, Rt = -995 },
                new R { L = -1360, Rt = -1340 }, new R { L = -280, Rt = 0 }
            };
            R gap = Gap(bar, -280, 1, spans);
            if (gap.L != -764 || gap.Rt != -316 || gap.T <= bar.T || gap.B >= bar.B)
                throw new InvalidOperationException("Taskbar: overlapping or unsorted controls");
            spans.Add(new R { L = -580, Rt = -520 });
            if (Gap(bar, -280, 1, spans).W != 0)
                throw new InvalidOperationException("Taskbar: fragmented gaps");
            if (Gap(bar, -280, 2, new List<R> { new R { L = -1300, Rt = -800 } }).W != 0)
                throw new InvalidOperationException("Taskbar: high DPI");
        }
#endif
    }
}
