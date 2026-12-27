// The page Replay and the search with Ctrl+K: first the parts that only calculate, with described readings, then the real page in the real window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PerfLimiter.Ui;

namespace PerfLimiter.Tests
{
    internal static class ReplayChecks
    {
        static readonly DateTime day = new DateTime(2026, 12, 26, 14, 0, 0, DateTimeKind.Local);
        static History Filled(int from, int to, Func<int, double> value) { var h = new History(); for (int i = from; i <= to; i++) h.Add(i, value(i)); return h; }
        static Replay.Lane Cpu(History h) => Replay.Lane.Of(h, "CPU", "%", "Cpu", 100, 5);
        static Replay.Past Past(double now, IEnumerable<Replay.Happening> noted, params Replay.Lane[] lanes) => Replay.Past.Make(now, day.ToUniversalTime(), lanes, noted ?? new Replay.Happening[0], new History.Mark[0]);
        static Replay.Happening Event(double at, string text) => new() { At = at, To = at, Text = text };

        internal static void Run() { Series(); Later(); Changes(); Events(); Moving(); Searching(); }

        static void Series()
        {
            var steady = Cpu(Filled(0, 600, _ => 50)); var now = steady.At(600); var old = steady.At(305.5); var fine = steady.At(590.4);
            Checks.Is(steady.Runs.Count == 1 && now.Any && !now.Mean && now.Age == 0 && old.Any && old.Mean && old.Value == 50 && Math.Abs(old.Age - 5.5) < 1e-9 && !fine.Mean && Math.Abs(fine.Age - .4) < 1e-9, "replay: averages and detail make one series, and each value has its age", $"{steady.Runs.Count} {old.Age} {fine.Age}");
            var rising = Cpu(Filled(0, 60, i => i)); Checks.Is(rising.At(30.9).Value == 30 && !rising.At(-1).Any, "replay: a value never comes from later, and there is none before the first");
            var hole = Cpu(Filled(0, 600, i => i is >= 100 and <= 130 ? double.NaN : 50)); Checks.Is(hole.Runs.Count == 2 && !hole.At(115).Any && hole.At(95).Any && hole.At(145).Any, "replay: missing readings stay missing", hole.Runs.Count);
            var h = Filled(0, 100, _ => 20); for (int i = 1000; i <= 1100; i++) h.Add(i, 80); var slept = Cpu(h); var p = Past(1100, null, slept);
            Checks.Is(slept.Runs.Count == 2 && !slept.At(500).Any && slept.At(100).Value == 20 && slept.At(1000).Value == 80, "replay: a sleep is a gap, not a line", slept.Runs.Count);
            Checks.Is(p.Events.Count == 1 && p.Events[0].At == 100 && p.Events[0].To == 999 && p.Events[0].Text == "No readings for 15 min. The PC may have been asleep", "replay: and an event", string.Join(" / ", p.Events.Select(x => x.At + " " + x.Text)));
            var two = new History(); for (int i = 0; i <= 60; i++) two.Add(i, 40, "a", "Card A"); for (int i = 61; i <= 120; i++) two.Add(i, 70, "b", "Card B");
            var chip = Replay.Lane.Of(two, "Graphics temperature", " °C", "Heat", 110, 3); p = Past(120, null, chip);
            Checks.Is(chip.Runs.Count == 2 && chip.At(60.5).Source == "Card A" && chip.At(60.5).Value == 40 && chip.At(61).Source == "Card B" && p.Events.Single().Text == "Graphics temperature now comes from Card B, before from Card A" && p.Events[0].At == 61, "replay: another sensor starts a new line and is an event", chip.Runs.Count);
            Checks.Is(Replay.Compare(p, 60, 120).Rows[0].Outcome == Replay.Outcome.OtherSensor, "replay: two sensors are never compared");
            var part = Cpu(Filled(0, 20, i => i <= 10 ? 10 : 30)).Between(0, 20); Checks.Is(part.Count == 20 && part.Seconds == 20 && part.Mean == 20 && part.Low == 10 && part.High == 30 && Math.Abs(part.Spread - 10) < 1e-9, "replay: average, lowest and highest of a span", $"{part.Count} {part.Seconds} {part.Mean}");
            var none = Past(5, null, Cpu(new History()), Cpu(Filled(0, 5, _ => double.NaN))); Checks.Is(none.Lanes.Count == 0 && none.Missing.Count == 2 && none.Events.Count == 0 && none.Table(0, 5, 1).Count == 1, "replay: a PC without readings gives an empty picture", none.Table(0, 5, 1).Count);
            Checks.Is(Replay.About(default) == "no reading" && Replay.About(new Replay.Found { Any = true, Mean = true, Length = 10, Age = 4, Source = "Card A" }) == "10 s average, 4 s old, Card A" && Replay.About(new Replay.Found { Any = true, Age = .5 }) == "", "replay: age and source in words"); Checks.Is(Replay.Ago(42) == "42 s ago" && Replay.Ago(1664) == "28 min ago" && Replay.Ago(7200) == "2 h ago" && Replay.Long(300) == "5 min", "replay: how long ago, in words", Replay.Ago(1664));
            var table = steady.At(300); Checks.Is(Replay.Full(steady, table) == "50% (10 s average)" && Replay.Full(steady, default) == "no reading" && Replay.Full(chip, chip.At(60.5)) == "40 °C (Card A)", "replay: a value is said with its age, its kind and its sensor", Replay.Full(steady, table));
        }

