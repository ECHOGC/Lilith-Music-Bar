using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LilithMusic
{
    sealed partial class Fly
    {
        Sheet shownSheet;
        StackPanel group;
        Border finder, follow;
        readonly DockPanel queryBox = new DockPanel { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBox query = new TextBox();
        readonly TextBlock result = Text("", 11, Tone.Muted, false);
        readonly List<int> matches = new List<int>();
        readonly ScaleTransform progress = new ScaleTransform(0, 1);
        readonly Border rail = new Border();
        int match = -1, scrollTicket;
        double scrollStart, scrollFrom, scrollTo;
        bool scrolling;
        bool Searching { get { return queryBox.Visibility == Visibility.Visible; } }
        bool Motion { get { return !host.StillLyrics && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; } }

        static DoubleAnimation SlideIn()
        {
            return new DoubleAnimation(3, 0, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
        }

        void AddProgress(DockPanel main)
        {
            var fill = new Border { CornerRadius = new CornerRadius(1.5), RenderTransform = progress };
            fill.SetResourceReference(Border.BackgroundProperty, Tone.Accent);
            rail.Child = fill;
            rail.Height = 2;
            rail.Margin = new Thickness(2, 5, 2, 4);
            rail.CornerRadius = new CornerRadius(1.5);
            rail.IsHitTestVisible = false;
            rail.SetResourceReference(Border.BackgroundProperty, Tone.Button);
            var track = new Grid { Height = 16 };
            track.Children.Add(rail);
            AddSeek(track);
            Side(main, track, System.Windows.Controls.Dock.Top);
        }

        void UpdateProgress()
        {
            SyncSeek();
            rail.Visibility = Config || host.Length <= 0 || seek.Visibility == Visibility.Visible
                ? Visibility.Hidden : Visibility.Visible;
            if (rail.Visibility == Visibility.Visible)
                progress.ScaleX = Math.Max(0, Math.Min(1, host.Elapsed / host.Length));
        }

        void AddFollow(DockPanel info)
        {
            follow = Button("回到当前句", "恢复自动跟随 · Esc", delegate { EndSearch(true); }, true);
            follow.Visibility = Visibility.Collapsed;
            follow.Padding = new Thickness(8, 1, 8, 1);
            follow.Margin = new Thickness(4, 0, 10, 0);
            follow.MinHeight = 20;
            Side(info, follow, System.Windows.Controls.Dock.Right);
        }

        void AddFinder(DockPanel header)
        {
            finder = Button("查找", "在本曲歌词中查找 · Ctrl+F", delegate
            {
                if (Searching) EndSearch(true);
                else BeginSearch();
            });
            finder.VerticalAlignment = VerticalAlignment.Center;
            Side(header, finder, System.Windows.Controls.Dock.Right);
            var next = Button("↓", "下一处 · Enter", delegate { MoveMatch(1); });
            var prev = Button("↑", "上一处 · Shift+Enter", delegate { MoveMatch(-1); });
            next.Padding = prev.Padding = new Thickness(6, 3, 6, 3);
            Side(queryBox, next, System.Windows.Controls.Dock.Right);
            Side(queryBox, prev, System.Windows.Controls.Dock.Right);
            result.Margin = new Thickness(4, 0, 4, 0);
            Side(queryBox, result, System.Windows.Controls.Dock.Right);
            query.SetResourceReference(Control.ForegroundProperty, Tone.Text);
            query.SetResourceReference(TextBox.CaretBrushProperty, Tone.Accent);
            query.FontFamily = Design.Font;
            query.FontSize = 13;
            query.MaxLength = 120;
            query.Background = Brushes.Transparent;
            query.BorderThickness = new Thickness(0);
            query.VerticalContentAlignment = VerticalAlignment.Center;
            query.ToolTip = "输入歌词片段，按 Enter 查找下一处";
            AutomationProperties.SetName(query, "查找本曲歌词");
            var field = new Border { Child = query, Height = 30, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 0, 6, 0) };
            field.SetResourceReference(Border.BackgroundProperty, Tone.Button);
            queryBox.Children.Add(field);
            query.TextChanged += delegate { if (Searching) FindMatches(); };
        }

        void BeginSearch()
        {
            if (Config || rows.Count == 0) return;
            if (Searching) { query.Focus(); query.SelectAll(); return; }
            StopScroll();
            group.Visibility = Visibility.Collapsed;
            queryBox.Visibility = Visibility.Visible;
            ShowReading(false);
            if (host.FirstLineOnly) Reflow();
            ((TextBlock)finder.Child).Text = "完成";
            follow.Visibility = Visibility.Visible;
            query.Focus();
            query.SelectAll();
            FindMatches();
        }

        void EndSearch(bool resume)
        {
            if (Searching)
            {
                Unmark();
                matches.Clear();
                match = -1;
                queryBox.Visibility = Visibility.Collapsed;
                group.Visibility = Visibility.Visible;
                ShowReading(false);
                if (host.FirstLineOnly && shownSheet == host.Sheet) Reflow();
                ((TextBlock)finder.Child).Text = "查找";
                query.Clear();
                if (IsVisible) Focus();
            }
            if (resume) FollowCurrent();
        }

        void Unmark()
        {
            var row = match < 0 ? null : At(matches[match]);
            if (row != null) row.ClearValue(Border.BorderBrushProperty);
        }

        void FindMatches()
        {
            StopScroll();
            Unmark();
            matches.Clear();
            match = -1;
            string term = query.Text.Trim();
            if (term.Length == 0) { result.Text = "输入歌词"; return; }
            for (int i = 0; i < rows.Count; ++i)
                if (shownSheet.Cues[i].Text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    matches.Add(i);
            if (matches.Count == 0) { result.Text = "无匹配"; return; }
            MoveMatch(1);
        }

        void MoveMatch(int step)
        {
            if (matches.Count == 0) return;
            Unmark();
            match = (match + step + matches.Count) % matches.Count;
            result.Text = (match + 1) + "/" + matches.Count;
            CenterRow(matches[match]);
            var row = At(matches[match]);
            if (row != null) row.SetResourceReference(Border.BorderBrushProperty, Tone.Accent);
        }

        void LyricKeys(object sender, KeyEventArgs e)
        {
            if (seekTrack != null && (e.Key == Key.Escape || e.Key == Key.Enter))
            {
                bool submit = e.Key == Key.Enter && !dragSeek;
                if (submit) FinishSeek();
                else CancelSeek();
                e.Handled = true;
                return;
            }
            if (seek.IsKeyboardFocusWithin && e.Key != Key.Escape &&
                !(e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)) return;
            if (e.Key == Key.Escape)
            {
                if (Searching || (!Config && (lines.IsKeyboardFocusWithin || pauseScroll > 0)))
                {
                    if (lines.IsKeyboardFocusWithin) Focus();
                    EndSearch(true);
                }
                else if (reading.Visibility == Visibility.Visible) ShowReading(false);
                else Close();
            }
            else if (!Config && e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) BeginSearch();
            else if (Searching)
            {
                if (!query.IsKeyboardFocusWithin || e.Key != Key.Enter) return;
                MoveMatch((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            }
            else if (clearControls.IsKeyboardFocusWithin) return;
            else if (e.OriginalSource is ActionSurface && (e.Key == Key.Enter || e.Key == Key.Space)) return;
            else if (lines.IsKeyboardFocusWithin && (e.Key == Key.Up || e.Key == Key.Down))
            {
                int i = rows.IndexOf(Keyboard.FocusedElement as Border);
                if (i < 0) return;
                int next = Math.Max(0, Math.Min(rows.Count - 1, i + (e.Key == Key.Down ? 1 : -1)));
                StopScroll();
                pauseScroll = Player.Now + 8;
                follow.Visibility = Visibility.Visible;
                Realize(next, true);
                At(next).Focus();
                At(next).BringIntoView();
            }
            else if (!Config && rows.Count > 0 && Keyboard.Modifiers == ModifierKeys.Control &&
                (e.Key == Key.OemPlus || e.Key == Key.Add || e.Key == Key.OemMinus || e.Key == Key.Subtract || e.Key == Key.D0))
            {
                int value = e.Key == Key.D0 ? 100 : host.LyricScale + (e.Key == Key.OemPlus || e.Key == Key.Add ? 10 : -10);
                ChangeReading(value, host.FirstLineOnly, host.StillLyrics);
                ShowReading(true);
            }
            else if (!Config && (e.Key == Key.Home || e.Key == Key.End) && rows.Count > 0)
            {
                pauseScroll = Player.Now + 8;
                follow.Visibility = Visibility.Visible;
                CenterRow(e.Key == Key.Home ? 0 : rows.Count - 1);
            }
            else if (e.Key == Key.Space) { if (!e.IsRepeat) host.Execute(0); }
            else if (!Config && (e.Key == Key.PageDown || e.Key == Key.PageUp))
                Browse(scroll.ViewportHeight * (e.Key == Key.PageDown ? .8 : -.8));
            else return;
            e.Handled = true;
        }

        void Browse(double delta)
        {
            StopScroll();
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + delta);
            if (rows.Count == 0 || scroll.ScrollableHeight <= 0) return;
            pauseScroll = Player.Now + 8;
            follow.Visibility = Visibility.Visible;
        }

        void FollowCurrent()
        {
            pauseScroll = 0;
            follow.Visibility = Visibility.Collapsed;
            CenterRow(active);
        }

        // One short, cancelable ease per change. Never keep a rendering handler
        // attached while the panel is closed or while browsing manually.
        void StopScroll()
        {
            ++scrollTicket;
            if (scrolling) CompositionTarget.Rendering -= OnScrollFrame;
            scrolling = false;
        }

        void CenterRow(int index)
        {
            StopScroll();
            if (Config || rows.Count == 0) return;
            if (!IsVisible) { Realize(index, false); return; }
            int ticket = scrollTicket;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                if (ticket != scrollTicket || closed || !IsVisible || Config) return;
                int anchor = RowIndex(scroll.VerticalOffset);
                double intra = scroll.VerticalOffset - tops[anchor];
                Realize(index, false);
                double y = index < 0 ? 0 : tops[index] - Math.Max(0, scroll.ViewportHeight - heights[index]) * .46;
                scrollFrom = tops[anchor] + intra;
                scrollTo = Math.Max(0, Math.Min(y, tops[rows.Count] - scroll.ViewportHeight));
                if (!Motion || anchor < first || anchor >= last || Math.Abs(scrollTo - scrollFrom) < 2 ||
                    Math.Abs(scrollTo - scrollFrom) > scroll.ViewportHeight * 1.35)
                {
                    scroll.ScrollToVerticalOffset(scrollTo);
                    return;
                }
                scrollStart = Player.Now;
                scrolling = true;
                CompositionTarget.Rendering += OnScrollFrame;
            }));
        }

        void OnScrollFrame(object sender, EventArgs args)
        {
            double t = Math.Min(1, (Player.Now - scrollStart) / .245);
            scroll.ScrollToVerticalOffset(scrollTo + (scrollFrom - scrollTo) * Math.Pow(1 - t, 3));
            if (t >= 1) StopScroll();
        }

#if QA
        internal void CheckFinder(Action snapshot)
        {
            Settings(false);
            UpdateLayout();
            var original = host.Sheet;
            var row = rows[0];
            double seconds = host.Clock.Seconds;
            BeginSearch();
            query.Text = "一";
            if (!Searching || matches.Count < 2 || match != 0) throw new Exception("Search matches");
            MoveMatch(-1);
            if (match != matches.Count - 1) throw new Exception("Previous wrap");
            MoveMatch(1);
            if (match != 0 || At(matches[0]).BorderBrush == null) throw new Exception("Search marker");
            snapshot();
            Refresh();
            if (rows[0] != row || query.Text != "一" || match != 0) throw new Exception("State refresh");
            query.Text = "no such line";
            if (match != -1 || result.Text != "无匹配") throw new Exception("Missing result");
            EndSearch(true);
            if (query.Text.Length != 0 || host.Clock.Seconds != seconds || Searching || progress.ScaleX <= 0)
                throw new Exception("Search changed timing");
            var sample = new System.Text.StringBuilder();
            for (int i = 0; i < 55; i++) sample.AppendFormat("[00:{0:00}.0]Line {0}\n", i);
            host.Sheet = Words.Parse(sample.ToString(), "QA");
            Refresh();
            UpdateLayout();
            var frame = new DispatcherFrame();
            var finish = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(680) };
            finish.Tick += delegate { finish.Stop(); frame.Continue = false; };
            finish.Start();
            Dispatcher.PushFrame(frame);
            if (scrolling || scroll.VerticalOffset <= 0 || Math.Abs(scroll.VerticalOffset - scrollTo) > 2)
                throw new Exception("Follow did not settle on the current row");
            Browse(80);
            if (pauseScroll <= Player.Now || !follow.IsVisible || scrolling) throw new Exception("Manual browse");
            pauseScroll = Player.Now - .01;
            Tick();
            if (pauseScroll != 0 || follow.IsVisible) throw new Exception("Resume follow");
            BeginSearch();
            query.Text = "liNE";
            if (matches.Count != 55) throw new Exception("Case-insensitive search");
            host.Sheet = original;
            Refresh();
            if (Searching || matches.Count > 0 || query.Text.Length > 0 || scrolling || rows.Count != original.Cues.Count)
                throw new Exception("Track change");
            Settings(true);
        }
#endif
    }
}
