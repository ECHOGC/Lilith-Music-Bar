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
            "保留原版的深色渐变、细描边与珊瑚红播放键。",
            "透出快捷栏原有的材质，文字跟随它的明暗。",
            "隐藏底色与边框，保留珊瑚红播放键和文字阴影。",
            "使用 Windows 桌面亚克力，让背后的颜色柔和透出。",
            "使用 Windows 云母，取色随桌面壁纸变化。",
            "使用对比度更明显的 Windows 云母变体。"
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
                    string value = Convert.ToString(panel["Backdrop"]);
                    Name = value == "Transparent" ? "透明" : value == "Acrylic" ? "亚克力" : value == "Mica" ? "云母" : value == "MicaAlt" ? "云母 Alt" : "自定义";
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

        static bool Set(IntPtr h, int prop, int status)
        {
            return DwmSetWindowAttribute(h, prop, ref status, 4) == 0;
        }

        public void Hide()
        {
            if (Handle != IntPtr.Zero && IsWindowVisible(Handle))
                ShowWindow(Handle, 0);
        }

        public bool Sync(IntPtr front, int x, int y, int w, int h, Skin selected, bool allowed)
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
                    Set(Handle, 20, 1); // dark material
                    Set(Handle, 33, 2); // system corner rounding
                    Set(Handle, 34, unchecked((int)0xfffffffe)); // omit default frame
                }

                if (type != material)
                {
                    if (!Set(Handle, 38, type) || Applied != type)
                    {
                        Hide();
                        return false;
                    }

                    material = type;
                }

                var r = Dock.Bounds(Handle);
                if (!IsWindowVisible(Handle) || r.L != x || r.T != y || r.W != w || r.H != h || GetWindow(front, 2) != Handle)
                {
                    if (!SetWindowPos(Handle, front, x, y, w, h, 0x0010 | 0x0040 | 0x0200))
                    {
                        Hide();
                        return false;
                    }
                }

                return true;
            }
            catch
            {
                usable = false;
                Dispose();
                return false;
            }
        }

        public void Dispose()
        {
            if (surface == null)
                return;
            Hide();
            surface.Dispose();
            surface = null;
            material = 0;
        }
    }
}
