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
        internal readonly Engine Engine; internal readonly Application App; readonly F.NotifyIcon tray = new(); readonly F.ToolStripItem release, fans; internal readonly F.ToolStripMenuItem NoCard = new("Draw without the graphics card"); MainWindow main; Panel panel;
        // Windows tells every top-level window that a device came or went, several times at once. This one is never shown, so it also hears it with only the tray open.
        sealed class DeviceWatch : F.NativeWindow
        {
            readonly Action changed;
            internal DeviceWatch(Action changed) { this.changed = changed; CreateHandle(new F.CreateParams()); }
            protected override void WndProc(ref F.Message m) { if (m.Msg == 0x219 && m.WParam.ToInt64() == 7) changed(); base.WndProc(ref m); }
        }
        readonly DeviceWatch watch; readonly DispatcherTimer plugged; internal IntPtr DeviceWindow => watch.Handle;
        readonly WaitHandle wake, quit; readonly bool hidden; bool leaving; DateTime panelGone; string lastTip = ""; bool? marked; int exit; DateTime nextLook = DateTime.MaxValue;      // for an update, in UTC

        internal Shell(WaitHandle wake, WaitHandle quit, bool hidden, Engine engine = null)
        {
            this.wake = wake; this.quit = quit; this.hidden = hidden; Engine = engine ?? new Engine();
            App = Application.Current ?? new Application(); App.ShutdownMode = ShutdownMode.OnExplicitShutdown; Theme.Load(App.Resources, Engine.Settings["theme"]); Visuals.Use(Engine.Settings, App.Resources, Dress);
            plugged = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; plugged.Tick += (_, _) => { plugged.Stop(); DevicesChanged(); }; watch = new DeviceWatch(() => { plugged.Stop(); plugged.Start(); });
            var menu = new F.ContextMenuStrip(); menu.Items.Add("Open PerfLimiter", null, (_, _) => ShowMain()); menu.Items.Add("Quick panel", null, (_, _) => App.Dispatcher.BeginInvoke(new Action(KeyPanel), DispatcherPriority.Background)); release = menu.Items.Add("Release everything", null, (_, _) => ReleaseAll()); fans = menu.Items.Add("Restore automatic cooling", null, (_, _) => RestoreCooling()); fans.Enabled = false; menu.Items.Add(NoCard); menu.Items.Add(new F.ToolStripSeparator()); menu.Items.Add("Quit", null, (_, _) => Leave());
            // Windows Forms draws this menu, so it can still be read when the graphics card leaves the app's own windows black.
            NoCard.Click += (_, _) => App.Dispatcher.BeginInvoke(new Action(() => Visuals.SetSoftware(!Engine.Settings.Is("graphics.software")))); menu.Opening += (_, _) => NoCard.Checked = Engine.Settings.Is("graphics.software");
            tray.ContextMenuStrip = menu; tray.MouseClick += (_, e) => { if (e.Button == F.MouseButtons.Left) TogglePanel(); }; tray.MouseDoubleClick += (_, _) => ShowMain(); tray.BalloonTipClicked += (_, _) => ShowMain();
            var web = new UpdateWeb(); Use(new Updater(System.IO.Path.Combine(Data.Folder, "updates"), web)); Fetch = () => Updates.Look(web, Program.Version, UpdateChannel);
            Engine.Updated += () => App.Dispatcher.BeginInvoke(new Action(Refresh), DispatcherPriority.Background);
            Engine.Told += (t, m, bad) => App.Dispatcher.BeginInvoke(new Action(() => Say(t, m, bad)));
        }

        internal int Go()
        {
            App.DispatcherUnhandledException += (_, e) => { try { Data.Write("last-error.txt", new[] { DateTime.Now.ToString("s"), Program.Version, e.Exception.ToString() }); } catch (Exception) { } exit = 1; e.Handled = true; Leave(); };
            App.SessionEnding += (_, _) => { exit = 0; Leave(); };       // sign-out, restart, shut down, or an update of the app
            var a = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => App.Dispatcher.BeginInvoke(new Action(ShowMain)), null, Timeout.Infinite, false);
            var b = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => App.Dispatcher.BeginInvoke(new Action(Leave)), null, Timeout.Infinite, false);
            SystemEvents.UserPreferenceChanged += Repaint; SystemEvents.PowerModeChanged += Slept; Visuals.Watch(App.Dispatcher);
            Mark(); tray.Text = "PerfLimiter"; tray.Visible = true;
            App.Startup += (_, _) => { if (hidden) Watch(); else ShowMain(); Engine.Start(); if (Engine.StartNote != null) Say("PerfLimiter", Engine.StartNote, false); LookForUpdate(); Task.Run(() => Updater.Tidy(Program.Version)); };
            App.Run();
            SystemEvents.UserPreferenceChanged -= Repaint; SystemEvents.PowerModeChanged -= Slept; Visuals.Unwatch(); a.Unregister(null); b.Unregister(null);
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
        internal void SetTheme(string choice) { Engine.Settings["theme"] = choice; Theme.Paint(App.Resources, choice); Visuals.Apply(); }
        void Dress() { if (main != null) Theme.Dress(main, false); if (panel != null) Theme.Dress(panel, true); }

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
            main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.ShowFault(); main.Activate(); Watch();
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
            Visuals.Check(); var p = panel = new Panel(this); p.Closed += (_, _) => { panel = null; panelGone = DateTime.UtcNow; Watch(); }; p.ShowAt(at); Watch(); return p;
        }
        void Watch() => Engine.Visible = panel != null || main is { IsVisible: true } && main.WindowState != WindowState.Minimized;

        internal void Refresh()
        {
            if (leaving) return; if (Engine.Visible) Visuals.Check();      // Windows doesn't announce battery saver to everybody
            main?.Refresh(); panel?.Refresh();
            bool changed = Engine.Changed; release.Enabled = changed; fans.Enabled = Engine.CoolingPending; var r = Engine.Now; if (marked != changed) Mark();
            string tip = $"PerfLimiter  CPU {U.N(r.Cpu, "%")}  memory {U.N(r.Memory, "%")}" + (changed ? "\nSettings are changed" : ""); if (tip != lastTip) tray.Text = lastTip = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            if (DateTime.UtcNow >= nextLook) LookForUpdate();      // this runs after each reading anyway, also in the tray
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
            if (main is { IsActive: true }) { if (Engine.IsFault(title, text)) main.ShowFault(); else main.Note(text, problem); } else tray.ShowBalloonTip(6000, title, text, problem ? F.ToolTipIcon.Warning : F.ToolTipIcon.Info);
        }
        internal async void ReleaseAll() { string bad = await Task.Run(() => Engine.ReleaseAll()); int kept = Engine.Paused, left = Engine.GpuLimit.Left; Say("PerfLimiter", bad ?? "Everything is back to normal." + (kept > 0 ? " Saved limits stay saved and apply when their app is opened again." : "") + (left > 0 ? $" The graphics card’s power limit of {left / 1000.0:0} W was not set by PerfLimiter and stays." : ""), bad != null); Refresh(); }
        // ---- a newer version. The logic is in Updates.cs, what a person sees of it in UpdateCard.cs.
        /// Lives as long as the program, so that a download goes on when the window is closed.
        internal Updater Updater { get; private set; }
        internal void Use(Updater u) { Updater = u; u.Changed = () => App.Dispatcher.BeginInvoke(new Action(() => UpdateSeen?.Invoke())); }
        /// What is on the page now and wants to know about each new step. One at a time, so that no page that is gone is held.
        internal Action UpdateSeen;
        internal string UpdateChannel => Updates.Chosen(Engine.Settings["updates.channel"], Program.Version);
        internal Func<bool> Installed = Updates.Installed;
        /// The one request to GitHub. Tests put their own here, so that a start without a network can be tried.
        internal Func<NewVersion> Fetch;
        /// Not asked: at the start, when it is switched on, and then every hour, but only if Updates.Due says so. A look that failed is so tried again an hour later. It also waits while a download runs or the installer starts, because another answer would end that download.
        internal async void LookForUpdate(bool asked = false)
        {
            nextLook = DateTime.UtcNow.AddHours(1); var s = Engine.Settings; string today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), channel = UpdateChannel; bool Waits() => !asked && (Updater.At is Updater.Step.Loading or Updater.Step.Starting);
            if (Waits() || !asked && !Updates.Due(s.Is("updates"), s["updates.day"], today, s["updates.found"], Updater.Found != null, Program.Version)) return;
            try
            {
                var v = await Task.Run(Fetch); if (leaving || channel != UpdateChannel || Waits()) return;      // chosen anew in the meantime: this answer is about the other channel. Or a download was started in the meantime
                bool known = v != null && (Updater.Found?.Version == v.Version || s["updates.day"] == today && s["updates.found"] == v.Version);      // said before
                s["updates.day"] = today; s["updates.found"] = v?.Version ?? ""; Updater.Offer(v); if (known && !asked) return;
                if (v != null) Say("PerfLimiter " + v.Version + " is available", "Open Settings to see it. Nothing is downloaded until you choose it.", false); else if (asked) Say("PerfLimiter", "There is no newer version in this channel.", false);
            }
            catch (UpdateException e) { if (asked) Say("PerfLimiter", e.Message, true); }
            catch (Exception e) when (e is System.Net.WebException or System.IO.IOException or ArgumentException or InvalidOperationException) { if (asked) Say("PerfLimiter", "GitHub didn’t answer. Try again later.", true); }
        }
        internal void ChooseChannel(string channel)
        {
            if (channel == UpdateChannel) return; Engine.Settings["updates.channel"] = channel; Engine.Settings["updates.day"] = ""; Updater.Offer(null); LookForUpdate();
        }
        internal async void LoadUpdate()
        {
            await Updater.Load(); if (leaving || UpdateSeen != null && main is { IsActive: true }) return;      // the page says it itself
            if (Updater.At == Updater.Step.Ready) Say("PerfLimiter " + Updater.Found.Version, "The download is finished and checked. Open Settings to install it.", false); else if (Updater.At == Updater.Step.Failed) Say("PerfLimiter", Updater.Problem, true);
        }
        /// Everything goes back first, as at the end of the program, so saved profiles and limits stay saved. If the installer doesn't start, PerfLimiter stays open.
        internal async void InstallUpdate()
        {
            string bad = await Task.Run(() => Updater.Start(() => Engine.ReleaseAll(true))); if (leaving) return;
            if (bad == null) Leave(); else { Say("PerfLimiter", bad, true); Refresh(); }
        }
        internal void Leave()
        {
            if (leaving) return; leaving = true; tray.Visible = false; plugged.Stop(); watch.DestroyHandle(); panel?.Close(); main?.Close();
            try { Engine.Dispose(); } finally { tray.Dispose(); App.Shutdown(exit); }      // whatever goes wrong there, no program without a window or icon stays behind
        }
    }
}
