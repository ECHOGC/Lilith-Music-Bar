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

        public static readonly Brush White = Ink("#F4F6FC"), Soft = Ink("#B2BBCE"), Hot = Ink("#FF657C"), Edge = Ink("#32FFFFFF"), Shade = Ink("#18FFFFFF");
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
        bool nativeLayer, lightText;
        static readonly Brush HitFill = Design.Ink("#01000000"), InkDark = Design.Ink("#111522"), InkMid = Design.Ink("#262837");
        static readonly Brush InkLight = Design.Ink("#FFFFFF"), Milk = Design.Ink("#EEF2FE"), HotDark = Design.Ink("#BF2046");
        static readonly Brush FrostTint = Design.Ink("#1C16203A"), MicaTint = Design.Ink("#0E15233F"), AltTint = Design.Ink("#17272537");
        static readonly Brush FrostFallback = new LinearGradientBrush(Design.ColorOf("#E4455067"), Design.ColorOf("#DA212B41"), 15);
        static readonly Brush MicaFallback = new LinearGradientBrush(Design.ColorOf("#FD262833"), Design.ColorOf("#FD272931"), 5);
        static readonly Brush AltFallback = new LinearGradientBrush(Design.ColorOf("#FD353947"), Design.ColorOf("#FD33343F"), 5);

        public void Material(Skin choice, bool native, bool light)
        {
            bool darkInk = choice == Skin.Follow && light;
            if (choice == skin && native == nativeLayer && lightText == darkInk)
                return;
            skin = choice;
            nativeLayer = native;
            lightText = darkInk;
            Effect = Skins.Bare(choice) ? new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = darkInk ? Colors.White : Colors.Black,
                BlurRadius = 3.0,
                ShadowDepth = .95,
                Direction = 270,
                Opacity = darkInk ? .82 : .94,
                RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance
            }

            : null;
            InvalidateVisual();
        }

        public bool NeedMotion
        {
            get
            {
                return Track.Playing || Hotspot != -1 || Player.Now - ChangeTime < .32;
            }
        }

        static readonly Brush Light = Design.White, Dim = Design.Soft, Coral = Design.Hot;
        static readonly Brush SoftRose = Design.Ink("#FFABB5"), Half = Design.Ink("#50FFFFFF"), Faint = Design.Ink("#20FFFFFF");
        static readonly Typeface Semi = new Typeface(Design.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Typeface Plain = new Typeface(Design.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Pen Outline = Pen(Design.Edge, .78);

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

        void Label(DrawingContext dc, string s, double x, double y, double width, double size, Brush brush, bool bold, double epoch)
        {
            if (String.IsNullOrEmpty(s) || width <= 16)
                return;
            s = s.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
            if (s.Length > 550)
                s = s.Substring(0, 550);
            var text = new FormattedText(s, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, bold ? Semi : Plain, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var bounds = new Rect(x - 2, y - size * .9, width + 4, size * 1.8);
            bool overflow = text.Width > width;
            double offset = 0;
            if (overflow)
            {
                double excess = text.Width - width + 8;
                double travel = excess / 31;
                double t = (Player.Now - epoch) % (travel + 3.5);
                if (t > 1.05)
                    offset = Math.Min(excess, (t - 1.05) * 31);
                if (t > travel + 2.9)
                    offset = excess * (1 - (t - travel - 2.9) / .6);
            }

            dc.PushClip(new RectangleGeometry(bounds));
            if (overflow)
            {
                var mask = new LinearGradientBrush
                {
                    MappingMode = BrushMappingMode.Absolute,
                    StartPoint = new Point(x - 4, 0),
                    EndPoint = new Point(x + width + 2, 0),
                    GradientStops = FadeMask.GradientStops
                };
                dc.PushOpacityMask(mask);
            }

            dc.DrawText(text, new Point(x - offset, y - text.Height / 2));
            if (overflow)
                dc.Pop();
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double scale = ActualHeight / 36;
            if (scale <= 0 || ActualWidth < 2)
                return;
            double W = ActualWidth / scale;
            dc.PushTransform(new ScaleTransform(scale, scale));
            bool flat = Skins.Bare(skin), follow = skin == Skin.Follow;
            Brush mainInk = flat ? (lightText ? InkDark : InkLight) : Light;
            Brush metaInk = flat ? (lightText ? InkMid : Milk) : Dim;
            Brush detail = follow ? (lightText ? HotDark : InkLight) : SoftRose;
            Brush beat = follow ? mainInk : Coral;
            var box = new Rect(.5, .65, W - 1, 34.7);
            if (skin == Skin.Classic)
                dc.DrawRoundedRectangle(Design.Base, Outline, box, 16, 16);
            else if (flat)
                dc.DrawRectangle(HitFill, null, new Rect(0, 0, W, 36));
            else
            {
                Brush material = skin == Skin.Acrylic ? (nativeLayer ? FrostTint : FrostFallback) : skin == Skin.Mica ? (nativeLayer ? MicaTint : MicaFallback) : (nativeLayer ? AltTint : AltFallback);
                dc.DrawRoundedRectangle(material, Outline, box, 7.5, 7.5);
            }

            var square = new Rect(6.5, 4.7, 26.6, 26.6);
            dc.PushClip(new RectangleGeometry(square, 8.5, 8.5));
            dc.DrawRectangle(Coral, null, square);
            if (Track.Cover != null)
                dc.DrawImage(Track.Cover, square);
            else
            {
                dc.DrawEllipse(null, Pen(Light, 1.35), new Point(19.8, 18), 8.6, 8.6);
                dc.DrawEllipse(null, Pen(Light, 1.5), new Point(19.8, 18), 4.5, 4.5);
                dc.DrawEllipse(Light, null, new Point(19.8, 18), 1.6, 1.6);
            }

            dc.Pop();
            dc.DrawRoundedRectangle(null, Outline, square, 8.5, 8.5);
            double x = 42;
            double avail = W - 170;
            string title = Track.Active ? Track.Title : "网易云音乐";
            string artist = Track.Active ? (String.IsNullOrEmpty(Track.Artist) ? "网易云音乐" : Track.Artist) : "打开播放器后自动连接";
            string main = String.IsNullOrEmpty(Lyric) ? title : Lyric;
            string sub = String.IsNullOrEmpty(Lyric) ? artist : title + "  ·  " + artist;
            if (!String.IsNullOrEmpty(Notice))
            {
                main = Notice;
                sub = title;
            }

            for (int i = 0; i < 4; i++)
            {
                double h = Track.Playing ? 3 + Math.Abs(Math.Sin(i * 2.6 + Player.Now * 4.6)) * 5.7 : (i == 1 || i == 2 ? 6 : 3.4);
                dc.DrawRoundedRectangle(Track.Playing ? beat : detail, null, new Rect(x + 3.15 * i, 10.6 - h / 2, 1.65, h), .8, .8);
            }

            if (Hotspot == 0 && Track.Active && avail > 133)
            {
                string clock = Design.Time(Second) + (Length > 0 ? " / " + Design.Time(Length) : "");
                double n = Length > 0 ? 70 : 35;
                Label(dc, clock, W - 129 - n, 10, n, 9.4, detail, true, ChangeTime);
                Label(dc, sub, x + 17, 10.2, avail - 20 - n, 10.1, metaInk, false, ChangeTime);
            }
            else
                Label(dc, sub, x + 17, 10.2, avail - 17, 10.1, metaInk, false, ChangeTime);
            double t = Math.Min(1, Math.Max(0, (Player.Now - ChangeTime) / .21));
            dc.PushOpacity(.4 + .6 * t);
            Label(dc, main, x, 23.75 + 2.3 * (1 - t), avail, 12.65, mainInk, true, ChangeTime);
            dc.Pop();
            if (Length > 0 && (!follow || Hotspot == 0))
            {
                dc.DrawLine(Pen(Faint, 1.1), new Point(x, 33.5), new Point(W - 128, 33.5));
                dc.DrawLine(Pen(beat, 1.15), new Point(x, 33.5), new Point(x + avail * Math.Min(1, Second / Length), 33.5));
            }

            if (!flat)
                dc.DrawLine(Pen(Faint, .8), new Point(W - 120, 10), new Point(W - 120, 26));
            for (int i = 1; i <= 4; i++)
            {
                double cx = W - (i == 1 ? 104 : i == 2 ? 72.5 : i == 3 ? 41.5 : 17);
                dc.PushTransform(new TranslateTransform(cx, 18));
                if (i == 2 && !follow)
                    dc.DrawEllipse(Hotspot == i ? SoftRose : Coral, null, new Point(), 12.6, 12.6);
                else if (Hotspot == i)
                    dc.DrawEllipse(Design.Shade, null, new Point(), 11, 11);
                bool enabled = i == 1 ? Track.Prev : i == 3 ? Track.Next : true;
                if (i != 4)
                {
                    if (i == 2 && follow)
                        dc.PushTransform(new ScaleTransform(1.28, 1.28));
                    dc.DrawGeometry(enabled ? mainInk : Half, null, i == 1 ? Prev : i == 3 ? Next : Track.Playing ? Pause : Play);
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
