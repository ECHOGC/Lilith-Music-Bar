using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.Windows.Interop;
using System.Text;

[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: AssemblyProduct("Lilith Music Bar")]
[assembly: AssemblyTitle("Lilith Music Bar · 网易云歌词条")]
[assembly: AssemblyDescription("Windows 任务栏、悬浮岛与 PowerToys 顶栏的网易云音乐歌词条")]
namespace LilithMusic
{
    static class Program
    {
        internal static readonly string Root = DataFolder();

        static string DataFolder()
        {
#if QA
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestData");
#else
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LilithMusicBar");
#endif
        }

        static void Error(Exception e)
        {
            // Exception messages, file paths and stack traces can include personal data.
            try
            {
                File.WriteAllText(Path.Combine(Root, "last-error.txt"), e.GetType().Name + " " + e.HResult);
            }
            catch
            {
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Directory.CreateDirectory(Words.Folder);
                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };
#if QA
                Preview();
                return 0;
#else
                return RunSingleInstance(app);
#endif
            }
            catch (Exception e)
            {
                Error(e);
                return 1;
            }
        }

        static int RunSingleInstance(Application app)
        {
            bool unique;
            using (var guard = new Mutex(true, @"Local\LilithMusicBar.Instance", out unique))
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LilithMusicBar.TogglePanel"))
            {
                if (!unique)
                {
                    signal.Set();
                    return 0;
                }

                var window = new Bar();
                app.MainWindow = window;
                var watch = ThreadPool.RegisterWaitForSingleObject(signal, delegate (object o, bool t)
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (window.IsVisible)
                            window.Popup(false);
                    }));
                }, null, Timeout.Infinite, false);
                try
                {
                    return app.Run();
                }
                finally
                {
                    watch.Unregister(null);
                    guard.ReleaseMutex();
                }
            }
        }

