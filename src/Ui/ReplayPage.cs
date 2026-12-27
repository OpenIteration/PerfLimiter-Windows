// The page "Replay": the past hour on one time axis, a time cursor to drag through it, and what changed between two moments.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PerfLimiter.Ui
{
    /// It is given a way to take a picture of the readings and nothing else. So nothing on it can reach a setting.
    internal sealed class ReplayPage
    {
        readonly Func<Replay.Past> take; bool table; string answer; Lanes lanes; ListBox list; Action live = () => { }, show = () => { }, age = () => { }, view = () => { };
        /// Where the person is. It is kept while the window is open, so that a look at another page loses nothing.
        internal readonly Replay.Session Session = new();
        internal ReplayPage(Func<Replay.Past> take) { this.take = take; }

        internal static Replay.Past Take(Engine e)
        {
            var r = e.Now; return Replay.Past.Make(r.At, r.Taken, new[]
            {
                Replay.Lane.Of(e.Cpu, "CPU", "%", "Cpu", 100, 5), Replay.Lane.Of(e.Gpu, "Graphics", "%", "Gpu", 100, 5), Replay.Lane.Of(e.Memory, "Memory", "%", "Mem", 100, 2),
                Replay.Lane.Of(e.ChipHeat, "Graphics temperature", " °C", "Heat", 110, 3), Replay.Lane.Of(e.ZoneHeat, "PC temperature (firmware)", " °C", "Heat", 110, 3), Replay.Lane.Of(e.Power, "CPU power", " W", "Cpu", 0, 2),
            }, e.Past.Get(), e.Cpu.Marks());
        }

        /// Called after each reading while the page can be seen. A past moment stands still; only how long ago it was moves on.
        internal void Refresh() { if (Session.Live) { Session.Feed(take()); show(); } else age(); }

        /// Shows the graphs or the table.
        internal void Show(bool asTable) { table = asTable; view(); show(); }

        /// Which time this is, and the way back. It stands above the part of the page that scrolls.
        internal Border Banner { get; private set; }
        /// The page as the window shows it: the banner never scrolls away, and the keys work wherever the focus is.
        internal UIElement Frame(ScrollViewer view)
        {
            var all = new DockPanel(); DockPanel.SetDock(Banner, Dock.Top); all.Children.Add(Banner); all.Children.Add(view); Banner.MaxWidth = 980; Banner.Margin = new Thickness(24, 14, 24, 0); var graph = lanes;
            // As wide as the cards below it, also beside a scroll bar.
            view.ScrollChanged += (_, _) => { var m = new Thickness(24, 14, 24 + Math.Max(0, Math.Round(view.ActualWidth - view.ViewportWidth)), 0); if (Banner.Margin != m) Banner.Margin = m; graph.Room = view.ViewportHeight; };
            all.PreviewKeyDown += (_, k) => Keys(k); return all;
        }
        void Keys(KeyEventArgs e)
        {
            var held = Keyboard.Modifiers; if (Session.Past == null) return;
            switch (e.Key)
            {
                case Key.Escape when held == ModifierKeys.None && !Session.Live: if (!e.IsRepeat) live(); break;
                case Key.A when held == ModifierKeys.None: Pin(true); show(); break;
                case Key.B when held == ModifierKeys.None: Pin(false); show(); break;
                case Key.Left when held == ModifierKeys.Control: Step(-1); show(); break;
                case Key.Right when held == ModifierKeys.Control: Step(1); show(); break;
                default: return;
            }
            e.Handled = true;
        }
        void Step(int way) { answer = Session.Step(way) ? null : way < 0 ? "There is no earlier event." : "There is no later event."; }
        void Pin(bool a) { if (a) Session.PinA(); else Session.PinB(); answer = Session.Past == null ? null : (a ? "A" : "B") + " is pinned at " + Session.Past.Clock(Session.At) + "."; }

        internal (UIElement Head, UIElement[] Body) Build()
        {
            var s = Session; if (s.Live) s.Resume(take());
            (string, double)[] spans = { ("2 minutes", 120), ("10 minutes", 600), ("1 hour", 3600) };
            var range = U.Segments("Time shown", spans.Select(x => (x.Item1, s.Shown == x.Item2, (Action)(() => { s.Zoom(x.Item2); show(); }))));

            // The replay banner has another color, other words and a way out.
            var state = U.T("", 17, "Good", true); var moment = U.T("", 13.5, "Text2"); var back = U.Btn("Back to live", null); back.SetResourceReference(Control.BackgroundProperty, "Raised"); back.VerticalAlignment = VerticalAlignment.Center; back.ToolTip = "Esc";
            var banner = Banner = U.Card(U.Cols("*,Auto", 12, U.V(1, state, moment), back), 14);
            var happened = U.T("", 13.5, "Text2"); AutomationProperties.SetLiveSetting(happened, AutomationLiveSetting.Polite); answer = null;

            list = Rows(); var head = new ContentControl { Focusable = false }; var body = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8), Padding = new Thickness(12) }; body.SetResourceReference(Border.BackgroundProperty, "Card");
            // The button that ends the replay disappears with it: the focus goes on to the graphs.
            live = () => { bool had = back.IsKeyboardFocused; s.Resume(take()); answer = null; show(); if (!had) return; if (table) list.Focus(); else lanes.Take(); };
            lanes = new Lanes(s, () => { answer = null; show(); }); back.Click += (_, _) => live();
            var text = U.V(4, head, list); view = () => body.Child = table ? text : lanes; view();

            Button Do(string label, string spoken, Action what, string keys = null) { var b = U.Btn(label, () => { answer = null; what(); show(); }); U.Named(b, spoken); b.ToolTip = keys; b.Margin = new Thickness(0, 0, 8, 8); return b; }
            var tools = new WrapPanel();
            tools.Children.Add(Do("Previous event", "Previous event", () => Step(-1), "Ctrl+Left arrow"));
            tools.Children.Add(Do("Next event", "Next event", () => Step(1), "Ctrl+Right arrow"));
            tools.Children.Add(Do("Pin A", "Pin this moment as A", () => Pin(true), "Key A")); tools.Children.Add(Do("Pin B", "Pin this moment as B", () => Pin(false), "Key B")); tools.Children.Add(Do("Remove pins", "Remove both pins", s.Unpin));
            var kind = U.Segments("Shown as", new (string, bool, Action)[] { ("Graph", !table, () => Show(false)), ("Table", table, () => Show(true)) }); kind.Margin = new Thickness(0, 0, 0, 8); tools.Children.Add(kind);

            // Two moments side by side, and the time between them against the time before.
            var moments = new Border(); var changed = new ContentControl { Focusable = false }; string built = null;
            var quick = new WrapPanel { Margin = new Thickness(0, 12, 0, -8) }; quick.Children.Add(Do("Compare the minute up to here", "Compare the minute up to this moment with the minute before", () => s.UpToHere(60))); quick.Children.Add(Do("Compare the 5 minutes up to here", "Compare the 5 minutes up to this moment with the 5 minutes before", () => s.UpToHere(300)));
            var foot = U.T("", 12.5, "Text2"); bool? was = null;

            age = () =>
            {
                var p = s.Past; double ago = p.Now - s.At + Math.Max(0, (DateTime.UtcNow - p.Taken).TotalSeconds);
                string now = s.Live ? p.Clock(s.At) + (table ? ". Choose a row to look back." : ". Drag across the graphs, or use the arrow keys, to look back.") : $"{p.Clock(s.At)}, {Replay.Ago(Math.Max(2, ago))}. Recorded readings. Nothing here changes a setting."; if (moment.Text != now) moment.Text = now;
            };
            show = () =>
            {
                var p = s.Past; age();
                if (was != s.Live)
                {
                    was = s.Live; state.Text = s.Live ? "Live" : "Replay, the past"; back.Visibility = s.Live ? Visibility.Hidden : Visibility.Visible;
                    banner.SetResourceReference(Border.BackgroundProperty, s.Live ? "Card" : "Accent"); state.SetResourceReference(TextBlock.ForegroundProperty, s.Live ? "Good" : "OnAccent"); moment.SetResourceReference(TextBlock.ForegroundProperty, s.Live ? "Text2" : "OnAccent");
                    body.SetResourceReference(Border.BorderBrushProperty, s.Live ? "Line" : "Accent");
                }
                var here = s.Here; string said = answer ?? (here.Count > 0 ? p.Clock(s.At) + "  " + string.Join(". ", here.Select(h => h.Text)) + "." : p.Events.Count == 0 ? "No events so far: no change of a limit, a profile, a sensor or the power source." : p.Events.Count == 1 ? "1 event in the recorded time. Next event and Previous event go to it." : p.Events.Count + " events" + (s.Moments < p.Events.Count ? $" at {s.Moments} moments" : "") + " in the recorded time. Step from one to the next.");
                if (happened.Text != said) { happened.Text = said; if (!s.Live || answer != null) U.Speak(happened); }
                if (table) { head.Content = Heads(p, s); Fill(list, p, s); } else lanes.Update();
                string note = "Kept for one hour, in memory only: the last two minutes in detail, before that averages of about 10 seconds. Fan speeds and battery power are not part of it." + (p.Missing.Count > 0 ? " Not reported on this PC: " + string.Join(", ", p.Missing) + "." : ""); if (foot.Text != note) foot.Text = note;
                var c = s.A is { } a && s.B is { } b ? Replay.Compare(p, a, b) : null; string key = Built(p, s, c); if (key == built) return; built = key;
                moments.Child = s.A == null && s.B == null ? null : Pins(p, s); moments.Visibility = moments.Child == null ? Visibility.Collapsed : Visibility.Visible; changed.Content = Changed(p, c);
            };
            list.SelectionChanged += (_, _) => { if (!filling && list.SelectedItem is ListBoxItem { Tag: Replay.Line l }) { answer = null; s.Move(l.At); show(); } };
            var what = U.Card(U.V(0, U.T("What changed?", 15, "Text", true), changed, quick)); show();
            return (range, new UIElement[] { U.V(0, tools, happened), body, moments, what, foot });
        }

        // ---- the same as the graphs, as a table
        bool filling;
        static ListBox Rows()
        {
            var l = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, MaxHeight = 400 }; ScrollViewer.SetHorizontalScrollBarVisibility(l, ScrollBarVisibility.Disabled); U.Named(l, "Readings over time, the newest first. Choosing a row goes to that moment.");
            // At its end the list lets the page scroll on.
            l.PreviewMouseWheel += (_, e) =>
            {
                if (Inner(l) is not { } v || !(e.Delta > 0 ? v.VerticalOffset <= 0 : v.VerticalOffset >= v.ScrollableHeight) || VisualTreeHelper.GetParent(l) is not UIElement up) return;
                e.Handled = true; up.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = l });
            };
            return l;
        }
        static ScrollViewer Inner(DependencyObject o)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if ((c as ScrollViewer ?? Inner(c)) is { } v) return v; }
            return null;
        }
        static Grid Cells(string first, IEnumerable<string> cells, string last, double size, string brush, bool bold)
        {
            var all = cells.ToList(); return U.Cols("76" + string.Concat(all.Select(_ => ",*")) + ",1.2*", 8, new[] { first }.Concat(all).Select(x => (UIElement)U.T(x, size, brush, bold)).Concat(new[] { U.T(last, 12.5, "Text2") }).ToArray());
        }
        static UIElement Heads(Replay.Past p, Replay.Session s)
        {
            var names = Cells("Time", p.Lanes.Select(l => l.Name), "Kind of value", 12.5, "Text2", false); names.Margin = new Thickness(8, 0, 26, 0);
            // Under each value at the cursor stands what it is: how old, an average or not, and from which sensor.
            var found = p.Lanes.Select(l => l.At(s.At)).ToList(); var here = Cells(p.Clock(s.At), found.Select((f, i) => f.Any ? p.Lanes[i].Say(f.Value) : "–"), "At the cursor", 14, "AccentText", true); var about = Cells("", found.Select(Replay.About), "", 11.5, "Text2", false);
            var row = new Border { CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 6, 0, 2), Padding = new Thickness(8, 6, 26, 6), Child = U.V(1, here, about) }; row.SetResourceReference(Border.BackgroundProperty, "Chosen"); U.Named(row, "The time cursor"); return U.V(0, names, row);
        }
        void Fill(ListBox list, Replay.Past p, Replay.Session s)
        {
            filling = true;
            try
            {
                var want = p.Table(s.Start, s.End, s.Shown / 60); var names = want.Select(l => Spoken(l, p)).ToList(); var keep = new HashSet<string>(names);
                // Rows that stay are left alone, so that the place in the list and the keyboard focus stay too.
                for (int i = list.Items.Count - 1; i >= 0; i--) if (!keep.Contains(NameOf(list.Items[i]))) list.Items.RemoveAt(i);
                for (int i = 0; i < want.Count; i++)
                {
                    if (i < list.Items.Count && NameOf(list.Items[i]) == names[i]) continue; var l = want[i]; var row = Cells(l.Clock, l.Cells, l.Kind, 13.5, "Text", false);
                    var item = U.Styled(new ListBoxItem { Tag = l, Content = l.Event == null ? row : U.V(2, row, U.T(l.Event + ".", 12.5, "AccentText")) }, "AppItem"); list.Items.Insert(i, U.Named(item, names[i]));
                }
                while (list.Items.Count > want.Count) list.Items.RemoveAt(list.Items.Count - 1);
                list.SelectedItem = s.Live ? null : list.Items.Cast<ListBoxItem>().FirstOrDefault(i => Math.Abs(((Replay.Line)i.Tag).At - s.At) < .02); if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            }
            finally { filling = false; }
        }
        static string NameOf(object item) => AutomationProperties.GetName((ListBoxItem)item);
        static string Spoken(Replay.Line l, Replay.Past p) => l.Clock + ", " + string.Join(", ", p.Lanes.Select((x, i) => x.Name + " " + l.Cells[i])) + ", " + l.Kind + (l.Event == null ? "" : ". " + l.Event);

        // ---- two moments, and what changed
        static string Built(Replay.Past p, Replay.Session s, Replay.Comparison c)
        {
            string At(double? t) => t is { } x ? p.Clock(x) + string.Join(",", p.Lanes.Select(l => l.Name + l.Say(l.At(x) is { Any: true } f ? f.Value : double.NaN))) : "-"; string key = At(s.A) + "|" + At(s.B); if (c == null) return key;
            return key + c.Problem + string.Join("|", c.Rows.Select(r => Value(r.Lane, r.Before) + Value(r.Lane, r.During) + r.Text)) + string.Join("|", c.Earlier.Concat(c.During).Select(h => h.At.ToString(CultureInfo.InvariantCulture) + h.Text));
        }
        static UIElement Pins(Replay.Past p, Replay.Session s)
        {
            Grid Row(string a, string b, string c, string brush) { var g = U.Cols("170,*,*", 12, U.T(a, 13.5, "Text2"), U.T(b, 13.5, brush), U.T(c, 13.5, brush)); g.Margin = new Thickness(0, 6, 0, 0); return g; }
            string Of(Replay.Lane l, double? t) => t is { } x ? Replay.Full(l, l.At(x)) : "–";
            var v = U.V(0, U.T("Two moments", 15, "Text", true), Row("", s.A is { } a ? "A  " + p.Clock(a) : "A is not pinned", s.B is { } b ? "B  " + p.Clock(b) : "B is not pinned", "AccentText"));
            foreach (var l in p.Lanes) v.Children.Add(Row(l.Name, Of(l, s.A), Of(l, s.B), "Text")); return U.Card(v);
        }
        static string Value(Replay.Lane l, Replay.Part p) => p.Count == 0 ? "–" : l.Say(p.Mean) + (p.High - p.Low >= .5 ? "\n" + l.Say(p.Low) + " to " + l.Say(p.High) : "");
        /// Goes to a moment from further down the page, and to the graphs or the table that show it.
        void Visit(double at)
        {
            answer = null; Session.Move(at); show(); if (!table) { lanes.Take(); lanes.BringIntoView(); return; }
            list.BringIntoView(); if (list.SelectedItem is ListBoxItem i) i.Focus(); else list.Focus();
        }
        UIElement Changed(Replay.Past p, Replay.Comparison c)
        {
            var v = U.V(0); void Put(FrameworkElement x, double above) { x.Margin = new Thickness(0, above, 0, 0); v.Children.Add(x); }
            if (c == null) { Put(U.T("Choose a span of time: pin A and B, or hold Shift and drag across the graphs. It is compared with the same length of time just before it.", 13.5, "Text2"), 4); return v; }
            string length = Replay.Long(c.To - c.From); Put(U.T($"{p.Clock(c.From)} to {p.Clock(c.To)}, compared with the {length} just before.", 13.5, "Text2"), 4);
            if (c.Problem != null) { Put(U.T(c.Problem, 13.5), 8); return v; }
            Put(U.T(c.Summary, 14, "Text", true), 10);
            Grid Row(string a, string b, string d, string e, string brush) { var g = U.Cols("1.3*,*,*,1.6*", 12, U.T(a, 13.5, "Text2"), U.T(b, 13.5, brush), U.T(d, 13.5, brush), U.T(e, 13.5, brush)); foreach (FrameworkElement x in g.Children) x.VerticalAlignment = VerticalAlignment.Top; return g; }
            Put(Row("Average, lowest to highest", "Before", "In this time", "Difference", "Text2"), 10);
            string Partly(Replay.Part x) => x.Count > 0 && x.Seconds < .9 * (c.To - c.From) ? $"read {100 * x.Seconds / (c.To - c.From):0}% of the time" : null;
            foreach (var r in c.Rows) Put(Row(r.Lane.Name, string.Join("\n", new[] { Value(r.Lane, r.Before), Partly(r.Before) }.Where(x => x != null)), string.Join("\n", new[] { Value(r.Lane, r.During), Partly(r.During) }.Where(x => x != null)), r.Text, "Text"), 8);
            void Events(string title, List<Replay.Happening> l)
            {
                if (l.Count == 0) return; Put(U.T(title, 14, "Text", true), 14); const int most = 8;
                foreach (var h in l.Take(most))
                {
                    var t = U.T(p.Clock(h.At) + "  " + h.Text, 13.5); var b = U.Btn("", () => Visit(h.At), "BtnPlain"); b.Content = t; b.HorizontalAlignment = HorizontalAlignment.Left; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(8, 4, 8, 4); b.MinHeight = 28;
                    U.Named(b, "Go to " + p.Clock(h.At) + ", " + h.Text); Put(b, 2); b.Margin = new Thickness(-8, 2, 0, 0);
                }
                if (l.Count > most) Put(U.T($"and {l.Count - most} more, in the table", 12.5, "Text2"), 2);
            }
            Events("Events in this time", c.During); Events("Events just before", c.Earlier);
            Put(U.T(c.During.Count + c.Earlier.Count == 0 ? "PerfLimiter noted no change of a limit, a profile, a sensor or the power source in this time or just before. What else happened on the PC is not recorded." : Replay.Coincidence, 12.5, "Text2"), 12);
            if (c.Rows.Any(r => r.Before.Averaged || r.During.Averaged)) Put(U.T("Part of this time is kept as averages of about 10 seconds, so short peaks look lower than they were.", 12.5, "Text2"), 4);
            return v;
        }
    }

    // All readings on one time axis, with one time cursor through them. The lines are worked out once for each picture; moving the cursor only draws them again.
    internal sealed class Lanes : FrameworkElement
    {
        // From the top: the clock, the pins and events, the lanes. The clock stands above, where it can be seen first.
        const double Gutter = 176, Axis = 22, Strip = 48, Low = 50, High = 80, Above = 138;      // Above: the title and the buttons that stand over the graphs
        readonly Replay.Session s; readonly Action moved; bool quiet; double room = double.PositiveInfinity, sweep = double.NaN; string spoken = "";
        Replay.Past drawn; double drawnStart, drawnEnd, drawnWidth, drawnRow; readonly List<(Geometry Line, Geometry Under, List<Point> Dots)> shapes = new();
        // Drawn again when the colors change, also while a past moment stands still.
        static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Lanes), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        internal Lanes(Replay.Session session, Action moved)
        {
            s = session; this.moved = moved; RequestBringIntoView += (_, e) => e.Handled |= quiet; Focusable = true; Cursor = Cursors.SizeWE; ClipToBounds = false; SetResourceReference(FocusVisualStyleProperty, "Focus"); SetResourceReference(InkProperty, "Text");
            U.Named(this, "Time cursor over the past hour. The arrow keys move it, Control and an arrow key go to the next event, A and B pin a moment, Escape goes back to live.");
        }
        /// Takes the keyboard focus and leaves the page where it is: a click must not make the graphs jump.
        internal void Take() { quiet = true; try { Focus(); } finally { quiet = false; } }
        /// How much of the page can be seen at once. In a low window the lanes get lower, so that all of them fit.
        internal double Room { set { if (room == value) return; room = value; InvalidateMeasure(); InvalidateVisual(); } }
        double Row => Math.Max(Low, Math.Min(High, Math.Floor((room - Above - 28 - Strip - 4) / Math.Max(1, s.Past?.Lanes.Count ?? 1))));
        /// The time and every reading at the cursor, with its age and where it came from.
        internal string Spoken => s.Past is not { } p ? "" : (s.Live ? "Live, " : "Replay, ") + p.Clock(s.At) + string.Concat(p.Lanes.Select(l => ", " + l.Name + " " + Replay.Full(l, l.At(s.At))));
        internal void Update()
        {
            InvalidateMeasure(); InvalidateVisual(); string now = Spoken, before = spoken; spoken = now;
            // A screen reader hears the moment the person moved to, not every new reading.
            if (!s.Live && now != before && AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged)) UIElementAutomationPeer.CreatePeerForElement(this)?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, now);
        }
        protected override Size MeasureOverride(Size room) => new(double.IsInfinity(room.Width) ? 640 : room.Width, Strip + Row * Math.Max(1, s.Past?.Lanes.Count ?? 1) + 4);

        double Wide => Math.Max(1, ActualWidth - Gutter - 8);
        double X(double t) => Gutter + (t - s.Start) / s.Shown * Wide;
        double TimeAt(double x) => Math.Max(s.Start, Math.Min(s.End, s.Start + (x - Gutter) / Wide * s.Shown));

        // ---- mouse and keys
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Take(); var at = e.GetPosition(this); e.Handled = true; if (at.X < Gutter - 8 || s.Past == null || !CaptureMouse()) return; double t = TimeAt(at.X);
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { sweep = t; s.Between(t, t); }
            else s.Move(at.Y < Strip && s.Past.Events.OrderBy(h => Math.Abs(X(h.At) - at.X)).FirstOrDefault() is { } near && Math.Abs(X(near.At) - at.X) < 9 ? near.At : t);
            moved();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!IsMouseCaptured) return; double t = TimeAt(e.GetPosition(this).X); if (t == s.At) return;
            if (double.IsNaN(sweep)) s.Move(t); else s.Between(sweep, t); moved();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) ReleaseMouseCapture(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { sweep = double.NaN; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (s.Past == null || Keyboard.Modifiers != ModifierKeys.None) return;      // the other keys belong to the whole page
            switch (e.Key)
            {
                case Key.Left: s.Move(s.At - s.Shown / 120); break;
                case Key.Right: s.Move(s.At + s.Shown / 120); break;
                case Key.PageDown: s.Move(s.At - s.Shown / 12); break;
                case Key.PageUp: s.Move(s.At + s.Shown / 12); break;
                case Key.Home: s.Move(s.Past.First); break;
                case Key.End: s.Move(s.Past.Now); break;
                default: return;
            }
            e.Handled = true; moved();
        }

        // ---- drawing
        static readonly Typeface plain = new("Segoe UI"), strong = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        FormattedText Words(string text, double size, string brush, Typeface face = null) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face ?? plain, size, (Brush)FindResource(brush), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        static double TopOf(Replay.Lane l) => l.Top > 0 ? l.Top : Math.Max(10, Math.Ceiling(l.Runs.SelectMany(r => r.Spots).Select(x => x.Value).DefaultIfEmpty(0).Max() * 1.15 / 10) * 10);
        void Shape()
        {
            if (drawn == s.Past && drawnStart == s.Start && drawnEnd == s.End && drawnWidth == ActualWidth && drawnRow == Row) return;
            drawn = s.Past; drawnStart = s.Start; drawnEnd = s.End; drawnWidth = ActualWidth; drawnRow = Row; shapes.Clear();
            foreach (var lane in drawn.Lanes)
            {
                double top = TopOf(lane), foot = Row - 16; var line = new StreamGeometry(); var under = new StreamGeometry(); var dots = new List<Point>();
                Point At(Replay.Spot p) => new(X(p.At), foot - 1 - Math.Min(1, Math.Max(0, p.Value / top)) * (foot - 6));
                using (var a = line.Open()) using (var b = under.Open()) foreach (var run in lane.Runs)
                {
                    if (run.Last.At < drawnStart || run.First.At > drawnEnd) continue;
                    // One reading beyond each edge, so that the line reaches the edge.
                    int from = Math.Max(0, run.Spots.FindIndex(p => p.At >= drawnStart) - 1), to = run.Spots.FindIndex(p => p.At > drawnEnd); if (to < 0) to = run.Spots.Count - 1;
                    var all = run.Spots.GetRange(from, to - from + 1).Select(At).ToList(); if (all.Count == 1) { dots.Add(all[0]); continue; }
                    a.BeginFigure(all[0], false, false); a.PolyLineTo(all.Skip(1).ToList(), true, true);
                    b.BeginFigure(new Point(all[0].X, foot), true, true); b.PolyLineTo(all, false, false); b.LineTo(new Point(all[all.Count - 1].X, foot), false, false);
                }
                line.Freeze(); under.Freeze(); shapes.Add((line, under, dots));
            }
        }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < Gutter + 40 || h < Strip) return; d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (s.Past is not { Lanes.Count: > 0 } p) { d.DrawText(Words("No readings yet. They appear here as they come in.", 13.5, "Text2"), new Point(0, Strip)); return; }
            Shape(); double left = Gutter, right = Gutter + Wide, bottom = Strip + Row * p.Lanes.Count, low = Row; var tone = ((SolidColorBrush)FindResource("Text2")).Color; Brush Tint(byte a) { var b = new SolidColorBrush(Color.FromArgb(a, tone.R, tone.G, tone.B)); b.Freeze(); return b; }
            var quiet = new Pen((Brush)FindResource("Line"), 1); var dashed = new Pen((Brush)FindResource("Text2"), 1) { DashStyle = new DashStyle(new double[] { 2, 4 }, 0) }; var pin = new Pen((Brush)FindResource("AccentText"), 1.5) { DashStyle = DashStyles.Dash };
            void Band(double from, double to, Brush fill) { double a = Math.Max(left, X(from)), b = Math.Min(right, X(to)); if (b > a) d.DrawRectangle(fill, null, new Rect(a, Strip, b - a, bottom - Strip)); }
            // The chosen time is tinted, and the time it is compared with a little less.
            if (s.A is { } pa && s.B is { } pb) { double from = Math.Min(pa, pb), to = Math.Max(pa, pb); Band(from, to, Tint(46)); Band(Math.Max(p.First, from - (to - from)), from, Tint(20)); }
            for (int i = 0; i < p.Lanes.Count; i++)
            {
                var lane = p.Lanes[i]; double y = Strip + low * i, foot = y + low - 16; var ink = (Brush)FindResource(lane.Brush); var c = ((SolidColorBrush)ink).Color; var now = lane.At(s.At);
                d.DrawText(Words(lane.Name, 12.5, "Text2"), new Point(0, y)); var value = Words(now.Any ? lane.Say(now.Value) : "–", 18, lane.Brush, strong); d.DrawText(value, new Point(0, y + 15));
                // What the value is stands under it, or beside it where the lanes are low.
                bool beside = low < 58; double from = beside ? value.Width + 8 : 0; var about = Words(Replay.About(now), 11.5, "Text2"); about.MaxTextWidth = Math.Max(20, Gutter - 14 - from); about.MaxLineCount = low < 74 ? 1 : 2; about.Trimming = TextTrimming.CharacterEllipsis; d.DrawText(about, new Point(from, y + (beside ? 23 : 40)));
                var top = Words(lane.Say(TopOf(lane)), 11, "Text2"); d.DrawText(top, new Point(left - 6 - top.Width, Math.Max(y - 4, y + 5 - top.Height / 2)));      // what the upper line stands for; the lower one is 0
                d.DrawLine(quiet, new Point(left, Math.Round(foot) + .5), new Point(right, Math.Round(foot) + .5)); d.DrawLine(quiet, new Point(left, Math.Round(y + 5) + .5), new Point(right, Math.Round(y + 5) + .5));
                // Where nothing was read, a dotted line says so. The curve itself stays open there.
                double read = p.First; void Unread(double to) { double a = Math.Max(left, X(read)), b = Math.Min(right, X(to)); if (b - a > 3) d.DrawLine(dashed, new Point(a, foot - 3.5), new Point(b, foot - 3.5)); }
                foreach (var run in lane.Runs) { Unread(run.First.From); read = run.Last.At; } Unread(p.Now);
                d.PushClip(new RectangleGeometry(new Rect(left, y, right - left, low))); d.PushTransform(new TranslateTransform(0, y));
                var fill = new LinearGradientBrush(Color.FromArgb(56, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90); d.DrawGeometry(fill, null, shapes[i].Under); d.DrawGeometry(null, new Pen(ink, 1.8) { LineJoin = PenLineJoin.Round }, shapes[i].Line); foreach (var dot in shapes[i].Dots) d.DrawEllipse(ink, null, dot, 1.8, 1.8);
                d.Pop(); d.Pop();
                // The dot marks the reading whose value stands on the left; it can be a little older than the cursor.
                if (now.Any && X(s.At - now.Age) is var x && x >= left - 1) d.DrawEllipse(ink, new Pen((Brush)FindResource("Raised"), 1.5), new Point(x, foot - 1 - Math.Min(1, Math.Max(0, now.Value / TopOf(lane))) * (low - 22)), 4, 4);
            }
            // Events stand above the lanes: a diamond for a moment, a bar for something that lasted.
            var mark = (Brush)FindResource("AccentText");
            foreach (var e in p.Events)
            {
                double a = Math.Max(left, X(Math.Max(e.At, p.First))), b = Math.Min(right, X(e.To)); if (X(e.To) < left || X(e.At) > right) continue;
                if (b - a > 8) d.DrawRoundedRectangle(mark, null, new Rect(a, Strip - 8, b - a, 4), 2, 2); d.PushTransform(new RotateTransform(45, a, Strip - 6)); d.DrawRectangle(mark, null, new Rect(a - 3.5, Strip - 9.5, 7, 7)); d.Pop();
            }
            void Pin(double? t, double? other, string name)
            {
                if (t is not { } at || X(at) < left - 1 || X(at) > right + 1) return; double x = X(at); d.DrawLine(pin, new Point(x, Strip - 2), new Point(x, bottom)); var l = Words(name, 12, "Base", strong);
                if (other is { } o && Math.Abs(X(o) - x) < 18) x += at < o || at == o && name == "A" ? -8.5 : 8.5;      // two pins close together stand on either side
                d.DrawRoundedRectangle(mark, null, new Rect(x - 8, Axis, 16, 16), 3, 3); d.DrawText(l, new Point(x - l.Width / 2, Axis + 8 - l.Height / 2));
            }
            Pin(s.A, s.B, "A"); Pin(s.B, s.A, "B");
            double cx = X(s.At);
            for (int i = 0; i <= 4; i++)
            {
                var t = Words(p.Clock(s.Start + s.Shown * i / 4), 11.5, "Text2"); double x = Math.Max(left, Math.Min(right - t.Width, left + (right - left) * i / 4 - t.Width / 2));
                if (s.Live || Math.Abs(x + t.Width / 2 - cx) > t.Width + 14) d.DrawText(t, new Point(x, 2));      // the time at the cursor takes its place
            }
            // The time cursor, last and over everything.
            var solid = (Brush)FindResource(s.Live ? "Text2" : "Text"); d.DrawLine(new Pen(solid, s.Live ? 1 : 2), new Point(cx, s.Live ? Strip - 4 : 18), new Point(cx, bottom));
            if (!s.Live) { var t = Words(p.Clock(s.At), 12, "Base", strong); double bx = Math.Max(left, Math.Min(right - t.Width - 12, cx - t.Width / 2 - 6)); d.DrawRoundedRectangle(solid, null, new Rect(bx, 0, t.Width + 12, t.Height + 4), 4, 4); d.DrawText(t, new Point(bx + 6, 2)); }
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        sealed class Peer : FrameworkElementAutomationPeer, IValueProvider
        {
            internal Peer(Lanes o) : base(o) { }
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
            protected override string GetLocalizedControlTypeCore() => "time cursor";
            protected override string GetClassNameCore() => nameof(Lanes);
            public override object GetPattern(PatternInterface p) => p == PatternInterface.Value ? this : base.GetPattern(p);
            public bool IsReadOnly => true;
            public string Value => ((Lanes)Owner).Spoken;
            public void SetValue(string value) => throw new InvalidOperationException("The time cursor is moved with the arrow keys.");
        }
    }
}