        /// The past must not change while it gets older: the same instant asked again when only averages are left of it.
        static void Later()
        {
            var h = Filled(0, 108, _ => 90); h.Add(3000, 5); var fresh = Cpu(h).At(3000); for (int i = 3001; i <= 3200; i++) h.Add(i, 5); var l = Cpu(h); var woken = l.At(3010);
            Checks.Is(fresh.Value == 5 && (!l.At(3000).Any || l.At(3000).Value == 5) && woken.Any && woken.Value == 5 && l.At(108).Value == 90 && l.Between(2980, 2999).Count == 0 && l.Between(100, 2999).Seconds == 8, "replay: what was read before a sleep never counts after it, also not 200 s later", $"{l.At(3000).Value} {woken.Value} {l.Between(100, 2999).Seconds}");
            foreach (int end in new[] { 60, 300 })
            {
                l = Cpu(Filled(0, end, i => i is >= 33 and <= 40 ? double.NaN : 50)); Checks.Is(l.Runs.Count == 2 && !l.At(33.5).Any && !l.At(39.5).Any && l.Between(33, 40).Seconds == 0, $"replay: eight missing readings are a gap, {end - 40} s later", $"{l.Runs.Count} {l.Between(33, 40).Seconds}");
                h = Filled(0, 33, _ => 50); for (int i = 51; i <= end + 30; i++) h.Add(i, 50); var p = Past(end + 30, null, Cpu(h)); l = p.Lanes[0];
                Checks.Is(l.Runs.Count == 2 && !l.At(45).Any && l.Between(33, 51).Seconds == 1 && p.Events.Count == 1 && p.Events[0].At == 33, $"replay: so is a stop of all readings, {end - 21} s later, and it stays an event", $"{l.Runs.Count} {l.Between(33, 51).Seconds} {p.Events.Count}");
            }
            // Where the averages end and the detail begins nothing is left out or counted twice, wherever that falls.
            bool whole = true, even = true; for (int s = 0; s < 12; s++) { int n = 600 + s; l = Cpu(Filled(0, n, i => i == n - 125 ? 100 : 10)); var all = l.Runs[0].Spots; whole &= l.Runs.Count == 1 && l.Between(0, n).Seconds == n && Enumerable.Range(1, all.Count - 1).All(i => all[i].From == all[i - 1].At); even &= l.Between(n - 140, n - 110).Mean < 17; }
            Checks.Is(whole && even, "replay: averages and detail meet without a hole, and one peak there counts for its own second");
            h = new History(); for (int i = 0; i <= 300; i += 3) h.Add(i, i < 150 ? 10 : 20); l = Cpu(h); Checks.Is(l.Runs.Count == 1 && l.Between(0, 300).Seconds == 300, "replay: a reading every three seconds, as in the tray, is no gap", l.Runs.Count);
            var twins = new History(); for (int i = 0; i <= 60; i++) twins.Add(i, 50, "a", "Card"); for (int i = 61; i <= 120; i++) twins.Add(i, 70, "b", "Card"); var two = Past(120, null, Replay.Lane.Of(twins, "Graphics temperature", " °C", "Heat", 110, 3));
            Checks.Is(Replay.Compare(two, 60, 120).Rows[0].Outcome == Replay.Outcome.OtherSensor && two.Events.Single().Text == "Graphics temperature now comes from Card (2 of 2), before from Card (1 of 2)", "replay: two cards of one model are two sensors", string.Join(" / ", two.Events.Select(x => x.Text)));
        }

