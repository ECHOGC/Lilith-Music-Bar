using System.Windows;
using System.Windows.Media;

namespace LilithMusic
{
    // The same palette is used by the hand-drawn ribbon and the WPF controls.
    // Only the flyout's resource dictionary changes, so the active row, scroll
    // offset and pointer capture survive a live preview.
    enum Tone { Text, Muted, Accent, OnAccent, AccentHover, Button, Hover, Selection, Highlight }

    sealed class MusicTheme
    {
        public readonly Brush Text, Muted, Accent, AccentHover, OnAccent, Highlight;
        public readonly Brush Surface, Glass, Well, Edge, Button, Hover, Selection, Card, CardEdge;
        public readonly Brush Disabled, Divider;
        public readonly bool Light;
        readonly System.Lazy<ImageBrush> placeholder;
        public Brush Placeholder { get { return placeholder.Value; } }

        static Brush Gradient(string from, string to)
        {
            var brush = new LinearGradientBrush(Design.ColorOf(from), Design.ColorOf(to), 60);
            brush.Freeze();
            return brush;
        }

        static Brush Tint(Color color, byte opacity)
        {
            color.A = opacity;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        MusicTheme(string top, string bottom, string glass, string accent, string highlight,
            string text, string muted, bool light = false)
        {
            Light = light;
            Surface = Gradient(top, bottom);
            Glass = Design.Ink(glass);
            Text = Design.Ink(text);
            Muted = Design.Ink(muted);
            Accent = Design.Ink(accent);
            Highlight = Design.Ink(highlight);
            AccentHover = light ? Design.Ink("#344968") : Highlight;
            OnAccent = Design.Ink(light ? "#FFFFFF" : "#101420");
            Color ink = Design.ColorOf(text);
            Color key = Design.ColorOf(accent);
            Edge = Tint(ink, 53);
            Button = Tint(ink, 24);
            Hover = Tint(ink, 45);
            CardEdge = Tint(ink, 34);
            Card = Tint(ink, 14);
            Disabled = Tint(ink, 110);
            Divider = Tint(ink, 44);
            Well = Design.Ink(light ? "#9CFFFFFF" : "#58040812");
            Selection = Tint(key, light ? (byte)32 : (byte)44);
            placeholder = new System.Lazy<ImageBrush>(delegate
            {
                var brush = new ImageBrush(Brand.Record(144, Accent)) { Stretch = Stretch.UniformToFill };
                brush.Freeze();
                return brush;
            });
        }

        static readonly MusicTheme Classic = new MusicTheme(
            "#FD261D2B", "#FC121522", "#B4161823", "#FF7288", "#FFB0BC", "#F6F6FC", "#BBC1D4");
        static readonly MusicTheme Mono = new MusicTheme(
            "#EB282B31", "#F115171C", "#9123272D", "#EEF2F8", "#FFFFFF", "#F9FAFC", "#C7CBD4");
        static readonly MusicTheme Day = new MusicTheme(
            "#F3FAFBFF", "#F0E6EAF1", "#B8F4F7FA", "#1D3049", "#112E55", "#121E30", "#41516A", true);
        static readonly MusicTheme Clear = new MusicTheme(
            "#C00F1726", "#CA0C101B", "#C00F1726", "#FF8393", "#FFD0D8", "#FFFFFF", "#E3E9F7");
        static readonly MusicTheme Frost = new MusicTheme(
            "#F0355167", "#F017253B", "#88233D55", "#79D7F7", "#BEECFF", "#F4FBFF", "#CCE3F4");
        static readonly MusicTheme Mica = new MusicTheme(
            "#FD293345", "#FD1A202F", "#79202C41", "#9BBEFF", "#CADCFF", "#F4F7FF", "#C4D1E8");
        static readonly MusicTheme Alt = new MusicTheme(
            "#FD39354D", "#FD242337", "#83362B4F", "#C6A5FF", "#E5D3FF", "#FBF8FF", "#D6CCE9");

        public static MusicTheme For(Skin skin, bool light)
        {
            switch (skin)
            {
                case Skin.Follow: return light ? Day : Mono;
                case Skin.Clear: return Clear;
                case Skin.Acrylic: return Frost;
                case Skin.Mica: return Mica;
                case Skin.MicaAlt: return Alt;
                default: return Classic;
            }
        }

        // Keep the original gradient at the default and interpolate both stops
        // towards the endpoints. A single alpha unit keeps hit testing alive
        // on the otherwise clear parts of the layered WPF window.
        public Brush ClearSurface(int percent)
        {
            if (percent == Bar.DefaultTransparency) return Surface;
            var result = (LinearGradientBrush)Surface.Clone();
            foreach (var stop in result.GradientStops)
            {
                var color = stop.Color;
                color.A = (byte)System.Math.Round(percent < Bar.DefaultTransparency
                    ? 255 - (255 - color.A) * (double)percent / Bar.DefaultTransparency
                    : 1 + (color.A - 1) * (100.0 - percent) / (100 - Bar.DefaultTransparency));
                stop.Color = color;
            }
            result.Freeze();
            return result;
        }

        public Brush ClearWell(int percent)
        {
            if (percent <= Bar.DefaultTransparency) return Well;
            var result = Well.Clone();
            result.Opacity = (100.0 - percent) / (100 - Bar.DefaultTransparency);
            result.Freeze();
            return result;
        }

        public void Apply(ResourceDictionary colors)
        {
            colors[Tone.Text] = Text;
            colors[Tone.Muted] = Muted;
            colors[Tone.Accent] = Accent;
            colors[Tone.OnAccent] = OnAccent;
            colors[Tone.AccentHover] = AccentHover;
            colors[Tone.Button] = Button;
            colors[Tone.Hover] = Hover;
            colors[Tone.Selection] = Selection;
            colors[Tone.Highlight] = Highlight;
        }
    }
}
