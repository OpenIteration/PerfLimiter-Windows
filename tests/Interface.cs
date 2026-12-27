// The real windows on a real desktop: every page in both looks, the tray panel, keyboard names, and what a click does.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using PerfLimiter.Ui;

namespace PerfLimiter.Tests
{
    internal static partial class Interface
    {
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out Box r, int size);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
        [StructLayout(LayoutKind.Sequential)] struct Box { internal int L, T, R, B; }
        static readonly string Out = Path.GetFullPath("out/pictures");
        static int asked;

        internal static void Run()
        {
            Directory.CreateDirectory(Out); string app = Checks.Worker("ExampleTask"); var load = Checks.Start(app, "--busy 1"); using var wake = new EventWaitHandle(false, EventResetMode.AutoReset); using var quit = new EventWaitHandle(false, EventResetMode.AutoReset);
            var engine = new Engine(); var shell = new Shell(wake, quit, false, engine); Exception wrong = null;
            // This start is one without a network: the daily update check is on and its request fails.
            engine.Settings.Set("updates", true); engine.Settings["updates.day"] = ""; asked = 0; shell.Fetch = () => { Interlocked.Increment(ref asked); throw new System.Net.WebException("no network in this check"); }; var d = shell.App.Dispatcher;
            var t = new Thread(() => { try { Drive(shell, d, app, wake); } catch (Exception e) { wrong = e; } finally { quit.Set(); } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start();
            int code = shell.Go(); t.Join(3000); Checks.Stop(load); Checks.Is(wrong == null && code == 0, "the interface runs and ends in order", wrong); Checks.Is(!PowerPlan.Changed && !engine.Guard.Alive, "nothing is changed after quitting");
            if (Data.Exists("last-error.txt")) Checks.Is(false, "no error in the interface", string.Join("\n", Data.Read("last-error.txt")));
        }
        static void Drive(Shell s, System.Windows.Threading.Dispatcher d, string app, EventWaitHandle wake)
        {
            MainWindow w = null; Checks.Is(Checks.Until(() => d.Invoke(() => (w = s.App.Windows.OfType<MainWindow>().FirstOrDefault()) is { IsVisible: true })), "window opens"); Thread.Sleep(9000);
            Checks.Is(asked == 1 && s.Engine.Settings["updates.day"] == "" && d.Invoke(() => w.IsVisible) && !Data.Exists("last-error.txt"), "a start without a network: the window works, the failed update check is silent and is tried again next time", asked + " requests");
            s.Engine.Settings.Set("updates", false);
            foreach (string look in new[] { "dark", "light" })
            {
                d.Invoke(() => s.SetTheme(look)); foreach (var p in MainWindow.Pages)
                {
                    d.Invoke(() => { w.Go(p.Id); w.Topmost = true; w.Activate(); }); Thread.Sleep(p.Id == "apps" ? 1600 : 900);
                    if (p.Id == "apps") { d.Invoke(() => { var l = Find<ListBox>(w).First(); l.SelectedItem = l.Items.OfType<AppRow>().FirstOrDefault(r => r.Path.Equals(app, StringComparison.OrdinalIgnoreCase)); }); Thread.Sleep(1200); }
                    Shoot(w, d, look + "-" + p.Id); d.Invoke(() => Names(w, p.Id));
                }
            }
            // High contrast, said to be on for this check only: the colors are the ones Windows names, with no tints of the app's own.
            d.Invoke(() =>
            {
                var usual = Theme.HighContrast; var plain = new ResourceDictionary(); var strong = new ResourceDictionary(); System.Windows.Media.Color Of(ResourceDictionary r, string key) => ((SolidColorBrush)r[key]).Color;
                Theme.HighContrast = () => false; Theme.Paint(plain, "dark"); Theme.HighContrast = () => true; Theme.Paint(strong, "dark");
                Checks.Is(new[] { "Base", "Card", "Raised", "Panel", "Control" }.All(k => Of(strong, k) == System.Windows.SystemColors.WindowColor) && new[] { "Text", "Text2", "Line", "AccentText", "Cpu", "Gpu", "Mem", "Heat", "Good", "Bad" }.All(k => Of(strong, k) == System.Windows.SystemColors.WindowTextColor) && Of(strong, "Accent") == System.Windows.SystemColors.HighlightColor && Of(strong, "OnAccent") == System.Windows.SystemColors.HighlightTextColor, "high contrast: backgrounds, text and accent are the ones of Windows");
                Checks.Is(plain.Count == strong.Count && Of(plain, "Base") == System.Windows.Media.Color.FromRgb(0x20, 0x20, 0x20), "without it the app's own colors, and the same set of names"); Theme.HighContrast = () => true; s.SetTheme("dark"); w.Go("overview"); Theme.HighContrast = usual;
            });
            Thread.Sleep(900); Shoot(w, d, "high-contrast-overview");
            // The same page as it looks on a described PC. The picture is an example, not a real computer.
            Checks.Is(Checks.Until(() => s.Engine.Hardware != null), "the scan finishes"); d.Invoke(() => { s.SetTheme("dark"); s.Engine.Hardware = Hardware.Desktop("1e71:3008", "1b1c:0c10", "1b1c:0c0b", "1b1c:1b2d"); w.Go("cooling"); }); Thread.Sleep(1200); Shoot(w, d, "example-cooling"); d.Invoke(() => { Names(w, "example cooling"); Find<ScrollViewer>(w).First(x => x.ScrollableHeight > 0).ScrollToEnd(); }); Thread.Sleep(600); Shoot(w, d, "example-cooling-end"); d.Invoke(() => { s.Engine.Bios = new() { Seen.Make("CHA_FAN1", "820", new DateTime(2026, 12, 22, 14, 5, 0)) }; w.Go("pc"); w.Go("cooling"); }); Thread.Sleep(900); d.Invoke(() => { var x = Find<TextBlock>(w).First(t => t.Text == "Compare with the BIOS"); x.BringIntoView(); }); Thread.Sleep(600); Shoot(w, d, "example-bios"); d.Invoke(() => s.Engine.Bios = new());
            // On the described PC, what is not available names its tool, with the way there.
            d.Invoke(() => w.Go("pc")); Thread.Sleep(900); Shoot(w, d, "example-pc"); d.Invoke(() => { Names(w, "example This PC"); var tools = Report.Checks(s.Engine).Where(c => c.Tool != null).Select(c => "Official page: " + Catalog.Tools[c.Tool].Host).Distinct().ToList(); if (tools.Count == 0) Checks.Info("SKIPPED: nothing with a tool is unavailable on this machine"); else Checks.Is(tools.All(u => Find<Button>(w).Any(b => b.Content as string == u)), "an unavailable item links to the tool that helps", string.Join(", ", tools)); });
            d.Invoke(() => w.Go("cooling")); Thread.Sleep(600);
            // Finding and pinning a device, on the described PC. A click made here is only put in the window's queue, so what it does is looked for in a later call.
            TextBox find = null; int Cards() { w.UpdateLayout(); return Find<Button>(w).Count(x => (x.Content as string) is "Pin to the top" or "Unpin"); } bool Has(string text) => Find<TextBlock>(w).Any(x => x.Text == text);
            int all = 0, some = 0, none = 0, back = 0; bool said = false;
            d.Invoke(() => { find = Find<TextBox>(w).First(x => System.Windows.Automation.AutomationProperties.GetName(x).StartsWith("Find a device")); all = Cards(); find.Text = "commander"; some = Cards(); Click(w, "Pin to the top"); });
            Checks.Is(Checks.Until(() => d.Invoke(() => s.Engine.Pinned.Count == 1 && Has("Pinned"))), "Cooling: a device is pinned to the top"); Shoot(w, d, "example-cooling-pinned");
            d.Invoke(() => Click(w, "Unpin")); Checks.Is(Checks.Until(() => d.Invoke(() => s.Engine.Pinned.Count == 0 && !Has("Pinned"))), "Cooling: and unpinned again");
            d.Invoke(() => { find.Text = "no such thing"; none = Cards(); said = Has("No device matches what you typed."); find.Text = ""; back = Cards(); });
            Checks.Is(some > 0 && some < all && none == 0 && said && back == all, "Cooling: a device is found by a word", $"{all} {some} {none} {back}");
            d.Invoke(() => { w.Width = w.MinWidth; w.Height = w.MinHeight; }); Thread.Sleep(700); Shoot(w, d, "example-cooling-small"); d.Invoke(() => { Names(w, "small example cooling"); Inside(w, "small example cooling"); w.Width = 1020; w.Height = 720; }); d.Invoke(() => Click(w, "Scan my PC")); Checks.Is(Checks.Until(() => s.Engine.Hardware?.Usb.Contains("1e71:3008") == false), "Scan my PC looks at the real machine again"); d.Invoke(() => { w.Go("pc"); w.UpdateLayout(); Click(w, "Show report"); }); Thread.Sleep(1500); Shoot(w, d, "dark-report");
            Checks.Is(d.Invoke(() => Find<Button>(w).Any(b => b.Content as string == "Save report" && b.IsEnabled) && (Report.Checks(s.Engine).All(c => c.State != Support.Missing) || Find<TextBlock>(w).Any(t => t.Text.StartsWith("Why unavailable? ")))), "This PC: the report can be saved, and what is missing says why");
            (double W, double H) size = d.Invoke(() => (w.Width, w.Height)); d.Invoke(() => { w.Width = w.MinWidth; w.Height = w.MinHeight; });
            foreach (var p in MainWindow.Pages) { d.Invoke(() => w.Go(p.Id)); Thread.Sleep(900); Shoot(w, d, "small-" + p.Id); d.Invoke(() => { Names(w, "small " + p.Id); Inside(w, "small " + p.Id); }); }
            d.Invoke(() => { w.Width = size.W; w.Height = size.H; }); CompareRunsPage(s, w, d);
            ReplayChecks.Pages(s, d, w, Shoot, Names, Inside);
            // What the buttons do
            d.Invoke(() => { s.SetTheme("dark"); w.Go("apps"); }); Thread.Sleep(1300); d.Invoke(() => { var l = Find<ListBox>(w).First(); l.SelectedItem = l.Items.OfType<AppRow>().First(r => r.Path.Equals(app, StringComparison.OrdinalIgnoreCase)); }); Thread.Sleep(300);
            d.Invoke(() => { var box = Find<TextBox>(w).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "CPU limit in percent, typed"); var slide = Find<Slider>(w).First(); box.Text = "30"; double typed = slide.Value; slide.Value = 40; Checks.Is(typed == 30 && box.Text == "40", "Apps: the typed box and the slider show the same number", $"{typed} {box.Text}"); });
            d.Invoke(() => { Find<Slider>(w).First().Value = 10; Click(w, "Limit CPU"); }); Checks.Is(Checks.Until(() => s.Engine.RuleFor(app) is { Percent: 10, Covered: > 0 }), "Limit CPU limits the chosen app"); Thread.Sleep(5000); Shoot(w, d, "dark-apps-limited");
            CheckBox Every() => Find<CheckBox>(w).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Every time this app runs");
            s.Engine.KeepRule(app, true); Checks.Is(Checks.Until(() => d.Invoke(() => Every().IsChecked == true)), "Apps: the switch shows that the rule is saved"); d.Invoke(() => Click(w, "Forget the saved rule"));
            Checks.Is(Checks.Until(() => d.Invoke(() => Every().IsChecked == false) && s.Engine.RuleFor(app) is null or { Percent: 0, Keep: false }), "Apps: forgetting the rule ends the limit and switches it off");
            // The same with a memory alert, which stays saved: the switch and the words under it follow the limit, not the alert.
            bool Reads(string start) => Find<TextBlock>(w).Any(x => x.Text.StartsWith(start)); s.Engine.Alert(app, 4000); s.Engine.KeepRule(app, true); Checks.Is(Checks.Until(() => d.Invoke(() => Every().IsChecked == true && Reads("Not saved yet."))), "Apps: switched on without a limit, it says that nothing is saved yet");
            s.Engine.Limit(app, 10); Checks.Is(Checks.Until(() => d.Invoke(() => Reads("Saved: "))), "Apps: with the limit it says saved"); d.Invoke(() => Click(w, "Forget the saved rule"));
            Checks.Is(Checks.Until(() => d.Invoke(() => Every().IsChecked == false && Reads("Off: "))) && s.Engine.RuleFor(app) is { Percent: 0, Keep: false, AlertMb: 4000 }, "Apps: forgetting the rule switches it off with a memory alert set too"); s.Engine.Alert(app, 0); s.Engine.Limit(app, 10);
            d.Invoke(() => w.Go("performance")); Thread.Sleep(500); d.Invoke(() => Find<RadioButton>(w).First(r => r.GroupName == "profile" && System.Windows.Automation.AutomationProperties.GetName(r).StartsWith("Quiet")).IsChecked = true); bool plan = PowerPlan.Read(PowerPlan.Active(), PowerPlan.Boost, true) != null; if (plan) Checks.Is(Checks.Until(() => PowerPlan.Changed && s.Engine.Profile.Id == "quiet"), "choosing Quiet changes the Windows plan"); Thread.Sleep(1500); if (plan) Checks.Is(d.Invoke(() => Find<CheckBox>(w).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Processor boost off").IsChecked == true), "and the switch under it shows that boost is off"); Shoot(w, d, "dark-performance-quiet");
            Checks.Is(d.Invoke(() => Powers(s, w)), "Performance shows what Windows has now, under the controls, and what it has not taken only when there is something");
            d.Invoke(() => w.Go("overview")); Thread.Sleep(1800); Shoot(w, d, "dark-overview-changed"); Checks.Is(d.Invoke(() => Temperatures(s, w)), "Overview has two labelled temperatures: a graph once there was a reading, otherwise a word that this PC doesn’t report it"); var area = System.Windows.Forms.Screen.PrimaryScreen.Bounds; Ui.Panel panel = null; d.Invoke(() => { w.Topmost = false; w.WindowState = WindowState.Minimized; panel = s.ShowPanel(new System.Drawing.Point(area.Right - 60, area.Bottom - 10)); }); Thread.Sleep(2500);
            if (d.Invoke(() => panel.IsVisible)) { Shoot(panel, d, "dark-panel"); d.Invoke(() => { var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea; var b = Bounds(panel); Checks.Is(b.L >= wa.Left && b.R <= wa.Right && b.T >= wa.Top && b.B <= wa.Bottom, "tray panel is fully on the screen", $"{b.L},{b.T},{b.R},{b.B}"); }); PanelRows(s, d, panel, app, plan); d.Invoke(() => panel.Close()); } else Checks.Info("tray panel lost the focus before the picture");
            // A made-up check result: the card that says what is changed stands first and shows it before and after.
            d.Invoke(() =>
            {
                var x = new Engine.Effect(); double t = s.Engine.Now.At; x.With.Add((80, 2000)); x.With.Add((82, 2000)); x.Without.Add((100, 4000)); x.Without.Add((100, 4000));
                x.Ran.Add((t - 6, t - 5, true)); x.Ran.Add((t - 4, t - 3, false)); s.Engine.Keep(x, "a described check"); w.WindowState = WindowState.Normal; w.Go("overview");
            });
            Thread.Sleep(1300); Shoot(w, d, "dark-overview-effect"); d.Invoke(() =>
            {
                var texts = Find<TextBlock>(w).Select(x => x.Text).ToList(); int card = texts.IndexOf("Changed by PerfLimiter"), tile = texts.IndexOf("CPU");
                Checks.Is(card >= 0 && card < tile && texts.Any(x => x.StartsWith("Last effect check, ") && x.EndsWith("a described check")) && texts.Contains("81%") && texts.Contains("2.0 GHz") && texts.Contains("4.0 GHz") && Find<Graph>(w).Any(g => System.Windows.Automation.AutomationProperties.GetName(g).EndsWith("work done 81% with, 100% without")), "Overview starts with what is changed, and the last effect check before and after", $"{card} {tile}");
            });
            d.Invoke(() => { w.WindowState = WindowState.Normal; w.Go("overview"); }); Thread.Sleep(1300); d.Invoke(() => Click(w, "Release everything")); Checks.Is(Checks.Until(() => !s.Engine.Changed && !PowerPlan.Changed), "Release everything");
            GoalsPage(s, d, w); Messages(s, d, w); OtherPages(s, d, w); GraphicsLevels(s, d, w); UpdatePage(s, d, w);

            using var me = Process.GetCurrentProcess(); var left = new System.Collections.Generic.List<(string Page, WeakReference Body)>(); void Tour(int times) { for (int i = 0; i < times; i++) foreach (var p in MainWindow.Pages) d.Invoke(() => { w.Go(p.Id); w.UpdateLayout(); left.Add((p.Id, new WeakReference(w.Body))); }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
            (long, int, int, long) Now() { d.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); return Checks.Held(me); }
            // Windows opens and closes some handles of its own and keeps freed memory for a while, so single rounds go up and down. A leak shows as a trend:
            // the slope of the line through rounds two to eight. Over 32 measured series it was 3 KB (at most 49), 0.2 MB (0.8) and 0.1 handles (0.5) for each round of 120 pages; now there are ten pages.
            Tour(60); var spent = Stopwatch.StartNew(); var at = new List<(long Kb, int Handles, int Threads, long Own)> { Now() }; for (int i = 0; i < 8; i++) { Tour(20); at.Add(Now()); }
            // Two more looks at the same thing: which pages are still held, and how much the readings alone add in the same time, while no page is changed.
            double each = spent.Elapsed.TotalSeconds / 8; var held = left.Where(x => x.Body.IsAlive).GroupBy(x => x.Page).Select(g => g.Key + " " + g.Count()).ToList(); int kept = left.Count(x => x.Body.IsAlive); var still = new List<long> { Now().Item4 }; for (int i = 0; i < 4; i++) { Thread.Sleep((int)(each * 1000)); still.Add(Now().Item4); }
            Checks.Info($"each round took {each:0.0} s; own objects while no page changes, once for each such time: " + string.Join(", ", still) + " KB");
            Checks.Is(kept <= MainWindow.Pages.Length, $"of {left.Count} pages shown, none is held that is gone", string.Join(", ", held));
            var (own, whole, handles) = Checks.Slopes(at); string once = "";
            // On Windows for Arm the memory of a translated program goes up and down by 10 MB. A real leak grows again in a second series, under the same limits.
            if (!Checks.Flat(own, whole, handles))
            {
                once = $"second series; the first was {own:0} KB, {whole:0} KB, {handles:0.0} handles, memory " + string.Join(", ", at.Select(x => x.Kb >> 10)) + " MB; "; at.Clear(); at.Add(Now());
                for (int i = 0; i < 8; i++) { Tour(20); at.Add(Now()); }
                (own, whole, handles) = Checks.Slopes(at);
            }
            Checks.Is(Checks.Flat(own, whole, handles), at.Count - 1 + $" rounds of {MainWindow.Pages.Length * 20} page changes leave nothing behind",
                once + $"each round {own:0} KB of own objects, {whole:0} KB in all, {handles:0.0} handles; own objects " + string.Join(", ", at.Select(x => x.Own)) + " KB; all memory " + string.Join(", ", at.Select(x => x.Kb >> 10)) + " MB; handles " + string.Join(", ", at.Select(x => x.Handles)) + "; threads " + string.Join(", ", at.Select(x => x.Threads)));

            d.Invoke(() => w.Close()); Checks.Is(Checks.Until(() => d.Invoke(() => !s.App.Windows.OfType<MainWindow>().Any())) && !s.Engine.Visible, "closing the window leaves it in the tray"); d.Invoke(() => { s.Engine.Hardware = Hardware.Desktop(); SendMessage(s.DeviceWindow, 0x219, (IntPtr)7, IntPtr.Zero); }); Checks.Is(Checks.Until(() => s.Engine.Hardware == null), "with only the tray open a device change is heard, and the next look reads the PC anew"); wake.Set(); Checks.Is(Checks.Until(() => d.Invoke(() => s.App.Windows.OfType<MainWindow>().Any(x => x.IsVisible))), "a second start brings the window back"); Thread.Sleep(400);
            // A fault that began while only the tray was there: its one message is long gone when the window is opened.
            d.Invoke(() => s.App.Windows.OfType<MainWindow>().First().Close()); s.Engine.Failing = "Made up for this check."; Checks.Is(Checks.Until(() => s.Engine.Fault != null, 12000), "a failed reading is noticed in the tray"); Thread.Sleep(1500); d.Invoke(() => s.ShowMain());
            bool Told() => d.Invoke(() => s.App.Windows.OfType<MainWindow>().Any(x => Find<TextBlock>(x).Any(t => t.IsVisible && t.Text.StartsWith("A reading failed") && t.Text.EndsWith("Made up for this check."))));
            Checks.Is(Checks.Until(Told), "the window opened later shows the fault"); d.Invoke(() => { w = s.App.Windows.OfType<MainWindow>().First(); }); Thread.Sleep(500); Shoot(w, d, "dark-fault");
            d.Invoke(() => w.Note("Something else.", false)); Thread.Sleep(2500); Checks.Is(Told(), "another message does not replace it"); s.Engine.Failing = null; Checks.Is(Checks.Until(() => !Told(), 20000), "and it goes when readings work again");
            UpdateEnds(s, d);
        }
        static Box Bounds(Window w) { DwmGetWindowAttribute(new WindowInteropHelper(w).Handle, 9, out var b, 16); return b; }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint what);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        static bool OnTop(Window w, System.Windows.Threading.Dispatcher d, IntPtr h)
        {
            var b = d.Invoke(() => Bounds(w)); int x = b.R - b.L, y = b.B - b.T; if (w is MainWindow && GetForegroundWindow() != h) return false;
            for (int i = 1; i < 10; i++) for (int j = 1; j < 10; j++) if (GetAncestor(WindowFromPoint(new System.Drawing.Point(b.L + x * i / 10, b.T + y * j / 10)), 2) != h) return false;
            return true;
        }
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
        /// The program that has the keyboard, if it is another one; null while it is this one.
        static string Another()
        {
            var h = GetForegroundWindow(); if (h == IntPtr.Zero) return null; GetWindowThreadProcessId(h, out int id); using var me = Process.GetCurrentProcess(); if (id == me.Id) return null;
            try { using var p = Process.GetProcessById(id); return p.ProcessName; } catch (ArgumentException) { return "a program that has ended"; }
        }
        /// For a window that closes itself when another program comes to the front, as it should. The step is done again only if that is what happened. With this app in front a failure is a failure.
        internal static bool Undisturbed(Window w, System.Windows.Threading.Dispatcher d, string name, Func<bool> step)
        {
            for (int i = 0; ; i++)
            {
                InFront(w, d, name); string other = null; using var over = new ManualResetEventSlim();
                // It may be in front for a moment only, so this looks all the time.
                var watch = new Thread(() => { do other = Another() ?? other; while (!over.Wait(15)); }) { IsBackground = true }; watch.Start();
                bool ok; try { ok = step(); } finally { over.Set(); watch.Join(); }
                if (ok) return true; if (other == null || i == 5) return false;
                Checks.Info(name + ": again, because this came to the front: " + other);
            }
        }
        // Something of Windows may lie over the app, such as an open Start menu. Such a picture would prove nothing.
        internal static void InFront(Window w, System.Windows.Threading.Dispatcher d, string name)
        {
            IntPtr h = d.Invoke(() => new WindowInteropHelper(w).Handle); for (int i = 0; i < 10; i++)
            {
                if (OnTop(w, d, h)) { if (i > 0) Thread.Sleep(500); return; }
                if (i % 2 == 0 && w is MainWindow) { keybd_event(0x1B, 0, 0, UIntPtr.Zero); keybd_event(0x1B, 0, 2, UIntPtr.Zero); Thread.Sleep(500); }
                // Windows lets a program come to the front by itself only right after a key was pressed. A person who opens the window has done that.
                if (i > 2) { keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero); }
                d.Invoke(() => { w.Activate(); SetForegroundWindow(h); }); Thread.Sleep(300);
            }
            Checks.Is(false, "picture " + name + ": the app is in front");
        }
        static void Shoot(Window w, System.Windows.Threading.Dispatcher d, string name)
        {
            var b = d.Invoke(() => { w.UpdateLayout(); return Bounds(w); }); SetCursorPos(b.L + 3, b.B - 3); InFront(w, d, name); Thread.Sleep(150); int x = b.R - b.L, y = b.B - b.T; if (x < 50 || y < 50) { Checks.Is(false, "picture " + name); return; }
            using var p = new Bitmap(x, y); using (var g = Graphics.FromImage(p)) try { g.CopyFromScreen(b.L, b.T, 0, 0, p.Size); } catch (System.ComponentModel.Win32Exception) { Checks.Info("no desktop to photograph"); return; }
            p.Save(Path.Combine(Out, name + ".png"), ImageFormat.Png); var colors = new HashSet<int>(); for (int i = 0; i < x; i += 9) for (int j = 0; j < y; j += 9) colors.Add(p.GetPixel(i, j).ToArgb()); if (colors.Count < 12) Checks.Is(false, "picture " + name + " is empty", colors.Count);
        }
        static IEnumerable<T> Find<T>(DependencyObject o) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in Find<T>(c)) yield return x; } }
        // Puts the click in the queue of the window, as a screen reader would. It has not happened yet when this returns.
        /// Windows only queues a press that comes from automation. The empty call after it comes back when the press has been handled.
        static void Click(Window w, string text) { var b = Find<Button>(w).FirstOrDefault(x => x.Content as string == text) ?? throw new InvalidOperationException("There is no button “" + text + "”."); if (!b.IsEnabled) throw new InvalidOperationException(text + " is off"); ((System.Windows.Automation.Provider.IInvokeProvider)new ButtonAutomationPeer(b).GetPattern(PatternInterface.Invoke)).Invoke(); w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Input); }
        // Buttons, switches and fields must not be cut off at the right edge.
        static void Inside(Window w, string page)
        {
            var root = (FrameworkElement)w.Content; var cut = Find<Control>(w).Where(c => c.IsVisible && c.IsTabStop && c.ActualWidth > 0 && c is ButtonBase or Slider or TextBox).Where(c => { var r = c.TransformToAncestor(root).TransformBounds(new Rect(c.RenderSize)); return r.Left < 0 || r.Right > root.ActualWidth + 1; }).Select(c => c.GetType().Name + " " + System.Windows.Automation.AutomationProperties.GetName(c)).ToList();
            Checks.Is(cut.Count == 0, page + ": nothing is cut off at the edge", cut.Count == 0 ? null : string.Join(", ", cut));
        }
        static void Names(Window w, string page)
        {
            w.UpdateLayout();      // a reading may just have written a text anew, and until it is laid out it has no width
            var silent = new List<string>(); foreach (var c in Find<Control>(w).Where(c => c.IsVisible && c.Focusable && c.IsTabStop && c is ButtonBase or Slider or TextBox && c is not RepeatButton && c is not Thumb)) if (string.IsNullOrWhiteSpace(UIElementAutomationPeer.CreatePeerForElement(c)?.GetName())) silent.Add(c.GetType().Name);
            Checks.Is(silent.Count == 0, page + ": every control has a name for screen readers", silent.Count == 0 ? null : string.Join(",", silent)); var cut = Find<TextBlock>(w).Where(t => t.IsVisible && (t.ActualWidth < 9 && t.Text.Length > 2 || t.ActualWidth < 24 && t.Text.Length > 5)).Select(t => t.Text).ToList(); Checks.Is(cut.Count == 0, page + ": no text is squeezed", cut.Count == 0 ? null : string.Join(" | ", cut));
        }
    }
}