        static void Changes()
        {
            var cpu = Cpu(Filled(0, 120, i => i <= 60 ? 10 : 70)); var memory = Replay.Lane.Of(Filled(0, 120, i => i <= 60 ? 40 : 41), "Memory", "%", "Mem", 100, 2); var p = Past(120, new[] { Event(30, "Plugged in"), Event(61, "Profile: Quiet") }, cpu, memory); var c = Replay.Compare(p, 120, 60);
            Checks.Is(c.Problem == null && c.Start == 0 && c.From == 60 && c.To == 120 && c.Rows[0].Outcome == Replay.Outcome.Different && c.Rows[0].Text == "60 points higher" && c.Rows[1].Text == "About the same" && c.Summary == "CPU 60 points higher.", "what changed: against the same length of time just before", c.Summary);
            Checks.Is(c.During.Single().Text == "Profile: Quiet" && c.Earlier.Single().Text == "Plugged in" && Replay.Coincidence.Contains("does not show that one caused the other") && !c.Summary.Contains("because"), "what changed: events are listed as coincidence, never as a cause");
            Checks.Is(Replay.Compare(p, 10, 11).Problem != null && Replay.Compare(p, 0, 60).Problem.StartsWith("Nothing was recorded just before"), "what changed: too short, or nothing before, is said");
            var restless = Past(120, null, Cpu(Filled(0, 120, i => i <= 60 ? (i % 2 == 0 ? 0 : 60) : (i % 2 == 0 ? 10 : 80)))); var u = Replay.Compare(restless, 60, 120).Rows[0]; Checks.Is(u.Outcome == Replay.Outcome.Unsure && u.Text == "15 points higher, but it often varies this much", "what changed: a difference inside the usual ups and downs is not called clear", u.Text);
            var few = Replay.Compare(Past(600, null, Cpu(Filled(0, 600, i => i <= 300 ? 10 : 90))), 300, 315).Rows[0]; Checks.Is(few.Outcome == Replay.Outcome.TooFew && few.During.Averaged, "what changed: two averages are too few", $"{few.Before.Count} {few.During.Count}");
            var h = Filled(0, 60, _ => 10); for (int i = 100; i <= 120; i++) h.Add(i, 90); Checks.Is(Replay.Compare(Past(120, null, Cpu(h)), 60, 120).Rows[0].Outcome == Replay.Outcome.TooFew, "what changed: a span that was mostly not read is not compared");
        }

