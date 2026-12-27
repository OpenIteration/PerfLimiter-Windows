// Goals: choose one, see exactly what it would change here, and start it. And the ways back, with what each one gives back.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace PerfLimiter.Ui
{
    internal sealed partial class MainWindow
    {
        const string Unwritten = "This counts until PerfLimiter quits: the settings file could not be written.";
        string goalChosen = "ai"; readonly Dictionary<string, Goal> drafts = new();      // edits that are not saved yet, for as long as the window exists

        /// Reads next to the window what a preview needs. The text is a reason when that failed.
        static async Task<(T Made, string Bad)> Previewed<T>(Func<T> make) where T : class
        {
            try { return (await Task.Run(make), null); }
            catch (Exception x) when (x is Win32Exception or InvalidOperationException or TimeoutException or System.IO.IOException or UnauthorizedAccessException) { return (null, "The power plan can’t be read now. " + x.Message); }
        }
        static UIElement StepRow(Step x)
        {
            var to = U.T(x.From + "  →  " + x.To, 13.5); U.Named(to, x.What + ": now " + x.From + ", then " + x.To); var what = U.T(x.What, 13.5, "Text2"); what.VerticalAlignment = to.VerticalAlignment = VerticalAlignment.Top;
            var row = U.Cols("300,*", 12, what, to); row.Margin = new Thickness(0, 5, 0, 0); return row;
        }
        static UIElement Lines(string title, IEnumerable<string> all, string glyph = null)
        {
            var text = U.V(3); foreach (string x in all) text.Children.Add(glyph == null ? U.T(x, 13.5) : U.Cols("Auto,*", 8, AtTop(U.Icon(glyph, 14, "AccentText")), U.T(x, 13.5)));
            var row = U.Cols("150,*", 12, AtTop(U.T(title, 13.5, "Text2")), text); row.Margin = new Thickness(0, 10, 0, 0); return row;
        }
        static T AtTop<T>(T x) where T : FrameworkElement { x.VerticalAlignment = VerticalAlignment.Top; return x; }

        // ---- the page
        UIElement GoalsPage()
        {
            var on = U.V(0); var cards = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 0, -4, 0) }; var title = U.T("", 15, "Text", true); var preview = U.V(0); var form = U.V(12); var status = U.T("", 12.5, "Text2"); var chosenName = U.T("", 14, "Text", true); var brief = U.T("", 13, "Text2");
            var start = U.Btn("Start this goal", null, "BtnAccent"); var stop = StopButton(); var anew = U.Btn("Start again", null); anew.ToolTip = "The time starts over"; var save = U.Btn("Save", null); var twin = U.Btn("Duplicate", null); var drop = U.Btn("Delete", null); Plan plan = null; Budget left = null; Situation here = null; string shown = null, onBefore = null, spoken = null, untilShown = null; StackPanel until = null; bool busy = false, again = false; Action mine = null;
            Goal goal = null; TextBox nameBox = null; Goal Stored(string id) => e.MyGoals.Find(g => g.Id == id);

            // The preview is made again after every reading and every edit, and drawn again only when it says something else.
            async void Ask()
            {
                if (busy) { again = true; return; } busy = true;
                do
                {
                    again = false; var g = goal.Copy(); var (made, bad) = await Previewed(() => { var s = e.See(); return Tuple.Create(Plan.Make(g, s), s); }); if (refresh != mine) return;
                    here = made?.Item2; left = here?.RunningBudget; Running(); if (!again) Show(made?.Item1, bad);
                } while (again);
                busy = false;
            }
            // The goal on the page is the one that is on, with the same values.
            bool Same() => e.Running is { Pending: null } run && run.Plan.Goal.Line == goal.Line;
            void Show(Plan p, string bad)
            {
                bool same = p != null && Same(); start.Visibility = same ? Visibility.Collapsed : Visibility.Visible; stop.Visibility = same ? Visibility.Visible : Visibility.Collapsed; anew.Visibility = same && goal.Minutes > 0 ? Visibility.Visible : Visibility.Collapsed;
                plan = p; start.IsEnabled = anew.IsEnabled = p != null && p.Blocked == null; title.Text = "What “" + goal.Name + (same ? "” has changed" : "” would do now"); chosenName.Text = goal.Name; if (same) { Now(e.Running); return; }
                // Said aloud when something else is in the way or changes, not when only the end time moves on with the clock.
                string line = p?.Short ?? bad, aloud = p == null ? bad : p.Blocked ?? p.Steps.Count + " " + p.Conflicts.Count; if (aloud != spoken) U.Say(brief, line); else brief.Text = line; spoken = aloud;
                string key = p == null ? bad : string.Join("|", p.Steps.Select(x => x.ToString()).Concat(p.Conflicts).Concat(p.Tradeoffs).Concat(p.Stops).Concat(p.Stays).Concat(new[] { p.Blocked, p.Budget?.Sum, p.Budget?.Recent, p.Budget?.Verdict }));
                if (key == shown) return; shown = key; preview.Children.Clear(); if (p == null) { preview.Children.Add(U.T(bad, 13.5, "Bad")); return; }
                if (p.Steps.Count == 0) preview.Children.Add(U.T("Nothing changes.", 13.5));
                foreach (var x in p.Steps) preview.Children.Add(StepRow(x));
                if (p.Budget is { } b) preview.Children.Add(Lines("Battery budget, if started now", b.Said.Concat(new[] { Budget.Honest })));
                else if (p.Blocked == null && goal.Deadline) preview.Children.Add(Lines("Battery budget", new[] { "This battery doesn’t report its energy in Wh, so there is no number to compare with." }));
                if (p.Conflicts.Count > 0) preview.Children.Add(Lines("Good to know first", p.Conflicts, "\uE7BA"));
                if (p.Tradeoffs.Count > 0) preview.Children.Add(Lines("What it costs", p.Tradeoffs));
                preview.Children.Add(Lines("It ends", p.Stops)); preview.Children.Add(Lines("Not touched", p.Stays));
                var note = U.T("These are requests to Windows, not measured results. While the goal is on, “Check the effect” on Performance shows what they do on this PC.", 12.5, "Text2"); note.Margin = new Thickness(0, 12, 0, 0); preview.Children.Add(note);
            }
            // What is in force because of it, and what each value goes back to.
            void Now(GoalRun run)
            {
                if (run == null || here?.Running != run.Name) return;      // read just before it started: the next reading has it
                var g = GivenBack.Goal(here); if (spoken != run.Line) U.Say(brief, run.Line); spoken = run.Line; brief.Text = run.Line;
                string key = "on|" + string.Join("|", g.Back.Select(x => x.ToString()).Concat(g.Stays).Concat(left == null ? new string[0] : left.Said)); if (key == shown) return; shown = key; preview.Children.Clear();
                if (g.Back.Count == 0) preview.Children.Add(U.T("Nothing had to change: Windows had these values already.", 13.5));
                foreach (var x in g.Back) { var what = U.T(x.What, 13.5, "Text2"); var row = U.Cols("300,*", 12, AtTop(what), AtTop(U.T(x.From + "  (goes back to " + x.To + ")", 13.5))); row.Margin = new Thickness(0, 5, 0, 0); preview.Children.Add(row); }
                if (left != null) preview.Children.Add(Lines("Battery until then", left.Said)); if (g.Stays.Count > 0) preview.Children.Add(Lines("When it stops", g.Stays));
                var note = U.T("These are requests to Windows, not measured results. “Check the effect” on Performance shows what they do on this PC.", 12.5, "Text2"); note.Margin = new Thickness(0, 12, 0, 0); preview.Children.Add(note);
            }
            // The plan on the screen belongs to the values before this edit, so it can't be started any more.
            void Edited(Action<Goal> how) { how(goal); drafts[goal.Id] = goal; plan = null; start.IsEnabled = anew.IsEnabled = false; Status(); Ask(); }
            void Status()
            {
                var kept = Stored(goal.Id); bool same = kept != null && kept.Line == goal.Line, preset = Goals.Presets.Any(p => p.Id == goal.Id), changed = preset && Goals.Saved(e.Settings["goals"]).Any(g => g.Id == goal.Id);
                save.IsEnabled = !same && Goal.Parse(goal.Line) != null; U.Say(status, same ? "" : save.IsEnabled ? "Not saved. Save keeps it for the next time." : "Not saved. A name and a clear end time are needed first.");
                drop.Content = preset ? "Use the original again" : "Delete"; drop.IsEnabled = !preset || changed || !same;
            }
            void Cards()
            {
                cards.Children.Clear();
                foreach (var g in e.MyGoals)
                {
                    var b = U.Styled(new RadioButton { GroupName = "goal", Margin = new Thickness(4), IsChecked = g.Id == goalChosen, Content = U.Cols("Auto,*", 10, AtTop(U.Icon(Goals.Glyph(g.Kind), 20, "AccentText")), AtTop(U.V(3, U.T(g.Name, 14, "Text", true), U.T(g.Brief(), 12.5, "Text2")))) }, "Choice"); U.Named(b, g.Name + ". " + g.Brief());
                    string id = g.Id; b.Checked += (_, _) => Choose(id); cards.Children.Add(b);
                }
            }
            void Choose(string id)
            {
                goalChosen = id; goal = drafts.TryGetValue(id, out var draft) ? draft : Stored(id) ?? Goals.Presets[0].Copy(); goalChosen = goal.Id; shown = null; preview.Children.Clear(); plan = null; start.IsEnabled = anew.IsEnabled = false; Form(); Status(); Ask();
            }
            void Form()
            {
                form.Children.Clear(); UIElement Row(string label, UIElement control, string why = null) { var says = U.V(2, U.T(label, 13.5)); if (why != null) says.Children.Add(U.T(why, 12.5, "Text2")); says.VerticalAlignment = VerticalAlignment.Center; return U.Cols("190,*", 12, says, control); }
                var name = U.Styled(new TextBox { Text = goal.Name, Width = 240, MaxLength = 32, HorizontalAlignment = HorizontalAlignment.Left }, "Field"); U.Named(name, "Name of this goal"); nameBox = name; name.TextChanged += (_, _) => Edited(g => g.Name = Goals.CleanName(name.Text)); form.Children.Add(Row("Name", name));
                form.Children.Add(Row("Processor boost", U.Segments("Processor boost", new (string, bool, Action)[] { ("Leave unchanged", goal.Boost == null, () => Edited(g => g.Boost = null)), ("Off", goal.Boost == 0, () => Edited(g => g.Boost = 0)), ("On", goal.Boost == 1, () => Edited(g => g.Boost = 1)), ("Aggressive", goal.Boost == 2, () => Edited(g => g.Boost = 2)) })));
                form.Children.Add(Row("Maximum processor state", Number("Maximum processor state in percent", 20, 60, goal.CpuMax, (g, v) => g.CpuMax = v), "Percent. A policy, not a speed."));
                form.Children.Add(Row("Energy preference", Number("Energy preference, 0 work to 100 saving", 0, 50, goal.Preference, (g, v) => g.Preference = v), "0 favors work, 100 saving."));
                form.Children.Add(Row("These apply", U.Segments("When the processor settings apply", new (string, bool, Action)[] { ("Always", goal.Applies == When.Always, () => Edited(g => g.Applies = When.Always)), ("Plugged in", goal.Applies == When.PluggedIn, () => Edited(g => g.Applies = When.PluggedIn)), ("On battery", goal.Applies == When.OnBattery, () => Edited(g => g.Applies = When.OnBattery)) })));
                form.Children.Add(Row("Sleep", U.Segments("Sleep", new (string, bool, Action)[] { ("Leave unchanged", goal.Awake == null, () => Edited(g => g.Awake = null)), ("Keep awake", goal.Awake == true, () => Edited(g => g.Awake = true)), ("May sleep", goal.Awake == false, () => Edited(g => g.Awake = false)) })));

                var at = U.Styled(new TextBox { Text = Goals.Typed(Goals.EndOf(goal.At >= 0 ? goal : new Goal { Minutes = 120 }, DateTime.Now).Value), Width = 110, MaxLength = 9 }, "Field"); U.Named(at, "Time the goal ends, for example 18:30");
                var clock = U.H(8, at, U.T("The next time it is that late.", 12.5, "Text2")); clock.Visibility = goal.At == Goal.Untimed ? Visibility.Collapsed : Visibility.Visible;
                void Typed() => Edited(g => { g.Minutes = 0; g.At = Goals.Time(at.Text) ?? Goal.Unfinished; }); at.TextChanged += (_, _) => Typed();
                void For(int minutes) { clock.Visibility = Visibility.Collapsed; Edited(g => { g.At = Goal.Untimed; g.Minutes = minutes; }); }
                bool Lasts(int minutes) => goal.At == Goal.Untimed && goal.Minutes == minutes;
                var ends = new List<(string, bool, Action)> { ("1 hour", Lasts(60), () => For(60)), ("2 hours", Lasts(120), () => For(120)), ("4 hours", Lasts(240), () => For(240)), ("Until", goal.At != Goal.Untimed, () => { clock.Visibility = Visibility.Visible; Typed(); }) };
                if (!goal.Deadline) ends.Insert(0, ("When I stop it", Lasts(0), () => For(0)));       // a deadline without a time is none
                form.Children.Add(Row(goal.Deadline ? "The battery has to last" : "It ends", U.V(8, U.Segments("When the goal ends", ends), clock)));
                if (goal.Deadline) form.Children.Add(Row("Keep in reserve", U.WithBox(U.Slide("Battery reserve in percent", 0, 50, goal.Reserve, 1, v => Edited(g => g.Reserve = (int)v)), "Battery reserve in percent, typed"), "Percent of a full battery."));
            }
            // Left unchanged, or a number.
            UIElement Number(string name, int low, int usual, int? value, Action<Goal, int?> put)
            {
                int v = value ?? usual; var slide = U.WithBox(U.Slide(name, low, 100, v, 1, x => { v = (int)x; Edited(g => put(g, v)); }), name + ", typed"); slide.Visibility = value == null ? Visibility.Collapsed : Visibility.Visible;
                return U.V(6, U.Segments(name, new (string, bool, Action)[] { ("Leave unchanged", value == null, () => { slide.Visibility = Visibility.Collapsed; Edited(g => put(g, null)); }), ("Set", value != null, () => { slide.Visibility = Visibility.Visible; Edited(g => put(g, v)); }) }), slide);
            }
            // Another goal than the one on the page, or one that is not all put back. What the page itself is about needs no second card.
            void Running()
            {
                var run = Same() ? null : e.Running; string now = run == null ? null : run.Line + run.Pending; if (now == onBefore) { Until(); return; } onBefore = now; untilShown = null; on.Children.Clear(); on.Margin = new Thickness(0, 0, 0, run == null ? 0 : 12); if (run == null) return;
                until = U.V(0); on.Children.Add(U.Card(U.V(0, U.Cols("*,Auto", 16, U.V(2, U.T(run.Line, 15, "Text", true), U.T(run.Pending ?? "The Overview shows what goes back when it stops.", 13.5, "Text2")), run.Pending == null ? StopButton() : AgainButton()), until))); Until();
            }
            // Only the words are made anew with every reading, never the button next to them.
            void Until()
            {
                string key = e.Running == null || Same() || left == null ? null : string.Join("|", left.Said); if (until == null || key == untilShown) return; untilShown = key;
                until.Children.Clear(); if (key != null) until.Children.Add(Lines("Battery until then", left.Said));
            }

            void Start(Button b) { var go = plan; if (go != null) Do(() => e.StartGoal(go), "“" + goal.Name + "” is on.", b); }
            start.Click += (_, _) => Start(start); anew.Click += (_, _) => Start(anew);
            save.Click += (_, _) =>
            {
                bool written = e.SaveGoal(goal); if (Stored(goal.Id)?.Line != goal.Line) { Note($"There are {Goals.Most} saved goals already. Delete one first.", true); return; }
                drafts.Remove(goal.Id); goal = goal.Copy(); Cards(); Status(); Note(written ? "Saved." : Unwritten, !written);
            };
            twin.Click += (_, _) =>
            {
                var g = Goals.Duplicate(e.Settings["goals"], goal); bool written = e.SaveGoal(g); if (Stored(g.Id) == null) { Note(g.Name.Length > 0 && Goals.Saved(e.Settings["goals"]).Count >= Goals.Most ? $"There are {Goals.Most} saved goals already. Delete one first." : "Finish this goal first: it needs a name and a time.", true); return; }
                goalChosen = g.Id; Cards(); Choose(g.Id); nameBox.Focus(); nameBox.SelectAll(); Note(written ? "Duplicated. Change the copy here." : Unwritten, !written);
            };
            drop.Click += (_, _) =>
            {
                // Every other change of the saved goals shows a message of its own, which takes the place of this one and its Undo.
                string id = goal.Id, was = e.Settings["goals"], name = goal.Name; drafts.TryGetValue(id, out var draft); bool written = e.DropGoal(id); drafts.Remove(id);
                void Back() { bool kept = e.PutGoals(was); if (draft != null) drafts[id] = draft; goalChosen = id; if (Current == "goals") Go("goals"); Note(kept ? "It is back." : Unwritten, !kept); }
                string next = Stored(id) == null ? Goals.Presets[0].Id : id; goalChosen = next; Cards(); Choose(next);
                Note((next == id ? "The original is back." : $"“{name}” is deleted.") + (written ? "" : " " + Unwritten), !written, "Undo", Back);
            };

            var picked = goalChosen; mine = () => { Running(); Ask(); }; refresh = mine; if (Stored(picked) == null) goalChosen = Goals.Presets[0].Id; Cards(); Choose(goalChosen);
            // What an edit does, and the button, stay in sight while the page is scrolled.
            start.VerticalAlignment = anew.VerticalAlignment = VerticalAlignment.Center; stop.Visibility = anew.Visibility = Visibility.Collapsed; var bar = U.Card(U.Cols("*,Auto", 16, U.V(1, chosenName, brief), U.H(8, start, anew, stop)), 12); bar.SetResourceReference(Border.BackgroundProperty, "Raised"); bar.Margin = new Thickness(24, 8, 24, 14); bar.MaxWidth = 980; Grid.SetRow(bar, 1);
            var root = new Grid(); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.Children.Add(Scroll("Goals", null, U.V(0, on, U.T("For some time, the PC is set up for one thing. Then everything is as it was before.", 13.5, "Text2")), cards, U.Card(U.V(8, title, preview)), U.Card(U.V(14, U.T("This goal", 15, "Text", true), form, U.V(8, U.H(8, save, twin, drop), status))))); root.Children.Add(bar); return root;
        }

        // ---- the ways back
        /// The plain Windows settings in one line, with the values behind a button. open: whether they are shown, kept by the caller.
        static UIElement Folded(IReadOnlyList<Step> all, bool open, Action<bool> set)
        {
            var values = U.V(0); foreach (var x in all) values.Children.Add(StepRow(x)); Button more = null; void Look() { values.Visibility = open ? Visibility.Visible : Visibility.Collapsed; more.Content = open ? "Hide details" : "Details"; }
            more = U.Btn("Details", () => { open = !open; set(open); Look(); }); more.MinHeight = 28; more.Padding = new Thickness(10, 3, 10, 4); Look();
            return U.V(0, U.Cols("*,Auto", 12, U.T(all.Count == 1 ? "1 Windows power setting goes back" : all.Count + " Windows power settings go back", 13.5), more), values);
        }
        Button StopButton() { var b = U.Btn("Stop this goal", () => Do(() => e.StopGoal(), "The goal has ended. What it changed is back.")); b.VerticalAlignment = VerticalAlignment.Center; return b; }

        Button AgainButton() { var b = U.Btn("Try again", null, "BtnAccent"); b.VerticalAlignment = VerticalAlignment.Center; b.Click += (_, _) => Do(() => e.RestoreAgain(), "Everything is back.", b); return b; }

        /// For the Overview: what is not put back yet, the button that stops a goal, and what each way back would do now.
        (UIElement Pending, UIElement Stop, UIElement Ways, Action Refresh) WaysBack()
        {
            var pending = U.V(0); var stop = StopButton(); stop.Margin = new Thickness(0, 0, 0, 8); var ways = U.V(10); var tabs = new ContentControl { Focusable = false }; var body = U.V(0); var power = U.V(0); string choice = null, powerShown = null, options = null, shown = null, owed = null; bool busy = false, open = false; Action mine = null; Situation now = null;
            pending.Visibility = stop.Visibility = ways.Visibility = Visibility.Collapsed; ways.Children.Add(power); ways.Children.Add(U.V(6, U.T("What goes back, and what stays", 14, "Text", true), tabs)); ways.Children.Add(body);
            async void Ask()
            {
                bool any = e.Changed || e.RestorePending; stop.Visibility = e.Running is { Pending: null } ? Visibility.Visible : Visibility.Collapsed;
                if (!any) { ways.Visibility = pending.Visibility = Visibility.Collapsed; options = shown = owed = powerShown = null; return; }
                if (busy) return; busy = true; mine ??= refresh; var (s, bad) = await Previewed(() => e.See()); busy = false; if (refresh != mine) return;
                if (s == null) { ways.Visibility = Visibility.Visible; shown = null; body.Children.Clear(); body.Children.Add(U.T(bad, 13.5, "Bad")); return; }
                now = s; Owed(); Power(); Choices(); Show();
            }
            // The deadline that is on, up to its own end: whether the battery still gets there.
            void Power()
            {
                var b = now.RunningBudget; string key = b == null ? null : string.Join("|", b.Said); power.Visibility = key == null ? Visibility.Collapsed : Visibility.Visible; if (key == powerShown) return; powerShown = key;
                power.Children.Clear(); if (b != null) power.Children.Add(Lines("Battery until " + Goals.Clock(now.RunningEnds.Value, now.Now), b.Said));
            }
            void Choices()
            {
                // These only choose what is shown. They are worded as questions, because the buttons that act stand right above.
                // A goal that is over has nothing left to stop. What is owed stands in its own card, with "Try again".
                string all = (now.Running != null && !now.RunningOver ? "goal " : "") + (now.Apps.Count > 0 ? "apps " : "") + "all"; if (all == options) return;
                var some = all.Split(' '); options = all; if (!some.Contains(choice)) choice = some[0]; shown = null;
                tabs.Content = some.Length == 1 ? U.T("If I release everything", 13, "Text2") : U.Segments("Which way back", some.Select(x => (x == "goal" ? "If I stop the goal" : x == "apps" ? "If I release an app" : "If I release everything", x == choice, (Action)(() => { choice = x; Show(); }))));
            }
            void Show()
            {
                var g = choice == "goal" ? GivenBack.Goal(now) : choice == "apps" ? GivenBack.Apps(now) : GivenBack.All(now); bool above = Listed(); var raw = g.Back.Where(Goals.Raw).ToList(); string key = choice + above + string.Join("|", g.Back.Select(x => x.ToString()).Concat(g.Stays)); ways.Visibility = Visibility.Visible; if (key == shown) return; shown = key;
                body.Children.Clear(); if (g.Back.Count == 0) body.Children.Add(U.T("Nothing has to go back: everything is as before already.", 13.5));
                if (choice == "apps") body.Children.Add(U.T("Apps has a Release for each app. It frees that one and no other:", 13.5, "Text2"));
                foreach (var x in g.Back.Where(x => !Goals.Raw(x))) body.Children.Add(StepRow(x));
                // The red card above lists the same values while they are not back yet.
                if (raw.Count > 0) { var fold = above ? U.T("The Windows power settings listed above go back.", 13.5) : Folded(raw, open, on => open = on); ((FrameworkElement)fold).Margin = new Thickness(0, 6, 0, 0); body.Children.Add(fold); }
                if (g.Stays.Count > 0) body.Children.Add(Lines("What stays", g.Stays));
            }
            bool Listed() => now.Pending.Count > (e.RestorePending ? 1 : 0);      // more than the fan is owed: its values stand in the red card
            void Owed()
            {
                string key = now.Pending.Count == 0 ? null : string.Join("|", now.Pending.Concat(GivenBack.Owed(now).Select(x => x.ToString()))); pending.Visibility = key == null ? Visibility.Collapsed : Visibility.Visible; if (key == owed) return; owed = key; pending.Children.Clear(); if (key == null) return;
                var text = U.V(6, U.T("Not put back yet", 15, "Text", true)); foreach (string x in now.Pending) text.Children.Add(U.T(x, 13.5));
                if (Listed()) foreach (var x in GivenBack.Owed(now)) text.Children.Add(StepRow(x));
                var card = U.Card(U.Cols("Auto,*,Auto", 14, AtTop(U.Icon("\uE7BA", 20, "Bad")), text, AtTop(AgainButton()))); card.SetResourceReference(Border.BorderBrushProperty, "Bad"); card.Margin = new Thickness(0, 0, 0, 12); pending.Children.Add(card);
            }
            return (pending, stop, ways, Ask);
        }
    }
}
