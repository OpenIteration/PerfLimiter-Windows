// "Compare runs" on the Local AI page: which measured GPU target kept the speed you need with the least chip power
// (RunComparison.cs). It reads one file you choose, or the published example, and shows a decision. It has no way to change
// anything: nothing in this file knows the rest of the app. Nothing is stored; closing the window forgets the file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace PerfLimiter.Ui
{
    // What is open, and the goal. The window keeps one, so that a look at another page loses nothing.
    internal sealed class RunDesk
    {
        bool example, mineShown; int turn, same = 1; string lastBad;
        /// The page on the screen draws itself again. A file may be read while the person looks at another page and comes back to a new one.
        internal Action Changed;
        internal bool Reading { get; private set; }
        /// The last file that was valid and confirmed. The example never touches it.
        internal RunSet Mine { get; private set; }
        /// A valid file that waits for the person to say its rows belong together.
        internal RunSet Waiting { get; private set; }
        internal bool Comparable; internal string Problem { get; private set; } internal RunGoal Goal = new();
        internal RunSet Runs => example ? RunExample.Set : mineShown ? Mine : null;

        internal void ShowExample() { example = true; Problem = null; }
        internal void ShowMine() { if (Mine == null) return; example = false; mineShown = true; Problem = null; }
        /// A file that can't be used changes nothing but the message.
        internal void Take(byte[] data)
        {
            var set = RunFile.Read(data, out string bad); if (set == null) { CouldNotOpen(bad); return; }
            Comparable = false; Problem = null; if (set.Source == RunSource.Example) { Waiting = null; ShowExample(); } else Waiting = set;
        }
        /// The same answer again is counted: otherwise nobody would see or hear that the file was read once more.
        internal void CouldNotOpen(string why) { same = Problem != null && why == lastBad ? same + 1 : 1; lastBad = why; Problem = why + (same > 1 ? " Read " + same + " times, same problem." : "") + " Nothing was changed."; }
        /// A read starts. Only the latest one counts.
        internal int Begin() { Reading = true; return ++turn; }
        /// Its file is here. False, and the file is dropped, if another one was opened or everything was cleared in the meantime.
        internal bool End(int began, byte[] data, string bad) { if (began != turn) return false; Reading = false; if (bad != null) CouldNotOpen(bad); else Take(data); return true; }
        internal bool Confirm() { if (!Comparable || Waiting == null) return false; Mine = Waiting; Waiting = null; Comparable = false; ShowMine(); return true; }
        internal void DropWaiting() { Waiting = null; Comparable = false; Problem = null; }
        internal void Clear() { turn++; Reading = false; Mine = Waiting = null; example = mineShown = Comparable = false; Problem = null; Goal = new RunGoal(); }

        /// Reads one ordinary file, at most a byte more than allowed.
        internal static (byte[] Data, string Problem) Bytes(string path)
        {
            try
            {
                if (!File.Exists(path)) return (null, "That file could not be opened.");
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var all = new byte[RunFile.MostBytes + 1]; int n = 0, more; while (n < all.Length && (more = f.Read(all, n, all.Length - n)) > 0) n += more;
                Array.Resize(ref all, n); return (all, null);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Security.SecurityException) { return (null, "That file could not be opened."); }
        }
    }

    // One thing for a screen reader, with one sentence, instead of the many small texts inside it. Without a sentence it is only a picture.
    internal sealed class Spoken : Decorator
    {
        internal Spoken(string sentence, UIElement inside) { Child = inside; if (sentence != null) U.Named(this, sentence); }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        sealed class Peer : FrameworkElementAutomationPeer
        {
            internal Peer(Spoken owner) : base(owner) { }
            bool Says => !string.IsNullOrEmpty(AutomationProperties.GetName(Owner));
            protected override string GetClassNameCore() => nameof(Spoken);
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
            protected override List<AutomationPeer> GetChildrenCore() => null;
            protected override bool IsControlElementCore() => Says;
            protected override bool IsContentElementCore() => Says;
        }
    }

    internal sealed class CompareRuns : StackPanel
    {
        /// The two ways out of this page. A check puts its own here, so that it opens no dialog and leaves the clipboard alone.
        internal static Func<Window, string> Ask = owner =>
        {
            var from = new Microsoft.Win32.OpenFileDialog { Title = "Open my results", Filter = "Comparison file (*.json)|*.json|All files (*.*)|*.*", CheckFileExists = true, RestoreDirectory = true };
            return from.ShowDialog(owner) == true ? from.FileName : null;
        };
        internal static Action<string> Put = text => Clipboard.SetText(text);
        internal static Func<string, (byte[] Data, string Problem)> Load = RunDesk.Bytes;

        readonly RunDesk desk; readonly Action<string, bool> tell; Window window; bool drawing;
        readonly TextBlock problem = U.T("", 13.5), empty = U.T("Nothing is open. Your file stays where it is: it is read once, not copied or sent, and forgotten when you close this window.", 13, "Text2"), busy = U.T("", 13, "Text2");
        readonly Grid problemRow; readonly Button open, back, example, template, how; readonly TextBlock about, fields; readonly Border decision;
        // a file that waits
        readonly Border waiting; readonly TextBlock waitingName = U.T("", 15, "Text", true), waitingWhat = U.T("", 13, "Text2"); readonly CheckBox comparable; readonly Button use;
        // the result
        readonly StackPanel result; readonly TextBlock title = U.T("", 15, "Text", true), context = U.T("", 12.5, "Text2"), generation = U.T("", 13.5), prompt = U.T("", 13.5);
        readonly Slider generationSlide, promptSlide; readonly CheckBox protect; readonly StackPanel promptRow;
        readonly TextBlock headline = U.T("", 18, "Text", true), detail = U.T("", 13.5), readOnly = U.T("", 12.5, "Text2"); readonly StackPanel bars = new(), table = new(), trust = new();
        readonly WrapPanel actions; readonly Button copy, reset;

        /// Nothing of the app is handed in but a place for short messages and the way to the guide.
        internal CompareRuns(RunDesk desk, Action<string, bool> tell, Action guide)
        {
            this.desk = desk; this.tell = tell;
            open = Key(U.Btn("Open my results…", Open), "Ctrl+O"); example = U.Btn("Explore one M4 Max example", () => { desk.ShowExample(); Draw(); Answer(); }); example.ToolTip = "Published figures of one Mac, kept apart from your own. History, not advice for this PC.";
            back = U.Btn("Back to my results", () => { desk.ShowMine(); Draw(); generationSlide.Focus(); Answer(); });
            template = U.Btn("Copy a blank results file", () => Copied(RunFile.Template, "A blank file is on the clipboard. Save it as .json and replace the zeros with your means."));
            how = U.Btn("How to measure", guide); how.ToolTip = "Opens the short guide on GitHub in your browser.";
            fields = U.T("In the file, decodeTps and promptTps are tokens per second while the model writes and while it reads a long prompt. chipW is the mean power of the graphics card in watts while the model writes.", 13, "Text2"); AutomationProperties.SetLiveSetting(busy, AutomationLiveSetting.Polite);
            var mark = U.Icon("\uE7BA", 16, "Bad"); mark.VerticalAlignment = VerticalAlignment.Top; mark.Margin = new Thickness(0, 2, 0, 0); problemRow = U.Cols("Auto,*", 10, mark, problem); AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Assertive);
            about = U.T("How little chip power did a local model use while keeping the speed you need? This only reads figures somebody measured. It changes no setting and starts no model.", 13, "Text2");
            Children.Add(U.Card(U.V(10, U.V(2, U.T("Compare runs", 15, "Text", true), about), Row(open, example, back, template, how), busy, problemRow, empty, fields)));

            comparable = Tick("Every row comes from the same computer, system version, power source, model, quantization, context length, runtime and task.", on => { desk.Comparable = on; use.IsEnabled = on; });
            use = U.Btn("Compare these runs", () => { if (!desk.Confirm()) return; Draw(); generationSlide.Focus(); Answer(); }, "BtnAccent");
            waiting = U.Card(U.V(10, U.V(2, waitingName, waitingWhat), comparable, Row(use, U.Btn("Don’t use this file", () => { desk.DropWaiting(); Draw(); open.Focus(); }))));

            generationSlide = U.Slide("Minimum generation speed in percent", RunGoal.Least, RunGoal.Most, desk.Goal.MinGeneration, 1, _ => Goal()); promptSlide = U.Slide("Minimum long-prompt speed in percent", RunGoal.Least, RunGoal.Most, desk.Goal.MinPrompt, 1, _ => Goal());
            protect = Tick("Also protect long prompts", _ => Goal()); promptRow = U.V(0, prompt, U.WithBox(promptSlide, "Minimum long-prompt speed in percent, typed"));
            var goals = U.Card(U.V(10, U.V(0, generation, U.WithBox(generationSlide, "Minimum generation speed in percent, typed")), protect, promptRow, U.T("In percent of the speed with limits off. A model can answer quickly and still take longer to read a long prompt.", 12.5, "Text2")));
            AutomationProperties.SetLiveSetting(headline, AutomationLiveSetting.Polite); var eye = U.Icon("\uE7B3", 14, "Text2"); eye.VerticalAlignment = VerticalAlignment.Top; eye.Margin = new Thickness(0, 2, 0, 0);
            decision = U.Card(U.V(10, U.V(2, title, context), U.V(3, headline, detail), new Spoken(null, bars), U.Cols("Auto,*", 8, eye, readOnly)));
            result = U.V(12, decision, goals, U.Card(U.V(10, table, trust))); actions = Row(copy = Key(U.Btn("Copy comparison", Copy), "Ctrl+Shift+C"), reset = Key(U.Btn("Reset goal", Reset), "Ctrl+R"), Key(U.Btn("Clear everything", Clear), "Ctrl+Shift+Delete"));
            foreach (FrameworkElement x in new FrameworkElement[] { waiting, result, actions }) { x.Margin = new Thickness(0, 12, 0, 0); Children.Add(x); }
            // The keys work as long as this page is open, wherever the focus is.
            Loaded += (_, _) => { if (window != null) window.PreviewKeyDown -= Keys; window = Window.GetWindow(this); if (window != null) window.PreviewKeyDown += Keys; desk.Changed = Draw; Draw(); };
            Unloaded += (_, _) => { if (window != null) window.PreviewKeyDown -= Keys; window = null; if (desk.Changed == (Action)Draw) desk.Changed = null; };
            Draw();
        }

        /// The answer comes into view, also when it was opened from further down.
        void Answer() { UpdateLayout(); decision.BringIntoView(); }

        // ---- small parts
        /// Buttons side by side, and below each other where the window is too narrow.
        static WrapPanel Row(params FrameworkElement[] all) { var p = new WrapPanel { Margin = new Thickness(0, 10, 0, -8) }; foreach (var x in all) { x.Margin = new Thickness(0, 0, 8, 8); p.Children.Add(x); } return p; }
        static Button Key(Button b, string keys) { b.ToolTip = keys; AutomationProperties.SetAcceleratorKey(b, keys); return b; }
        /// A switch that also answers when a screen reader flips it, which raises no click.
        static CheckBox Tick(string text, Action<bool> set) { var c = U.Toggle(text, null, false, _ => { }); c.Checked += (_, _) => set(true); c.Unchecked += (_, _) => set(false); return c; }
        static void Show(UIElement x, bool on) => x.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        /// A changed text that a screen reader should say by itself.
        static void Say(TextBlock t, string text)
        {
            if (t.Text == text) return; t.Text = text; U.Say(t);
        }

        // ---- what the buttons do
        void Keys(object sender, KeyEventArgs k)
        {
            bool shift = Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift), runs = desk.Runs != null;
            if (Keyboard.Modifiers != ModifierKeys.Control && !shift) return;
            if (!shift && k.Key == System.Windows.Input.Key.O) Open(); else if (!shift && runs && k.Key == System.Windows.Input.Key.R) Reset();
            else if (shift && runs && k.Key == System.Windows.Input.Key.C) Copy(); else if (shift && (runs || desk.Waiting != null || desk.Reading) && k.Key == System.Windows.Input.Key.Delete) Clear(); else return;
            k.Handled = true;
        }
        async void Open()
        {
            if (Ask(Window.GetWindow(this)) is not { Length: > 0 } path) return;
            int began = desk.Begin(); var file = Task.Run(() => Load(path));
            // Most files are here at once. Only a slow one, from a network or a cloud folder, needs a word.
            if (await Task.WhenAny(file, Task.Delay(300)) != file) desk.Changed?.Invoke();
            var (data, bad) = await file; if (!desk.End(began, data, bad)) return;
            desk.Changed?.Invoke(); if (!IsLoaded) return;
            if (desk.Problem != null) problemRow.BringIntoView(); else if (desk.Waiting != null) comparable.Focus();
        }
        void Goal() { if (drawing) return; desk.Goal = new RunGoal((int)Math.Round(generationSlide.Value), protect.IsChecked == true, (int)Math.Round(promptSlide.Value)); Draw(); }
        void Reset() { desk.Goal = new RunGoal(); Draw(); }
        void Clear() { desk.Clear(); Draw(); open.Focus(); tell("Cleared. Nothing was kept.", false); }
        void Copy() { if (desk.Runs is { } s) Copied(RunWords.Copy(s, RunSelection.Choose(s, desk.Goal)), "Copied, without your label, file name or model."); }
        void Copied(string text, string said)
        {
            try { Put(text.Replace("\n", "\r\n")); tell(said, false); } catch (COMException) { tell("Another program is using the clipboard. Try again.", true); }
        }

        // ---- the page follows the desk
        void Draw()
        {
            drawing = true;
            try
            {
                var s = desk.Runs; var w = desk.Waiting;
                Show(back, desk.Mine != null && s != desk.Mine); Show(problemRow, desk.Problem != null); Say(problem, desk.Problem ?? ""); Show(empty, s == null && w == null);
                // While a file waits, only the question about it is asked. What the fields mean matters before there is an answer.
                bool first = desk.Mine == null && w == null; Show(example, w == null); Show(template, first); Show(how, first); Show(fields, first && s == null); Show(about, s == null);
                Show(busy, desk.Reading); Say(busy, desk.Reading ? "Reading the file…" : "");
                Show(waiting, w != null); comparable.IsChecked = desk.Comparable; use.IsEnabled = desk.Comparable; if (w != null) Preview(w);
                Show(result, s != null); Show(actions, s != null || w != null || desk.Reading); Show(copy, s != null); Show(reset, s != null); if (s != null) Result(s, RunSelection.Choose(s, desk.Goal));
            }
            finally { drawing = false; }
        }
        void Preview(RunSet w)
        {
            var targets = w.Rows.Where(r => r.Target != null).Select(r => r.Target + "%").ToList();
            waitingName.Text = "The file can be read: “" + w.Cohort + "”";
            waitingWhat.Text = "Limits off and " + (targets.Count == 1 ? "1 GPU target" : targets.Count + " GPU targets") + (targets.Count > 0 ? " (" + string.Join(", ", targets.Take(8)) + (targets.Count > 8 ? ", …" : "") + ")" : "") + ". " + RunWords.Kind(w.Kind) + ".";
        }
        void Result(RunSet s, RunChoice c)
        {
            var g = c.Goal; bool example = s.Source == RunSource.Example;
            title.Text = example ? "Example: one M4 Max Mac" : "Your results: " + s.Cohort; context.Text = example ? RunExample.Context : RunWords.Kind(s.Kind) + ". You confirmed that the rows can be compared." + (s.Kind == RunKind.Windows ? " Chip power is the power of the graphics card." : "");
            generation.Text = $"Keep at least {g.MinGeneration}% of generation speed"; prompt.Text = $"Keep at least {g.MinPrompt}% of long-prompt speed";
            generationSlide.Value = g.MinGeneration; promptSlide.Value = g.MinPrompt; protect.IsChecked = g.ProtectsPrompts; Show(promptRow, g.ProtectsPrompts);
            Say(headline, RunWords.Headline(s, c)); detail.Text = RunWords.Detail(s, c); Show(detail, detail.Text.Length > 0); readOnly.Text = RunWords.ReadOnly(s, c);
            // Pictures of figures that are also in the text above and in the table.
            bars.Children.Clear(); bars.Children.Add(Bar("Generation", c.Chosen.GenerationKept, RunWords.Generation(c.Chosen, g), g.MinGeneration, "Gpu")); bars.Children.Add(Bar("Long prompts", c.Chosen.PromptKept, RunWords.Prompt(c.Chosen, g), g.Prompt, "Gpu")); bars.Children.Add(Bar("Chip power", c.Chosen.PowerRatio, RunWords.Percent(c.Chosen.PowerRatio), null, "Text2"));
            Table(s, c);
            trust.Children.Clear(); foreach (string line in new[] { "The smaller figures are shares of the speed and power with limits off. Chip power was measured during generation." }.Concat(RunWords.Trust(s, c))) { var t = U.T(line, 12.5, "Text2"); t.Margin = new Thickness(0, 2, 0, 0); trust.Children.Add(t); }
        }
        /// Filled to its share of the figure with limits off. The line that sticks out is the minimum asked for.
        static Grid Bar(string name, double share, string text, int? minimum, string brush)
        {
            Grid Part(double at, FrameworkElement inside) { var p = new Grid(); at = Math.Max(0, Math.Min(1, at)); p.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(at, GridUnitType.Star) }); p.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - at, GridUnitType.Star) }); p.Children.Add(inside); return p; }
            var rail = new Border { Height = 8, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) }; rail.SetResourceReference(Border.BackgroundProperty, "Chosen"); rail.SetResourceReference(Border.BorderBrushProperty, "Line");
            var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4) }; fill.SetResourceReference(Border.BackgroundProperty, brush); var all = new Grid { VerticalAlignment = VerticalAlignment.Center, Height = 16 }; all.Children.Add(rail); all.Children.Add(Part(share, fill));
            if (minimum is { } least)
            {
                // An edge in the color of the window keeps it apart from the fill, which has the color of the text in high contrast.
                var line = new Border { Width = 4, BorderThickness = new Thickness(1, 0, 1, 0), Margin = new Thickness(0, 0, -1, 0), HorizontalAlignment = HorizontalAlignment.Right }; line.SetResourceReference(Border.BackgroundProperty, "Text"); line.SetResourceReference(Border.BorderBrushProperty, "Base"); all.Children.Add(Part(least / 100.0, line));
            }
            var figure = U.T(text, 12.5); figure.TextAlignment = TextAlignment.Right; return U.Cols("92,*,72", 10, U.T(name, 12.5), all, figure);
        }

        const string Widths = "1.15*,1*,1*,1*,1.7*";
        void Table(RunSet s, RunChoice c)
        {
            table.Children.Clear(); var head = U.Cols(Widths, 10, U.T("Target", 12.5, "Text2"), U.T("Generation", 12.5, "Text2"), U.T("Long prompt", 12.5, "Text2"), U.T("Chip power", 12.5, "Text2"), U.T("Result", 12.5, "Text2")); head.Margin = new Thickness(8, 0, 8, 4); table.Children.Add(head);
            foreach (var v in c.Verdicts)
            {
                bool first = v.Reason == RunReason.Chosen, off = v.Row.Target == null; string why = RunWords.Reason(v, c), target = RunWords.Target(v.Row.Target, s.Kind), written = RunWords.Number(v.Row.Generation, 1), read = RunWords.Number(v.Row.Prompt, 0), watts = RunWords.Number(v.Row.Chip, 1);
                string Share(string share, RunCertainty sure) => off ? "" : share + RunWords.Unsure(sure);
                UIElement Cell(string value, string share) => share.Length == 0 ? U.T(value, 13.5, "Text", first) : U.V(0, U.T(value, 13.5, "Text", first), U.T(share, 12.5, "Text2"));
                string g = Share(RunWords.Generation(v, c.Goal), v.Generation), p = Share(RunWords.Prompt(v, c.Goal), v.Prompt), w = Share(RunWords.Percent(v.PowerRatio), v.Power);
                var (glyph, tone) = v.Reason switch { RunReason.Chosen => ("\uE73E", "Good"), RunReason.HigherPower or RunReason.SamePower => ("\uEA3A", "Text2"), _ => ("\uE711", "Text2") };
                var sign = U.Icon(glyph, 13, tone); sign.VerticalAlignment = VerticalAlignment.Top; sign.Margin = new Thickness(0, 3, 0, 0);
                var row = U.Cols(Widths, 10, Cell(target, RunWords.Runs(v.Row.Runs)), Cell(written + " tok/s", g), Cell(read + " tok/s", p), Cell(watts + " W", w), U.Cols("Auto,*", 6, sign, U.T(why, 13, "Text", first))); foreach (FrameworkElement x in row.Children) x.VerticalAlignment = VerticalAlignment.Top;
                var line = new Border { Child = row, Padding = new Thickness(8, 7, 8, 7), BorderThickness = new Thickness(0, 1, 0, 0) }; line.SetResourceReference(Border.BorderBrushProperty, "Line"); if (first) line.SetResourceReference(Border.BackgroundProperty, "Hover");
                table.Children.Add(new Spoken(RunWords.Sentence(s, c, v), line));
            }
        }
    }
}
