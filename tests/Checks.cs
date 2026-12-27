// Checks.exe            everything      Checks.exe logic | compare | replay | hardware | goals | goalruns | limits | restart | again | together | lost | leftover | wake | nested | power | leaks | ui | arch | graphics | updates     one part
// Loads run only in worker processes started here. The power plan of this PC is changed for some seconds and put back.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace PerfLimiter.Tests
{
    internal static class Checks
    {
        static int passed, failed;
        internal static void Is(bool ok, string name, object got = null) { if (ok) passed++; else failed++; Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + name + (got == null ? "" : "  [" + got + "]")); }
        /// Whether this run has administrator rights, as on the build machines. Without them its workers are ordinary apps, and Windows doesn't list power requests.
        internal static readonly bool Elevated = IsElevated();
        static bool IsElevated() { using var me = System.Security.Principal.WindowsIdentity.GetCurrent(); return new System.Security.Principal.WindowsPrincipal(me).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); }
        internal static void Info(string s) => Console.WriteLine("  info  " + s);
        internal static bool Until(Func<bool> f, int ms = 6000) { var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { if (f()) return true; Thread.Sleep(60); } return f(); }

        [STAThread]
        static int Main(string[] a)
        {
            // Started by hand, not by check.ps1: a folder beside this program, never the settings of the person. Before anything looks at Data, with the same rule as there.
            if (Environment.GetEnvironmentVariable("PERFLIMITER_DATA") is not { Length: > 3 }) Environment.SetEnvironmentVariable("PERFLIMITER_DATA", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data"));
            string how = a.Length > 0 ? a[0] : "";
            if (how is "--guard" or "--restore" or "--gpu-agent" or "--report" or "--check-start") return Program.Main(a);
            if (how == "--busy") return Busy(a.Length > 1 ? int.Parse(a[1]) : Environment.ProcessorCount, a.Length > 2 ? int.Parse(a[2]) : 0);
            if (how == "--parent") { using var c = Start(Processes.OwnPath, "--busy 1"); Thread.Sleep(300000); return 0; }
            if (how == "--own-limit") { Processes.Workers = a[2]; using var e = new Engine(); e.Sample(); Thread.Sleep(300); e.Sample(); Console.WriteLine(e.Limit(a[1], 15) ?? "on"); Console.WriteLine(e.Guard.Id); Thread.Sleep(60000); return 0; }
            if (how == "--own-power") { using var e = new Engine(); Console.WriteLine((e.SetProfile(Profile.Find("saver")) ?? "on") + " " + e.Guard.Id); Thread.Sleep(60000); return 0; }
            if (how == "--check-start-late") return ArchChecks.Late(a.Length > 1);
            if (how == "--own-goal") return GoalRuns.Own();
            if (how == "--folder") return ArchChecks.Folder();
            var parts = new (string, Action)[] { ("logic", Logic.Run), ("compare", RunComparison.Run), ("replay", ReplayChecks.Run), ("hardware", Hardware.Run), ("goals", GoalChecks.Run), ("power", Power.Run), ("goalruns", GoalRuns.Run), ("limits", Limits.Run), ("restart", Limits.Restart), ("again", Again.Run), ("together", Together.Run), ("lost", Limits.Lost), ("leftover", Limits.Leftover), ("wake", Limits.Wake), ("nested", Limits.Nested), ("leaks", Limits.Leaks), ("ui", Interface.Run), ("arch", ArchChecks.Run), ("graphics", GraphicsChecks.Run), ("updates", UpdateChecks.Run) };
            var odd = a.Where(x => parts.All(y => y.Item1 != x)).ToArray(); if (odd.Length > 0) { Console.WriteLine("Unknown: " + string.Join(", ", odd) + ". Parts: " + string.Join(", ", parts.Select(y => y.Item1))); return 2; }
            foreach (var (name, run) in parts)
                if (how.Length == 0 || a.Contains(name)) { Console.WriteLine(name); var w = Stopwatch.StartNew(); try { run(); } catch (Exception e) { Is(false, name + " stopped: " + e); } Console.WriteLine($"        {w.Elapsed.TotalSeconds:0.0} s"); }
            Console.WriteLine($"{passed} passed, {failed} failed"); return failed == 0 ? 0 : 1;
        }
        // The two judgements on leaks. The deliberate leaks in Limits.Leaks must fail both, or these checks would prove nothing.
        internal static bool Steady(long bytes, int handles) => bytes < 6 << 20 && handles < 20;
        internal static bool Flat(double ownKb, double allKb, double handles) => ownKb < 80 && allKb < 1500 && handles < 2.5;
        /// What this program holds now, after everything that can be let go has been.
        internal static (long Kb, int Handles, int Threads, long Own) Held(Process me) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); me.Refresh(); return (me.PrivateMemorySize64 >> 10, me.HandleCount, me.Threads.Count, GC.GetTotalMemory(true) >> 10); }
        /// What each round adds: the slope of the line through the measurements, leaving out the first two, which are settling.
        internal static (double Own, double All, double Handles) Slopes(List<(long Kb, int Handles, int Threads, long Own)> at)
        {
            var used = at.Skip(2).ToList(); double mx = (used.Count - 1) / 2.0;
            double Trend(Func<(long Kb, int Handles, int Threads, long Own), double> f) { var y = used.Select(f).ToList(); double my = y.Average(); return y.Select((v, i) => (i - mx) * (v - my)).Sum() / y.Select((_, i) => (i - mx) * (i - mx)).Sum(); }
            return (Trend(x => x.Own), Trend(x => x.Kb), Trend(x => x.Handles));
        }
        static int Busy(int threads, int late) { Thread.Sleep(late); for (int i = 0; i < threads; i++) new Thread(() => { while (true) Thread.SpinWait(20000); }) { IsBackground = true }.Start(); Thread.Sleep(300000); return 0; }
        internal static Process Start(string file, string args, bool read = false) => Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = read });
        internal static void Stop(params Process[] all) { foreach (var p in all) try { if (!p.HasExited) { p.Kill(); p.WaitForExit(4000); } } catch (InvalidOperationException) { } }
        /// A copy of this program under another name, so that it counts as an app of its own.
        internal static string Worker(string name) { string dir = Path.Combine(Data.Folder, "workers"); Directory.CreateDirectory(dir); string f = Path.Combine(dir, name + ".exe"); File.Copy(Processes.OwnPath, f, true); Processes.Workers = dir; return f; }
        /// What an app takes that nothing holds back. Test machines share their processor with others, so a low window is measured again, three times at most:
        /// a limit that is still on would keep every window low.
        internal static double Free(string path, int ms) { double most = 0; for (int i = 0; i < 3 && most <= 70; i++) most = Math.Max(most, Use(path, ms)); return most; }
        internal static double Use(string path, int ms = 2000)
        {
            Dictionary<(int, long), long> Look() => Processes.Read().Where(p => string.Equals(Processes.PathOf(p.Id), path, StringComparison.OrdinalIgnoreCase)).ToDictionary(p => p.Key, p => p.Cpu);
            var a = Look(); var w = Stopwatch.StartNew(); Thread.Sleep(ms); var b = Look(); double seconds = w.Elapsed.TotalSeconds;
            var added = b.Select(x => (Id: x.Key.Item1, Ticks: x.Value - (a.TryGetValue(x.Key, out long o) ? o : 0))).ToList(); double share = added.Sum(x => x.Ticks) / 1e5 / seconds / Environment.ProcessorCount;
            Info($"{Path.GetFileNameWithoutExtension(path)}: {share:0.0}% of {Environment.ProcessorCount} processors over {seconds:0.00} s. Processor time added, by PID: " + string.Join(", ", added.Select(x => $"{x.Id}: {x.Ticks / 10000} ms")));
            return share;
        }
    }

    internal static class Logic
    {
        sealed class Card : INv
        {
            internal int Limit = 300000, Reject, Blind, Blank; internal bool Gone;      // Blind: how many readings find no card. Blank: how many find it without its limits
            internal readonly List<int> Writes = new();
            public List<NvState> Read() => Gone || Blind > 0 && Blind-- > 0 ? new List<NvState>() : Blank > 0 && Blank-- > 0 ? new List<NvState> { new NvState { Uuid = "GPU-1", Temperature = 55 } } : new List<NvState> { new NvState { Uuid = "GPU-1", Limit = Limit, Usual = 300000, Min = 100000, Max = 360000, Watts = 120, Temperature = 55 }, new NvState { Uuid = "GPU-laptop" } };
            public string SetLimit(string u, int mw) { Writes.Add(mw); if (Reject > 0) { Reject--; return "refused"; } Limit = mw; return null; }
            public void Dispose() { }
        }
        static string Talk(Card c, params string[] lines) { var w = new StringWriter { NewLine = "\n" }; GpuAgent.Serve(new StringReader(string.Join("\n", lines)), w, c); return w.ToString().Trim().Replace("\n", " / "); }

        // Packs as a battery driver could answer them. No real battery is asked.
        static void Batteries()
        {
            const uint system = 0x80000000, ups = 0xA0000000, percentOnly = 0xC0000000;
            Battery.Pack P(uint can, long design, long full, int rate, int cycles = 0, uint mv = 11400, bool status = true) => new() { Can = can, Design = design, Full = full, Cycles = cycles, Status = status, State = rate < 0 ? 2u : 4u, Left = 1000, Millivolts = mv, Rate = rate };
            var none = Battery.Combine(false, 55, new Battery.Pack[0]); Checks.Is(none.Count == 0 && none.Percent == 55 && double.IsNaN(none.Watts) && double.IsNaN(none.Health) && double.IsNaN(Battery.Combine(true, 255, new Battery.Pack[0]).Percent), "battery: no pack that answers gives the level Windows names and nothing more");
            var two = Battery.Combine(false, 80, new[] { P(system, 50000, 40000, -6000, 100), P(system, 30000, 30000, -3000, 250, 7600), P(ups, 9000, 9000, -9000) });
            Checks.Is(two.Count == 2 && two.Design == 80000 && two.Full == 70000 && two.Health == 87.5 && two.Watts == -9 && two.Cycles == 250 && two.Discharging && two.Volts == 7.6, "battery: several packs add capacity and power, not voltage; a UPS doesn’t count");
            var mixed = Battery.Combine(true, 60, new[] { P(system, 50000, 40000, 6000), P(percentOnly, 100, 90, 5) });
            Checks.Is(mixed.Count == 2 && double.IsNaN(mixed.Health) && double.IsNaN(mixed.Watts) && mixed.Design == 0 && mixed.Charging, "battery: a pack without units means no health and no total power");
            Checks.Is(double.IsNaN(Battery.Combine(true, 60, new[] { P(system, 50000, 40000, 6000), P(system, 1, 1, 0, status: false) }).Watts) && double.IsNaN(Battery.Combine(true, 60, new[] { P(system, 50000, 40000, int.MinValue) }).Watts), "battery: a silent pack means no total power");
            var r = new ChargeReminder(); BatteryState At(double percent, bool plugged = true) => new() { Percent = percent, PluggedIn = plugged };
            Checks.Is(r.Check(At(90), false) == null && r.Check(At(79), true) == null && r.Check(At(80), true).Contains("80%") && r.Check(At(85), true) == null && r.Check(At(77), true) == null && r.Check(At(81), true) == null, "charge reminder: off unless asked for, and said once");
            Checks.Is(r.Check(At(70), true) == null && r.Check(At(80), true) != null && r.Check(At(80, false), true) == null && r.Check(At(80), true) != null && r.Check(null, true) == null && r.Check(At(double.NaN), true) == null, "charge reminder: again after the level dropped or the charger was pulled");
        }
        // Keeping awake with a time. Windows is asked for real and released again at once.
        static void KeepingAwake()
        {
            Awake.Set(true, 60); var now = DateTime.UtcNow;
            Checks.Is(Awake.Left(now) == "1 h 00 min left" && Awake.Left(now.AddMinutes(59.5)) == "1 min left" && !Awake.Over(now) && Awake.Over(now.AddMinutes(61)), "keep awake: the time left is shown and ends", Awake.Left(now));
            Awake.Set(true, 0); Checks.Is(Awake.Left(now) == "until released" && !Awake.Over(now.AddYears(1)), "keep awake: without a time it lasts until released");
            using var e = new Engine(); var told = new List<string>(); e.Told += (_, m, _) => told.Add(m);
            Awake.Set(true, 60); e.AwakeTick(DateTime.UtcNow); bool stays = Awake.On; e.AwakeTick(DateTime.UtcNow.AddHours(2)); e.AwakeTick(DateTime.UtcNow.AddHours(3));
            Checks.Is(stays && !Awake.On && Awake.Left(now) == null && told.Count == 1, "keep awake: released when the time is over, and said once");
            Awake.Set(true, 60); Checks.Is(e.ReleaseAll() == null && !Awake.On, "Release everything ends keeping awake");
        }
        internal static void Run()
        {
            var (a, p) = Gpus.Busy(new KeyValuePair<string, double>[] { new("pid_100_luid_0x00000000_0x0000C5D7_phys_0_eng_0_engtype_3D", 30), new("pid_200_luid_0x00000000_0x0000C5D7_phys_0_eng_0_engtype_3D", 50), new("pid_100_luid_0x00000000_0x0000C5D7_phys_0_eng_1_engtype_Copy", 45), new("pid_100_luid_0x00000000_0x0000AAAA_phys_0_eng_0_engtype_3D", 5), new("odd", 9) });
            Checks.Is(a["luid_0x00000000_0x0000C5D7"] == 80 && a["luid_0x00000000_0x0000AAAA"] == 5 && a.Count == 2, "GPU: parts of one engine add up, different engines don't"); Checks.Is(p[100] == 45 && p[200] == 50, "GPU: busiest engine of each process");
            Checks.Is(Gpus.LuidName(0, 0xC5D7) == "luid_0x00000000_0x0000C5D7", "GPU: adapter name as in the counters");
            string At(string adapter, int pid, int number, string kind) => $"pid_{pid}_luid_0x00000000_0x0000{adapter}_phys_0_eng_{number}_engtype_{kind}";
            var kinds = Gpus.Engines(new KeyValuePair<string, double>[] { new(At("C5D7", 100, 0, "3D"), 30), new(At("C5D7", 200, 0, "3D"), 50), new(At("C5D7", 100, 2, "3D"), 20), new(At("C5D7", 100, 1, "VideoDecode"), 45), new(At("C5D7", 100, 3, "Copy"), .2), new(At("AAAA", 100, 0, "3D"), 0), new("odd", 9) });
            var first = kinds["luid_0x00000000_0x0000C5D7"]; Checks.Is(kinds.Count == 2 && first.Select(x => x.Key + " " + x.Value).Take(2).SequenceEqual(new[] { "3D 80", "VideoDecode 45" }) && Gpus.EngineText(first) == "3D 80%, VideoDecode 45%" && Gpus.EngineText(kinds["luid_0x00000000_0x0000AAAA"]) == "all idle" && Gpus.EngineText(null) == "not counted by Windows", "GPU: each kind of engine shows its busiest one, never a sum of engines", Gpus.EngineText(first));
            string memory = Gpus.MemoryText(new Gpu { DedicatedUsed = 3L << 29, DedicatedTotal = 8L << 30, SharedUsed = 100L << 20, SharedTotal = 16L << 30 }).Replace(',', '.');
            Checks.Is(memory == "dedicated 1.5 GB of 8.0 GB; shared 100 MB of 16.0 GB" && Gpus.MemoryText(new Gpu()).StartsWith("dedicated not counted"), "GPU: dedicated and shared memory side by side, not added", memory);

            const string json = "[{\"tag_name\":\"mac-9.9.9\"},{\"tag_name\":\"v0.2.0\",\"draft\":true},{\"tag_name\":\"v0.1.0-preview.1\"},{\"tag_name\":\"v0.2.0-preview.3\"},{\"tag_name\":\"v0.2.0-preview.2\"},{\"tag_name\":\"v1.0&x\"}]";
            Checks.Is(Updates.Newer("0.2.0-preview.1", json) == "0.2.0-preview.3", "update: newest Windows version; Mac versions, drafts and odd names are ignored"); Checks.Is(Updates.Newer("0.2.0", json) == null && Updates.Compare("0.10.0", "0.9.9") > 0, "update: a final version is newer than its previews");

            if (!Startup.On) { Startup.On = true; bool on = Startup.On; Startup.On = false; Checks.Is(on && !Startup.On, "start with Windows: on and off again"); }

            Checks.Is(Rule.Parse("30|2048|C:\\a = b\\x.exe") is { Percent: 30, AlertMb: 2048, Path: "C:\\a = b\\x.exe" }, "saved rule"); foreach (string bad in new[] { "", "x", "3|0|C:\\a.exe", "99|0|C:\\a.exe", "-5|0|C:\\a.exe", "50|-1|C:\\a.exe", "50|0|", "50|0|C:\\a|b.exe", "50|0|C:\\a\u0001.exe" }) Checks.Is(Rule.Parse(bad) == null, "damaged rule is ignored: \"" + bad + "\"");
            Data.Write("settings.txt", new[] { "theme=dark", "future=1", "app=40|0|C:\\x.exe", "app=broken", "=", "junk" }); var s = new Settings(); s.Set("updates", true); s = new Settings(); Checks.Is(s["theme"] == "dark" && s.Is("future") && s.Is("updates") && s.Rules.Count == 2, "settings survive, unknown ones are kept"); Data.Delete("settings.txt");

            var myself = Processes.Read().First(x => x.Id == Processes.OwnId); LimitNotes.Set("job a", 20, "C:\\a|b.exe", new[] { myself.Key, (myself.Id, myself.Born - 1) }); LimitNotes.Set("job b", 30, "C:\\c.exe", new[] { myself.Key });
            var noted = LimitNotes.Running(); Checks.Is(noted.Count == 2 && noted[0].Percent == 20 && noted[0].Path == "C:\\a|b.exe" && noted[0].Born == myself.Born, "list of limits: read back, without processes that have ended", string.Join(" / ", noted));
            LimitNotes.Remove("job a"); bool lastOne = LimitNotes.Running().Single().Job == "job b"; LimitNotes.Remove("job b"); Checks.Is(lastOne && !Data.Exists("limited.txt") && LimitNotes.Running().Count == 0, "list of limits: gone with the last limit");

            var h = new History(); for (int i = 0; i < 4000; i++) h.Add(i, i % 100 == 0 ? double.NaN : 50); Checks.Is(h.Get(false).Length is > 120 and < 130 && h.Get(true).Length is > 355 and < 365, "history: two minutes in detail, one hour in steps", h.Get(false).Length + "/" + h.Get(true).Length);

            Engine.Effect E(params double[] v) { var x = new Engine.Effect(); x.With.Add((v[0], v[1])); x.Without.Add((v[2], v[3])); x.With.Add((v[4], v[5])); x.Without.Add((v[6], v[7])); return x; }
            Checks.Is(E(60, 1800, 100, 3000, 61, 1800, 101, 3000).Clear && E(60, double.NaN, 100, double.NaN, 61, double.NaN, 101, double.NaN).Clear, "effect check: a real difference is reported");
            Checks.Is(!E(80, 3476, 100, 3473, 84, 3476, 101, 3473).Clear && !E(80, 3000, 100, 3500, 99, 3000, 90, 3500).Clear && !E(97, 3000, 100, 3500, 97, 3000, 100, 3500).Clear, "effect check: noise, an unchanged processor speed and tiny differences are not");
            var kept = E(80, 2000, 100, 4000, 82, 2000, 100, 4000);
            Checks.Is(kept.Rows().SequenceEqual(new[] { ("Work per second", "100%", "81%"), ("Processor speed", "4.0 GHz", "2.0 GHz") }) && kept.Verdict.StartsWith("19% less work") && E(80, double.NaN, 100, double.NaN, 82, double.NaN, 100, double.NaN).Rows()[1] == ("Processor speed", "Not reported", "Not reported"), "effect check: before and after", string.Join(" / ", kept.Rows()));
            var past = new History(); past.Gap(1); past.Add(1, 10); past.Gap(2); past.Add(9, 20); past.Note(2, 3, true, "a"); past.Note(4, 5, false, "b");
            Checks.Is(past.Get(false).Length == 3 && double.IsNaN(past.Get(false)[1].Value) && past.Marks().Length == 2, "graph: a span without readings is a gap, and marks are kept"); past.Note(5000, 5001, true, "c");
            Checks.Is(past.Marks().Length == 1 && past.Marks()[0].Label == "c", "graph: marks older than the hour view are dropped");

            // The NVIDIA part against a simulated card. No real card is involved.
            var c = new Card(); Checks.Is(Talk(c, "set GPU-1 200000") == "ok" && c.Limit == 300000 && c.Writes.SequenceEqual(new[] { 200000, 300000 }), "simulated card: limit set, and back when the app is gone");
            c = new Card(); Checks.Is(Talk(c, "set GPU-1 310000", "set GPU-1 99999", "set GPU-1 -5", "set GPU-2 200000", "set GPU-laptop 90000", "rm x", "").Split('/').All(x => x.Trim().StartsWith("no ")) && c.Writes.Count == 0, "simulated card: nothing above normal, below the range or unknown is ever written");
            c = new Card { Limit = 250000 }; Checks.Is(Talk(c, "set GPU-1 280000").StartsWith("no ") && c.Writes.Count == 0, "simulated card: a lower limit the person set before is never raised"); Checks.Is(Talk(c, "set GPU-1 200000", "set GPU-1 150000", "restore") == "ok / ok / ok" && c.Limit == 250000, "simulated card: back to the person's own earlier limit");
            c = new Card { Reject = 1 }; Checks.Is(Talk(c, "set GPU-1 200000").StartsWith("no refused") && c.Limit == 300000, "simulated card: a refusal is reported and changes nothing");
            var o = new Card(); using (var pipe = new Steps("set GPU-1 200000", () => o.Limit = 220000)) GpuAgent.Serve(pipe, new StringWriter(), o); Checks.Is(o.Limit == 220000, "simulated card: a later change by another tool stays");
            var pulled = new Card(); using (var pipe = new Steps("set GPU-1 200000", () => pulled.Gone = true)) GpuAgent.Serve(pipe, new StringWriter(), pulled, 1); Checks.Is(pulled.Writes.SequenceEqual(new[] { 200000 }), "simulated card: removed while limited, nothing more is written", string.Join(",", pulled.Writes));
            var absent = new Card { Gone = true }; Checks.Is(Talk(absent, "set GPU-1 200000").StartsWith("no ") && absent.Writes.Count == 0, "simulated card: a card that is gone gets no limit");
            Checks.Is(GpuAgent.Main("..\\evil") == 2, "administrator part refuses a strange pipe name");
            var moved = new Card(); var answers = new StringWriter { NewLine = "\n" }; using (var pipe = new Steps("set GPU-1 200000", () => moved.Limit = 220000, "restore")) GpuAgent.Serve(pipe, answers, moved); Checks.Is(answers.ToString().Trim().Replace("\n", " / ") == "ok / left 220000" && moved.Limit == 220000, "simulated card: a release names the limit it left in place", answers);
            // The driver doesn't answer at the moment of the release. "wait" is how many readings fail.
            (string Said, int Code, Card Card) Unread(bool blank, int wait)
            {
                var card = new Card(); var said = new StringWriter { NewLine = "\n" }; int code;
                using (var pipe = new Steps("set GPU-1 200000", () => { if (blank) card.Blank = wait; else card.Blind = wait; }, "restore")) code = GpuAgent.Serve(pipe, said, card, 1);
                return (said.ToString().Trim().Replace("\n", " / "), code, card);
            }
            foreach (bool blank in new[] { false, true })
            {
                string how = blank ? "a card without its limits" : "no card";
                var soon = Unread(blank, 3); Checks.Is(soon.Said == "ok / ok" && soon.Code == 0 && soon.Card.Limit == 300000, "simulated card: a release waits while the driver reports " + how, soon.Said);
                var late = Unread(blank, 13); Checks.Is(late.Said == "ok / no " + GpuAgent.Unsure && late.Code == 0 && late.Card.Limit == 300000, "simulated card: a release that finds " + how + " says so, and the end of the app tries again", late.Said);
                var never = Unread(blank, 1000); Checks.Is(never.Said == "ok / no " + GpuAgent.Unsure && never.Code == 3 && never.Card.Limit == 200000 && never.Card.Writes.SequenceEqual(new[] { 200000 }), "simulated card: never read again, it is not called put back", never.Said);
            }
            var now = new List<NvState> { new NvState { Uuid = "GPU-1", Limit = 320000 }, null };
            Checks.Is(GpuLimit.Other(null, "GPU-1", 200000, now) == 320000 && GpuLimit.Other(320000, "GPU-1", 320000, now) == null && GpuLimit.Other(320000, "GPU-1", 200000, null) == 320000 && GpuLimit.Other(null, "GPU-2", 200000, now) == null, "a limit the driver dropped is noticed, and only when the card was read");
            var gaming = Profile.Find("gaming").Wants();
            Checks.Is(Engine.Idle(gaming, false) && !Engine.Idle(gaming, true) && !Engine.Idle(gaming, null) && !Engine.Idle(Profile.Find("saver").Wants(), false), "effect check: a profile that applies only plugged in is not measured on battery");

            // What the active power plan says, in words, against a described plan
            var plan = new Dictionary<(Guid, bool), int> { [(PowerPlan.MaxState, true)] = 60, [(PowerPlan.MaxState, false)] = 100, [(PowerPlan.Boost, true)] = 0, [(PowerPlan.Boost, false)] = 2, [(PowerPlan.Preference, true)] = 90, [(PowerPlan.Preference, false)] = 90 };
            int? Look(Guid g, bool ac) => plan.TryGetValue((g, ac), out int v) ? v : null;
            var lines = PlanState.Lines(true, "Described plan", Look, Profile.Find("saver").Wants()).ToDictionary(x => x.Label, x => x.Value);
            Checks.Is(lines["Power source"] == "Mains power" && lines["Power plan"] == "Described plan" && lines["Maximum processor state"] == "60% plugged in, 100% on battery" && lines["Processor boost"] == "off plugged in, aggressive on battery" && lines["Energy preference (0 work, 100 saving)"] == "90", "status: source, plan, maximum processor state, boost and energy preference", string.Join(" / ", lines.Select(x => x.Key + ": " + x.Value)));
            string gap = lines["Asked for, not in force"]; Checks.Is(gap.Contains("Maximum processor state on battery: asked for 60, Windows has 100") && gap.Contains("Processor boost on battery: asked for 0, Windows has 2") && !gap.Contains("plugged in: asked") && !gap.Contains("performance cores"), "status: names what Windows did not take, and nothing else", gap);
            var bare = PlanState.Lines(null, null, (_, _) => null, new Want[0]).Select(x => x.Value); Checks.Is(bare.SequenceEqual(new[] { "Not reported", "Name not reported", "Not in this power plan", "Not in this power plan", "Not in this power plan", "Nothing is asked for" }), "status: what Windows doesn't say is said to be missing", string.Join(" / ", bare));
            Checks.Is(PlanState.Lines(false, null, Look, Profile.Find("gaming").Wants()).Last().Value.Contains("Nothing applies on battery"), "status: a plugged-in profile says so on battery");
            var cores = PlanState.Lines(true, "Described plan", (s, ac) => s == PowerPlan.MaxState1 ? 100 : s == PowerPlan.Preference1 ? (ac ? 25 : 50) : (int?)null, new Want[0]);
            Checks.Is(cores.Count == 8 && cores[5] == ("Maximum processor state (performance cores)", "100%") && cores[6] == ("Energy preference (performance cores)", "25 plugged in, 50 on battery") && cores[7].Label == "Asked for, not in force", "status: performance cores have their own lines where the plan has them", string.Join(" / ", cores));
            KeepingAwake(); Batteries();

            Sizes(); Places();
            Checks.Is(Updates.Channel("0.2.0-preview.3") == "preview" && Updates.Channel("1.0.0") == "stable" && Updates.HowToCheck("1.0.0").Contains(@"Get-FileHash .\PerfLimiter-Setup.exe (or .\" + Updates.ZipName("1.0.0") + ")") && Updates.HowToCheck("1.0.0").Contains(".sha256") && Updates.HowToCheck("1.0.0").Contains("not who made it"), "settings: the release channel and how to check a download");

            // A refused limit comes with what can be done about it
            Checks.Is(Processes.WayOut("This app runs as administrator.").Contains("without administrator") && Processes.WayOut("This app belongs to another account.").StartsWith("Sign in") && Processes.WayOut("Windows protects this app.").Contains("doesn’t work around") && Processes.WayOut("Part of Windows. Slowing it can slow everything.").StartsWith("Leave it") && Processes.WayOut("This is PerfLimiter itself.") == "" && Processes.WayOut(null) == "", "a refused limit: advice for each reason");
        }
        // The size of a memory alert, typed with a comma or a point, in a region of either kind
        static void Sizes()
        {
            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                foreach (string region in new[] { "de-DE", "en-US" })
                {
                    Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(region);
                    Checks.Is(Rule.TryGigabytes("4,5", out double comma) && comma == 4.5 && Rule.TryGigabytes(" 4.5 ", out double point) && point == 4.5 && Rule.TryGigabytes((4.5).ToString("0.#"), out double shown) && shown == 4.5, "memory alert size: 4,5 and 4.5 are the same in " + region);
                    Checks.Is(new[] { "", "0", "0,05", "5000", "1,000", "1.000,5", "-4", "4 GB", "NaN", "1e3", null }.All(t => !Rule.TryGigabytes(t, out _)), "memory alert size: anything unclear is refused in " + region);
                }
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
        }
        // Where the panel by the clock lands, on described screens. No window is opened.
        static void Places()
        {
            var wrong = new List<string>(); int tried = 0;
            foreach (double k in new[] { 1.0, 1.25, 1.5, 1.75, 2.0 })
                foreach (var screen in new[] { new System.Drawing.Rectangle(0, 0, 3840, 2160), new System.Drawing.Rectangle(-3840, -400, 3840, 2160), new System.Drawing.Rectangle(3840, -2160, 2560, 1440) })
                    foreach (string edge in new[] { "bottom", "top", "left", "right" })
                    {
                        int bar = (int)(48 * k), gap = (int)(12 * k); tried++;
                        var area = new System.Drawing.Rectangle(screen.X + (edge == "left" ? bar : 0), screen.Y + (edge == "top" ? bar : 0), screen.Width - (edge is "left" or "right" ? bar : 0), screen.Height - (edge is "top" or "bottom" ? bar : 0));
                        var at = Ui.Panel.Position(area, Ui.Panel.Corner(screen, area), 336, 500, k); var box = new System.Drawing.Rectangle(at.X, at.Y, (int)(336 * k), (int)(500 * k));
                        bool rightPlace = (edge == "top" ? box.Top == area.Top + gap : box.Bottom == area.Bottom - gap) && (edge == "left" ? box.Left == area.Left + gap : box.Right == area.Right - gap);
                        if (!area.Contains(box) || !rightPlace) wrong.Add($"{k} {screen} {edge}: {box}");
                    }
            Checks.Is(wrong.Count == 0, "panel placement: on the screen and by the clock at 100 to 200%, taskbar on every edge, negative coordinates", wrong.Count == 0 ? tried + " described screens" : string.Join(" / ", wrong));
            var work = new System.Drawing.Rectangle(-1920, 0, 1920, 1032); var mid = Ui.Panel.Position(work, new System.Drawing.Point(-960, 1070), 336, 500, 1);
            Checks.Is(mid.X == -960 - 168 && mid.Y == 1032 - 500 - 12, "panel placement: centred on a click away from the corner", mid);
            var low = new System.Drawing.Rectangle(0, 0, 1366, 720); var tall = Ui.Panel.Position(low, new System.Drawing.Point(1300, 750), 336, 500, 2);
            Checks.Is(tall.Y == 0 && tall.X == 1366 - 672 - 24, "panel placement: taller than the screen, its top stays in view", tall);
        }
        sealed class Steps : TextReader { string first, last; Action then; internal Steps(string f, Action t, string l = null) { first = f; then = t; last = l; } public override string ReadLine() { string line = first; first = null; if (line != null) return line; then?.Invoke(); then = null; line = last; last = null; return line; } }
    }

    internal static class Power
    {
        static readonly (Guid, bool)[] Watched = (from g in new[] { PowerPlan.MaxState, PowerPlan.MaxState1, PowerPlan.MinState, PowerPlan.MinState1, PowerPlan.Boost, PowerPlan.Preference, PowerPlan.Preference1 } from ac in new[] { true, false } select (g, ac)).ToArray();
        static string All() { var s = PowerPlan.Active(); return s + " " + string.Join(",", Watched.Select(w => PowerPlan.Read(s, w.Item1, w.Item2)?.ToString() ?? "-")); }
        const string SignIn = @"Software\Microsoft\Windows\CurrentVersion\RunOnce", Probe = "PerfLimiter.Check";
        static bool Listed(string name) { using var k = Registry.CurrentUser.OpenSubKey(SignIn); return k?.GetValue(name) != null; }
        static bool Once() => Listed("PerfLimiter.Restore");
        /// Windows runs and removes what stands under RunOnce when its desktop starts, and on a machine that was just made that can be during these checks.
        /// This harmless second entry, made before the change, shows it: if it is gone too, it was Windows.
        sealed class Marker : IDisposable
        {
            internal Marker() { using var k = Registry.CurrentUser.CreateSubKey(SignIn); k.SetValue(Probe, "cmd.exe /c exit"); }
            public void Dispose() { using var k = Registry.CurrentUser.CreateSubKey(SignIn); k.DeleteValue(Probe, false); }
        }
        /// Whether a restore waits for the next sign-in, or did until Windows emptied the list. Only while there is a Marker. If only our entry is missing, the answer is no.
        static bool Waits()
        {
            if (Once()) return true; if (!Checks.Until(() => !Listed(Probe), 10000)) return false;      // Windows takes the entries one after the other
            Checks.Info("Windows ran and removed the entries for the sign-in during this check"); return true;
        }
        // A 32-bit program asks for System32 and gets the 32-bit tools. Sysnative leads to Windows' own ones.
        static string Tool(string f) => Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Sysnative", f) : f;
        static string Cmd(string f, string a) { using var p = Checks.Start(Tool(f), a, true); string s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return s; }

        internal static void Run()
        {
            string before = All(); Checks.Info("plan " + before); var scheme = PowerPlan.Active();
            if (PowerPlan.Read(scheme, PowerPlan.MaxState, true) == null) { Checks.Info("SKIPPED: this machine's plan has no processor settings"); return; }
            using (new Marker())
            using (var e = new Engine())
            {
                Checks.Is(e.SetCpu(55, true) == null && PowerPlan.Read(scheme, PowerPlan.MaxState, true) == 55 && PowerPlan.Read(scheme, PowerPlan.MaxState, false) == 55 && PowerPlan.Read(scheme, PowerPlan.Boost, true) is 0 or null, "limit for the whole processor is in the Windows plan");
                Checks.Is(PowerPlan.Read(scheme, PowerPlan.MinState, true) <= 55, "the minimum never stands above the maximum", PowerPlan.Read(scheme, PowerPlan.MinState, true));
                string cfg = Cmd("powercfg.exe", "/query SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX"); Checks.Is(cfg.Contains("0x00000037"), "Windows' own powercfg shows the same value"); Checks.Is(e.Guard.Alive && Waits(), "recovery process runs, and a restore waits for the next sign-in");
                foreach (var p in Profile.All) { Checks.Is(e.SetProfile(p) == null, "profile " + p.Name); if (p.Id == "ai" && Checks.Elevated) { string q = Cmd("powercfg.exe", "/requests"); Checks.Is(q.IndexOf("Checks.exe", StringComparison.OrdinalIgnoreCase) >= 0, "Local AI keeps the PC awake, as Windows itself lists", q); } }
                Checks.Is(e.SetProfile(Profile.All[0]) == null && All() == before && !Once() && !PowerPlan.Changed && !e.Guard.Alive, "Balanced: every value is back, nothing is left running", All() == before ? null : All());
                if (Checks.Elevated) Checks.Is(Cmd("powercfg.exe", "/requests").IndexOf("Checks.exe", StringComparison.OrdinalIgnoreCase) < 0, "the PC may sleep again");
                else Checks.Info("SKIPPED: what keeps the PC awake, as Windows lists that only for an administrator");

                e.SetCpu(70, false); Cmd("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX 88"); for (int i = 0; i < 6; i++) e.Sample(); Checks.Is(PowerPlan.Read(scheme, PowerPlan.MaxState, true) == 88 && e.Profile == Profile.All[0] && !PowerPlan.Changed, "a change by somebody else wins");
                int was = int.Parse(before.Split(' ')[1].Split(',')[0]); Cmd("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX " + was); Checks.Is(All() == before, "and the rest is back to normal", All());
                // The same, but another limit is chosen before PerfLimiter has looked at the plan again.
                e.SetCpu(60, false); Cmd("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX 88"); string next = e.SetCpu(40, false);
                Checks.Is(next == null && PowerPlan.Read(scheme, PowerPlan.MaxState, true) == 40, "a new limit right after a change by somebody else is set", next);
                Checks.Is(e.SetProfile(Profile.All[0]) == null && PowerPlan.Read(scheme, PowerPlan.MaxState, true) == 88 && !PowerPlan.Changed, "and its release goes back to that change", PowerPlan.Read(scheme, PowerPlan.MaxState, true));
                Cmd("powercfg.exe", "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX " + was); Checks.Is(All() == before, "and the rest is as it was", All());

                e.SetCpu(40, true); var x = e.TryOut(); Checks.Is(x != null && PowerPlan.Read(scheme, PowerPlan.MaxState, true) == 40, "the effect check ends with the limit still on"); Checks.Is(e.LastEffect == x && x.Ran.Count == 4 && x.Ran.All(load => load.To > load.From) && x.Ran.Count(load => load.Set) == 2 && e.Cpu.Marks().Length == 4, "the effect check is kept and its four loads are marked for the graph"); Checks.Info($"effect of 40% without boost here: {x.Change:0.0}% less work, {x.MhzWith:0} instead of {x.MhzWithout:0} MHz" + (x.Clear ? "" : "  (no clear effect: virtual machines usually hide it)"));
            }
            Checks.Is(All() == before, "closing puts the plan back", All());
            using (var e = new Engine())
            { e.SetProfile(Profile.Find("saver")); using (var r = Checks.Start(Processes.OwnPath, "--restore")) r.WaitForExit(); for (int i = 0; i < 6; i++) e.Sample(); Checks.Is(All() == before && e.Profile == Profile.All[0] && !e.Changed, "restored from outside: the app shows Balanced, not a profile that is no longer on"); }

            // An effect check that can't go on names the reason. It is not the same as having nothing to compare.
            using (var e = new Engine())
            {
                var none = e.CheckEffect(200); Checks.Is(none.Result == null && !none.Stopped && none.Why == "There is nothing to compare right now.", "effect check: without a setting there is nothing to compare", none.Why);
                e.SetCpu(40, true); (Engine.Effect Result, string Why, bool Stopped) held; using (new FileStream(Data.File("restore.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) held = e.CheckEffect(200);
                Checks.Is(held.Result == null && held.Stopped && held.Why.StartsWith("The check stopped. ") && held.Why.Length > 100, "effect check: one that is stopped says why", held.Why); Checks.Is(e.ReleaseAll() == null && All() == before, "and everything goes back afterwards", All());
            }

            // Somebody else holds the record open, as a virus scanner does: it must neither be lost nor read as "nothing to do".
            using (var e = new Engine())
            {
                // The same second entry as in Marker. If it is gone too, it was Windows, and the record is written once more. If only ours is gone, the check fails.
                using var signIn = Registry.CurrentUser.CreateSubKey(SignIn); signIn.SetValue(Probe, "cmd.exe /c exit");
                e.SetCpu(60, false); string path = Data.File("restore.txt"), old = File.ReadAllText(path); bool threw = false;
                for (int i = 0; i < 3 && signIn.GetValue(Probe) == null; i++) { Checks.Info("Windows ran and removed the entries for the sign-in just now"); signIn.SetValue(Probe, "cmd.exe /c exit"); e.SetCpu(i % 2 == 0 ? 65 : 60, false); old = File.ReadAllText(path); Thread.Sleep(300); }
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) try { PowerPlan.Restore(); } catch (IOException) { threw = true; }
                bool there = File.Exists(path), same = there && File.ReadAllText(path) == old, once = Once(), swept = signIn.GetValue(Probe) == null; signIn.DeleteValue(Probe, false); if (swept) Checks.Info("Windows ran and removed the entries for the sign-in during this check");
                Checks.Is(threw && there && same && (once || swept), "a record that cannot be read is kept", $"refused {threw}, there {there}, unchanged {same}, waits for the next sign-in {once}, Windows emptied that list {swept}");
                Checks.Is(PowerPlan.LastRestore.Contains("did not finish"), "and the note for the report says that this restore did not finish", PowerPlan.LastRestore);
                var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None); var t = new Thread(() => { Thread.Sleep(400); f.Dispose(); }); t.Start(); Checks.Is(PowerPlan.Restore() && All() == before && !Once(), "and restored as soon as it can be read", All()); t.Join();
            }

            using (var owner = Checks.Start(Processes.OwnPath, "--own-power", true))
            { string said = owner.StandardOutput.ReadLine(); Checks.Is(said.StartsWith("on") && All() != before, "second copy changed the plan"); Checks.Stop(owner); Checks.Is(Checks.Until(() => All() == before && !PowerPlan.Changed), "after a crash the recovery process puts it back", All()); }
            // Another Windows account, signed in at the same time: here a second copy with a folder of its own.
            string folder = Path.Combine(Data.Folder, "other-account");
            Process Other() { var how = new ProcessStartInfo(Processes.OwnPath, "--own-power") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }; how.EnvironmentVariables["PERFLIMITER_DATA"] = folder; return Process.Start(how); }
            using (var e = new Engine())
            {
                Checks.Is(e.SetCpu(60, false) == null, "two accounts: the first one sets a limit"); string held = All();
                using (var second = Other()) { string said = second.StandardOutput.ReadLine(); Checks.Is(said.Contains("another Windows account") && All() == held && !File.Exists(Path.Combine(folder, "restore.txt")), "two accounts: the second one is refused with the reason, and changes and records nothing", said); Checks.Stop(second); }
                Checks.Is(e.SetProfile(Profile.All[0]) == null && All() == before, "two accounts: the first one gets the original values back", All());
                using (var second = Other()) { string said = second.StandardOutput.ReadLine(); Checks.Is(said.StartsWith("on ") && All() != before, "two accounts: after that the second one may", said); Checks.Is(e.SetCpu(60, false)?.Contains("another Windows account") == true && !PowerPlan.Changed, "two accounts: and now the first one has to wait"); Checks.Stop(second); }
                Checks.Is(Checks.Until(() => All() == before && !File.Exists(Path.Combine(folder, "restore.txt"))), "two accounts: the values of the second one are back too", All());
            }
            // A record left by a crash waits while another account has a change of its own in the plan.
            using (var owner = Checks.Start(Processes.OwnPath, "--own-power", true))
            {
                string said = owner.StandardOutput.ReadLine(); using (var g = Process.GetProcessById(int.Parse(said.Split(' ')[1]))) { g.Kill(); g.WaitForExit(); } Checks.Stop(owner);
                using (new EventWaitHandle(false, EventResetMode.ManualReset, PowerPlan.OwnerName)) Checks.Is(!PowerPlan.Restore() && PowerPlan.Changed && PowerPlan.LastRestore.Contains("put off"), "two accounts: an old record is kept while the other one has a change", PowerPlan.LastRestore);
                using (new EventWaitHandle(false, EventResetMode.ManualReset, PowerPlan.OwnerName)) using (var e = new Engine()) { string why = e.SetProfile(Profile.All[0]); Checks.Is(why?.Contains("another Windows account") == true && PowerPlan.Changed, "two accounts: Balanced says what the old record waits for", why); }
                Checks.Is(PowerPlan.Restore() && !PowerPlan.Changed && All() == before, "two accounts: and used once that is over", All());
            }

            using (new Marker())
            using (var owner = Checks.Start(Processes.OwnPath, "--own-power", true))
            {
                // The line comes after SetProfile has returned: the record is on the disk and the recovery process has answered.
                string said = owner.StandardOutput.ReadLine(); Checks.Is(said.StartsWith("on ") && PowerPlan.Changed && Waits(), "power cut: the second copy is ready, its change on record", said);
                using (var g = Process.GetProcessById(int.Parse(said.Split(' ')[1])))
                {
                    Checks.Info($"power cut, before: recovery process {g.Id} running {!g.HasExited}, app {owner.Id} running {!owner.HasExited}, record on disk {PowerPlan.Changed}, sign-in entry {Once()}");
                    g.Kill(); g.WaitForExit(); Checks.Stop(owner); Checks.Is(g.HasExited && owner.HasExited, "power cut: the recovery process and the app are both gone");
                    Checks.Info($"power cut, after: recovery process gone {g.HasExited}, app gone {owner.HasExited}, record on disk {PowerPlan.Changed}, sign-in entry {Once()}, last restore: {PowerPlan.LastRestore}");
                }
                Thread.Sleep(600);       // nobody is left who should put anything back
                string Who() => string.Join(", ", Process.GetProcesses().Where(p => p.ProcessName.ToLowerInvariant() is "explorer" or "runonce" or "userinit" or "checks").Select(p => { try { return p.ProcessName + " started " + (DateTime.Now - p.StartTime).TotalSeconds.ToString("0") + " s ago"; } catch (Exception) { return p.ProcessName; } }));
                Checks.Is(All() != before, "power cut: the changed values are still in the power plan", All() + "; " + Who());
                Checks.Is(PowerPlan.Changed, "power cut: the record of the old values is still on the disk", Data.Exists("restore.txt"));
                Checks.Is(Waits(), "power cut: a restore still waits for the next sign-in", Once() + "; " + Who());
                using var r = Checks.Start(Processes.OwnPath, "--restore"); r.WaitForExit();
                Checks.Is(r.ExitCode == 0, "the restore at the next sign-in ends without an error", r.ExitCode);
                Checks.Is(All() == before, "the restore at the next sign-in puts every value back", All());
                Checks.Is(!PowerPlan.Changed && !Once(), "and takes away its record and the sign-in entry", "record " + PowerPlan.Changed + ", sign-in entry " + Once());
                Checks.Is(PowerPlan.LastRestore.Contains(" 0 not put back yet"), "and notes how it ended", PowerPlan.LastRestore);
            }
        }
    }

    internal static class Limits
    {
        /// The three programs that use the processor most, apart from this one, over a second.
        static string Others(string app)
        {
            var a = Processes.Read().ToDictionary(p => p.Key, p => p.Cpu); Thread.Sleep(1000);
            string Name(int id) { try { using var p = Process.GetProcessById(id); return p.ProcessName; } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return "PID " + id; } }
            return string.Join(", ", Processes.Read().Where(p => p.Id != 0 && !string.Equals(Processes.PathOf(p.Id), app, StringComparison.OrdinalIgnoreCase)).Select(p => (p.Id, Ms: (p.Cpu - (a.TryGetValue(p.Key, out long o) ? o : 0)) / 10000)).OrderByDescending(x => x.Ms).Take(3).Select(x => $"{Name(x.Id)} {x.Ms} ms"));
        }
        internal static void Run()
        {
            string app = Checks.Worker("LoadOne"), other = Checks.Worker("LoadTwo"); int n = Environment.ProcessorCount; Processes.Workers = null;
            var a = Checks.Start(app, "--busy " + n); var b = Checks.Start(app, "--parent"); Thread.Sleep(700);
            using var e = new Engine(); var told = new List<string>(); e.Told += (t, m, _) => told.Add(t + ": " + m); e.Sample(); Thread.Sleep(500); e.Sample();
            try
            {
                Checks.Is(e.Table.Find(app)?.Parts.Count >= 3, "all processes of one program file are one app", e.Table.Find(app)?.Parts.Count); Checks.Is(e.Now.Cpu > 50, "processor load is measured", e.Now.Cpu);
                if (!Checks.Elevated) { Checks.Info("SKIPPED: the refusal of an elevated app, as this run has no administrator rights"); string plain = e.Limit(app, 20); Checks.Is(plain == null && e.RuleFor(app) is { Percent: 20, Covered: > 0 } && e.Limit(app, 0) == null, "an ordinary app is limited and released", plain); }
                else { string admin = e.Limit(app, 20); Checks.Is(admin?.Contains("administrator") == true && e.RuleFor(app) is null or { Percent: 0 }, "an elevated app is refused with the reason", admin); }
                Processes.Workers = Path.GetDirectoryName(app); Checks.Is(e.Limit(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), 20) != null && e.Limit(Processes.OwnPath, 20) != null && e.Limit("C:\\not\\there.exe", 20) != null, "Windows, PerfLimiter itself and closed apps are refused");
                // Before any limit. Another program may be busy just then, on Windows for Arm for longer than 18 seconds: so up to two minutes for a quiet moment.
                double free = 0; for (int i = 0; i < 20 && free <= 70; i++) { if (i > 0) Checks.Info("busy besides it: " + Others(app)); free = Checks.Use(app, 6000); }
                string bad = e.Limit(app, 20); Thread.Sleep(300); double limited = Checks.Use(app, 6000); var r = e.RuleFor(app); Checks.Is(bad == null && r.Covered == r.Total && r.Total >= 3, "limit covers every process", bad ?? r.Covered + " of " + r.Total);
                Checks.Is(e.Limit(app, 45) == null, "limit can be changed"); Thread.Sleep(300); double more = Checks.Use(app, 6000); using var late = Checks.Start(app, "--busy " + n); Thread.Sleep(200); e.Sample(); Thread.Sleep(300); double withLate = Checks.Use(app, 6000); Checks.Is(e.RuleFor(app).Total >= 4 && e.RuleFor(app).Covered == e.RuleFor(app).Total, "a process started later joins the same limit");
                Checks.Is(e.Limit(app, 0) == null, "release"); Thread.Sleep(300);
                double after = 0; for (int i = 0; i < 20 && after <= 70; i++) { if (i > 0) Checks.Info("busy besides it: " + Others(app)); after = Checks.Use(app, 6000); }      // a limit that stayed would hold it at 45 all the time
                Checks.Info($"CPU of the app: free {free:0.0}%, limit 20: {limited:0.0}%, limit 45: {more:0.0}%, with a late process {withLate:0.0}%, released {after:0.0}%");
                Checks.Is(free > 70 && limited is > 10 and < 26 && more is > 30 and < 52 && withLate < 52 && after > 70, "the app really gets this share, and all of it back", $"{free:0.0}, {limited:0.0}, {more:0.0}, {withLate:0.0}, {after:0.0}"); Checks.Is(!late.HasExited && !a.HasExited, "nothing was closed"); Checks.Stop(late);

                Checks.Is(e.Limit(app, 20) == null && e.Guard.Alive, "limit on again"); int id = e.Guard.Id; using (var g = Process.GetProcessById(id)) { g.Kill(); g.WaitForExit(); } e.Sample(); Checks.Is(e.Guard.Alive && e.Guard.Id != id && e.RuleFor(app).Percent == 20, "a lost recovery process is replaced, the limit stays"); 
                e.Alert(app, 1); e.Sample(); e.Sample(); Checks.Is(told.Count(t => t.Contains("memory")) == 1, "memory alert comes once", string.Join(" / ", told)); int Warned() => told.Count(t => t.Contains("memory")); e.RuleFor(app).Above = false; e.Sample(); bool calm = Warned() == 1; e.WarnAgain = 0; e.RuleFor(app).Above = false; e.Sample(); Checks.Is(calm && Warned() == 2, "crossing the line again warns only after a pause", Warned());
                e.WarnAgain = 0; e.Snooze(app, 60); e.Sample(); e.Sample(); Checks.Is(Warned() == 2 && e.SnoozeLeft(app) is > 59 and <= 60, "a snoozed memory alert stays quiet", Warned() + " warnings, " + e.SnoozeLeft(app).ToString("0.0") + " min left");
                e.RuleFor(app).SnoozedUntil = 0.001; e.Sample(); e.Sample(); Checks.Is(Warned() == 3 && e.SnoozeLeft(app) == 0, "and warns again, once, when the snooze is over", Warned()); e.WarnAgain = 600; e.Alert(app, 0);
                e.KeepRule(app, true); Checks.Is(new Settings().Rules.Count == 1, "a kept rule is saved"); Checks.Stop(a, b); foreach (var p in Process.GetProcessesByName("LoadOne")) Checks.Stop(p); Thread.Sleep(200); e.Sample(); Checks.Is(e.ActiveRules().Length == 0, "no limit without the app");
                using (var again = Checks.Start(app, "--busy " + n))
                {
                    // Ready: Windows lists the new process and it has used processor time. Only then does PerfLimiter look.
                    var clock = Stopwatch.StartNew(); Checks.Is(Checks.Until(() => Processes.Read().Any(p => p.Id == again.Id && p.Cpu > 0), 10000), "relaunch: the app is running under load", clock.ElapsedMilliseconds + " ms after the start");
                    // The control: before PerfLimiter has looked, nothing holds the new process back.
                    double uncapped = Checks.Free(app, 3000); Checks.Is(uncapped > 70, "relaunch: with the limit off it takes the whole processor", $"{uncapped:0.0}%");
                    Thread.Sleep(300); e.Sample(); var saved = e.RuleFor(app);
                    Checks.Info($"relaunch: PID {again.Id} started {again.StartTime:HH:mm:ss.fff}, PerfLimiter looked {DateTime.Now:HH:mm:ss.fff}, {Environment.ProcessorCount} processors, job reads back {saved?.Job?.Read()}%");
                    // The same process number with another start time is another process: no handle to limit it.
                    var real = Processes.Read().First(x => x.Id == again.Id); var stale = real; stale.Born--;
                    string refused = null; try { Processes.OpenForLimit(stale).Dispose(); } catch (InvalidOperationException x) { refused = x.Message; }
                    Checks.Is(refused == "The app has changed.", "relaunch: a reused process number with another start time is refused", refused ?? "a handle was given");
                    Checks.Is(e.ActiveRules().Length == 1, "relaunch: the saved rule is switched on", e.ActiveRules().Length + " rules");
                    Checks.Is(saved is { Covered: > 0 } && saved.Covered == saved.Total, "relaunch: every process of the app is under it", saved?.Covered + " of " + saved?.Total);
                    Checks.Is(saved?.Job != null && saved.Job.Contains(again.Handle), "relaunch: Windows says the new process is in the job of the limit");
                    Checks.Is(saved?.Job != null && saved.Job.Read() == 20, "relaunch: the job confirms 20%", saved?.Job?.Read());
                    Thread.Sleep(300); double kept = Checks.Use(app, 5000); Checks.Is(kept < 26, "a kept limit applies when the app starts again", $"{kept:0.0}% of the processor"); double second = Checks.Use(app, 5000), third = Checks.Use(app, 5000); Checks.Info($"relaunch, three windows under the limit: {kept:0.0}%, {second:0.0}%, {third:0.0}%; job reads back {saved?.Job?.Read()}%"); Checks.Is(e.ReleaseAll() == null && !e.Changed && !e.Guard.Alive, "release everything: nothing is limited any more"); for (int i = 0; i < 3; i++) e.Sample(); double freed = Checks.Free(app, 5000); Checks.Is(new Settings().Rules.Count == 1 && e.Paused == 1 && e.ActiveRules().Length == 0 && freed > 70, "the saved rule stays saved and leaves this running app alone", $"{freed:0.0}%"); Checks.Stop(again); Thread.Sleep(300); e.Sample(); }
                // A slow start: the process is there, and only takes processor time seconds later.
                using (var slow = Checks.Start(app, "--busy " + n + " 3000"))
                {
                    Thread.Sleep(300); e.Sample(); var rule = e.RuleFor(app);
                    Checks.Info($"slow start: PID {slow.Id} started {slow.StartTime:HH:mm:ss.fff}, PerfLimiter looked {DateTime.Now:HH:mm:ss.fff}");
                    Checks.Is(rule is { Covered: > 0 } && rule.Job.Contains(slow.Handle) && rule.Job.Read() == 20, "slow start: under the saved limit before it does any work", rule?.Job?.Read());
                    Thread.Sleep(3500); double later = Checks.Use(app, 5000); Checks.Is(later is > 10 and < 26, "slow start: held to its share once it works", $"{later:0.0}%"); Checks.Stop(slow); Thread.Sleep(300); e.Sample();
                }
                using (var fresh = Checks.Start(app, "--busy " + n)) { Thread.Sleep(300); e.Sample(); Checks.Is(e.ActiveRules().Length == 1 && e.Paused == 0, "opened anew, the app is under its saved rule again"); Checks.Is(e.Limit(app, 0) == null && e.ActiveRules().Length == 0 && new Settings().Rules.Count == 1, "Release for one app keeps the saved rule too"); e.Alert(app, 4000); Checks.Is(e.Forget(app) == null && e.RuleFor(app) is { Percent: 0, AlertMb: 4000 } && new Settings().Rules.All(x => x.StartsWith("0|4000|")), "Forget deletes the saved limit, the memory alert stays", string.Join(" ", new Settings().Rules.Select(x => x.Substring(0, 8)))); e.Alert(app, 0);
                    told.Clear(); Checks.Is(e.Limit(app, 30, 1) == null && e.RuleFor(app).Until > e.Now.At + 50, "a limit for some minutes has an end"); e.RuleFor(app).Until = 0.001; e.Sample(); Checks.Is(e.ActiveRules().Length == 0 && told.Any(t => t.Contains("time is over")) && !e.Guard.Alive, "and ends by itself, with a message", string.Join(" / ", told));
                    // “Every time” is still on from before. Without this the rule stays in the settings and is one more in the parts after this one.
                    Checks.Is(e.Forget(app) == null && new Settings().Rules.Count == 0, "the rule of this part is deleted", string.Join(" ", new Settings().Rules)); Checks.Stop(fresh); }

                using var w = Checks.Start(other, "--busy " + n); Thread.Sleep(400); using var owner = Checks.Start(Processes.OwnPath, "--own-limit \"" + other + "\" \"" + Path.GetDirectoryName(app) + "\"", true); string said = owner.StandardOutput.ReadLine(); Thread.Sleep(300);
                double held = Checks.Use(other, 5000); Checks.Stop(owner); Thread.Sleep(500); double back = Checks.Use(other, 1500); Checks.Is(said == "on" && held < 22 && back > 60 && !w.HasExited, "after a crash the app is free again within half a second", $"{said}, {held:0.0}% then {back:0.0}%"); Checks.Stop(w);
            }
            finally { Checks.Stop(a, b); foreach (string s in new[] { "LoadOne", "LoadTwo" }) foreach (var p in Process.GetProcessesByName(s)) Checks.Stop(p); }
        }
        /// The recovery process is lost after another limited app has closed, and one that can't be started at all.
        internal static void Lost()
        {
            string first = Checks.Worker("LoadSix"), second = Checks.Worker("LoadSeven"); var a = Checks.Start(first, "--busy 1"); var b = Checks.Start(second, "--busy 1");
            try
            {
                Checks.Is(Checks.Until(() => Processes.Read().Count(x => (x.Id == a.Id || x.Id == b.Id) && x.Cpu > 0) == 2, 10000), "lost guard: both workers run");
                using var e = new Engine(); var told = new List<string>(); e.Told += (t, m, _) => told.Add(m); e.Sample();
                bool Saved() => new Settings().Rules.Any(x => x.StartsWith("20|") && x.EndsWith(second, StringComparison.OrdinalIgnoreCase));
                string bad = e.Limit(first, 20) ?? e.Limit(second, 20) ?? e.SetCpu(90, false); e.KeepRule(second, true); Checks.Is(bad == null && Saved(), "lost guard: two apps are limited, one rule is saved, and the processor has a limit", bad);
                Checks.Stop(a); Thread.Sleep(200); e.Sample(); Checks.Is(e.RuleFor(first) == null, "lost guard: the first app has closed and its limit ended");
                int id = e.Guard.Id; using (var g = Process.GetProcessById(id)) { g.Kill(); g.WaitForExit(); }
                e.Sample(); Checks.Is(e.Guard.Alive && e.Guard.Id != id, "lost guard: a new recovery process runs");
                Checks.Is(e.RuleFor(second) is { Percent: 20, Covered: > 0 } rule && rule.Job.Read() == 20 && Saved(), "lost guard: the other app is still limited and its rule still saved", string.Join(" / ", told));

                told.Clear(); e.Guard.Broken = true; for (int i = 0; i < 11; i++) e.Sample();
                Checks.Is(e.RuleFor(second) is { Percent: 20, Covered: 0, Lost: true } off && off.Job.Read() == 0 && e.ActiveRules().Length == 0, "no guard: the limit is off and not shown as on");
                Checks.Is(Saved() && told.Count(t => t.Contains("The saved rule stays")) == 1, "no guard: the rule stays saved, and one message says so", string.Join(" / ", told));
                Checks.Is(!e.Woke().Any(x => x.Contains("CPU limit of")), "no guard: after sleep a limit that was off before is not reported as lost");
                e.Guard.Broken = false; for (int i = 0; i < 5; i++) e.Sample();
                Checks.Is(e.RuleFor(second) is { Percent: 20, Covered: > 0, Lost: false } on && on.Job.Read() == 20 && e.Guard.Alive, "no guard: once one can start, the limit is on again");
                Checks.Is(e.Forget(second) == null && e.ReleaseAll() == null && !e.Guard.Alive, "lost guard: everything is released");
            }
            finally { Checks.Stop(a, b); foreach (string s in new[] { "LoadSix", "LoadSeven" }) foreach (var p in Process.GetProcessesByName(s)) Checks.Stop(p); }
        }
        /// PerfLimiter and its recovery process are both ended while the limited app goes on running.
        internal static void Leftover()
        {
            string app = Checks.Worker("LoadEight"), args = "--own-limit \"" + app + "\" \"" + Path.GetDirectoryName(app) + "\""; var a = Checks.Start(app, "--busy " + Environment.ProcessorCount);
            try
            {
                bool Running(Process one) => Checks.Until(() => Processes.Read().Any(x => x.Id == one.Id && x.Cpu > 0), 10000);
                Checks.Is(Running(a), "both gone: the worker runs");
                using (var owner = Checks.Start(Processes.OwnPath, args, true))
                {
                    string said = owner.StandardOutput.ReadLine(); Checks.Is(said == "on" && Data.Exists("limited.txt"), "crash: the limit is on and noted on the disk", said);
                    Checks.Stop(owner); Checks.Is(Checks.Until(() => !Data.Exists("limited.txt")), "crash: the recovery process takes the limit off and the note away");
                }
                using (var owner = Checks.Start(Processes.OwnPath, args, true))
                {
                    string said = owner.StandardOutput.ReadLine(); using (var g = Process.GetProcessById(int.Parse(owner.StandardOutput.ReadLine()))) { g.Kill(); g.WaitForExit(); }
                    Checks.Stop(owner); Checks.Is(said == "on" && Data.Exists("limited.txt"), "both gone: the note is still there", said);
                }
                Checks.Info($"both gone: the app now gets {Checks.Use(app, 3000):0.0}% of the processor");
                using var e = new Engine(); var told = new List<string>(); e.Told += (t, m, _) => told.Add(m); for (int i = 0; i < 6; i++) e.Sample();
                Checks.Is(told.Count(t => t.Contains("15% limit")) == 1, "both gone: the next start says once that the app may still have the old limit", string.Join(" / ", told));
                string no = e.Limit(app, 60); Checks.Is(no?.Contains("open it again") == true && e.ActiveRules().Length == 0, "both gone: no new limit is shown as on", no);
                // Another app can be limited meanwhile. Its own note must not make it look like a leftover.
                string other = Checks.Worker("LoadNine"); using var b = Checks.Start(other, "--busy 1"); Checks.Is(Running(b), "both gone: another app runs"); e.Sample();
                string fine = e.Limit(other, 40); for (int i = 0; i < 4; i++) e.Sample();
                Checks.Is(fine == null && e.RuleFor(other) is { Percent: 40, Covered: > 0 } its && its.Job.Read() == 40 && e.Table.Find(other) is { Leftover: false, Blocked: null } && e.Table.Find(app).Leftover, "both gone: another app is limited as usual, and only the first one is named", fine ?? string.Join(" / ", told));
                Checks.Is(e.Limit(other, 0) == null && Data.Exists("limited.txt"), "both gone: its release keeps the note about the first one"); Checks.Stop(b);
                Checks.Stop(a); a = Checks.Start(app, "--busy 1"); Checks.Is(Running(a), "both gone: the app is opened again"); e.Sample();
                string bad = e.Limit(app, 60); Checks.Is(bad == null && e.RuleFor(app).Job.Read() == 60, "both gone: then it can be limited as usual", bad);
                Checks.Is(e.ReleaseAll() == null && !Data.Exists("limited.txt"), "both gone: a release leaves no note");
            }
            finally { Checks.Stop(a); foreach (string s in new[] { "LoadEight", "LoadNine" }) foreach (var p in Process.GetProcessesByName(s)) Checks.Stop(p); }
        }
        /// PerfLimiter quits and starts again while a released app goes on running, and once while the app is opened anew.
        internal static void Restart()
        {
            string app = Checks.Worker("LoadThree"); var a = Checks.Start(app, "--busy 1");
            try
            {
                bool Running(Process one) => Checks.Until(() => Processes.Read().Any(x => x.Id == one.Id && x.Cpu > 0), 10000);
                Checks.Is(Running(a), "restart: the worker runs");
                using (var e = new Engine()) { e.Sample(); string bad = e.Limit(app, 20); e.KeepRule(app, true); string left = e.ReleaseAll(); Checks.Is(bad == null && left == null && e.Paused == 1, "restart: a saved limit is set and then released", bad ?? left ?? e.Paused + " released"); }
                using (var e = new Engine()) { Checks.Is(e.Paused == 1, "restart: the release is read back"); e.Sample(); Thread.Sleep(300); e.Sample(); Checks.Is(e.RuleFor(app) is { Paused: true, Percent: 20, Covered: 0 } && e.ActiveRules().Length == 0, "restart: the app that is still running stays released"); }
                Checks.Stop(a); a = Checks.Start(app, "--busy 1"); Checks.Is(Running(a), "restart: the worker runs again");
                using (var e = new Engine()) { e.Sample(); Checks.Is(e.RuleFor(app) is { Paused: false, Percent: 20, Covered: > 0 }, "restart: opened anew while PerfLimiter was closed, the app gets its saved rule"); }
                // Released in the tray before PerfLimiter has read the processes even once: remembered all the same.
                using (var e = new Engine()) { string left = e.ReleaseAll(); Checks.Is(left == null && e.Paused == 1, "restart: released before the first reading", left ?? e.Paused + " released"); }
                using (var e = new Engine())
                {
                    Checks.Is(e.Paused == 1, "restart: that release is read back", e.Paused + " released"); e.Sample(); Thread.Sleep(300); e.Sample();
                    Checks.Is(e.RuleFor(app) is { Paused: true, Percent: 20, Covered: 0 } && e.ActiveRules().Length == 0, "restart: and the running app stays released"); Checks.Is(e.Forget(app) == null, "restart: the rule of this test is deleted");
                }
            }
            finally { Checks.Stop(a); foreach (var p in Process.GetProcessesByName("LoadThree")) Checks.Stop(p); }
        }
        /// An app that another program has already put into a job: limited inside it, or refused in words. Never silently.
        internal static void Nested()
        {
            string app = Checks.Worker("LoadFive"); var a = Checks.Start(app, "--busy " + Environment.ProcessorCount);
            try
            {
                Checks.Is(Checks.Until(() => Processes.Read().Any(x => x.Id == a.Id && x.Cpu > 0), 10000), "nested job: the worker runs");
                using var own = new RateJob(); own.Attach(a.Handle); Checks.Is(own.Contains(a.Handle), "nested job: it is in a job of its own first");
                using var e = new Engine(); e.Sample(); Thread.Sleep(300); e.Sample();
                string bad = e.Limit(app, 20);
                if (bad == null)
                {
                    var rule = e.RuleFor(app); Thread.Sleep(300); double held = Checks.Use(app, 5000);
                    Checks.Is(rule.Covered == rule.Total && rule.Job.Contains(a.Handle) && rule.Job.Read() == 20 && held is > 10 and < 26, "nested job: the limit covers the app and holds", $"{rule.Covered} of {rule.Total}, {held:0.0}%");
                }
                else Checks.Is(bad.Length > 10 && e.ActiveRules().Length == 0, "nested job: Windows refuses, the reason is said and no limit is claimed", bad);
                Checks.Is(e.Limit(app, 0) == null && e.ActiveRules().Length == 0, "nested job: release"); Thread.Sleep(300);
                // Other work on this PC can take the processor for a moment. A limit that was left behind would show every time.
                double after = 0; for (int i = 0; i < 3 && after <= 70; i++) after = Checks.Use(app, 5000);
                Checks.Is(after > 70 && !a.HasExited && own.Contains(a.Handle), "nested job: the app runs freely again, still in its own job", $"{after:0.0}%");
            }
            finally { Checks.Stop(a); foreach (var p in Process.GetProcessesByName("LoadFive")) Checks.Stop(p); }
        }
        /// The handler for waking up, called directly. No PC sleeps in this check.
        internal static void Wake()
        {
            string app = Checks.Worker("LoadFour"); var a = Checks.Start(app, "--busy 1");
            try
            {
                Checks.Is(Checks.Until(() => Processes.Read().Any(x => x.Id == a.Id && x.Cpu > 0), 10000), "wake: the worker runs");
                using var e = new Engine(); e.Sample();
                Checks.Is(e.Woke().Count == 0, "wake: with nothing changed there is nothing to report");
                Checks.Is(e.Limit(app, 20) == null && e.Woke().Count == 0, "wake: a limit that is still on is not reported");
                e.RuleFor(app).Job.Set(0); var lost = e.Woke(); Checks.Is(lost.Count == 1 && lost[0].Contains("CPU limit of"), "wake: a limit that is gone is named", string.Join(" / ", lost));
                e.Sample(); Checks.Is(e.RuleFor(app).Job.Read() == 20, "wake: and put back at the next reading"); Checks.Is(e.Limit(app, 0) == null, "wake: released");
                var card = new List<NvState> { new NvState { Uuid = "GPU-1", Limit = 200000 } };
                Checks.Is(Engine.GpuLost("GPU-1", 200000, card) == null && Engine.GpuLost("GPU-1", 150000, card) == "the GPU power limit is now 200 W" && Engine.GpuLost("GPU-2", 200000, card).Contains("not reported") && Engine.GpuLost("GPU-1", 200000, null) != null, "wake: a simulated card that lost its limit, or is gone, is named");
            }
            finally { Checks.Stop(a); foreach (var p in Process.GetProcessesByName("LoadFour")) Checks.Stop(p); }
        }
        // What 600 rounds of some work leave behind. The real check and its deliberate leaks are measured by this one method.
        static (long Bytes, int Handles, double Ms, double CpuMs) Left(Action round)
        {
            using var me = Process.GetCurrentProcess();
            long Private() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); me.Refresh(); return me.PrivateMemorySize64; }
            long m = Private(); int h = me.HandleCount; var w = Stopwatch.StartNew(); var c = me.TotalProcessorTime; for (int i = 0; i < 600; i++) round(); double each = w.Elapsed.TotalMilliseconds / 600; me.Refresh(); double cpu = (me.TotalProcessorTime - c).TotalMilliseconds / 600; long grown = Private() - m; me.Refresh(); return (grown, me.HandleCount - h, each, cpu);
        }
        internal static void Leaks()
        {
            using var e = new Engine(); for (int i = 0; i < 40; i++) { e.Sample(); Thread.Sleep(5); }
            var real = Left(e.Sample);
            Checks.Info($"one reading takes {real.Ms:0.0} ms, {real.CpuMs:0.0} ms of processor time"); Checks.Is(Checks.Steady(real.Bytes, real.Handles), "600 readings leave no memory or handles behind", $"{real.Bytes / 1024} KB, {real.Handles} handles");
            Thread.Sleep(1000); e.Sample(); Checks.Is(!double.IsNaN(e.Now.Cpu), "processor use after a second");
            var now = e.Now; bool Same(History h, Heat heat) { var last = h.Get(false).Last(); return last.At == now.At && last.Value.Equals(heat.Value) && last.Label == heat.Name; }
            Checks.Is(Same(e.ChipHeat, now.Chip) && Same(e.ZoneHeat, now.Firmware), "temperatures: value and graph come from the same reading of the same sensor", $"graphics {now.Chip.Name ?? "none"}, firmware zone {now.Firmware.Name ?? "none"}");
            string report = Report.Text(e); Checks.Info("\n" + report); Checks.Is(!report.Contains(Environment.UserName) && !report.Contains(Environment.MachineName), "the report names neither the person nor the PC");
            Checks.Is(report.Contains("Graphics chip temperature: ") && report.Contains("Firmware zone temperature, not the processor core: ") && (!now.Chip.Any || report.Contains(now.Chip.Name)) && (!now.Firmware.Any || report.Contains(now.Firmware.Name)) && !report.Contains("CPU temperature"), "the report labels both temperatures and calls no zone the processor");
            Checks.Is(report.Contains("Test method: values were read, no load was run"), "the report says how it was made");
            Checks.Is(report.Contains("\nMade 20") && report.Contains(" UTC from what Windows") && report.Contains("Last restore of power settings: "), "the report says when it was made and how the last restore ended");
            string to = Path.Combine(Data.Folder, "saved-report.txt"); Checks.Is(Report.Save(to, report) == null && File.ReadAllText(to) == report, "the saved report is the report, unchanged"); File.Delete(to);
            Checks.Is(Report.Save(Data.Folder, report)?.StartsWith("The report could not be saved. ") == true, "a report that can’t be saved says why");
            var missing = Report.Checks(e).Where(c => c.State == Support.Missing).ToList();
            Checks.Is(missing.All(c => c.Text.Length > 10 && Report.Why(c) == "Why unavailable? " + c.Text && report.Contains("[not available] " + c.Area + ": " + c.Text)), "everything that is not available says why", missing.Count + " not available here");
            Checks.Is(Report.Why(new Check { State = Support.Works, Text = "Through Windows." }) == "Through Windows.", "and what works is not called unavailable");

            // The leak checks must be able to fail. Each of these leaks on purpose and has to be caught.
            var managed = new List<byte[]>(); var one = Left(() => managed.Add(new byte[64 << 10]));
            Checks.Is(!Checks.Steady(one.Bytes, one.Handles) && one.Bytes >= 6 << 20, "a deliberate managed leak fails the memory check", $"{one.Bytes / 1024} KB"); managed.Clear();
            var native = new List<IntPtr>(); IntPtr Block(int size) { var p = Marshal.AllocHGlobal(size); for (int i = 0; i < size; i += 4096) Marshal.WriteByte(p, i, 1); return p; }
            var two = Left(() => native.Add(Block(64 << 10)));
            Checks.Is(!Checks.Steady(two.Bytes, two.Handles) && two.Bytes >= 6 << 20, "a deliberate native leak fails the memory check", $"{two.Bytes / 1024} KB"); foreach (var p in native) Marshal.FreeHGlobal(p); native.Clear();
            var events = new List<EventWaitHandle>(); var three = Left(() => events.Add(new ManualResetEvent(false)));
            Checks.Is(!Checks.Steady(three.Bytes, three.Handles) && three.Handles >= 20, "a deliberate handle leak fails the memory check", $"{three.Handles} handles"); foreach (var x in events) x.Dispose(); events.Clear();

            // The same for the trend over rounds, which judges the page changes in the interface test.
            using var me = Process.GetCurrentProcess(); var at = new List<(long Kb, int Handles, int Threads, long Own)> { Checks.Held(me) };
            for (int round = 0; round < 8; round++)
            {
                managed.Add(new byte[512 << 10]); native.Add(Block(4 << 20)); for (int i = 0; i < 8; i++) events.Add(new ManualResetEvent(false));
                at.Add(Checks.Held(me));
            }
            var slope = Checks.Slopes(at);
            Checks.Is(!Checks.Flat(slope.Own, slope.All, slope.Handles) && slope.Own >= 80 && slope.All >= 1500 && slope.Handles >= 2.5, "a deliberate leak in every round passes all three limits of the trend check", $"each round {slope.Own:0} KB of own objects, {slope.All:0} KB in all, {slope.Handles:0.0} handles");
            foreach (var p in native) Marshal.FreeHGlobal(p); foreach (var x in events) x.Dispose(); managed.Clear();
        }
    }
}
