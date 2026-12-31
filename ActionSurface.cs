using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace LilithMusic
{
    // The panel uses rounded theme surfaces. Give these controls the same
    // activation rules for a pointer, keyboard and Windows UI Automation.
    sealed class ActionSurface : Border
    {
        readonly Action action;
        readonly string name;
        bool armed, space;
        public Tone Idle;
        public bool Highlighted;

        public ActionSurface(Action callback, string accessibleName)
        {
            action = callback;
            name = accessibleName;
            Focusable = true;
            KeyboardNavigation.SetIsTabStop(this, true);
        }

        void Invoke()
        {
            if (IsEnabled && IsVisible && action != null) action();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;
            armed = CaptureMouse();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            e.Handled = true;
            Point point = e.GetPosition(this);
            bool fire = armed && IsMouseCaptured && new Rect(RenderSize).Contains(point);
            armed = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (fire) Invoke();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            armed = false;
            base.OnLostMouseCapture(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Keyboard.Modifiers != ModifierKeys.None || (e.Key != Key.Enter && e.Key != Key.Space)) return;
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.Enter) Invoke();
            else space = true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (!space || e.Key != Key.Space) return;
            space = false;
            e.Handled = true;
            if (IsKeyboardFocused) Invoke();
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            InvalidateVisual();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            space = false;
            base.OnLostKeyboardFocus(e);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (!IsKeyboardFocused || ActualWidth <= 6 || ActualHeight <= 6) return;
            var color = SystemParameters.HighContrast ? SystemColors.HighlightBrush :
                TryFindResource(Idle == Tone.Accent ? Tone.OnAccent : Tone.Accent) as Brush;
            dc.DrawRoundedRectangle(null, new Pen(color ?? Brushes.White, 1.6),
                new Rect(2, 2, ActualWidth - 4, ActualHeight - 4), 6, 6);
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new SurfacePeer(this);
        }

        sealed class SurfacePeer : FrameworkElementAutomationPeer, IInvokeProvider
        {
            readonly ActionSurface target;
            public SurfacePeer(ActionSurface owner) : base(owner) { target = owner; }
            protected override string GetClassNameCore() { return "Button"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Button; }
            protected override string GetNameCore()
            {
                var text = target.Child as TextBlock;
                if (!String.IsNullOrWhiteSpace(target.name)) return target.name;
                return text == null ? base.GetNameCore() : text.Text;
            }
            protected override string GetHelpTextCore() { return target.ToolTip as string ?? ""; }
            public override object GetPattern(PatternInterface pattern)
            {
                return pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);
            }
            public void Invoke()
            {
                if (!IsEnabled()) throw new ElementNotEnabledException();
                target.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(target.Invoke));
            }
        }
    }
}
