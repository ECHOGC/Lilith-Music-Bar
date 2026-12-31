using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;

namespace LilithMusic
{
    sealed partial class Fly
    {
        readonly Slider seek = new Slider();
        bool dragSeek, updatingSeek;
        Snapshot seekTrack;
        string SeekTip
        {
            get { return dragSeek ? "松开跳转 · Esc 取消" : "Enter 跳转 · Esc 取消"; }
        }

        void AddSeek(Grid track)
        {
            seek.Template = trackTemplate;
            seek.Visibility = Visibility.Collapsed;
            seek.Margin = new Thickness(2, 0, 2, 0);
            seek.SmallChange = 5;
            seek.LargeChange = 15;
            seek.ToolTip = "拖动跳转播放位置 · 方向键预览，Enter 确认，Esc 取消";
            seek.Cursor = Cursors.Hand;
            AutomationProperties.SetName(seek, "播放位置（秒）");
            seek.SetResourceReference(Control.ForegroundProperty, Tone.Accent);
            seek.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (Config || !host.Track.CanSeek) return;
                seek.Focus();
                if (!seek.CaptureMouse()) return;
                dragSeek = true;
                seekTrack = host.Track;
                PreviewAt(e.GetPosition(seek).X);
            };
            seek.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (dragSeek && seek.IsMouseCaptured) PreviewAt(e.GetPosition(seek).X);
            };
            seek.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (!dragSeek) return;
                e.Handled = true;
                Point p = e.GetPosition(seek);
                var bounds = new Rect(seek.RenderSize);
                bounds.Inflate(12, 14);
                if (!bounds.Contains(p)) { CancelSeek(); return; }
                PreviewAt(p.X);
                FinishSeek();
            };
            seek.ValueChanged += delegate
            {
                if (updatingSeek || Config || !host.Track.CanSeek) return;
                if (seekTrack == null) seekTrack = host.Track;
                Message.Text = SeekTip;
                Clock.Text = Design.Time(seek.Value) + "  /  " + Design.Time(host.Length);
            };
            seek.LostMouseCapture += delegate { if (dragSeek) CancelSeek(); };
            seek.LostKeyboardFocus += delegate { if (seekTrack != null) CancelSeek(); };
            track.Children.Add(seek);
        }

        void PreviewAt(double x)
        {
            // The shared slider template has a 14 DIP thumb.
            double fraction = Math.Max(0, Math.Min(1, (x - 7) / Math.Max(1, seek.ActualWidth - 14)));
            seek.Value = seek.Minimum + (seek.Maximum - seek.Minimum) * fraction;
        }

        void SyncSeek()
        {
            Snapshot track = host.Track;
            bool enabled = !Config && track.Allows(track.MinSeek);
            if (seekTrack != null && (!enabled || !seekTrack.CanCommit(track, seek.Value))) CancelSeek();
            seek.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            if (!enabled || seekTrack != null) return;
            updatingSeek = true;
            try
            {
                seek.Minimum = track.MinSeek;
                seek.Maximum = track.MaxSeek;
                seek.Value = Math.Max(seek.Minimum, Math.Min(host.Elapsed, seek.Maximum));
            }
            finally { updatingSeek = false; }
        }

        void CancelSeek()
        {
            seekTrack = null;
            dragSeek = false;
            if (seek.IsMouseCaptured) seek.ReleaseMouseCapture();
        }

        void FinishSeek()
        {
            var track = seekTrack;
            double seconds = seek.Value;
            CancelSeek();
            if (track != null && track.CanCommit(host.Track, seconds)) host.Seek(track, seconds);
        }

#if QA
        internal void CheckSeek(Action snapshot)
        {
            CheckActions();
            var old = host.Track;
            var simulated = new Snapshot { Title = "示例", HasTime = true, CanSeek = true,
                MinSeek = 2, MaxSeek = 82, Duration = 83, Source = "mock" };
            if (simulated.Allows(double.NaN) || simulated.Allows(83) || simulated.Allows(-1) ||
                !simulated.CanCommit(simulated, 33)) throw new Exception("Seek bounds");
            Settings(false);
            host.Track = simulated;
            double before = host.Clock.Seconds;
            host.Clock.Offset = 4;
            Tick();
            UpdateLayout();
            if (seek.Visibility != Visibility.Visible || seek.Value != before ||
                rail.Visibility == Visibility.Visible) throw new Exception("Playback and lyric time");
            PreviewAt(seek.ActualWidth / 2);
            if (Math.Abs(seek.Value - 42) > .1 || seekTrack == null) throw new Exception("Seek midpoint");
            var cancel = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this),
                Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            seek.RaiseEvent(cancel);
            if (!cancel.Handled || seekTrack != null || !IsVisible) throw new Exception("Cancel seek");
            PreviewAt(seek.ActualWidth / 3);
            host.Track = new Snapshot { Title = "第二曲", HasTime = true, CanSeek = true,
                MinSeek = 2, MaxSeek = 82, Duration = 83, Source = "mock" };
            Tick();
            if (seekTrack != null || seek.Value != before || simulated.CanCommit(host.Track, 42))
                throw new Exception("Stale seek");
            host.Clock.Offset = 0;
            Tick();
            snapshot();
            host.Track = old;
            Tick();
            if (seek.Visibility == Visibility.Visible || progress.ScaleX <= 0 || host.Clock.Seconds != before)
                throw new Exception("No timeline fallback");
            Settings(true);
        }

        void CheckActions()
        {
            Settings(false);
            var peer = UIElementAutomationPeer.CreatePeerForElement(readingButton);
            var invoke = peer.GetPattern(PatternInterface.Invoke) as IInvokeProvider;
            if (invoke == null || peer.GetAutomationControlType() != AutomationControlType.Button ||
                String.IsNullOrEmpty(peer.GetName())) throw new Exception("Action accessibility");
            invoke.Invoke();
            Dispatcher.Invoke(new Action(delegate { }), System.Windows.Threading.DispatcherPriority.ContextIdle);
            if (!reading.IsVisible) throw new Exception("Automation activation");
            if (Keyboard.Modifiers == ModifierKeys.None)
            {
                var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this),
                    Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
                readingButton.RaiseEvent(press);
                if (!press.Handled || reading.IsVisible) throw new Exception("Keyboard activation");
            }
            ShowReading(false);
        }
#endif
    }
}
