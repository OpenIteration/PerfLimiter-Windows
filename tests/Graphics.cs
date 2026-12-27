// The graphics levels: the choice for described PCs, stepping down, and in the real window each level, software drawing, no movement, and effects that fail.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using PerfLimiter.Ui;
using Level = PerfLimiter.Ui.Visuals.Level;

namespace PerfLimiter.Tests
{
    /// Without a window. The PCs are described, none of them is this one.
    internal static class GraphicsChecks
    {
        internal static Visuals.Facts Strong() => new() { Tier = 2, Processors = 16, Memory = 32 };
        internal static void Run()
        {
            (Level Level, string Why) Of(Action<Visuals.Facts> make, string wanted = "auto", Level ceiling = Level.Ultra) { var f = Strong(); make(f); return Visuals.Choose(wanted, f, ceiling); }
            Checks.Is(Of(_ => { }).Level == Level.Ultra && Of(f => f.Memory = 0).Level == Level.Ultra, "graphics: a strong PC gets Ultra, also when it doesn't say how much memory it has");
            var light = new (string What, Action<Visuals.Facts> Make)[] { ("no graphics card", f => f.Tier = 0), ("a remote session", f => f.Remote = true), ("battery saver", f => f.Saver = true), ("a contrast theme", f => f.Contrast = true), ("software drawing", f => f.Software = true) };
            foreach (var (what, make) in light) Checks.Is(Of(make).Level == Level.Light, "graphics: Light with " + what, Of(make).Why);
            var middle = new (string What, Action<Visuals.Facts> Make)[] { ("a card with fewer abilities", f => f.Tier = 1), ("four logical processors", f => f.Processors = 4), ("4 GB of memory", f => f.Memory = 4), ("animations switched off", f => f.Animations = false) };
            foreach (var (what, make) in middle) Checks.Is(Of(make).Level == Level.Balanced, "graphics: Balanced with " + what, Of(make).Why);
            Checks.Is(light.Concat(middle).Select(x => Of(x.Make).Why).Distinct().Count() == light.Length + middle.Length, "graphics: each of these has a reason of its own");
            Checks.Is(Of(f => f.Tier = 0, "ultra").Level == Level.Ultra && Of(f => f.Tier = 0, "ultra").Why == "You chose Ultra." && Of(_ => { }, "light").Level == Level.Light && Of(_ => { }, "balanced", Level.Light).Level == Level.Balanced, "graphics: a chosen level stays, whatever the PC is");
            Checks.Is(Of(_ => { }, "banana").Level == Level.Ultra && Visuals.Known("") == "auto" && Visuals.Known(null) == "auto" && Visuals.Known("light") == "light", "graphics: an unknown value in the settings means automatic");
            var down = Of(_ => { }, "auto", Level.Balanced); var low = Of(f => f.Tier = 0, "auto", Level.Balanced);
            Checks.Is(down.Level == Level.Balanced && down.Why.Contains("took too long") && low.Level == Level.Light && !low.Why.Contains("took too long"), "graphics: after stepping down automatic stays under that level, and names the real reason", down.Why);

            int Until(params double[] each) { var p = new Pace(); for (int i = 0; i < 600; i++) if (p.Add(each[i % each.Length])) return i + 1; return -1; }
            Checks.Is(Until(60) == 2 * Pace.Batch && Until(16.7) == -1 && Until(33.4) == -1 && Until(41.7) == -1, "graphics: slow pictures twice in a row step down, 60, 30 and 24 a second don't", Until(60));
            Checks.Is(Until(16, 16, 16, 300) == -1 && Until(0, -5, 2000, double.NaN) == -1, "graphics: single slow pictures and pauses don't count");
            var once = new Pace(); bool early = false; for (int round = 0; round < 20; round++) for (int i = 0; i < Pace.Batch; i++) early |= once.Add(round % 2 == 0 ? 70 : 16); Checks.Is(!early && once.Good == 1, "graphics: slow, fast, slow, fast is not twice in a row", once.Good);

            // Whole movements of a graph, 400 ms each, on PCs that need this long for every picture. The time is described too.
            bool Down(double each) { var m = new Movement(); var p = new Pace(); bool stepped = false; for (int i = 1; i <= 60 && !stepped; i++) { double now = i * 5000; m.Begin(now, 400, true); do now += each; while (m.Picture(now, TimeSpan.FromTicks((long)(now * 10000)), ms => stepped |= p.Add(ms))); } return stepped; }
            var slow = new double[] { 60, 150, 199, 250, 500, 900 }; var missed = slow.Where(x => !Down(x)).ToList(); Checks.Is(missed.Count == 0, "graphics: slow pictures step down however few of them fit into a movement", missed.Count == 0 ? null : string.Join(", ", missed) + " ms are not noticed");
            Checks.Is(!Down(8.3) && !Down(16.7) && !Down(33.4), "graphics: and movements with enough pictures don't");
            var stuck = new Movement(); stuck.Begin(0, 400, true); double end = 0; int judged = 0; while (end < 60000 && stuck.Picture(end, TimeSpan.Zero, _ => judged++)) end += 100; Checks.Is(end < 5000 && judged == 0, "graphics: without new pictures the timing ends by itself", end + " ms");
        }
    }

