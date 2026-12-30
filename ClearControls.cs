using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace LilithMusic
{
    sealed partial class Fly
    {
        readonly DockPanel clearControls = new DockPanel { Margin = new Thickness(4, 0, 2, 2) };
        readonly TextBlock transparencyText = Text("", 12, Tone.Text, true);
        readonly TextBlock blurText = Text("", 12, Tone.Text, true);
        readonly TextBlock hint;
        Slider transparency, blur;
        bool syncing;

        // Only static, built-in markup. Retain Slider's keyboard, automation,
        // pointer capture and drag behavior while sharing the panel accent.
        static readonly ControlTemplate trackTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
  <ControlTemplate.Resources>
    <ControlTemplate x:Key='Rail' TargetType='RepeatButton'>
      <Border Background='Transparent'>
        <Border Background='{TemplateBinding Background}' Height='4' CornerRadius='2' VerticalAlignment='Center'/>
      </Border>
    </ControlTemplate>
  </ControlTemplate.Resources>
  <Grid Background='Transparent' x:Name='Body'>
    <Border x:Name='Focus' CornerRadius='8' BorderThickness='1' Margin='-3,1'/>
    <Track x:Name='PART_Track'>
      <Track.DecreaseRepeatButton>
        <RepeatButton Focusable='False' Template='{StaticResource Rail}' Background='{TemplateBinding Foreground}' Command='Slider.DecreaseLarge'/>
      </Track.DecreaseRepeatButton>
      <Track.Thumb>
        <Thumb Width='14' Background='{TemplateBinding Foreground}'>
          <Thumb.Template>
            <ControlTemplate TargetType='Thumb'>
              <Ellipse Width='14' Height='14' Fill='White' Stroke='{TemplateBinding Background}' StrokeThickness='3'/>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
      <Track.IncreaseRepeatButton>
        <RepeatButton Focusable='False' Template='{StaticResource Rail}' Background='#52FFFFFF' Command='Slider.IncreaseLarge'/>
      </Track.IncreaseRepeatButton>
    </Track>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Focus' Property='BorderBrush' Value='#88FFFFFF'/></Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Body' Property='Opacity' Value='0.42'/></Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        Slider AddSlider(StackPanel rows, string title, string tip, TextBlock value)
        {
            var row = new DockPanel { Height = 23 };
            var label = Text(title, 12, Tone.Muted, false);
            label.Width = 67;
            Side(row, label, System.Windows.Controls.Dock.Left);
            value.Width = 49;
            value.TextAlignment = TextAlignment.Right;
            Side(row, value, System.Windows.Controls.Dock.Right);
            var slider = new Slider
            {
                Minimum = 0, Maximum = 100, TickFrequency = 1,
                SmallChange = 1, LargeChange = 10, IsSnapToTickEnabled = true,
                IsMoveToPointEnabled = true, Template = trackTemplate,
                Cursor = Cursors.Hand, ToolTip = tip
            };
            AutomationProperties.SetName(slider, title);
            slider.SetResourceReference(Slider.ForegroundProperty, Tone.Accent);
            slider.ValueChanged += delegate
            {
                if (syncing || host.Selected != Skin.Clear) return;
                host.SetClearPanel((int)transparency.Value, (int)blur.Value);
            };
            row.Children.Add(slider);
            rows.Children.Add(row);
            return slider;
        }

        void AddClearControls()
        {
            var reset = Button("重置", "恢复面板透明度和背景模糊的默认值", ResetClear);
            reset.Margin = new Thickness(12, 0, 1, 0);
            reset.VerticalAlignment = VerticalAlignment.Center;
            Side(clearControls, reset, System.Windows.Controls.Dock.Right);
            var rows = new StackPanel();
            transparency = AddSlider(rows, "面板透明度", "向右减淡面板底色，文字和封面保持清晰", transparencyText);
            blur = AddSlider(rows, "背景模糊", "向右增强背景的毛玻璃效果，调至 0% 关闭", blurText);
            clearControls.Children.Add(rows);
            Options.Children.Add(clearControls);
        }

        internal void ResetClear()
        {
            host.SetClearPanel(Bar.DefaultTransparency, Bar.DefaultBlur);
        }

        internal bool BlurAvailable { get { return host.EffectsEnabled && backdrop.Available; } }
        void UpdateClearControls()
        {
            bool selected = host.Selected == Skin.Clear;
            clearControls.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            hint.Visibility = selected ? Visibility.Collapsed : Visibility.Visible;
            if (!selected) return;
            syncing = true;
            try
            {
                transparency.Value = host.ClearTransparency;
                blur.Value = host.ClearBlur;
                transparencyText.Text = host.ClearTransparency + "%";
                blur.IsEnabled = BlurAvailable;
                blurText.Text = blur.IsEnabled ? host.ClearBlur + "%" : "不可用";
            }
            finally { syncing = false; }
        }

#if QA
        internal Slider TestTransparency { get { return transparency; } }
        internal Slider TestBlur { get { return blur; } }
        internal Brush TestWell { get { return Panel.Background; } }
        internal int TestMix { get { return backdrop.TestMix; } }
#endif
    }
}
