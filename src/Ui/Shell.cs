// The running app: engine, tray icon, windows, and an orderly end.
using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using D = System.Drawing;
using F = System.Windows.Forms;

namespace PerfLimiter.Ui
{
    internal sealed class Shell
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        internal readonly Engine Engine; internal readonly Application App; readonly F.NotifyIcon tray = new(); readonly F.ToolStripItem release, fans; MainWindow main; Panel panel;
        // Windows tells every top-level window that a device came or went, several times at once. This one is never shown, so it also hears it with only the tray open.
        sealed class DeviceWatch : F.NativeWindow
        {
            readonly Action changed;
            internal DeviceWatch(Action changed) { this.changed = changed; CreateHandle(new F.CreateParams()); }
            protected override void WndProc(ref F.Message m) { if (m.Msg == 0x219 && m.WParam.ToInt64() == 7) changed(); base.WndProc(ref m); }
        }
        readonly DeviceWatch watch; readonly DispatcherTimer plugged; internal IntPtr DeviceWindow => watch.Handle;
        readonly WaitHandle wake, quit; readonly bool hidden; bool leaving; DateTime panelGone; string lastTip = ""; bool? marked; int exit;

        internal Shell(WaitHandle wake, WaitHandle quit, bool hidden, Engine engine = null)
        {
            this.wake = wake; this.quit = quit; this.hidden = hidden; Engine = engine ?? new Engine();
            App = Application.Current ?? new Application(); App.ShutdownMode = ShutdownMode.OnExplicitShutdown; Theme.Load(App.Resources, Engine.Settings["theme"]);
            plugged = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; plugged.Tick += (_, _) => { plugged.Stop(); DevicesChanged(); }; watch = new DeviceWatch(() => { plugged.Stop(); plugged.Start(); });
            var menu = new F.ContextMenuStrip(); menu.Items.Add("Open PerfLimiter", null, (_, _) => ShowMain()); menu.Items.Add("Quick panel", null, (_, _) => App.Dispatcher.BeginInvoke(new Action(KeyPanel), DispatcherPriority.Background)); release = menu.Items.Add("Release everything", null, (_, _) => ReleaseAll()); fans = menu.Items.Add("Restore automatic cooling", null, (_, _) => RestoreCooling()); fans.Enabled = false; menu.Items.Add(new F.ToolStripSeparator()); menu.Items.Add("Quit", null, (_, _) => Leave());
            tray.ContextMenuStrip = menu; tray.MouseClick += (_, e) => { if (e.Button == F.MouseButtons.Left) TogglePanel(); }; tray.MouseDoubleClick += (_, _) => ShowMain(); tray.BalloonTipClicked += (_, _) => ShowMain();
            Engine.Updated += () => App.Dispatcher.BeginInvoke(new Action(Refresh), DispatcherPriority.Background);
            Engine.Told += (t, m, bad) => App.Dispatcher.BeginInvoke(new Action(() => Say(t, m, bad)));
        }

