// The compact dashboard next to the clock: what is changed with its ways back, the profiles, and the readings.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using D = System.Drawing;
using F = System.Windows.Forms;

namespace PerfLimiter.Ui
{
    internal sealed class Panel : Window
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        readonly Shell shell; readonly Tile cpu, gpu, memory; readonly Dictionary<Tile, Button> tiles = new(); readonly TextBlock state = U.T("", 14, "Text", true), wrong = U.T("", 13, "Bad"), cooling = U.T("", 12.5, "Text2"); readonly Button free; D.Point near; bool closing, quiet;
        readonly StackPanel rows = new(); readonly ScrollViewer list; readonly List<TextBlock> texts = new(); List<OnNow> now = new(); string shown = ""; readonly Dictionary<string, RadioButton> radios = new();

        internal Panel(Shell s)
        {
            shell = s; var e = s.Engine; Title = "PerfLimiter"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Width = 380; SizeToContent = SizeToContent.Height; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Tile Graphed(string title, string brush, History h, Action open, string tip)
            {
                var t = new Tile(title, brush, h, "%", 100); t.Graph.Height = 34; var b = U.Btn("", () => { open(); Shut(); }, "BtnPlain"); b.Content = t; b.Padding = new Thickness(0); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.ToolTip = tip; tiles[t] = b; return t;
            }
            cpu = Graphed("CPU", "Cpu", e.Cpu, () => shell.ShowMain("apps").AppsBy("cpu"), "Open Apps, the busiest first"); gpu = Graphed("Graphics", "Gpu", e.Gpu, () => shell.ShowMain("cooling"), "Open Cooling & power"); memory = Graphed("Memory", "Mem", e.Memory, () => shell.ShowMain("apps").AppsBy("memory"), "Open Apps, the largest first");
            free = U.Btn("Release everything", () => { Said(null); shell.ReleaseAll(); }); list = new ScrollViewer { Content = rows, MaxHeight = 176, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; wrong.Visibility = Visibility.Collapsed;
            var profiles = new UniformGrid { Rows = 1 }; foreach (var p in Profile.All)
            {
                var pick = p; var name = U.T(p.Name, 11.5); name.TextAlignment = TextAlignment.Center; var b = U.Styled(new RadioButton { GroupName = "panel profile", Padding = new Thickness(3, 8, 3, 7), Content = U.V(4, Center(U.Icon(p.Glyph, 18)), name), ToolTip = p.Name + ": " + p.Summary, Margin = new Thickness(0, 0, p == Profile.All[4] ? 0 : 6, 0) }, "Choice"); U.Named(b, p.Name + " profile. " + p.Summary);
                b.Checked += (_, _) => { if (!quiet) Try(() => e.SetProfile(pick)); }; radios[p.Id] = b; profiles.Children.Add(b);
            }
            var body = U.V(10, U.Cols("*,Auto", 8, U.T("PerfLimiter", 15, "Text", true), U.Btn("Open", () => { shell.ShowMain(); Shut(); }, "BtnPlain")), state, list, wrong, free, profiles, cooling, U.Cols("*,*", 8, tiles[cpu], tiles[memory]), tiles[gpu]);
            Content = new Border { Padding = new Thickness(16, 12, 16, 16), Child = body }; Refresh();
            Loaded += (_, _) => MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            SourceInitialized += (_, _) => Theme.Dress(this, true); SizeChanged += (_, _) => Place(); DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Place)); Deactivated += (_, _) => Shut(); PreviewKeyDown += (_, k) => { if (k.Key == Key.Escape) Shut(); };
        }
        static UIElement Center(UIElement e) => new Grid { Children = { e }, HorizontalAlignment = HorizontalAlignment.Center };
        void Shut() { if (closing) return; closing = true; Close(); }
        protected override void OnClosing(CancelEventArgs e) { closing = true; base.OnClosing(e); }
        internal void ShowAt(D.Point p) { near = p; Show(); Place(); Activate(); SetForegroundWindow(new WindowInteropHelper(this).Handle); }
        // In real pixels, on the screen and at the edge where the click was.
        void Place()
        {
            IntPtr h = new WindowInteropHelper(this).Handle; if (h == IntPtr.Zero || ActualHeight < 1) return;
            var at = Position(F.Screen.FromPoint(near).WorkingArea, near, ActualWidth, ActualHeight, VisualTreeHelper.GetDpi(this).DpiScaleX); SetWindowPos(h, new IntPtr(-1), at.X, at.Y, 0, 0, 0x11);
        }
        /// Where the panel's top left corner goes, in real pixels: centred on the click but inside the work area, at the top or bottom edge nearer to it. Width and height are in WPF's units.
        internal static D.Point Position(D.Rectangle area, D.Point click, double width, double height, double scale)
        {
            int w = (int)(width * scale), t = (int)(height * scale), gap = (int)(12 * scale);
            int x = Math.Max(area.Left + gap, Math.Min(click.X - w / 2, area.Right - w - gap)), y = click.Y < area.Top + area.Height / 2 ? area.Top + gap : area.Bottom - t - gap;
            return new D.Point(x, Math.Max(area.Top, y));      // taller than the screen: the top stays in view
        }
        /// The corner of the work area that is nearest to the clock, for each edge the taskbar can be on.
        internal static D.Point Corner(D.Rectangle screen, D.Rectangle area) =>
            new(area.Left > screen.Left ? area.Left : area.Right - 1, area.Top > screen.Top ? area.Top : area.Bottom - 1);

        // ---- what is changed
        /// A reason stays until the next choice, whatever the readings say meanwhile.
        void Said(string bad) { wrong.Visibility = bad == null ? Visibility.Collapsed : Visibility.Visible; U.Say(wrong, bad ?? ""); }
        async void Try(Func<string> what) { Said(null); string bad = await Task.Run(() => MainWindow.Tried(what)); if (closing) return; if (bad != null) Said(bad); shell.Refresh(); }
        // One line for each limit or goal. Only the words change with the readings; a button stays the same one, so that it keeps the focus.
        void Rows(List<OnNow> all)
        {
            now = all; string key = string.Join("|", all.Select(x => x.Act + x.Spoken));
            if (key != shown)
            {
                shown = key; bool had = rows.IsKeyboardFocusWithin; rows.Children.Clear(); texts.Clear(); Button first = null;
                for (int i = 0; i < all.Count; i++)
                {
                    int n = i; var t = U.T(all[i].Text, 13); texts.Add(t); if (all[i].Act == null) { rows.Children.Add(t); t.Margin = new Thickness(0, 4, 0, 4); continue; }
                    var b = U.Btn(all[i].Act, () => { if (n < now.Count && now[n].Run is { } run) Try(run); }); b.MinHeight = 28; b.Padding = new Thickness(10, 3, 10, 4); U.Named(b, all[i].Spoken); first ??= b; var row = U.Cols("*,Auto", 8, t, b); if (i > 0) row.Margin = new Thickness(0, 6, 0, 0); rows.Children.Add(row);
                }
                if (had) (first ?? (UIElement)radios[Profile.All[0].Id]).Focus();
            }
            for (int i = 0; i < all.Count; i++) if (texts[i].Text != all[i].Text) texts[i].Text = all[i].Text;
        }
        internal void Refresh()
        {
            var e = shell.Engine; var r = e.Now; var g = e.Gpus.All.OrderByDescending(x => double.IsNaN(x.Load) ? -1 : x.Load).FirstOrDefault();
            void Put(Tile t, string value, string detail) { t.Set(value, detail, r.At); var b = tiles[t]; U.Named(b, t.Title + " " + value + ". " + b.ToolTip); b.Visibility = t.Has || t != gpu ? Visibility.Visible : Visibility.Collapsed; }      // a PC without graphics readings has no empty graph
            Put(cpu, U.N(r.Cpu, "%"), double.IsNaN(r.Mhz) ? "" : U.N(r.Mhz / 1000, " GHz", "0.00")); Put(gpu, g == null ? "–" : U.N(g.Load, "%"), g == null || double.IsNaN(g.Temperature) ? "" : U.N(g.Temperature, " °C")); Put(memory, U.N(r.Memory, "%"), U.Gb(r.MemoryUsed) + " used");
            var all = MainWindow.NowOn(e); state.Text = (e.Fault is { } fault ? fault + "\n" : "") + (all.Count == 0 ? "Nothing is changed. Windows decides." : "Changed now"); list.Visibility = all.Count == 0 ? Visibility.Collapsed : Visibility.Visible; Rows(all); free.IsEnabled = e.Changed; cooling.Text = e.CoolingLine(r);
            quiet = true; foreach (var x in radios) { bool on = !e.Custom && e.Profile.Id == x.Key; if (x.Value.IsChecked != on) x.Value.IsChecked = on; } quiet = false;
        }
    }
}