        static void Events()
        {
            var log = new Replay.Log(); var balanced = Profile.All[0]; var none = new Rule[0]; var rule = new Rule { Path = "C:\\example.exe", Name = "Example", Percent = 30, Covered = 1 };
            log.See(1, Replay.Facts(balanced, false, none, 0, null)); log.See(2, Replay.Facts(balanced, false, none, 0, null)); int silent = log.Get().Count;
            log.See(3, Replay.Facts(Profile.Find("quiet"), false, new[] { rule }, 0, null)); rule.Percent = 40; log.See(4, Replay.Facts(Profile.Find("quiet"), false, new[] { rule }, 200000, null)); log.See(5, Replay.Facts(balanced, false, none, 0, null));
            var said = log.Get().Select(x => x.At + " " + x.Text).ToList(); Checks.Is(silent == 0 && said.SequenceEqual(new[] { "3 Profile: Quiet", "3 Example: CPU limit 30%", "4 Example: CPU limit 40%", "4 GPU power limit 200 W", "5 Profile: Balanced", "5 Example: CPU limit off", "5 GPU power limit off" }), "events: only changes are noted, when they happen", string.Join(" / ", said));
            var battery = new BatteryState { PluggedIn = true }; log.See(6, Replay.Facts(balanced, false, none, 0, battery)); log.See(7, Replay.Facts(balanced, false, none, 0, new BatteryState())); rule.WarnedAt = 8; log.See(8, Replay.Facts(balanced, false, new[] { new Rule { Path = rule.Path, Name = "Example", WarnedAt = 8 } }, 0, new BatteryState()));
            log.See(9, Replay.Facts(balanced, false, none, 0, null)); log.See(10, Replay.Facts(balanced, false, none, 0, new BatteryState()));
            Checks.Is(log.Get().Skip(7).Select(x => x.At + " " + x.Text).SequenceEqual(new[] { "7 Running on battery", "8 Example: memory warning" }), "events: the power source and a memory warning. A battery that is not known for a while is no event", string.Join(" / ", log.Get().Skip(7).Select(x => x.At + " " + x.Text)));
            log.See(9000, Replay.Facts(Profile.Find("saver"), false, none, 0, new BatteryState())); Checks.Is(log.Get().Count == 1, "events: older than the graphs go back, they are dropped", log.Get().Count);
            for (int i = 0; i < 2000; i++) log.See(9001 + i, Replay.Facts(Profile.All[i % 2], false, none, 0, null)); Checks.Is(log.Get().Count == 400, "events: a setting that keeps flipping doesn't fill the memory", log.Get().Count);
            var marks = new[] { (100.0, 101.0, true), (101.3, 102.3, false), (102.6, 103.6, true), (103.9, 105.0, false) }.Select(m => new History.Mark { From = m.Item1, To = m.Item2, Strong = m.Item3, Label = (m.Item3 ? "Effect check, with the setting: " : "Effect check, without it: ") + "with 81%, without 100%" }).ToArray();
            var p = Replay.Past.Make(200, day.ToUniversalTime(), new[] { Cpu(Filled(0, 200, _ => 5)) }, new Replay.Happening[0], marks); Checks.Is(p.Events.Count == 1 && p.Events[0].Text == "Effect check: with 81%, without 100%" && p.Events[0].To == 105, "events: one effect check is one event", string.Join(" / ", p.Events.Select(x => x.Text)));
            // Sampling itself notes what the engine finds, and nothing on a PC where nothing changes.
            using var e = new Engine(); for (int i = 0; i < 3; i++) { e.Sample(); Thread.Sleep(150); } var taken = ReplayPage.Take(e); Checks.Is(taken.Now == e.Now.At && taken.Lanes.Any(l => l.Name == "Memory") && e.Past.Get().Count == 0, "replay: the picture is made of the readings the app has", string.Join(", ", taken.Lanes.Select(l => l.Name)) + "; missing " + string.Join(", ", taken.Missing));
        }

        static void Moving()
        {
            var lane = Cpu(Filled(0, 1200, i => i < 600 ? 20 : 80)); var p = Past(1200, new[] { Event(300, "one"), Event(900, "two") }, lane); var s = new Replay.Session(); s.Move(5); s.PinA(); bool empty = s.Live && s.A == null && !s.Step(1);
            Checks.Is(empty && s.Feed(p) && s.At == 1200 && s.Start == 600 && s.End == 1200, "time cursor: live follows the newest reading");
            s.Move(1150); var later = Past(1201, null, lane); bool still = !s.Live && !s.Feed(later) && s.Past == p && s.At == 1150 && s.End == 1200; s.Move(500); bool shown = s.At == 500 && s.Start == 200 && s.End == 800; s.Move(-50); bool first = s.At == p.First; s.Move(99999);
            Checks.Is(still && shown && first && s.At == 1200 && !s.Live, "time cursor: a past moment stands still, stays in view and never leaves the recorded time", $"{s.Start} {s.End}");
            bool back = s.Step(-1) && s.At == 900 && s.Here.Single().Text == "two" && s.Step(-1) && s.At == 300 && !s.Step(-1) && s.At == 300 && s.Step(1) && s.At == 900 && !s.Step(1); Checks.Is(back, "time cursor: steps from event to event and stops at the ends", s.At);
            s.PinA(); s.Move(1000); s.PinB(); s.Resume(later); Checks.Is(s.Live && s.A == 900 && s.B == 1000 && s.At == 1201, "time cursor: back to live keeps the two pins"); s.UpToHere(60); Checks.Is(s.Live && s.A == 1141 && s.B == 1201, "time cursor: the last minute can be compared while live");
            s.Feed(Past(9000, null, lane)); Checks.Is(s.A == null && s.B == null, "time cursor: pins older than the hour are let go"); s.Resume(p); s.Between(700, 400); Checks.Is(!s.Live && s.A == 700 && s.B == 400 && s.At == 400, "time cursor: a span can be drawn in both directions");
            var busy = Past(1200, new[] { Event(300, "one"), Event(300, "two"), Event(900, "three") }, lane); s = new Replay.Session(); s.Feed(busy); s.Step(-1); s.Step(-1);
            Checks.Is(s.At == 300 && s.Here.Select(x => x.Text).SequenceEqual(new[] { "one", "two" }) && s.Moments == 2 && !s.Step(-1) && busy.Table(0, 1200, 60).Count(l => l.Event != null) == 2 && busy.Table(0, 1200, 60).Any(l => l.Event == "one. two"), "time cursor: several events of one reading are shown together", s.Here.Count);
            var table = p.Table(0, 1200, 60); Checks.Is(table[0].Kind == "reading" && table.Single(l => l.Event == "one").Kind == "average", "replay: the table says which values are averages", table[0].Kind); Checks.Is(table.Count == 22 && table[0].At > table[1].At && table.Single(l => l.Event == "one").Cells[0] == "20%" && table[0].Clock == "14:00:00" && table[1].Clock == "13:59:00" && p.Clock(1140) == "13:59:00", "replay: the table has a line for each step of the clock and for each event", table.Count + " " + table[0].Clock);
        }

