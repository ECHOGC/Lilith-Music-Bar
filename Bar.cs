using System;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.IO;
using System.Globalization;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Threading;

namespace LilithMusic
{
    sealed class Bar : Window
    {
        public readonly Ribbon Strip = new Ribbon();
        public Snapshot Track = new Snapshot();
        public Sheet Sheet = new Sheet
        {
            Source = "等待网易云音乐"
        };
        public readonly PositionClock Clock = new PositionClock();
        public double Length
        {
            get
            {
                return Track.HasTime ? Track.Duration : Sheet.Length;
            }
        }

        public double Elapsed
        {
            get { return Track.HasTime ? Math.Min(Track.Duration, Clock.Playback) : Clock.Seconds; }
        }

        public string Notice = "";
        public bool HasNotice
        {
            get
            {
                return Player.Now < noticeEnd;
            }
        }

        public bool Online { get; private set; }
        public const int DefaultTransparency = 23, DefaultBlur = 0;
        public int ClearTransparency { get; private set; }
        public int ClearBlur { get; private set; }
        public int LyricScale { get; private set; }
        public bool FirstLineOnly { get; private set; }
        public bool StillLyrics { get; private set; }
        double clearSaveAt;

        CancellationTokenSource lookup;
        readonly Player player = new Player();
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        readonly string prefs = Path.Combine(Program.Root, "preferences.ini");
        bool reading, sending, quitting;
        readonly GlassLayer glass = new GlassLayer();
        readonly VisibilityGate gate = new VisibilityGate();
        public readonly DockAppearance Appearance = new DockAppearance();
        public Skin Selected = Skin.Classic;
        public Skin Active = Skin.Classic;
        public bool HasGlass;
        public bool EffectsEnabled { get; private set; }
#if QA
        internal void TestEffects(bool enabled) { EffectsEnabled = enabled; }
#endif
        public bool FollowLight { get { return Position.Active == Anchor.PowerToys && Appearance.Light; } }
        double nextAppearance;
        readonly bool testing;

        public void SelectSkin(Skin choice, bool save)
        {
            Active = choice;
            if (save)
            {
                Selected = choice;
                Save();
            }

            UpdateMaterial();
        }

        void UpdateMaterial()
        {
            if (Player.Now >= nextAppearance)
            {
                nextAppearance = Player.Now + 2.2;
                if (!testing)
                {
                    if (Position.Active == Anchor.PowerToys) Appearance.Check();
                    EffectsEnabled = Skins.EffectsEnabled();
                }
            }

            HasGlass = !testing && IsVisible && glass.Sync(new WindowInteropHelper(this).Handle, x, y, w, h, Active, EffectsEnabled);
            Strip.Material(Active, HasGlass, FollowLight);
            if (fly != null) fly.ApplyTheme();
        }

        int errors, request, intro;
        double noticeEnd, nextDock, nextPoll, nextLabel;
        Fly fly;
        public readonly Placement Position = new Placement();
        double scale = 1;
        int x, y, w, h;

