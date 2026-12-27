// The small panel, the messages and what the pages say about this PC, in the real window. Part of the interface check.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PerfLimiter.Ui;

namespace PerfLimiter.Tests
{
    internal static partial class Interface
    {
        static List<string> Read(Window w) => Find<TextBlock>(w).Where(t => t.IsVisible && t.Text.Length > 0).Select(t => t.Text).ToList();
        /// Each of the two has its graph if it was ever read, and otherwise stands in the line about what is missing. Never both, never neither.
        static bool Temperatures(Shell s, MainWindow w)
        {
            string gone = Read(w).FirstOrDefault(t => t.StartsWith("Not reported on this PC: ", StringComparison.Ordinal)) ?? ""; var tiles = Find<Tile>(w).Where(t => t.IsVisible).Select(t => t.Title).ToList();
            bool Right(string name, History h) { bool read = h.Get(true).Concat(h.Get(false)).Any(p => !double.IsNaN(p.Value)); return tiles.Contains(name) == read && gone.Contains(name) == !read; }
            return tiles.Contains("CPU") && tiles.Contains("Memory") && Right("Graphics temperature", s.Engine.ChipHeat) && Right("PC temperature (firmware)", s.Engine.ZoneHeat);
        }
        static bool Powers(Shell s, MainWindow w)
        {
            var all = Read(w); int table = all.IndexOf("What Windows has now"), slider = all.IndexOf("Maximum processor state"); string last = s.Engine.PowerState().Last().Value; bool missing = !last.StartsWith("Nothing: ", StringComparison.Ordinal) && !last.StartsWith("Nothing is asked for", StringComparison.Ordinal);
            return table >= 0 && slider >= 0 && slider < table && all.Contains("Power plan") && all.Contains("Windows has not taken these values") == missing && !all.Contains(PlanState.Gap);
        }

        /// The panel with a profile and an app limit on: what is changed stands first, and each thing has its own way back.
        static void PanelRows(Shell s, System.Windows.Threading.Dispatcher d, Ui.Panel panel, string app, bool plan)
        {
            bool Open() => d.Invoke(() => panel.IsVisible); bool Until(Func<bool> f) => Checks.Until(() => !Open() || d.Invoke(f)); var e = s.Engine; bool gone = false;
            // Another window that comes to the front closes the panel, as it should. Then there is nothing to look at.
            void Is(Func<bool> f, string what) { bool ok = Until(f); if (gone || !Open()) { if (!gone) Checks.Info("the rest of the tray panel was not looked at: it lost the focus"); gone = true; return; } Checks.Is(ok, what, ok ? null : d.Invoke(() => string.Join(" / ", Read(panel)))); }
            Button Of(string spoken) => Find<Button>(panel).FirstOrDefault(b => b.IsVisible && AutomationProperties.GetName(b) == spoken); RadioButton Choice(string name) => Find<RadioButton>(panel).First(r => AutomationProperties.GetName(r).StartsWith(name + " profile", StringComparison.Ordinal));
            void Press(string spoken) => d.Invoke(() => { if (Of(spoken) is { } b) ((IInvokeProvider)new ButtonAutomationPeer(b).GetPattern(PatternInterface.Invoke)).Invoke(); });
            string bad = e.Limit(app, 10, 15); string name = e.RuleFor(app)?.Name; Checks.Is(bad == null, "tray panel: a limit for 15 minutes is on", bad); d.Invoke(() => s.Refresh());
            Is(() => { var t = Read(panel); int first = t.IndexOf("Changed now"), limit = t.FindIndex(x => x.StartsWith(name + ": at most 10% CPU", StringComparison.Ordinal) && x.EndsWith(" min left", StringComparison.Ordinal)); return first >= 0 && limit > first && limit < t.IndexOf("CPU") && Of("Release " + name) != null; }, "tray panel: what is changed stands first, with the time left and its own button");
            Is(() => { var t = Read(panel); return Profile.All.All(p => t.Contains(p.Name)); }, "tray panel: each profile has its name under its picture"); Is(() => Find<Button>(panel).Any(b => AutomationProperties.GetName(b).StartsWith("CPU ", StringComparison.Ordinal) && AutomationProperties.GetName(b).Contains("Open Apps")), "tray panel: a reading leads to its page");
            if (!plan) return;
            Is(() => Choice("Quiet").IsChecked == true, "tray panel: the profile that is on is lit"); Press("Release the profile Quiet"); Is(() => e.Profile == Profile.All[0] && !PowerPlan.Changed && Choice("Balanced").IsChecked == true && Choice("Quiet").IsChecked == false && Of("Release " + name) != null, "tray panel: one thing is released, the light goes with it, and the app limit stays");
            if (!gone)
            {
                PowerPlan.Refusals = 1; d.Invoke(() => Choice("Quiet").IsChecked = true); Is(() => Read(panel).Contains("Refused, for a check."), "tray panel: a refusal is shown"); Thread.Sleep(2500); d.Invoke(() => s.Refresh()); Is(() => Read(panel).Contains("Refused, for a check.") && Choice("Balanced").IsChecked == true, "tray panel: and it stays through the next readings, with the profile that is really on lit"); PowerPlan.Refusals = 0;
                d.Invoke(() => Choice("Quiet").IsChecked = true); Is(() => e.Profile.Id == "quiet" && !Read(panel).Contains("Refused, for a check."), "tray panel: until the next choice");
            }
            e.SetProfile(Profile.Find("quiet"));
        }

