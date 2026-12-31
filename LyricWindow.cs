using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace LilithMusic
{
    sealed partial class Fly
    {
        // Keep small numeric estimates for the whole sheet. Only a bounded
        // neighborhood of the current viewport owns WPF objects.
        const int Radius = 14;
        readonly Border above = new Border(), below = new Border();
        int first, last;
        double[] heights, tops;
        double measuredWidth;
        bool changingRows;

        bool Original { get { return host.FirstLineOnly && !Searching; } }

        void ResetRows(int pivot)
        {
            lines.Children.Clear();
            lines.Children.Add(above);
            lines.Children.Add(below);
            rows.Clear();
            first = last = 0;
            var source = shownSheet.Cues;
            heights = new double[source.Count];
            tops = new double[source.Count + 1];
            for (int i = 0; i < source.Count; i++)
            {
                int count = 1;
                if (!Original)
                    foreach (char c in source[i].Text) if (c == '\n') count++;
                heights[i] = Math.Max(39, 17 + count * .19 * host.LyricScale);
                tops[i + 1] = tops[i] + heights[i];
                rows.Add(null);
            }
            Realize(pivot, false);
        }

        int RowIndex(double y)
        {
            int lo = 0, hi = rows.Count;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if (tops[mid] <= y) lo = mid;
                else hi = mid;
            }
            return lo;
        }

        void CheckViewport(object sender, ScrollChangedEventArgs e)
        {
            if (e.OriginalSource != scroll || Config || closed || rows.Count == 0 || changingRows) return;
            Realize(RowIndex(scroll.VerticalOffset + scroll.ViewportHeight * .5), true);
        }

        void Realize(int pivot, bool keepPosition)
        {
            if (changingRows || rows.Count == 0) return;
            pivot = Math.Max(0, Math.Min(pivot, rows.Count - 1));
            if (pivot >= first && pivot < last && (first == 0 || pivot >= first + 7) &&
                (last == rows.Count || pivot < last - 7))
            {
                if (Math.Abs(RowWidth - measuredWidth) > .1) UpdateHeights(keepPosition);
                return;
            }
            int start = Math.Max(0, pivot - Radius);
            int end = Math.Min(rows.Count, pivot + Radius + 1);
            for (int i = first; i < last; ++i)
            {
                if (i >= start && i < end) continue;
                lines.Children.Remove(rows[i]);
                rows[i] = null;
            }
            first = start;
            last = end;
            for (int i = first; i < last; ++i)
            {
                if (rows[i] != null) continue;
                Border row = rows[i] = MakeRow(i);
                lines.Children.Insert(1 + i - first, row);
                StyleRow(row, i == active);
                if (match >= 0 && matches[match] == i)
                    row.SetResourceReference(Border.BorderBrushProperty, Tone.Accent);
            }
            UpdateHeights(keepPosition);
            UpdateLineMeter();
        }

        double RowWidth { get { return scroll.ViewportWidth > 0 ? scroll.ViewportWidth : Width - 50; } }

        void UpdateHeights(bool keepPosition)
        {
            if (changingRows || rows.Count == 0) return;
            changingRows = true;
            try
            {
                double before = scroll.VerticalOffset;
                int anchor = RowIndex(before);
                double oldY = tops[anchor];
                measuredWidth = RowWidth;
                var size = new Size(measuredWidth, double.PositiveInfinity);
                bool changed = false;
                for (int i = first; i < last; ++i)
                {
                    Border row = rows[i];
                    row.Measure(size);
                    double height = row.DesiredSize.Height;
                    if (height < 1 || Math.Abs(heights[i] - height) < .01) continue;
                    heights[i] = height;
                    changed = true;
                }
                if (changed)
                    for (int i = first; i < rows.Count; ++i) tops[i + 1] = tops[i] + heights[i];
                above.Height = tops[first];
                below.Height = tops[rows.Count] - tops[last];
                // Multilingual wrapping can change previously estimated heights.
                // Preserve the exact offset within the first visible lyric.
                if (keepPosition && Math.Abs(tops[anchor] - oldY) >= .1)
                    scroll.ScrollToVerticalOffset(before + tops[anchor] - oldY);
            }
            finally { changingRows = false; }
        }

        Border MakeRow(int index)
        {
            var line = shownSheet.Cues[index];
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
            var meter = new Border
            {
                Height = 1.5, CornerRadius = new CornerRadius(1), Opacity = 0,
                Margin = new Thickness(0, 0, 0, -4), RenderTransform = new ScaleTransform(0, 1)
            };
            meter.SetResourceReference(Border.BackgroundProperty, Tone.Accent);
            Side(panel, meter, System.Windows.Controls.Dock.Bottom);
            int cut = line.Text.IndexOf('\n');
            double font = 13.7 * host.LyricScale / 100;
            var label = Text(cut < 0 ? line.Text : line.Text.Substring(0, cut), font, Tone.Muted, false);
            label.TextWrapping = TextWrapping.Wrap;
            label.TextTrimming = TextTrimming.None;
            if (!Original && cut >= 0)
            {
                var rest = new Run(line.Text.Substring(cut))
                {
                    FontSize = font * .9,
                    FontWeight = FontWeights.Normal
                };
                rest.SetResourceReference(TextElement.ForegroundProperty, Tone.Muted);
                label.Inlines.Add(rest);
            }
            panel.Children.Add(label);
            var block = new ActionSurface(delegate
            {
                if (shownSheet != host.Sheet || index >= rows.Count || shownSheet.Cues[index] != line) return;
                if (lines.IsKeyboardFocusWithin) Focus();
                EndSearch(false);
                host.Align(line.Time);
                FollowCurrent();
            }, Design.Time(line.Time) + " " + (Original && cut >= 0 ? line.Text.Substring(0, cut) : line.Text))
            {
                Child = panel, MinHeight = 39, BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 7, 8, 7), Cursor = Cursors.Hand,
                CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Tag = label
            };
            block.MouseEnter += delegate
            {
                if (index != active) block.SetResourceReference(Border.BackgroundProperty, Tone.Hover);
            };
            block.MouseLeave += delegate { if (index != active) block.Background = Brushes.Transparent; };
            KeyboardNavigation.SetIsTabStop(block, index == active || (index == 0 && active < 0));
            ToolTipService.SetInitialShowDelay(block, 1000);
            block.ToolTip = "将歌词计时对齐到这一句，不改变播放进度";
            return block;
        }

        void UpdateLineMeter()
        {
            Border row = At(active);
            if (row == null) return;
            var meter = (Border)((DockPanel)row.Child).Children[2];
            double start = shownSheet.Cues[active].Time;
            double end = active + 1 < rows.Count ? shownSheet.Cues[active + 1].Time : host.Length;
            if (!Motion || end <= start || end - start > 45) { meter.Opacity = 0; return; }
            meter.Opacity = .64;
            ((ScaleTransform)meter.RenderTransform).ScaleX =
                Math.Min(1, Math.Max(0, (host.Clock.Seconds - start) / (end - start)));
        }

        readonly DockPanel reading = new DockPanel { Margin = new Thickness(1, 0, 1, 6) };
        Border readingButton, fontButton, variantsButton, animationButton;

        void AddReadingButton(DockPanel header)
        {
            readingButton = Button("Aa", "歌词字号、双语与动效", delegate
            {
                ShowReading(reading.Visibility != Visibility.Visible);
            });
            readingButton.VerticalAlignment = VerticalAlignment.Center;
            readingButton.Padding = new Thickness(8, 5, 8, 5);
            finder.Padding = new Thickness(8, 5, 8, 5);
            Side(header, readingButton, System.Windows.Controls.Dock.Right);
        }

        void AddReadingControls(DockPanel reader)
        {
            Side(reader, reading, System.Windows.Controls.Dock.Top);
            Side(reading, Button("A−", "缩小歌词 · Ctrl+减号", delegate
            {
                ChangeReading(host.LyricScale - 10, host.FirstLineOnly, host.StillLyrics);
            }), System.Windows.Controls.Dock.Left);
            fontButton = Button("100%", "还原字号 · Ctrl+0", delegate
            {
                ChangeReading(100, host.FirstLineOnly, host.StillLyrics);
            });
            fontButton.Width = 64;
            Side(reading, fontButton, System.Windows.Controls.Dock.Left);
            Side(reading, Button("A+", "放大歌词 · Ctrl+加号", delegate
            {
                ChangeReading(host.LyricScale + 10, host.FirstLineOnly, host.StillLyrics);
            }), System.Windows.Controls.Dock.Left);
            variantsButton = Button("", "切换同一时间的全部歌词或仅首行 · 搜索始终包含所有行", delegate
            {
                ChangeReading(host.LyricScale, !host.FirstLineOnly, host.StillLyrics);
            });
            animationButton = Button("", "切换音乐条与歌词动效 · 始终遵守系统减少动效设置", delegate
            {
                ChangeReading(host.LyricScale, host.FirstLineOnly, !host.StillLyrics);
            });
            var toggles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            toggles.Children.Add(variantsButton);
            toggles.Children.Add(animationButton);
            reading.Children.Add(toggles);
        }

        void ShowReading(bool show)
        {
            bool available = !Config && !Searching && shownSheet != null && shownSheet.Cues.Count > 0;
            readingButton.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            reading.Visibility = available && show ? Visibility.Visible : Visibility.Collapsed;
            ((ActionSurface)readingButton).Highlighted = show && available;
            readingButton.SetResourceReference(Border.BackgroundProperty, show && available ? Tone.Selection : Tone.Button);
            if (!available || !show) return;
            ((TextBlock)fontButton.Child).Text = host.LyricScale + "%";
            ((TextBlock)variantsButton.Child).Text = host.FirstLineOnly ? "仅首行" : "全部行";
            ((TextBlock)animationButton.Child).Text = Motion ? "动效 开" : host.StillLyrics ? "动效 关" : "系统静态";
        }

        void Reflow()
        {
            if (rows.Count == 0) return;
            StopScroll();
            int anchor = RowIndex(scroll.VerticalOffset);
            bool keep = Searching || pauseScroll > 0;
            double fraction = (scroll.VerticalOffset - tops[anchor]) / heights[anchor];
            ResetRows(keep ? anchor : active);
            if (keep) scroll.ScrollToVerticalOffset(tops[anchor] + heights[anchor] * fraction);
            else FollowCurrent();
        }

        void ChangeReading(int scale, bool firstOnly, bool still)
        {
            bool resize = scale != host.LyricScale || firstOnly != host.FirstLineOnly;
            host.SetReading(scale, firstOnly, still);
            ShowReading(true);
            if (resize) Reflow();
            else
            {
                if (scrolling) FollowCurrent();
                UpdateLineMeter();
            }
        }