#if QA

        static void Draw(FrameworkElement panel, int width, int height, string file)
        {
            panel.Measure(new Size(width, height));
            panel.Arrange(new Rect(0, 0, width, height));
            panel.UpdateLayout();
            var r = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
            r.Render(panel);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(r));
            using (var f = File.Create(Path.Combine(Root, file)))
                encoder.Save(f);
        }

        static void Preview()
        {
            Brand.Icon(Path.Combine(Root, "app.ico"));
            var prefs = Path.Combine(Root, "preferences.ini");
            File.WriteAllText(prefs, String.Empty);
            var a = new Bar(true);
            var d = a.Strip;
            if (a.Online)
                throw new Exception("Fresh install should be local only");
            File.WriteAllText(prefs, "network=on\r\n");
            if (!new Bar(true).Online)
                throw new Exception("Matching opt-in was not restored");
            File.WriteAllText(prefs, "network=unknown\r\n");
            if (new Bar(true).Online)
                throw new Exception("Unknown settings must fail closed");
            a.Track = d.Track = new Snapshot
            {
                Title = "夜航信号",
                Artist = "Lilith Music Bar",
                Cover = Brand.Record(128),
                Playing = true,
                Next = true,
                Prev = true,
                Toggle = true
            };
            a.Sheet = Words.Parse("[00:00.00]序曲\n[00:05.25]在蓝色的街角等一盏灯\n[00:15.60]让月光停靠在窗边\n[00:21.20]点亮今晚的城市\n[00:26.00]把第一个愿望交给晨风\n[00:30.00]日出以后再见\n[00:36.30]向着清晨出发", "本地 LRC");
            a.Clock.Base = 17.5;
            a.Sheet.Length = 83;
            d.Second = 17.5;
            d.Length = 83;
            d.Lyric = a.Sheet.Cues[2].Text;
            d.ChangeTime = -1;
            Draw(d, 504, 36, "strip.png");
            var checks = new StringBuilder("PASS fresh, opt-in, unknown network setting\r\n");
            Placement.Check();
            Taskbar.Check();
            Dock.R shell, slot;
            bool inside;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (!Taskbar.TryLocate(out shell, out slot, out inside))
                {
                    checks.AppendLine("SKIP taskbar currently unavailable");
                    break;
                }
                if (slot.W <= 0 || slot.H <= 0 || (inside && (slot.L < shell.L || slot.Rt > shell.Rt
                    || slot.T < shell.T || slot.B > shell.B))) throw new Exception("Live taskbar bounds");
                if (inside || attempt == 3)
                {
                    checks.AppendLine(inside ? "PASS live taskbar gap" : "PASS live taskbar adjacent fallback");
                    break;
                }
                Thread.Sleep(520);
            }
            foreach (Anchor anchor in Enum.GetValues(typeof(Anchor)))
            {
                a.Choose(anchor);
                if (new Bar(true).Position.Choice != anchor) throw new Exception("Mode restore");
            }
            a.Choose(Anchor.Island);
            checks.AppendLine("PASS modes, free drag, DPI, secondary monitor, taskbar, panel bounds");
            foreach (Skin skin in Enum.GetValues(typeof(Skin)))
            {
                d.Material(skin, false, false);
                Draw(d, 504, 36, "skin-" + skin + ".png");
                if (VisualTreeHelper.HitTest(d, new Point(350, 18)) == null || VisualTreeHelper.HitTest(d, new Point(431, 18)) == null)
                    throw new Exception("Hit test");
                a.SelectSkin(skin, true);
                var fresh = new Bar(true);
                if (fresh.Selected != skin || fresh.Active != skin || fresh.Online != a.Online)
                    throw new Exception("Save");
                checks.AppendLine(skin + " saved, restored, clickable");
            }

            a.SelectSkin(Skin.Classic, true);
            d.Material(Skin.Follow, false, true);
            Draw(d, 504, 36, "skin-light.png");
            d.Material(Skin.Classic, false, false);
            var f = new Fly(a, false);
            Draw((FrameworkElement)f.Content, 456, 478, "panel.png");
            var settings = new Fly(a, true);
            Draw((FrameworkElement)settings.Content, 456, 478, "options.png");
            d.Track.Playing = false;
            d.Lyric = "";
            Draw(d, 424, 36, "paused.png");
            Dock.R b;
            double scale;
            var dock = Dock.Locate(out b, out scale);
            Dock.CheckVisibility(checks);
            var cover = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Background = Brushes.Transparent,
                ShowActivated = false,
                ShowInTaskbar = false,
                Topmost = true,
                AllowsTransparency = true,
                Left = -6300,
                Top = -4200,
                Width = 480,
                Height = 34
            };
            var h = new WindowInteropHelper(cover).EnsureHandle();
            Dock.NonActivating(cover);
            using (var glass = new GlassLayer())
            {
                foreach (Skin choice in new[]
                {
                    Skin.Acrylic,
                    Skin.Mica,
                    Skin.MicaAlt
                }

                )
                {
                    bool ok = glass.Sync(h, -6300, -4200, 602, 43, choice, true);
                    var bounds = Dock.Bounds(glass.Handle);
                    checks.AppendLine(choice + " DWM=" + glass.Applied + " size=" + bounds.W + "x" + bounds.H + " ok=" + ok);
                }

                checks.AppendLine("disable fallback=" + (!glass.Sync(h, -6300, -4200, 602, 43, Skin.Acrylic, false)));
                glass.Hide();
            }

            cover.Close();
            var timed = Words.Parse("[offset:10]\n[00:00.50][00:02.02]A\n[01:02.120]B", "test");
            bool passed = timed.Index(.48) == -1 && timed.Index(.5) == 0 && timed.Index(2.02) == 1 && timed.Index(62.12) == 2;
            checks.AppendLine("dock=" + dock + " height=" + b.H + " dpiScale=" + scale + " actual=" + a.Appearance.Name + " LRC=" + passed);
            if (!passed)
                throw new InvalidDataException("LRC timing");
            File.WriteAllText(Path.Combine(Root, "result.txt"), checks.ToString());
        }
#endif
    }
}