        /// A message with an answer waits for it. The keyboard is not lost with it.
        static void Messages(Shell s, System.Windows.Threading.Dispatcher d, MainWindow w)
        {
            MessageBar bar = null; Button Shut() => Find<Button>(bar).First(b => AutomationProperties.GetName(b) == "Close message"); int goals = s.Engine.MyGoals.Count; Goal mine = Goals.Duplicate(s.Engine.Settings["goals"], s.Engine.MyGoals[0]); s.Engine.SaveGoal(mine);
            d.Invoke(() => { w.WindowState = WindowState.Normal; w.Activate(); w.Go("goals"); w.UpdateLayout(); bar = Find<MessageBar>(w).First(); Pick(w, mine.Name); w.UpdateLayout(); Click(w, "Delete"); }); bool deleted = Checks.Until(() => s.Engine.MyGoals.Count == goals); Thread.Sleep(9000);
            Checks.Is(deleted && d.Invoke(() => Named(w, "Undo") != null && Shows(w, "“" + mine.Name + "” is deleted.") && Read(w).Any(t => t.EndsWith("Ctrl+Z, takes that back."))), "messages: Undo is still there after nine seconds, and names its keys");
            Checks.Is(d.Invoke(() => bar.Undo()) && Checks.Until(() => s.Engine.MyGoals.Count == goals + 1), "messages: Ctrl+Z does the same as the button"); s.Engine.DropGoal(mine.Id);
            bool here = d.Invoke(() => { w.Go("settings"); w.UpdateLayout(); w.Activate(); var from = Find<CheckBox>(w).First(); w.Note("An example.", false); w.UpdateLayout(); if (!from.Focus() || !Shut().Focus()) return false; bar.Over(); bool stays = bar.IsVisible; ((IInvokeProvider)new ButtonAutomationPeer(Shut()).GetPattern(PatternInterface.Invoke)).Invoke(); w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Input); return stays && !bar.IsVisible && ReferenceEquals(Keyboard.FocusedElement, from); });
            Checks.Is(here, "messages: one that has the keyboard stays, and gives it back where it came from"); Checks.Is(d.Invoke(() => { w.Note("An example.", false); w.UpdateLayout(); bar.Over(); return !bar.IsVisible; }), "messages: a plain one goes when its time is over");
            Checks.Is(d.Invoke(() => { w.Note("An example.", false); w.Go("apps"); bool plain = !bar.IsVisible; w.Note("An example.", true); w.Go("settings"); w.UpdateLayout(); bool problem = bar.IsVisible; bar.End(); return plain && problem; }), "messages: a plain one stays on its page, a problem goes along");
        }

        static void OtherPages(Shell s, System.Windows.Threading.Dispatcher d, MainWindow w)
        {
            bool Gpu() => Find<TextBlock>(w).Any(t => t.IsVisible && t.Text == "GPU"); d.Invoke(() => { w.Go("apps"); w.UpdateLayout(); }); Thread.Sleep(600);
            bool wide = d.Invoke(() => { var box = Find<TextBox>(w).First(x => AutomationProperties.GetName(x) == "Find an app"); bool said = Shows(w, "Find an app"); box.Text = "x"; w.UpdateLayout(); bool gone = !Shows(w, "Find an app"); box.Text = ""; return said && gone && Gpu(); });
            d.Invoke(() => { w.Width = w.MinWidth; }); bool narrow = Checks.Until(() => d.Invoke(() => !Gpu())); d.Invoke(() => { w.Width = 1020; }); narrow &= Checks.Until(() => d.Invoke(() => Gpu())); Checks.Is(wide && narrow, "Apps: the field says what it finds, and a small window gives the names the room of the last column", wide + " " + narrow);
            d.Invoke(() => { w.Go("pc"); w.UpdateLayout(); }); Checks.Is(d.Invoke(() => { var t = Read(w); var links = Find<Button>(w).Select(b => b.Content as string).Where(x => x?.StartsWith("Official page: ", StringComparison.Ordinal) == true).ToList(); return t.Contains("Can be changed") && t.Contains("Can be read") && !t.Contains("Reading") && !t.Contains("Control") && links.Count == links.Distinct().Count(); }), "This PC: the words say what can be done, and each tool is there once");
            // A PC with few devices needs no search. One with many shows what the field is for.
            var real = s.Engine.Hardware; d.Invoke(() => { s.Engine.Hardware = Hardware.Desktop("1e71:3008", "1b1c:0c10", "1b1c:0c0b", "1b1c:1b2d"); w.Go("cooling"); w.UpdateLayout(); }); bool many = d.Invoke(() => s.Engine.Scan().Devices.Count > MainWindow.InSight == Shows(w, "Find a device"));
            Checks.Is(many && d.Invoke(() => !Shows(w, "Run by not known") && !Read(w).Contains("Fans and cooling")), "Cooling: the search field says what it finds and is there when there is something to search"); d.Invoke(() => { s.Engine.Hardware = real; w.Go("overview"); });
        }
    }
}