    internal static partial class Interface
    {
        /// The names of everything that can be used on a page, without the numbers in them. Running apps come and go, so the list of them is left out.
        static string Usable(MainWindow w, string page)
        {
            w.Go(page); w.UpdateLayout();
            return string.Join("|", Find<Control>(w).Where(c => c.IsVisible && c.Focusable && c is ButtonBase or Slider or TextBox && c is not RepeatButton && c is not Thumb).Select(c => c.GetType().Name + " " + Regex.Replace(AutomationProperties.GetName(c) is { Length: > 0 } n ? n : c is ContentControl { Content: string t } ? t : "", @"\d+", "0")));
        }
        static HwndTarget TargetOf(Window w) => ((HwndSource)PresentationSource.FromVisual(w)).CompositionTarget;
        static void GraphicsLevels(Shell s, System.Windows.Threading.Dispatcher d, MainWindow w)
        {
            var look = Visuals.Look; var breaks = Visuals.Breaks; var backdrop = Theme.Backdrop; var pc = GraphicsChecks.Strong(); var pages = new[] { "overview", "replay", "goals", "performance", "ai", "battery", "pc", "settings" };
            bool Lifted() => s.App.Resources["Lift"] is DropShadowEffect; string Said() => Visuals.Words(); void Settle() => d.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            try
            {
                // Every level by force: the look differs, what can be done does not.
                d.Invoke(() => { w.WindowState = WindowState.Normal; w.Activate(); s.SetTheme("dark"); Visuals.Timed = false; Visuals.Look = () => pc; Visuals.Set("auto"); Visuals.Fresh(); }); Checks.Is(d.Invoke(() => Visuals.Wanted == "auto" && Visuals.Now == Level.Ultra && Lifted() && Visuals.Moves), "graphics: automatic takes Ultra on a described strong PC", d.Invoke(() => Said()));
                var can = new Dictionary<string, string>();
                foreach (var (id, name) in Visuals.All.Skip(1))
                {
                    d.Invoke(() => { w.Go("settings"); w.UpdateLayout(); Find<RadioButton>(w).First(r => r.Content as string == name && Within(r, "Graphics level")).IsChecked = true; }); Settle();
                    Checks.Is(d.Invoke(() => s.Engine.Settings["graphics"] == id && Visuals.Now.ToString() == name && Lifted() == (id != "light") && Visuals.Moves == (id != "light") && Read(w).Any(t => t.StartsWith("You chose " + name + ".", StringComparison.Ordinal))), "graphics: " + name + " is chosen in the settings, is on and is said there", d.Invoke(() => Said()));
                    Shoot(w, d, "graphics-" + id + "-settings"); d.Invoke(() => { Names(w, name + " settings"); Inside(w, name + " settings"); w.Go("overview"); }); Thread.Sleep(1300); Shoot(w, d, "graphics-" + id + "-overview");
                    d.Invoke(() => s.SetTheme("light")); d.Invoke(() => w.Go("settings")); Thread.Sleep(700); Shoot(w, d, "graphics-" + id + "-settings-bright"); d.Invoke(() => s.SetTheme("dark"));
                    foreach (string p in pages)
                    {
                        if (!can.ContainsKey(p)) { d.Invoke(() => w.Go(p)); Thread.Sleep(700); can[p] = d.Invoke(() => Usable(w, p)); continue; }
                        string now = null; bool same = Checks.Until(() => (now = d.Invoke(() => Usable(w, p))) == can[p]); Checks.Is(same, "graphics: " + name + " has the same controls on " + p, same ? null : now + " instead of " + can[p]);
                    }
                    if (PowerPlan.Read(PowerPlan.Active(), PowerPlan.Boost, true) != null)
                    {
                        d.Invoke(() => { w.Go("performance"); w.UpdateLayout(); Find<RadioButton>(w).First(r => r.GroupName == "profile" && AutomationProperties.GetName(r).StartsWith("Quiet", StringComparison.Ordinal)).IsChecked = true; }); bool on = Checks.Until(() => PowerPlan.Changed && s.Engine.Profile.Id == "quiet"); d.Invoke(() => w.Go("overview"));
                        bool ready = Checks.Until(() => d.Invoke(() => { w.UpdateLayout(); return Find<Button>(w).Any(b => b.Content as string == "Release everything" && b.IsEnabled); })); if (ready) d.Invoke(() => Click(w, "Release everything"));
                        Checks.Is(on && ready && Checks.Until(() => !s.Engine.Changed && !PowerPlan.Changed), "graphics: at " + name + " a profile is set and released"); if (PowerPlan.Changed) s.Engine.ReleaseAll();
                    }
                    else Checks.Info("SKIPPED: setting a profile at " + name + ", this machine has no processor boost setting");
                }

                // The processor draws, in the window that is open, and then the graphics card again.
                d.Invoke(() => { Visuals.Set("auto"); w.Go("settings"); w.UpdateLayout(); Visuals.SetSoftware(true); }); Settle();
                Checks.Is(d.Invoke(() => RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly && TargetOf(w).RenderMode == RenderMode.SoftwareOnly && Visuals.Now == Level.Light && s.Engine.Settings.Is("graphics.software")), "graphics: without the graphics card the processor draws, at Light", d.Invoke(() => Said())); Shoot(w, d, "graphics-software");
                d.Invoke(() => Visuals.Set("ultra")); Settle(); Shoot(w, d, "graphics-software-ultra"); d.Invoke(() => { Visuals.SetSoftware(false); Visuals.Set("auto"); });
                Checks.Is(d.Invoke(() => RenderOptions.ProcessRenderMode == RenderMode.Default && TargetOf(w).RenderMode == RenderMode.Default && Visuals.Now == Level.Ultra), "graphics: and the graphics card draws again");
                // The same from the icon's menu, the way that is left when the window itself can't be read. The open settings follow.
                bool Shown() => Find<CheckBox>(w).First(c => AutomationProperties.GetName(c) == "Draw without the graphics card").IsChecked == true;
                d.Invoke(() => { w.Go("settings"); w.UpdateLayout(); s.NoCard.PerformClick(); }); Settle(); bool menuOn = d.Invoke(() => s.Engine.Settings.Is("graphics.software") && TargetOf(w).RenderMode == RenderMode.SoftwareOnly && Shown());
                d.Invoke(() => s.NoCard.PerformClick()); Settle(); bool menuOff = d.Invoke(() => !s.Engine.Settings.Is("graphics.software") && TargetOf(w).RenderMode == RenderMode.Default && !Shown()); Checks.Is(menuOn && menuOff, "graphics: the icon's menu switches the graphics card off and on for drawing", $"{menuOn} {menuOff}");
                Checks.Is(d.Invoke(() => Find<RadioButton>(w).Where(r => Within(r, "Graphics level")).Select(r => AutomationProperties.GetName(r)).SequenceEqual(Visuals.All.Select(x => "Graphics level: " + x.Name))), "graphics: a screen reader hears what each level is a choice of");

                // Animations off in Windows, and battery saver, both described. The next page notices.
                d.Invoke(() => { pc.Animations = false; w.Go("overview"); Visuals.Set("ultra"); w.Go("pc"); });
                Checks.Is(d.Invoke(() => !Visuals.Moves && Lifted() && !(((UIElement)w.Body).RenderTransform is TranslateTransform) && ((UIElement)w.Body).Opacity == 1 && Said().Contains("Nothing moves, as set in Windows.")), "graphics: with animations off in Windows nothing moves, also at Ultra", d.Invoke(() => Said()));
                d.Invoke(() => { pc.Animations = true; Visuals.Set("auto"); pc.Saver = true; w.Go("overview"); }); Checks.Is(d.Invoke(() => Visuals.Now == Level.Light && Said().Contains("battery saver")), "graphics: battery saver is noticed when a page is opened"); d.Invoke(() => { pc.Saver = false; w.Go("settings"); }); Checks.Is(d.Invoke(() => Visuals.Now == Level.Ultra), "graphics: and that it is over");
                // Also without a new page: at the next reading, and when the small panel opens.
                bool reading = d.Invoke(() => { pc.Saver = true; s.Refresh(); return Visuals.Now == Level.Light; }), over = d.Invoke(() => { pc.Saver = false; s.Refresh(); return Visuals.Now == Level.Ultra; });
                bool opened = d.Invoke(() => { pc.Saver = true; var p = s.ShowPanel(new System.Drawing.Point(300, 300)); bool now = Visuals.Now == Level.Light; p.Close(); pc.Saver = false; s.Refresh(); w.Activate(); return now && Visuals.Now == Level.Ultra; }); Settle();
                Checks.Is(reading && over && opened, "graphics: battery saver is noticed at the next reading and by the small panel", $"{reading} {over} {opened}");

                // Slow pictures, made up: one level at a time, never up again in this run, and never for a level somebody chose.
                void Slow() { d.Invoke(() => { for (int i = 0; i < 2 * Pace.Batch; i++) Visuals.Count(70); }); Settle(); }
                d.Invoke(() => { w.Go("settings"); w.UpdateLayout(); Visuals.Set("ultra"); }); Slow(); bool stays = d.Invoke(() => Visuals.Now == Level.Ultra); d.Invoke(() => Visuals.Set("auto")); Slow(); bool one = d.Invoke(() => Visuals.Now == Level.Balanced && Read(w).Any(t => t.Contains("drawing took too long"))); Slow(); bool two = d.Invoke(() => Visuals.Now == Level.Light);
                Slow(); d.Invoke(() => { Visuals.Set("ultra"); Visuals.Set("auto"); }); Checks.Is(stays && one && two && d.Invoke(() => Visuals.Now == Level.Light), "graphics: slow pictures take automatic down one level at a time, the page says so, and it stays there", $"{stays} {one} {two}");

                // Effects that Windows refuses. The app goes on without them.
                foreach (string part in new[] { Visuals.Shadows, Visuals.Material, Visuals.Motion })
                {
                    d.Invoke(() => { Visuals.Breaks = x => x == part; Visuals.Set("ultra"); Visuals.Fresh(); w.Go("overview"); w.Go("settings"); w.UpdateLayout(); }); Settle();
                    if (part == Visuals.Material && !Theme.Clear) { Checks.Info("SKIPPED: a see-through background that fails or is refused, this Windows has none"); continue; }
                    Checks.Is(d.Invoke(() => Visuals.Now == Level.Ultra && Read(w).Any(t => t.Contains("Not possible here, so left out: " + part + ".")) && Lifted() == (part != Visuals.Shadows) && Visuals.Moves == (part != Visuals.Motion) && ((UIElement)w.Body).IsVisible && !Data.Exists("last-error.txt")), "graphics: the app goes on when this fails: " + part, d.Invoke(() => Said()));
                }
                Shoot(w, d, "graphics-failed-effect"); d.Invoke(() => { Visuals.Breaks = x => x == Visuals.OnProcessor; Visuals.Fresh(); Visuals.SetSoftware(true); }); Checks.Is(d.Invoke(() => !Visuals.Software && RenderOptions.ProcessRenderMode == RenderMode.Default && Said().Contains(Visuals.OnProcessor)), "graphics: also when drawing on the processor fails"); d.Invoke(() => Visuals.SetSoftware(false));
                // The usual way Windows refuses: an error number and no exception.
                if (Theme.Clear)
                {
                    d.Invoke(() => { Visuals.Breaks = _ => false; Theme.Backdrop = (_, _) => unchecked((int)0x80070057); Visuals.Set("ultra"); Visuals.Fresh(); w.Go("settings"); w.UpdateLayout(); }); Settle();
                    Checks.Is(d.Invoke(() => Read(w).Any(t => t.Contains("Not possible here, so left out: " + Visuals.Material + ".")) && TargetOf(w).BackgroundColor == ((SolidColorBrush)w.FindResource("Base")).Color), "graphics: a background that Windows refuses is said to be left out, and the window is plain", d.Invoke(() => Said()));
                }
            }
            // Ultra stays on for the page changes that follow: the level with the most to leave behind.
            finally { d.Invoke(() => { Visuals.Timed = true; Visuals.Look = look; Visuals.Breaks = breaks; Theme.Backdrop = backdrop; s.Engine.Settings.Set("graphics.software", false); Visuals.Fresh(); Visuals.Set("ultra"); w.Go("overview"); }); }
        }
        static bool Within(DependencyObject x, string name) { for (; x != null; x = VisualTreeHelper.GetParent(x)) if (AutomationProperties.GetName(x) == name) return true; return false; }
    }
}
