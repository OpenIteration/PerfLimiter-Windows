// Goals: what the PC should be good at for some time, made only of controls the app already has.
//
// Everything here is pure. It reads nothing from Windows and changes nothing: the facts come in as a Situation, and out
// come the exact changes, what speaks against them and what a release would give back. GoalRun.cs carries a plan out.
//
// There is no list of excluded apps, on purpose: a goal reaches no app at all, so every app is excluded. What it sets counts
// for the whole PC and can't leave one app out. An app limit that gets in the way is named, and stays the person's choice.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PerfLimiter
{
    internal enum When { Always, PluggedIn, OnBattery }

    /// What is asked for. null means: leave it unchanged.
    internal sealed class Goal
    {
        internal const int Untimed = -1, Unfinished = -2;      // for At. Unfinished: a time was wanted and what was typed is none
        internal string Id = "", Kind = "", Name = ""; internal int? CpuMax, Boost, Preference; internal bool? Awake; internal When Applies;
        internal int Minutes, At = Untimed, Reserve = 10;      // Minutes: for so long, 0 = no end. At: until this minute of the day. Reserve: percent of a full battery that a deadline keeps back
        internal bool Deadline => Kind == "battery";
        internal Goal Copy() => (Goal)MemberwiseClone();

        internal List<Want> Wants()
        {
            var w = new List<Want>(); void Add(Guid s, int v) => w.Add(new Want { Setting = s, Value = v, PluggedInOnly = Applies == When.PluggedIn, BatteryOnly = Applies == When.OnBattery });
            if (CpuMax != null) { Add(PowerPlan.MaxState, CpuMax.Value); Add(PowerPlan.MaxState1, CpuMax.Value); }
            if (Boost != null) Add(PowerPlan.Boost, Boost.Value);
            if (Preference != null) { Add(PowerPlan.Preference, Preference.Value); Add(PowerPlan.Preference1, Preference.Value); }
            return w;
        }
        /// A few words for the card. Made from the values, so that they stay true after an edit.
        internal string Brief()
        {
            var said = new List<string>();
            if (Boost != null) said.Add("processor boost " + PlanState.BoostWord(Boost.Value)); if (CpuMax != null) said.Add("at most " + CpuMax.Value + "% processor state"); if (Preference != null && said.Count == 0) said.Add("energy preference " + Preference.Value);
            if (Awake != null) said.Add(Awake.Value ? "stays awake" : "may sleep");
            if (said.Count == 0) return "Changes nothing yet";
            return Goals.First(string.Join(", ", said)) + (Applies == When.PluggedIn ? ". Plugged in only" : Applies == When.OnBattery ? ". On battery only" : "");
        }

        // One entry of the "goals" line in the settings. The number in front is the version of this format.
        internal string Line => string.Join(";", new[] { "1", Id, Kind, Name, Num(CpuMax), Num(Boost), Num(Preference), Awake == null ? "" : Awake.Value ? "1" : "0", Num((int)Applies), Num(Minutes), Num(At), Num(Reserve) });
        static string Num(int? v) => v == null ? "" : v.Value.ToString(CultureInfo.InvariantCulture);
        internal static Goal Parse(string line)
        {
            var p = (line ?? "").Split(';'); if (p.Length != 12 || p[0] != "1") return null; bool good = true;
            int? Read(int i, int low, int high, bool optional = false)
            {
                if (optional && p[i].Length == 0) return null;
                if (int.TryParse(p[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) && v >= low && v <= high) return v;
                good = false; return 0;
            }
            var g = new Goal { Id = p[1], Kind = p[2], Name = p[3], CpuMax = Read(4, 20, 100, true), Boost = Read(5, 0, 2, true), Preference = Read(6, 0, 100, true) };
            int? awake = Read(7, 0, 1, true); g.Awake = awake == null ? (bool?)null : awake.Value == 1;
            g.Applies = (When)Read(8, 0, 2).Value; g.Minutes = Read(9, 0, 1440).Value; g.At = Read(10, Untimed, 1439).Value; g.Reserve = Read(11, 0, 50).Value;
            return good && Regex.IsMatch(g.Id, "^[a-z]{2,8}(-[0-9]{1,4})?$") && Goals.Presets.Any(x => x.Kind == g.Kind) && g.Name.Length > 0 && Goals.CleanName(g.Name) == g.Name ? g : null;
        }
    }

    internal static class Goals
    {
        internal const int Most = 24;      // saved goals
        internal static readonly Goal[] Presets =
        {
            new() { Id = "ai", Kind = "ai", Name = "Local AI", Boost = 1, Preference = 20, Awake = true, Applies = When.PluggedIn },
            new() { Id = "build", Kind = "build", Name = "Build", Boost = 2, Preference = 0, Awake = true, Applies = When.PluggedIn, Minutes = 60 },
            new() { Id = "gaming", Kind = "gaming", Name = "Gaming", Boost = 2, Preference = 0, Applies = When.PluggedIn, Minutes = 240 },
            new() { Id = "quiet", Kind = "quiet", Name = "Quiet", Boost = 0, Preference = 60, Minutes = 60 },
            new() { Id = "export", Kind = "export", Name = "Video export", Boost = 1, Preference = 20, Awake = true, Applies = When.PluggedIn, Minutes = 240 },
            new() { Id = "battery", Kind = "battery", Name = "Battery deadline", CpuMax = 60, Boost = 0, Preference = 90, Applies = When.OnBattery, Minutes = 120 },
        };
        internal static string Glyph(string kind) => kind == "ai" ? "\uE99A" : kind == "build" ? "\uE90F" : kind == "gaming" ? "\uE7FC" : kind == "quiet" ? "\uE74F" : kind == "export" ? "\uE714" : "\uE83F";
        /// A name without the characters that the saved line uses. Empty when nothing is left.
        internal static string CleanName(string name) { string n = Regex.Replace(name ?? "", @"[\p{C}\s|;]+", " ").Trim(); return n.Length <= 32 ? n : n.Substring(0, 32).Trim(); }

        // ---- the saved ones. An entry this version can't read, from a newer one or damaged, is kept as it is.
        static List<string> Lines(string saved) => (saved ?? "").Split('|').Where(x => x.Length > 0).ToList();
        internal static List<Goal> Saved(string saved) => Lines(saved).Select(Goal.Parse).Where(g => g != null).ToList();
        /// The six goals that come with the app, each as it was last saved, and then the person's own.
        internal static List<Goal> All(string saved)
        {
            var mine = Saved(saved); var all = Presets.Select(p => mine.Find(g => g.Id == p.Id) ?? p.Copy()).ToList();
            all.AddRange(mine.Where(g => Presets.All(p => p.Id != g.Id)).Take(Most)); return all;
        }
        internal static string Drop(string saved, string id) => string.Join("|", Lines(saved).Where(x => Goal.Parse(x)?.Id != id));
        /// Saves a goal in its place, or at the end. The line stays as it is when the goal can't be saved.
        internal static string Keep(string saved, Goal g)
        {
            string line = g.Line; if (Goal.Parse(line) == null) return saved ?? "";
            var all = Lines(saved); int at = all.FindIndex(x => Goal.Parse(x)?.Id == g.Id);
            if (at >= 0) all[at] = line; else if (Saved(saved).Count >= Most) return saved; else all.Add(line);
            return string.Join("|", all);
        }
        internal static Goal Duplicate(string saved, Goal g)
        {
            var all = All(saved); var twin = g.Copy(); int n = 1; while (all.Any(x => x.Id == "own-" + n)) n++; twin.Id = "own-" + n;
            string stem = g.Name.Length > 24 ? g.Name.Substring(0, 24).Trim() : g.Name, name = stem + " copy"; for (int i = 2; all.Any(x => x.Name == name); i++) name = stem + " copy " + i;
            twin.Name = name; return twin;
        }

        // ---- time
        /// A time of the day as typed: 18:30, 18.30, 6:30 pm or 6 pm. The minute of the day, or null.
        internal static int? Time(string text)
        {
            var m = Regex.Match((text ?? "").Trim().ToLowerInvariant(), @"^([0-9]{1,2})(?:[:.]([0-9]{2}))?\s*(am|pm)?$"); if (!m.Success || !m.Groups[2].Success && !m.Groups[3].Success) return null;
            int h = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0; string half = m.Groups[3].Value;
            if (min > 59 || (half == "" ? h > 23 : h < 1 || h > 12)) return null;
            return (half == "" ? h : h % 12 + (half == "pm" ? 12 : 0)) * 60 + min;
        }
        /// When the goal ends, in local time: the next time it is that o'clock, or so many real minutes from now. null: no end.
        internal static DateTime? EndOf(Goal g, DateTime now)
        {
            if (g.At >= 0) { var today = now.Date.AddMinutes(g.At); return today > now ? today : now.Date.AddDays(1).AddMinutes(g.At); }
            return g.Minutes > 0 ? now.ToUniversalTime().AddMinutes(g.Minutes).ToLocalTime() : (DateTime?)null;
        }
        /// A time as it can be typed: the way the PC writes it where Time reads that, otherwise 18:30.
        internal static string Typed(DateTime t) => Plain(t, t.ToString("t"), true);
        /// The PC's own way to write it, unless that would be read as another time: "6:30" for half past six in the evening.
        internal static string Plain(DateTime t, string own, bool typed) { int? read = Time(own); return read == t.Hour * 60 + t.Minute || read == null && !typed ? own : t.ToString("HH:mm", CultureInfo.InvariantCulture); }
        internal static string Clock(DateTime t, DateTime now) => Plain(t, t.ToString("t"), false) + (t.Date == now.Date ? "" : " tomorrow");
        static string Until(DateTime? t, DateTime now, string open) => t == null ? open : "until " + Clock(t.Value, now);
        internal static string AwakeText(bool on, DateTime? ends, DateTime now, string open = "until released") => on ? "on, " + Until(ends, now, open) : "off";
        /// For what lies under a goal, at the start of a sentence.
        internal static string First(string s) => s.Substring(0, 1).ToUpperInvariant() + s.Substring(1);
        internal static string Named(string name, DateTime? ends, DateTime now) => name + ", " + Until(ends, now, "until you stop it");

        // ---- the power plan. The same rules as in PowerPlan.Put, so that what is shown is what will be there.
        static readonly Guid[] Watched = { PowerPlan.Boost, PowerPlan.MaxState, PowerPlan.MaxState1, PowerPlan.MinState, PowerPlan.MinState1, PowerPlan.Preference, PowerPlan.Preference1 };
        internal static int? Asked(IEnumerable<Want> wants, Guid s, bool ac) { int? v = null; foreach (var w in wants) if (w.Setting == s && w.Sides.Contains(ac)) v = w.Value; return v; }
        /// The value one setting will have once these are asked for. A setting nobody asks for gets back what it had.
        internal static int? After(IEnumerable<Want> wants, Situation s, Guid what, bool ac)
        {
            if (s.Read(what, ac) == null) return null;
            int? asked = Asked(wants, what, ac); if (asked != null) return asked;
            int? was = s.Later(what, ac); if (was == null || what != PowerPlan.MinState && what != PowerPlan.MinState1) return was;
            // A minimum above the new maximum would undo it, so it goes down with it.
            var top = what == PowerPlan.MinState ? PowerPlan.MaxState : PowerPlan.MaxState1; int? max = s.Read(top, ac) == null ? null : Asked(wants, top, ac);
            return max != null && was.Value > max.Value ? max : was;
        }
        /// One of the plain Windows power settings, as in Steps below. The page folds them into one line.
        internal static bool Raw(Step x) => Watched.Any(w => x.What == PowerPlan.NameOf(w) || x.What.StartsWith(PowerPlan.NameOf(w) + ", ", StringComparison.Ordinal));
        /// How strong a boost mode is, for telling up from down. "Efficient" ones hold back more than the plain ones.
        internal static int Strength(int mode) => mode == 0 ? 0 : mode == 3 ? 1 : mode == 1 ? 2 : mode == 4 || mode == 6 ? 3 : 4;
        /// Every value that will be another one than now.
        internal static List<Step> Steps(IEnumerable<Want> wants, Situation s)
        {
            var steps = new List<Step>(); string Say(Guid what, int? v) => what == PowerPlan.Boost ? PlanState.BoostWord(v.Value) : v.Value + (what == PowerPlan.Preference || what == PowerPlan.Preference1 ? "" : "%");
            foreach (var what in Watched)
            {
                int? ac = s.Read(what, true), dc = s.Read(what, false), acTo = After(wants, s, what, true), dcTo = After(wants, s, what, false); string name = PowerPlan.NameOf(what);
                if (ac != null && ac == dc && acTo == dcTo) { if (ac != acTo) steps.Add(new Step(name, Say(what, ac), Say(what, acTo))); continue; }
                if (ac != acTo) steps.Add(new Step(name + ", plugged in", Say(what, ac), Say(what, acTo)));
                if (dc != dcTo) steps.Add(new Step(name + ", on battery", Say(what, dc), Say(what, dcTo)));
            }
            return steps;
        }
        /// What is on already, with the goal's own values over it. What the goal leaves unchanged stays as it is.
        internal static List<Want> Over(IEnumerable<Want> under, IEnumerable<Want> goal, Situation s)
        {
            var both = under.Concat(goal).ToList(); var all = new List<Want>();
            foreach (var what in both.Select(w => w.Setting).Distinct())
            {
                int? ac = Asked(both, what, true), dc = Asked(both, what, false); if (s.Read(what, true) == null) ac = null; if (s.Read(what, false) == null) dc = null;
                if (ac != null && ac == dc) { all.Add(new Want { Setting = what, Value = ac.Value }); continue; }
                if (ac != null) all.Add(new Want { Setting = what, Value = ac.Value, PluggedInOnly = true });
                if (dc != null) all.Add(new Want { Setting = what, Value = dc.Value, BatteryOnly = true });
            }
            return all;
        }
    }

    /// One thing that changes, in words.
    internal sealed class Step
    {
        internal readonly string What, From, To; internal Step(string what, string from, string to) { What = what; From = from; To = to; }
        public override string ToString() => What + ": " + From + " → " + To;
    }
    internal sealed class AppLimit { internal string Name = ""; internal int Percent; internal bool Kept; }

    /// Everything a preview depends on. The engine fills it in; the checks describe one.
    internal sealed class Situation
    {
        internal DateTime Now;                                                      // local time
        internal bool? Mains; internal BatteryState Battery; internal Use Use;
        internal Func<Guid, bool, int?> Read = (_, _) => null, Later = (_, _) => null;     // the power plan now, and what a release would leave in it
        internal string Under; internal List<Want> UnderWants = new();               // the profile or own limit that is on, or that a running goal covers, as inside a sentence: "the profile Quiet". null: Windows decides
        internal string Running; internal DateTime? RunningEnds; internal bool RunningAwake;     // the goal that is on, and whether it decides about keeping awake
        internal bool RunningOver; internal int? RunningReserve;                      // over, but not all of it is back; and the reserve of a battery deadline that is on
        internal bool Awake, UnderAwake; internal DateTime? AwakeEnds, UnderAwakeEnds;            // now, and once the running goal is over
        internal List<AppLimit> Apps = new(); internal int SavedRules, Alerts;
        internal int GpuMilliwatts; internal int? GpuInstead; internal string GpuName;       // GpuName: only with several limited cards
        internal List<Situation> MoreGpus = new();                                    // the other limited cards; only their three GPU fields are used
        internal bool Fan;      // Fan: one was set faster
        internal string StartsWith;                                                   // the profile the next start would switch on again
        internal List<string> Pending = new();                                        // what is not put back yet, in words

        /// Keeping awake once the running goal no longer decides about it.
        internal bool AwakeLater => RunningAwake ? UnderAwake && (UnderAwakeEnds == null || UnderAwakeEnds.Value > Now) : Awake;
        internal DateTime? AwakeLaterEnds => RunningAwake ? UnderAwakeEnds : AwakeEnds;
        /// What the deadline that is on still leaves, up to its own end.
        internal Budget RunningBudget => RunningOver || RunningReserve == null ? null : Budget.Make(Battery, RunningReserve.Value, Now, RunningEnds, Use);
        internal string AppText => string.Join(", ", Apps.Select(a => a.Name + " " + a.Percent + "%"));
        internal IEnumerable<Situation> Gpus => GpuMilliwatts > 0 ? new[] { this }.Concat(MoreGpus) : new Situation[0];
        string GpuWho => GpuName == null ? "" : GpuName + ": ";
        string GpuLine => GpuWho + (GpuInstead != null ? $"The graphics card has a limit of {GpuInstead.Value / 1000.0:0} W that PerfLimiter didn’t set." : $"The GPU power limit of {GpuMilliwatts / 1000.0:0} W stays. Its own Release is on Performance.");
        internal string GpuText => string.Join(" ", Gpus.Select(g => g.GpuLine));
        /// What “Release everything” does with each limited card.
        internal void GpuBack(List<Step> back, List<string> stays)
        {
            foreach (var g in Gpus) if (g.GpuInstead == null) back.Add(new Step((g.GpuName == null ? "" : g.GpuName + ", ") + "GPU power limit", $"{g.GpuMilliwatts / 1000.0:0} W", "the limit from before")); else stays.Add(g.GpuLine + " It stays.");
        }
    }

    // The mean power taken from the battery in the last minutes. It uses the readings the app takes anyway.
    internal sealed class Discharge
    {
        internal const int Window = 10;      // minutes
        readonly List<Point> seen = new(); sealed class Point { internal DateTime At; internal double Watts; }
        internal void Add(BatteryState b)
        {
            lock (seen)
            {
                if (b == null || b.PluggedIn || b.Watts >= 0) { seen.Clear(); return; }
                if (double.IsNaN(b.Watts)) return;
                if (seen.Count > 0)
                {
                    double gap = (b.Taken - seen[seen.Count - 1].At).TotalSeconds; if (gap == 0) return;      // the same answer, shown again
                    if (gap < 0 || gap > 60) seen.Clear();                                                    // asleep in between, or the clock was set
                }
                seen.Add(new Point { At = b.Taken, Watts = -b.Watts }); seen.RemoveAll(p => p.At < b.Taken.AddMinutes(-Window));
            }
        }
        /// null: less than half a minute on battery. Low and high are the lowest and highest whole minute.
        internal Use Mean()
        {
            lock (seen)
            {
                if (seen.Count < 3) return null; var first = seen[0].At; double seconds = (seen[seen.Count - 1].At - first).TotalSeconds; if (seconds < 30) return null;
                var minutes = seen.GroupBy(p => (int)((p.At - first).TotalSeconds / 60)).Where(g => (g.Key + 1) * 60 <= seconds + 5).Select(g => g.Average(p => p.Watts)).ToList();
                return new Use { Watts = seen.Average(p => p.Watts), Seconds = seconds, Low = minutes.Count > 1 ? minutes.Min() : double.NaN, High = minutes.Count > 1 ? minutes.Max() : double.NaN };
            }
        }
    }
    internal sealed class Use { internal double Watts, Seconds, Low = double.NaN, High = double.NaN; }

    // What a deadline leaves for the whole PC on average: (energy left - reserve) / hours. It is compared with the recent use
    // and sent to no device. A whole-PC number is no limit for the processor, and even less one for the graphics card.
    internal sealed class Budget
    {
        internal readonly double Left, Reserve, Hours, Watts; readonly Use use; readonly DateTime now;
        Budget(double left, double reserve, double hours, Use use, DateTime now) { Left = left; Reserve = reserve; Hours = hours; Watts = Math.Max(0, (left - reserve) / hours); this.use = use; this.now = now; }
        /// null: no battery, one that doesn't count in Wh, or no end.
        internal static Budget Make(BatteryState b, int reserve, DateTime now, DateTime? ends, Use use)
        {
            if (b == null || b.Remaining <= 0 || b.Full <= 0 || ends == null) return null;
            double hours = (ends.Value.ToUniversalTime() - now.ToUniversalTime()).TotalHours; if (!(hours > 0)) return null;
            return new Budget(b.Remaining / 1000.0, b.Full * reserve / 100000.0, hours, use, now);
        }
        string Span => Hours < 1 ? $"{Math.Max(1, Hours * 60):0} min" : $"{Hours:0.0} h";
        internal string Sum => $"{Left:0.0} Wh left, less {Reserve:0.0} Wh in reserve, over {Span}: {Watts:0.0} W on average for the whole PC.";
        internal string[] Said => new[] { Sum, Recent, Verdict };
        internal string Recent => use == null ? "Recent use: not known yet. It takes half a minute on battery." : $"Recent use: {use.Watts:0.0} W on average over " + (use.Seconds < 90 ? $"{use.Seconds:0} seconds." : $"{use.Seconds / 60:0} minutes" + (double.IsNaN(use.Low) ? "." : $", {use.Low:0.0} to {use.High:0.0} W from minute to minute."));
        internal string Verdict
        {
            get
            {
                if (Watts <= 0) return "The battery is already down to the reserve.";
                if (use == null || !(use.Watts > 0)) return "Without a recent use there is nothing to compare it with.";
                double low = double.IsNaN(use.Low) ? use.Watts : use.Low, high = double.IsNaN(use.High) ? use.Watts : use.High;
                if (Watts >= high) return "At the recent use the battery reaches the deadline" + (double.IsNaN(use.Low) ? ", as far as this short time shows." : ".");
                if (Watts >= low) return "Too close to say: the recent use goes up and down around this budget.";
                return $"The recent use is {use.Watts - Watts:0.0} W more than that. Going on like this, the reserve is reached at about " + Goals.Clock(now.AddHours((Left - Reserve) / use.Watts), now) + ".";
            }
        }
        internal const string Honest = "This is a comparison, not a limit: PerfLimiter can’t hold the PC to a number of watts, and it sends this one to no device.";
    }

    // What starting a goal would do. It never changes: when something else does, a new one is made, and starting an old one is refused.
    internal sealed class Plan
    {
        readonly Goal goal; internal Goal Goal => goal.Copy();
        internal readonly DateTime Made; internal readonly DateTime? Ends; internal readonly Budget Budget;
        internal readonly IReadOnlyList<Want> Wants; internal readonly IReadOnlyList<Step> Steps;
        internal readonly IReadOnlyList<string> Conflicts, Tradeoffs, Stops, Stays;
        /// Why it can't be started, or null.
        internal readonly string Blocked;
        /// The plan in a few words, for the place next to the button: why it can't start, or how much it does.
        internal readonly string Short;
        /// The same for two plans that would do the same. The minute it is made in doesn't count.
        internal readonly string Key;
        internal static Plan Make(Goal g, Situation s) => new(g.Copy(), s);

        Plan(Goal g, Situation s)
        {
            goal = g; Made = s.Now; Ends = Goals.EndOf(g, s.Now); var asked = g.Wants(); var here = asked.Where(w => w.Sides.Any(ac => s.Read(w.Setting, ac) != null)).ToList();
            var wants = Goals.Over(s.UnderWants, asked, s); var steps = Goals.Steps(wants, s); Wants = wants.ToArray();
            bool awake = g.Awake ?? s.AwakeLater; Key = string.Join("|", new[] { g.Line, g.At >= 0 ? Ends.Value.ToString("s", CultureInfo.InvariantCulture) : "", s.Mains.ToString(), s.Under, s.Running, s.Awake + ">" + awake, s.Pending.Count.ToString(CultureInfo.InvariantCulture) }.Concat(steps.Select(x => x.ToString())));
            string from = Goals.AwakeText(s.Awake, s.AwakeEnds, s.Now), to = g.Awake == true ? Goals.AwakeText(true, Ends, s.Now, "until the goal ends") : Goals.AwakeText(awake, s.AwakeLaterEnds, s.Now); if (from != to) steps.Add(new Step("Keep the PC awake", from, to));
            string next = Goals.Named(g.Name, Ends, s.Now); if (s.Running != null && Goals.Named(s.Running, s.RunningEnds, s.Now) != next) steps.Add(new Step("Goal", Goals.Named(s.Running, s.RunningEnds, s.Now), next));
            Steps = steps.ToArray(); Budget = g.Deadline ? Budget.Make(s.Battery, g.Reserve, s.Now, Ends, s.Use) : null;

            Blocked = s.Pending.Count > 0 ? "Something from before is not put back yet. The Overview shows what. That comes first."
                : g.Name.Length == 0 ? "Give the goal a name."
                : g.At == Goal.Unfinished ? "Type the time it should end, for example 18:30."
                : g.Deadline && Ends == null ? "Choose how long the battery has to last."
                : g.Deadline && s.Battery == null ? "This PC has no battery."
                : steps.Count == 0 ? (s.Running == g.Name ? "This goal is already on, exactly like this." : asked.Count > 0 && here.Count == 0 ? "This Windows power plan has none of these processor settings." : "Nothing would change: everything is already like this, or left unchanged.") : null;

            // ---- what speaks against it, or gets in its way
            var no = new List<string>(); bool fast = g.Boost > 0 || g.Preference <= 30;
            if (s.Running != null && steps.Count > 0) no.Add(s.Running == g.Name ? "This goal is already on. Starting it again starts its time anew." : $"“{s.Running}” is on. Starting this goal ends it.");
            if (s.Under != null) no.Add($"{Goals.First(s.Under)} {(s.Running == null ? "is on" : "waits for the goal that is on")}. What this goal leaves unchanged stays as it is there, and when the goal ends, {s.Under} is back.");
            if (here.Count > 0 && s.Mains == false && g.Applies == When.PluggedIn) no.Add("The PC runs on battery now. The processor settings of this goal apply only while it is plugged in.");
            if (here.Count > 0 && s.Mains == true && g.Applies == When.OnBattery) no.Add("The PC is plugged in now. The processor settings of this goal apply only on battery.");
            string room = NoRoom(asked, wants, s); if (room != null) no.Add(room);
            if (fast && s.Apps.Count > 0) no.Add("App limits stay on and can hold this work back: " + s.AppText + ".");
            if (s.GpuMilliwatts > 0 && (g.Kind == "ai" || g.Kind == "gaming" || g.Kind == "export")) no.Add("The graphics card has a lower power limit, which can slow this work. " + s.GpuText);
            if (g.Deadline && awake) no.Add("The PC is kept awake, which uses battery as long as it lasts.");
            foreach (string name in asked.Where(w => w.Setting != PowerPlan.MaxState1 && w.Setting != PowerPlan.Preference1 && w.Sides.All(ac => s.Read(w.Setting, ac) == null)).Select(w => PowerPlan.NameOf(w.Setting))) no.Add($"This Windows power plan has no “{name}”, so that part is left out.");
            Conflicts = no.ToArray();

            // ---- what it costs. Words about what these settings are for, no promise about this PC.
            var cost = new List<string>();
            // They follow from what changes, up or down. A value that stays as it is costs nothing.
            string more = Side(PowerPlan.Boost, true, wants, s), less = Side(PowerPlan.Boost, false, wants, s);
            if (less != null) cost.Add((new[] { true, false }.Any(ac => Goals.After(wants, s, PowerPlan.Boost, ac) == 0 && s.Read(PowerPlan.Boost, ac) != 0) ? "Processor boost off" : "Less boost") + less + ": short tasks take longer. Usually less heat and less noise.");
            if (more != null) cost.Add("More boost" + more + ": more heat, fan noise and power use while there is work. The maker’s limits stay in force.");
            more = Side(PowerPlan.MaxState, true, wants, s); less = Side(PowerPlan.MaxState, false, wants, s);
            if (less != null) cost.Add("A lower maximum state" + less + ": heavy work usually takes noticeably longer.");
            if (more != null) cost.Add("A higher maximum state" + more + ": more heat and power use under heavy work.");
            more = Side(PowerPlan.Preference, true, wants, s); less = Side(PowerPlan.Preference, false, wants, s);
            if (less != null) cost.Add("A lower energy preference" + less + ": the processor speeds up sooner and uses more power.");
            if (more != null) cost.Add("A higher energy preference" + more + ": the processor speeds up later.");
            if (awake && !s.Awake) cost.Add("The PC doesn’t go to sleep by itself. The screen may still turn off.");
            if (!awake && s.Awake) cost.Add("The PC may go to sleep during a long job.");
            Tradeoffs = cost.ToArray();

            var stop = new List<string> { Ends == null ? "When you stop it. It has no end of its own." : "At " + Goals.Clock(Ends.Value, s.Now) + ", or when you stop it.", "When you choose a profile or a limit of your own, start another goal, or release everything." };
            if (wants.Count > 0) stop.Add("When another program changes these settings or the Windows power plan is switched. That choice stays, and PerfLimiter goes back to Balanced.");
            stop.Add("When PerfLimiter quits or the PC restarts. A goal never starts by itself."); Stops = stop.ToArray();

            var stays = new List<string>(); var left = new List<string>();
            if (g.Boost == null) left.Add("processor boost"); if (g.CpuMax == null) left.Add("maximum processor state"); if (g.Preference == null) left.Add("energy preference"); if (g.Awake == null) left.Add("keep awake");
            if (left.Count > 0) stays.Add("Left unchanged: " + string.Join(", ", left) + ".");
            if (s.Apps.Count > 0 && !fast) stays.Add("App limits stay on: " + s.AppText + ".");
            stays.Add("Every app, and the graphics card. A goal never closes, limits or favors a single app."); Stays = stays.ToArray();
            Short = Blocked ?? (steps.Count == 1 ? "1 change" : steps.Count + " changes") + (Ends == null ? ", until you stop it" : ", until " + Goals.Clock(Ends.Value, s.Now)) + (no.Count == 0 ? "." : no.Count == 1 ? ". One thing to know first." : ". " + no.Count + " things to know first.");
        }
        /// Where a value goes up, or down, in words that follow its name: "" for everywhere it changes on both sides, null for nowhere.
        static string Side(Guid what, bool up, List<Want> wants, Situation s)
        {
            bool Moves(bool ac)
            {
                int? from = s.Read(what, ac), to = Goals.After(wants, s, what, ac); if (from == null || to == null) return false;
                int a = from.Value, b = to.Value; if (what == PowerPlan.Boost) { a = Goals.Strength(a); b = Goals.Strength(b); } return up ? b > a : b < a;
            }
            bool plugged = Moves(true), battery = Moves(false); return plugged && battery ? "" : plugged ? " while plugged in" : battery ? " on battery" : null;
        }
        /// Boost under a maximum state below 100% has usually no room. The maximum may be the goal's own, or come from what lies under it.
        static string NoRoom(List<Want> asked, List<Want> wants, Situation s)
        {
            foreach (bool ac in new[] { true, false })
            {
                int? mode = Goals.Asked(wants, PowerPlan.Boost, ac), top = Goals.After(wants, s, PowerPlan.MaxState, ac); bool ours = Goals.Asked(asked, PowerPlan.MaxState, ac) != null;
                if (mode == null || mode.Value == 0 || top == null || top.Value >= 100 || !ours && !(Goals.Asked(asked, PowerPlan.Boost, ac) > 0)) continue;
                if (ours) return "Boost is asked for together with a maximum state below 100%, which usually leaves it no room.";
                return $"Boost usually has no room here: {(Goals.Asked(s.UnderWants, PowerPlan.MaxState, ac) != null ? s.Under : "this Windows power plan")} keeps the maximum state at {top.Value}%.";
            }
            return null;
        }
    }

    // What one of the ways back gives back, and what stays.
    internal sealed class GivenBack
    {
        internal readonly IReadOnlyList<Step> Back; internal readonly IReadOnlyList<string> Stays;
        GivenBack(List<Step> back, List<string> stays) { Back = back.ToArray(); Stays = stays.ToArray(); }

        static void Rules(List<string> stays, Situation s)
        {
            if (s.SavedRules > 0) stays.Add(s.SavedRules == 1 ? "One saved app rule stays saved. It applies when its app is opened again." : s.SavedRules + " saved app rules stay saved. They apply when their apps are opened again.");
            if (s.Alerts > 0) stays.Add(s.Alerts == 1 ? "One memory alert stays." : s.Alerts + " memory alerts stay.");
        }
        /// "Stop this goal": only what the goal changed.
        internal static GivenBack Goal(Situation s)
        {
            var back = Goals.Steps(s.UnderWants, s); var stays = new List<string>();
            string from = Goals.AwakeText(s.Awake, s.AwakeEnds, s.Now), to = Goals.AwakeText(s.AwakeLater, s.AwakeLaterEnds, s.Now); if (from != to) back.Add(new Step("Keep the PC awake", from, to));
            if (s.Under != null) stays.Add(Goals.First(s.Under) + " is on again.");
            if (s.AwakeLater) stays.Add("The PC is still kept awake" + (s.AwakeLaterEnds == null ? "." : ", until " + Goals.Clock(s.AwakeLaterEnds.Value, s.Now) + "."));
            if (s.Apps.Count > 0) stays.Add("App limits stay on: " + s.AppText + ".");
            else if (s.SavedRules > 0) stays.Add("Saved app rules stay.");
            if (s.GpuMilliwatts > 0) stays.Add(s.GpuText);
            return new GivenBack(back, stays);
        }
        /// "Release", which is there for one app at a time: what it does for each limited one.
        internal static GivenBack Apps(Situation s)
        {
            var back = s.Apps.Select(a => new Step(a.Name, "at most " + a.Percent + "% CPU", "no limit")).ToList(); var stays = new List<string>();
            var kept = s.Apps.Where(a => a.Kept).Select(a => a.Name).ToList(); if (kept.Count > 0) stays.Add("Saved: the rule for " + string.Join(", ", kept) + " applies again when the app is closed and opened. Apps has “Forget the saved rule”.");
            if (s.Alerts > 0) stays.Add(s.Alerts == 1 ? "One memory alert stays." : s.Alerts + " memory alerts stay.");
            if (s.Running != null && !s.RunningOver) stays.Add($"The goal “{s.Running}” goes on."); else if (s.Running == null && s.Under != null) stays.Add(Goals.First(s.Under) + " stays on.");
            if (s.Awake) stays.Add("The PC is still kept awake."); if (s.GpuMilliwatts > 0) stays.Add(s.GpuText);
            return new GivenBack(back, stays);
        }
        /// The same in one line, for the place next to the button of one app.
        internal static string App(int percent, bool kept, bool alert) => $"Release: at most {percent}% CPU → no limit." + (kept ? " The saved rule stays, and applies again when the app is closed and opened." : "") + (alert ? " The memory alert stays." : "") + " No other app and no goal changes.";
        /// "Release everything".
        internal static GivenBack All(Situation s)
        {
            var back = new List<Step>(); var stays = new List<string>(); string on = s.Running != null ? $"Goal “{s.Running}”" : s.Under == null ? null : Goals.First(s.Under); if (on != null && !s.RunningOver) back.Add(new Step(on, "on", "off"));      // one that is over is not on any more
            if (s.Running != null && s.Under != null) back.Add(new Step(Goals.First(s.Under), s.RunningOver ? "waiting to be on again" : "waiting for the goal to end", "off"));
            back.AddRange(Goals.Steps(new Want[0], s)); if (s.Awake) back.Add(new Step("Keep the PC awake", Goals.AwakeText(true, s.AwakeEnds, s.Now), "off"));
            foreach (var a in s.Apps) back.Add(new Step(a.Name, "at most " + a.Percent + "% CPU", "no limit"));
            s.GpuBack(back, stays);
            if (s.Fan) back.Add(new Step("Fan that was set faster", "faster", "the setting from before"));
            if (s.StartsWith != null) back.Add(new Step("Profile for the next start", s.StartsWith, "none"));
            Rules(stays, s); return new GivenBack(back, stays);
        }
        /// What is still to be put back, value by value.
        internal static List<Step> Owed(Situation s) => Goals.Steps(s.UnderWants, s);
    }
}
