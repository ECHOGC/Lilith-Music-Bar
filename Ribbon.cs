using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Controls;

namespace LilithMusic
{
    static class Design
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei");

        public static Color ColorOf(string rgb)
        {
            return (Color)ColorConverter.ConvertFromString(rgb);
        }

        public static SolidColorBrush Ink(string rgb)
        {
            var b = new SolidColorBrush(ColorOf(rgb));
            b.Freeze();
            return b;
        }

        public static readonly Brush White = Ink("#F4F6FC"), Hot = Ink("#FF657C"), Edge = Ink("#32FFFFFF");
        public static readonly LinearGradientBrush Base = Backdrop();

        static LinearGradientBrush Backdrop()
        {
            var g = new LinearGradientBrush()
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, .4)
            };
            g.GradientStops.Add(new GradientStop(ColorOf("#F52A1C2B"), 0));
            g.GradientStops.Add(new GradientStop(ColorOf("#F5171925"), .23));
            g.GradientStops.Add(new GradientStop(ColorOf("#F0121420"), .85));
            g.GradientStops.Add(new GradientStop(ColorOf("#F01D2030"), 1));
            g.Freeze();
            return g;
        }

        public static string Time(double sec)
        {
            return string.Format("{0:0}:{1:00}", Math.Floor(Math.Max(0, sec) / 60), Math.Floor(Math.Max(0, sec) % 60));
        }
    }

    sealed class Ribbon : FrameworkElement
    {
        public Snapshot Track = new Snapshot();
        public string Lyric = "", Notice = "";
        public double Second, Length, ChangeTime;
        public int Hotspot = -1;
        public Action<int> Clicked;
        public Action<int> Adjust;
        public Action<double, double> Dragged;
        Point start;
        Point startScreen;
        bool canDrag, dragged;
        Skin skin = Skin.Classic;
        bool nativeLayer, highContrast, rendering, wasPlaying, lastMotion;
        double lastDraw = -1, playTime, hoverStart = -1, lastSecond = -1, lastLength = -1;
        readonly double[] hoverFrom = new double[5];
        const double EnterSeconds = .23, HoverSeconds = .15;
        MusicTheme theme = MusicTheme.For(Skin.Classic, false);
        static readonly Brush HitFill = Design.Ink("#01000000");
        static readonly Brush FrostTint = Design.Ink("#1C16203A"), MicaTint = Design.Ink("#0E15233F"), AltTint = Design.Ink("#17272537");

        public void Material(Skin choice, bool native, bool light)
        {
            var next = MusicTheme.For(choice, light);
            bool contrast = SystemParameters.HighContrast;
            if (next == theme && native == nativeLayer && contrast == highContrast)
                return;
            skin = choice;
            nativeLayer = native;
            theme = next;
            highContrast = contrast;
            outline = Pen(contrast ? SystemColors.WindowTextBrush : theme.Edge, .78);
            Effect = !contrast && Skins.Bare(choice) ? new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = theme.Light ? Colors.White : Colors.Black,
                BlurRadius = 3.0,
                ShadowDepth = .95,
                Direction = 270,
                Opacity = theme.Light ? .82 : .94,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
            }

            : null;
            InvalidateVisual();
        }

        public bool ReduceMotion;
        bool MotionAllowed
        {
            get { return !ReduceMotion && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; }
        }

        public bool NeedMotion
        {
            get
            {
                bool motion = MotionAllowed;
                return lastMotion != motion || (motion && Track.Playing)
                    || lastSecond != Math.Floor(Second) || lastLength != Length;
            }
        }

        // Use frame-rate updates only for brief interactions. The normal bar
        // timer handles progress, and static hover never keeps rendering alive.
        void Frames(bool enable)
        {
            if (rendering == enable) return;
            rendering = enable;
            if (enable) CompositionTarget.Rendering += Frame;
            else CompositionTarget.Rendering -= Frame;
        }

        bool Transition(double now)
        {
            return now - ChangeTime < EnterSeconds || now - hoverStart < HoverSeconds;
        }

        void Frame(object sender, EventArgs args)
        {
            if (!IsVisible || !MotionAllowed || !Transition(Player.Now)) Frames(false);
            if (IsVisible) InvalidateVisual();
        }

        static double Ease(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        double HoverLevel(int index, double now, bool motion)
        {
            double target = Hotspot == index ? 1 : 0;
            if (!motion || now - hoverStart >= HoverSeconds) return target;
            return hoverFrom[index] + (target - hoverFrom[index]) * Ease((now - hoverStart) / HoverSeconds);
        }

        static readonly Typeface Semi = new Typeface(Design.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Typeface Plain = new Typeface(Design.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        Pen outline = Pen(Design.Edge, .78);

        static Pen Pen(Brush b, double w)
        {
            var p = new Pen(b, w)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            p.Freeze();
            return p;
        }

        static readonly Geometry Prev = Geo("M-6,-5 L-4,-5 L-4,5 L-6,5 Z M-3.3,0 L4.6,-5.1 Q6,-5.8 6,-4.3 L6,4.3 Q6,5.8 4.6,5.1 Z");
        static readonly Geometry Next = Geo("M6,-5 L4,-5 L4,5 L6,5 Z M3.3,0 L-4.6,-5.1 Q-6,-5.8 -6,-4.3 L-6,4.3 Q-6,5.8 -4.6,5.1 Z");
        static readonly Geometry Play = Geo("M-3.1,-4.7 Q-3,-5.7 -2,-5.1 L5, -0.9 Q6.3,0 5,0.9 L-2,5.1 Q-3,5.7 -3.1,4.7 Z");
        static readonly Geometry Pause = Geo("M-4,-4.4 Q-4,-5 -3,-5 L-1.6,-5 Q-1,-5 -1,-4 L-1,4 Q-1,5 -1.6,5 L-3,5 Q-4,5 -4,4 Z M1,-4 Q1,-5 1.6,-5 L3,-5 Q4,-5 4,-4 L4,4 Q4,5 3,5 L1.6,5 Q1,5 1,4 Z");

        static Geometry Geo(string value)
        {
            var x = Geometry.Parse(value);
            x.Freeze();
            return x;
        }

        static LinearGradientBrush Fade()
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0)
            };
            b.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            b.GradientStops.Add(new GradientStop(Colors.White, .018));
            b.GradientStops.Add(new GradientStop(Colors.White, .953));
            b.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            b.Freeze();
            return b;
        }

        static readonly LinearGradientBrush FadeMask = Fade();

        public Ribbon()
        {
            Focusable = false;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = false;
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            ToolTipService.SetInitialShowDelay(this, 650);
            IsVisibleChanged += delegate
            {
                if (IsVisible) { InvalidateVisual(); return; }
                Frames(false);
                mainText.Clear();
                subText.Clear();
                clockText.Clear();
                lastDraw = -1;
                hoverStart = -1;
                Hotspot = -1;
                ToolTip = null;
            };
            MouseLeave += delegate
            {
                if (!canDrag)
                    Hover(-1);
            };
            MouseMove += delegate (object o, MouseEventArgs e)
            {
                Point p = e.GetPosition(this);
                if (canDrag && e.LeftButton == MouseButtonState.Pressed)
                {
                    var delta = PointToScreen(p) - startScreen;
                    if (Math.Abs(delta.X) > 4 || Math.Abs(delta.Y) > 4)
                        dragged = true;
                    if (dragged && Dragged != null)
                        Dragged(delta.X, delta.Y);
                }
                else
                    Hover(Hit(p));
            };
            MouseLeftButtonDown += delegate (object o, MouseButtonEventArgs e)
            {
                start = e.GetPosition(this);
                startScreen = PointToScreen(start);
                dragged = false;
                canDrag = Hit(start) == 0;
                CaptureMouse();
                e.Handled = true;
            };
            LostMouseCapture += delegate
            {
                if (canDrag && Dragged != null) Dragged(Double.NaN, Double.NaN);
                canDrag = false;
            };
            MouseLeftButtonUp += delegate (object o, MouseButtonEventArgs e)
            {
                if (!IsMouseCaptured)
                    return;
                int h = Hit(e.GetPosition(this));
                ReleaseMouseCapture();
                if (!dragged && h >= 0 && h == Hit(start) && Clicked != null)
                    Clicked(h);
                canDrag = false;
                e.Handled = true;
            };
            MouseWheel += delegate (object o, MouseWheelEventArgs e)
            {
                if (Adjust != null)
                    Adjust(e.Delta > 0 ? 1 : -1);
                e.Handled = true;
            };
        }

        void Hover(int n)
        {
            if (n == Hotspot)
                return;
            double now = Player.Now;
            bool motion = MotionAllowed;
            for (int i = 0; i < hoverFrom.Length; i++)
                hoverFrom[i] = HoverLevel(i, now, motion);
            hoverStart = motion ? now : -1;
            Hotspot = n;
            InvalidateVisual();
            ToolTip = n < 0 ? null : n == 0 ? "展开歌词  ·  拖动调整位置  ·  右键设置" : n == 1 ? "上一首" : n == 2 ? (Track.Playing ? "暂停" : "播放") : n == 3 ? "下一首" : "歌词与设置";
        }

        int Hit(Point p)
        {
            double x = (p.X - ActualWidth) * 36 / ActualHeight;
            if (p.X < 0 || x > 0 || p.Y < 0 || p.Y > ActualHeight)
                return -1;
            return x < -120 ? 0 : x < -89 ? 1 : x < -56 ? 2 : x < -26 ? 3 : 4;
        }

        // One layout per currently visible line. Never keep a history of song
        // titles or lyrics. Theme and DPI changes replace the layout in place.
        sealed class Caption
        {
            readonly Typeface face;
            readonly double size;
            string value, extra;
            Brush ink;
            double dpi, start;
            FormattedText layout;
            LinearGradientBrush mask;

            public Caption(Typeface typeface, double fontSize)
            {
                face = typeface;
                size = fontSize;
            }

            public void Clear()
            {
                value = extra = null;
                layout = null;
            }

            static string Limit(string s)
            {
                if (s == null || s.Length <= 550) return s;
                return s.Substring(0, Char.IsHighSurrogate(s[549]) ? 549 : 550);
            }

            public FormattedText Format(string first, string second, Brush brush, double pixels, double clock)
            {
                first = Limit(first);
                second = Limit(second);
                bool changed = first != value || second != extra;
                if (layout != null && !changed && brush == ink && pixels == dpi) return layout;
                if (changed) start = clock;
                value = first;
                extra = second;
                ink = brush;
                dpi = pixels;
                var text = second == null ? first : first + "  ·  " + second;
                text = Limit(text.Replace("\n", "  ·  ").Replace('\r', ' ').Replace('\t', ' '));
                layout = new FormattedText(text, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                    face, size, ink, dpi);
                return layout;
            }

            public void Draw(DrawingContext dc, double x, double y, double width, double clock, bool motion, bool contrast)
            {
                if (layout == null || width <= 16) return;
                bool overflow = layout.Width > width;
                double offset = overflow && motion ? Scroll(layout.Width - width + 8, clock - start) : 0;
                dc.PushClip(new RectangleGeometry(new Rect(x - 2, y - size * .9, width + 4, size * 1.8)));
                if (overflow && !contrast)
                {
                    if (mask == null || mask.StartPoint.X != x - 4 || mask.EndPoint.X != x + width + 2)
                    {
                        mask = new LinearGradientBrush
                        {
                            MappingMode = BrushMappingMode.Absolute,
                            StartPoint = new Point(x - 4, 0),
                            EndPoint = new Point(x + width + 2, 0),
                            GradientStops = FadeMask.GradientStops
                        };
                        mask.Freeze();
                    }
                    dc.PushOpacityMask(mask);
                }
                dc.DrawText(layout, new Point(x - offset, y - layout.Height / 2));
                if (overflow && !contrast) dc.Pop();
                dc.Pop();
            }
        }

        readonly Caption mainText = new Caption(Semi, 12.65);
        readonly Caption subText = new Caption(Plain, 10.1);
        readonly Caption clockText = new Caption(Semi, 9.4);
        string clockLabel;

        // Accelerate and brake at each end while keeping the reading pace
        // constant in the middle. Pausing the player also pauses this clock.
        static double Scroll(double distance, double age)
        {
            const double speed = 31;
            double ramp = Math.Min(.32, distance / speed);
            double travel = distance / speed + ramp;
            double back = Math.Min(2.4, .7 + distance / 200);
            double t = age % (1.05 + travel + 1.85 + back) - 1.05;
            if (t <= 0 || distance <= 0) return 0;
            if (t < ramp) return speed * t * t / (2 * ramp);
            if (t < travel - ramp) return speed * (t - ramp / 2);
            if (t < travel) return distance - speed * (travel - t) * (travel - t) / (2 * ramp);
            return distance * (1 - Ease((t - travel - 1.85) / back));
        }

