using System;
using R = LilithMusic.Dock.R;

namespace LilithMusic
{
    internal enum Anchor { Island, Taskbar, PowerToys }

    // Positions are in desktop pixels, including negative coordinates on secondary screens.
    // The saved free position is independent of both horizontal toolbar offsets.
    internal sealed class Placement
    {
        public Anchor Choice = Anchor.Island;
        public Anchor Active = Anchor.Island;
        public R Area, Screen, Work;
        public double Scale = 1;
        public bool Inside;
        public int DockShift, TaskShift;
        int? left, top;
        int fromX, fromY, fromShift;
        bool dragging;
        double missingSince = -1;

        public string Status
        {
            get
            {
                if (Active != Choice) return "等待原位置 · 临时悬浮";
                if (Active == Anchor.PowerToys) return "PowerToys 顶栏";
                if (Active == Anchor.Taskbar) return Inside ? "任务栏空位" : "任务栏旁";
                return "自由悬浮 · 不吸附";
            }
        }

        public void Read(string line)
        {
            int i = line.IndexOf('=');
            if (i < 1) return;
            string value = line.Substring(i + 1);
            int n;
            if (line.StartsWith("mode=", StringComparison.Ordinal))
            {
                Anchor mode;
                if (Enum.TryParse(value, out mode) && Enum.IsDefined(typeof(Anchor), mode)) Choice = mode;
                return;
            }
            if (!int.TryParse(value, out n) || n < -100000 || n > 100000) return;
            switch (line.Substring(0, i))
            {
                case "shift": DockShift = n; break;
                case "taskShift": TaskShift = n; break;
                case "left": left = n; break;
                case "top": top = n; break;
            }
        }

        public string Settings()
        {
            return "mode=" + Choice + "\r\nshift=" + DockShift + "\r\ntaskShift=" + TaskShift + "\r\n"
                + (left.HasValue && top.HasValue ? "left=" + left + "\r\ntop=" + top + "\r\n" : "");
        }

        public void Select(Anchor value)
        {
            Choice = value;
            dragging = false;
            missingSince = -1;
        }

        public void Reset()
        {
            if (Active == Anchor.Island) { left = null; top = null; }
            if (Active == Anchor.Taskbar) TaskShift = 0;
            if (Active == Anchor.PowerToys) DockShift = 0;
        }

        bool LocateIsland()
        {
            // Pick the nearest connected display if the saved monitor was removed.
            int x = left.HasValue ? left.Value + 160 : 0;
            int y = top.HasValue ? top.Value + 18 : 0;
            if (!Dock.ScreenAt(x, y, out Screen, out Work, out Scale)) return false;
            Area = Screen;
            Active = Anchor.Island;
            Inside = false;
            return true;
        }

        public DockState Locate(double now)
        {
            if (dragging) return DockState.Ready;
            if (Choice == Anchor.PowerToys)
            {
                double dpi;
                R dock;
                var state = Dock.Locate(out dock, out dpi);
                if (state != DockState.Missing && Dock.ScreenAt(dock.L + dock.W / 2, dock.T, out Screen, out Work, out Scale))
                {
                    missingSince = -1;
                    Active = Choice;
                    Area = dock;
                    Scale = dpi;
                    return state;
                }
            }
            if (Choice == Anchor.Taskbar)
            {
                R taskbar, slot;
                bool inside;
                if (Taskbar.TryLocate(out taskbar, out slot, out inside)
                    && Dock.ScreenAt(taskbar.L + taskbar.W / 2, taskbar.T + taskbar.H / 2, out Screen, out Work, out Scale))
                {
                    missingSince = -1;
                    Active = Choice;
                    Area = slot;
                    Inside = inside;
                    return Dock.VisibilityOn(Screen);
                }
            }
            // A brief shell restart must not move the bar. If the host stays unavailable,
            // keep settings reachable on a floating island and return when it reappears.
            if (Choice != Anchor.Island)
            {
                if (missingSince < 0) missingSince = now;
                if (now - missingSince < .65) return DockState.Missing;
            }
            return LocateIsland() ? Dock.VisibilityOn(Screen) : DockState.Missing;
        }

        public void Drag(double dx, double dy, int x, int y)
        {
            if (!dragging)
            {
                dragging = true;
                fromX = x;
                fromY = y;
                fromShift = Active == Anchor.Taskbar ? TaskShift : DockShift;
            }
            if (Active == Anchor.Island)
            {
                left = fromX + (int)Math.Round(dx);
                top = fromY + (int)Math.Round(dy);
                LocateIsland();
            }
            else
            {
                int shift = fromShift + (int)Math.Round(dx / Scale);
                if (Active == Anchor.PowerToys) DockShift = shift;
                else TaskShift = shift;
            }
        }

        public bool EndDrag(int x, int y)
        {
            if (!dragging) return false;
            dragging = false;
            if (Active == Anchor.Island) { left = x; top = y; }
            return true;
        }