#if QA
        void SettleRows()
        {
            for (int n = 0; n < 3; n++)
            {
                UpdateLayout();
                Dispatcher.Invoke(new Action(delegate { }), System.Windows.Threading.DispatcherPriority.ContextIdle);
            }
            if (lines.Children.Count > 2 * Radius + 3 || rows.Count != 2000)
                throw new Exception("Unbounded lyric rows");
            double top = scroll.VerticalOffset;
            if (first > 0 && tops[first] > top + 1 ||
                last < rows.Count && tops[last] < top + scroll.ViewportHeight - 1)
                throw new Exception("Blank lyric viewport");
            for (int i = first; i < last; ++i)
            {
                var row = At(i);
                if (row == null || Math.Abs(row.TranslatePoint(new Point(), lines).Y - tops[i]) > 1 ||
                    Math.Abs(row.ActualHeight - heights[i]) > 1)
                    throw new Exception("Incorrect lyric geometry");
            }
        }

        void CheckRowVisible(int index)
        {
            SettleRows();
            if (At(index) == null || tops[index] < scroll.VerticalOffset - 2 ||
                tops[index] >= scroll.VerticalOffset + scroll.ViewportHeight)
                throw new Exception("Lyric not in viewport " + index + " y=" + tops[index] +
                    " top=" + scroll.VerticalOffset + " height=" + scroll.ViewportHeight + " active=" + active +
                    " target=" + scrollTo + " rows=" + first + "-" + last);
        }

        internal void CheckLongSheet(Action snapshot)
        {
            var original = host.Sheet;
            double start = host.Clock.Base;
            var sheet = new Sheet { Source = "示例歌词", Length = 6000 };
            for (int i = 0; i < 2000; ++i)
                sheet.Cues.Add(new Cue
                {
                    Time = i * 3,
                    Text = i % 37 == 0 ? new string('行', 155) :
                        "Section " + i + (i % 3 == 0 ? "\n第 " + i + " 节" : "")
                });
            host.Sheet = sheet;
            host.Clock.Base = 3001;
            Settings(false);
            Refresh();
            ChangeReading(120, false, true);
            CheckRowVisible(1000);
            foreach (int i in new[] { 1100, 1782, 20, 0, 1999, 1998, 470 })
            {
                host.Clock.Base = 3 * i;
                Tick();
                CheckRowVisible(i);
                if (active != i || scrolling) throw new Exception("Static lyric seek");
            }
            for (int i = 0; i < 32; ++i) { Browse(202); SettleRows(); }
            for (int i = 0; i < 8; ++i) { Browse(-410); SettleRows(); }
            int at = RowIndex(scroll.VerticalOffset);
            ChangeReading(150, true, true);
            SettleRows();
            if (RowIndex(scroll.VerticalOffset) != at) throw new Exception("Reading position");
            var saved = new Bar(true);
            if (!saved.FirstLineOnly || !saved.StillLyrics || saved.LyricScale != 150)
                throw new Exception("Reading preferences");
            saved.Close();
            BeginSearch();
            query.Text = "第 1995 节";
            CheckRowVisible(1995);
            var translation = ((TextBlock)At(1995).Tag).Inlines.LastInline as Run;
            if (matches.Count != 1 || At(1995).BorderBrush == null ||
                translation == null || !translation.Text.Contains("第 1995 节"))
                throw new Exception("Translation search");
            Browse(-4000);
            SettleRows();
            query.Text = "Section 1";
            CheckRowVisible(1);
            EndSearch(true);
            CheckRowVisible(470);
            if (((TextBlock)At(471).Tag).Inlines.Count != 1) throw new Exception("First-line display");
            ChangeReading(120, false, true);
            host.Clock.Base = start;
            host.Sheet = original;
            Refresh();
            ChangeReading(120, false, false);
            UpdateLayout();
            snapshot();
            ChangeReading(100, false, false);
            Settings(true);
        }
#endif
    }
}