#if QA
        internal static void CheckMotion()
        {
            var caption = new Caption(Semi, 12.65);
            var label = caption.Format("A", "B", Design.White, 1, 0);
            if (label != caption.Format("A", "B", Design.White, 1, 1) ||
                label == caption.Format("A", "B", Design.Hot, 1, 1))
                throw new InvalidOperationException("Caption cache or palette");
            label = caption.Format("A", "B", Design.White, 1, 1);
            if (label == caption.Format("A", "B", Design.White, 1.5, 1) ||
                caption.Format("A\nB", null, Design.White, 1, 1).Text != "A  ·  B")
                throw new InvalidOperationException("Caption DPI or line breaks");
            if (Ease(-1) != 0 || Ease(.5) != .5 || Ease(2) != 1 || Scroll(31, .8) != 0 ||
                Scroll(31, 1.5) <= 0 || Scroll(31, 3) != 31)
                throw new InvalidOperationException("Motion bounds");
            var paused = new Ribbon { Hotspot = 2, lastSecond = 0, lastLength = 0 };
            paused.lastMotion = paused.MotionAllowed;
            paused.Track.Playing = false;
            if (paused.NeedMotion || paused.HoverLevel(2, 0, false) != 1 || paused.HoverLevel(1, 0, false) != 0)
                throw new InvalidOperationException("Idle or reduced motion");
            paused.ReduceMotion = true;
            paused.lastMotion = false;
            paused.Track.Playing = true;
            if (paused.NeedMotion) throw new InvalidOperationException("Per-frame updates in reduced motion");
        }
