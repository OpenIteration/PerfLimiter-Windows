// Colors, window material and small building blocks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace PerfLimiter.Ui
{
    internal static class Theme
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins m);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [StructLayout(LayoutKind.Sequential)] struct Margins { internal int L, R, T, B; }
        internal static bool Dark { get; private set; } = true;
        internal static bool Moves => Visuals.Moves;
        /// Whether Windows asks for high contrast. A check can say so without changing the Windows of the PC it runs on.
        internal static Func<bool> HighContrast = () => SystemParameters.HighContrast;
        static readonly int Build = int.TryParse(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0") as string, out int b) ? b : 0;

        internal static void Load(ResourceDictionary into, string choice)
        {
            into["Icons"] = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            Paint(into, choice); Shape(into);
        }
        static ResourceDictionary styles; static bool moving;
        /// The styles of all controls. A template can't look up how long its movements take, so they are read again when movement is switched on or off.
        internal static void Shape(ResourceDictionary into)
        {
            int at = styles == null ? -1 : into.MergedDictionaries.IndexOf(styles); if (at >= 0 && moving == Moves) return; moving = Moves;
            string xaml; using (var s = new StreamReader(typeof(Theme).Assembly.GetManifestResourceStream("Theme.xaml"), Encoding.UTF8)) xaml = s.ReadToEnd().Replace("TIME", moving ? "0:0:0.16" : "0:0:0");
            styles = (ResourceDictionary)XamlReader.Parse(xaml); if (at >= 0) into.MergedDictionaries[at] = styles; else into.MergedDictionaries.Add(styles);
        }
        internal static void Paint(ResourceDictionary r, string choice)
        {
            Dark = choice == "dark" || choice != "light" && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
            void C(string key, string dark, string light) => Put(key, (Color)ColorConverter.ConvertFromString(Dark ? dark : light));
            void Put(string key, Color c) { var b = new SolidColorBrush(c); b.Freeze(); r[key] = b; }
            C("Base", "#202020", "#F3F3F3"); C("Card", "#0EFFFFFF", "#B8FFFFFF"); C("Raised", "#3A3A3A", "#FFFFFF"); C("Panel", "#2C2C2C", "#F9F9F9"); C("PanelTint", "#D82A2A2A", "#D0F9F9F9"); C("Line", "#18FFFFFF", "#17000000"); C("Control", "#10FFFFFF", "#CCFFFFFF");
            C("Hover", "#12FFFFFF", "#0C000000"); C("Chosen", "#1EFFFFFF", "#14000000"); C("Rail", "#7AFFFFFF", "#72000000"); C("Text", "#FFFFFF", "#1B1B1B"); C("Text2", "#C8C8C8", "#5A5A5A"); C("Off", "#8A8A8A", "#7A7A7A");
            C("Accent", "#EBAE58", "#E9A94B"); C("OnAccent", "#1B1204", "#1B1204"); C("AccentText", "#F0B968", "#8A4F00"); C("Cpu", "#F0B968", "#A86200"); C("Gpu", "#A9B4FF", "#4B55C9"); C("Mem", "#74D9C6", "#0C7A67"); C("Heat", "#FF9D8A", "#B4391F"); C("Good", "#7FD694", "#1A7A34"); C("Bad", "#FF9D8A", "#B4391F");
            if (!HighContrast()) return;
            foreach (string k in new[] { "Base", "Card", "Raised", "Panel", "Control" }) Put(k, SystemColors.WindowColor);
            foreach (string k in new[] { "Text", "Text2", "Line", "Rail", "AccentText", "Cpu", "Gpu", "Mem", "Heat", "Good", "Bad" }) Put(k, SystemColors.WindowTextColor);
            Put("Hover", Color.FromArgb(70, SystemColors.HighlightColor.R, SystemColors.HighlightColor.G, SystemColors.HighlightColor.B)); Put("Chosen", Color.FromArgb(110, SystemColors.HighlightColor.R, SystemColors.HighlightColor.G, SystemColors.HighlightColor.B));
            Put("Accent", SystemColors.HighlightColor); Put("OnAccent", SystemColors.HighlightTextColor); Put("Off", SystemColors.GrayTextColor);
        }

        /// Whether this Windows has a material for windows and transparency is switched on.
        internal static bool Clear => Build >= 22621 && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) is not 0;
        /// Asks Windows for a material and gives its answer: 0 is yes. A check can refuse here.
        internal static Func<IntPtr, int, int> Backdrop = (window, kind) => DwmSetWindowAttribute(window, 38, ref kind, 4);
        /// The Windows 11 material behind the window (Mica, or at Ultra Acrylic for the small panel); a plain color where Windows has none or the graphics level leaves it out.
        internal static void Dress(Window w, bool panel)
        {
            if (PresentationSource.FromVisual(w) is not HwndSource s) return;
            s.CompositionTarget.RenderMode = Visuals.Software ? RenderMode.SoftwareOnly : RenderMode.Default;      // for a window that is open already
            int dark = Dark ? 1 : 0; DwmSetWindowAttribute(s.Handle, 20, ref dark, 4);
            // Before Windows 11 the title bar takes its new color only when the frame is said to have changed. Size, place, order and focus stay.
            if (Build < 22000) SetWindowPos(s.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37);
            if (panel) { int round = 2; DwmSetWindowAttribute(s.Handle, 33, ref round, 4); }
            bool clear = false; if (Visuals.Blur && Clear) Visuals.Try(Visuals.Material, () =>
            {
                // Windows refuses with a number, not with an exception. It has to become one, or the settings would name a background that is not there.
                if (Backdrop(s.Handle, panel && Visuals.Now == Visuals.Level.Ultra ? 3 : 2) != 0) throw new InvalidOperationException("Windows refused the material.");
                var all = new Margins { L = -1, R = -1, T = -1, B = -1 }; if (DwmExtendFrameIntoClientArea(s.Handle, ref all) != 0) throw new InvalidOperationException("Windows refused the frame."); s.CompositionTarget.BackgroundColor = Colors.Transparent; if (panel) w.SetResourceReference(Control.BackgroundProperty, "PanelTint"); else w.Background = Brushes.Transparent; clear = true;
            });
            if (clear) return;
            // The window may have had a material until now: it is taken away again.
            if (Build >= 22621) { int none = 1; DwmSetWindowAttribute(s.Handle, 38, ref none, 4); var no = new Margins(); DwmExtendFrameIntoClientArea(s.Handle, ref no); }
            string plain = panel ? "Panel" : "Base"; s.CompositionTarget.BackgroundColor = ((SolidColorBrush)w.FindResource(plain)).Color; w.SetResourceReference(Control.BackgroundProperty, plain);
        }
    }

    internal static class U
    {
        internal static TextBlock T(string text, double size = 14, string brush = "Text", bool bold = false)
        {
            var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush); return t;
        }
        internal static TextBlock Icon(string glyph, double size = 16, string brush = "Text")
        { var t = T(glyph, size, brush); t.SetResourceReference(TextBlock.FontFamilyProperty, "Icons"); t.TextWrapping = TextWrapping.NoWrap; AutomationProperties.SetIsOffscreenBehavior(t, IsOffscreenBehavior.Offscreen); return t; }
        internal static Border Card(UIElement inside, double pad = 16)
        { var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(pad), Child = inside }; b.SetResourceReference(Border.BackgroundProperty, "Card"); b.SetResourceReference(Border.BorderBrushProperty, "Line"); return b; }
        internal static StackPanel V(double gap, params UIElement[] all) => Stack(Orientation.Vertical, gap, all);
        internal static StackPanel H(double gap, params UIElement[] all) => Stack(Orientation.Horizontal, gap, all);
        static StackPanel Stack(Orientation o, double gap, UIElement[] all)
        {
            var p = new StackPanel { Orientation = o };
            foreach (var e in all) { if (p.Children.Count > 0 && e is FrameworkElement f && f.Margin == default) f.Margin = o == Orientation.Vertical ? new Thickness(0, gap, 0, 0) : new Thickness(gap, 0, 0, 0); p.Children.Add(e); }
            return p;
        }
        /// "*,Auto,120": one element per column.
        internal static Grid Cols(string widths, double gap, params UIElement[] all)
        {
            var g = new Grid(); var c = new GridLengthConverter(); int i = 0;
            foreach (string w in widths.Split(',')) g.ColumnDefinitions.Add(new ColumnDefinition { Width = (GridLength)c.ConvertFromInvariantString(w) });
            foreach (var e in all) { Grid.SetColumn(e, i); if (i > 0 && e is FrameworkElement f && f.Margin == default) f.Margin = new Thickness(gap, 0, 0, 0); g.Children.Add(e); i++; }
            return g;
        }
        internal static T Styled<T>(T e, string style) where T : FrameworkElement { e.SetResourceReference(FrameworkElement.StyleProperty, style); return e; }
        internal static T Named<T>(T e, string name) where T : DependencyObject { AutomationProperties.SetName(e, name); return e; }
        /// Has a screen reader read this text, or its name if it has one, although nobody sees it.
        internal static void Speak(TextBlock t) => Announce(t);
        /// A text that changes while the page is open. Screen readers say the new one; a live setting alone tells them nothing.
        internal static void Say(TextBlock t, string text)
        {
            if (t.Text == text) return; t.Text = text; AutomationProperties.SetLiveSetting(t, AutomationLiveSetting.Polite);
            if (text.Length > 0) Announce(t);
        }
        internal static Button Btn(string text, Action click, string style = "Btn") { var b = Styled(new Button { Content = text }, style); if (click != null) b.Click += (_, _) => click(); return b; }
        internal static CheckBox Toggle(string title, string detail, bool on, Action<bool> set)
        {
            var c = Styled(new CheckBox { Content = detail == null ? T(title) : V(2, T(title), T(detail, 12.5, "Text2")), IsChecked = on }, "Toggle"); Named(c, title);
            c.Click += (_, _) => set(c.IsChecked == true); return c;
        }
        internal static Border Segments(string name, IEnumerable<(string Text, bool On, Action Pick)> all)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };      // no GroupName: buttons beside each other are a group already, and WPF never forgets a name
            foreach (var s in all) { var r = Styled(new RadioButton { Content = s.Text, IsChecked = s.On }, "Seg"); var pick = s.Pick; r.Checked += (_, _) => pick(); p.Children.Add(r); }
            var b = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(2), Child = p, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }; b.SetResourceReference(Border.BackgroundProperty, "Control"); return Named(b, name);
        }
        internal static Slider Slide(string name, double min, double max, double value, double step, Action<double> moved)
        {
            var s = Styled(new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 5, TickFrequency = step, IsSnapToTickEnabled = true, Value = value }, "Slide");
            s.ValueChanged += (_, e) => moved(e.NewValue); return Named(s, name);
        }
        /// A screen reader says this text by itself. Being marked as a live region is not enough: WPF raises no event for it.
        internal static void Say(TextBlock t) { if (t.IsVisible && t.Text.Length > 0) Announce(t); }
        /// A check listens here, where no screen reader runs.
        internal static Action<TextBlock> Announce = t => { if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) UIElementAutomationPeer.CreatePeerForElement(t)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged); };
        /// The number in a typed text, held inside the range; a unit after it is left out. NaN: that is not a whole number, or it is percent where watts are asked for.
        internal static double Typed(string text, double min, double max, bool watts = false) =>
            int.TryParse((text ?? "").Trim().TrimEnd(watts ? new[] { 'W', 'w' } : new[] { '%', 'W', 'w' }).Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) ? Math.Max(min, Math.Min(max, n)) : double.NaN;
        /// A word in an empty field that says what it is for. It goes away with the first letter.
        internal static Grid Hinted(TextBox box, string text)
        {
            var hint = T(text, 14, "Text2"); hint.Margin = new Thickness(11, 0, 0, 1); hint.IsHitTestVisible = false; hint.TextWrapping = TextWrapping.NoWrap; var all = new Grid { Children = { box, hint }, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            void Look() => hint.Visibility = box.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; box.TextChanged += (_, _) => Look(); Look(); return all;
        }
        /// A slider with a box beside it, for typing the number instead of dragging. Both always show the same value.
        internal static Grid WithBox(Slider s, string name, bool watts = false)
        {
            var box = Styled(new TextBox { Width = 64, MaxLength = 5, Text = s.Value.ToString("0") }, "Field"); Named(box, name);
            s.ValueChanged += (_, e) => { if (Typed(box.Text, double.MinValue, double.MaxValue) != Math.Round(e.NewValue)) box.Text = e.NewValue.ToString("0"); };
            // While typing, a number is taken as soon as it is inside the range: "5" on the way to "55" is left alone.
            box.TextChanged += (_, _) => { double v = Typed(box.Text, double.MinValue, double.MaxValue, watts); if (v >= s.Minimum && v <= s.Maximum) s.Value = v; };
            void Settle() { double v = Typed(box.Text, s.Minimum, s.Maximum, watts); if (!double.IsNaN(v)) s.Value = v; box.Text = s.Value.ToString("0"); }
            box.LostKeyboardFocus += (_, _) => Settle(); box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Settle(); };
            return Cols("*,Auto", 10, s, box);
        }
        internal static string Gb(long bytes) => bytes < 0 ? "–" : bytes >= 1L << 30 ? (bytes / 1073741824.0).ToString("0.0") + " GB" : (bytes >> 20).ToString("N0") + " MB";
        internal static string N(double v, string unit, string format = "0") => double.IsNaN(v) ? "–" : v.ToString(format) + unit;
    }
}
