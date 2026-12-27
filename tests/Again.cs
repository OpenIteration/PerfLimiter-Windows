// Faults that were found once, each with a check so that it doesn't come back.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PerfLimiter.Tests
{
    internal static class Again
    {
        internal static void Run() { Regions(); Settings(); Words(); Card(); Saved(); Steady.Run(); }

        /// Numbers and words in regions where a decimal sign or the letter i is another one.
        static void Regions()
        {
            var usual = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                var card = new Device { Key = "gpu1", Kind = "graphics", Name = "NVIDIA GeForce RTX 4080", Link = "PCI" };
                Checks.Is(Shelf.Matches(card, "nvidia pci"), "a device is found in Turkish Windows too, whatever the case of its i");
                Checks.Is(Inventory.IsVirtual("MICROSOFT CORPORATION", "VIRTUAL MACHINE"), "and a virtual machine is recognized there");
                var slash = (CultureInfo)CultureInfo.InvariantCulture.Clone(); slash.NumberFormat.NumberDecimalSeparator = "/"; CultureInfo.CurrentCulture = slash;
                string filled = 4.5.ToString("0.#"); Checks.Is(Rule.TryGigabytes(filled, out double gb) && gb == 4.5, "memory alert size: the number the box is filled in with is taken back, whatever the decimal sign", filled);
                using var e = new Engine(); e.Sample();
                string In(string region) { CultureInfo.CurrentCulture = new CultureInfo(region); return string.Join("\n", Report.Text(e).Split('\n').Where(l => !l.StartsWith("Made ", StringComparison.Ordinal))); }      // that line has the time
                string english = In("en-US"), german = In("de-DE"); Checks.Is(CultureInfo.CurrentCulture.Name == "de-DE" && english.Length > 200 && english == german, "the report of one reading is the same in every region, and the region stays as it was");
            }
            finally { CultureInfo.CurrentCulture = usual; }
        }

        /// The window writes settings while the reading loop reads them.
        static void Settings()
        {
            var s = new PerfLimiter.Settings(); Exception wrong = null; const int each = 40;
            var writers = Enumerable.Range(0, 3).Select(n => new Thread(() => { try { for (int i = 0; i < each; i++) s[$"check.{n}.{i}"] = "1"; } catch (Exception x) { wrong = x; } })).ToList();
            bool done = false; var reader = new Thread(() => { try { while (!Volatile.Read(ref done)) { s.Is("check.0.0"); s.Number("check.1.1", 0, 0, 9); Thread.Sleep(1); } } catch (Exception x) { wrong = x; } });
            reader.Start(); foreach (var t in writers) t.Start(); foreach (var t in writers) t.Join(); Volatile.Write(ref done, true); reader.Join();
            var read = new PerfLimiter.Settings(); int kept = Enumerable.Range(0, 3).Sum(n => Enumerable.Range(0, each).Count(i => read.Is($"check.{n}.{i}")));
            Checks.Is(wrong == null && kept == 3 * each, "settings: written from three threads and read from a fourth, nothing is lost", wrong ?? (object)(kept + " of " + 3 * each));
            string path = Data.File("settings.txt"); File.WriteAllLines(path, File.ReadAllLines(path).Where(l => !l.StartsWith("check.", StringComparison.Ordinal)).ToArray());
        }

        /// A made-up graphics card that can be slow to take its earlier limit back.
        sealed class SlowCard : INv
        {
            internal int Limit = 300000; internal bool Slow; internal readonly List<int> Writes = new(); internal readonly ManualResetEventSlim Asked = new(), Answer = new();
            public List<NvState> Read() => new() { new NvState { Uuid = "GPU-1", Limit = Limit, Usual = 300000, Min = 100000, Max = 360000 } };
            public string SetLimit(string uuid, int milliwatts) { if (Slow && milliwatts == 300000) { Asked.Set(); Answer.Wait(5000); } Writes.Add(milliwatts); Limit = milliwatts; return null; }
            public void Dispose() { }
        }
        /// Setting and releasing the NVIDIA limit at the same moment, over the real pipe. The administrator part is a thread here, so nobody is asked for rights.
        static void Card()
        {
            var card = new SlowCard(); int started = 0; Action meanwhile = null;
            var limit = new GpuLimit
            {
                Launch = name =>
                {
                    started++; meanwhile?.Invoke();
                    new Thread(() =>
                    {
                        try { using var p = new NamedPipeClientStream(".", name, PipeDirection.InOut); p.Connect(5000); using var r = new StreamReader(p); using var w = new StreamWriter(p) { AutoFlush = true }; GpuAgent.Serve(r, w, card, 1); }
                        catch (Exception x) when (x is IOException or TimeoutException or InvalidOperationException) { }
                    }) { IsBackground = true }.Start();
                    return null;
                }
            };
            string bad = limit.Set("GPU-1", 200000); Checks.Is(bad == null && limit.On && card.Limit == 200000, "simulated card: a limit is set through the pipe", bad);
            card.Slow = true; var release = Task.Run(() => limit.Release()); bool under = card.Asked.Wait(5000); using var pressed = new ManualResetEventSlim();
            var apply = Task.Run(() => { pressed.Set(); try { return limit.Set("GPU-1", 150000); } catch (Exception x) { return x.ToString(); } }); pressed.Wait(5000); Thread.Sleep(300); card.Answer.Set();
            string freed = release.Result, said = apply.Result;
            Checks.Is(under && freed == null && said == GpuLimit.Meanwhile && !limit.On && card.Limit == 300000 && started == 1, "simulated card: Apply while the release is still under way says so, and the release wins", freed ?? said);
            card.Slow = false; card.Writes.Clear(); meanwhile = () => limit.Release(); said = limit.Set("GPU-1", 200000); meanwhile = null;
            Checks.Is(said == GpuLimit.Meanwhile && !limit.On && card.Writes.Count == 0, "simulated card: a release while Windows asks for the rights is not followed by the limit", said);
            bad = limit.Set("GPU-1", 200000); bool on = limit.On && card.Limit == 200000; string left = limit.Release(); limit.Dispose();
            Checks.Is(bad == null && on && left == null && card.Limit == 300000, "simulated card: afterwards it can be set and released again", bad ?? left);
        }

        /// What stands under the two switches of an app must be true.
        static void Words()
        {
            Checks.Is(Rule.KeepText(null).StartsWith("Off") && Rule.KeepText(new Rule { Percent = 30 }).StartsWith("Off") && Rule.KeepText(new Rule { Keep = true, KeepAlert = true, AlertMb = 100 }).StartsWith("Not saved yet") && Rule.KeepText(new Rule { Keep = true, Percent = 30 }).StartsWith("Saved"), "“Every time this app runs” says Saved only when a limit is saved");
            Checks.Is(!Rule.AlertText(null).Contains("aved") && Rule.AlertText(new Rule { AlertMb = 100 }).Contains("until PerfLimiter quits") && Rule.AlertText(new Rule { AlertMb = 100, KeepAlert = true }).Contains("Saved"), "the memory alert says how long it lasts");
        }

        /// What a release means for a saved rule whose app is closed at that moment, and a release that Windows refuses.
        static void Saved()
        {
            string app = Checks.Worker("LoadTen"), other = Checks.Worker("LoadEleven"); Process a = Checks.Start(app, "--busy 1"), b = null;
            try
            {
                bool Running(Process one) => Checks.Until(() => Processes.Read().Any(x => x.Id == one.Id && x.Cpu > 0), 10000);
                bool OnDisk(string path, string start) => new PerfLimiter.Settings().Rules.Any(x => x.StartsWith(start, StringComparison.Ordinal) && x.EndsWith(path, StringComparison.OrdinalIgnoreCase));
                b = Checks.Start(other, "--busy 1"); Checks.Is(Running(a) && Running(b), "saved rule: both workers run");
                using (var e = new Engine())
                {
                    e.Sample(); e.KeepRule(app, true); string bad = e.Limit(app, 30);
                    Checks.Is(bad == null && OnDisk(app, "30|"), "“Every time this app runs” chosen before the limit: the limit is saved", bad ?? string.Join(" / ", new PerfLimiter.Settings().Rules));
                    bad = e.Limit(other, 20); e.KeepRule(other, true); Checks.Stop(b); Thread.Sleep(200); e.Sample();
                    Checks.Is(bad == null && e.RuleFor(other) is { Percent: 20, Covered: 0, Paused: false }, "saved rule: its app is closed, the rule waits", bad);

                    string left = e.ReleaseAll(); Thread.Sleep(60); b = Checks.Start(other, "--busy 1"); Checks.Is(left == null && Running(b), "Release everything while that app is closed, and it is opened right afterwards", left); e.Sample();
                    Checks.Is(e.RuleFor(other) is { Paused: false, Covered: > 0 } on && on.Job.Read() == 20, "it was opened after the release, so its saved rule is on");
                    Checks.Is(e.RuleFor(app) is { Paused: true, Covered: 0 }, "and the app that was running all the time stays released");

                    // Closed after the last reading and opened before the next one: the list of apps still has the old process at the release.
                    Checks.Stop(b); left = e.ReleaseAll(); Thread.Sleep(60); b = Checks.Start(other, "--busy 1"); Checks.Is(left == null && Running(b), "Release everything right after that app was closed, before PerfLimiter has seen it", left); e.Sample();
                    Checks.Is(e.RuleFor(other) is { Paused: false, Covered: > 0 } anew && anew.Job.Read() == 20 && e.RuleFor(app) is { Paused: true, Covered: 0 }, "opened again, its saved rule is on, and the other app stays released");

                    Checks.Stop(b); Thread.Sleep(200); e.Sample(); b = Checks.Start(other, "--busy 1"); Checks.Is(Running(b), "opened again, and PerfLimiter has not looked yet");
                    Thread.Sleep(60); left = e.ReleaseAll(); e.Sample(); Checks.Is(left == null && e.RuleFor(other) is { Paused: true, Covered: 0 }, "Release everything counts for it all the same", left);
                    // The memory alert is saved apart from the limit: deleting the rule must not turn the next limit into a saved one.
                    e.Alert(app, 4000); bad = e.Forget(app) ?? e.Limit(app, 30); Checks.Is(bad == null && e.RuleFor(app) is { Keep: false, AlertMb: 4000, Percent: 30 } && OnDisk(app, "0|4000|"), "saved rule: after Forget the alert stays saved, and the next limit is not saved by itself", bad ?? string.Join(" / ", new PerfLimiter.Settings().Rules));
                    using (var next = new Engine()) Checks.Is(next.RuleFor(app) is { Keep: false, KeepAlert: true, AlertMb: 4000, Percent: 0 }, "and the next start has the alert without a limit");
                    e.Alert(app, 0); Checks.Is(e.Forget(app) == null && e.Forget(other) == null && !OnDisk(app, "") && !OnDisk(other, ""), "saved rule: both are deleted");
                }

                // Windows refuses to take one limit off: here the app has lost its way to the job. Everything else must go back, and the recovery process gets its turn.
                using (var e = new Engine())
                {
                    bool plan = PowerPlan.Read(PowerPlan.Active(), PowerPlan.MaxState, true) != null;      // some machines have a plan without processor settings
                    e.Sample(); string bad = e.Limit(other, 25) ?? (plan ? e.SetProfile(Profile.Find("saver")) : null); var rule = e.RuleFor(other); Checks.Is(bad == null && rule is { Covered: > 0 }, "refused release: a limit and a profile are on", bad);
                    if (rule?.Job != null)
                    {
                        using var seen = new RateJob(rule.Job.Name); rule.Job.Dispose(); string left = e.ReleaseAll();
                        Checks.Is(left != null && !PowerPlan.Changed && e.Profile == Profile.All[0] && seen.Read() == 25, "refused release: it says so, and the power plan is back all the same", left);
                        e.Dispose(); Checks.Is(Checks.Until(() => seen.Read() == 0 && !Data.Exists("limited.txt")), "refused release: when PerfLimiter quits, the recovery process takes the limit off");
                    }
                }
            }
            finally { Checks.Stop(a); if (b != null) Checks.Stop(b); foreach (string s in new[] { "LoadTen", "LoadEleven" }) foreach (var p in Process.GetProcessesByName(s)) Checks.Stop(p); }
        }
    }
}