#endif

        protected override void OnRender(DrawingContext dc)
        {
            double scale = ActualHeight / 36;
            if (scale <= 0 || ActualWidth < 2)
                return;
            double now = Player.Now;
            bool motion = MotionAllowed;
            Frames(motion && IsVisible && Transition(now));
            if (motion && Track.Playing && wasPlaying && lastDraw >= 0)
                playTime += Math.Min(.25, now - lastDraw);
            if (Hotspot == 2 && Track.Playing != wasPlaying)
                ToolTip = Track.Playing ? "暂停" : "播放";
            wasPlaying = Track.Playing;
            lastMotion = motion;
            lastDraw = now;
            double W = ActualWidth / scale;
            dc.PushTransform(new ScaleTransform(scale, scale));
            bool flat = !highContrast && Skins.Bare(skin), follow = skin == Skin.Follow;
            Brush mainInk = highContrast ? SystemColors.WindowTextBrush : theme.Text;
            Brush metaInk = highContrast ? mainInk : theme.Muted;
            Brush detail = highContrast ? mainInk : theme.Highlight;
            Brush beat = highContrast ? SystemColors.HighlightBrush : theme.Accent;
            Brush onBeat = highContrast ? SystemColors.HighlightTextBrush : theme.OnAccent;
            Brush divider = highContrast ? SystemColors.GrayTextBrush : theme.Divider;
            var box = new Rect(.5, .65, W - 1, 34.7);
            if (highContrast)
                dc.DrawRoundedRectangle(SystemColors.WindowBrush, outline, box, 8, 8);
            else if (skin == Skin.Classic)
                dc.DrawRoundedRectangle(Design.Base, outline, box, 16, 16);
            else if (flat)
                dc.DrawRectangle(HitFill, null, new Rect(0, 0, W, 36));
            else
            {
                Brush tint = skin == Skin.Acrylic ? FrostTint : skin == Skin.Mica ? MicaTint : AltTint;
                dc.DrawRoundedRectangle(nativeLayer ? tint : theme.Surface, outline, box, 7.5, 7.5);
            }

            var square = new Rect(6.5, 4.7, 26.6, 26.6);
            dc.PushClip(new RectangleGeometry(square, 8.5, 8.5));
            dc.DrawRectangle(beat, null, square);
            if (Track.Cover != null)
                dc.DrawImage(Track.Cover, square);
            else
            {
                dc.DrawEllipse(null, Pen(onBeat, 1.35), new Point(19.8, 18), 8.6, 8.6);
                dc.DrawEllipse(null, Pen(onBeat, 1.5), new Point(19.8, 18), 4.5, 4.5);
                dc.DrawEllipse(onBeat, null, new Point(19.8, 18), 1.6, 1.6);
            }

            dc.Pop();
            dc.DrawRoundedRectangle(null, outline, square, 8.5, 8.5);
            double x = 42;
            double avail = W - 170;
            string title = Track.Active ? Track.Title : "网易云音乐";
            string artist = Track.Active ? (String.IsNullOrEmpty(Track.Artist) ? "网易云音乐" : Track.Artist) : "打开播放器后自动连接";
            bool notice = !String.IsNullOrEmpty(Notice), lyric = !String.IsNullOrEmpty(Lyric);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            mainText.Format(notice ? Notice : lyric ? Lyric : title, null, mainInk, dpi, playTime);
            subText.Format(notice || lyric ? title : artist, !notice && lyric ? artist : null, metaInk, dpi, playTime);

            for (int i = 0; i < 4; i++)
            {
                double h = motion && Track.Playing ? 5.85 + Math.Sin(i * 1.65 + playTime * 6.4) * 2.85 : (i == 1 || i == 2 ? 6 : 3.4);
                dc.DrawRoundedRectangle(Track.Playing ? beat : detail, null, new Rect(x + 3.15 * i, 10.6 - h / 2, 1.65, h), .8, .8);
            }

            double current = Math.Floor(Second);
            bool clockChanged = lastSecond != current || lastLength != Length;
            lastSecond = current;
            lastLength = Length;
            double subWidth = avail - 17;
            if (Hotspot == 0 && Track.Active && avail > 133)
            {
                if (clockChanged || clockLabel == null)
                    clockLabel = Design.Time(Second) + (Length > 0 ? " / " + Design.Time(Length) : "");
                double n = Length > 0 ? 70 : 35;
                clockText.Format(clockLabel, null, detail, dpi, playTime);
                dc.PushOpacity(HoverLevel(0, now, motion));
                clockText.Draw(dc, W - 129 - n, 10, n, playTime, false, highContrast);
                dc.Pop();
                subWidth -= n + 3;
            }
            else clockLabel = null;
            subText.Draw(dc, x + 17, 10.2, subWidth, playTime, motion, highContrast);
            double t = motion ? Ease((now - ChangeTime) / EnterSeconds) : 1;
            dc.PushOpacity(.48 + .52 * t);
            mainText.Draw(dc, x, 23.75 + 2.3 * (1 - t), avail, playTime, motion, highContrast);
            dc.Pop();
            if (Length > 0 && (!follow || Hotspot == 0))
            {
                dc.DrawLine(Pen(divider, 1.1), new Point(x, 33.5), new Point(W - 128, 33.5));
                dc.DrawLine(Pen(beat, 1.15), new Point(x, 33.5), new Point(x + avail * Math.Min(1, Second / Length), 33.5));
            }

            if (!flat)
                dc.DrawLine(Pen(divider, .8), new Point(W - 120, 10), new Point(W - 120, 26));
            for (int i = 1; i <= 4; i++)
            {
                double cx = W - (i == 1 ? 104 : i == 2 ? 72.5 : i == 3 ? 41.5 : 17);
                dc.PushTransform(new TranslateTransform(cx, 18));
                double hot = HoverLevel(i, now, motion);
                if (i == 2 && !follow)
                    dc.DrawEllipse(beat, null, new Point(), 12.6, 12.6);
                if (hot > 0)
                {
                    double radius = i == 2 && !follow ? 12.6 + hot * .5 : 9 + hot * 2;
                    dc.PushOpacity(hot);
                    if (highContrast)
                        dc.DrawEllipse(null, Pen(mainInk, 1.3), new Point(), radius, radius);
                    else
                        dc.DrawEllipse(i == 2 && !follow ? theme.AccentHover : theme.Hover, null, new Point(), radius, radius);
                    dc.Pop();
                }
                bool enabled = i == 1 ? Track.Prev : i == 3 ? Track.Next : true;
                if (i != 4)
                {
                    if (i == 2 && follow)
                        dc.PushTransform(new ScaleTransform(1.28, 1.28));
                    var ink = i == 2 && !follow ? onBeat : enabled ? mainInk : highContrast ? SystemColors.GrayTextBrush : theme.Disabled;
                    dc.DrawGeometry(ink, null, i == 1 ? Prev : i == 3 ? Next : Track.Playing ? Pause : Play);
                    if (i == 2 && follow)
                        dc.Pop();
                }
                else
                {
                    var p = Pen(Hotspot == i ? mainInk : metaInk, 1.35);
                    dc.DrawLine(p, new Point(-3.4, -1.4), new Point(0, 1.8));
                    dc.DrawLine(p, new Point(0, 1.8), new Point(3.4, -1.4));
                }

                dc.Pop();
            }

            dc.Pop();
        }
    }
}