        static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        public void Layout(out int x, out int y, out int w, out int h)
        {
            if (Active == Anchor.Island)
            {
                w = Math.Min(Screen.W, (int)Math.Round(410 * Scale));
                h = Math.Min((int)Math.Round(39 * Scale), Math.Max(1, w / 8));
                x = Clamp(left ?? (Work.L + (Work.W - w) / 2), Screen.L, Screen.Rt - w);
                y = Clamp(top ?? (Work.T + (int)(56 * Scale)), Screen.T, Screen.B - h);
                return;
            }
            if (Active == Anchor.Taskbar)
            {
                w = Math.Min(Area.W, (int)Math.Round(390 * Scale));
                h = Math.Min(Math.Min(Area.H, (int)(36 * Scale)), Math.Max(1, w / 8));
                x = Clamp(Area.L + (Area.W - w) / 2 + (int)(TaskShift * Scale), Area.L, Area.Rt - w);
                y = Area.T + (Area.H - h) / 2;
                return;
            }
            h = Math.Max(22, Area.H - (int)Math.Round(3 * Scale));
            w = (int)Math.Min(h * 14.0, Math.Max(h * 9.5, Area.W * .28));
            int edge = (int)Math.Min(Area.W * .10, 125 * Scale);
            int right = (int)Math.Min(Area.W * .39, 530 * Scale);
            if (Area.W < 1600 * Scale) w = Math.Min(w, (int)(Area.W * .36));
            if (w < h * 9.4) h = (int)(w / 9.4);
            int center = Area.L + (Area.W - w) / 2;
            x = Clamp(center + (int)(DockShift * Scale), Area.L + edge, Math.Max(Area.Rt - right - w, center));
            y = Area.T + (Area.H - h) / 2;
        }

        public R Panel(int x, int y, int w, int h, int fw, int fh)
        {
            int margin = (int)Math.Round(6 * Scale);
            fw = Math.Min(fw, Work.W - 2 * margin);
            fh = Math.Min(fh, Work.H - 2 * margin);
            int l = Clamp(x + (w - fw) / 2, Work.L + margin, Work.Rt - margin - fw);
            int below = (Active == Anchor.PowerToys ? Area.B : y + h) + margin;
            int above = y - margin - fh;
            int t = below + fh + margin <= Work.B || y < Work.T + (Work.H - h) / 2 ? below : above;
            t = Clamp(t, Work.T + margin, Work.B - margin - fh);
            return new R { L = l, T = t, Rt = l + fw, B = t + fh };
        }

#if QA
        public static void Check()
        {
            var p = new Placement();
            if (p.Choice != Anchor.Island) throw new Exception("Island default");
            p.Read("left=-1701");
            p.Read("top=677");
            p.Read("shift=92");
            p.Read("taskShift=-88");
            p.Read("mode=Taskbar");
            var restored = new Placement();
            foreach (string line in p.Settings().Split('\n')) restored.Read(line.TrimEnd('\r'));
            if (restored.Settings() != p.Settings()) throw new Exception("Position round trip");
            int x, y, w, h;
            foreach (double dpi in new[] { 1, 1.25, 1.5, 2 })
            {
                p.Scale = dpi;
                p.Active = Anchor.Island;
                p.Screen = new R { L = -1920, T = 0, Rt = 0, B = 1080 };
                p.Work = new R { L = -1920, T = 0, Rt = 0, B = 1020 };
                p.Layout(out x, out y, out w, out h);
                if (x != -1701 || y != 677) throw new Exception("Island must not snap");
                foreach (int l in new[] { -1920, -w })
                foreach (int t in new[] { 0, 1080 - h })
                {
                    R f = p.Panel(l, t, w, h, (int)(456 * dpi), (int)(478 * dpi));
                    if (f.L < -1920 || f.Rt > 0 || f.T < 0 || f.B > 1020)
                        throw new Exception("Panel escaped the work area");
                }
                p.Screen = p.Work = new R { L = 0, T = 0, Rt = 1920, B = 1080 };
                p.Layout(out x, out y, out w, out h);
                if (x != 0 || y != 677) throw new Exception("Removed monitor");
                p.Active = Anchor.Taskbar;
                p.Area = new R { L = 1000, Rt = 1630, T = 1020, B = 1080 };
                p.Layout(out x, out y, out w, out h);
                if (x < 1000 || x + w > 1630 || y < 1020 || y + h > 1080)
                    throw new Exception("Taskbar slot");
                R popup = p.Panel(x, y, w, h, 456, 478);
                if (popup.B >= y) throw new Exception("Open above taskbar");
            }
            p.Active = Anchor.Island;
            p.Drag(37, 55, 125, 160);
            p.Layout(out x, out y, out w, out h);
            if (x != 162 || y != 215 || !p.EndDrag(x, y) || p.DockShift != 92 || p.TaskShift != -88)
                throw new Exception("Two axis drag and independent offsets");
        }
#endif
    }
}
