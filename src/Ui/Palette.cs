// Ctrl+K: type a word, go to the page or the control it means. It only goes there. Choosing something here never changes a setting.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace PerfLimiter.Ui
{
    internal sealed class Palette : Window
    {
        /// Something that can be found. Targets: the names of the real controls on the page, the first one there is taken; none: the page itself.
        /// Why: the reason it can't be used now, or null. Lead: what to do there first. App: the program file of a running app.
        internal sealed class Entry
        {
            internal string Page, Title, Words = "", Lead, App; internal string[] Targets = new string[0]; internal Func<Engine, string> Why = _ => null;
            internal string Where => MainWindow.Pages.First(p => p.Id == Page).Name;
        }
        static Entry To(string page, string title, string words, string target, Func<Engine, string> why = null, string lead = null, string other = null) =>
            new() { Page = page, Title = title, Words = words, Targets = other == null ? new[] { target } : new[] { target, other }, Why = why ?? (_ => null), Lead = lead };
        const string First = "Choose an app in the list first. Its limit and its memory alert then stand on the right.";
        static string Virtual(Engine e) => e.Hardware?.Virtual == true ? "This Windows runs in a virtual machine, so it has no fans of its own." : null;

        /// Every page and every control worth finding, under the names they have in the app.
        internal static readonly Entry[] Known = MainWindow.Pages.Select(p => new Entry { Page = p.Id, Title = p.Name, Words = "page " + p.Id switch
        {
            "overview" => "start home cpu gpu graphics memory temperature graph now", "replay" => "history past hour timeline time events compare spike cpu gpu graphics memory temperature", "apps" => "programs processes limit memory", "performance" => "profiles power plan speed gpu", "goals" => "goal local ai build gaming export deadline until", "ai" => "model llm compare runs tokens",
            "cooling" => "fans sensors devices controller pump rpm temperature", "battery" => "charge laptop cycles health", "pc" => "hardware report compatibility support", _ => "options preferences"
        } }).Concat(new[]
        {
            To("overview", "Release everything", "stop undo reset restore remove off all limits normal", "Release everything", e => e.Glance(() => e.Changed) == false ? "Nothing is changed, so there is nothing to release." : null),
            To("replay", "What changed?", "compare interval difference before after spike why", "Compare the minute up to this moment with the minute before"),
            To("replay", "Time cursor", "rewind scrub history look back moment pin", "Time cursor over the past hour*", other: "Readings over time, the newest first*"),
            To("replay", "Previous event", "step back earlier change limit profile", "Previous event"), To("replay", "Next event", "step later change limit profile", "Next event"),
            To("replay", "Pin A", "mark moment compare two", "Pin this moment as A"), To("replay", "Pin B", "mark moment compare two", "Pin this moment as B"),
            To("replay", "Back to live", "now end stop leave replay", "Back to live", lead: "The page is live already. Move the time cursor to look back.", other: "Time cursor over the past hour*"),
            To("replay", "Readings as a table", "list history values text", "Table"),
            To("apps", "Find an app", "search apps program process", "Find an app"),
            To("apps", "CPU limit for an app", "budget throttle slow program percent timer 15 minutes set remove", "CPU limit in percent", lead: First, other: "Find an app"),
            To("apps", "Memory alert for an app", "ram warning message notifications gigabytes snooze", "Memory alert in gigabytes", lead: First, other: "Find an app"),
            To("goals", "Change a goal", "edit name preview start begin duplicate delete save", "Name of this goal"),
            To("goals", "When a goal ends", "end time until minutes hours clock", "When the goal ends"),
        }).Concat(Profile.All.Select(p => To("performance", p.Name + " profile", "mode " + p.Summary, p.Name + ". *"))).Concat(new[]
        {
            To("performance", "Maximum processor state", "cpu limit whole processor percent power plan", "Maximum processor state in percent"),
            To("performance", "Processor boost (turbo) off", "cooler quiet frequency disable turn", "Processor boost off"),
            To("performance", "Check the effect", "measure test benchmark before after", "Check the effect", _ => PowerPlan.Changed ? null : "Choose a profile or a maximum processor state first. While nothing is changed there is nothing to compare."),
            To("performance", "Keep the PC awake", "sleep standby hours timer", "How long to keep the PC awake", e => e.Profile.Awake ? null : "Only the profile Local AI keeps the PC awake. Choose it first, then the time can be set."),
            To("performance", "GPU power limit", "graphics card nvidia watts heat", "GPU power limit in watts", e => e.Gpus.All.Count == 0 ? "Windows reports no graphics hardware on this PC." : e.Gpus.All.Any(g => g.Nv is { Usual: > 0 }) ? null : "The driver offers no power limit that PerfLimiter can use. The Performance page says more about it.", other: "Allow this experimental control"),
            To("ai", "Will a local AI model fit?", "llm video memory vram gguf layers context estimate", "Size of the model file in GB"),
            To("ai", "Compare runs", "results benchmark tokens per second speed gpu target json open file", "Open my results…"), To("ai", "How to measure runs", "guide benchmark results file", "How to measure"),
            To("cooling", "Scan my PC", "look again refresh devices detect", "Scan my PC"),
            To("cooling", "Find a device", "search sensor fan pump hub", "Find a device by name, connection or value", e => e.Hardware != null && e.Scan().Devices.Count <= MainWindow.InSight ? "Only a few devices were found here, and all of them are in sight on the page." : null),
            To("cooling", "Restore automatic cooling", "fan speed back reset", "Restore automatic cooling", e => e.Glance(() => e.CoolingPending) == false ? "PerfLimiter has not changed a fan, so there is nothing to put back." : null),
            To("cooling", "Compare with the BIOS", "fan header cha_fan uefi rpm note", "Name of the fan in the BIOS, for example CHA_FAN1", Virtual),
            To("cooling", "Copy checklist", "bios list print clipboard fan headers", "Copy checklist", Virtual),
            To("cooling", "A fan on a power cable only", "molex sata splitter undetected", "Name of a fan that has only a power cable, for example Front fan", e => Virtual(e) ?? (e.Hardware?.Laptop == true ? "This is for desktop PCs. In a laptop the fans are connected to its own controller." : null)),
            To("battery", $"Remind me at {ChargeReminder.Level}%", "charge limit notifications message unplug", $"Remind me at {ChargeReminder.Level}%", e => e.Now.Battery == null ? "This PC has no battery." : null),
            To("pc", "Copy report", "clipboard share support", "Copy report"), To("pc", "Save report", "export file text", "Save report"), To("pc", "Show report", "read compatibility", "Show report", other: "Hide report"),
            To("settings", "Appearance", "theme dark light color mode", "Appearance"),
            To("settings", "Graphics level", "quality ultra balanced automatic shadows blur transparency animation motion slow", "Graphics level"), To("settings", "Draw without the graphics card", "software rendering black flicker stripes gpu acceleration driver", "Draw without the graphics card"),
            To("settings", "Start with Windows", "autostart startup boot sign in login launch tray", "Start with Windows"),
            To("settings", "Use the last profile again at the start", "remember keep restore", "Use the last profile again at the start"), To("settings", "Quit when the window is closed", "exit tray background", "Quit when the window is closed"),
            To("settings", "Look for updates once a day", "new version automatic github", "Look for updates once a day"), To("settings", "Check for a new version now", "update download", "Check now"), To("settings", "Update channel", "stable preview versions", "Update channel"),
            To("settings", "Release notes", "changes what is new version", "Open the release notes of this version on GitHub"), To("settings", "Report a problem", "bug issue feedback help support", "Report a problem"), To("settings", "Source code", "github license open", "Source code"),
        }).ToArray();
        /// The running apps, as on the page Apps.
        internal static List<Entry> Running(Engine e) => e.Table.Apps.Where(a => a.Blocked == null || !a.Blocked.StartsWith("Windows protects", StringComparison.Ordinal)).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => new Entry { Page = "apps", Title = a.Name, Words = "app program limit memory " + System.IO.Path.GetFileName(a.Path), App = a.Path, Why = _ => a.Blocked }).ToList();

        // ---- ranking
        /// Every typed word has to be found somewhere. The title counts more than other words, the start of a word more than its middle, and an equal title the most.
        /// Small words such as "at" and "the" don't count next to others. Nothing typed: the pages and controls in their usual order. Apps come only when something is typed.
        internal static List<Entry> Rank(IEnumerable<Entry> all, string typed)
        {
            string text = (typed ?? "").Trim(); var words = text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (words.Length == 0) return all.Where(x => x.App == null).ToList();
            if (words.Any(w => !small.Contains(w))) words = words.Where(w => !small.Contains(w)).ToArray();
            return all.Select((x, i) => (Entry: x, Place: i, Points: Points(x, words, text))).Where(x => x.Points > 0).OrderByDescending(x => x.Points).ThenBy(x => x.Place).Select(x => x.Entry).Take(30).ToList();
        }
        static readonly HashSet<string> small = new(StringComparer.OrdinalIgnoreCase) { "a", "an", "the", "at", "to", "my", "of", "for", "in", "on", "is", "how", "do", "i" };
        static int Points(Entry x, string[] words, string text)
        {
            int sum = 0;
            foreach (string w in words)
            {
                int best = Begins(x.Title, w) ? 12 : Has(x.Title, w) && w.Length > 1 ? 6 : Begins(x.Words, w) ? 5 : Begins(x.Where, w) ? 3 : Has(x.Words, w) && w.Length > 2 ? 2 : 0;
                if (best == 0) return 0; sum += best;
            }
            return sum + (string.Equals(x.Title, text, StringComparison.OrdinalIgnoreCase) ? 100 : x.Title.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 20 : 0);
        }
        static bool Has(string text, string w) => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
        static bool Begins(string text, string w)
        {
            for (int i = 0; i < text.Length && (i = text.IndexOf(w, i, StringComparison.OrdinalIgnoreCase)) >= 0; i++) if (i == 0 || !char.IsLetterOrDigit(text[i - 1])) return true;
            return false;
        }

        // ---- going there
        /// Opens the page and puts the keyboard focus on the control, but does not use it. If the control can't be used, the message says why. Found: the focus is there.
        internal static (bool Found, string Said) Reach(MainWindow w, Engine e, Entry x)
        {
            if (w.Current != x.Page) w.Go(x.Page);      // the page that is open stays as it is, with everything typed on it
            w.UpdateLayout();
            // Without a control to stand on, the focus goes to the page's name in the menu and the message is read out.
            (bool, string) Tell(bool found, string text) { if (!found) Find(w, x.Where)?.Focus(); if (text != null) w.Note(text, false); return (found, text); }
            if (x.App != null)
            {
                var list = Find(w, "Running apps") as ListBox; AppRow Of() => list?.Items.OfType<AppRow>().FirstOrDefault(r => string.Equals(r.Path, x.App, StringComparison.OrdinalIgnoreCase));
                if (Of() == null && Find(w, "Find an app") is TextBox find) find.Text = "";      // an old search may hide it
                if (Of() is not { } row) return Tell(false, x.Title + " is no longer running.");
                list.SelectedItem = row; list.ScrollIntoView(row); list.UpdateLayout(); (list.ItemContainerGenerator.ContainerFromItem(row) as ListBoxItem)?.Focus(); return Tell(true, null);
            }
            if (x.Targets.Length == 0) { Find(w, x.Where)?.Focus(); return (true, null); }
            foreach (string name in x.Targets)
            {
                if (Find(w, name) is not { } there) continue; there.BringIntoView(); Mark(w, there);
                if (Usable(there) is { } c) { c.Focus(); return Tell(true, name == x.Targets[0] && x.Targets.Length > 1 ? null : x.Lead); }
                return Tell(false, x.Why(e) ?? "This control can’t be used right now.");
            }
            return Tell(false, x.Why(e) ?? (x.Page == "cooling" && e.Hardware == null ? "Your PC is still being looked at. The control appears when that is done." : "This control is not on the page right now."));
        }
        /// The first visible part with this name. A star at the end: the name begins like this.
        internal static FrameworkElement Find(DependencyObject o, string name)
        {
            bool Is(string s) => !string.IsNullOrEmpty(s) && (name.EndsWith("*", StringComparison.Ordinal) ? s.StartsWith(name.Substring(0, name.Length - 1), StringComparison.Ordinal) : s == name);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var c = VisualTreeHelper.GetChild(o, i); if (c is UIElement { Visibility: not Visibility.Visible }) continue;
                if (c is FrameworkElement f && (Is(AutomationProperties.GetName(f)) || f is ContentControl { Content: string s } && Is(s))) return f;
                if (Find(c, name) is { } deeper) return deeper;
            }
            return null;
        }
        /// The part itself, or in a row of choices the one that is chosen.
        static UIElement Usable(FrameworkElement x)
        {
            if (x.Focusable) return x.IsEnabled ? x : null; var all = new List<Control>();
            void Look(DependencyObject o) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is Control { Focusable: true, IsEnabled: true } k) all.Add(k); Look(c); } }
            Look(x); return all.FirstOrDefault(c => c is RadioButton { IsChecked: true }) ?? all.FirstOrDefault();
        }
        // A ring around the control until the next key or click, also where Windows shows no keyboard focus.
        static void Mark(Window w, FrameworkElement x)
        {
            if (AdornerLayer.GetAdornerLayer(x) is not { } layer) return; var ring = new Ring(x); layer.Add(ring);
            void Key(object s, KeyEventArgs a) => Gone(); void Click(object s, MouseButtonEventArgs a) => Gone();
            void Gone() { layer.Remove(ring); w.PreviewKeyDown -= Key; w.PreviewMouseDown -= Click; }
            w.PreviewKeyDown += Key; w.PreviewMouseDown += Click;
        }
        sealed class Ring : Adorner
        {
            readonly Pen pen;
            internal Ring(FrameworkElement x) : base(x) { IsHitTestVisible = false; pen = new Pen((Brush)x.FindResource("AccentText"), 2); }
            protected override void OnRender(DrawingContext d) { var r = new Rect(AdornedElement.RenderSize); r.Inflate(4, 4); d.DrawRoundedRectangle(null, pen, r, 7, 7); }
        }

        // ---- the window
        static Palette open; readonly MainWindow main; readonly Engine engine; readonly IInputElement before; readonly List<Entry> all; readonly Dictionary<Entry, string> reasons; string spoken; bool closing, filling;
        readonly TextBox box = U.Styled(new TextBox { MaxLength = 60, FontSize = 16 }, "Field"); readonly ListBox list = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false }; readonly TextBlock said = U.T("", 12.5, "Text2");
        Palette(MainWindow w, Engine e)
        {
            main = w; engine = e; before = Keyboard.FocusedElement; Owner = w; all = Known.Concat(Running(e)).ToList(); reasons = all.ToDictionary(x => x, x => x.Why(e));      // asked once, not at every key
            Title = "Search PerfLimiter"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Width = 580; Height = 440; UseLayoutRounding = true; FontFamily = w.FontFamily; SetResourceReference(ForegroundProperty, "Text");
            U.Named(box, "Search pages, controls, settings and running apps"); U.Named(list, "Results"); ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled); AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
            var hint = U.T("Search pages, controls, settings and running apps", 14, "Text2"); hint.Margin = new Thickness(11, 0, 0, 1); hint.IsHitTestVisible = false; var top = new Grid { Children = { box, hint } };
            var keys = U.T("Enter goes there and changes nothing. Esc closes.", 12.5, "Text2"); var foot = U.Cols("*,Auto", 12, said, keys); foot.Margin = new Thickness(6, 8, 6, 0); list.Margin = new Thickness(0, 10, 0, 0);
            var body = new DockPanel { Margin = new Thickness(14) }; DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); body.Children.Add(top); body.Children.Add(foot); body.Children.Add(list); Content = body;
            box.TextChanged += (_, _) => { hint.Visibility = box.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; Fill(); }; list.SelectionChanged += (_, _) => { if (!filling) Say(); };
            PreviewKeyDown += (_, k) => { k.Handled = true; switch (k.Key) { case Key.Escape: Leave(true); break; case Key.Down: Pick(1); break; case Key.Up: Pick(-1); break; case Key.PageDown: Pick(6); break; case Key.PageUp: Pick(-6); break; case Key.Enter: Go(); break; case Key.Tab: break; case Key.K when Keyboard.Modifiers == ModifierKeys.Control: if (!k.IsRepeat) Leave(true); break; default: k.Handled = false; break; } };
            SourceInitialized += (_, _) => Theme.Dress(this, true); Loaded += (_, _) => box.Focus(); Deactivated += (_, _) => Leave(false); Closing += (_, _) => closing = true; Closed += (_, _) => open = null; Fill();
        }
        internal static Palette Ask(MainWindow w, Engine e) { if (open == null) { open = new Palette(w, e); open.Show(); } else open.Activate(); return open; }
        /// The search button above the menu, and Ctrl+K everywhere in the window.
        internal static void Attach(MainWindow w, Engine e, StackPanel menu)
        {
            var word = U.T("Search", 14, "Text2"); var keys = U.T("Ctrl+K", 12, "Text2"); var b = U.Btn("", () => Ask(w, e)); b.Content = U.Cols("27,*,Auto", 0, U.Icon("\uE721", 15, "Text2"), word, keys); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(13, 6, 11, 7); b.MinHeight = 36; b.Margin = new Thickness(0, 0, 0, 8); b.ToolTip = "Search (Ctrl+K)"; U.Named(b, "Search pages, controls and settings");
            b.SizeChanged += (_, s) => word.Visibility = keys.Visibility = s.NewSize.Width < 130 ? Visibility.Collapsed : Visibility.Visible; menu.Children.Insert(0, b);
            w.PreviewKeyDown += (_, k) => { if (k.Key != Key.K || Keyboard.Modifiers != ModifierKeys.Control) return; k.Handled = true; if (!k.IsRepeat) Ask(w, e); };
        }

        void Fill()
        {
            filling = true; list.Items.Clear();
            foreach (var x in Rank(all, box.Text))
            {
                var name = U.T(x.Title); var where = U.T(x.App != null ? "Running app" : x.Targets.Length == 0 ? "Page" : x.Where, 12.5, "Text2"); var row = U.Cols("*,Auto", 12, name, where); string why = reasons[x];
                var item = U.Styled(new ListBoxItem { Tag = x, Focusable = false, Content = why == null ? row : U.V(1, row, U.T("Not available now. " + why, 12.5, "Text2")) }, "AppItem"); U.Named(item, x.Title + ", " + where.Text + (why == null ? "" : ". Not available now. " + why));
                item.PreviewMouseLeftButtonUp += (_, _) => { list.SelectedItem = item; Go(); }; list.Items.Add(item);
            }
            if (list.Items.Count > 0) { list.SelectedIndex = 0; list.ScrollIntoView(list.SelectedItem); } filling = false; Say();
        }
        void Pick(int by) { if (list.Items.Count == 0) return; int i = list.SelectedIndex + by; list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, i)); list.ScrollIntoView(list.SelectedItem); }
        // The typing stays in the field, so the chosen result is said here for screen readers.
        void Say()
        {
            if (list.Items.Count > 0 && list.SelectedItem is not ListBoxItem) return; string place = list.Items.Count == 0 ? "Nothing found. Try another word." : $"{list.SelectedIndex + 1} of {list.Items.Count}";
            string now = list.SelectedItem is ListBoxItem i ? place + ": " + AutomationProperties.GetName(i) : place; if (now == spoken) return; spoken = now; said.Text = place; U.Named(said, now); U.Speak(said);
        }
        void Go()
        {
            if (closing || list.SelectedItem is not ListBoxItem { Tag: Entry x }) return; Leave(false); main.Activate();
            // An Enter key that is still held down must not press the control the focus has just reached.
            void Held(object s, KeyEventArgs k) { if (k.Key == Key.Enter && k.IsRepeat) k.Handled = true; else main.PreviewKeyDown -= Held; }
            main.PreviewKeyDown += Held; Reach(main, engine, x);
        }
        void Leave(bool back)
        {
            if (closing) return; closing = true; Close(); if (!back) return;
            main.Activate(); if (before is UIElement { IsVisible: true }) Keyboard.Focus(before);
        }
    }
}