        internal int Go()
        {
            App.DispatcherUnhandledException += (_, e) => { try { Data.Write("last-error.txt", new[] { DateTime.Now.ToString("s"), Program.Version, e.Exception.ToString() }); } catch (Exception) { } exit = 1; e.Handled = true; Leave(); };
            App.SessionEnding += (_, _) => { exit = 0; Leave(); };       // sign-out, restart, shut down, or an update of the app
            var a = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => App.Dispatcher.BeginInvoke(new Action(ShowMain)), null, Timeout.Infinite, false);
            var b = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => App.Dispatcher.BeginInvoke(new Action(Leave)), null, Timeout.Infinite, false);
            SystemEvents.UserPreferenceChanged += Repaint; SystemEvents.PowerModeChanged += Slept;
            Mark(); tray.Text = "PerfLimiter"; tray.Visible = true;
            App.Startup += (_, _) => { if (hidden) Watch(); else ShowMain(); Engine.Start(); if (Engine.StartNote != null) Say("PerfLimiter", Engine.StartNote, false); LookForUpdate(); };
            App.Run();
            SystemEvents.UserPreferenceChanged -= Repaint; SystemEvents.PowerModeChanged -= Slept; a.Unregister(null); b.Unregister(null);
            return exit;
        }
        void Repaint(object sender, UserPreferenceChangedEventArgs e) { if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle) App.Dispatcher.BeginInvoke(new Action(() => SetTheme(Engine.Settings["theme"]))); }
        void Slept(object sender, PowerModeChangedEventArgs e)
        {
            // Before the sleep, at once: Windows doesn't wait long. What can't be done now is tried again after waking.
            if (e.Mode == PowerModes.Suspend) Engine.RestoreCooling();
            if (e.Mode == PowerModes.Resume) App.Dispatcher.BeginInvoke(new Action(Woke));
        }
        internal async void RestoreCooling() { string bad = await Task.Run(() => Engine.RestoreCooling()); Say("PerfLimiter", bad ?? "The fan setting from before is back.", bad != null); Refresh(); }
        /// The PC woke up: says what did not survive the sleep. Silent when everything is as it was.
        internal async void Woke()
        {
            if (leaving) return; var lost = await Task.Run(() => Engine.Woke()); if (leaving) return;
            if (lost.Count > 0) Say("PerfLimiter, after sleep", "Not as before: " + string.Join("; ", lost) + ".", true); Refresh();
        }
        async void DevicesChanged()
        {
            if (leaving) return; if (await Task.Run(() => Engine.CoolingDevices()) is { } said && !leaving) Say("PerfLimiter", said, true);
            if (leaving) return; if (main != null) { main.DevicesChanged(); return; }
            Engine.Forget(); if (await Task.Run(() => Engine.Rescan()) && !leaving) Refresh();
        }
        internal void SetTheme(string choice) { Engine.Settings["theme"] = choice; Theme.Paint(App.Resources, choice); if (main != null) Theme.Dress(main, false); if (panel != null) Theme.Dress(panel, true); }

        internal MainWindow ShowMain(string page) { ShowMain(); main.Go(page); return main; }
        internal void ShowMain()
        {
            if (leaving) return;
            if (main == null)
            {
                main = new MainWindow(this);
                main.Closing += (_, e) => { if (leaving) return; if (!Engine.Settings.Is("close.quits")) { if (!Engine.Settings.Is("told.tray")) { Engine.Settings.Set("told.tray", true); Say("PerfLimiter is still running", "You find it next to the clock. Right-click the icon to quit.", false); } } else { e.Cancel = true; App.Dispatcher.BeginInvoke(new Action(Leave)); } };
                main.Closed += (_, _) => { main = null; Watch(); GC.Collect(); };          // the window is built again when needed: less memory in the tray
                main.IsVisibleChanged += (_, _) => Watch(); main.StateChanged += (_, _) => Watch();
            }
            main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate(); Watch();
        }
        void TogglePanel()
        {
            if (panel != null) { panel.Close(); return; }
            if ((DateTime.UtcNow - panelGone).TotalMilliseconds < 350) return;       // the click that closed it
            ShowPanel(F.Cursor.Position);
        }
        // The way to the panel without a mouse: the icon's menu opens with the keyboard, and the panel appears by the clock.
        internal void KeyPanel()
        {
            if (leaving) return; if (panel != null) { panel.Activate(); return; }
            var screen = F.Screen.PrimaryScreen; ShowPanel(Panel.Corner(screen.Bounds, screen.WorkingArea));
        }
        internal Panel ShowPanel(D.Point at)
        {
            var p = panel = new Panel(this); p.Closed += (_, _) => { panel = null; panelGone = DateTime.UtcNow; Watch(); }; p.ShowAt(at); Watch(); return p;
        }
        void Watch() => Engine.Visible = panel != null || main is { IsVisible: true } && main.WindowState != WindowState.Minimized;

        internal void Refresh()
        {
            if (leaving) return; main?.Refresh(); panel?.Refresh();
            bool changed = Engine.Changed; release.Enabled = changed; fans.Enabled = Engine.CoolingPending; var r = Engine.Now; if (marked != changed) Mark();
            string tip = $"PerfLimiter  CPU {U.N(r.Cpu, "%")}  memory {U.N(r.Memory, "%")}" + (changed ? "\nSettings are changed" : ""); if (tip != lastTip) tray.Text = lastTip = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }
        // An amber dot on the icon while something is changed.
        void Mark()
        {
            bool on = Engine.Changed; marked = on; var size = F.SystemInformation.SmallIconSize; using var plain = D.Icon.ExtractAssociatedIcon(Processes.OwnPath); using var fit = new D.Icon(plain, size); using var small = fit.ToBitmap(); using var picture = new D.Bitmap(size.Width, size.Height);
            using (var g = D.Graphics.FromImage(picture)) { g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias; g.DrawImage(small, 0, 0, size.Width, size.Height); if (on) { float s = size.Width * .5f; using var dot = new D.SolidBrush(D.Color.FromArgb(255, 174, 66)); g.FillEllipse(dot, size.Width - s, size.Height - s, s - .5f, s - .5f); } }
            IntPtr h = picture.GetHicon(); var old = tray.Icon; using (var t = D.Icon.FromHandle(h)) tray.Icon = (D.Icon)t.Clone(); DestroyIcon(h); old?.Dispose();
        }
        internal void Say(string title, string text, bool problem)
        {
            if (leaving) return;
            if (main is { IsActive: true }) main.Note(text, problem); else tray.ShowBalloonTip(6000, title, text, problem ? F.ToolTipIcon.Warning : F.ToolTipIcon.Info);
        }
        internal async void ReleaseAll() { string bad = await Task.Run(() => Engine.ReleaseAll()); int kept = Engine.Paused, left = Engine.GpuLimit.Left; Say("PerfLimiter", bad ?? "Everything is back to normal." + (kept > 0 ? " Saved limits stay saved and apply when their app is opened again." : "") + (left > 0 ? $" The graphics card’s power limit of {left / 1000.0:0} W was not set by PerfLimiter and stays." : ""), bad != null); Refresh(); }
        /// The one request to GitHub. Tests put their own here, so that a start without a network can be tried.
        internal Func<string> Fetch = () => Updates.Newer(Program.Version);
        internal async void LookForUpdate(bool asked = false)
        {
            string today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); if (!asked && (!Engine.Settings.Is("updates") || Engine.Settings["updates.day"] == today)) return;
            try
            {
                string v = await Task.Run(Fetch); Engine.Settings["updates.day"] = today; if (main != null) main.Update = v;
                if (v != null) Say("PerfLimiter " + v + " is available", "Open Settings to see it. Nothing is downloaded by itself.", false); else if (asked) Say("PerfLimiter", "This is the newest version.", false);
            }
            catch (Exception e) when (e is System.Net.WebException or ArgumentException or InvalidOperationException) { if (asked) Say("PerfLimiter", "GitHub didn’t answer. Try again later.", true); }
        }
        internal void Leave()
        {
            if (leaving) return; leaving = true; tray.Visible = false; plugged.Stop(); watch.DestroyHandle(); panel?.Close(); main?.Close();
            try { Engine.Dispose(); } finally { tray.Dispose(); App.Shutdown(exit); }      // whatever goes wrong there, no program without a window or icon stays behind
        }
    }

    // The compact dashboard next to the clock.
    internal sealed class Panel : Window
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        readonly Shell shell; readonly Tile[] tiles; readonly System.Windows.Controls.TextBlock state = U.T("", 13, "Text2"), cooling = U.T("", 12.5, "Text2"); readonly System.Windows.Controls.Button free; D.Point near; bool closing;
        internal Panel(Shell s)
        {
            shell = s; var e = s.Engine; Title = "PerfLimiter"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Width = 336; SizeToContent = SizeToContent.Height; FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
            tiles = new[] { new Tile("CPU", "Cpu", e.Cpu, "%", 100), new Tile("Graphics", "Gpu", e.Gpu, "%", 100), new Tile("Memory", "Mem", e.Memory, "%", 100) }; foreach (var t in tiles) t.Graph.Height = 40;
            free = U.Btn("Release everything", () => shell.ReleaseAll()); var profiles = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            foreach (var p in Profile.All) { var pick = p; var b = U.Styled(new System.Windows.Controls.RadioButton { Content = Center(U.Icon(p.Glyph, 18)), ToolTip = p.Name + ": " + p.Summary, IsChecked = e.Profile == p, Margin = new Thickness(0, 0, p == Profile.All[4] ? 0 : 6, 0) }, "Choice"); U.Named(b, p.Name + " profile"); b.Checked += async (_, _) => { string bad = await Task.Run(() => e.SetProfile(pick)); if (bad != null) state.Text = bad; else shell.Refresh(); }; profiles.Children.Add(b); }
            var body = U.V(10, U.Cols("*,Auto", 8, U.T("PerfLimiter", 15, "Text", true), U.Btn("Open", () => { shell.ShowMain(); Shut(); }, "BtnPlain")), tiles[0], tiles[1], tiles[2], profiles, state, cooling, free);
            Content = new System.Windows.Controls.Border { Padding = new Thickness(16, 12, 16, 16), Child = body }; Refresh();
            Loaded += (_, _) => MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
            SourceInitialized += (_, _) => Theme.Dress(this, true); SizeChanged += (_, _) => Place(); DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Place)); Deactivated += (_, _) => Shut(); PreviewKeyDown += (_, k) => { if (k.Key == System.Windows.Input.Key.Escape) Shut(); };
        }
        static UIElement Center(UIElement e) => new System.Windows.Controls.Grid { Children = { e }, HorizontalAlignment = HorizontalAlignment.Center };
        void Shut() { if (closing) return; closing = true; Close(); }
        protected override void OnClosing(CancelEventArgs e) { closing = true; base.OnClosing(e); }
        internal void ShowAt(D.Point p) { near = p; Show(); Place(); Activate(); SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle); }
        // In real pixels, on the screen and at the edge where the click was.
        void Place()
        {
            IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle; if (h == IntPtr.Zero || ActualHeight < 1) return;
            var at = Position(F.Screen.FromPoint(near).WorkingArea, near, ActualWidth, ActualHeight, System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX); SetWindowPos(h, new IntPtr(-1), at.X, at.Y, 0, 0, 0x11);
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
        internal void Refresh()
        {
            var e = shell.Engine; var r = e.Now; tiles[0].Set(U.N(r.Cpu, "%"), double.IsNaN(r.Mhz) ? "" : U.N(r.Mhz / 1000, " GHz", "0.00"), r.At); var g = e.Gpus.All.OrderByDescending(x => double.IsNaN(x.Load) ? -1 : x.Load).FirstOrDefault();
            tiles[1].Set(g == null ? "–" : U.N(g.Load, "%"), g == null ? "No graphics hardware" : U.N(g.Temperature, " °C") is "–" ? "" : U.N(g.Temperature, " °C"), r.At); tiles[2].Set(U.N(r.Memory, "%"), U.Gb(r.MemoryUsed) + " used", r.At);
            var rules = e.ActiveRules(); state.Text = e.Profile == Profile.All[0] && rules.Length == 0 && !e.GpuLimit.On && !e.RestoreOwed && !Awake.On ? "Nothing is changed. Windows decides." : string.Join(". ", MainWindow.ChangedList(e)) + "."; free.IsEnabled = e.Changed; cooling.Text = e.CoolingLine(r);
        }
    }
}
