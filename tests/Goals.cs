// Goals: the preview against described situations, and then one goal after another on the power plan of this PC, put back each time.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace PerfLimiter.Tests
{
    // A power plan as it could be, with what a release would leave in it. Nothing of Windows is asked.
    internal sealed class DescribedPlan
    {
        readonly Dictionary<string, int> now = new(), later = new();
        static string Key(Guid s, bool ac) => s + (ac ? "/ac" : "/dc");
        internal DescribedPlan Put(Guid s, int ac, int dc) { now[Key(s, true)] = ac; now[Key(s, false)] = dc; return this; }
        internal DescribedPlan Was(Guid s, int ac, int dc) { later[Key(s, true)] = ac; later[Key(s, false)] = dc; return this; }
        internal int? Read(Guid s, bool ac) => now.ContainsKey(Key(s, ac)) ? now[Key(s, ac)] : (int?)null;
        internal int? Later(Guid s, bool ac) => later.ContainsKey(Key(s, ac)) ? later[Key(s, ac)] : Read(s, ac);
        /// Carries out what PowerPlan.Set does with these wishes, by the rule in its own words: asked for, or back to before, and the minimum not above the maximum.
        internal DescribedPlan After(IReadOnlyList<Want> wants)
        {
            var next = new DescribedPlan(); foreach (string k in now.Keys) { next.now[k] = later.ContainsKey(k) ? later[k] : now[k]; next.later[k] = next.now[k]; }
            foreach (var w in wants) foreach (bool ac in w.Sides) if (next.now.ContainsKey(Key(w.Setting, ac))) next.now[Key(w.Setting, ac)] = w.Value;
            foreach (var w in wants) foreach (bool ac in w.Sides) if (w.Setting == PowerPlan.MaxState && next.now[Key(PowerPlan.MinState, ac)] > w.Value) next.now[Key(PowerPlan.MinState, ac)] = w.Value;
            return next;
        }
        internal static DescribedPlan Usual() => new DescribedPlan().Put(PowerPlan.Boost, 2, 1).Put(PowerPlan.MaxState, 100, 100).Put(PowerPlan.MinState, 5, 5).Put(PowerPlan.Preference, 33, 50);
    }

    internal static class GoalChecks
    {
        static readonly DateTime Noon = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Local);
        static Situation On(DescribedPlan p) => new Situation { Now = Noon, Mains = true, Read = p.Read, Later = p.Later };
        static Goal Preset(string id) => Goals.All("").Find(g => g.Id == id);
        static string Say(IEnumerable<Step> steps) => string.Join(" / ", steps.Select(x => x.ToString()));
        static string Say(IEnumerable<string> lines) => string.Join(" / ", lines);
        static string T(int hour, int minute) => Noon.Date.AddHours(hour).AddMinutes(minute).ToString("t");
        static string Point(string s) => s.Replace(',', '.');

        internal static void Run() { Saving(); Times(); Previews(); Merging(); Battery(); Releases(); }

        static void Saving()
        {
            Checks.Is(Goals.All("").Select(g => g.Name).SequenceEqual(new[] { "Local AI", "Build", "Gaming", "Quiet", "Video export", "Battery deadline" }) && Goals.Presets.All(g => Goal.Parse(g.Line)?.Line == g.Line), "goals: six come with the app, and each can be saved and read back");
            var mine = Preset("quiet"); mine.Name = Goals.CleanName("  My | quiet;\n one "); mine.CpuMax = 80; mine.Awake = false; mine.At = 1110; string saved = Goals.Keep("", mine);
            Checks.Is(mine.Name == "My quiet one" && Goals.All(saved).Count == 6 && Goals.All(saved).Find(g => g.Id == "quiet").Line == mine.Line && Goals.All(Goals.Drop(saved, "quiet")).Find(g => g.Id == "quiet").Name == "Quiet", "goals: an edited one takes its own place, and the original comes back when it is dropped", saved);
            var twin = Goals.Duplicate(saved, mine); string two = Goals.Keep(saved, twin); var third = Goals.Duplicate(two, mine);
            Checks.Is(twin.Id == "own-1" && twin.Name == "My quiet one copy" && third.Id == "own-2" && third.Name == "My quiet one copy 2" && Goals.All(two).Count == 7 && twin.CpuMax == 80 && mine.Id == "quiet", "goals: a duplicate is one more, under a name of its own", twin.Name + ", " + third.Name);
            string odd = "2;ai;ai;From a newer version;x|" + saved + "|junk"; Checks.Is(Goals.Saved(odd).Count == 1 && Goals.Keep(odd, twin) == odd + "|" + twin.Line && Goals.Drop(odd, "quiet") == "2;ai;ai;From a newer version;x|junk", "goals: what this version can’t read is ignored and kept");
            // Each of these is a readable line with one thing wrong.
            Checks.Is(Goal.Parse("1;quiet;quiet;Q;;0;60;;0;60;-1;10") is { Boost: 0, Preference: 60, CpuMax: null, Awake: null, Minutes: 60 }, "a saved goal: what is empty is left unchanged");
            foreach (string bad in new[] { "", "1", "1;quiet;quiet;;;0;60;;0;60;-1;10", "1;quiet;quiet;Q;5;0;60;;0;60;-1;10", "1;quiet;quiet;Q;;3;60;;0;60;-1;10", "1;quiet;quiet;Q;;0;101;;0;60;-1;10", "1;quiet;quiet;Q;;0;60;3;0;60;-1;10", "1;quiet;quiet;Q;;0;60;;5;60;-1;10", "1;quiet;quiet;Q;;0;60;;0;99999;-1;10", "1;quiet;quiet;Q;;0;60;;0;60;-2;10", "1;quiet;quiet;Q;;0;60;;0;60;-1;90", "1;QUIET;quiet;Q;;0;60;;0;60;-1;10", "1;quiet;none;Q;;0;60;;0;60;-1;10", "1;quiet;quiet; Q;;0;60;;0;60;-1;10" })
                Checks.Is(Goal.Parse(bad) == null, "a damaged goal is ignored: \"" + bad + "\"");
            string full = ""; for (int i = 0; i < Goals.Most; i++) full = Goals.Keep(full, Goals.Duplicate(full, mine)); Checks.Is(Goals.Saved(full).Count == Goals.Most && Goals.Keep(full, Goals.Duplicate(full, mine)) == full && Goals.All(full).Count == Goals.Most + 6, "goals: the list has an end, and a full one is left as it is");
        }
        static void Times()
        {
            Checks.Is(Goals.Time("18:30") == 1110 && Goals.Time(" 18.30 ") == 1110 && Goals.Time("6:30 PM") == 1110 && Goals.Time("6 pm") == 1080 && Goals.Time("12 am") == 0 && Goals.Time("12:05 pm") == 725 && Goals.Time("0:00") == 0, "goal time: with a colon or a point, and with am or pm");
            Checks.Is(new[] { "", "18", "24:00", "7:60", "13 pm", "0 am", "7:5", "noon", "-1:00", null }.All(x => Goals.Time(x) == null), "goal time: anything unclear is refused");
            var g = Preset("quiet"); Checks.Is(Goals.EndOf(g, Noon) == Noon.AddHours(1), "goal time: so many minutes from now"); g.At = 1110; g.Minutes = 0; var today = Goals.EndOf(g, Noon); g.At = 720; var next = Goals.EndOf(g, Noon); g.At = Goal.Untimed;
            Checks.Is(today == Noon.Date.AddHours(18.5) && next == Noon.AddDays(1) && Goals.EndOf(g, Noon) == null && Goals.Clock(next.Value, Noon) == T(12, 0) + " tomorrow", "goal time: a time of the day is the next one, and none is no end");
            // A PC that writes half past six in the evening as "6:30", without saying which half of the day.
            var evening = Noon.Date.AddHours(18.5); Checks.Is(Goals.Plain(evening, "6:30", true) == "18:30" && Goals.Plain(evening, "6:30", false) == "18:30" && Goals.Plain(evening, "6:30 PM", true) == "6:30 PM" && Goals.Plain(Noon.Date.AddHours(6.5), "6:30", true) == "6:30" && Goals.Plain(evening, "18 h 30", true) == "18:30" && Goals.Plain(evening, "18 h 30", false) == "18 h 30" && Goals.Time(Goals.Typed(evening)) == 1110, "goal time: what is shown is never read back as another time");
        }
        static void Previews()
        {
            var s = On(DescribedPlan.Usual()); var quiet = Plan.Make(Preset("quiet"), s);
            Checks.Is(Say(quiet.Steps) == "Processor boost, plugged in: aggressive → off / Processor boost, on battery: on → off / Energy preference, plugged in: 33 → 60 / Energy preference, on battery: 50 → 60" && quiet.Blocked == null && quiet.Ends == Noon.AddHours(1) && quiet.Conflicts.Count == 0, "preview: the exact changes, from and to", Say(quiet.Steps));
            Checks.Is(quiet.Stops[0].Contains(T(13, 0)) && quiet.Tradeoffs.Any(x => x.StartsWith("Processor boost off")) && quiet.Stays[0] == "Left unchanged: maximum processor state, keep awake.", "preview: when it ends, what it costs and what is left unchanged", quiet.Stays[0]);

            var saver = Preset("quiet"); saver.CpuMax = 40; saver.Boost = null; saver.Preference = null; var low = Plan.Make(saver, On(DescribedPlan.Usual().Put(PowerPlan.MinState, 50, 5)));
            Checks.Is(Say(low.Steps) == "Maximum processor state: 100% → 40% / Minimum processor state, plugged in: 50% → 40%", "preview: a minimum above the new maximum goes down with it, and is shown", Say(low.Steps));

            var ai = Plan.Make(Preset("ai"), s); Checks.Is(Say(ai.Steps) == "Processor boost, plugged in: aggressive → on / Energy preference, plugged in: 33 → 20 / Keep the PC awake: off → on, until the goal ends" && ai.Wants.All(w => w.PluggedInOnly) && ai.Stops[0].StartsWith("When you stop it"), "preview: a plugged-in goal leaves the battery values alone", Say(ai.Steps));
            // The words follow the change, not the value: from aggressive to on is less boost, and what stays costs nothing.
            Checks.Is(Say(ai.Tradeoffs) == "Less boost while plugged in: short tasks take longer. Usually less heat and less noise. / A lower energy preference while plugged in: the processor speeds up sooner and uses more power. / The PC doesn’t go to sleep by itself. The screen may still turn off.", "preview: a step down from aggressive to on is no extra heat", Say(ai.Tradeoffs));
            var mixed = Preset("build"); var up = Plan.Make(mixed, On(DescribedPlan.Usual().Put(PowerPlan.Boost, 0, 0))); Checks.Is(up.Tradeoffs[0].StartsWith("More boost while plugged in: more heat") && !Say(Plan.Make(mixed, s).Tradeoffs).Contains("oost") && Say(quiet.Tradeoffs) == "Processor boost off: short tasks take longer. Usually less heat and less noise. / A higher energy preference: the processor speeds up later.", "preview: more boost costs heat, the same boost nothing, and 60 is only a higher preference", Say(up.Tradeoffs) + " | " + Say(quiet.Tradeoffs));
            Checks.Is(quiet.Short == "4 changes, until " + T(13, 0) + "." && ai.Short == "3 changes, until you stop it.", "preview: a few words for the place next to the button", quiet.Short);
            s.Mains = false; Checks.Is(Plan.Make(Preset("ai"), s).Conflicts.Any(x => x.Contains("only while it is plugged in")) && Plan.Make(Preset("ai"), s).Key != ai.Key, "preview: on battery it says that nothing applies yet, and it is another plan");

            var none = new Goal { Id = "own-1", Kind = "quiet", Name = "Nothing" }; Checks.Is(Plan.Make(none, s).Blocked.StartsWith("Nothing would change") && Plan.Make(none, s).Steps.Count == 0, "preview: with everything left unchanged there is nothing to start");
            var bare = On(new DescribedPlan()); Checks.Is(Plan.Make(Preset("quiet"), bare).Blocked.Contains("none of these processor settings") && Plan.Make(Preset("ai"), bare).Blocked == null && Plan.Make(Preset("ai"), bare).Wants.Count == 0 && Plan.Make(Preset("ai"), bare).Conflicts.Count(x => x.Contains("left out")) == 2, "preview: settings this power plan doesn’t have are left out by name");
            var open = Preset("quiet"); open.At = Goal.Unfinished; Checks.Is(Plan.Make(open, On(DescribedPlan.Usual())).Blocked.StartsWith("Type the time"), "preview: an unfinished time can’t be started"); open.At = Goal.Untimed; open.Name = ""; Checks.Is(Plan.Make(open, On(DescribedPlan.Usual())).Blocked.Contains("name"), "preview: nor a goal without a name");
            s.Pending.Add("x"); Checks.Is(Plan.Make(Preset("ai"), s).Blocked.Contains("not put back yet"), "preview: a pending restore comes first");

            var busy = On(DescribedPlan.Usual()); busy.Apps.Add(new AppLimit { Name = "Blender", Percent = 30, Kept = true }); busy.GpuMilliwatts = 200000; var game = Preset("gaming"); game.CpuMax = 90; var held = Plan.Make(game, busy);
            Checks.Is(held.Conflicts.Any(x => x.Contains("Blender 30%")) && held.Conflicts.Any(x => x.Contains("200 W")) && held.Conflicts.Any(x => x.Contains("no room")) && Plan.Make(Preset("quiet"), busy).Conflicts.Count == 0 && Plan.Make(Preset("quiet"), busy).Stays.Any(x => x.Contains("Blender 30%")), "preview: limits that work against the goal are named", Say(held.Conflicts));

            // The same facts give the same plan, whatever minute it is; and nothing done to the goal afterwards reaches it.
            var source = Preset("quiet"); var one = Plan.Make(source, On(DescribedPlan.Usual())); var later = On(DescribedPlan.Usual()); later.Now = Noon.AddMinutes(7); source.Boost = 2; one.Goal.Boost = 1;
            Checks.Is(one.Key == Plan.Make(Preset("quiet"), later).Key && one.Goal.Boost == 0 && one.Key != Plan.Make(source, later).Key && one.Key != Plan.Make(Preset("quiet"), On(DescribedPlan.Usual().Put(PowerPlan.Boost, 0, 1))).Key, "preview: the same facts make the same plan, and it can’t be changed afterwards");
            var clock = Preset("quiet"); clock.At = 725; clock.Minutes = 0; Checks.Is(Plan.Make(clock, On(DescribedPlan.Usual())).Key != Plan.Make(clock, later).Key, "preview: a time of the day that has just passed makes it another plan");
        }
        // The goal over what is on already. What is shown has to be what the plan has afterwards.
        static void Merging()
        {
            // Power saving is on: boost off, 60%, preference 90. The values before it are the usual ones.
            var plan = new DescribedPlan().Put(PowerPlan.Boost, 0, 0).Was(PowerPlan.Boost, 2, 1).Put(PowerPlan.MaxState, 60, 60).Was(PowerPlan.MaxState, 100, 100).Put(PowerPlan.MinState, 5, 5).Put(PowerPlan.Preference, 90, 90).Was(PowerPlan.Preference, 33, 50);
            var s = On(plan); s.Under = "the profile Power saving"; s.UnderWants = Profile.Find("saver").Wants(); var g = Preset("gaming"); var p = Plan.Make(g, s);
            Checks.Is(Say(p.Steps) == "Processor boost, plugged in: off → aggressive / Energy preference, plugged in: 90 → 0" && p.Conflicts.Any(x => x.StartsWith("The profile Power saving is on.") && x.EndsWith("the profile Power saving is back.")), "a goal over a profile: what it leaves unchanged stays as the profile has it", Say(p.Steps));
            Checks.Is(p.Conflicts.Any(x => x == "Boost usually has no room here: the profile Power saving keeps the maximum state at 60%.") && Plan.Make(g, On(DescribedPlan.Usual().Put(PowerPlan.MaxState, 99, 100))).Conflicts.Any(x => x.Contains("this Windows power plan keeps the maximum state at 99%")) && !Plan.Make(g, On(DescribedPlan.Usual())).Conflicts.Any(x => x.Contains("no room")) && !Plan.Make(Preset("quiet"), s).Conflicts.Any(x => x.Contains("no room")), "a goal over a profile: a maximum state from there that leaves boost no room is named", Say(p.Conflicts));
            var after = plan.After(p.Wants); Checks.Is(after.Read(PowerPlan.Boost, true) == 2 && after.Read(PowerPlan.Boost, false) == 0 && after.Read(PowerPlan.MaxState, true) == 60 && after.Read(PowerPlan.Preference, true) == 0 && after.Read(PowerPlan.Preference, false) == 90, "a goal over a profile: the values that are asked for are exactly those", string.Join(", ", p.Wants.Select(w => PowerPlan.NameOf(w.Setting) + (w.PluggedInOnly ? " ac " : w.BatteryOnly ? " dc " : " ") + w.Value)));

            // Now the goal is on. Stopping it leads back to Power saving, not to the values of Windows. Another goal takes its place, not one on top of it.
            var on = new DescribedPlan().Put(PowerPlan.Boost, 2, 0).Was(PowerPlan.Boost, 2, 1).Put(PowerPlan.MaxState, 60, 60).Was(PowerPlan.MaxState, 100, 100).Put(PowerPlan.MinState, 5, 5).Put(PowerPlan.Preference, 0, 90).Was(PowerPlan.Preference, 33, 50);
            var r = On(on); r.Under = "the profile Power saving"; r.UnderWants = Profile.Find("saver").Wants(); r.Running = "Gaming"; r.RunningEnds = Noon.AddHours(4); var stop = GivenBack.Goal(r);
            Checks.Is(Say(stop.Back) == "Processor boost, plugged in: aggressive → off / Energy preference, plugged in: 0 → 90" && stop.Stays[0] == "The profile Power saving is on again.", "stopping it gives back only what it changed", Say(stop.Back));
            var swap = Plan.Make(Preset("battery"), r); Checks.Is(Say(swap.Steps).StartsWith("Processor boost, plugged in: aggressive → off / Energy preference, plugged in: 0 → 90 / Goal: Gaming") && swap.Conflicts[0].Contains("“Gaming” is on"), "another goal: the one that is on ends first, and the preview shows that too", Say(swap.Steps));
            var twice = Plan.Make(Preset("gaming"), r); r.Now = Noon.AddMinutes(5); var anew = Plan.Make(Preset("gaming"), r); r.Now = Noon;
            Checks.Is(twice.Blocked == "This goal is already on, exactly like this." && !twice.Conflicts.Any(x => x.Contains("anew")) && anew.Blocked == null && anew.Conflicts[0].Contains("starts its time anew") && anew.Conflicts.Any(x => x.StartsWith("The profile Power saving waits")), "the same goal once more: nothing to start, or its time anew", twice.Blocked + " " + Say(anew.Conflicts));
            foreach (string id in new[] { "ai", "build", "gaming", "quiet", "export", "battery" })
            {
                var each = Plan.Make(Preset(id), r); var then = On(on.After(each.Wants)); var target = new List<string>();
                foreach (var what in new[] { PowerPlan.Boost, PowerPlan.MaxState, PowerPlan.MinState, PowerPlan.Preference }) foreach (bool ac in new[] { true, false }) if (on.Read(what, ac) != then.Read(what, ac)) target.Add(what + "" + ac);
                Checks.Is(target.Count == each.Steps.Where(x => x.What != "Goal" && x.What != "Keep the PC awake").Sum(x => x.What.Contains(",") ? 1 : 2), "preview and power plan agree on what " + id + " changes", target.Count + ": " + Say(each.Steps));
            }

            // Somebody else chose another value meanwhile: a release leaves it.
            var changed = On(new DescribedPlan().Put(PowerPlan.Boost, 1, 0).Was(PowerPlan.Boost, 1, 1)); Checks.Is(Say(GivenBack.All(changed).Back) == "Processor boost, on battery: off → on", "a value somebody else chose since is not on the list of what goes back", Say(GivenBack.All(changed).Back));
        }
        static BatteryState Pack(double watts, DateTime taken, bool plugged = false) => new BatteryState { Percent = 60, Watts = watts, Remaining = 38200, Full = 50000, Design = 55000, Count = 1, PluggedIn = plugged, Discharging = !plugged, Taken = taken };
        static Use Using(params double[] minutes) { var d = new Discharge(); int n = 0; foreach (double w in minutes) for (int i = 0; i < 12; i++) d.Add(Pack(-w, Noon.AddSeconds(5 * n++))); return d.Mean(); }
        static void Battery()
        {
            var d = new Discharge(); d.Add(Pack(-10, Noon)); d.Add(Pack(-10, Noon)); d.Add(Pack(-20, Noon.AddSeconds(5))); Checks.Is(d.Mean() == null, "recent use: a few seconds are not enough");
            for (int i = 2; i < 13; i++) d.Add(Pack(i % 2 == 0 ? -10 : -20, Noon.AddSeconds(5 * i))); var u = d.Mean(); Checks.Is(u != null && u.Seconds == 60 && u.Watts > 14 && u.Watts < 16 && double.IsNaN(u.Low), "recent use: the mean, each answer of the battery counted once", u?.Watts.ToString("0.0"));
            d.Add(Pack(double.NaN, Noon.AddSeconds(65))); bool kept = d.Mean() != null; d.Add(Pack(-10, Noon.AddMinutes(8))); bool slept = d.Mean() == null; for (int i = 1; i < 12; i++) d.Add(Pack(-10, Noon.AddMinutes(8).AddSeconds(5 * i))); bool again = d.Mean() != null; d.Add(Pack(-10, Noon.AddMinutes(9), true));
            Checks.Is(kept && slept && again && d.Mean() == null, "recent use: starts anew after sleep and after the charger, not after one missing answer");
            for (int i = 0; i < 400; i++) d.Add(Pack(-10, Noon.AddHours(2).AddSeconds(5 * i))); Checks.Is(d.Mean().Seconds <= Discharge.Window * 60, "recent use: ten minutes and no more", d.Mean().Seconds);

            // (38.2 Wh - 10% of 50 Wh) / 2 h = 16.6 W
            var b = Budget.Make(Pack(-10, Noon), 10, Noon, Noon.AddHours(2), Using(12, 13, 14)); Checks.Is(Math.Abs(b.Watts - 16.6) < 1e-9 && b.Reserve == 5 && b.Hours == 2, "battery deadline: (energy left - reserve) / hours", b.Sum);
            Checks.Is(Point(b.Sum) == "38.2 Wh left. less 5.0 Wh in reserve. over 2.0 h: 16.6 W on average for the whole PC." && Point(b.Recent) == "Recent use: 13.0 W on average over 3 minutes. 12.0 to 14.0 W from minute to minute.", "battery deadline: the numbers are said with what they stand for", b.Recent);
            string Verdict(params double[] minutes) => Budget.Make(Pack(-10, Noon), 10, Noon, Noon.AddHours(2), Using(minutes)).Verdict;
            Checks.Is(Verdict(12, 13, 14) == "At the recent use the battery reaches the deadline." && Verdict(14, 16, 19).StartsWith("Too close to say") && Point(Verdict(24, 25, 26)) == "The recent use is 8.4 W more than that. Going on like this. the reserve is reached at about " + T(13, 19) + ".", "battery deadline: enough, too close, or how much too much", Verdict(24, 25, 26));
            Checks.Is(Budget.Make(Pack(-10, Noon), 50, Noon, Noon.AddHours(2), null).Verdict.StartsWith("Without a recent use") && Budget.Make(new BatteryState { Remaining = 4000, Full = 50000 }, 10, Noon, Noon.AddHours(2), Using(10)).Verdict.Contains("already down to the reserve"), "battery deadline: without a use, and below the reserve");
            Checks.Is(Budget.Make(null, 10, Noon, Noon.AddHours(2), null) == null && Budget.Make(new BatteryState { Percent = 60 }, 10, Noon, Noon.AddHours(2), null) == null && Budget.Make(Pack(-10, Noon), 10, Noon, null, null) == null && Budget.Make(Pack(-10, Noon), 10, Noon, Noon, null) == null, "battery deadline: no number without a battery, without Wh or without a time");

            // Half over: the deadline that is on keeps its own end and its own reserve, whatever a new start would do. (15 Wh - 10 Wh) / 0.5 h = 10 W
            var half = On(DescribedPlan.Usual()); half.Now = Noon.AddMinutes(90); half.Mains = false; half.Battery = new BatteryState { Remaining = 15000, Full = 50000 }; half.Use = Using(8, 8, 8); half.Running = "Battery deadline"; half.RunningEnds = Noon.AddHours(2); half.RunningReserve = 20; var rest = half.RunningBudget;
            Checks.Is(rest != null && Math.Abs(rest.Watts - 10) < 1e-9 && Point(rest.Sum) == "15.0 Wh left. less 10.0 Wh in reserve. over 30 min: 10.0 W on average for the whole PC." && rest.Verdict == "At the recent use the battery reaches the deadline." && Math.Abs(Plan.Make(Preset("battery"), half).Budget.Watts - 5) < 1e-9, "battery deadline: one that is on counts to its own end", rest?.Sum);
            half.RunningOver = true; bool ended = half.RunningBudget == null; half.RunningOver = false; half.RunningReserve = null; Checks.Is(ended && half.RunningBudget == null, "battery deadline: no budget for one that is over, or for another goal");

            var s = On(DescribedPlan.Usual()); s.Mains = false; s.Battery = Pack(-20, Noon); s.Use = Using(20, 20, 20); s.GpuMilliwatts = 200000; s.Awake = true; var plan = Plan.Make(Preset("battery"), s);
            Checks.Is(plan.Budget != null && plan.Wants.All(w => w.BatteryOnly) && plan.Steps.All(x => !x.What.Contains("GPU") && !x.What.Contains("raphics")) && !plan.Steps.Any(x => x.To.Contains("W")) && plan.Conflicts.Any(x => x.Contains("kept awake")), "battery deadline: the budget becomes no setting, least of all one of the graphics card", Say(plan.Steps));
            var endless = Preset("battery"); endless.Minutes = 0; Checks.Is(Plan.Make(endless, s).Blocked.Contains("how long"), "battery deadline: without a time it can’t be started"); s.Battery = null; Checks.Is(Plan.Make(Preset("battery"), s).Blocked.Contains("no battery"), "battery deadline: nor without a battery"); Checks.Is(Plan.Make(Preset("quiet"), s).Budget == null, "battery deadline: other goals have no budget");
        }
        static void Releases()
        {
            var s = On(new DescribedPlan().Put(PowerPlan.Boost, 0, 0).Was(PowerPlan.Boost, 2, 2)); s.Running = "Quiet"; s.RunningAwake = true; s.Awake = true; s.AwakeEnds = Noon.AddHours(1); s.Apps.Add(new AppLimit { Name = "Blender", Percent = 30, Kept = true }); s.Apps.Add(new AppLimit { Name = "Game", Percent = 50 }); s.SavedRules = 2; s.Alerts = 1; s.GpuMilliwatts = 200000;
            var stop = GivenBack.Goal(s); Checks.Is(Say(stop.Back) == "Processor boost: off → aggressive / Keep the PC awake: on, until " + T(13, 0) + " → off" && stop.Stays.Any(x => x.Contains("Blender 30%, Game 50%")) && stop.Stays.Any(x => x.Contains("200 W")), "Stop this goal: its own changes go back, app limits and the GPU limit stay", Say(stop.Back) + " | " + Say(stop.Stays));
            s.UnderAwake = true; s.UnderAwakeEnds = Noon.AddHours(3); Checks.Is(Say(GivenBack.Goal(s).Back).EndsWith("on, until " + T(13, 0) + " → on, until " + T(15, 0)) && GivenBack.Goal(s).Stays.Any(x => x.StartsWith("The PC is still kept awake")), "Stop this goal: keeping awake from before goes on with its own time"); s.UnderAwakeEnds = Noon.AddMinutes(-1); Checks.Is(Say(GivenBack.Goal(s).Back).EndsWith("→ off"), "Stop this goal: unless that time is over");
            s.RunningAwake = false; s.AwakeEnds = null; Checks.Is(!Say(GivenBack.Goal(s).Back).Contains("awake") && GivenBack.Goal(s).Stays.Contains("The PC is still kept awake."), "Stop this goal: keeping awake stays when the goal didn’t ask for it");
            var apps = GivenBack.Apps(s); Checks.Is(Say(apps.Back) == "Blender: at most 30% CPU → no limit / Game: at most 50% CPU → no limit" && apps.Stays[0].Contains("the rule for Blender applies again") && apps.Stays.Any(x => x.Contains("“Quiet” goes on")) && apps.Stays.Any(x => x.Contains("still kept awake")) && apps.Stays.Any(x => x.Contains("200 W")), "Release: the saved rule, the goal, keep awake and the GPU limit stay", Say(apps.Stays));
            s.Under = "the profile Local AI"; s.StartsWith = "Local AI"; s.Fan = true; var all = GivenBack.All(s); string back = Say(all.Back);
            Checks.Is(back == "Goal “Quiet”: on → off / The profile Local AI: waiting for the goal to end → off / Processor boost: off → aggressive / Keep the PC awake: on, until released → off / Blender: at most 30% CPU → no limit / Game: at most 50% CPU → no limit / GPU power limit: 200 W → the limit from before / Fan that was set faster: faster → the setting from before / Profile for the next start: Local AI → none", "Release everything: every change goes back", back);
            s.RunningOver = true; string late = Say(GivenBack.All(s).Back); s.RunningOver = false; Checks.Is(late.StartsWith("The profile Local AI: waiting to be on again → off / ") && !late.Contains("Goal “Quiet”"), "Release everything: a goal that is over is not listed as on", late);
            Checks.Is(GivenBack.App(30, true, true) == "Release: at most 30% CPU → no limit. The saved rule stays, and applies again when the app is closed and opened. The memory alert stays. No other app and no goal changes." && GivenBack.App(50, false, false) == "Release: at most 50% CPU → no limit. No other app and no goal changes.", "Release of one app: what goes back and what stays");
            Checks.Is(all.Stays.Count == 2 && all.Stays[0].StartsWith("2 saved app rules stay saved") && all.Stays[1] == "One memory alert stays.", "Release everything: saved rules and alerts stay", Say(all.Stays)); s.GpuInstead = 220000; Checks.Is(!Say(GivenBack.All(s).Back).Contains("GPU") && GivenBack.All(s).Stays[0].Contains("220 W"), "Release everything: a GPU limit somebody else set stays");
            Checks.Is(Say(GivenBack.Owed(On(new DescribedPlan().Put(PowerPlan.Boost, 0, 0).Was(PowerPlan.Boost, 2, 2)))) == "Processor boost: off → aggressive" && GivenBack.Owed(On(DescribedPlan.Usual())).Count == 0, "a pending restore names what is still changed");
        }
    }

    // On the power plan of this PC, for some seconds. Every part ends with the plan as it was.
    internal static class GoalRuns
    {
        static readonly Guid[] Watched = { PowerPlan.MaxState, PowerPlan.MaxState1, PowerPlan.MinState, PowerPlan.MinState1, PowerPlan.Boost, PowerPlan.Preference, PowerPlan.Preference1 };
        static string All() { var s = PowerPlan.Active(); return s + " " + string.Join(",", Watched.Select(w => PowerPlan.Read(s, w, true) + "/" + PowerPlan.Read(s, w, false))); }
        static Goal Make(int? max, int? boost, bool? awake) => new Goal { Id = "own-9", Kind = "quiet", Name = "Checked goal", CpuMax = max, Boost = boost, Awake = awake };
        static string Begin(Engine e, Goal g) => e.StartGoal(Plan.Make(g, e.See()));

        internal static void Run()
        {
            // A settings file from before there were goals: read as it is, and nothing is added to it by reading or by a goal that runs.
            var old = new[] { "theme=dark", "profile=quiet", "profile.keep=1", "awake.minutes=60", "future=1", "app=40|0|C:\\x.exe" }; Data.Write("settings.txt", old);
            using (var e = new Engine()) { bool same = Data.Read("settings.txt").SequenceEqual(old); Checks.Is(same && e.MyGoals.Count == 6 && e.Settings["profile"] == "quiet" && e.AwakeMinutes == 60 && e.Settings.Rules.Count == 1 && e.Rules.Count == 1, "an older settings file loads unchanged, and has the six goals"); bool written = e.SaveGoal(Make(70, null, null)); bool held; using (new System.IO.FileStream(Data.File("settings.txt"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None)) held = e.SaveGoal(Make(75, null, null)); Checks.Is(written && !held && e.SaveGoal(Make(70, null, null)), "saving a goal says whether the settings file has it"); }
            var now = new Settings(); Checks.Is(Goals.Saved(now["goals"]).Single().Name == "Checked goal" && now["theme"] == "dark" && now.Is("future") && now.Rules.Count == 1, "a saved goal is one more line, and every other line stays"); Data.Delete("settings.txt");

            string before = All(); var scheme = PowerPlan.Active(); if (PowerPlan.Read(scheme, PowerPlan.MaxState, true) == null) { Checks.Info("SKIPPED: this machine's plan has no processor settings"); return; }
            int? Max() => PowerPlan.Read(scheme, PowerPlan.MaxState, true);
            using (var e = new Engine())
            {
                var told = new List<string>(); e.Told += (t, m, _) => told.Add(t + ": " + m);
                var g = Make(55, null, true); g.Minutes = 60; string bad = Begin(e, g);
                Checks.Is(bad == null && Max() == 55 && e.Running.Name == "Checked goal" && Awake.On && e.Changed && e.Guard.Alive && e.Settings["profile"] == "" && Ui.MainWindow.ChangedList(e)[0].StartsWith("Goal: Checked goal, until "), "a goal is set through the power plan, with its recovery process", bad ?? Ui.MainWindow.ChangedList(e)[0]);
                var foreseen = GivenBack.Goal(e.See()).Back.Count; e.GoalTick(DateTime.UtcNow.AddMinutes(59)); bool still = e.Running != null; e.GoalTick(DateTime.UtcNow.AddMinutes(61));
                Checks.Is(foreseen >= 2 && still && e.Running == null && All() == before && !Awake.On && !PowerPlan.Changed && !e.Guard.Alive && told.Count == 1 && told[0].Contains("is over"), "it ends when its time is over, everything is back, and that is said once", string.Join(" / ", told) + " " + (All() == before ? "" : All()));

                // Over a profile: only the goal's own part goes back.
                e.SetProfile(Profile.Find("saver")); string saver = All(); string gone = Begin(e, Make(80, null, null)); bool over = Max() == 80 && PowerPlan.Read(scheme, PowerPlan.Boost, true) is 0 or null; Checks.Is(gone == null && over && e.Settings["profile"] == "saver", "a goal over a profile changes its own part only, and the profile stays the remembered one", gone);
                Checks.Is(e.StopGoal() == null && All() == saver && e.Profile.Id == "saver" && e.Running == null && PowerPlan.Changed, "stopping it leaves the profile on", All() == saver ? null : All());
                Begin(e, Make(80, null, null)); Begin(e, Make(70, null, true)); Checks.Is(Max() == 70 && e.StopGoal() == null && All() == saver && !Awake.On, "one goal after another goes back to the profile before both");

                // The preview is what happens: every value that is announced, and no other.
                var plan = Plan.Make(Make(50, 0, null), e.See()); var saw = plan.Steps.Count(x => x.What.StartsWith("Maximum")); Checks.Is(e.StartGoal(plan) == null && saw > 0 && Max() == 50 && Plan.Make(Make(50, 0, null), e.See()).Steps.Count == 0, "after the start the same preview has nothing left to change"); Checks.Is(GivenBack.Goal(e.See()).Back.Count > 0 && e.StopGoal() == null && GivenBack.Goal(e.See()).Back.Count == 0 && All() == saver, "and after the stop nothing is left to give back");
                var stale = Plan.Make(Make(50, 0, null), e.See()); e.SetProfile(Profile.All[0]); string refused = e.StartGoal(stale); Checks.Is(refused?.Contains("changed since this preview") == true && e.Running == null && All() == before, "an old preview is refused, and nothing is changed", refused);

                // Other choices end the goal.
                Begin(e, Make(60, null, true)); Checks.Is(e.SetProfile(Profile.Find("quiet")) == null && e.Running == null && !Awake.On && e.Profile.Id == "quiet", "choosing a profile ends the goal"); Begin(e, Make(60, null, null)); Checks.Is(e.ReleaseAll() == null && e.Running == null && All() == before && e.Settings["profile"] == "" && !e.Guard.Alive, "Release everything ends goal and profile");
                Begin(e, Make(60, null, true)); using (var r = Checks.Start(Processes.OwnPath, "--restore")) r.WaitForExit(); for (int i = 0; i < 6; i++) e.Sample(); Checks.Is(e.Running == null && All() == before && !e.Changed && !Awake.On, "restored from outside: the goal is not shown as on any more");

                // Keeping awake from before goes on with the time it had.
                e.KeepAwakeFor(240); e.SetProfile(Profile.Find("ai")); var ends = Awake.Ends; Begin(e, Make(null, null, false)); bool slept = !Awake.On; e.StopGoal(); Checks.Is(slept && Awake.On && Awake.Ends == ends && ends != null, "a goal that lets the PC sleep gives keeping awake back with the time it had");
                Begin(e, Make(null, null, false)); e.KeepAwakeFor(60); slept = !Awake.On; e.StopGoal(); Checks.Is(slept && Awake.Ends > DateTime.UtcNow.AddMinutes(58) && Awake.Ends < DateTime.UtcNow.AddMinutes(61), "a time for keeping awake that is chosen during a goal counts once it is over"); Checks.Is(e.ReleaseAll() == null && All() == before, "and everything is released"); e.KeepAwakeFor(0);

                // The record can't be read when the time is over, as with a virus scanner: the goal stays listed as pending, and a later try puts it back.
                Begin(e, Make(60, null, true)); told.Clear(); e.Running.Ends = DateTime.UtcNow.AddSeconds(-1);
                using (new System.IO.FileStream(Data.File("restore.txt"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None)) e.GoalTick(DateTime.UtcNow);
                var owed = e.See(); Checks.Is(e.Running?.Pending != null && Max() == 60 && !Awake.On && e.Changed && owed.Pending.Count == 1 && GivenBack.Owed(owed).Count > 0 && Plan.Make(Make(70, null, null), owed).Blocked != null && told.Count == 1, "a restore that fails stays pending, is said once, and comes before any new goal", e.Running?.Pending);
                e.GoalTick(DateTime.UtcNow); bool waits = e.Running != null; e.GoalTick(DateTime.UtcNow.AddSeconds(31)); Checks.Is(waits && e.Running == null && All() == before && !PowerPlan.Changed && told.Count == 2 && e.See().Pending.Count == 0, "and is tried again half a minute later", string.Join(" / ", told));
                // While that restore waits, a time for keeping awake is only remembered: the goal no longer decides, and nothing under it asks for it.
                Begin(e, Make(60, null, true)); e.Running.Ends = DateTime.UtcNow.AddSeconds(-1); using (new System.IO.FileStream(Data.File("restore.txt"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None)) e.GoalTick(DateTime.UtcNow);
                e.KeepAwakeFor(60); bool quiet = !Awake.On; e.GoalTick(DateTime.UtcNow.AddSeconds(31)); Checks.Is(quiet && e.Running == null && !Awake.On && !e.Changed && All() == before && e.AwakeMinutes == 60, "a time for keeping awake chosen while a restore waits doesn't outlive the goal"); e.KeepAwakeFor(0);
                Awake.Set(true); bool counts = e.Changed; Awake.Set(false); Checks.Is(counts && !e.Changed, "keeping awake counts as a change, so Release everything can end it");

                // The recovery process is gone and can't start again: the profile under the goal can't be on, but every value goes back.
                e.SetProfile(Profile.Find("saver")); Begin(e, Make(50, null, true)); told.Clear(); e.Guard.End(); e.Guard.Broken = true; string left = e.StopGoal(); e.Guard.Broken = false;
                Checks.Is(left == null && All() == before && !PowerPlan.Changed && e.Running == null && e.Profile == Profile.All[0] && !Awake.On && told.Count == 1 && told[0].Contains("The profile Power saving could not be switched on again"), "a goal over a profile ends without the recovery process, too, with everything back", left + string.Join(" / ", told));

                // The same with a profile under the goal, and the record held so that it can be read but not replaced: some values are back by then. No other program is blamed, and the profile comes back.
                bad = e.SetProfile(Profile.Find("gaming")); string gaming = All(); Begin(e, Make(60, 0, null)); told.Clear(); e.Running.Ends = DateTime.UtcNow.AddSeconds(-1);
                using (new System.IO.FileStream(Data.File("restore.txt"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read)) e.GoalTick(DateTime.UtcNow);
                bool part = !PowerPlan.Holds(); for (int i = 0; i < 6; i++) e.Sample(); bool pending = e.Running?.Pending != null; e.GoalTick(DateTime.UtcNow.AddSeconds(31));
                Checks.Is(bad == null && part && pending && e.Running == null && e.Profile.Id == "gaming" && All() == gaming && !told.Any(x => x.Contains("Another program")), "a goal that is only partly back keeps waiting through the readings, and then its profile is on again", bad + " " + string.Join(" / ", told)); e.ReleaseAll();

                // Balanced is chosen and Windows refuses to take the values back: the choice counts, and the rest is tried again. First without a goal, then with one over a profile that keeps the PC awake.
                e.SetProfile(Profile.Find("quiet")); PowerPlan.Kept = 1; string kept = e.SetProfile(Profile.All[0]); bool owes = e.RestoreOwed && e.Profile == Profile.All[0] && e.Settings["profile"] == "balanced" && e.Guard.Alive; e.GoalTick(DateTime.UtcNow.AddSeconds(31));
                Checks.Is(kept?.Contains("tries again") == true && owes && !e.RestoreOwed && !e.Changed && !e.Guard.Alive && All() == before, "Balanced that Windows refuses is tried again without a goal, too", kept);
                e.SetProfile(Profile.Find("ai")); Begin(e, Make(60, null, null)); bool kept2 = Awake.On; PowerPlan.Kept = 1; kept = e.SetProfile(Profile.All[0]); owes = e.Running?.Pending != null && !Awake.On && e.Settings["profile"] == "balanced"; e.GoalTick(DateTime.UtcNow.AddSeconds(31));
                Checks.Is(kept2 && kept != null && owes && e.Running == null && e.Profile == Profile.All[0] && !Awake.On && !e.Changed && All() == before, "Balanced chosen during a goal ends keeping awake, and is remembered, also when Windows refuses at first", kept);

                Begin(e, Make(60, null, null)); e.Running.Pending = "described"; Checks.Is(e.RestoreAgain() == null && e.Running == null && All() == before, "“Try again” puts it back at once");
            }
            Checks.Is(All() == before, "goals: the power plan is as it was", All()); Data.Delete("settings.txt");

            // The recovery process puts a goal back like a profile, to the values of Windows.
            using (var owner = Checks.Start(Processes.OwnPath, "--own-goal", true)) { string said = owner.StandardOutput.ReadLine(); Checks.Is(said == "on" && All() != before, "a second copy starts a goal", said); Checks.Stop(owner); Checks.Is(Checks.Until(() => All() == before && !PowerPlan.Changed), "after a crash the recovery process puts it back", All()); }
        }
        /// The second copy for the check above.
        internal static int Own() { using var e = new Engine(); Console.WriteLine(Begin(e, Make(50, 0, null)) ?? "on"); Thread.Sleep(60000); return 0; }
    }
}
