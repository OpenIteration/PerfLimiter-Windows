// The message at the foot of the window, with an answer such as Undo where there is one.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PerfLimiter.Ui
{
    internal sealed class MessageBar : Border
    {
        readonly UIElement page; readonly TextBlock text = U.T("", 13.5), sign = U.Icon("\uE946", 16); readonly Button act = U.Btn("", null); Action does; IInputElement from;
        // A plain message goes by itself. One with an answer, or one somebody points at or stands on, stays until it is closed.
        readonly DispatcherTimer end = new() { Interval = TimeSpan.FromSeconds(8) };

        internal MessageBar(UIElement page)
        {
            this.page = page; var shut = U.Btn("\uE711", Leave, "BtnPlain"); shut.SetResourceReference(Control.FontFamilyProperty, "Icons"); shut.MinHeight = 28; shut.Padding = new Thickness(8, 4, 8, 4); U.Named(shut, "Close message");
            CornerRadius = new CornerRadius(6); BorderThickness = new Thickness(1); Padding = new Thickness(14, 8, 8, 8); Margin = new Thickness(24, 0, 24, 14); Visibility = Visibility.Collapsed; Child = U.Cols("Auto,*,Auto,Auto", 10, sign, text, act, shut);
            SetResourceReference(BackgroundProperty, "Raised"); SetResourceReference(BorderBrushProperty, "Line"); act.Click += (_, _) => Answer(); end.Tick += (_, _) => Over();
            GotKeyboardFocus += (_, k) => { if (k.OldFocus is Visual old && !IsAncestorOf(old)) from = k.OldFocus; };
        }
        internal void Show(string said, bool problem, string answer, Action then)
        {
            act.Content = answer; does = then; act.Visibility = answer == null ? Visibility.Collapsed : Visibility.Visible; act.ToolTip = answer == "Undo" ? "Ctrl+Z" : null;
            sign.Text = problem ? "\uE7BA" : "\uE946"; sign.SetResourceReference(TextBlock.ForegroundProperty, problem ? "Bad" : "AccentText"); Visibility = Visibility.Visible;
            text.Text = ""; U.Say(text, said + (answer == "Undo" ? " Undo, or Ctrl+Z, takes that back." : "")); end.Stop(); if (!problem && answer == null) end.Start();
        }
        /// The time of a plain message is over. While the pointer or the keyboard is on it, it stays for another turn.
        internal void Over() { if (Visibility == Visibility.Visible && (IsMouseOver || IsKeyboardFocusWithin)) return; End(); }
        /// Another page is opened: a plain message was about the page before. A problem and an answer such as Undo stay.
        internal void Left() { if (end.IsEnabled) End(); }
        internal void End() { end.Stop(); does = null; from = null; Visibility = Visibility.Collapsed; }
        // The keyboard goes back to where it was before it came here, not to the start of the window.
        void Leave() { bool here = IsKeyboardFocusWithin; var back = from; End(); if (here && !(back is UIElement { IsVisible: true, IsEnabled: true } b && b.Focus())) First(); }
        void First() => page.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        void Answer()
        {
            bool here = IsKeyboardFocusWithin; var then = does; Leave(); then?.Invoke(); if (!here) return;
            // What was done may have built the page anew. Then the focus went away with the old one.
            Dispatcher.BeginInvoke(new Action(() => { if (Keyboard.FocusedElement is not UIElement { IsVisible: true } or Window) First(); }), DispatcherPriority.Input);
        }
        /// Ctrl+Z anywhere in the window, but not while a text field has something of its own to undo.
        internal void Keys(object sender, KeyEventArgs k)
        {
            if (k.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control) return;
            if (Undo()) k.Handled = true;
        }
        internal bool Undo() { if (Visibility != Visibility.Visible || act.Content as string != "Undo" || Keyboard.FocusedElement is TextBox { CanUndo: true }) return false; Answer(); return true; }
    }
}
