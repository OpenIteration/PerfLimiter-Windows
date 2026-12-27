// The Goals page and the ways back on the Overview, in the real window. Part of the interface check.
using System;
using System.Linq;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Controls;
using PerfLimiter.Ui;

namespace PerfLimiter.Tests
{
    internal static partial class Interface
    {
        static bool Shows(MainWindow w, string start) => Find<TextBlock>(w).Any(t => t.IsVisible && t.Text.StartsWith(start, StringComparison.Ordinal));
        static Button Named(MainWindow w, string text) => Find<Button>(w).FirstOrDefault(b => b.IsVisible && b.Content as string == text);
        static void Pick(MainWindow w, string name) => Find<RadioButton>(w).First(r => r.GroupName == "goal" && AutomationProperties.GetName(r).StartsWith(name + ".", StringComparison.Ordinal)).IsChecked = true;
        /// A choice in one of the rows: the row by its spoken name, the choice by its text.
        static void Choose(MainWindow w, string row, string text) => Find<RadioButton>(Find<Border>(w).First(b => AutomationProperties.GetName(b) == row)).First(r => r.Content as string == text).IsChecked = true;

        static void GoalsPage(Shell s, System.Windows.Threading.Dispatcher d, MainWindow w)
        {
            bool has = PowerPlan.Read(PowerPlan.Active(), PowerPlan.MaxState, true) != null; if (!has) { Checks.Info("SKIPPED: the goals in the window, as this machine's plan has no processor settings"); return; }
            var scheme = PowerPlan.Active(); int? before = PowerPlan.Read(scheme, PowerPlan.MaxState, true);
            bool Ready() => d.Invoke(() => Named(w, "Start this goal") is { IsEnabled: true });
            d.Invoke(() => { s.SetTheme("dark"); w.Go("goals"); w.UpdateLayout(); Checks.Is(Find<RadioButton>(w).Count(r => r.GroupName == "goal") == 6, "Goals: six cards"); Pick(w, "Quiet"); w.UpdateLayout(); Choose(w, "Maximum processor state in percent", "Set"); });
            Checks.Is(Checks.Until(Ready) && Checks.Until(() => d.Invoke(() => Shows(w, "Maximum processor state") && Shows(w, "What it costs") && Shows(w, "Not saved."))), "Goals: an edit shows in the preview, and says that it is not saved"); Shoot(w, d, "dark-goals-edited");

            // Save, duplicate, delete
            d.Invoke(() => { Click(w, "Save"); w.UpdateLayout(); }); Checks.Is(d.Invoke(() => s.Engine.MyGoals.Find(g => g.Id == "quiet").CpuMax == 60 && !Shows(w, "Not saved.") && Named(w, "Use the original again") is { IsEnabled: true }), "Goals: saved in its place, with the way back to the original");
            d.Invoke(() => { Click(w, "Duplicate"); w.UpdateLayout(); }); int seven = d.Invoke(() => Find<RadioButton>(w).Count(r => r.GroupName == "goal")); bool named = d.Invoke(() => Find<TextBox>(w).First(b => AutomationProperties.GetName(b) == "Name of this goal").Text == "Quiet copy");
            d.Invoke(() => { Click(w, "Delete"); w.UpdateLayout(); }); bool offered = d.Invoke(() => Shows(w, "“Quiet copy” is deleted.")); int six = d.Invoke(() => Find<RadioButton>(w).Count(r => r.GroupName == "goal")); Checks.Is(seven == 7 && named && six == 6 && s.Engine.MyGoals.Count == 6, "Goals: duplicated under a name of its own, and deleted", seven + " " + six);
            d.Invoke(() => { Click(w, "Undo"); w.UpdateLayout(); }); bool again = d.Invoke(() => Find<TextBox>(w).First(b => AutomationProperties.GetName(b) == "Name of this goal").Text == "Quiet copy"); Checks.Is(offered && again && s.Engine.MyGoals.Count == 7, "Goals: Undo brings a deleted one back, and chooses it"); d.Invoke(() => { Click(w, "Delete"); w.UpdateLayout(); });
            Checks.Is(Checks.Until(Ready) && d.Invoke(() => { Pick(w, "Quiet"); w.UpdateLayout(); bool can = Named(w, "Start this goal").IsEnabled; return !can; }), "Goals: Start is off until the preview of the goal on the page is there"); Checks.Is(Checks.Until(Ready) && d.Invoke(() => { Choose(w, "Processor boost", "On"); bool off = !Named(w, "Start this goal").IsEnabled; Choose(w, "Processor boost", "Off"); return off; }), "Goals: and off again after an edit");

            // An hour that is none, and one that is
            d.Invoke(() => { Pick(w, "Quiet"); w.UpdateLayout(); Choose(w, "When the goal ends", "Until"); w.UpdateLayout(); Find<TextBox>(w).First(b => AutomationProperties.GetName(b).StartsWith("Time the goal ends")).Text = "later"; });
            Checks.Is(Checks.Until(() => d.Invoke(() => Shows(w, "Type the time") && Named(w, "Start this goal") is { IsEnabled: false })), "Goals: an unclear time can’t be started"); d.Invoke(() => { Find<TextBox>(w).First(b => AutomationProperties.GetName(b).StartsWith("Time the goal ends")).Text = "23:59"; }); Checks.Is(Checks.Until(Ready), "Goals: a clear one can");

            // Start, the Overview with what each way back does, stop
            d.Invoke(() => { Choose(w, "When the goal ends", "1 hour"); }); Checks.Is(Checks.Until(Ready), "Goals: ready to start"); d.Invoke(() => Click(w, "Start this goal"));
            Checks.Is(Checks.Until(() => s.Engine.Running?.Name == "Quiet" && PowerPlan.Read(scheme, PowerPlan.MaxState, true) == 60) && Checks.Until(() => d.Invoke(() => Shows(w, "Goal: Quiet, until ") && Named(w, "Stop this goal") != null && Named(w, "Start this goal") == null && Shows(w, "What “Quiet” has changed") && Shows(w, "60%  (goes back to "))), "Goals: started as shown, and the page says until when, and what it has changed"); Thread.Sleep(600); Shoot(w, d, "dark-goals-on");
            d.Invoke(() => w.Go("overview")); Checks.Is(Checks.Until(() => d.Invoke(() => Shows(w, "What goes back, and what stays") && Named(w, "Details") != null && !Shows(w, "Maximum processor state") && Named(w, "Stop this goal") != null)), "Overview: a stop gives back the Windows settings, said in one line"); Shoot(w, d, "dark-overview-goal");
            d.Invoke(() => Click(w, "Details")); Checks.Is(d.Invoke(() => Shows(w, "Maximum processor state") && Named(w, "Hide details") != null), "Overview: what a stop gives back, value by value, before it is pressed");
            d.Invoke(() => { Choose(w, "Which way back", "If I release everything"); w.UpdateLayout(); Checks.Is(Shows(w, "Goal “Quiet”"), "Overview: and what Release everything gives back"); Names(w, "overview with a goal"); Inside(w, "overview with a goal"); });
            d.Invoke(() => { s.SetTheme("light"); w.Width = w.MinWidth; w.Height = w.MinHeight; }); Thread.Sleep(900); Shoot(w, d, "small-light-overview-goal"); d.Invoke(() => { Names(w, "small overview with a goal"); Inside(w, "small overview with a goal"); w.Width = 1020; w.Height = 720; s.SetTheme("dark"); });

            // A restore that failed, said to have happened: it stands above everything else.
            d.Invoke(() => { s.Engine.Running.Pending = "This is an example."; s.Engine.Running.Again = DateTime.UtcNow.AddMinutes(5); w.Go("overview"); }); Checks.Is(Checks.Until(() => d.Invoke(() => Shows(w, "Not put back yet") && Named(w, "Try again") != null)), "Overview: a pending restore is shown"); Shoot(w, d, "example-overview-pending");
            Checks.Is(d.Invoke(() => { var all = Find<TextBlock>(w).Where(t => t.IsVisible).Select(t => t.Text).ToList(); return all.IndexOf("Not put back yet") < all.IndexOf("Changed by PerfLimiter") && Shows(w, "Maximum processor state") && Named(w, "Details") == null; }), "Overview: and it stands first, with its values said once"); d.Invoke(() => Click(w, "Try again"));
            Checks.Is(Checks.Until(() => s.Engine.Running == null && !PowerPlan.Changed && PowerPlan.Read(scheme, PowerPlan.MaxState, true) == before) && Checks.Until(() => d.Invoke(() => !Shows(w, "Not put back yet") && Shows(w, "Nothing is changed"))), "Overview: “Try again” puts it back, and the card goes away");

            // The ordinary way: the button on the Overview.
            string bad = s.Engine.StartGoal(Plan.Make(s.Engine.MyGoals.Find(g => g.Id == "quiet"), s.Engine.See())); d.Invoke(() => s.Refresh()); Checks.Is(bad == null && Checks.Until(() => d.Invoke(() => Named(w, "Stop this goal") != null)), "Overview: started once more, the button is there", bad);
            d.Invoke(() => Click(w, "Stop this goal")); Checks.Is(Checks.Until(() => s.Engine.Running == null && !PowerPlan.Changed && PowerPlan.Read(scheme, PowerPlan.MaxState, true) == before) && Checks.Until(() => d.Invoke(() => Named(w, "Stop this goal") == null)), "Overview: “Stop this goal” puts everything back, and the button goes away");
            s.Engine.DropGoal("quiet");
        }
    }
}
