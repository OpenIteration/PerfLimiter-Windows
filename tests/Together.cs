// Two things at the same time: an effect check and a release, two graphics cards, two Windows accounts, a report beside the running app,
// a release while another program holds a file. Loads run for a moment only, and everything is put back.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PerfLimiter.Tests
{
    internal static class Together
    {
        static readonly Guid[] Watched = { PowerPlan.MaxState, PowerPlan.MaxState1, PowerPlan.MinState, PowerPlan.MinState1, PowerPlan.Boost, PowerPlan.Preference, PowerPlan.Preference1 };
        static string All() { var s = PowerPlan.Active(); return s + " " + string.Join(",", Watched.Select(w => PowerPlan.Read(s, w, true) + "/" + PowerPlan.Read(s, w, false))); }
        static FileStream Held(string name) => new(Data.File(name), FileMode.Open, FileAccess.Read, FileShare.None);

        internal static void Run()
        {
            Cards(); Accounts(); Minutes();
            if (PowerPlan.Read(PowerPlan.Active(), PowerPlan.MaxState, true) == null) { Checks.Info("SKIPPED: this machine's plan has no processor settings"); return; }
            string before = All(); Stopping(before); Reporting(before); Owing(before); Refusing(before); Checks.Is(All() == before && !PowerPlan.Changed, "together: the power plan is as it was", All());
        }

        /// Made-up graphics cards. Refuse: a limit the driver takes on none of them.
        sealed class Several : INv
        {
            internal readonly Dictionary<string, int> Limits = new() { ["GPU-1"] = 300000, ["GPU-2"] = 320000 }; internal int Refuse;
            public List<NvState> Read() { lock (Limits) return Limits.Select(x => new NvState { Uuid = x.Key, Limit = x.Value, Usual = 320000, Min = 100000, Max = 360000 }).ToList(); }
            public string SetLimit(string uuid, int milliwatts) { lock (Limits) { if (milliwatts == Refuse) return "refused"; Limits[uuid] = milliwatts; return null; } }
            public void Dispose() { }
        }
        static void Cards()
        {
            var two = new Several(); var limit = new GpuLimit
            {
                Launch = name =>
                {
                    new Thread(() =>
                    {
                        try { using var p = new NamedPipeClientStream(".", name, PipeDirection.InOut); p.Connect(5000); using var r = new StreamReader(p); using var w = new StreamWriter(p) { AutoFlush = true }; GpuAgent.Serve(r, w, two, 1); }
                        catch (Exception x) when (x is IOException or TimeoutException or InvalidOperationException) { }
                    }) { IsBackground = true }.Start();
                    return null;
                }
            };
            string a = limit.Set("GPU-1", 200000), b = limit.Set("GPU-2", 250000);
            Checks.Is(a == null && b == null && limit.Cards.Length == 2 && limit.For("GPU-1")?.Milliwatts == 200000 && limit.For("GPU-2")?.Milliwatts == 250000 && two.Limits["GPU-1"] == 200000 && two.Limits["GPU-2"] == 250000, "two simulated cards: each has its own limit", a ?? b);
            two.Limits["GPU-1"] = 280000; limit.Compare(two.Read()); Checks.Is(limit.For("GPU-1").Instead == 280000 && limit.For("GPU-2").Instead == null, "two simulated cards: a driver that dropped one limit is noticed for that card only"); two.Limits["GPU-1"] = 200000;
            two.Refuse = 220000; string no = limit.Set("GPU-2", 220000);
            Checks.Is(no != null && no.StartsWith("refused") && two.Limits["GPU-2"] == 320000 && limit.For("GPU-2") == null && two.Limits["GPU-1"] == 200000 && limit.For("GPU-1")?.Milliwatts == 200000 && limit.On, "two simulated cards: a refused change puts that card back, says so, and leaves the other one alone", no + " " + string.Join(", ", two.Limits.Values));
            string range = limit.Set("GPU-1", 90000); Checks.Is(range != null && two.Limits["GPU-1"] == 200000 && limit.For("GPU-1")?.Milliwatts == 200000, "two simulated cards: a value outside the range leaves the limit that is on", range);
            string left = limit.Release(); limit.Dispose(); Checks.Is(left == null && !limit.On && two.Limits["GPU-1"] == 300000 && two.Limits["GPU-2"] == 320000, "two simulated cards: a release puts both back", left);
        }
        /// Commands for the administrator part, with something that happens between them.
        sealed class Script : TextReader { readonly Queue<Func<string>> lines; internal Script(params Func<string>[] all) { lines = new(all); } public override string ReadLine() => lines.Count > 0 ? lines.Dequeue()() : null; }
        static string Answer(INv card, params Func<string>[] lines) { var w = new StringWriter { NewLine = "\n" }; GpuAgent.Serve(new Script(lines), w, card, 1); return w.ToString().Trim().Replace("\n", " / "); }
        static void Accounts()
        {
            // Two administrator parts at the same time, as with two people signed in to one PC.
            var card = new Several(); string second = null, other = null; int during = 0;
            string first = Answer(card, () => "set GPU-1 200000", () => { second = Answer(card, () => "set GPU-1 150000"); other = Answer(card, () => "set GPU-2 250000"); during = card.Limits["GPU-1"]; return "has GPU-1"; });
            Checks.Is(first == "ok / has 200000" && second == "no " + GpuAgent.Elsewhere && during == 200000 && other == "ok" && card.Limits["GPU-1"] == 300000 && card.Limits["GPU-2"] == 320000, "two accounts, simulated card: the second one is refused with the reason, and the card gets its own limit back", first + " | " + second + " | " + other);
            string later = Answer(card, () => "set GPU-1 150000", () => "restore"); Checks.Is(later == "ok / ok" && card.Limits["GPU-1"] == 300000, "two accounts, simulated card: after the release the second one may", later);
        }
        static void Minutes()
        {
            Rule Saved(int now, int? own) => new() { Path = @"C:\x.exe", Percent = now, Stored = own, Keep = true, KeepAlert = true };
            Checks.Is(Saved(15, 50).Line == @"50|0|C:\x.exe" && Saved(15, 0).Line == @"0|0|C:\x.exe" && Saved(50, null).Line == @"50|0|C:\x.exe" && !Saved(15, 0).Saved && Saved(15, 50).Saved, "a limit for some minutes never takes the place of the saved percent", Saved(15, 50).Line);
            Checks.Is(Rule.KeepText(Saved(15, 50)).StartsWith("Saved: at most 50%") && Rule.KeepText(Saved(15, 0)).StartsWith("Not saved yet"), "and the words under the switch say what is saved", Rule.KeepText(Saved(15, 50)));
            string Line() => new Settings().Rules.FirstOrDefault(x => x.Contains("LoadThree")); string app = Checks.Worker("LoadThree"); var load = Checks.Start(app, "--busy 1"); Thread.Sleep(700);
            try
            {
                using var e = new Engine(); for (int i = 0; i < 3; i++) { e.Sample(); Thread.Sleep(300); }
                string bad = e.Limit(app, 50); if (bad != null) { Checks.Is(false, "a saved limit and one for some minutes: the first is set", bad); return; }
                e.KeepRule(app, true); string few = e.Limit(app, 15, 15); var r = e.RuleFor(app); string line = Line(); double end = r.Until;
                Checks.Is(few == null && r.Job.Read() == 15 && line?.StartsWith("50|") == true && e.MinutesLeft(r) is > 14 and <= 15, "15% for 15 minutes is in force, and 50% stays saved", few ?? line);
                e.Guard.End(); e.Guard.Broken = true; string refused = e.Limit(app, 30); e.Guard.Broken = false;
                Checks.Is(refused != null && r.Percent == 15 && r.Until == end && r.Kept == 50, "a change that fails keeps the percent and the time of the limit before", $"{refused} {r.Percent}% until {r.Until:0} of {end:0}");
                r.Until = .001; e.Sample(); Checks.Is(r.Job.Read() == 0 && r.Percent == 50 && r.Paused && Line()?.StartsWith("50|") == true, "when the minutes are over the saved 50% is still there", r.Percent);
                e.Forget(app); Checks.Is(Line() == null, "and Forget deletes it");
            }
            finally { Checks.Stop(load); }
        }

        /// A release, or any other choice, never waits for an effect check to end.
        static void Stopping(string before)
        {
            using var e = new Engine(); e.SetCpu(40, true); string on = All(); var check = Task.Run(() => e.CheckEffect()); Thread.Sleep(900);
            var look = Stopwatch.StartNew(); bool changed = e.Changed; int rules = e.ActiveRules().Length; bool owed = e.RestoreOwed; look.Stop(); Checks.Is(changed && !owed && rules == 0 && look.ElapsedMilliseconds < 200, "effect check: the window is told at once how things stand", look.ElapsedMilliseconds + " ms");
            var w = Stopwatch.StartNew(); string bad = e.ReleaseAll(); w.Stop(); bool over = check.Wait(3000); var said = check.Result;
            Checks.Is(bad == null && over && All() == before && !e.Changed && w.ElapsedMilliseconds < 1500, "effect check: Release everything ends it and is done within about a second", w.ElapsedMilliseconds + " ms " + bad);
            Checks.Is(said.Result == null && said.Why.StartsWith("The check stopped, because") && !said.Stopped && e.LastEffect == null, "effect check: one that was ended says so and keeps no result", said.Why);
            // Something else than a release: the setting stays on.
            e.SetCpu(40, true); check = Task.Run(() => e.CheckEffect()); Thread.Sleep(900); w.Restart(); e.KeepAwakeFor(0); w.Stop(); check.Wait(3000);
            Checks.Is(All() == on && e.Profile.CpuMax == 40 && w.ElapsedMilliseconds < 1500, "effect check: ended by another choice, the setting is on again", w.ElapsedMilliseconds + " ms"); e.ReleaseAll();
        }
        /// A report is made while the app runs with something set. It only reads.
        static void Reporting(string before)
        {
            using var owner = Checks.Start(Processes.OwnPath, "--own-goal", true); string to = Path.Combine(Data.Folder, "beside.txt");
            try
            {
                string said = owner.StandardOutput.ReadLine(), on = All(), note = File.ReadAllText(Data.File("restore.txt")); using (var r = Checks.Start(Processes.OwnPath, "--report \"" + to + "\"")) r.WaitForExit(60000);
                bool made = File.Exists(to) && File.ReadAllText(to).StartsWith("PerfLimiter "); Checks.Is(said == "on" && made && on != before && All() == on && File.Exists(Data.File("restore.txt")) && File.ReadAllText(Data.File("restore.txt")) == note, "a report beside the running app leaves its goal and its record alone", said + " " + All());
            }
            finally { Checks.Stop(owner); File.Delete(to); }
            Checks.Is(Checks.Until(() => All() == before && !PowerPlan.Changed), "and the goal goes back with its app", All());
        }
        /// Windows power settings that could not go back are tried again without a goal, too.
        static void Owing(string before)
        {
            using (var e = new Engine())
            {
                var told = new List<string>(); e.Told += (t, m, _) => told.Add(m); e.StartGoal(Plan.Make(new Goal { Id = "own-8", Kind = "quiet", Name = "Owing", CpuMax = 60 }, e.See())); string bad; using (Held("restore.txt")) bad = e.ReleaseAll();
                bool owes = e.RestoreOwed && e.Running == null && PowerPlan.Changed; e.GoalTick(DateTime.UtcNow); bool waits = PowerPlan.Changed; e.GoalTick(DateTime.UtcNow.AddSeconds(31)); e.GoalTick(DateTime.UtcNow.AddSeconds(62));
                Checks.Is(bad != null && owes && waits && All() == before && !PowerPlan.Changed && !e.Changed && told.Count == 1, "a release that could not finish is tried again half a minute later, and said once", bad + " | " + string.Join(" / ", told));
            }
            // The same after a start: the record of an earlier run was held then.
            using (var owner = Checks.Start(Processes.OwnPath, "--own-power", true)) { string said = owner.StandardOutput.ReadLine(); using (var g = Process.GetProcessById(int.Parse(said.Split(' ')[1]))) { g.Kill(); g.WaitForExit(); } Checks.Stop(owner); }
            Engine late; using (Held("restore.txt")) late = new Engine();
            using (late) { bool owes = late.RestoreOwed; late.GoalTick(DateTime.UtcNow.AddSeconds(31)); Checks.Is(owes && late.StartNote != null && All() == before && !PowerPlan.Changed, "a restore that failed at the start is tried again, too", late.StartNote); }
        }
        /// A choice Windows refuses changes nothing: what was on stays on.
        static void Refusing(string before)
        {
            using var e = new Engine(); e.StartGoal(Plan.Make(new Goal { Id = "own-7", Kind = "quiet", Name = "Staying", CpuMax = 60 }, e.See())); string on = All();
            PowerPlan.Refusals = 1; string bad = e.SetProfile(Profile.Find("saver")); PowerPlan.Refusals = 0; Checks.Is(bad != null && All() == on && e.Running?.Name == "Staying" && e.Running.Pending == null && PowerPlan.Changed && e.Guard.Alive, "a refused profile leaves the goal on, with its values", bad);
            for (int i = 0; i < 6; i++) e.Sample(); Checks.Is(e.Running != null && All() == on, "and the next readings find nothing amiss"); Checks.Is(e.ReleaseAll() == null && All() == before, "and it is released as usual", All());
        }
    }
}
