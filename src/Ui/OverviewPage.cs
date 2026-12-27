// What is changed right now, each thing with its own way back, and the Overview that starts with it.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PerfLimiter.Ui
{
    /// One thing PerfLimiter has changed. Act: the word on its button; null: it ends together with something else in the list.
    internal sealed class OnNow { internal string Text, Act, Spoken; internal Func<string> Run; }

    internal sealed partial class MainWindow
    {
        internal static List<OnNow> NowOn(Engine e)
        {
            var l = new List<OnNow>(); void Add(string text, string act = null, string spoken = null, Func<string> run = null) => l.Add(new OnNow { Text = text, Act = act, Spoken = spoken, Run = run });
            if (e.Running is { } goal) { if (goal.Pending == null) Add(goal.Line, "Stop", "Stop the goal " + goal.Name, () => e.StopGoal()); else Add(goal.Line, "Try again", "Try again to put back what the goal " + goal.Name + " changed", () => e.RestoreAgain()); }
            else if (e.Profile != Profile.All[0]) Add(e.Custom ? $"Maximum processor state {e.Profile.CpuMax}%" + (e.Profile.Boost == 0 ? ", processor boost off" : "") : "Profile: " + e.Profile.Name, "Release", e.Custom ? "Release the maximum processor state" : "Release the profile " + e.Profile.Name, () => e.SetProfile(Profile.All[0]));
            foreach (var r in e.ActiveRules())
            {
                double left = e.MinutesLeft(r); string path = r.Path;
                Add($"{r.Name}: at most {r.Percent}% CPU" + (r.Covered < r.Total ? $" for {r.Covered} of {r.Total} processes" : "") + (left > 0 ? $", {Math.Ceiling(left):0} min left" : ""), "Release", "Release " + r.Name, () => e.Limit(path, 0));
            }
            // All cards go back together, so only the first line has the button.
            var cards = e.GpuLimit.Cards; bool several = cards.Length > 1;
            foreach (var c in cards)
            {
                string card = several ? e.Gpus.All.FirstOrDefault(g => g.Nv?.Uuid == c.Uuid)?.Name ?? "GPU" : "GPU", text = c.Instead is int other ? $"{card}: the driver now has {other / 1000.0:0} W, not the {c.Milliwatts / 1000.0:0} W that was set" : $"{card}: at most {c.Milliwatts / 1000.0:0} W";
                if (c == cards[0]) Add(text, several ? "Release all cards" : "Release", several ? "Release the power limits of all graphics cards" : "Release the GPU power limit", () => e.GpuLimit.Release()); else Add(text);
            }
            if (e.CoolingPending) Add("A fan that PerfLimiter set faster", "Restore", "Restore automatic cooling", () => e.RestoreCooling());
            if (e.RestoreOwed) Add("Some Windows power settings are not put back yet", "Try again", "Try again to put the Windows power settings back", () => e.RestoreAgain());
            if (Awake.Left(DateTime.UtcNow) is { } awake) Add("Keeping the PC awake, " + awake);
            return l;
        }
        internal static List<string> ChangedList(Engine e) => NowOn(e).Select(x => x.Text).ToList();
        /// Runs it next to the window. The answer is a reason when it failed.
        internal static string Tried(Func<string> work) { try { return work(); } catch (Exception x) when (x is Win32Exception or InvalidOperationException or TimeoutException or System.IO.IOException or UnauthorizedAccessException) { return x.Message; } }

        // ---- overview
        UIElement Overview()
        {
            var cpu = new Tile("CPU", "Cpu", e.Cpu, "%", 100); var gpu = new Tile("Graphics", "Gpu", e.Gpu, "%", 100); var mem = new Tile("Memory", "Mem", e.Memory, "%", 100); var chip = new Tile("Graphics temperature", "Heat", e.ChipHeat, " °C", 110); var zone = new Tile("PC temperature (firmware)", "Heat", e.ZoneHeat, " °C", 110); var all = new[] { cpu, gpu, mem, chip, zone };
            var range = U.Segments("Time shown", new (string, bool, Action)[] { ("2 minutes", true, () => { foreach (var t in all) t.Graph.Hour = false; }), ("1 hour", false, () => { foreach (var t in all) t.Graph.Hour = true; }) });
            var changed = U.V(4); var measured = U.V(4); Engine.Effect shownEffect = e.LastEffect; Measured(measured, shownEffect); var free = U.Btn("Release everything", () => shell.ReleaseAll()); free.VerticalAlignment = VerticalAlignment.Top; var facts = new StackPanel(); var (pending, stop, ways, waysNow) = WaysBack(); string before = null, factsBefore = null, laid = null;
            var tiles = U.Cols("*,12,*", 0); var missing = U.T("", 13, "Text2"); var absent = U.Cols("*,Auto", 12, missing, U.Btn("See what this PC reports", () => Go("pc"))); absent.Visibility = Visibility.Collapsed;
            // A graph has a place once its reading has existed. Two side by side, and a last one alone gets the whole width.
            void Lay(double at)
            {
                var shown = all.Where(t => t.Has || t == cpu || t == mem).ToList(); var gone = all.Where(t => !shown.Contains(t)).Select(t => t.Title).ToList(); bool say = gone.Count > 0 && at > 6;      // the first readings take a moment
                string key = string.Join("|", gone) + say; if (key == laid) return; laid = key; tiles.Children.Clear(); tiles.RowDefinitions.Clear();
                for (int i = 0; i < shown.Count; i++)
                {
                    if (i % 2 == 0) tiles.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var t = shown[i]; Grid.SetRow(t, i / 2); Grid.SetColumn(t, i % 2 * 2); Grid.SetColumnSpan(t, i % 2 == 0 && i == shown.Count - 1 ? 3 : 1);
                    t.Margin = new Thickness(0, i < 2 ? 0 : 12, 0, 0); tiles.Children.Add(t);
                }
                absent.Visibility = say ? Visibility.Visible : Visibility.Collapsed; missing.Text = "Not reported on this PC: " + string.Join(", ", gone) + ".";
            }
            refresh = () =>
            {
                var r = e.Now; cpu.Set(U.N(r.Cpu, "%"), string.Join("\n", new[] { U.N(r.Mhz / 1000, " GHz", "0.00"), U.N(r.CpuWatts, " W", "0.0") }.Where(x => x != "–")), r.At);
                var g = e.Gpus.All.OrderByDescending(x => double.IsNaN(x.Load) ? -1 : x.Load).FirstOrDefault(); gpu.Set(g == null ? "–" : U.N(g.Load, "%"), g == null ? "Windows reports no\ngraphics hardware" : g.DedicatedTotal > 1L << 28 ? U.Gb(g.DedicatedUsed) + "\nof " + U.Gb(g.DedicatedTotal) : g.SharedUsed >= 0 ? U.Gb(g.SharedUsed) + "\nshared memory" : "", r.At);
                mem.Set(U.N(r.Memory, "%"), U.Gb(r.MemoryUsed) + "\nof " + U.Gb(r.MemoryTotal), r.At);
                chip.Set(U.N(r.Chip.Value, " °C"), r.Chip.Any ? r.Chip.Name : "No graphics sensor\nWindows can read", r.At);
                zone.Set(U.N(r.Firmware.Value, " °C"), r.Firmware.Any ? r.Firmware.Name + "\nnot the CPU core" : "Windows reports\nno firmware zone", r.At); Lay(r.At);
                var list = ChangedList(e); string now = string.Join("|", list); free.IsEnabled = e.Changed; waysNow();
                if (now != before) { before = now; changed.Children.Clear(); changed.Children.Add(U.T(list.Count == 0 ? "Nothing is changed" : "Changed by PerfLimiter", 15, "Text", true)); foreach (string x in list.DefaultIfEmpty("Windows and your PC’s maker are in charge. Choose a profile or limit an app to change something.")) changed.Children.Add(U.T(x, 13.5, "Text2")); }
                if (e.LastEffect != shownEffect) { shownEffect = e.LastEffect; Measured(measured, shownEffect); }
                var f = Facts(r); string ff = string.Join("|", f.Select(x => x.Item1 + x.Item2)); if (ff == factsBefore) return; factsBefore = ff; facts.Children.Clear(); foreach (var x in f) { var row = U.Cols("190,*", 12, U.T(x.Item1, 13.5, "Text2"), U.T(x.Item2, 13.5)); row.Margin = new Thickness(0, 3, 0, 3); facts.Children.Add(row); }
            };
            return Scroll("Overview", range, U.V(0, pending, U.Card(U.V(14, U.Cols("*,Auto", 16, changed, U.V(0, stop, free)), ways, measured))), tiles, absent, U.Card(facts));
        }
        // The last effect check, before and after.
        static void Measured(StackPanel into, Engine.Effect x)
        {
            into.Children.Clear(); into.Visibility = x == null ? Visibility.Collapsed : Visibility.Visible; if (x == null) return;
            Grid Row(string a, string b, string c, string brush) { return U.Cols("190,*,*", 12, U.T(a, 13.5, "Text2"), U.T(b, 13.5, brush), U.T(c, 13.5, brush)); }
            into.Children.Add(U.T($"Last effect check, {x.Made:t}, {x.For}", 14, "Text", true));
            into.Children.Add(Row("", "Without the setting", "With the setting", "Text2"));
            foreach (var row in x.Rows()) into.Children.Add(Row(row.Label, row.Without, row.With, "Text"));
            into.Children.Add(U.T(x.Verdict, 13, "Text2"));
        }
    }
}
