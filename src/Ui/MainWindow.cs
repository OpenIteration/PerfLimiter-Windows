// The window: overview, apps, goals (GoalsPage.cs), performance, battery and cooling, this PC, settings.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PerfLimiter.Ui
{
    // Name, value, one line of detail and the graph.
    internal sealed class Tile : Border
    {
        readonly TextBlock value, detail; internal readonly Graph Graph; readonly string name;
        internal Tile(string title, string brush, History h, string unit, double top)
        {
            name = title; value = U.T("–", 26, brush, true); detail = U.T("", 12.5, "Text2"); detail.TextAlignment = TextAlignment.Right; Graph = new Graph(h, title, brush, unit, top);
            var c = U.Card(U.V(8, U.Cols("Auto,*", 12, U.V(0, U.T(title, 13, "Text2"), value), detail), Graph), 14); CornerRadius = c.CornerRadius; Padding = c.Padding; BorderThickness = c.BorderThickness; var inside = c.Child; c.Child = null; Child = inside;
            SetResourceReference(BackgroundProperty, "Card"); SetResourceReference(BorderBrushProperty, "Line");
        }
        internal void Set(string v, string d, double at) { value.Text = v; detail.Text = d; U.Named(value, name + " " + v); Graph.Refresh(at); }
    }

    internal sealed class AppRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged; internal string Path; internal App App; internal double Load; internal long Bytes;
        string name = "", cpu = "", memory = "", gpu = "", badge = ""; ImageSource picture;
        void Put<T>(ref T field, T v, string which) { if (Equals(field, v)) return; field = v; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(which)); }
        public string Name { get => name; set => Put(ref name, value, nameof(Name)); } public string Cpu { get => cpu; set => Put(ref cpu, value, nameof(Cpu)); } public string Memory { get => memory; set => Put(ref memory, value, nameof(Memory)); }
        public string Gpu { get => gpu; set => Put(ref gpu, value, nameof(Gpu)); } public string Badge { get => badge; set => Put(ref badge, value, nameof(Badge)); } public ImageSource Picture { get => picture; set => Put(ref picture, value, nameof(Picture)); }
        public string Spoken => $"{Name}, CPU {Cpu}, memory {Memory}" + (Badge.Length > 0 ? ", " + Badge : "");
    }

    internal sealed partial class MainWindow : Window
    {
        internal static readonly (string Id, string Name, string Glyph)[] Pages = { ("overview", "Overview", "\uE9D9"), ("replay", "Replay", "\uE81C"), ("apps", "Apps", "\uE71D"), ("goals", "Goals", "\uE7C1"), ("performance", "Performance", "\uE945"), ("ai", "Local AI", "\uE99A"), ("cooling", "Cooling & power", "\uE9CA"), ("battery", "Battery", "\uE83F"), ("pc", "This PC", "\uE977"), ("settings", "Settings", "\uE713") };
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        readonly Shell shell; readonly Engine e; readonly RunDesk runs = new(); readonly ContentControl page = new(); readonly Dictionary<string, RadioButton> nav = new(); readonly Border note; readonly TextBlock noteText = U.T("", 13.5), noteIcon = U.Icon("\uE946", 16); readonly Button noteAct = U.Btn("", null); Action noteDoes; readonly DispatcherTimer noteEnd = new() { Interval = TimeSpan.FromSeconds(8) };
        Action refresh, devices; internal string Current { get; private set; } string update; internal string Update { set { update = value; if (Current == "settings") Go("settings"); } }

        internal MainWindow(Shell s)
        {
            shell = s; e = s.Engine; replay = new ReplayPage(() => ReplayPage.Take(e)); Title = "PerfLimiter"; Width = 1020; Height = 720; MinWidth = 780; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterScreen; UseLayoutRounding = true; FontSize = 14; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            var area = SystemParameters.WorkArea; Width = Math.Min(Width, area.Width - 16); Height = Math.Min(Height, area.Height - 16);
            Icon = Picture(Processes.OwnPath); SetResourceReference(ForegroundProperty, "Text");
            var left = new StackPanel { Margin = new Thickness(8, 10, 8, 8) };
            foreach (var p in Pages) { var b = U.Styled(new RadioButton { Content = p.Name, Tag = p.Glyph, GroupName = "nav" }, "Nav"); U.Named(b, p.Name); string id = p.Id; b.Checked += (_, _) => Go(id); nav[id] = b; left.Children.Add(b); }
            Palette.Attach(this, e, left);
            var shut = U.Btn("\uE711", () => note.Visibility = Visibility.Collapsed, "BtnPlain"); shut.SetResourceReference(FontFamilyProperty, "Icons"); shut.MinHeight = 28; shut.Padding = new Thickness(8, 4, 8, 4); U.Named(shut, "Close message");
            note = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(14, 8, 8, 8), Margin = new Thickness(24, 0, 24, 14), Visibility = Visibility.Collapsed, Child = U.Cols("Auto,*,Auto,Auto", 10, noteIcon, noteText, noteAct, shut) }; noteAct.Click += (_, _) => { note.Visibility = Visibility.Collapsed; noteDoes?.Invoke(); }; note.SetResourceReference(Border.BackgroundProperty, "Raised"); note.SetResourceReference(Border.BorderBrushProperty, "Line");
            noteEnd.Tick += (_, _) => { noteEnd.Stop(); note.Visibility = Visibility.Collapsed; noteDoes = null; };
            var right = new Grid(); right.RowDefinitions.Add(new RowDefinition()); right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(note, 1); right.Children.Add(page); right.Children.Add(note); page.Focusable = false;
            // In a narrow window the menu shows only its icons, as in the apps of Windows itself.
            var all = U.Cols("226,*", 0, left, right); Content = all; bool? narrow = null;
            void Fit() { bool n = (ActualWidth > 0 ? ActualWidth : Width) < 920; if (n == narrow) return; narrow = n; all.ColumnDefinitions[0].Width = new GridLength(n ? 60 : 226); foreach (var p in Pages) { nav[p.Id].Content = n ? null : p.Name; nav[p.Id].ToolTip = n ? p.Name : null; } }
            Fit(); SizeChanged += (_, _) => Fit();
            SourceInitialized += (_, _) => Theme.Dress(this, false); Closed += (_, _) => devices = null; Closed += (_, _) => { refresh = null; noteEnd.Stop(); }; Go("overview");
        }
        /// act and does: a button in the message, such as Undo, for as long as the message is there.
        internal void Note(string text, bool problem, string act = null, Action does = null) { noteAct.Content = act; noteDoes = does; noteAct.Visibility = act == null ? Visibility.Collapsed : Visibility.Visible; noteIcon.Text = problem ? "\uE7BA" : "\uE946"; noteIcon.SetResourceReference(TextBlock.ForegroundProperty, problem ? "Bad" : "AccentText"); note.Visibility = Visibility.Visible; noteText.Text = ""; U.Say(noteText, text); noteEnd.Stop(); if (!problem) noteEnd.Start(); }
        internal void Refresh() { if (IsVisible && WindowState != WindowState.Minimized) refresh?.Invoke(); }
        /// A device came or went while the window exists. The open page looks again; otherwise the next one does.
        internal async void DevicesChanged() { if (devices != null) { devices(); return; } e.Forget(); if (await Task.Run(() => e.Rescan()) && Current == "performance") Go("performance"); }

        internal object Body => page.Content;
        internal void Go(string id)
        {
            Current = id; if (nav[id].IsChecked != true) { nav[id].IsChecked = true; return; }
            refresh = devices = null; UIElement body = id switch { "replay" => Past(), "apps" => Apps(), "goals" => GoalsPage(), "performance" => Performance(), "ai" => Scroll("Local AI", null, new CompareRuns(runs, (text, bad) => Note(text, bad), () => Process.Start(new ProcessStartInfo("https://github.com/" + Updates.Repo + "/blob/main/docs/compare-runs.md") { UseShellExecute = true })), ModelCard()), "cooling" => Cooling(), "battery" => BatteryPage(), "pc" => ThisPc(), "settings" => SettingsPage(), _ => Overview() };
            page.Content = body; refresh?.Invoke(); if (!Theme.Moves) return;
            var move = new TranslateTransform(0, 14); body.RenderTransform = move; var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var d = TimeSpan.FromMilliseconds(160);
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, d) { EasingFunction = ease }); body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, d) { FillBehavior = FillBehavior.Stop });
        }
        static UIElement Scroll(string title, UIElement head, params UIElement[] all)
        {
            var top = U.Cols("*,Auto", 12, U.T(title, 26, "Text", true), head ?? new Grid()); top.Margin = new Thickness(0, 0, 0, 16);
            var v = U.V(12, all); v.Children.Insert(0, top); if (all.Length > 0 && all[0] is FrameworkElement f) f.Margin = new Thickness(0); v.Margin = new Thickness(24, 14, 24, 24); v.MaxWidth = 980;
            return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = v, Focusable = false };
        }
        // Kept while the window is open. It is given the readings and no engine.
        readonly ReplayPage replay;
        UIElement Past() { var (head, body) = replay.Build(); refresh = replay.Refresh; return replay.Frame((ScrollViewer)Scroll("Replay", head, body)); }
        static Grid Pair(UIElement a, UIElement b) => U.Cols("*,*", 12, a, b);
        /// Work that may wait for Windows runs next to the window, never in it.
        async void Do(Func<string> work, string done, Button b = null)
        {
            string Safely() { try { return work(); } catch (Exception x) when (x is Win32Exception or InvalidOperationException or TimeoutException or System.IO.IOException or UnauthorizedAccessException) { return x.Message; } }
            if (b != null) b.IsEnabled = false; string bad = await Task.Run(new Func<string>(Safely)); if (b != null) b.IsEnabled = true;
            if (bad != null) Note(bad, true); else if (done != null) Note(done, false); shell.Refresh();
        }

        internal static List<string> ChangedList(Engine e)
        {
            var l = new List<string>(); if (e.Running is { } goal) l.Add(goal.Line); else if (e.Profile != Profile.All[0]) l.Add(e.Custom ? $"Maximum processor state {e.Profile.CpuMax}%" + (e.Profile.Boost == 0 ? ", boost off" : "") : "Profile: " + e.Profile.Name);
            foreach (var r in e.ActiveRules()) l.Add($"{r.Name}: at most {r.Percent}% CPU" + (r.Covered < r.Total ? $" for {r.Covered} of {r.Total} processes" : "")); if (e.GpuLimit.On) l.Add(e.GpuLimit.Instead is int other ? $"GPU: the driver now has {other / 1000.0:0} W, not the {e.GpuLimit.Milliwatts / 1000.0:0} W that was set" : $"GPU: at most {e.GpuLimit.Milliwatts / 1000.0:0} W"); if (e.RestoreOwed) l.Add("Some Windows power settings are not put back yet"); if (Awake.Left(DateTime.UtcNow) is { } left) l.Add("Keeping the PC awake, " + left); return l;
        }

        // ---- overview
        UIElement Overview()
        {
            var cpu = new Tile("CPU", "Cpu", e.Cpu, "%", 100); var gpu = new Tile("Graphics", "Gpu", e.Gpu, "%", 100); var mem = new Tile("Memory", "Mem", e.Memory, "%", 100); var chip = new Tile("Graphics temperature", "Heat", e.ChipHeat, " °C", 110); var zone = new Tile("Firmware zone", "Heat", e.ZoneHeat, " °C", 110); var all = new[] { cpu, gpu, mem, chip, zone };
            var range = U.Segments("Time shown", new (string, bool, Action)[] { ("2 minutes", true, () => { foreach (var t in all) t.Graph.Hour = false; }), ("1 hour", false, () => { foreach (var t in all) t.Graph.Hour = true; }) });
            var changed = U.V(4); var measured = U.V(4); Engine.Effect shownEffect = e.LastEffect; Measured(measured, shownEffect); var free = U.Btn("Release everything", () => shell.ReleaseAll()); free.VerticalAlignment = VerticalAlignment.Top; var facts = new StackPanel(); var (pending, stop, ways, waysNow) = WaysBack(); string before = null, factsBefore = null;
            refresh = () =>
            {
                var r = e.Now; cpu.Set(U.N(r.Cpu, "%"), string.Join("\n", new[] { U.N(r.Mhz / 1000, " GHz", "0.00"), U.N(r.CpuWatts, " W", "0.0") }.Where(x => x != "–")), r.At);
                var g = e.Gpus.All.OrderByDescending(x => double.IsNaN(x.Load) ? -1 : x.Load).FirstOrDefault(); gpu.Set(g == null ? "–" : U.N(g.Load, "%"), g == null ? "Windows reports no\ngraphics hardware" : g.DedicatedTotal > 1L << 28 ? U.Gb(g.DedicatedUsed) + "\nof " + U.Gb(g.DedicatedTotal) : g.SharedUsed >= 0 ? U.Gb(g.SharedUsed) + "\nshared memory" : "", r.At);
                mem.Set(U.N(r.Memory, "%"), U.Gb(r.MemoryUsed) + "\nof " + U.Gb(r.MemoryTotal), r.At);
                chip.Set(U.N(r.Chip.Value, " °C"), r.Chip.Any ? r.Chip.Name : "No graphics sensor\nWindows can read", r.At);
                zone.Set(U.N(r.Firmware.Value, " °C"), r.Firmware.Any ? r.Firmware.Name + "\nnot the CPU core" : "Windows reports\nno firmware zone", r.At);
                var list = ChangedList(e); string now = string.Join("|", list); free.IsEnabled = e.Changed; waysNow();
                if (now != before) { before = now; changed.Children.Clear(); changed.Children.Add(U.T(list.Count == 0 ? "Nothing is changed" : "Changed by PerfLimiter", 15, "Text", true)); foreach (string x in list.DefaultIfEmpty("Windows and your PC’s maker are in charge. Choose a profile or limit an app to change something.")) changed.Children.Add(U.T(x, 13.5, "Text2")); }
                if (e.LastEffect != shownEffect) { shownEffect = e.LastEffect; Measured(measured, shownEffect); }
                var f = Facts(r); string ff = string.Join("|", f.Select(x => x.Item1 + x.Item2)); if (ff == factsBefore) return; factsBefore = ff; facts.Children.Clear(); foreach (var x in f) { var row = U.Cols("190,*", 12, U.T(x.Item1, 13.5, "Text2"), U.T(x.Item2, 13.5)); row.Margin = new Thickness(0, 3, 0, 3); facts.Children.Add(row); }
            };
            return Scroll("Overview", range, U.V(0, pending, U.Card(U.V(14, U.Cols("*,Auto", 16, changed, U.V(0, stop, free)), ways, measured))), Pair(cpu, gpu), mem, Pair(chip, zone), U.Card(facts));
        }
        // The last effect check, before and after.
        static void Measured(StackPanel into, Engine.Effect x)
        {
            into.Children.Clear(); into.Visibility = x == null ? Visibility.Collapsed : Visibility.Visible; if (x == null) return;
            Grid Row(string a, string b, string c, string brush) { return U.Cols("190,*,*", 12, U.T(a, 13.5, "Text2"), U.T(b, 13.5, brush), U.T(c, 13.5, brush)); }
            into.Children.Add(U.T($"Last effect check, {x.Made:HH:mm}, {x.For}", 14, "Text", true));
            into.Children.Add(Row("", "Without the setting", "With the setting", "Text2"));
            foreach (var row in x.Rows()) into.Children.Add(Row(row.Label, row.Without, row.With, "Text"));
            into.Children.Add(U.T(x.Verdict, 13, "Text2"));
        }
        List<(string, string)> Facts(Reading r)
        {
            var f = new List<(string, string)> { ("Processor", $"{Engine.CpuName}, {Environment.ProcessorCount} logical processors") };
            foreach (var g in e.Gpus.All) f.Add((e.Gpus.All.Count > 1 && g.Integrated ? "Integrated graphics" : "Graphics", string.Join(", ", new[] { g.Name, U.N(g.Temperature, " °C"), double.IsNaN(g.Watts) ? U.N(g.PowerShare, "% of maximum power") : U.N(g.Watts, " W"), double.IsNaN(g.FanRpm) ? U.N(g.FanShare, "% fan") : U.N(g.FanRpm, " rpm fan"), U.N(g.Clock, " MHz") }.Where(x => x != "–"))));
            foreach (var g in e.Gpus.All) { string which = e.Gpus.All.Count > 1 ? " of " + g.Name : ""; f.Add(("Engines" + which, Gpus.EngineText(g.Engines))); f.Add(("Graphics memory" + which, Gpus.MemoryText(g))); }
            f.Add(("Committed memory", $"{U.Gb(r.CommitUsed)} of {U.Gb(r.CommitTotal)}")); f.Add(("Your processes", r.Processes.ToString("N0"))); if (r.Battery is { } b) f.Add(("Battery", U.N(b.Percent, "%") + (b.PluggedIn ? ", plugged in" : ""))); return f;
        }

        // ---- apps
        static readonly Dictionary<string, ImageSource> pictures = new(StringComparer.OrdinalIgnoreCase);
        // New pictures are read one after the other, on one thread. Known ones need no work at all.
        static Task loading = Task.CompletedTask;
        static ImageSource Picture(string path)
        {
            lock (pictures) if (pictures.TryGetValue(path, out var known)) return known; ImageSource s = null;
            try { using var i = System.Drawing.Icon.ExtractAssociatedIcon(path); if (i != null) { s = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); } }
            catch (Exception x) when (x is ArgumentException or System.IO.IOException or Win32Exception or UnauthorizedAccessException or COMException) { }
            lock (pictures) return pictures[path] = s;
        }
        string sort = "cpu", filter = ""; string chosen;
        UIElement Apps()
        {
            var rows = new ObservableCollection<AppRow>(); var list = new ListBox { ItemsSource = rows, BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch }; list.SetResourceReference(ItemsControl.ItemTemplateProperty, "AppRow"); list.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "AppItem"); ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); U.Named(list, "Running apps");
            var find = U.Styled(new TextBox { Text = filter, Width = 210 }, "Field"); U.Named(find, "Search apps"); var hint = U.T("Search", 14, "Text2"); hint.Margin = new Thickness(11, 0, 0, 1); hint.IsHitTestVisible = false; var search = new Grid { Children = { find, hint }, VerticalAlignment = VerticalAlignment.Center }; void Hint() => hint.Visibility = find.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; Hint();
            var detail = new ContentControl { Focusable = false }; int n = 0; Action<App> live = null;
            void Fill(bool order)
            {
                var want = e.Table.Apps.Where(a => a.Blocked == null || !a.Blocked.StartsWith("Windows protects", StringComparison.Ordinal)).Where(a => filter.Length == 0 || a.Name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0 || a.Path.EndsWith(filter + ".exe", StringComparison.OrdinalIgnoreCase)).ToList();
                var known = rows.ToDictionary(r => r.Path, StringComparer.OrdinalIgnoreCase); var keep = new HashSet<string>(want.Select(a => a.Path), StringComparer.OrdinalIgnoreCase); for (int i = rows.Count - 1; i >= 0; i--) if (!keep.Contains(rows[i].Path)) rows.RemoveAt(i);
                foreach (var a in want)
                {
                    if (!known.TryGetValue(a.Path, out var r)) { r = new AppRow { Path = a.Path }; rows.Add(r); order = true; var fresh = r; lock (pictures) if (pictures.TryGetValue(a.Path, out var ready)) { r.Picture = ready; fresh = null; } if (fresh != null) loading = loading.ContinueWith(_ => { var p = Picture(fresh.Path); Dispatcher.BeginInvoke(new Action(() => fresh.Picture = p), DispatcherPriority.Background); }, TaskScheduler.Default); }
                    r.App = a; r.Name = a.Parts.Count > 1 ? $"{a.Name}  ({a.Parts.Count})" : a.Name; r.Load = double.IsNaN(a.Cpu) ? 0 : a.Cpu; r.Bytes = a.Memory; r.Cpu = U.N(a.Cpu, "%", a.Cpu >= 9.95 ? "0" : "0.0"); r.Memory = U.Gb(a.Memory); r.Gpu = double.IsNaN(a.Gpu) ? "–" : U.N(a.Gpu, "%"); var rule = e.RuleFor(a.Path); r.Badge = rule is { Percent: > 0, Covered: > 0 } ? $"≤ {rule.Percent}%" : "";
                }
                if (!order) return; var sorted = (sort switch { "memory" => rows.OrderByDescending(r => r.Bytes), "name" => rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase), _ => rows.OrderByDescending(r => Math.Round(r.Load, 1)).ThenByDescending(r => r.App.Window).ThenByDescending(r => r.Bytes) }).ToList();
                for (int i = 0; i < sorted.Count; i++) { int at = rows.IndexOf(sorted[i]); if (at != i) rows.Move(at, i); }
            }
            find.TextChanged += (_, _) => { filter = find.Text.Trim(); Hint(); Fill(true); };
            list.SelectionChanged += (_, _) => { if (list.SelectedItem is AppRow r) { chosen = r.Path; (detail.Content, live) = Detail(r.App); } };
            var order = U.Segments("Sort by", new (string, bool, Action)[] { ("CPU", sort == "cpu", () => { sort = "cpu"; Fill(true); }), ("Memory", sort == "memory", () => { sort = "memory"; Fill(true); }), ("Name", sort == "name", () => { sort = "name"; Fill(true); }) });
            refresh = () => { Fill(n++ % 5 == 0 && !list.IsMouseOver && !list.IsKeyboardFocusWithin); if (chosen != null) { if (list.SelectedItem == null && rows.FirstOrDefault(r => r.Path == chosen) is { } again) list.SelectedItem = again; live?.Invoke(e.Table.Find(chosen)); } };
            detail.Content = U.Card(U.V(6, U.T("Choose an app", 15, "Text", true), U.T("Give it a share of the processor, or get a message when it uses too much memory. All processes of an app count together.", 13.5, "Text2")));
            TextBlock Head(string t) { var x = U.T(t, 12.5, "Text2"); x.TextAlignment = TextAlignment.Right; return x; }
            var heads = U.Cols("*,62,78,58", 0, U.T("App", 12.5, "Text2"), Head("CPU"), Head("Memory"), Head("GPU")); heads.Margin = new Thickness(8, 10, 26, 4);
            var left = new DockPanel { Margin = new Thickness(24, 14, 6, 12) }; var top = U.Cols("*,Auto", 12, U.T("Apps", 26, "Text", true), search); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(order, Dock.Top); order.Margin = new Thickness(0, 14, 0, 0); DockPanel.SetDock(heads, Dock.Top); left.Children.Add(top); left.Children.Add(order); left.Children.Add(heads); left.Children.Add(list);
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) }); var side = new ScrollViewer { Content = detail, Margin = new Thickness(8, 66, 20, 12), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; Grid.SetColumn(side, 1); g.Children.Add(left); g.Children.Add(side); return g;
        }
        (UIElement, Action<App>) Detail(App a)
        {
            string path = a.Path; var rule = e.RuleFor(path); var use = U.T("", 13.5, "Text2"); void Use(App now) => use.Text = now == null ? "Not running." : $"CPU {U.N(now.Cpu, "%", "0.0")}   Memory {U.Gb(now.Memory)}" + (now.GpuMemory > 0 ? $"   Video memory {U.Gb(now.GpuMemory)}" : "");
            if (a.Blocked != null) return (U.Card(U.V(8, U.T(a.Name, 16, "Text", true), use, U.T((a.Blocked + " " + Processes.WayOut(a.Blocked)).Trim(), 13.5, "Text2"))), Use);
            var state = U.T("", 13, "Text2"); var share = U.T("", 20, "AccentText", true); int cores = Environment.ProcessorCount; double value = rule is { Percent: > 0 } ? rule.Percent : 50; void Share() => share.Text = $"{value:0}%";
            var slide = U.Slide("CPU limit in percent", 5, 95, value, 1, v => { value = v; Share(); }); Share(); int minutes = 0; var apply = U.Btn("Limit CPU", null, "BtnAccent"); var free = U.Btn("Release", () => Do(() => e.Limit(path, 0), null)); apply.Click += (_, _) => { int v = (int)value, m = minutes; Do(() => e.Limit(path, v, m) is { } bad ? (bad + " " + Processes.WayOut(bad)).Trim() : null, null, apply); };
            var time = U.Segments("How long", new (string, bool, Action)[] { ("While it runs", true, () => minutes = 0), ("15 minutes", false, () => minutes = 15) }); var forget = U.Btn("Forget the saved rule", () => Do(() => e.Forget(path), "The rule is deleted.")); AtLeft(forget);
            var keep = U.Toggle("Every time this app runs", Rule.KeepText(rule), rule?.Keep == true, on => Do(() => { e.KeepRule(path, on); return null; }, null)); var kept = (TextBlock)((StackPanel)keep.Content).Children[1];
            var gb = U.Styled(new TextBox { Text = (rule is { AlertMb: > 0 } ? rule.AlertMb / 1024.0 : Math.Max(1, Math.Round(a.Memory / 1073741824.0 * 1.5, 1))).ToString("0.#"), Width = 76 }, "Field"); U.Named(gb, "Memory alert in gigabytes");
            CheckBox alert = null; void Alert() { bool on = alert.IsChecked == true; if (!Rule.TryGigabytes(gb.Text, out double x)) { if (on) { alert.IsChecked = false; Note("Type a size in GB, for example 4.", true); } return; } Do(() => { e.Alert(path, on ? (long)(x * 1024) : 0); return null; }, null); } alert = U.Toggle("Memory alert", "Private memory in RAM, as in Task Manager", rule is { AlertMb: > 0 }, _ => Alert()); gb.LostKeyboardFocus += (_, _) => { if (alert.IsChecked == true) Alert(); };
            var lasts = U.T(Rule.AlertText(rule), 12.5, "Text2"); var quietFor = U.T("", 12.5, "Text2"); var snooze = U.Btn("Snooze for 1 hour", null); AtLeft(snooze); snooze.Visibility = rule is { AlertMb: > 0 } ? Visibility.Visible : Visibility.Collapsed; var back = U.T("", 12.5, "Text2");
            snooze.Click += (_, _) => Do(() => { e.Snooze(path, e.SnoozeLeft(path) > 0 ? 0 : Engine.SnoozeMinutes); return null; }, null);
            void Live(App now)
            {
                Use(now); if (now == null) { apply.IsEnabled = false; return; }
                var r = e.RuleFor(path); bool on = r is { Percent: > 0, Covered: > 0 }; if (keep.IsChecked != (r?.Keep == true)) keep.IsChecked = r?.Keep == true; kept.Text = Rule.KeepText(r); lasts.Text = Rule.AlertText(r);      // “Forget the saved rule” switches it off
                free.IsEnabled = on; back.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (on) back.Text = GivenBack.App(r.Percent, r.Keep, r.AlertMb > 0); apply.IsEnabled = !on || r.Percent != (int)value || r.Until > 0 != minutes > 0; forget.Visibility = r is { Keep: true, Percent: > 0 } ? Visibility.Visible : Visibility.Collapsed; double left = on && r.Until > 0 ? Math.Max(0, r.Until - e.Now.At) : 0; apply.Content = on ? "Change" : "Limit CPU";
                double quiet = e.SnoozeLeft(path); snooze.Visibility = r is { AlertMb: > 0 } ? Visibility.Visible : Visibility.Collapsed; snooze.Content = quiet > 0 ? "Warn again now" : "Snooze for 1 hour";
                quietFor.Text = quiet > 0 ? $"The memory warning is quiet for {Math.Ceiling(quiet):0} more min, or until PerfLimiter quits." : ""; quietFor.Visibility = quiet > 0 ? Visibility.Visible : Visibility.Collapsed;
                state.Text = r is { Paused: true } ? $"Released. Your saved {r.Percent}% limit applies again when the app is closed and opened, or when you choose Limit CPU." : (left > 0 ? $"{Math.Ceiling(left / 60):0} min left. " : "") + (!on ? (r?.Problem is { } why ? (why + " " + Processes.WayOut(why)).Trim() : $"A share of all {cores} logical processors together. The app gets slower while it needs more.") : r.Covered == r.Total ? $"On. At most {r.Percent}%" + (r.Total == 1 ? "." : $" for all {r.Total} processes.") : $"On for {r.Covered} of {r.Total} processes. {r.Problem} Close and reopen the app with “Every time this app runs” on, and new processes join from the start.");
            }
            return (U.V(12, U.Card(U.V(10, U.T(a.Name, 16, "Text", true), use, U.Cols("*,Auto", 8, U.T("CPU limit", 14, "Text", true), share), U.WithBox(slide, "CPU limit in percent, typed"), time, U.H(8, apply, free), back, state, keep, forget)), U.Card(U.V(8, alert, U.H(8, gb, U.T("GB, all processes together", 13, "Text2")), lasts, snooze, quietFor))), Live);
        }

        // ---- performance
        UIElement Performance()
        {
            var about = U.T("", 13.5, "Text2"); var radios = new Dictionary<string, RadioButton>(); bool quiet = false;
            foreach (var p in Profile.All)
            {
                var b = U.Styled(new RadioButton { GroupName = "profile", Margin = new Thickness(p == Profile.All[0] ? 0 : 4, 0, p == Profile.All[4] ? 0 : 4, 0), Content = U.V(5, AtLeft(U.Icon(p.Glyph, 20, "AccentText")), U.T(p.Name, 14, "Text", true), U.T(p.Summary, 12.5, "Text2")) }, "Choice"); U.Named(b, p.Name + ". " + p.Summary);
                var pick = p; b.Checked += (_, _) => { if (!quiet) Do(() => e.SetProfile(pick), null); }; radios[p.Id] = b;
            }
            var cards = U.Cols("*,*,*,*,*", 0, radios.Values.ToArray<UIElement>());
            double max = e.Custom ? e.Profile.CpuMax : 100; var number = U.T($"{max:0}%", 20, "AccentText", true); var slide = U.Slide("Maximum processor state in percent", 20, 100, max, 1, v => { max = v; number.Text = $"{v:0}%"; }); bool off = e.Custom && e.Profile.Boost == 0; var boost = U.Toggle("Processor boost off", "Asks Windows to leave turbo boost out. A policy, not a measured speed. Usually the biggest step to a cooler, quieter PC.", off, on => off = on);
            var apply = U.Btn("Apply", null, "BtnAccent"); apply.Click += (_, _) => { int m = (int)max; bool o = off; Do(() => e.SetCpu(m, o), null, apply); };
            var result = U.T("Runs all cores for about seven seconds, twice with the setting and twice without it, and compares the work done.", 13, "Text2"); var test = U.Btn("Check the effect", null); test.Click += async (_, _) =>
            {
                test.IsEnabled = false; result.Text = "Measuring. Please don’t start anything heavy."; var (x, why, stopped) = await Task.Run(() => e.CheckEffect()); test.IsEnabled = true; if (x == null) { result.Text = why; if (stopped) { Note(why, true); shell.Refresh(); } return; }
                string mhz = double.IsNaN(x.MhzWith) || double.IsNaN(x.MhzWithout) ? "" : $" Processor speed {x.MhzWith / 1000:0.0} GHz instead of {x.MhzWithout / 1000:0.0} GHz."; result.Text = (x.Clear ? "Measured here: " : "") + x.Verdict + mhz + " The Overview keeps the result.";
            };
            var gpus = U.V(10); foreach (var g in e.Gpus.All) gpus.Children.Add(GpuCard(g)); if (e.Gpus.All.Count == 0) gpus.Children.Add(U.Card(U.V(4, U.T("GPU power limit", 15, "Text", true), U.T("Windows reports no graphics hardware on this PC.", 13.5, "Text2"))));
            var plan = U.V(0); string planBefore = null; int minutes = e.AwakeMinutes; var remains = U.T("", 13, "Text2");
            var awake = U.V(6, U.T("Keep the PC awake", 14, "Text", true), U.Segments("How long to keep the PC awake", new (string, bool, Action)[] { ("Until released", minutes == 0, () => e.KeepAwakeFor(0)), ("1 hour", minutes == 60, () => e.KeepAwakeFor(60)), ("4 hours", minutes == 240, () => e.KeepAwakeFor(240)) }), remains);
            refresh = () =>
            {
                quiet = true; foreach (var r in radios) { bool on = !e.Custom && e.Profile.Id == r.Key; if (r.Value.IsChecked != on) r.Value.IsChecked = on; } quiet = false; about.Text = e.Custom ? $"Your own setting is on: maximum processor state {e.Profile.CpuMax}%" + (e.Profile.Boost == 0 ? ", boost off." : ".") : e.Profile.Detail; test.Visibility = result.Visibility = PowerPlan.Changed ? Visibility.Visible : Visibility.Collapsed;
                awake.Visibility = e.Profile.Awake && e.Running?.Pending == null ? Visibility.Visible : Visibility.Collapsed; remains.Text = Awake.Left(DateTime.UtcNow) is { } left ? "Kept awake, " + left + "." : "The time is over: Windows may let the PC sleep. Choose a time to start again.";
                var state = e.PowerState(); string key = string.Join("|", state.Select(x => x.Label + x.Value)); if (key == planBefore) return; planBefore = key;
                plan.Children.Clear(); plan.Children.Add(U.T("What Windows has now", 15, "Text", true)); foreach (var x in state) { var row = U.Cols("190,*", 12, U.T(x.Label, 13.5, "Text2"), U.T(x.Value, 13.5)); row.Margin = new Thickness(0, 6, 0, 0); plan.Children.Add(row); }
            };
            return Scroll("Performance", null, cards, about, awake, U.Cols("Auto,*", 14, test, result), U.Card(plan), U.Card(U.V(10, U.Cols("*,Auto", 8, U.V(2, U.T("Maximum processor state", 15, "Text", true), U.T("A Windows policy for the whole processor: a request, not a measured speed and not the CPU use. Processors may round it or overrule it.", 13, "Text2")), number), U.WithBox(slide, "Maximum processor state in percent, typed"), boost, AtLeft(apply))), gpus, AtLeft(U.Btn("Local AI: compare runs, and will a model fit", () => Go("ai"))));
        }
        static UIElement AtLeft(FrameworkElement x) { x.HorizontalAlignment = HorizontalAlignment.Left; return x; }
        static readonly Dictionary<string, int> gpuBefore = new();      // the limit each card had before PerfLimiter
        // Typed numbers in, an estimate out. Nothing is read from a file and nothing is kept.
        UIElement ModelCard()
        {
            var answer = U.T("", 13.5); AutomationProperties.SetLiveSetting(answer, AutomationLiveSetting.Polite);
            var body = U.V(8, U.V(2, U.T("Will a local AI model fit in video memory?", 15, "Text", true), U.T("An estimate from four numbers in the model’s description. It measures nothing.", 13, "Text2")));
            TextBox Field(string label, string spoken)
            {
                var box = U.Styled(new TextBox { Width = 110, MaxLength = 9 }, "Field"); U.Named(box, spoken); body.Children.Add(U.Cols("190,Auto", 12, U.T(label, 13.5), box)); return box;
            }
            var size = Field("Model file, GB", "Size of the model file in GB"); var layers = Field("Layers", "Number of layers of the model"); var context = Field("Context length", "Context length in tokens"); var width = Field("Embedding width", "Embedding width of the model");
            body.Children.Add(AtLeft(U.Btn("Estimate", () => answer.Text = ModelMemory.Say(size.Text, layers.Text, context.Text, width.Text, e.Gpus.All)))); body.Children.Add(answer);
            return U.Card(body);
        }
        UIElement GpuCard(Gpu g)
        {
            var c = Report.Checks(e).SkipWhile(x => x.Area != g.Name).FirstOrDefault(x => x.Area == "GPU power limit"); if (g.Nv is not { Usual: > 0 } n || n.Min >= Math.Min(n.Usual, n.Limit) && !(e.GpuLimit.On && e.GpuLimit.Uuid == n.Uuid))
            {
                string why = g.Nv is { Usual: > 0 } low && low.Min < low.Usual ? $"The limit is {low.Limit / 1000.0:0} W, the lowest the driver allows, so there is nothing to lower." : c?.Text;
                var off = U.V(4, U.T("GPU power limit", 15, "Text", true), U.T(g.Name + ". " + why, 13.5, "Text2")); Instead(off, c?.Tool, "Graphics maker", "performance"); return U.Card(off);
            }
            // Nobody has tried this on a real card yet, so it stays shut until the person opens it.
            bool on = e.GpuLimit.On && e.GpuLimit.Uuid == n.Uuid; if (!on) gpuBefore[n.Uuid] = n.Limit; if (!e.Settings.Is("gpu.experimental") && !on) return U.Card(U.V(8, U.T("GPU power limit", 15, "Text", true), U.T($"{g.Name}. The driver reports an adjustable limit of {n.Limit / 1000.0:0} W. PerfLimiter can lower it, but the project has tested that with a simulated card only.", 13.5, "Text2"), AtLeft(U.Btn("Allow this experimental control", () => { e.Settings.Set("gpu.experimental", true); Go("performance"); }))));
            double top = Math.Min(n.Usual, gpuBefore.TryGetValue(n.Uuid, out int had) ? had : n.Limit) / 1000.0, w = (on ? e.GpuLimit.Milliwatts : n.Limit) / 1000.0; var number = U.T($"{w:0} W", 20, "AccentText", true); var slide = U.Slide("GPU power limit in watts", Math.Ceiling(n.Min / 1000.0), Math.Floor(top), w, 1, v => { w = v; number.Text = $"{v:0} W"; });
            var apply = U.Btn("Apply", null, "BtnAccent"); apply.Click += (_, _) => { int mw = (int)(w * 1000); Do(() => e.GpuLimit.Set(n.Uuid, mw), "The driver confirmed the limit.", apply); }; var free = U.Btn("Release", async () => { string bad = await Task.Run(() => e.GpuLimit.Release()); if (bad != null) Note(bad, true); else Note(e.GpuLimit.Left > 0 ? $"The driver had another limit, {e.GpuLimit.Left / 1000.0:0} W, and it was left in place." : "The earlier limit is back.", false); shell.Refresh(); });
            return U.Card(U.V(10, U.Cols("*,Auto", 8, U.V(2, U.T("GPU power limit", 15, "Text", true), U.T($"{g.Name}. The card’s default limit: {n.Usual / 1000.0:0} W. Limit before: {top:0} W. PerfLimiter only lowers it. Lower means less heat and noise, and lower frame rates or slower AI. Windows asks for administrator rights. This control has not been tried on a real card by the project yet.", 13, "Text2")), number), U.WithBox(slide, "GPU power limit in watts, typed", watts: true), U.H(8, apply, free)));
        }

        // ---- advice: the tool that helps, who publishes it, where it lives, and the way there
        static void Suggest(StackPanel body, Advice a)
        {
            var head = U.T(a.Tool.Name + "  ·  " + a.Match + (a.Running ? "  ·  Running now" : a.Installed ? "  ·  Installed" : ""), 13.5, "Text", true); head.Margin = new Thickness(0, 12, 0, 0); body.Children.Add(head);
            body.Children.Add(U.T($"Publisher: {a.Tool.Publisher}. Website: {a.Tool.Host}.", 12.5, "Text2"));
            body.Children.Add(U.T((a.Running || a.Installed ? "You already have it: open it from the Start menu. " : "") + a.Text, 13, "Text2"));
            var page = U.Btn("Official page: " + a.Tool.Host, () => Open(a.Tool.Url)); U.Named(page, $"Open the official page of {a.Tool.Name} at {a.Tool.Host}"); var both = U.H(8, page); if (a.Tool.Guide.Length > 0) { var g = U.Btn("Instructions", () => Open(a.Tool.Guide)); U.Named(g, "Open instructions for " + a.Tool.Name); g.Margin = new Thickness(8, 0, 0, 0); both.Children.Add(g); } both.Margin = new Thickness(0, 8, 0, 0); body.Children.Add(both);
        }
        // Under a control that is off: the tool that fits, and a way to look again after installing or changing something.
        void Instead(StackPanel body, string tool, string match, string here)
        {
            if ((e.Hardware ?? new Inventory()).Advise(tool, match) is not { } a) return;
            Suggest(body, a);
            var again = U.Btn("Look again", null); U.Named(again, "Look at this PC again, for " + a.Tool.Name); AtLeft(again); again.Margin = new Thickness(0, 8, 0, 0); body.Children.Add(again);
            again.Click += async (_, _) =>
            {
                again.IsEnabled = false; try { await Task.Run(() => e.Look()); } catch (Exception x) when (x is Win32Exception or System.IO.IOException or UnauthorizedAccessException or InvalidOperationException) { Note("The scan stopped. " + x.Message, true); }
                again.IsEnabled = true; if (Current == here) Go(here);
            };
        }

        // ---- cooling and power: one card per device, with what it reports, what can be changed, and otherwise the way that leads further
        static void Open(string url) { if (Catalog.Allowed(url)) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        UIElement Cooling()
        {
            var name = U.T("Looking at your PC…", 15, "Text", true); var sum = U.T("Reads only. Nothing is changed and no device gets a command.", 13.5, "Text2"); var shared = U.T("Some fans here share one control or one speed signal: they change together, and one number stands for the group.", 13, "Text2"); shared.Visibility = Visibility.Collapsed; var list = U.V(12); var live = new Dictionary<string, TextBlock>(); var told = new Dictionary<string, TextBlock>(); var ticking = new List<Action>(); string shape = null; Action mine = null; var again = U.Btn("Scan my PC", null);
            var find = U.Styled(new TextBox { Width = 240, MaxLength = 40, HorizontalAlignment = HorizontalAlignment.Left }, "Field"); U.Named(find, "Find a device by name, connection or value"); find.TextChanged += (_, _) => { shape = null; mine?.Invoke(); };
            async void Look(bool say)
            {
                again.IsEnabled = false; Inventory v = null; try { v = await Task.Run(() => e.Look()); } catch (Exception x) when (x is Win32Exception or System.IO.IOException or UnauthorizedAccessException or InvalidOperationException) { Note("The scan stopped. " + x.Message, true); } again.IsEnabled = true;
                if (refresh != mine || v == null) return; shape = null; mine(); if (say) Note(sum.Text, false);
            }
            again.Click += (_, _) => Look(true); devices = () => Look(false);
            refresh = mine = () =>
            {
                if (e.Hardware == null) return; var s = e.Scan(); string now = string.Join("|", s.Devices.Select(d => d.Key + d.Route + string.Join(",", d.Channels.Select(c => c.Key)) + string.Join(",", d.Advice.Select(a => a.Tool?.Id + a.Running))));
                if (now != shape) { shape = now; name.Text = s.Pc; sum.Text = s.Summary; shared.Visibility = s.Shared ? Visibility.Visible : Visibility.Collapsed; Build(s); }
                else foreach (var d in s.Devices) foreach (var c in d.Channels)
                {
                    if (live.TryGetValue(d.Key + c.Key, out var t) && t.Text != c.Shown) t.Text = c.Shown;
                    if (told.TryGetValue(d.Key + c.Key, out var w) && w.Text != About(c)) w.Text = About(c);
                }
                foreach (var tick in ticking) tick();
            };
            // Why there is no value, where it comes from, how sure that is, when it was read, and what PerfLimiter has set.
            static string About(Channel c) => (c.Failure is { } why ? "Why no value: " + why + " " : c.Reason.Length > 0 ? c.Reason + " " : "") + "Source: " + c.Source + ", " + Sample.Say(c.Sample.Confidence) + "." + (c.Trail.Length > 0 ? " " + c.Trail : "") + " " + c.Change.Text + ".";
            void Build(Scan s)
            {
                list.Children.Clear(); live.Clear(); told.Clear(); ticking.Clear();
                void Put(UIElement c, double above = 10) { ((FrameworkElement)c).Margin = new Thickness(0, above, 0, 0); list.Children.Add(c); }
                void Head(string title) { var h = U.T(title, 16, "Text", true); h.Margin = new Thickness(2, 10, 0, 0); list.Children.Add(h); }
                var pins = e.Pinned; string words = find.Text.Trim(); var found = s.Devices.Where(d => Shelf.Matches(d, words)).ToList();
                if (words.Length > 0 && found.Count == 0) Put(U.T("No device matches what you typed.", 13.5, "Text2"));
                var first = found.Where(d => pins.Contains(d.Key)).ToList(); if (first.Count > 0) { Head("Pinned"); foreach (var d in first) Put(Card(d)); }
                foreach (var (kind, title) in new[] { ("fans", "Fans and coolers"), ("graphics", "Graphics cards"), ("power", "Power supply"), ("sensors", "Sensors"), ("other", "Other devices") })
                {
                    if (!s.Devices.Any(d => d.Kind == kind)) continue; var some = found.Where(d => d.Kind == kind && !pins.Contains(d.Key)).ToList();
                    bool help = kind == "fans" && words.Length == 0 && !e.Hardware.Virtual; if (some.Count == 0 && !help) continue;
                    Head(title); foreach (var d in some) Put(Card(d));
                    if (help) Put(Bios());
                    if (help && !e.Hardware.Laptop) { Put(PowerCable()); Put(Plugs()); }
                }
                if (words.Length == 0) { Head("GPU power"); Put(GpuPower()); Head("Compatibility"); Put(Compatibility()); }
                var foot = U.T("Tool suggestions were checked on " + Catalog.Checked + ". They show that a tool exists, not that it fits your exact model. PerfLimiter downloads nothing and sends nothing.", 12.5, "Text2"); foot.Margin = new Thickness(2, 12, 0, 0); list.Children.Add(foot);
            }
            Border Card(Device d)
            {
                string tone = d.Route is Route.Available or Route.Group ? "Good" : d.Route is Route.NoSignal or Route.Unknown or Route.NeedsDriver ? "Text2" : "AccentText"; var body = U.V(8, U.Cols("*,Auto", 12, d.Link.Length == 0 ? U.T(d.Name, 15, "Text", true) : U.V(1, U.T(d.Name, 15, "Text", true), U.T(d.Link, 12.5, "Text2")), U.T(Device.Say(d.Route), 12.5, tone, true)), U.T(d.Reason, 13.5, "Text2"), U.T($"Run by {d.Owner}. From here: {d.Can}. Next: {d.Next}.", 12.5, "Text2"));
                if (d.Primary == Act.Restore) { var back = AtLeft(U.Btn("Restore automatic cooling", () => shell.RestoreCooling(), "BtnAccent")); ((FrameworkElement)back).Margin = new Thickness(0, 8, 0, 0); body.Children.Add(back); }
                foreach (var c in d.Channels)
                {
                    var v = U.T(c.Sample.Shown, 13.5, "Text", true); live[d.Key + c.Key] = v; var about = U.T(About(c), 12.5, "Text2"); told[d.Key + c.Key] = about; var row = U.Cols("170,130,*", 12, U.T(c.Name, 13.5), v, about); row.Margin = new Thickness(0, 6, 0, 0); foreach (FrameworkElement x in row.Children) x.VerticalAlignment = VerticalAlignment.Top; body.Children.Add(row);
                }
                if (d.Page != null) { var go = AtLeft(U.Btn("Open the control", () => Go(d.Page))); ((FrameworkElement)go).Margin = new Thickness(0, 8, 0, 0); U.Named(go, "Open the control for " + d.Name); body.Children.Add(go); }
                if (d.Askable)
                {
                    var ask = U.Btn(d.Channels.Count > 0 ? "Read again" : "Read this controller", null); U.Named(ask, "Read the values of " + d.Name + " once"); var line = AtLeft(ask); ((FrameworkElement)line).Margin = new Thickness(0, 8, 0, 0); body.Children.Add(line);
                    ask.Click += async (_, _) => { ask.IsEnabled = false; string bad = await Task.Run(() => e.AskHub()); ask.IsEnabled = true; if (refresh != mine) return; shape = null; mine(); Note(bad ?? "The controller answered. Nothing was changed.", bad != null); };
                }
                foreach (var a in d.Advice)
                {
                    if (a.Tool == null) { body.Children.Add(Gap(U.T(a.Text, 13, "Text2"))); continue; }
                    Suggest(body, a);
                }
                bool pinned = e.Pinned.Contains(d.Key); var pin = U.Btn(pinned ? "Unpin" : "Pin to the top", () => { e.Pinned = Shelf.Flip(e.Pinned, d.Key); shape = null; mine(); }); U.Named(pin, (pinned ? "Unpin " : "Pin to the top: ") + d.Name);
                var under = AtLeft(pin); ((FrameworkElement)under).Margin = new Thickness(0, 8, 0, 0); body.Children.Add(under);
                return U.Card(body);
            }
            // What can be done about the power of each graphics card. The control itself is on the Performance page.
            Border GpuPower()
            {
                var body = U.V(6); var checks = Report.Checks(e).Where(c => c.Area == "GPU power limit").ToList(); int i = 0;
                foreach (var g in e.Gpus.All)
                {
                    var card = g; string Drawn() => "Drawn now: " + (double.IsNaN(card.Watts) ? U.N(card.PowerShare, "% of its maximum") : U.N(card.Watts, " W")) + (e.GpuLimit.On && card.Nv?.Uuid == e.GpuLimit.Uuid ? $". PerfLimiter asked for at most {e.GpuLimit.Milliwatts / 1000.0:0} W" + (e.GpuLimit.Instead == null ? ", put back on release." : ", but the driver no longer has that.") : ".");
                    var drawn = U.T(Drawn(), 13, "Text2"); ticking.Add(() => drawn.Text = Drawn());
                    var c = i < checks.Count ? checks[i++] : null; body.Children.Add(U.V(2, U.T(g.Name, 14, "Text", true), drawn, U.T(c == null ? "No control." : c.State == Support.Works ? c.Text : "Control locked. " + c.Text, 13, "Text2")));
                }
                if (e.Gpus.All.Count == 0) body.Children.Add(U.T("Windows reports no graphics hardware on this PC.", 13.5, "Text2"));
                if (checks.Any(c => c.State == Support.Works)) body.Children.Add(AtLeft(U.Btn("Open GPU power on Performance", () => Go("performance"))));
                return U.Card(body);
            }
            // The lines about cooling and power from the list on This PC.
            Border Compatibility()
            {
                var body = U.V(6);
                foreach (var c in Report.Checks(e).Where(x => x.Area is "Fans and cooling" or "Firmware temperature zone" or "CPU power" or "Charge limit")) body.Children.Add(U.V(2, U.T(c.Area, 14, "Text", true), U.T(Report.Why(c), 13, "Text2")));
                body.Children.Add(AtLeft(U.Btn("See the whole list", () => Go("pc"))));
                return U.Card(body);
            }
            // A fan that only gets power can't be found by any program: the person can write it down.
            Border PowerCable()
            {
                var name = U.Styled(new TextBox { Width = 150, MaxLength = 24 }, "Field"); U.Named(name, "Name of a fan that has only a power cable, for example Front fan");
                var add = U.Btn("Add", () => { var all = e.PowerOnly; if (Seen.CleanName(name.Text) is not { } fan) { Note("Type a short name for the fan, for example Front fan.", true); return; } all.RemoveAll(x => string.Equals(x, fan, StringComparison.OrdinalIgnoreCase)); if (all.Count >= 16) { Note("16 fans are enough for this list.", true); return; } all.Add(fan); e.PowerOnly = all; shape = null; mine(); }); U.Named(add, "Add this fan as connected to power only"); add.Margin = new Thickness(8, 0, 0, 0);
                var row = U.H(0, name, add); if (e.PowerOnly.Count > 0) { var no = U.Btn("Remove all", () => { e.PowerOnly = new(); shape = null; mine(); }); U.Named(no, "Remove all fans you described as connected to power only"); no.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(no); } row.Margin = new Thickness(0, 8, 0, 0);
                return U.Card(U.V(4, U.T("A fan on a power cable only", 15, "Text", true), U.T("Write down a fan that gets its power straight from the power supply. " + Powered.Need, 13, "Text2"), U.T(Powered.PowerOff, 13, "Text2"), Gap(U.T("Name of the fan", 12.5, "Text2")), row));
            }
            // What the way a fan is connected means for reading and changing it.
            Border Plugs()
            {
                var body = U.V(4, U.T("How a fan is connected", 15, "Text", true), U.T("PerfLimiter can’t see wires. Switch the PC off and unplug it before you look or change anything inside.", 13, "Text2"));
                foreach (var p in Connection.All) { var row = U.Cols("170,*", 12, U.T(p.Name, 13.5), U.T(p.Text, 12.5, "Text2")); row.Margin = new Thickness(0, 6, 0, 0); body.Children.Add(row); }
                return U.Card(body);
            }
            // What only the BIOS shows can be written down here, next to what Windows shows.
            Border Bios()
            {
                var name = U.Styled(new TextBox { Width = 150, MaxLength = 24 }, "Field"); U.Named(name, "Name of the fan in the BIOS, for example CHA_FAN1"); var rpm = U.Styled(new TextBox { Width = 90, MaxLength = 5, Margin = new Thickness(8, 0, 0, 0) }, "Field"); U.Named(rpm, "Its speed in the BIOS, in rpm");
                var add = U.Btn("Add", () => { var all = e.Bios; if (Seen.Make(name.Text, rpm.Text, DateTime.Now) is not { } s) { Note("Type the name as the BIOS shows it, and the speed as a number.", true); return; } all.RemoveAll(x => string.Equals(x.Name, s.Name, StringComparison.OrdinalIgnoreCase)); if (all.Count >= 16) { Note("16 fans are enough for this list.", true); return; } all.Add(s); e.Bios = all; shape = null; mine(); }); U.Named(add, "Add this fan"); add.Margin = new Thickness(8, 0, 0, 0);
                var row = U.H(0, name, rpm, add); if (e.Bios.Count > 0) { var no = U.Btn("Remove all", () => { e.Bios = new(); shape = null; mine(); }); U.Named(no, "Remove all fans you typed in"); no.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(no); } row.Margin = new Thickness(0, 8, 0, 0);
                var copy = U.Btn("Copy checklist", () => { try { Clipboard.SetText(Checklist.Make(e.Hardware)); Note("Copied. Paste it where you can print it or take it with you.", false); } catch (COMException) { Note("Another program is using the clipboard. Try again.", true); } });
                var more = U.H(0, copy); if (Checklist.Support(e.Hardware) is { } page) { var go = U.Btn("Board maker’s support page", () => Open(page)); U.Named(go, "Open the support page of the board maker, " + new Uri(page).Host); go.Margin = new Thickness(8, 0, 0, 0); more.Children.Add(go); } more.Margin = new Thickness(0, 8, 0, 0);
                return U.Card(U.V(4, U.T("Compare with the BIOS", 15, "Text", true), U.T("The setup of your PC often shows more fans than Windows. Look there the next time you restart, usually under Hardware Monitor, Q-Fan or Smart Fan. Common names are CPU_FAN, CPU_OPT, CHA_FAN1, SYS_FAN1 and AIO_PUMP. Then note here what you saw. PerfLimiter doesn’t restart your PC and changes nothing there.", 13, "Text2"), Gap(U.T("Name and speed in rpm", 12.5, "Text2")), row, more));
            }
            static UIElement Gap(TextBlock t) { t.Margin = new Thickness(0, 12, 0, 0); return t; }
            if (e.Hardware == null) Look(false); return Scroll("Cooling & power", again, U.Card(U.V(4, name, sum, shared)), find, list);
        }

        // ---- battery
        UIElement BatteryPage()
        {
            var box = new ContentControl { Focusable = false }; string before = null;
            var remind = U.Card(U.Toggle($"Remind me at {ChargeReminder.Level}%", "A message while the PC is plugged in and the battery has reached that level. PerfLimiter can’t stop the charging.", e.Settings.Is("charge.remind"), on => e.Settings.Set("charge.remind", on)));
            refresh = () =>
            {
                var b = e.Now.Battery; string now = b == null ? "none" : $"{b.Percent}{b.Watts:0.0}{b.PluggedIn}{b.Charging}"; if (now == before) return; before = now; remind.Visibility = b == null ? Visibility.Collapsed : Visibility.Visible; if (b == null) { box.Content = U.Card(U.V(4, U.T("No battery", 15, "Text", true), U.T("This PC runs on mains power.", 13.5, "Text2"))); return; }
                UIElement Line(string a, string v) => U.Cols("190,*", 12, U.T(a, 13.5, "Text2"), U.T(v, 13.5)); string power = double.IsNaN(b.Watts) || Math.Abs(b.Watts) < .05 ? b.PluggedIn ? "Plugged in, not charging" : "–" : b.Watts > 0 ? $"Charging with {b.Watts:0.0} W" : $"Using {-b.Watts:0.0} W from the battery";
                box.Content = U.Card(U.V(8, U.T(U.N(b.Percent, "%"), 30, "Good", true), Line("Now", power), Line("Capacity left", double.IsNaN(b.Health) ? "Not reported by this battery" : $"{b.Health:0}% of new ({b.Full / 1000.0:0.0} of {b.Design / 1000.0:0.0} Wh)"), Line("Charge cycles", b.Cycles > 0 ? b.Cycles.ToString("N0") : "Not reported by this battery"), Line("Voltage", U.N(b.Volts, " V", "0.0"))));
            };
            var why = Report.Checks(e).Where(c => c.Area is "Charge limit").Select(c => (UIElement)U.Card(U.V(4, U.T(c.Area, 15, "Text", true), U.T(c.Text, 13.5, "Text2"))));
            return Scroll("Battery", U.Btn("Fans and sensors", () => Go("cooling")), new UIElement[] { box, remind }.Concat(why).ToArray());
        }

        // ---- this PC
        static UIElement Aside(TextBlock t) { t.Margin = new Thickness(16, 0, 0, 0); return t; }
        UIElement ThisPc()
        {
            var all = U.V(0); foreach (var c in Report.Checks(e))
            {
                var (glyph, brush, word) = c.State == Support.Works ? ("\uE73E", "Good", "Control") : c.State == Support.ReadOnly ? ("\uE7B3", "AccentText", "Reading") : ("\uE711", "Text2", "Not available"); var i = U.Icon(glyph, 15, brush); i.VerticalAlignment = VerticalAlignment.Top; i.Margin = new Thickness(0, 3, 0, 0);
                var what = U.V(1, U.T(c.Area, 14, "Text", true), U.T(Report.Why(c), 13, "Text2")); Instead(what, c.Tool, c.Tool is "hwinfo" ? "Reads only" : "Graphics maker", "pc"); var row = U.Cols("26,*,Auto", 0, i, what, Aside(U.T(word, 12.5, brush))); row.Margin = new Thickness(0, 9, 0, 9); all.Children.Add(row);
            }
            var copy = U.Btn("Copy report", () => { try { Clipboard.SetText(Report.Text(e)); Note("Copied. It contains no names, serial numbers or file paths.", false); } catch (COMException) { Note("Another program is using the clipboard. Try again.", true); } });
            var save = U.Btn("Save report", null); save.Click += async (_, _) =>
            {
                var to = new Microsoft.Win32.SaveFileDialog { FileName = "PerfLimiter-report-" + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".txt", DefaultExt = ".txt", Filter = "Text file (*.txt)|*.txt" }; if (to.ShowDialog(this) != true) return;
                save.IsEnabled = false; string file = to.FileName, bad = await Task.Run(() => Report.Save(file, Report.Text(e))); save.IsEnabled = true;
                Note(bad ?? "Saved. It contains no names, serial numbers or file paths.", bad != null);
            };
            var text = U.Styled(new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 12.5, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed }, "Field"); U.Named(text, "Compatibility report"); Button show = null; show = U.Btn("Show report", async () => { if (text.IsVisible) { text.Visibility = Visibility.Collapsed; show.Content = "Show report"; return; } text.Text = await Task.Run(() => Report.Text(e)); text.Visibility = Visibility.Visible; show.Content = "Hide report"; });
            return Scroll("This PC", U.H(8, show, copy, save), text, U.Card(U.V(2, U.T(Report.Windows, 15, "Text", true), U.T($"{Engine.CpuName}, {Environment.ProcessorCount} logical processors, {U.Gb(e.Now.MemoryTotal)} memory", 13.5, "Text2"))), U.Card(all));
        }

        // ---- settings
        UIElement SettingsPage()
        {
            var s = e.Settings; string theme = s["theme"]; UIElement Row(string t, string d, UIElement x) => U.Cols("*,Auto", 16, U.V(2, U.T(t), U.T(d, 12.5, "Text2")), x); void Web(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            var look = U.Segments("Appearance", new (string, bool, Action)[] { ("Windows", theme is "" or "system", () => shell.SetTheme("system")), ("Light", theme == "light", () => shell.SetTheme("light")), ("Dark", theme == "dark", () => shell.SetTheme("dark")) });
            var check = update == null ? U.Btn("Check now", () => shell.LookForUpdate(true)) : U.Btn("See version " + update, () => Web(Updates.Page + update), "BtnAccent");
            var notes = U.Btn("Release notes", () => Web(Updates.Page + Program.Version)); U.Named(notes, "Open the release notes of this version on GitHub");
            return Scroll("Settings", null, U.Card(Row("Appearance", "Follows Windows unless you choose.", look)),
                U.Card(U.V(12, U.Toggle("Start with Windows", "Opens in the tray when you sign in.", Startup.On, on => { try { Startup.On = on; } catch (UnauthorizedAccessException) { Note("Windows didn’t allow this change.", true); } }), U.Toggle("Use the last profile again at the start", "Off: PerfLimiter always starts with everything unchanged.", s.Is("profile.keep"), on => s.Set("profile.keep", on)), U.Toggle("Quit when the window is closed", "Off: it keeps running next to the clock, so that limits stay on.", s.Is("close.quits"), on => s.Set("close.quits", on)))),
                U.Card(U.V(12, U.Toggle("Look for updates once a day", "Asks GitHub for the list of versions. Nothing about your PC is sent and nothing is downloaded by itself.", s.Is("updates"), on => s.Set("updates", on)), Row("PerfLimiter " + Program.Version, "Free and open source, MIT license. This build is unsigned.", check))),
                U.Card(U.V(8, Row("Release channel: " + Updates.Channel(Program.Version), "What changed in this version is in its release notes.", notes), U.T(Updates.HowToCheck(Program.Version), 12.5, "Text2"))),
                U.H(8, U.Btn("Source code", () => Web("https://github.com/" + Updates.Repo)), U.Btn("Report a problem", () => Web("https://github.com/" + Updates.Repo + "/issues/new"))));
        }
    }
}
