// The past hour, to look at again: what every reading was at one instant, and what differed between two spans of time.
//
// Everything here works on readings the app has taken anyway. It takes none of its own, has no clock and no timer,
// and knows no way to change a setting. All times are engine time in seconds.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PerfLimiter
{
    internal static class Replay
    {
        /// How far back the app keeps readings.
        internal const double Kept = 3600;
        internal const string Coincidence = "These events happened during this time or just before it. That is a coincidence in time. It does not show that one caused the other.";

        /// One reading. From: where the time it stands for begins. Mean: the average of that time, not a single reading.
        internal struct Spot { internal double From, At, Value; internal bool Mean; }
        /// Readings of one sensor, one after the other without a break. From Until on the value is not known.
        internal sealed class Run
        {
            internal string Source, Key; internal double Until; internal readonly List<Spot> Spots = new();
            internal Spot First => Spots[0]; internal Spot Last => Spots[Spots.Count - 1];
        }
        /// What was known at an instant: the last reading before it, how old it was then, and which sensor it came from. Length: the seconds an average was made of.
        internal struct Found { internal bool Any, Mean; internal double Value, Age, Length; internal string Source; }
        /// What is known about a span of time. Seconds: how much of it was really read. Spread: how far the readings usually lay from their average.
        internal sealed class Part
        {
            internal double Seconds, Mean = double.NaN, Low = double.NaN, High = double.NaN, Spread; internal int Count; internal bool Averaged; internal readonly List<string> Sources = new();
        }

        /// One reading over time, such as the processor's load.
        internal sealed class Lane
        {
            internal string Name, Unit, Brush; internal double Top, Least; internal List<Run> Runs = new();      // Least: a smaller difference counts as none. Top: the upper end of the graph, 0 to fit
            internal static Lane Of(History h, string name, string unit, string brush, double top, double least) =>
                new() { Name = name, Unit = unit, Brush = brush, Top = top, Least = least, Runs = Join(h.Get(true), h.Get(false)) };

            /// The hour in averages, and the last two minutes in detail, as one series. It breaks where a reading is missing,
            /// where the time between two readings is too long, and where another sensor takes over: History has noted that with every point.
            internal static List<Run> Join(History.Point[] hour, History.Point[] minutes)
            {
                var runs = new List<Run>(); Run run = null; double covered = double.NegativeInfinity, seam = minutes.Where(p => !double.IsNaN(p.Value)).Select(p => p.From).DefaultIfEmpty(double.PositiveInfinity).First();
                void Add(History.Point p, bool mean)
                {
                    bool none = double.IsNaN(p.Value);
                    // Next to a gap a reading stands for one second, on both sides of it.
                    if (run != null && (none || p.From > run.Last.At || p.Key != run.Key)) { run.Until = Math.Min(run.Last.At + 1, p.At); run = null; }
                    if (none) return; if (run == null) runs.Add(run = new Run { Source = p.Label, Key = p.Key });
                    run.Spots.Add(new Spot { From = p.From, At = p.At, Value = p.Value, Mean = mean }); run.Until = p.At + History.Late; covered = p.At;
                }
                // An average that reaches into the last two minutes is used whole. The detail begins where it ends, so no time is left out or counted twice.
                foreach (var p in hour) if (p.From < seam) Add(p, true);
                foreach (var p in minutes) if (p.At > covered) Add(p, false);
                // Two graphics cards of one model have one name. They are numbered, so that they never pass for one sensor.
                foreach (var same in runs.Where(r => r.Source != null).GroupBy(r => r.Source).ToList())
                {
                    var keys = same.Select(r => r.Key).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
                    if (keys.Count > 1) foreach (var r in same) r.Source = $"{same.Key} ({keys.IndexOf(r.Key) + 1} of {keys.Count})";
                }
                return runs;
            }
            /// The last reading at or before the instant, unless the readings had stopped by then. Never a later one, and never one from before a break.
            internal Found At(double t)
            {
                for (int i = Runs.Count - 1; i >= 0; i--)
                {
                    var r = Runs[i]; if (r.First.At > t) continue;
                    var s = r.Spots.FindLast(x => x.At <= t);
                    return t < r.Until || t == s.At ? new Found { Any = true, Value = s.Value, Age = t - s.At, Mean = s.Mean, Length = s.At - s.From, Source = r.Source } : default;
                }
                return default;
            }
            /// Average, lowest and highest in a span. Every reading counts for as long as it stands for, and only that time is counted.
            internal Part Between(double from, double to)
            {
                var p = new Part(); double sum = 0, squares = 0;
                foreach (var r in Runs) foreach (var s in r.Spots)
                {
                    double share = Math.Min(s.At, to) - Math.Max(s.From, from); if (share <= 0) continue;
                    p.Seconds += share; sum += share * s.Value; squares += share * s.Value * s.Value; p.Count++; p.Averaged |= s.Mean;
                    p.Low = p.Count == 1 ? s.Value : Math.Min(p.Low, s.Value); p.High = p.Count == 1 ? s.Value : Math.Max(p.High, s.Value);
                    if (r.Source != null && !p.Sources.Contains(r.Source)) p.Sources.Add(r.Source);
                }
                if (p.Count > 0) { p.Mean = sum / p.Seconds; p.Spread = Math.Sqrt(Math.Max(0, squares / p.Seconds - p.Mean * p.Mean)); }
                return p;
            }
            internal string Say(double v) => double.IsNaN(v) ? "–" : v.ToString(Unit == " W" ? "0.0" : "0") + Unit;
        }

        /// Something that happened at a time, or during one.
        internal sealed class Happening { internal double At, To; internal string Text; }

        // ---- what PerfLimiter and the battery did
        /// One thing that holds for a while. On: said when it begins or changes. Off: said when it ends; null when that is no news.
        /// Lasting: it always is one way or the other. When it is not known for a while, the last known one still counts.
        internal struct Fact { internal string Key, On, Off; internal bool Lasting; }
        /// What holds after a reading. It looks only at what the engine knows already.
        internal static List<Fact> Facts(Profile profile, bool custom, IEnumerable<Rule> rules, int gpuMilliwatts, BatteryState battery)
        {
            var all = new List<Fact> { new() { Key = "profile", On = custom ? $"Your own processor setting: at most {profile.CpuMax}%" + (profile.Boost == 0 ? ", boost off" : "") : "Profile: " + profile.Name } };
            foreach (var r in rules)
            {
                if (r.Percent > 0 && r.Covered > 0) all.Add(new Fact { Key = "limit " + r.Path, On = $"{r.Name}: CPU limit {r.Percent}%", Off = r.Name + ": CPU limit off" });
                if (r.WarnedAt > 0) all.Add(new Fact { Key = "warned " + r.Path + r.WarnedAt.ToString(CultureInfo.InvariantCulture), On = r.Name + ": memory warning" });
            }
            if (gpuMilliwatts > 0) all.Add(new Fact { Key = "gpu", On = $"GPU power limit {gpuMilliwatts / 1000.0:0} W", Off = "GPU power limit off" });
            if (battery != null) all.Add(new Fact { Key = "power", On = battery.PluggedIn ? "Plugged in" : "Running on battery", Lasting = true });
            return all;
        }
        /// Notes when one of these facts changes, as long as the graphs go back. In memory only.
        internal sealed class Log
        {
            const int Most = 400;      // a setting that flips all the time must not fill the memory
            readonly List<Happening> all = new(); Dictionary<string, Fact> before;
            internal void See(double at, List<Fact> now)
            {
                lock (all)
                {
                    var next = new Dictionary<string, Fact>(); foreach (var f in now) next[f.Key] = f;
                    if (before != null)      // the first look finds things as they are: nothing has happened yet
                    {
                        foreach (var f in next.Values) if (before.TryGetValue(f.Key, out var old) ? old.On != f.On : !f.Lasting) all.Add(new Happening { At = at, To = at, Text = f.On });
                        foreach (var f in before.Values) if (f.Off != null && !next.ContainsKey(f.Key)) all.Add(new Happening { At = at, To = at, Text = f.Off });
                        foreach (var f in before.Values) if (f.Lasting && !next.ContainsKey(f.Key)) next[f.Key] = f;
                    }
                    before = next; all.RemoveAll(h => h.At < at - Kept - 10); if (all.Count > Most) all.RemoveRange(0, all.Count - Most);
                }
            }
            internal List<Happening> Get() { lock (all) return all.ToList(); }
        }

        // ---- a picture of the hour that stands still
        internal sealed class Past
        {
            internal double Now, First; internal DateTime Taken; internal List<Lane> Lanes; internal List<string> Missing; internal List<Happening> Events;
            /// taken: the time of day, in UTC, that belongs to now. A reading this PC never gave is only named.
            internal static Past Make(double now, DateTime taken, IEnumerable<Lane> lanes, IEnumerable<Happening> noted, IEnumerable<History.Mark> marks)
            {
                var all = lanes.ToList(); var p = new Past { Now = now, Taken = taken, Lanes = all.Where(l => l.Runs.Count > 0).ToList(), Missing = all.Where(l => l.Runs.Count == 0).Select(l => l.Name).ToList() };
                p.First = p.Lanes.Count == 0 ? now : p.Lanes.Min(l => l.Runs[0].First.At);
                p.Events = noted.Concat(Checks(marks)).Concat(Unread(p.Lanes, now)).Concat(p.Lanes.SelectMany(l => Sensors(l))).Where(h => h.To >= p.First && h.At <= now).OrderBy(h => h.At).ToList();
                return p;
            }
            /// The parts of one effect check lie seconds apart and are one event.
            static List<Happening> Checks(IEnumerable<History.Mark> marks)
            {
                var l = new List<Happening>();
                foreach (var m in marks.OrderBy(m => m.From))
                {
                    int comma = m.Label.IndexOf(','), colon = m.Label.IndexOf(": ", StringComparison.Ordinal); string text = comma > 0 && colon > comma ? m.Label.Substring(0, comma) + m.Label.Substring(colon) : m.Label;
                    if (l.Count > 0 && l[l.Count - 1] is var last && last.Text == text && m.From - last.To < 5) last.To = Math.Max(last.To, m.To); else l.Add(new Happening { At = m.From, To = m.To, Text = text });
                }
                return l;
            }
            /// Times without any reading at all, such as sleep.
            static List<Happening> Unread(List<Lane> lanes, double now)
            {
                var l = new List<Happening>(); double read = double.NaN;
                void Gap(double to) { if (to - read > 15) l.Add(new Happening { At = read, To = to, Text = $"No readings for {Long(to - read)}. The PC may have been asleep" }); }
                foreach (var r in lanes.SelectMany(x => x.Runs).OrderBy(r => r.First.From)) { Gap(r.First.From); read = double.IsNaN(read) ? r.Last.At : Math.Max(read, r.Last.At); }
                Gap(now); return l;
            }
            static IEnumerable<Happening> Sensors(Lane lane)
            {
                for (int i = 1; i < lane.Runs.Count; i++)
                    if (lane.Runs[i - 1].Source is { } old && lane.Runs[i].Source is { } now && old != now) yield return new Happening { At = lane.Runs[i].First.At, To = lane.Runs[i].First.At, Text = $"{lane.Name} now comes from {now}, before from {old}" };
            }
            internal string Clock(double at) => Taken.AddSeconds(at - Now + .5).ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            /// The same as the graphs, in words: one line for each step of the clock, and one for each event. The newest comes first.
            internal List<Line> Table(double from, double to, double step)
            {
                var times = new List<(double At, string Event)>(); double late = Taken.ToLocalTime().TimeOfDay.TotalSeconds % step;
                for (double t = Now - late; t >= Math.Max(from, First); t -= step) if (t <= to) times.Add((t, null));
                foreach (var g in Events.Where(h => h.To >= from && h.At <= to).GroupBy(h => Math.Max(h.At, First))) times.Add((g.Key, string.Join(". ", g.Select(h => h.Text))));
                return times.OrderByDescending(x => x.At).Select(x =>
                {
                    var found = Lanes.Select(l => l.At(x.At)).ToList(); var known = found.Where(f => f.Any).ToList(); double age = known.Select(f => f.Age).DefaultIfEmpty(0).Max();
                    string kind = known.Count == 0 ? "no reading" : known.Any(f => f.Mean) ? "average" : "reading"; if (age >= 1.5) kind += $", up to {age:0} s old";
                    return new Line { At = x.At, Clock = Clock(x.At), Event = x.Event, Kind = kind, Cells = found.Select((f, i) => f.Any ? Lanes[i].Say(f.Value) : "–").ToArray() };
                }).ToList();
            }
        }
        /// Kind: whether the values are single readings or averages, and how old the oldest of them was.
        internal sealed class Line { internal double At; internal string Clock, Event, Kind; internal string[] Cells; }

        // ---- what changed?
        internal enum Outcome { Nothing, TooFew, OtherSensor, Same, Unsure, Different }
        internal sealed class Row
        {
            internal Lane Lane; internal Part Before, During; internal Outcome Outcome; internal double Difference;
            string By => $"{Math.Abs(Difference).ToString(Lane.Unit == " W" ? "0.0" : "0")}{(Lane.Unit == "%" ? " points" : Lane.Unit)} {(Difference > 0 ? "higher" : "lower")}";
            internal string Text => Outcome switch
            {
                Outcome.Nothing => "No reading to compare", Outcome.TooFew => "Too few readings to compare", Outcome.OtherSensor => "Not compared: another sensor", Outcome.Same => "About the same",
                Outcome.Unsure => By + ", but it often varies this much", _ => By
            };
        }
        internal sealed class Comparison
        {
            internal double Start, From, To; internal string Problem; internal List<Row> Rows = new(); internal List<Happening> During = new(), Earlier = new();
            /// The clear differences in one sentence.
            internal string Summary
            {
                get { var l = Rows.Where(r => r.Outcome == Outcome.Different).Select(r => r.Lane.Name + " " + r.Text).ToList(); return l.Count == 0 ? "No clear difference." : string.Join(", ", l) + "."; }
            }
        }
        /// The time between two moments against the same length of time just before it.
        internal static Comparison Compare(Past p, double a, double b)
        {
            var c = new Comparison { From = Math.Min(a, b), To = Math.Max(a, b) }; double length = c.To - c.From; c.Start = c.From - length;
            if (length < 3) { c.Problem = "The two moments are too close together. Pin them at least 3 seconds apart."; return c; }
            if (c.From - p.First < 1) { c.Problem = "Nothing was recorded just before this time, so there is nothing to compare it with."; return c; }
            foreach (var lane in p.Lanes)
            {
                var row = new Row { Lane = lane, Before = lane.Between(c.Start, c.From), During = lane.Between(c.From, c.To) }; c.Rows.Add(row); row.Difference = row.During.Mean - row.Before.Mean;
                double size = Math.Abs(row.Difference); row.Outcome = row.Before.Count == 0 || row.During.Count == 0 ? Outcome.Nothing
                    : row.Before.Sources.Union(row.During.Sources).Count() > 1 ? Outcome.OtherSensor
                    : Math.Min(row.Before.Count, row.During.Count) < 3 || Math.Min(row.Before.Seconds, row.During.Seconds) < length / 2 ? Outcome.TooFew
                    : size < lane.Least ? Outcome.Same : size < Math.Max(row.Before.Spread, row.During.Spread) ? Outcome.Unsure : Outcome.Different;
            }
            c.During = p.Events.Where(h => h.To >= c.From && h.At <= c.To).ToList(); c.Earlier = p.Events.Where(h => h.To >= c.Start && h.To < c.From).ToList();
            return c;
        }

        // ---- where the person is
        /// Live follows the readings. Moving the time cursor stops that: the picture stands still until Resume.
        internal sealed class Session
        {
            internal Past Past { get; private set; } internal bool Live { get; private set; } = true;
            internal double At { get; private set; } internal double? A { get; private set; } internal double? B { get; private set; }
            internal double Shown { get; private set; } = 600; internal double End { get; private set; } internal double Start => End - Shown;      // the part of the hour that is in view
            /// A new picture. It is refused while an earlier moment is being looked at.
            internal bool Feed(Past p)
            {
                if (!Live) return false; Past = p; At = p.Now; if (A < p.Now - Kept - 10) A = null; if (B < p.Now - Kept - 10) B = null; Follow(); return true;
            }
            internal void Resume(Past p) { Live = true; Feed(p); }
            internal void Move(double to) { if (Past == null) return; Live = false; At = Inside(to); Follow(); }
            /// To the next event, or with -1 to the one before. False: there is none.
            internal bool Step(int way)
            {
                if (Past == null) return false; var all = Past.Events.Select(h => Inside(h.At)).ToList(); int i = way > 0 ? all.FindIndex(t => t > At + Near) : all.FindLastIndex(t => t < At - Near);
                if (i < 0) return false; Move(all[i]); return true;
            }
            const double Near = .02;      // closer than this it is the same moment
            /// The events at the cursor. One reading can find several, such as a release that ends a profile and two limits.
            internal List<Happening> Here => Past == null ? new() : Past.Events.Where(h => Math.Abs(Inside(h.At) - At) <= Near).ToList();
            /// How many different moments the events have: so often a step from one to the next leads somewhere.
            internal int Moments { get { int n = 0; double last = double.NegativeInfinity; if (Past != null) foreach (var h in Past.Events) { double t = Inside(h.At); if (t > last + Near) { n++; last = t; } } return n; } }
            internal void PinA() { if (Past != null) A = At; }
            internal void PinB() { if (Past != null) B = At; }
            internal void Unpin() { A = B = null; }
            internal void Between(double from, double to) { if (Past == null) return; A = Inside(from); Move(to); B = At; }
            /// The last minutes up to the cursor.
            internal void UpToHere(double seconds) { if (Past == null) return; A = Inside(At - seconds); B = At; }
            internal void Zoom(double seconds) { Shown = seconds; if (Past != null) Follow(); }
            double Inside(double t) => Math.Max(Past.First, Math.Min(Past.Now, t));
            // The view moves only when the cursor would leave it, so nothing slides away under the pointer.
            void Follow() { if (Live || End > Past.Now) End = Past.Now; if (At > End || At < Start) End = Math.Min(Past.Now, At + Shown / 2); }
        }

        internal static string Long(double seconds) => seconds < 100 ? $"{seconds:0} s" : seconds < 5400 ? $"{Math.Round(seconds / 60, 1):0.#} min" : $"{Math.Round(seconds / 3600, 1):0.#} h";
        internal static string Ago(double seconds) => (seconds < 100 ? $"{seconds:0} s" : seconds < 5400 ? $"{seconds / 60:0} min" : Long(seconds)) + " ago";
        /// A value with all that belongs to it.
        internal static string Full(Lane l, Found f) => f.Any ? l.Say(f.Value) + (About(f) is { Length: > 0 } about ? " (" + about + ")" : "") : "no reading";
        /// How old a reading was at the instant, whether it is an average, and where it came from.
        internal static string About(Found f)
        {
            if (!f.Any) return "no reading"; var l = new List<string>(); if (f.Mean) l.Add($"{Math.Max(1, f.Length):0} s average"); if (f.Age >= 1.5) l.Add($"{f.Age:0} s old"); if (f.Source != null) l.Add(f.Source);
            return string.Join(", ", l);
        }
    }
}
