using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LilithMusic
{
    static class Brand
    {

        public static BitmapSource Record(int size)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(size / 64.0, size / 64.0));
                var g = new LinearGradientBrush(Design.ColorOf("#FF8B85"), Design.ColorOf("#D63762"), 60);
                dc.DrawRoundedRectangle(g, null, new Rect(0, 0, 64, 64), 15, 15);
                dc.DrawEllipse(Design.Ink("#211B2A"), null, new Point(32, 32), 23.5, 23.5);
                foreach (int r in new[]
                {
                    13,
                    16,
                    19,
                    21
                }

                )
                    dc.DrawEllipse(null, new Pen(Design.Ink("#435D6CA4"), .7), new Point(32, 32), r, r);
                dc.DrawEllipse(Design.Hot, null, new Point(32, 32), 10.6, 10.6);
                dc.DrawEllipse(Design.White, null, new Point(32, 32), 3.6, 3.6);
                dc.DrawGeometry(null, new Pen(Design.Ink("#DAFFF1E8"), 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Geometry.Parse("M 13,29 A 19.3,19.3 0 0 1 28,13"));
                dc.DrawGeometry(null, new Pen(Design.Ink("#A5FFEBD8"), 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Geometry.Parse("M 51,35 A 19.3,19.3 0 0 1 36,51"));
                dc.Pop();
            }

            var b = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            b.Render(visual);
            b.Freeze();
            return b;
        }

        public static readonly ImageBrush Fallback = new ImageBrush(Record(144))
        {
            Stretch = Stretch.UniformToFill
        };
#if QA

        public static void Icon(string target)
        {
            var sizes = new[]
            {
                16,
                24,
                32,
                48,
                64,
                128,
                256
            };
            byte[][] parts = new byte[sizes.Length][];
            using (var file = new BinaryWriter(File.Create(target)))
            {
                file.Write((short)0);
                file.Write((short)1);
                file.Write((short)sizes.Length);
                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    using (var m = new MemoryStream())
                    {
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(Record(sizes[i])));
                        enc.Save(m);
                        parts[i] = m.ToArray();
                    }

                    file.Write((byte)sizes[i]);
                    file.Write((byte)sizes[i]);
                    file.Write((short)0);
                    file.Write((short)1);
                    file.Write((short)32);
                    file.Write(parts[i].Length);
                    file.Write(offset);
                    offset += parts[i].Length;
                }

                foreach (var p in parts)
                    file.Write(p);
            }
        }
#endif
    }
}
