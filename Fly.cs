using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using Microsoft.Win32;
using System.Diagnostics;

namespace LilithMusic
{
    sealed partial class Fly : Window
    {
        readonly Bar host;
        readonly StackPanel lines = new StackPanel();
        readonly ScrollViewer scroll = new ScrollViewer();
        readonly List<Border> rows = new List<Border>();
        readonly TextBlock TitleLabel, ArtistLabel, Message, Clock, Mode;
        readonly Border Cover, Toggle, Online;
        readonly Border Panel, frame;
        readonly GlassLayer glass = new GlassLayer();
        readonly Backdrop backdrop = new Backdrop();
        int appliedTransparency = -1;
        MusicTheme theme;
        bool native, closed;
#if QA
        internal GlassLayer TestLayer { get { return glass; } }
        internal bool BlurActive { get { return backdrop.Active; } }
#endif
        readonly StackPanel Options;
        int active = -2;
        double pauseScroll;
        public bool Busy, Config;

        static TextBlock Text(string t, double size, Tone ink, bool bold)
        {
            var text = new TextBlock
            {
                Text = t,
                FontSize = size,
                FontFamily = Design.Font,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, ink);
            return text;
        }

        public static Border Button(string title, string tip, Action action, bool accent = false)
        {
            var label = Text(title, 12.4, accent ? Tone.OnAccent : Tone.Text, true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var idle = accent ? Tone.Accent : Tone.Button;
            var over = accent ? Tone.AccentHover : Tone.Hover;
            var b = new Border
            {
                CornerRadius = new CornerRadius(9),
                Cursor = Cursors.Hand,
                Child = label,
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(2, 0, 2, 0),
                MinHeight = 29,
                ToolTip = tip
            };
            b.SetResourceReference(Border.BackgroundProperty, idle);
            b.MouseEnter += delegate
            {
                b.SetResourceReference(Border.BackgroundProperty, over);
            };
            b.MouseLeave += delegate
            {
                b.SetResourceReference(Border.BackgroundProperty, idle);
            };
            b.MouseLeftButtonUp += delegate (object o, MouseButtonEventArgs e)
            {
                e.Handled = true;
                action();
            };
            return b;
        }

        static void Side(DockPanel pane, UIElement child, System.Windows.Controls.Dock side)
        {
            DockPanel.SetDock(child, side);
            pane.Children.Add(child);
        }

        public Fly(Bar owner, bool menu)
        {
            host = owner;
            if (host.IsVisible)
                Owner = host;
            Title = "Lilith Music Bar · 歌词";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Width = 456;
            Height = 478;
            ShowActivated = true;
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            var main = new DockPanel
            {
                LastChildFill = true
            };
            frame = new Border
            {
                Padding = new Thickness(16, 14, 16, 13),
                BorderThickness = new Thickness(1),
                Child = main
            };
            Content = frame;
            var header = new DockPanel();
            Cover = new Border
            {
                CornerRadius = new CornerRadius(11),
                Width = 51,
                Height = 51,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Side(header, Cover, System.Windows.Controls.Dock.Left);
            var x = Button("×", "收起", Close);
            x.VerticalAlignment = VerticalAlignment.Center;
            var more = Button("···", "界面主题与歌词设置", delegate
            {
                Settings(!Config);
            });
            more.VerticalAlignment = VerticalAlignment.Center;
            Side(header, x, System.Windows.Controls.Dock.Right);
            Side(header, more, System.Windows.Controls.Dock.Right);
            AddFinder(header);
            group = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            TitleLabel = Text("", 16, Tone.Text, true);
            ArtistLabel = Text("", 12, Tone.Muted, false);
            ArtistLabel.Margin = new Thickness(0, 3, 0, 0);
            group.Children.Add(TitleLabel);
            group.Children.Add(ArtistLabel);
            var titles = new Grid();
            titles.Children.Add(group);
            titles.Children.Add(queryBox);
            header.Children.Add(titles);
            Side(main, header, System.Windows.Controls.Dock.Top);
            AddProgress(main);
            var foot = new StackPanel
            {
                Margin = new Thickness(0, 10, 0, 0)
            };
            var info = new DockPanel
            {
                Margin = new Thickness(3, 0, 3, 9)
            };
            Clock = Text("", 11.5, Tone.Muted, false);
            Side(info, Clock, System.Windows.Controls.Dock.Right);
            AddFollow(info);
            Message = Text("", 11.4, Tone.Muted, false);
            info.Children.Add(Message);
            foot.Children.Add(info);
            var strip = new DockPanel();
            var adjust = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            adjust.Children.Add(Button("−0.5s", "歌词回退半秒", delegate
            {
                host.Adjust(-1);
            }));
            adjust.Children.Add(Button("+0.5s", "歌词前进半秒", delegate
            {
                host.Adjust(1);
            }));
            adjust.Children.Add(Button("起点", "将歌词计时归零", delegate
            {
                host.Align(0);
            }));
            Side(strip, adjust, System.Windows.Controls.Dock.Right);
            var keys = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            keys.Children.Add(Button("上一首", "网易云音乐上一首", delegate
            {
                host.Execute(-1);
            }));
            Toggle = Button("播放", "播放或暂停", delegate
            {
                host.Execute(0);
            }, true);
            keys.Children.Add(Toggle);
            keys.Children.Add(Button("下一首", "网易云音乐下一首", delegate
            {
                host.Execute(1);
            }));
            strip.Children.Add(keys);
            foot.Children.Add(strip);
            Side(main, foot, System.Windows.Controls.Dock.Bottom);
            scroll.Content = lines;
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.PreviewMouseWheel += delegate (object o, MouseWheelEventArgs e)
            {
                Browse(-e.Delta * .68);
                e.Handled = true;
            };
            Panel = new Border
            {
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(8, 5, 8, 5),
                Child = scroll
            };
            var center = new Grid();
            center.Children.Add(Panel);
            Options = new StackPanel
            {
                Margin = new Thickness(0, 2, 0, 0)
            };
            AddAnchors();
            Mode = Text("界面主题", 13.2, Tone.Text, true);
            AddSkins();
            AddClearControls();
            Online = Button("", "找不到本地 LRC 时向网易云查询歌名、歌手和歌曲编号", ToggleMatching);
            AddOption(Online);
            var sources = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3
            };
            sources.Children.Add(Button("导入 LRC", "给当前歌曲指定本地歌词", Import));
            sources.Children.Add(Button("歌词文件夹", "打开本地 LRC 文件夹", delegate
            {
                Process.Start(new ProcessStartInfo { FileName = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), Arguments = "\"" + Words.Folder + "\"", UseShellExecute = false });
            }));
            sources.Children.Add(Button("重新匹配", "重新加载当前歌曲的歌词", delegate
            {
                host.Reload(true);
                Settings(false);
            }));
            AddOption(sources);
            hint = Text("拖动封面或文字可移动。任务栏空位不足时，音乐条会移到旁边。", 12, Tone.Muted, false);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(4, 5, 3, 5);
            Options.Children.Add(hint);
            var last = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3
            };
            last.Children.Add(Button("重置位置", "恢复当前模式的初始位置", delegate
            {
                host.Center();
                Close();
            }));
            last.Children.Add(Button("返回歌词", "显示歌词", delegate
            {
                Settings(false);
            }));
            last.Children.Add(Button("退出音乐条", "仅退出本次运行，不关闭网易云", delegate
            {
                host.Quit();
            }));
            AddOption(last);
            center.Children.Add(Options);
            main.Children.Add(center);
            Deactivated += delegate
            {
                if (!Busy && IsVisible)
                    Close();
            };
            PreviewKeyDown += LyricKeys;
            IsVisibleChanged += delegate
            {
                if (!IsVisible)
                {
                    StopScroll();
                    glass.Hide();
                    backdrop.Hide();
                }
            };
            Closed += delegate
            {
                closed = true;
                StopScroll();
                backdrop.Dispose();
                glass.Dispose();
                ResetPreview();
            };
            ApplyTheme();
            Settings(menu);
            Refresh();
        }