        static void Searching()
        {
            string First(string typed) => Palette.Rank(Palette.Known, typed).FirstOrDefault() is { } x ? x.Page + ": " + x.Title : null;
            var all = Palette.Rank(Palette.Known, "  "); Checks.Is(all.Count == Palette.Known.Length && all.Take(MainWindow.Pages.Length).Select(x => x.Title).SequenceEqual(MainWindow.Pages.Select(x => x.Name)) && all.Select(x => x.Page + x.Title).Distinct().Count() == all.Count, "search: nothing typed lists the pages first, then every control once", all.Count);
            var want = new[] { ("replay", "replay: Replay"), ("cpu lim", "apps: CPU limit for an app"), ("GPU POWER", "performance: GPU power limit"), ("dark", "settings: Appearance"), ("fans", "cooling: Cooling & power"), ("turbo", "performance: Processor boost (turbo) off"), ("bios", "cooling: Compare with the BIOS"), ("what changed", "replay: What changed?"), ("quiet", "performance: Quiet profile"), ("release", "overview: Release everything"), ("autostart", "settings: Start with Windows"),
                ("previous event", "replay: Previous event"), ("next event", "replay: Next event"), ("pin a", "replay: Pin A"), ("back to live", "replay: Back to live"), ("dark mode", "settings: Appearance"), ("disable turbo", "performance: Processor boost (turbo) off"), ("turn off turbo", "performance: Processor boost (turbo) off"), ("startup", "settings: Start with Windows"), ("start at login", "settings: Start with Windows"), ("copy checklist", "cooling: Copy checklist") };
            foreach (var (typed, title) in want) Checks.Is(First(typed) == title, "search: " + typed, First(typed)); Checks.Is(First("xyzzy") == null && First("cpu xyzzy") == null && First("&") != null, "search: every word has to fit"); bool Any(string typed, string page) => Palette.Rank(Palette.Known, typed).Any(x => x.Page == page); Checks.Is(Any("notifications", "battery") && Any("notifications", "apps") && Any("remove limit", "apps") && Any("gpu temperature", "replay") && Any("temperature", "cooling"), "search: other common words lead there too");
            var app = new Palette.Entry { Page = "apps", Title = "Example", App = "C:\\example.exe", Words = "app example.exe" }; var some = Palette.Known.Concat(new[] { app }); Checks.Is(!Palette.Rank(some, "").Contains(app) && Palette.Rank(some, "exam")[0] == app, "search: a running app is found once something is typed");
        }

