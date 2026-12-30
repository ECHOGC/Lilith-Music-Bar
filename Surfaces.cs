using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace LilithMusic
{
    enum Skin
    {
        Classic,
        Follow,
        Clear,
        Acrylic,
        Mica,
        MicaAlt
    }

    static class Skins
    {
        public static readonly string[] Names =
        {
            "深色胶囊",
            "跟随 Dock",
            "全透明",
            "亚克力",
            "云母",
            "云母 Alt"
        };
        public static readonly string[] Notes =
        {
            "深色渐变胶囊，播放键与当前歌词用珊瑚红点亮。",
            "音乐条透出 Dock，展开面板跟随它的材质与明暗。",
            "音乐条无底色。选中后可调节面板的透明度和背景模糊。",
            "冰蓝色亚克力，柔化背后的桌面色彩。",
            "雾蓝色云母，底色随桌面壁纸变化。",
            "淡紫色云母 Alt，突出播放控件与当前歌词。"
        };

        public static int Native(Skin s)
        {
            return s == Skin.Acrylic ? 3 : s == Skin.Mica ? 2 : s == Skin.MicaAlt ? 4 : 0;
        }

        public static bool Bare(Skin s)
        {
            return s == Skin.Follow || s == Skin.Clear;
        }

        public static Skin Parse(string text)
        {
            for (int i = 0; i < Names.Length; i++)
                if (String.Equals(text, ((Skin)i).ToString(), StringComparison.OrdinalIgnoreCase))
                    return (Skin)i;
            return Skin.Classic;
        }

        public static bool EffectsEnabled()
        {
            try
            {
                if (SystemParameters.HighContrast)
                    return false;
                return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1)) != 0;
            }
            catch
            {
                return true;
            }
        }
    }

    // Follow mode shows the actual Dock material below the ribbon, exactly once.
    // Only the material and text-theme names are read from PowerToys.

    sealed class DockAppearance
    {
        public string Name = "当前背景";
        public bool Light;
        public Skin Material = Skin.Clear;
        DateTime stamp;
        string theme = "Dark";
        readonly string cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Packages\Microsoft.CommandPalette_8wekyb3d8bbwe\LocalState\settings.json");

        public void Check()
        {
            try
            {
                DateTime modified = File.GetLastWriteTimeUtc(cfg);
                if (modified != stamp && File.Exists(cfg))
                {
                    string json;
                    using (var file = new FileStream(cfg, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        if (file.Length > 1024 * 1024)
                            return;
                        using (var sr = new StreamReader(file))
                            json = sr.ReadToEnd();
                    }

                    var top = new JavaScriptSerializer().Deserialize<Map>(json);
                    var panel = top["DockSettings"] as Map;
                    string value = panel.ContainsKey("Backdrop") ? Convert.ToString(panel["Backdrop"]) : "";
                    Skin parsed = Skins.Parse(value);
                    Material = Skins.Native(parsed) == 0 ? Skin.Clear : parsed;
                    Name = Material != Skin.Clear ? Skins.Names[(int)Material]
                        : String.Equals(value, "Transparent", StringComparison.OrdinalIgnoreCase) ? "透明" : "自定义";
                    theme = panel.ContainsKey("Theme") ? Convert.ToString(panel["Theme"]) : "Default";
                    stamp = modified;
                }

                Light = theme == "Light" || (theme != "Dark" && Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0)) != 0);
            }
            catch
            { /* A partially written settings file is retried on the next refresh. */
            }
        }
    }

    // A WPF layered window can display per-pixel transparency but cannot also
    // host a system backdrop reliably. This separate non-activating surface is
    // directly *below* our interactive layer and never modifies another app.

    sealed class GlassLayer : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Margins
        {
            public int l, r, t, b;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins m);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr h, IntPtr above, int x, int y, int w, int height, uint flags);
        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        HwndSource surface;
        int material;
        bool? lightSurface;
        bool usable = true;
        public IntPtr Handle
        {
            get
            {
                return surface == null ? IntPtr.Zero : surface.Handle;
            }
        }

        public int Applied
        {
            get
            {
                int type;
                return Handle != IntPtr.Zero && DwmGetWindowAttribute(Handle, 38, out type, 4) == 0 ? type : 0;
            }
        }

        internal static bool Set(IntPtr h, int prop, int status)
        {
            return DwmSetWindowAttribute(h, prop, ref status, 4) == 0;
        }

        public void Hide()
        {
            HideSurface(Handle);
        }

        internal static void HideSurface(IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero && IsWindowVisible(hwnd)) ShowWindow(hwnd, 0);
        }

        internal static bool PlaceBelow(IntPtr surface, IntPtr front, int x, int y, int w, int h)
        {
            var r = Dock.Bounds(surface);
            if (IsWindowVisible(surface) && r.L == x && r.T == y && r.W == w && r.H == h && GetWindow(front, 2) == surface)
                return true;
            if (SetWindowPos(surface, front, x, y, w, h, 0x0010 | 0x0040 | 0x0200)) return true;
            HideSurface(surface);
            return false;
        }

        public bool Sync(IntPtr front, int x, int y, int w, int h, Skin selected, bool allowed, bool light = false)
        {
            int type = Skins.Native(selected);
            if (!allowed || type == 0 || front == IntPtr.Zero || w < 1 || h < 1 || !usable)
            {
                Hide();
                return false;
            }

            try
            {
                if (surface == null)
                {
                    var options = new HwndSourceParameters("Lilith Music Bar · Material");
                    options.Width = w;
                    options.Height = h;
                    options.PositionX = x;
                    options.PositionY = y;
                    options.WindowStyle = unchecked((int)0x80000000); // WS_POPUP
                    options.ExtendedWindowStyle = 0x080000A8; // no activation, tool, transparent, topmost
                    options.UsesPerPixelOpacity = false;
                    surface = new HwndSource(options);
                    surface.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var margin = new Margins
                    {
                        l = -1,
                        r = -1,
                        t = -1,
                        b = -1
                    };
                    if (DwmExtendFrameIntoClientArea(Handle, ref margin) != 0)
                        throw new InvalidOperationException();
                    Set(Handle, 33, 2); // system corner rounding
                    Set(Handle, 34, unchecked((int)0xfffffffe)); // omit default frame
                }

                // Dock brightness can change without changing its material.
                // Keep the same window in the same position while adjusting it.
                if (lightSurface != light)
                {
                    if (!Set(Handle, 20, light ? 0 : 1)) // DWMWA_USE_IMMERSIVE_DARK_MODE
                    {
                        Hide();
                        return false;
                    }

                    lightSurface = light;
                }

                if (type != material)
                {
                    if (!Set(Handle, 38, type) || Applied != type)
                    {
                        material = 0;
                        Hide();
                        return false;
                    }

                    material = type;
                }

                return PlaceBelow(Handle, front, x, y, w, h);
            }
            catch
            {
                Dispose();
                return false;
            }
        }

        public void Dispose()
        {
            usable = false;
            if (surface == null)
                return;
            Hide();
            surface.Dispose();
            surface = null;
            material = 0;
        }
    }
}