        public Bar(bool test = false)
        {
            testing = test;
            ClearTransparency = DefaultTransparency;
            ClearBlur = DefaultBlur;
            LyricScale = 100;
            Title = "Lilith Music Bar";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = true;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Width = 490;
            Height = 34;
            Left = -4200;
            Top = -4200;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Content = Strip;
            try
            {
                int consent = 0;
                if (File.Exists(prefs) && Words.LocalDirectory(Program.Root) &&
                    (File.GetAttributes(prefs) & FileAttributes.ReparsePoint) == 0 && new FileInfo(prefs).Length <= 8192)
                    foreach (string line in File.ReadAllLines(prefs))
                    {
                        if (line.StartsWith("network=", StringComparison.Ordinal))
                            consent = consent == 0 && line == "network=on" ? 1 : -1;
                        if (line.StartsWith("background="))
                            Selected = Active = Skins.Parse(line.Substring(11));
                        if (line.StartsWith("clearTransparency=", StringComparison.Ordinal))
                            ClearTransparency = ReadPercent(line, DefaultTransparency);
                        if (line.StartsWith("clearBlur=", StringComparison.Ordinal))
                            ClearBlur = ReadPercent(line, DefaultBlur);
                        if (line.StartsWith("lyricScale=", StringComparison.Ordinal))
                        {
                            int value;
                            if (int.TryParse(line.Substring(11), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                                && value >= 90 && value <= 150 && value % 10 == 0) LyricScale = value;
                        }
                        if (line.StartsWith("firstLineOnly=", StringComparison.Ordinal))
                            FirstLineOnly = line == "firstLineOnly=on";
                        if (line.StartsWith("stillLyrics=", StringComparison.Ordinal))
                            StillLyrics = line == "stillLyrics=on";
                        Position.Read(line);
                    }
                Online = consent == 1;
            }
            catch
            {
            }

            Strip.ReduceMotion = StillLyrics;
            UpdateMaterial();
            Strip.Clicked = delegate (int b)
            {
                if (b == 0 || b == 4)
                    Popup(false);
                else
                    Execute(b - 2);
            };
            Strip.MouseRightButtonUp += delegate
            {
                Popup(true);
            };
            Strip.Adjust = Adjust;
            Strip.Dragged = delegate (double dx, double dy)
            {
                if (double.IsNaN(dx))
                {
                    if (Position.EndDrag(x, y)) Save();
                    return;
                }

                if (fly != null)
                    fly.Close();
                Position.Drag(dx, dy, x, y);
                Place();
            };
            SourceInitialized += delegate
            {
                Dock.NonActivating(this);
            };
            Closed += delegate
            {
                FlushClearPanel();
                glass.Dispose();
            };
            IsVisibleChanged += delegate
            {
                if (!IsVisible)
                    glass.Hide();
            };
            if (test)
            {
                EffectsEnabled = Skins.EffectsEnabled();
                return;
            }
            new WindowInteropHelper(this).EnsureHandle();
            timer.Tick += delegate
            {
                Tick();
            };
            timer.Interval = TimeSpan.FromMilliseconds(100);
            timer.Start();
            Tick();
        }

        static int ClampPercent(int value)
        {
            return Math.Max(0, Math.Min(100, value));
        }

        static int ReadPercent(string line, int fallback)
        {
            int value;
            return int.TryParse(line.Substring(line.IndexOf('=') + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? ClampPercent(value) : fallback;
        }

        public void SetClearPanel(int transparency, int blur)
        {
            transparency = ClampPercent(transparency);
            blur = ClampPercent(blur);
            if (ClearTransparency == transparency && ClearBlur == blur) return;
            ClearTransparency = transparency;
            ClearBlur = blur;
            clearSaveAt = Player.Now + .3;
            if (fly != null) fly.ApplyTheme();
            if (testing) Save();
        }

        public void SetReading(int scale, bool first, bool still)
        {
            LyricScale = Math.Max(90, Math.Min(150, scale));
            FirstLineOnly = first;
            StillLyrics = still;
            Strip.ReduceMotion = still;
            Strip.InvalidateVisual();
            nextLabel = 0;
            clearSaveAt = Player.Now + .3;
            if (testing) Save();
        }

        void FlushClearPanel()
        {
            if (clearSaveAt > 0) Save();
        }

        void Save()
        {
            clearSaveAt = 0;
            try
            {
                string content = "network=" + (Online ? "on" : "off") + "\r\nbackground=" + Selected
                    + "\r\nclearTransparency=" + ClearTransparency.ToString(CultureInfo.InvariantCulture)
                    + "\r\nclearBlur=" + ClearBlur.ToString(CultureInfo.InvariantCulture)
                    + "\r\nlyricScale=" + LyricScale.ToString(CultureInfo.InvariantCulture)
                    + "\r\nfirstLineOnly=" + (FirstLineOnly ? "on" : "off")
                    + "\r\nstillLyrics=" + (StillLyrics ? "on" : "off") + "\r\n" + Position.Settings();
                if (!Words.LocalDirectory(Program.Root)) throw new IOException();
                string temp = prefs + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var draft = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                try
                {
                    using (draft)
                    {
                        var bytes = System.Text.Encoding.UTF8.GetBytes(content);
                        draft.Write(bytes, 0, bytes.Length);
                        draft.Flush(true);
                    }
                    if (!File.Exists(prefs)) File.Move(temp, prefs);
                    else
                    {
                        if ((File.GetAttributes(prefs) & FileAttributes.ReparsePoint) != 0) throw new IOException();
                        File.Replace(temp, prefs, null);
                    }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            catch
            {
                Hint("无法保存偏好设置");
            }
        }

        public void SetOnline(bool enabled)
        {
            Online = enabled;
            Save();
            Reload(true);
            if (!enabled)
                Words.ClearRecent();
        }

        public void Center()
        {
            Position.Reset();
            Position.Locate(Player.Now);
            Save();
            Place();
        }

        public void Choose(Anchor value)
        {
            Position.Select(value);
            Save();
            if (testing) return;
            if (fly != null) fly.Close();
            nextAppearance = nextDock = 0;
            Tick();
        }

        void Place()
        {
            scale = Position.Scale;
            Position.Layout(out x, out y, out w, out h);
            if (w < 1 || h < 1) return;
            bool showing = !IsVisible;
            if (showing)
                Show();
            bool moved = Dock.Position(this, x, y, w, h);
            if (showing || Player.Now >= nextAppearance || (moved && Skins.Native(Active) != 0))
                UpdateMaterial();
            if (fly != null && fly.IsVisible && !fly.Busy)
                LocateFly();
        }

        Dock.R PanelBounds()
        {
            int fw = (int)Math.Round(fly.Width * scale), fh = (int)Math.Round(fly.Height * scale);
            return Position.Panel(x, y, w, h, fw, fh);
        }

        void LocateFly()
        {
            var panel = PanelBounds();
            Dock.Position(fly, panel.L, panel.T, panel.W, panel.H);
            fly.ApplyTheme();
        }

        public void Popup(bool settings)
        {
            if (!IsVisible)
                return;
            if (fly != null && fly.IsVisible)
            {
                if (fly.Busy)
                    return;
                if (fly.Config == settings)
                {
                    fly.Close();
                    return;
                }

                fly.Close();
            }

            var f = new Fly(this, settings);
            fly = f;
            f.Closed += delegate
            {
                FlushClearPanel();
                if (fly == f)
                    fly = null;
                if (Active != Selected)
                    SelectSkin(Selected, false);
            };
            f.WindowStartupLocation = WindowStartupLocation.Manual;
            var panel = PanelBounds();
            f.Left = panel.L / scale;
            f.Top = panel.T / scale;
            f.Show();
            LocateFly();
            f.Activate();
        }

        public void Hint(string text)
        {
            Notice = text;
            noticeEnd = Player.Now + 2.0;
            nextLabel = 0;
            Strip.InvalidateVisual();
        }

        public void Adjust(int d)
        {
            if (!Track.Active || Sheet.Cues.Count == 0)
            {
                Hint("请先加载歌词");
                return;
            }

            Clock.Align(Math.Max(0, Clock.Seconds + d * .5));
            nextLabel = 0;
            Hint("歌词时间  " + Design.Time(Clock.Seconds) + "  ·  " + (d > 0 ? "+0.5 s" : "−0.5 s"));
        }

        public void Align(double seconds)
        {
            Clock.Align(seconds);
            nextLabel = 0;
            Hint("歌词已对齐到 " + Design.Time(seconds));
            if (fly != null)
                fly.Tick();
        }

        public void ResetTiming()
        {
            if (!Track.HasTime) { Align(0); return; }
            Clock.Offset = 0;
            nextLabel = 0;
            Hint("已恢复播放器同步");
            if (fly != null) fly.Tick();
        }

        public async void Seek(Snapshot track, double seconds)
        {
            if (sending || testing || quitting || !track.CanCommit(Track, seconds)) return;
            sending = true;
            try
            {
                var ok = await Task.Run(async delegate { return await player.Seek(track, seconds); });
                if (!quitting && Track.Key == track.Key)
                    Hint(ok ? "已请求跳转到 " + Design.Time(seconds) : "播放器未接受跳转");
            }
            catch { if (!quitting) Hint("播放器未响应，请重试"); }
            finally { sending = false; nextPoll = 0; }
        }

        public async void Execute(int action)
        {
            if (sending)
                return;
            if (!Track.Active)
            {
                if (action == 0)
                {
                    var music = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NetEase", "CloudMusic", "cloudmusic.exe");
                    try
                    {
                        if (!File.Exists(music))
                            throw new FileNotFoundException();
                        Process.Start(new ProcessStartInfo { FileName = music, WorkingDirectory = Path.GetDirectoryName(music), UseShellExecute = false });
                    }
                    catch
                    {
                        Hint("请先打开网易云音乐");
                    }
                }
                else
                    Hint("请先打开网易云音乐");
                return;
            }

            sending = true;
            try
            {
                var ok = await Task.Run(async delegate
                {
                    return await player.Control(action);
                });
                if (!ok)
                    Hint("当前曲目暂不支持这个操作");
                else if (action != 0)
                {
                    Clock.Align(0);
                    intro = 0;
                }

                await Task.Delay(140);
                nextPoll = 0;
            }
            catch
            {
                Hint("播放器未响应，请重试");
            }
            finally
            {
                sending = false;
            }
        }

        public async void Reload(bool force)
        {
            if (lookup != null)
                lookup.Cancel();
            int ticket = ++request;
            var s = Track;
            bool net = Online;
            Sheet = new Sheet
            {
                Source = s.Active ? "正在匹配歌词…" : "等待网易云音乐"
            };
            if (fly != null)
                fly.Refresh();
            if (!s.Active)
                return;
            Sheet sheet;
            var current = lookup = new CancellationTokenSource();
            try
            {
                sheet = await Task.Run(delegate
                {
                    return Words.Load(s, net, force, current.Token);
                });
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                sheet = new Sheet
                {
                    Source = "未找到可用歌词"
                };
            }
            finally
            {
                if (lookup == current)
                    lookup = null;
                current.Dispose();
            }

            if (ticket != request || quitting)
                return;
            Sheet = sheet;
            nextLabel = 0;
            if (fly != null)
                fly.Refresh();
        }

        async void Read()
        {
            reading = true;
            try
            {
                Snapshot s = await Task.Run(async delegate
                {
                    return await player.Read();
                });
                if (quitting)
                    return;
                errors = 0;
                bool change = s.Key != Track.Key, redraw = change || s.Playing != Track.Playing || s.Cover != Track.Cover || s.Prev != Track.Prev || s.Next != Track.Next;
                Track = s;
                Strip.Track = s;
                Clock.Update(s, change);
                if (change)
                {
                    Strip.Lyric = "";
                    intro = 0;
                    noticeEnd = 0;
                    Strip.ChangeTime = Player.Now;
                    Reload(false);
                }

                if (redraw)
                {
                    Strip.InvalidateVisual();
                    if (fly != null)
                        fly.Refresh();
                }

                nextPoll = Player.Now + (s.Playing ? .78 : s.Active ? 1.18 : 2.4);
            }
            catch
            {
                errors++;
                nextPoll = Player.Now + Math.Min(10, errors * 2);
                if (errors == 3)
                {
                    Track = Strip.Track = new Snapshot();
                    Clock.Update(Track, true);
                    Reload(false);
                    Strip.InvalidateVisual();
                }
            }
            finally
            {
                reading = false;
            }
        }

        void Tick()
        {
            if (quitting)
                return;
            double now = Player.Now;
            if (clearSaveAt > 0 && now >= clearSaveAt) Save();
            if (now >= nextDock)
            {
                Anchor previous = Position.Active;
                DockState state = Position.Locate(now);
                if (previous != Position.Active) nextAppearance = 0;
                bool show = gate.Update(state, now);
                if (show && state == DockState.Ready)
                {
                    Place();
                }
                else if (!show && IsVisible && (fly == null || !fly.Busy))
                {
                    if (fly != null)
                        fly.Close();
                    Hide();
                }

                nextDock = now + (gate.Pending ? .10 : IsVisible ? .45 : 1.2);
            }

            timer.Interval = TimeSpan.FromMilliseconds(!IsVisible ? (gate.Pending ? 120 : 600) : Strip.NeedMotion ? 62 : 165);
            if (IsVisible && !reading && now >= nextPoll)
                Read();
            if (!IsVisible)
                return;
            double sec = Clock.Seconds;
            if (!Track.HasTime && Length > 0 && sec > Length + 1 && Track.Playing)
            {
                Clock.Align(0);
                intro = 0;
                sec = 0;
            }

            Strip.Length = Length;
            Strip.Second = Elapsed;
            if (now >= nextLabel)
            {
                nextLabel = now + .12;
                int n = Sheet.Index(sec);
                string lyric = (n >= 0 && (Track.Playing || sec > .3 || intro > 0)) ? Sheet.Cues[n].Text : "";
                int split = lyric.IndexOf('\n');
                if (FirstLineOnly && split >= 0) lyric = lyric.Substring(0, split);
                if (Track.Playing)
                    intro = 1;
                string msg = HasNotice ? Notice : "";
                if (Strip.Lyric != lyric || Strip.Notice != msg)
                {
                    Strip.Lyric = lyric;
                    Strip.Notice = msg;
                    Strip.ChangeTime = now;
                    Strip.InvalidateVisual();
                }

                if (fly != null && fly.IsVisible)
                    fly.Tick();
            }

            if (Strip.NeedMotion)
                Strip.InvalidateVisual();
        }

        public void Quit()
        {
            quitting = true;
            if (lookup != null)
                lookup.Cancel();
            timer.Stop();
            FlushClearPanel();
            if (fly != null)
                fly.Close();
            glass.Dispose();
            Application.Current.Shutdown();
        }
    }
}
