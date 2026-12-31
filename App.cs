using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.Windows.Interop;
using System.Text;

[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]
[assembly: AssemblyProduct("Lilith Music Bar")]
[assembly: AssemblyTitle("Lilith Music Bar · 网易云歌词条")]
[assembly: AssemblyDescription("Windows 任务栏、悬浮岛与 PowerToys 顶栏的网易云音乐歌词条")]
namespace LilithMusic
{
#if QA
    using System.Windows.Controls;
#endif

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

        // Inspect the controls WPF actually rendered. A palette-only check would
        // miss stale colors on an existing lyric row or a cached button.
        static TextBlock FindLabel(DependencyObject root, string caption)
        {
            var text = root as TextBlock;
            if (text != null && text.Text == caption)
                return text;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                var label = FindLabel(child, caption);
                if (label != null) return label;
            }
            return null;
        }

        static Border SurroundingBorder(TextBlock label)
        {
            DependencyObject parent = label;
            while (parent != null && !(parent is Border))
                parent = VisualTreeHelper.GetParent(parent);
            if (parent == null) throw new Exception("Missing themed control");
            return (Border)parent;
        }

        static TextBlock CheckPanels(Bar bar, Fly lyrics, Fly menu, string name, bool light)
        {
            lyrics.ApplyTheme();
            menu.ApplyTheme();
            var panel = (Border)lyrics.Content;
            var options = (Border)menu.Content;
            Draw(panel, 456, 478, "panel-" + name + ".png");
            Draw(options, 456, 478, "options-" + name + ".png");
            if (bar.Selected == Skin.Clear)
            {
                var bottom = SurroundingBorder(FindLabel(options, "退出音乐条"));
                var parent = (FrameworkElement)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(bottom));
                if (bottom.TranslatePoint(new Point(0, bottom.ActualHeight), parent).Y > parent.ActualHeight ||
                    FindLabel(options, "面板透明度") == null || FindLabel(options, "背景模糊") == null)
                    throw new Exception("Clipped clear panel controls");
            }
            var palette = MusicTheme.For(bar.Active, light);
            if (panel.Background != palette.Surface || options.Background != palette.Surface ||
                panel.BorderBrush != palette.Edge || options.BorderBrush != palette.Edge)
                throw new Exception("Mismatched panel surfaces: " + name);
            var active = FindLabel(panel, bar.Sheet.Cues[2].Text);
            var other = FindLabel(panel, bar.Sheet.Cues[1].Text);
            if (active == null || active.Foreground != palette.Highlight ||
                SurroundingBorder(active).Background != palette.Selection ||
                other == null || other.Foreground != palette.Muted)
                throw new Exception("Lyric highlight: " + name);
            var play = FindLabel(panel, "暂停");
            var mode = FindLabel(options, bar.Position.Choice == Anchor.PowerToys ? "PowerToys 顶栏" : "悬浮岛");
            if (SurroundingBorder(play).Background != palette.Accent || play.Foreground != palette.OnAccent ||
                SurroundingBorder(mode).Background != palette.Accent || mode.Foreground != palette.OnAccent ||
                SurroundingBorder(FindLabel(options, "导入 LRC")).Background != palette.Button)
                throw new Exception("Themed actions: " + name);
            string saved = bar.Selected == Skin.Follow && bar.Position.Active != Anchor.PowerToys
                ? "单色透明" : Skins.Names[(int)bar.Selected];
            var card = SurroundingBorder(FindLabel(options, saved));
            if (card.BorderBrush != palette.Accent || card.Background != palette.Selection ||
                FindLabel(card, "✓").Visibility != Visibility.Visible)
                throw new Exception("Saved theme indicator: " + name);
            return active;
        }

        static void CheckAlpha(Brush brush, int min, int max)
        {
            var gradient = brush as GradientBrush;
            var solid = brush as SolidColorBrush;
            if (solid == null && (gradient == null || gradient.GradientStops.Count == 0))
                throw new Exception("Missing panel tint");
            var stops = gradient != null ? gradient.GradientStops
                : new GradientStopCollection { new GradientStop(solid.Color, 0) };
            foreach (var stop in stops)
            {
                double alpha = Math.Round(stop.Color.A * brush.Opacity);
                if (alpha < min || alpha > max) throw new Exception("Unexpected panel alpha");
            }
        }

        static void CheckClearPanel(Bar bar, Fly panel, StringBuilder checks)
        {
            var frame = (Border)panel.Content;
            var palette = MusicTheme.For(Skin.Clear, false);
            bar.SelectSkin(Skin.Clear, true);
            panel.ApplyTheme();
            var transparency = panel.TestTransparency;
            var blur = panel.TestBlur;
            if (!transparency.IsVisible || !blur.IsVisible || transparency.Value != 23 || blur.Value != 0)
                throw new Exception("Clear controls or default values");
            // This off-screen window is not Bar's live popup. Explicitly refresh
            // it after each edit, just as Bar would for its attached window.
            transparency.Value = 0;
            panel.ApplyTheme();
            CheckAlpha(frame.Background, 255, 255);
            transparency.Value = 100;
            panel.ApplyTheme();
            CheckAlpha(frame.Background, 0, 1);
            CheckAlpha(panel.TestWell, 0, 1);
            if (bar.ClearTransparency != 100 || panel.Opacity != 1 || frame.Opacity != 1 ||
                FindLabel(frame, "暂停").Foreground != palette.OnAccent)
                throw new Exception("Transparency must only affect panel tint");

            transparency.Value = 57;
            if (blur.IsEnabled) blur.Value = 64;
            else bar.SetClearPanel(57, 64); // A saved preference can outlive system effects.
            panel.ApplyTheme();
            CheckAlpha(frame.Background, 90, 130);
            if (panel.BlurActive != panel.BlurAvailable || (panel.BlurActive && !bar.EffectsEnabled))
                throw new Exception("Clear blur activation or fallback");
            bool available = panel.BlurAvailable;
            if (available)
            {
                if (panel.TestMix != 64) throw new Exception("Incorrect blur mix");
                blur.Value = 100;
                panel.ApplyTheme();
                if (panel.TestMix != 100) throw new Exception("Maximum blur mix");
                blur.Value = 64;
                panel.ApplyTheme();
                bar.TestEffects(false);
                panel.ApplyTheme();
                if (panel.BlurActive || blur.IsEnabled || !transparency.IsEnabled || bar.ClearBlur != 64)
                    throw new Exception("Disabled effects must preserve the blur preference");
                bar.TestEffects(true);
                panel.ApplyTheme();
                if (panel.TestMix != 64 || !blur.IsEnabled) throw new Exception("Blur recovery");
            }
            var restored = new Bar(true);
            if (restored.ClearTransparency != 57 || restored.ClearBlur != 64 ||
                restored.Selected != Skin.Clear || restored.Online != bar.Online ||
                restored.Position.Choice != bar.Position.Choice)
                throw new Exception("Clear settings round trip");
            bar.SelectSkin(Skin.Classic, true);
            panel.ApplyTheme();
            if (panel.BlurActive || transparency.IsVisible || blur.IsVisible ||
                frame.Background != MusicTheme.For(Skin.Classic, false).Surface)
                throw new Exception("Clear effects leaked into another theme");
            bar.SelectSkin(Skin.Clear, true);
            panel.ApplyTheme();
            if (transparency.Value != 57 || blur.Value != 64 || panel.BlurActive != available)
                throw new Exception("Clear values lost on theme switch");
            panel.ResetClear();
            panel.ApplyTheme();
            restored = new Bar(true);
            if (transparency.Value != 23 || blur.Value != 0 || panel.BlurActive || frame.Child.Effect != null ||
                frame.Background != palette.Surface || panel.TestWell != palette.Well ||
                restored.ClearTransparency != 23 || restored.ClearBlur != 0)
                throw new Exception("Clear reset did not restore the original panel");
            bar.SelectSkin(Skin.Classic, true);
            checks.AppendLine("PASS clear sliders, tint endpoints, theme isolation, restore, reset; native blur=" + available);
        }

        static void CheckOpenPanel(Bar bar, StringBuilder checks)
        {
            var panel = new Fly(bar, true)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -6300, Top = -4200, ShowActivated = false
            };
            panel.Show();
            var layer = panel.TestLayer;
            try
            {
                var frame = (Border)panel.Content;
                var hwnd = new WindowInteropHelper(panel).Handle;
                var materialHandle = IntPtr.Zero;
                int supported = 0;
                foreach (var skin in new[] { Skin.Acrylic, Skin.Mica, Skin.MicaAlt, Skin.Follow })
                {
                    bar.Position.Active = Anchor.PowerToys;
                    bar.Appearance.Material = Skin.Acrylic;
                    bar.Appearance.Light = skin == Skin.Follow;
                    bar.SelectSkin(skin, false);
                    panel.ApplyTheme();
                    var palette = MusicTheme.For(skin, bar.Appearance.Light);
                    if (frame.Background == palette.Glass)
                    {
                        if (materialHandle == IntPtr.Zero) materialHandle = layer.Handle;
                        int type = Skins.Native(skin == Skin.Follow ? bar.Appearance.Material : skin);
                        var front = Dock.Bounds(hwnd);
                        var back = Dock.Bounds(layer.Handle);
                        if (layer.Handle != materialHandle || layer.Applied != type ||
                            front.L != back.L || front.T != back.T || front.W != back.W || front.H != back.H)
                            throw new Exception("Native flyout placement or lifetime");
                        supported++;
                    }
                    else if (frame.Background != palette.Surface)
                        throw new Exception("Unexpected fallback surface");
                }
                CheckClearPanel(bar, panel, checks);
                panel.CheckFinder(delegate { Draw(frame, 456, 478, "finder.png"); });
                checks.AppendLine("PASS search, wrap, browsing, progress, resume, track change and retained rows");
                panel.CheckLongSheet(delegate { Draw(frame, 456, 478, "reading.png"); });
                checks.AppendLine("PASS 2000 mixed lyrics, bounded rows, arbitrary seeks, reading modes, search hidden translations");
                panel.CheckSeek(delegate { Draw(frame, 456, 478, "seeking.png"); });
                checks.AppendLine("PASS keyboard, automation, seek range, track changes, playback vs calibration, read-only fallback");
                bar.SelectSkin(Skin.Clear, false);
                panel.ApplyTheme();
                if (frame.Background != MusicTheme.For(Skin.Clear, false).Surface)
                    throw new Exception("Transparent flyout fallback");
                checks.AppendLine("PASS open flyout: native=" + supported + "/4, transparent fallback");
            }
            finally
            {
                panel.Close();
                bar.Position.Active = Anchor.Island;
                bar.Appearance.Light = false;
                bar.Appearance.Material = Skin.Clear;
            }
            if (layer.Handle != IntPtr.Zero || bar.Active != bar.Selected)
                throw new Exception("Preview cleanup");
            checks.AppendLine("PASS close rolls back unsaved preview and releases native layer");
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
            File.WriteAllText(prefs, "network=off\r\nnetwork=on\r\nlyricScale=900\r\n");
            var ambiguous = new Bar(true);
            if (ambiguous.Online || ambiguous.LyricScale != 100) throw new Exception("Ambiguous consent");
            ambiguous.Close();
            File.WriteAllText(prefs, "network=on\r\n" + new string('x', 8192));
            if (new Bar(true).Online) throw new Exception("Oversized settings must fail closed");
            File.WriteAllText(prefs, "clearTransparency=-12\r\nclearBlur=130\r\n");
            var invalid = new Bar(true);
            if (invalid.ClearTransparency != 0 || invalid.ClearBlur != 100)
                throw new Exception("Clear preferences out of bounds");
            File.WriteAllText(prefs, "clearTransparency=unknown\r\nclearBlur=\r\n");
            invalid = new Bar(true);
            if (invalid.ClearTransparency != 23 || invalid.ClearBlur != 0)
                throw new Exception("Invalid clear preferences should use defaults");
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
            Words.CheckInput();
            Player.CheckCover();
            checks.AppendLine("PASS bounded artwork, local-only metadata, unambiguous consent");
            Ribbon.CheckMotion();
            checks.AppendLine("PASS bounded lyric input and simultaneous translations");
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
            var f = new Fly(a, false);
            var settings = new Fly(a, true);
            TextBlock row = null;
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
                var current = CheckPanels(a, f, settings, skin.ToString(), false);
                if (row != null && current != row) throw new Exception("Theme rebuilt the active row");
                row = current;
                checks.AppendLine(skin + " saved, restored, clickable, themed lyrics and settings");
            }

            a.SelectSkin(Skin.Classic, true);
            string saved = File.ReadAllText(prefs);
            a.SelectSkin(Skin.Acrylic, false);
            if (a.Selected != Skin.Classic || a.Active != Skin.Acrylic || File.ReadAllText(prefs) != saved)
                throw new Exception("Preview changed saved theme");
            CheckPanels(a, f, settings, "preview", false);
            a.SelectSkin(a.Selected, false);
            if (a.Active != Skin.Classic || CheckPanels(a, f, settings, "restored", false) != row)
                throw new Exception("Leaving preview did not restore the active row");
            checks.AppendLine("PASS temporary preview, saved selection, rollback and row identity");
            Draw((FrameworkElement)f.Content, 456, 478, "panel.png");
            Draw((FrameworkElement)settings.Content, 456, 478, "options.png");

            a.Choose(Anchor.PowerToys);
            a.Position.Active = Anchor.PowerToys;
            a.SelectSkin(Skin.Follow, true);
            var dockOptions = new Fly(a, true);
            a.Appearance.Light = true;
            a.SelectSkin(Skin.Follow, false);
            Draw(d, 504, 36, "skin-light.png");
            CheckPanels(a, f, dockOptions, "light", true);
            a.Appearance.Light = false;
            a.SelectSkin(Skin.Follow, false);
            CheckPanels(a, f, dockOptions, "dark", false);
            checks.AppendLine("PASS switch between light and dark Dock without changing skin");
            a.Choose(Anchor.Island);
            a.Position.Active = Anchor.Island;
            a.SelectSkin(Skin.Classic, true);
            CheckOpenPanel(a, checks);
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