        // ---- the real page. Whatever is done on it, the engine and Windows stay as they are.
        static IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in All<T>(c)) yield return x; } }
        static void Press(UIElement on, Key key) => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        // As Windows sends a key: first to the page as a whole, then to the part that has the focus.
        static void Down(UIElement on, Key key)
        {
            KeyEventArgs Of(RoutedEvent what) => new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), Environment.TickCount, key) { RoutedEvent = what };
            var first = Of(Keyboard.PreviewKeyDownEvent); on.RaiseEvent(first); if (!first.Handled) on.RaiseEvent(Of(Keyboard.KeyDownEvent));
        }
        internal static void Pages(Shell s, Dispatcher d, MainWindow w, Action<Window, Dispatcher, string> shoot, Action<Window, string> names, Action<Window, string> inside)
        {
            string State() => $"{s.Engine.Changed} {s.Engine.Profile.Id} {s.Engine.Custom} {PowerPlan.Changed} {s.Engine.GpuLimit.On} {s.Engine.ActiveRules().Length} {string.Join("|", s.Engine.Settings.Rules)} {s.Engine.Settings["theme"]} {s.Engine.Settings["profile"]} {s.Engine.AwakeMinutes} {Startup.On}";
            string before = d.Invoke(() => State()), theme = s.Engine.Settings["theme"]; bool Says(string text) => All<TextBlock>(w).Any(t => t.IsVisible && t.Text == text); void Click(string name) { var b = All<Button>(w).First(x => AutomationProperties.GetName(x) == name || x.Content as string == name); b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); w.UpdateLayout(); }
            Lanes lanes = null; d.Invoke(() => { w.Go("replay"); w.UpdateLayout(); lanes = All<Lanes>(w).First(); lanes.Focus(); }); bool live = d.Invoke(() => Says("Live") && lanes.Spoken.StartsWith("Live, "));
            string at = d.Invoke(() => { Down(lanes, Key.Left); w.UpdateLayout(); return lanes.Spoken; }); Thread.Sleep(2600); Checks.Is(live && d.Invoke(() => Says("Replay, the past") && at.StartsWith("Replay, ") && lanes.Spoken == at), "Replay: an arrow key goes to the past, says so, and that moment stands still", at);
            shoot(w, d, "replay-past"); d.Invoke(() => { names(w, "replay"); inside(w, "replay"); foreach (string b in new[] { "Previous event", "Next event", "Pin this moment as A", "Pin this moment as B", "Remove both pins", "Compare the minute up to this moment with the minute before", "Compare the 5 minutes up to this moment with the 5 minutes before" }) Click(b); Down(lanes, Key.Home); Down(lanes, Key.A); Down(lanes, Key.End); Down(lanes, Key.B); });
            Checks.Is(d.Invoke(() => Says("Two moments") && Says("What changed?")), "Replay: two pinned moments stand side by side");
            Checks.Is(d.Invoke(() => { All<RadioButton>(w).First(r => r.Content as string == "Table").IsChecked = true; w.UpdateLayout(); var l = All<ListBox>(w).First(); if (l.Items.Count < 3) return false; l.SelectedIndex = 2; w.UpdateLayout(); return ((ListBoxItem)l.SelectedItem).Tag is Replay.Line x && Says(x.Clock) && l.Items.Count > 2; }), "Replay: the table shows the same readings, and a row goes to its moment"); d.Invoke(() => names(w, "replay table"));
            // The smallest window: the banner stays while the page scrolls, and all graphs fit under it. Esc works from the table too.
            var size = d.Invoke(() => (w.Width, w.Height)); d.Invoke(() => { w.Width = w.MinWidth; w.Height = w.MinHeight; }); Thread.Sleep(300);
            bool Banner() { var t = All<TextBlock>(w).FirstOrDefault(x => x.IsVisible && x.Text == "Replay, the past"); if (t == null) return false; double y = t.TransformToAncestor((Visual)w.Content).Transform(new Point()).Y; return y >= 0 && y < 60; }
            Checks.Is(d.Invoke(() => { All<ScrollViewer>(w).First(x => x.ScrollableHeight > 0).ScrollToEnd(); w.UpdateLayout(); return Banner(); }), "Replay: the banner never scrolls away"); shoot(w, d, "small-replay-end");
            Checks.Is(d.Invoke(() => { var l = All<ListBox>(w).First(); Down(l, Key.Escape); w.UpdateLayout(); bool ended = Says("Live"); All<RadioButton>(w).First(r => r.Content as string == "Graph").IsChecked = true; w.UpdateLayout(); return ended; }), "Replay: Esc ends the replay from the table");
            Checks.Is(d.Invoke(() => { var g = All<Lanes>(w).First(); var v = All<ScrollViewer>(w).First(x => x.ScrollableHeight > 0); return g.ActualHeight + 28 <= v.ViewportHeight; }), "Replay: in the smallest window all graphs fit under the banner"); shoot(w, d, "small-replay-graphs");
            d.Invoke(() => { w.Width = size.Item1; w.Height = size.Item2; w.UpdateLayout(); Down(All<Lanes>(w).First(), Key.Left); });
            Checks.Is(d.Invoke(() => { w.Go("overview"); w.Go("replay"); w.UpdateLayout(); bool kept = Says("Replay, the past"); Click("Back to live"); All<RadioButton>(w).First(r => r.Content as string == "Graph").IsChecked = true; w.UpdateLayout(); return kept && Says("Live"); }), "Replay: another page and back keeps the moment, and Back to live ends it");
            Checks.Is(d.Invoke(() => State()) == before, "Replay: nothing on the page changed a setting", d.Invoke(() => State()));
            foreach (string look in new[] { "dark", "light" })
            {
                d.Invoke(() => s.SetTheme(look)); foreach (var (name, width, table) in new[] { ("wide", 900.0, false), ("narrow", 660.0, false), ("table", 900.0, true) }) d.Invoke(() => Draw(look + "-replay-example-" + name, width, table));
            }
            d.Invoke(() => s.SetTheme(theme));

            // Search. Every result either puts the focus on its real control or says why it can't.
            Palette p = null; string got = null;
            // Opens it and writes these words. False: it has closed again.
            bool Asked(string words) { d.Invoke(() => { p = Palette.Ask(w, s.Engine); }); Thread.Sleep(500); return d.Invoke(() => { if (!p.IsVisible) return false; All<TextBox>(p).First().Text = words; return true; }); }
            Checks.Is(Interface.Undisturbed(w, d, "search", () =>
            {
                IInputElement had = d.Invoke(() => { w.Activate(); w.Go("replay"); w.UpdateLayout(); All<Lanes>(w).First().Focus(); return Keyboard.FocusedElement; }); if (had == null || !Asked("limit")) return false;
                Thread.Sleep(300); if (!d.Invoke(() => p.IsVisible && p.IsActive)) return false; d.Invoke(() => names(p, "search")); shoot(p, d, "search");
                if (!d.Invoke(() => { if (!p.IsVisible) return false; Press(p, Key.Escape); return true; })) return false; Thread.Sleep(300);
                return d.Invoke(() => { got = Keyboard.FocusedElement?.GetType().Name; return !p.IsVisible && ReferenceEquals(Keyboard.FocusedElement, had); });
            }), "search: Esc closes it and gives the focus back", got);
            Checks.Is(Interface.Undisturbed(w, d, "search", () =>
            {
                if (!Asked("maximum processor") || !d.Invoke(() => { if (!p.IsVisible) return false; Press(p, Key.Enter); return true; })) return false; Thread.Sleep(300);
                return d.Invoke(() => w.Current == "performance" && Keyboard.FocusedElement is Slider x && AutomationProperties.GetName(x) == "Maximum processor state in percent");
            }), "search: Enter goes to the real control");
            Checks.Is(d.Invoke(() => { var x = All<Slider>(w).First(); double was = x.Value; x.Value = 60; Palette.Reach(w, s.Engine, Palette.Known.First(k => k.Title.StartsWith("Processor boost"))); bool kept = ReferenceEquals(All<Slider>(w).First(), x) && x.Value == 60; x.Value = was; return kept; }), "search: on the open page nothing that was set there is lost");
            // The engine may be busy with a reading for a moment; then no reason is known and the next try has it.
            Checks.Is(Checks.Until(() => d.Invoke(() => { var (found, said) = Palette.Reach(w, s.Engine, Palette.Known.First(k => k.Title == "Release everything")); return !found && said.StartsWith("Nothing is changed") && Keyboard.FocusedElement is RadioButton b && AutomationProperties.GetName(b) == "Overview"; })), "search: when a control can't be used the focus goes to its page in the menu, and the reason is said");
            Checks.Is(Checks.Until(() => d.Invoke(() => { p = Palette.Ask(w, s.Engine); p.UpdateLayout(); All<TextBox>(p).First().Text = "release everything"; var t = All<TextBlock>(p).First(x => AutomationProperties.GetLiveSetting(x) == AutomationLiveSetting.Polite); bool said = t.Text.StartsWith("1 of ") && AutomationProperties.GetName(t).Contains("Release everything, Overview. Not available now. Nothing is changed"); Press(p, Key.Escape); return said; })), "search: a screen reader hears the page and the reason while choosing"); Thread.Sleep(200);
            using var held = new ManualResetEventSlim(); using var let = new ManualResetEventSlim(); var holder = new Thread(() => { while (s.Engine.Glance(() => { held.Set(); let.Wait(8000); return true; }) == null) { } }) { IsBackground = true }; holder.Start(); held.Wait();
            var watch = System.Diagnostics.Stopwatch.StartNew(); d.Invoke(() => { p = Palette.Ask(w, s.Engine); Press(p, Key.Escape); }); long took = watch.ElapsedMilliseconds; let.Set(); holder.Join(); Checks.Is(took < 3000, "search: it opens while a measurement holds the engine", took + " ms");
            var odd = new List<string>(); foreach (var x in Palette.Known) { var (found, said) = d.Invoke(() => Palette.Reach(w, s.Engine, x)); if (!found && string.IsNullOrEmpty(said) || x.Why(s.Engine) == null && !found && x.Title != "GPU power limit") odd.Add(x.Page + ": " + x.Title + " (" + said + ")"); }
            Checks.Is(odd.Count == 0, "search: each of the " + Palette.Known.Length + " results leads to its control or gives the reason", odd.Count == 0 ? null : string.Join(", ", odd)); Checks.Is(d.Invoke(() => State()) == before, "search: going there changes nothing", d.Invoke(() => State()));
        }
        /// The page with a described hour, drawn without a window. The readings in these pictures are made up.
        static void Draw(string name, double width, bool table)
        {
            var page = new ReplayPage(Described); page.Session.Resume(Described()); page.Session.Zoom(3600); var (head, body) = page.Build(); page.Session.Move(2000); page.Session.UpToHere(300); page.Session.Move(1840);
            var all = U.V(12, new[] { page.Banner, head }.Concat(body).ToArray()); all.Margin = new Thickness(16); var paper = new Border { Child = all, Width = width }; paper.SetResourceReference(Border.BackgroundProperty, "Base"); page.Show(table);
            paper.Measure(new Size(width, double.PositiveInfinity)); paper.Arrange(new Rect(paper.DesiredSize)); paper.UpdateLayout(); var to = new RenderTargetBitmap((int)width, (int)Math.Ceiling(paper.ActualHeight), 96, 96, PixelFormats.Pbgra32); to.Render(paper);
            var file = new PngBitmapEncoder(); file.Frames.Add(BitmapFrame.Create(to)); Directory.CreateDirectory("out/pictures"); using (var f = File.Create(Path.Combine("out/pictures", name + ".png"))) file.Save(f); Checks.Is(paper.ActualHeight > 600 && paper.ActualHeight < 2400, "picture " + name, paper.ActualHeight);
        }
        static Replay.Past Described()
        {
            History cpu = new(), gpu = new(), memory = new(), chip = new(), power = new(); var chance = new Random(7);
            for (int i = 0; i <= 3500; i++)
            {
                if (i is > 900 and < 1200) continue; bool busy = i is > 1700 and < 2300; double wave = chance.NextDouble() * 8;
                cpu.Add(i, (busy ? 78 : 12) + wave); gpu.Add(i, i is > 2600 and < 2700 ? double.NaN : (busy ? 64 : 6) + wave); memory.Add(i, (busy ? 61 : 48) + wave / 8); chip.Add(i, (busy ? 71 : 44) + wave / 3, i < 2800 ? "a" : "b", i < 2800 ? "Example card 1" : "Example card 2"); power.Add(i, (busy ? 58 : 9) + wave / 2);
            }
            return Replay.Past.Make(3500, day.ToUniversalTime(), new[]
            {
                Cpu(cpu), Replay.Lane.Of(gpu, "Graphics", "%", "Gpu", 100, 5), Replay.Lane.Of(memory, "Memory", "%", "Mem", 100, 2), Replay.Lane.Of(chip, "Graphics temperature", " °C", "Heat", 110, 3), Replay.Lane.Of(new History(), "PC temperature (firmware)", " °C", "Heat", 110, 3), Replay.Lane.Of(power, "CPU power", " W", "Cpu", 0, 2),
            }, new[] { Event(400, "Running on battery"), Event(1240, "Plugged in"), Event(1712, "Profile: Local AI"), Event(2296, "Example task: CPU limit 30%") }, new History.Mark[0]);
        }
    }
}