        readonly List<Border> cards = new List<Border>();
        readonly List<TextBlock> marks = new List<TextBlock>();
        readonly TextBlock description = Text("", 11.3, Tone.Muted, false);
        readonly TextBlock followLabel = Text("", 11, Tone.Muted, false);
        TextBlock followName;
        readonly System.Windows.Threading.DispatcherTimer dwell = new System.Windows.Threading.DispatcherTimer();
        int hovered = -1;

        Border Swatch(int i)
        {
            var sample = MusicTheme.For((Skin)i, false);
            var square = new Border
            {
                Width = 22,
                Height = 22,
                Background = sample.Surface,
                CornerRadius = new CornerRadius(6),
                BorderBrush = Design.Edge,
                BorderThickness = new Thickness(.7)
            };
            if ((Skin)i == Skin.Clear)
            {
                var tile = new DrawingGroup();
                tile.Children.Add(new GeometryDrawing(Design.Ink("#434B5F"), null, new RectangleGeometry(new Rect(0, 0, 10, 10))));
                tile.Children.Add(new GeometryDrawing(Design.Ink("#99A2BB"), null, Geometry.Parse("M0,0 H5 V5 H0 Z M5,5 H10 V10 H5 Z")));
                square.Background = new DrawingBrush(tile)
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 10, 10),
                    ViewportUnits = BrushMappingMode.Absolute
                };
            }
            else
                square.Child = new Border { Height = 4, Width = 14, CornerRadius = new CornerRadius(2), Background = sample.Accent };

            return square;
        }

        void AddAnchors()
        {
            var choices = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3, Margin = new Thickness(1, 0, 1, 8)
            };
            string[] names = { "悬浮岛", "Windows 任务栏", "PowerToys 顶栏" };
            string[] tips = { "自由拖动，不吸附屏幕边缘", "优先使用任务栏空位", "跟随顶部快捷栏，找不到时临时悬浮" };
            for (int i = 0; i < names.Length; i++)
            {
                var anchor = (Anchor)i;
                choices.Children.Add(Button(names[i], tips[i], delegate { host.Choose(anchor); },
                    host.Position.Choice == anchor));
            }
            Options.Children.Add(choices);
        }

        void AddSkins()
        {
            var section = new DockPanel
            {
                Margin = new Thickness(3, 0, 3, 3)
            };
            Side(section, followLabel, System.Windows.Controls.Dock.Right);
            section.Children.Add(Mode);
            Options.Children.Add(section);
            var pick = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3,
                Rows = 2
            };
            for (int i = 0; i < Skins.Names.Length; i++)
            {
                int index = i;
                var row = new DockPanel();
                var sw = Swatch(i);
                sw.Margin = new Thickness(0, 0, 7, 0);
                Side(row, sw, System.Windows.Controls.Dock.Left);
                var tick = Text("✓", 12.5, Tone.Accent, true);
                tick.FontFamily = new FontFamily("Segoe UI Symbol");
                Side(row, tick, System.Windows.Controls.Dock.Right);
                marks.Add(tick);
                var name = Text(Skins.Names[i], 12, Tone.Text, true);
                if (i == (int)Skin.Follow) followName = name;
                row.Children.Add(name);
                var b = new Border
                {
                    Child = row,
                    Margin = new Thickness(2.5, 2.5, 2.5, 2.5),
                    CornerRadius = new CornerRadius(9),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8, 4, 7, 4),
                    Cursor = Cursors.Hand,
                    Height = 37
                };
                b.MouseEnter += delegate
                {
                    hovered = index;
                    dwell.Stop();
                    dwell.Start();
                    UpdateSkins();
                };
                b.MouseLeave += delegate
                {
                    if (hovered == index)
                        ResetPreview();
                };
                b.MouseLeftButtonUp += delegate (object o, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    dwell.Stop();
                    host.SelectSkin((Skin)index, true);
                    UpdateSkins();
                };
                cards.Add(b);
                pick.Children.Add(b);
            }

            Options.Children.Add(pick);
            description.Margin = new Thickness(4, 1, 3, 4);
            Options.Children.Add(description);
            dwell.Interval = TimeSpan.FromMilliseconds(180);
            dwell.Tick += delegate
            {
                dwell.Stop();
                if (Config && IsVisible && hovered >= 0)
                    host.SelectSkin((Skin)hovered, false);
            };
        }

        void ResetPreview()
        {
            dwell.Stop();
            hovered = -1;
            if (host.Active != host.Selected)
                host.SelectSkin(host.Selected, false);
            if (!closed) UpdateSkins();
        }

        public void ApplyTheme()
        {
            if (closed) return;
            var next = MusicTheme.For(host.Active, host.FollowLight);
            Skin material = host.Active == Skin.Follow && host.Position.Active == Anchor.PowerToys
                ? host.Appearance.Material : host.Active;
            bool useGlass = false;
            if (IsVisible && host.EffectsEnabled && Skins.Native(material) != 0)
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                var r = Dock.Bounds(hwnd);
                useGlass = glass.Sync(hwnd, r.L, r.T, r.W, r.H, material, true, next.Light);
            }
            else if (native) glass.Hide();

            int tint = host.Active == Skin.Clear ? host.ClearTransparency : -1;
            if (IsVisible && tint >= 0 && BlurAvailable && host.ClearBlur > 0)
                backdrop.Sync(new WindowInteropHelper(this).Handle, host.ClearBlur, Width);
            else if (backdrop.Active) backdrop.Hide();

            bool changed = theme != next || native != useGlass;
            if (changed)
            {
                native = useGlass;
                theme = next;
                theme.Apply(frame.Resources);
                if (host.Track.Cover == null) Cover.Background = theme.Placeholder;
                frame.BorderBrush = theme.Edge;
                frame.CornerRadius = new CornerRadius(native ? 8 : 19);
            }
            if (changed || tint != appliedTransparency)
            {
                appliedTransparency = tint;
                frame.Background = tint >= 0 ? theme.ClearSurface(tint) : native ? theme.Glass : theme.Surface;
                Panel.Background = tint >= 0 ? theme.ClearWell(tint) : theme.Well;
                // Keep the controls legible even over a bright background.
                frame.Child.Effect = tint > 40 ? new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Black, ShadowDepth = 0, BlurRadius = 4,
                    Opacity = Math.Min(1, (tint - 40) / 30.0)
                } : null;
            }
            UpdateClearControls();
            UpdateSkins();
        }

        void UpdateSkins()
        {
            int current = (int)host.Selected;
            for (int i = 0; i < cards.Count; i++)
            {
                var on = i == current;
                var over = i == hovered;
                cards[i].BorderBrush = on ? theme.Accent : over ? theme.Muted : theme.CardEdge;
                cards[i].Background = on ? theme.Selection : over ? theme.Hover : theme.Card;
                marks[i].Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }

            followName.Text = host.Position.Active == Anchor.PowerToys ? Skins.Names[(int)Skin.Follow] : "单色透明";
            followLabel.Text = host.Position.Active == Anchor.PowerToys
                ? "Dock · " + host.Appearance.Name : host.Position.Status;
            int shown = hovered >= 0 ? hovered : current;
            description.Text = hovered < 0 ? "悬停预览音乐条和面板，点击保存主题。" : Skins.Notes[shown];
            if (shown == (int)Skin.Clear && host.Selected == Skin.Clear)
                description.Text = BlurAvailable ? "拖动即可预览并保存，仅调整展开面板的背景。"
                    : "背景模糊暂不可用，请检查 Windows 透明效果。";
            if (hovered == 1 && host.Position.Active != Anchor.PowerToys)
                description.Text = "音乐条隐藏底色，展开后使用单色面板。";
            if (Skins.Native(host.Active) != 0 && (!host.HasGlass || !native) && shown == (int)host.Active)
                description.Text = "系统材质暂不可用，当前使用同色系底纹。";
        }

        void AddOption(FrameworkElement item)
        {
            item.Margin = new Thickness(1, 3, 1, 4);
            Options.Children.Add(item);
        }

        void ToggleMatching()
        {
            if (!host.Online)
            {
                Busy = true;
                try
                {
                    var answer = MessageBox.Show(this, "没有本地歌词时，向 music.163.com 发送歌名和歌手，再用匹配到的歌曲编号查询歌词。你可以随时在这里关闭。是否开启？", "Lilith Music Bar · 在线匹配", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                    if (answer != MessageBoxResult.Yes)
                        return;
                }
                finally
                {
                    Busy = false;
                }
            }

            host.SetOnline(!host.Online);
            UpdateOnline();
        }

        void UpdateOnline()
        {
            ((TextBlock)Online.Child).Text = host.Online ? "歌词来源    本地优先  ·  网易云在线匹配已开启" : "歌词来源    仅本地 LRC  ·  点击开启网易云匹配";
        }

        void Settings(bool menu)
        {
            if (!menu)
                ResetPreview();
            if (menu) EndSearch(false);
            Config = menu;
            UpdateProgress();
            finder.Visibility = menu || rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (menu) StopScroll();
            follow.Visibility = Visibility.Collapsed;
            UpdateOnline();
            Options.Visibility = menu ? Visibility.Visible : Visibility.Collapsed;
            Panel.Visibility = menu ? Visibility.Collapsed : Visibility.Visible;
            if (!menu)
            {
                pauseScroll = 0;
                Tick();
                FollowCurrent();
            }
        }

        void Import()
        {
            if (!host.Track.Active)
            {
                host.Hint("请先在网易云中选择歌曲");
                return;
            }

            string key = host.Track.Key;
            Busy = true;
            try
            {
                var picker = new OpenFileDialog
                {
                    Title = "选择本地时间轴歌词",
                    Filter = "LRC 歌词文件|*.lrc",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (picker.ShowDialog(this) != true)
                    return;
                if (key != host.Track.Key)
                    throw new IOException();
                byte[] validated;
                var f = Words.ReadFile(picker.FileName, out validated);
                if (f.Cues.Count == 0)
                    throw new InvalidDataException();
                var path = Words.LocalName(host.Track);
                if (!string.Equals(picker.FileName, path, StringComparison.OrdinalIgnoreCase))
                {
                    bool replacing = File.Exists(path);
                    if (replacing)
                    {
                        if (MessageBox.Show(this, "替换这首歌已导入的本地歌词吗？原文件会保留备份。", "本地歌词", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                            return;
                    }
                    if (key != host.Track.Key) throw new IOException();
                    string draft = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        using (var writer = new FileStream(draft, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            writer.Write(validated, 0, validated.Length);
                        if (replacing) File.Replace(draft, path, path + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff") + ".bak");
                        else File.Move(draft, path);
                    }
                    finally { if (File.Exists(draft)) File.Delete(draft); }
                }

                host.Reload(true);
                Settings(false);
            }
            catch
            {
                host.Hint("请选用本地带时间戳的 LRC，大小不超过 1 MiB");
            }
            finally
            {
                Busy = false;
                Activate();
            }
        }

        public void Refresh()
        {
            var s = host.Track;
            TitleLabel.Text = s.Active ? s.Title : "网易云音乐";
            ArtistLabel.Text = s.Active ? s.Artist : "未连接播放器";
            Cover.Background = s.Cover != null ? (Brush)new ImageBrush(s.Cover)
            {
                Stretch = Stretch.UniformToFill
            }

            : theme.Placeholder;
            if (shownSheet == host.Sheet)
            {
                Tick();
                return;
            }
            EndSearch(false);
            StopScroll();
            shownSheet = host.Sheet;
            finder.Visibility = Config || shownSheet.Cues.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            follow.Visibility = Visibility.Collapsed;
            scroll.ScrollToTop();
            lines.Children.Clear();
            rows.Clear();
            active = -2;
            pauseScroll = 0;
            if (host.Sheet.Cues.Count == 0)
            {
                var text = Text(host.Sheet.Source, 14, Tone.Text, true);
                text.HorizontalAlignment = HorizontalAlignment.Center;
                text.Margin = new Thickness(0, 70, 0, 12);
                lines.Children.Add(text);
                var act = Button(s.Active ? "歌词来源与导入" : "打开网易云音乐", "", delegate
                {
                    if (host.Track.Active)
                        Settings(true);
                    else
                        host.Execute(0);
                });
                act.HorizontalAlignment = HorizontalAlignment.Center;
                lines.Children.Add(act);
            }

            foreach (Cue entry in host.Sheet.Cues)
            {
                var line = entry;
                var panel = new DockPanel();
                var marker = new Border
                {
                    Width = 3, Height = 17, CornerRadius = new CornerRadius(2),
                    Margin = new Thickness(0, 0, 9, 0), Opacity = 0
                };
                marker.SetResourceReference(Border.BackgroundProperty, Tone.Accent);
                Side(panel, marker, System.Windows.Controls.Dock.Left);
                var time = Text(Design.Time(line.Time), 10.5, Tone.Muted, false);
                time.Width = 43;
                Side(panel, time, System.Windows.Controls.Dock.Left);
                var label = Text(line.Text, 13.7, Tone.Muted, false);
                label.TextWrapping = TextWrapping.Wrap;
                panel.Children.Add(label);
                var block = new Border
                {
                    Child = panel,
                    MinHeight = 39,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(7, 7, 8, 7),
                    Cursor = Cursors.Hand,
                    CornerRadius = new CornerRadius(8),
                    Background = Brushes.Transparent,
                    Tag = label
                };
                block.MouseEnter += delegate
                {
                    if (block != At(active))
                        block.SetResourceReference(Border.BackgroundProperty, Tone.Hover);
                };
                block.MouseLeave += delegate
                {
                    if (block != At(active))
                        block.Background = Brushes.Transparent;
                };
                block.MouseLeftButtonUp += delegate
                {
                    EndSearch(false);
                    FollowCurrent();
                    host.Align(line.Time);
                };
                ToolTipService.SetInitialShowDelay(block, 1000);
                block.ToolTip = "将歌词计时对齐到这一句，不改变播放进度";
                rows.Add(block);
                lines.Children.Add(block);
            }

            Tick();
        }

        Border At(int i)
        {
            return i >= 0 && i < rows.Count ? rows[i] : null;
        }

        void StyleRow(Border row, bool selected)
        {
            if (row == null)
                return;
            if (selected || row.IsMouseOver)
                row.SetResourceReference(Border.BackgroundProperty, selected ? Tone.Selection : Tone.Hover);
            else
                row.Background = Brushes.Transparent;
            var label = (TextBlock)row.Tag;
            var children = ((DockPanel)row.Child).Children;
            children[0].Opacity = selected ? 1 : 0;
            ((TextBlock)children[1]).SetResourceReference(TextBlock.ForegroundProperty, selected ? Tone.Accent : Tone.Muted);
            label.SetResourceReference(TextBlock.ForegroundProperty, selected ? Tone.Highlight : Tone.Muted);
            label.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            if (selected && IsVisible && Motion)
            {
                var slide = new TranslateTransform();
                label.RenderTransform = slide;
                slide.BeginAnimation(TranslateTransform.YProperty, SlideIn());
            }
        }

        public void Tick()
        {
            string caption = !host.Track.Active ? "打开" : host.Track.Playing ? "暂停" : "播放";
            if (((TextBlock)Toggle.Child).Text != caption)
                ((TextBlock)Toggle.Child).Text = caption;
            Clock.Text = Design.Time(host.Clock.Seconds) + (host.Length > 0 ? "  /  " + Design.Time(host.Length) : "");
            UpdateProgress();
            Message.Text = host.HasNotice ? host.Notice : host.Sheet.Source + (host.Sheet.Cues.Count > 0 ? (host.Track.HasTime ? "  ·  播放器同步" : "  ·  点选当前句校准计时") : "");
            if (Config)
                return;
            int n = host.Sheet.Index(host.Clock.Seconds);
            bool changed = active != n;
            if (changed)
            {
                StyleRow(At(active), false);
                active = n;
                StyleRow(At(n), true);
            }
            if (Searching || Player.Now < pauseScroll) return;
            if (changed || pauseScroll > 0) FollowCurrent();
        }
    }
}
