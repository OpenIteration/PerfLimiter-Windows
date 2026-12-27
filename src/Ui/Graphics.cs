// How much is drawn: three levels, the choice made for this PC, and stepping down when drawing takes too long.
// Only the look depends on it. Every control, reading and way back is the same at each level.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PerfLimiter.Ui
{
    /// Judges how long pictures take while something moves. One slow moment, such as an app that starts, is not enough.
    internal sealed class Pace
    {
        internal const int Batch = 12; internal const double Slow = 45;      // milliseconds: longer than one picture on a screen with 24 a second, which no PC can shorten
        readonly List<double> times = new(); bool before;
        /// Groups in a row that were fast enough.
        internal int Good { get; private set; }
        /// True: the pictures were too slow twice in a row, half of them or more each time.
        internal bool Add(double ms)
        {
            if (!(ms > 0 && ms < 1000)) return false;      // a pause, not a picture
            times.Add(ms); if (times.Count < Batch) return false;
            times.Sort(); bool slow = times[Batch / 2] > Slow; times.Clear(); bool twice = slow && before; before = slow && !twice; Good = slow ? 0 : Good + 1; return twice;
        }
    }

    /// Which pictures of a movement are judged. Pictures so slow that hardly one fits into the movement count too: they need it most.
    internal sealed class Movement
    {
        const int First = 2; const double Longest = 3000;      // the first pictures contain building the page. Longest: milliseconds after the movement, then it ends without a judgement
        double until; TimeSpan last; int seen;
        /// now and length in milliseconds. anew: nothing was moving before.
        internal void Begin(double now, double length, bool anew) { until = Math.Max(until, now + length); if (anew) seen = 0; }
        /// A picture that WPF announces for the time at. False: nothing more to look at.
        internal bool Picture(double now, TimeSpan at, Action<double> judge)
        {
            if (at != last) { double ms = (at - last).TotalMilliseconds; last = at; if (++seen > First) judge(ms); }      // WPF may announce the same picture twice
            return now <= until || seen <= First && now <= until + Longest;
        }
    }

    internal static class Visuals
    {
        internal enum Level { Light, Balanced, Ultra }
        /// What the choice depends on. Memory in GB, 0 if the PC doesn't say.
        internal sealed class Facts { internal int Tier, Processors; internal double Memory; internal bool Remote, Saver, Animations = true, Contrast, Software; }

        [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);
        static readonly double Installed = GetPhysicallyInstalledSystemMemory(out long kb) ? kb / 1048576.0 : 0;
        /// A check can describe another PC here.
        internal static Func<Facts> Look = Read;
        internal static Facts Read() => new()
        {
            Tier = RenderCapability.Tier >> 16, Processors = Environment.ProcessorCount, Memory = Installed, Remote = System.Windows.Forms.SystemInformation.TerminalServerSession,
            Saver = Battery.Saver, Animations = SystemParameters.ClientAreaAnimation, Contrast = Theme.HighContrast()
        };

        // ---- the choice
        internal static readonly (string Id, string Name)[] All = { ("auto", "Automatic"), ("ultra", "Ultra"), ("balanced", "Balanced"), ("light", "Light") };
        internal static string Known(string choice) => All.Any(x => x.Id == choice) ? choice : "auto";
        /// ceiling: the highest level that automatic may still use in this run.
        internal static (Level Level, string Why) Choose(string wanted, Facts f, Level ceiling)
        {
            switch (Known(wanted))
            {
                case "ultra": return (Level.Ultra, "You chose Ultra.");
                case "balanced": return (Level.Balanced, "You chose Balanced.");
                case "light": return (Level.Light, "You chose Light.");
            }
            var (fit, why) = Fit(f); if (fit <= ceiling) return (fit, "Automatic chose " + fit + ": " + why);
            return (ceiling, "Automatic went down to " + ceiling + ", because drawing took too long. It stays there until PerfLimiter is started again.");
        }
        static (Level, string) Fit(Facts f)
        {
            if (f.Contrast) return (Level.Light, "a contrast theme is on in Windows.");
            if (f.Software) return (Level.Light, "the processor does the drawing.");
            if (f.Remote) return (Level.Light, "this is a remote session.");
            if (f.Tier <= 0) return (Level.Light, "Windows draws here without a graphics card.");
            if (f.Saver) return (Level.Light, "battery saver is on.");
            if (!f.Animations) return (Level.Balanced, "animations are switched off in Windows.");
            if (f.Tier == 1) return (Level.Balanced, "the graphics card supports only a part of the effects.");
            if (f.Processors <= 4) return (Level.Balanced, $"this PC has {f.Processors} logical processors.");
            if (f.Memory > 0 && f.Memory < 7.5) return (Level.Balanced, $"this PC has {f.Memory:0.#} GB of memory.");
            return (Level.Ultra, "nothing found on this PC asks for less.");
        }

        // ---- what is on now
        internal const string Shadows = "soft shadows", Material = "the see-through background", Motion = "smooth movement", OnProcessor = "drawing without the graphics card";
        static readonly HashSet<string> broken = new(); static Settings settings; static ResourceDictionary into; static Action dress; static Level ceiling = Level.Ultra; static bool animations = true, contrast, lifted; static string applied; static Pace pace = new();
        internal static Level Now { get; private set; } = Level.Balanced; internal static string Why { get; private set; } = "";
        internal static string Wanted => Known(settings?["graphics"]);
        /// Whether anything may move: never while animations are switched off in Windows, whatever level was chosen.
        internal static bool Moves => Now != Level.Light && animations && !broken.Contains(Motion);
        internal static bool Blur => Now != Level.Light && !contrast && !broken.Contains(Material);
        internal static bool Software { get; private set; }
        /// Something about the level is different now.
        internal static event Action Changed;
        /// A check names a part here that then fails as if Windows had refused it.
        internal static Func<string, bool> Breaks = _ => false;
        /// Looks are extras: one that fails is left out for the rest of this run, and the app goes on.
        internal static bool Try(string part, Action work)
        {
            if (broken.Contains(part)) return false;
            try { if (Breaks(part)) throw new InvalidOperationException("Made up for a check."); work(); return true; }
            catch (Exception x) when (x is not OutOfMemoryException) { broken.Add(part); return false; }
        }

        /// dressing: gives the open windows their material again.
        internal static void Use(Settings from, ResourceDictionary resources, Action dressing) { settings = from; into = resources; dress = dressing; Apply(); }
        internal static void Set(string choice) { if (settings != null) settings["graphics"] = Known(choice); Apply(); }
        internal static void SetSoftware(bool on) { settings?.Set("graphics.software", on); Apply(); }
        static (Facts Facts, Level Level, string Why, string Key) Ask()
        {
            var f = Look(); f.Software = Software; var (level, why) = Choose(Wanted, f, ceiling);
            return (f, level, why, why + f.Software + f.Animations + f.Contrast);
        }
        /// Something may have changed in Windows. Does nothing if the answer is the same.
        internal static void Check() { if (applied != null && Ask().Key != applied) Apply(); }
        internal static void Apply()
        {
            bool processor = settings != null && settings.Is("graphics.software"); if (processor != Software && Try(OnProcessor, () => RenderOptions.ProcessRenderMode = processor ? RenderMode.SoftwareOnly : RenderMode.Default)) Software = processor;
            var (f, level, why, key) = Ask(); Now = level; Why = why; applied = key; animations = f.Animations; contrast = f.Contrast;
            var lift = Lift(); lifted = lift != null; if (into != null) { if (lifted) into["Lift"] = lift; else into.Remove("Lift"); Theme.Shape(into); }
            dress?.Invoke(); Changed?.Invoke();
        }
        /// The shadow under small raised parts, or null. Nothing with text in it gets one: Windows would draw the text less sharply.
        internal static Effect Lift()
        {
            if (Now == Level.Light || contrast) return null; bool much = Now == Level.Ultra; Effect made = null;
            Try(Shadows, () => { var e = new DropShadowEffect { Color = Colors.Black, Direction = 270, BlurRadius = much ? 9 : 4, ShadowDepth = much ? 2 : 1, Opacity = (much ? .3 : .2) * (Theme.Dark ? 1.7 : 1), RenderingBias = much ? RenderingBias.Quality : RenderingBias.Performance }; e.Freeze(); made = e; });
            return made;
        }
        /// What is on and why, in words.
        internal static string Words()
        {
            var on = new List<string>(); if (lifted) on.Add(Shadows); if (Blur && Theme.Clear) on.Add(Material); if (Moves) on.Add(Motion);
            return Why + (on.Count == 0 ? " Plain surfaces, and nothing moves." : " With " + (on.Count == 1 ? on[0] : string.Join(", ", on.Take(on.Count - 1)) + " and " + on[on.Count - 1]) + "." + (animations ? "" : " Nothing moves, as set in Windows."))
                + (broken.Count == 0 ? "" : " Not possible here, so left out: " + string.Join(", ", broken) + ".") + " PerfLimiter does the same at every level.";
        }
        /// For checks: as after a new start.
        internal static void Fresh() { broken.Clear(); ceiling = Level.Ultra; pace = new(); Apply(); }

        // ---- when Windows changes. Events only, no timer.
        static Dispatcher home;
        internal static void Watch(Dispatcher d) { home = d; SystemEvents.PowerModeChanged += Again; SystemEvents.SessionSwitch += Again; RenderCapability.TierChanged += Again; }
        internal static void Unwatch() { SystemEvents.PowerModeChanged -= Again; SystemEvents.SessionSwitch -= Again; RenderCapability.TierChanged -= Again; }
        static void Again(object sender, EventArgs e) => home.BeginInvoke(new Action(Check), DispatcherPriority.Background);

        // ---- movement
        /// A page that was just opened comes in. It is complete and can be used from the first moment.
        internal static void Enter(UIElement body)
        {
            Check(); if (!Moves) return; bool much = Now == Level.Ultra; double far = much ? 14 : 8; var d = TimeSpan.FromMilliseconds(much ? 160 : 120);
            if (Try(Motion, () =>
            {
                var move = new TranslateTransform(0, far); body.RenderTransform = move;
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(far, 0, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, d) { FillBehavior = FillBehavior.Stop });
            })) { Measure(d.TotalMilliseconds, true); return; }
            body.BeginAnimation(UIElement.OpacityProperty, null); body.RenderTransform = Transform.Identity; Apply();
        }
        /// A graph moves on to its new reading instead of jumping: up to 60 pictures a second at Ultra, 30 at Balanced, one for each reading at Light.
        /// It takes less than half a second, then the graph stands still until the next reading.
        internal static void Glide(TranslateTransform line, double by)
        {
            if (!Moves || !(by >= .5)) return; var d = TimeSpan.FromMilliseconds(400);
            if (Try(Motion, () =>
            {
                var a = new DoubleAnimation(by, 0, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop }; Timeline.SetDesiredFrameRate(a, Now == Level.Ultra ? 60 : 30); line.BeginAnimation(TranslateTransform.XProperty, a);
            })) { Measure(d.TotalMilliseconds, false); return; }
            line.BeginAnimation(TranslateTransform.XProperty, null); Apply();
        }

        // ---- stepping down. Pictures are timed only while something moves, and only for automatic.
        static readonly Stopwatch clock = Stopwatch.StartNew(); static readonly Movement movement = new(); static bool timing;
        /// A check switches the real timing off, so that a slow test machine doesn't mix with the made-up times.
        internal static bool Timed = true;
        static void Measure(double ms, bool page)
        {
            if (!Timed || Wanted != "auto" || Now == Level.Light || !page && pace.Good >= 8) return;      // graphs that were fast enough for a while need no more timing
            movement.Begin(clock.Elapsed.TotalMilliseconds, ms, !timing); if (timing) return; timing = true; CompositionTarget.Rendering += Picture;
        }
        static void Picture(object sender, EventArgs e)
        {
            if (movement.Picture(clock.Elapsed.TotalMilliseconds, ((RenderingEventArgs)e).RenderingTime, Count)) return;
            timing = false; CompositionTarget.Rendering -= Picture;
        }
        /// One picture took this long. Automatic goes down one level at most once, and not up again before the next start.
        internal static void Count(double ms)
        {
            if (Wanted != "auto" || Now == Level.Light || !pace.Add(ms)) return;
            ceiling = Now - 1; pace = new(); Dispatcher.CurrentDispatcher.BeginInvoke(new Action(Apply), DispatcherPriority.Background);
        }

        // ---- the row in the settings
        internal static UIElement Card()
        {
            var words = U.T(Words(), 12.5, "Text2"); string now = Wanted;
            var pick = U.Segments("Graphics level", All.Select(x => (x.Name, x.Id == now, (Action)(() => Set(x.Id)))));
            foreach (RadioButton r in ((StackPanel)pick.Child).Children) U.Named(r, "Graphics level: " + r.Content);      // Appearance has a "Light" too, and nobody hears the name of the group
            var plain = U.Toggle("Draw without the graphics card", "For a window that stays black, flickers or shows stripes. The processor then does the drawing.", settings != null && settings.Is("graphics.software"), SetSoftware);
            var card = U.Card(U.V(12, U.Cols("*,Auto", 16, U.V(2, U.T("Graphics"), words), pick), plain));
            void Tell() { U.Say(words, Words()); plain.IsChecked = settings != null && settings.Is("graphics.software"); }      // the icon's menu can switch it too
            card.Loaded += (_, _) => { Changed -= Tell; Changed += Tell; Tell(); }; card.Unloaded += (_, _) => Changed -= Tell; return card;
        }
    }
}
