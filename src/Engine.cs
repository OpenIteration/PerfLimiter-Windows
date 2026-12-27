// Measures, keeps the limits in place, and puts everything back.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace PerfLimiter
{
    internal sealed class Profile
    {
        internal string Id, Name, Glyph, Summary, Detail; internal int CpuMax = 100; internal int? Boost, Preference; internal bool Awake, PluggedInOnly;
        internal List<Want> Exact;      // the values of a goal, instead of those above
        internal static readonly Profile[] All =
        {
            new() { Id = "balanced", Name = "Balanced", Glyph = "\uE9D9", Summary = "Windows decides", Detail = "Changes nothing. Your own Windows power settings apply." },
            new() { Id = "gaming", Name = "Gaming", Glyph = "\uE7FC", Summary = "Quick to full speed", Detail = "While plugged in, asks the processor to raise its speed sooner and hold it longer. This isn’t overclocking: the maker’s limits stay in force.", Boost = 2, Preference = 0, PluggedInOnly = true },
            new() { Id = "ai", Name = "Local AI", Glyph = "\uE99A", Summary = "Long runs, no sleep", Detail = "Keeps the PC awake while PerfLimiter runs, so that a long job isn’t cut off, and prefers speed while plugged in. The screen may still turn off.", Boost = 1, Preference = 20, Awake = true, PluggedInOnly = true },
            new() { Id = "quiet", Name = "Quiet", Glyph = "\uE74F", Summary = "Processor boost off", Detail = "Asks Windows to switch processor boost off. That is a Windows policy, not a measured speed: “Check the effect” shows what it does here. It usually means less heat and slower short tasks.", Boost = 0, Preference = 60 },
            new() { Id = "saver", Name = "Power saving", Glyph = "\uE945", Summary = "Processor boost off, at most 60% processor state", Detail = "Processor boost off and the maximum processor state at 60%. That is a Windows policy, not a measured speed: “Check the effect” shows what it does here. Heavy work usually takes noticeably longer.", CpuMax = 60, Boost = 0, Preference = 90 },
        };
        internal static Profile Find(string id) => All.FirstOrDefault(p => p.Id == id);
        internal List<Want> Wants()
        {
            if (Exact != null) return new List<Want>(Exact);
            var w = new List<Want>(); void Add(Guid g, int v) => w.Add(new Want { Setting = g, Value = v, PluggedInOnly = PluggedInOnly });
            if (CpuMax < 100) { Add(PowerPlan.MaxState, CpuMax); Add(PowerPlan.MaxState1, CpuMax); }
            if (Boost is int b) Add(PowerPlan.Boost, b);
            if (Preference is int e) { Add(PowerPlan.Preference, e); Add(PowerPlan.Preference1, e); }
            return w;
        }
    }

    // A minute or two in detail, an hour in steps of about ten seconds. In memory only.
    internal sealed class History
    {
        /// Seconds between two readings from which on the time between them counts as not read, as after sleep. Usually there is a reading every one to three seconds.
        internal const double Late = 6;
        /// From: where the time begins that the value stands for. A point that begins after the one before it has ended follows a gap.
        /// Key: which sensor it was. Two sensors can have the same name (Label).
        internal struct Point { internal double From, At, Value; internal string Label, Key; }
        readonly List<Point> fine = new(), coarse = new(); double sum, start, begun = double.NaN, last = double.NegativeInfinity; int n;      // start, begun: where the open step starts, and when it was opened
        string from, label;
        /// source: which sensor it is. Another sensor starts a new line, so that two sensors never look like one curve.
        /// name: what the sensor is called, kept with every point for the graph's tooltip and screen readers.
        internal void Add(double at, double v, string source = null, string name = null)
        {
            lock (fine)
            {
                // A step ends at its last real reading. What comes after a gap or from another sensor never gets into the same average.
                bool none = double.IsNaN(v), joined = fine.Count > 0 && !double.IsNaN(fine[fine.Count - 1].Value);
                if (fine.Count > 0 && from != source || joined && at - last > Late) { Close(); Missing(at); joined = false; } else if (none && joined) Close();
                double since = joined ? last : Math.Max(last, at - 1); from = source; label = name; last = at;
                fine.Add(new Point { From = since, At = at, Value = v, Label = name, Key = source }); fine.RemoveAll(p => p.At < at - 125);
                if (none) { if (double.IsNaN(begun)) begun = at; if (at - begun >= 10) { Step(new Point { From = at, At = at, Value = double.NaN }); begun = at; } return; }
                if (n == 0) { start = since; begun = joined ? since : at; }
                sum += v; n++; if (at - begun >= 10) Close();
            }
        }
        void Close() { if (n > 0) Step(new Point { From = start, At = last, Value = sum / n, Label = label, Key = from }); sum = n = 0; begun = double.NaN; }
        void Step(Point p) { coarse.Add(p); coarse.RemoveAll(x => x.At < p.At - 3610); }
        void Missing(double at) { var p = new Point { From = at, At = at, Value = double.NaN }; fine.Add(p); Step(p); }
        internal Point[] Get(bool hour) { lock (fine) return (hour ? coarse : fine).ToArray(); }
        /// No readings were taken here: the line stops instead of running straight across.
        internal void Gap(double at) { lock (fine) { if (fine.Count == 0) return; Close(); Missing(at); last = at; } }
        /// A span of engine time with something to say about it, such as a measurement. Kept as long as the hour view goes back.
        internal struct Mark { internal double From, To; internal bool Strong; internal string Label; }
        readonly List<Mark> marks = new();
        internal void Note(double from, double to, bool strong, string label) { lock (fine) { marks.RemoveAll(m => m.To < from - 3610); marks.Add(new Mark { From = from, To = to, Strong = strong, Label = label }); } }
        internal Mark[] Marks() { lock (fine) return marks.ToArray(); }
    }

    // What should happen to one app. Saved only if the person wants it every time.
    internal sealed class Rule
    {
        internal string Path, Name; internal int Percent; internal long AlertMb; internal bool Keep, KeepAlert;      // Keep: the limit is saved. KeepAlert: the memory alert is; always with Keep, and still after "Forget the saved rule"
        internal RateJob Job; internal int Covered, Total; internal string Problem; internal bool Above, Paused; internal double Until, WarnedAt = -1e9;      // Paused: released by hand, on again when the app is opened anew. Until: engine time, 0 = no end
        internal double SnoozedUntil;      // engine time until which the memory warning stays quiet
        internal long Since; internal bool Restored;      // Since: start time of the app's newest process at the release, or the release itself if none was seen. Restored: not yet compared with the app at a reading after the release
        internal readonly HashSet<(int, long)> Refused = new();
        internal HashSet<(int, long)> Noted = new(); internal int NotedPercent;      // what LimitNotes has on the disk for this rule
        internal bool Lost;      // a saved limit that could not be kept: not in force, and tried again
        internal int? Stored;      // the saved percent while a limit for some minutes is in force in its place. null: Percent is the saved one
        internal int Kept => Keep ? Stored ?? Percent : 0;      // what the settings file has; 0: no limit is saved
        internal bool Saved => Kept > 0 || KeepAlert && AlertMb > 0;
        internal string Line => string.Join("|", Kept, AlertMb, Path);
        /// Under "Every time this app runs": whether something is saved, or what is still missing.
        internal static string KeepText(Rule r) => r is not { Keep: true } ? "Off: the limit ends with the app." : r.Kept > 0 ? r.Stored is { } own && r.Percent > 0 && own != r.Percent ? $"Saved: at most {own}% whenever this app runs. The {r.Percent}% now is only for some minutes." : "Saved: the limit applies whenever this app runs."
            : r.Percent > 0 ? "Not saved yet: a limit for some minutes is not kept. Choose “While it runs” and press Limit CPU to save this rule." : "Not saved yet. Press Limit CPU to save this rule.";
        /// Under the memory alert: how long it lasts.
        internal static string AlertText(Rule r) => "A message, nothing else. The app keeps its memory." + (r is not { AlertMb: > 0 } ? "" : r.KeepAlert ? " Saved, also for the next start of PerfLimiter." : " It lasts until PerfLimiter quits. “Every time this app runs” saves it too.");
        /// A memory size in GB as typed, with a decimal point or a decimal comma whatever the PC's region says. Three digits after it would be a thousands separator, so that is refused.
        internal static bool TryGigabytes(string text, out double gb)
        {
            gb = 0; string t = (text ?? "").Trim().Replace(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, ".");      // the box is filled in with the sign of the region, which can be another one still
            return System.Text.RegularExpressions.Regex.IsMatch(t, @"^([0-9]{1,4}|[0-9]{0,4}[.,][0-9]{1,2})$") && double.TryParse(t.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out gb) && gb >= .1 && gb <= 4096;
        }
        internal static Rule Parse(string line)
        {
            var p = line.Split(new[] { '|' }, 3);
            return p.Length == 3 && int.TryParse(p[0], out int c) && long.TryParse(p[1], out long m) && p[2].Length > 3 && (c == 0 || c is >= 5 and <= 95) && m is >= 0 and < 1 << 24 && p[2].IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0
                ? new Rule { Percent = c, AlertMb = m, Path = p[2], Name = System.IO.Path.GetFileNameWithoutExtension(p[2]), Keep = c > 0, KeepAlert = true } : null;
        }
    }

    internal sealed class Reading
    {
        internal double At, Cpu = double.NaN, Mhz = double.NaN, CpuWatts = double.NaN, Zone = double.NaN, Memory = double.NaN; internal string ZoneName;
        internal List<KeyValuePair<string, double>> Zones = new(), Meters = new(); internal DateTime Taken = DateTime.UtcNow;
        internal Heat Chip = new() { Value = double.NaN }, Firmware = new() { Value = double.NaN };      // graphics chip and firmware zone, never one in place of the other
        internal long MemoryUsed, MemoryTotal, CommitUsed, CommitTotal; internal BatteryState Battery; internal int Processes;
    }

    // One named temperature sensor. The graphics chip and the firmware zone each have their own: tile, graph and report take them from the same reading.
    internal struct Heat
    {
        internal double Value; internal string Key, Name; internal bool Zone, Any;
        /// The hottest graphics chip. Only without one, the hottest firmware zone: a zone is no known place, and some never change.
        /// The sensor shown before stays until another one is 3 degrees hotter; otherwise two equal cards would swap places every second.
        internal static Heat Pick(string before, IEnumerable<(string Key, string Name, double C)> chips, IEnumerable<KeyValuePair<string, double>> zones)
        {
            var all = chips.Where(c => !double.IsNaN(c.C)).Select(c => new Heat { Value = c.C, Key = c.Key, Name = c.Name, Any = true }).ToList();
            if (all.Count == 0) all = zones.Where(z => !double.IsNaN(z.Value)).Select(z => new Heat { Value = z.Value, Key = "zone " + z.Key, Name = z.Key, Zone = true, Any = true }).ToList();
            if (all.Count == 0) return new Heat { Value = double.NaN }; var top = all.OrderByDescending(h => h.Value).First(); var same = all.Find(h => h.Key == before);
            return same.Any && same.Value > top.Value - 3 ? same : top;
        }
        /// Two series: the graphics chip and the firmware zone. Neither ever stands in for the other.
        internal static (Heat Chip, Heat Firmware) Series(Heat chipBefore, Heat zoneBefore, IEnumerable<(string Key, string Name, double C)> chips, IEnumerable<KeyValuePair<string, double>> zones) =>
            (Pick(chipBefore.Key, chips, new KeyValuePair<string, double>[0]), Pick(zoneBefore.Key, Array.Empty<(string, string, double)>(), zones));
    }

    internal sealed partial class Engine : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Mem { internal uint Size, Percent; internal ulong Physical, Free, Page, FreePage, Virtual, FreeVirtual, Extended; }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem m);

        internal static readonly string CpuName; internal static readonly int BaseMhz;
        static Engine()
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            CpuName = System.Text.RegularExpressions.Regex.Replace(k?.GetValue("ProcessorNameString") as string ?? "Unknown processor", @"\s+", " ").Trim(); BaseMhz = k?.GetValue("~MHz") as int? ?? 0;
        }

        internal readonly Settings Settings = new(); internal readonly Gpus Gpus; internal readonly AppTable Table = new(); internal readonly Guard Guard = new(); internal readonly GpuLimit GpuLimit = new();
        internal readonly History Cpu = new(), Memory = new(), Gpu = new(), ChipHeat = new(), ZoneHeat = new(), Power = new(); internal readonly List<Rule> Rules = new();
        /// When a limit, the profile or the power source changed, for the page Replay.
        internal readonly Replay.Log Past = new();
        internal Reading Now { get; private set; } = new(); internal Profile Profile { get; private set; } = Profile.All[0]; internal bool Custom { get; private set; }
        internal readonly Counters Counters = new(("speed", @"\Processor Information(_Total)\% Processor Performance"), ("engines", @"\GPU Engine(*)\Utilization Percentage"),
            ("dedicated", @"\GPU Adapter Memory(*)\Dedicated Usage"), ("shared", @"\GPU Adapter Memory(*)\Shared Usage"), ("own", @"\GPU Process Memory(*)\Dedicated Usage"),
            ("zone", @"\Thermal Zone Information(*)\High Precision Temperature"), ("meter", @"\Energy Meter(*)\Power"));

        /// On the worker thread, after every reading.
        internal event Action Updated;
        /// A message for the person, and whether it is a problem.
        internal event Action<string, string, bool> Told;
        /// What is built in and connected. Null until somebody asks for it.
        internal Inventory Hardware { get; set; }
        internal Inventory Look() { var v = Inventory.Read(); Hub = null; Rescan(); return Hardware = v; }
        /// Looks for graphics adapters again. Not while a reading is under way; Windows reports a change more than once, so a missed one comes again.
        /// Devices came or went and nothing shows them now: the next look reads the PC anew.
        internal void Forget() { Hardware = null; Hub = null; }
        internal bool Rescan() { if (!Monitor.TryEnter(gate, 500)) return false; try { return !closed && Gpus.Rescan(visible); } finally { Monitor.Exit(gate); } }
        /// What a Commander PRO answered when the person last asked, and forgotten with the next scan.
        internal Commander.State Hub { get; private set; }
        internal string AskHub() { var (s, bad) = Commander.Look(Hardware ?? Look()); Hub = s; return bad; }

        // ---- a fan that was made faster. Nothing in this version can start that (Commander.Qualified is empty). The ways back
        // are in place first: the reading loop watches it, and release, sleep, sign-out, a crash and the next start put it back.
        Commander cooling; double cooledAt;
        internal Func<IHidPort> OpenCooling = Commander.OpenHere; internal Func<string> CoolingOwner = Commander.OwnerHere;
        /// Takes over a controller on which a fan was just set, and watches it from now on.
        internal void Watch(Commander set) { lock (gate) { Guard.Protect(); cooling = set; cooledAt = 0; } }
        /// Something is set faster, or may still be: there is something to put back.
        internal bool CoolingPending => Stand.Fan;
        /// It was set and the way back was not confirmed.
        internal bool RestorePending => Stand.Unsure;
        /// Puts the fan setting from before back. Null when done or nothing was set, otherwise the reason.
        internal string RestoreCooling()
        {
            using (First())
            {
                try
                {
                    if (cooling is not { } c) return Commander.RecoverFromNote(OpenCooling, CoolingOwner);
                    try { return c.Release(); } finally { DropCooling(); }
                }
                // The note about it is held by another program: it stays, and the next try reads it again.
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "Restore unconfirmed: " + e.Message; }
            }
        }
        void DropCooling() { cooling?.Dispose(); cooling = null; if (!closed && !NeedsGuard) Guard.End(); }
        /// After every reading while a fan is set. A long gap means the readings were old: then the setting goes back.
        internal void CoolingTick(double now)
        {
            lock (gate)
            {
                if (closed || cooling is not { } c) return;
                bool late = cooledAt > 0 && now - cooledAt > 30; cooledAt = now;
                string said = late ? "The readings stopped for a while. " + (c.Release() ?? "The setting before is back.") : c.Tick(now, CoolingOwner());
                if (c.Now == null) DropCooling(); else if (!Guard.Alive) Guard.Protect();
                if (said != null) Tell("Cooling", said, true);
            }
        }
        /// A device came or went. A new connection is opened and asked; a note from before is acted on.
        internal string CoolingDevices(double now = double.NaN)
        {
            lock (gate)
            {
                if (closed) return null;
                if (cooling is not { } c) return Commander.RecoverFromNote(OpenCooling, CoolingOwner);
                if (CoolingOwner() != null || OpenCooling() is not { } fresh) return null;       // the next reading says what is wrong
                string said = c.Reconnect(fresh, double.IsNaN(now) ? clock.Elapsed.TotalSeconds : now); if (c.Now == null) DropCooling(); return said;
            }
        }

        internal readonly Statistics Statistics = new();
        internal Scan Scan(Reading r = null)
        {
            var s = PerfLimiter.Scan.Make(Hardware ?? Look(), r ?? Now, Gpus.All, Hub, Bios, PowerOnly);
            var raised = cooling?.Now;      // read without the lock: the window must not wait for a measurement to end
            foreach (var c in GpuLimit.Cards) PerfLimiter.Scan.Mark(s, Gpus.All, c.Uuid, c.Milliwatts, null, false);
            PerfLimiter.Scan.Mark(s, Gpus.All, null, 0, raised, raised == null && Commander.Noted);
            Statistics.Apply(s, DateTime.UtcNow); return s;
        }
        /// One line about cooling for the small panel. It asks no device anything.
        internal string CoolingLine(Reading r) { var raised = cooling?.Now; return Cooled(raised, raised == null && Commander.Noted, r.Chip.Value, Gpus.All.Select(g => g.FanRpm).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max()); }
        internal static string Cooled(Commander.Raised raised, bool pending, double chip, double rpm)
        {
            if (raised != null) return $"Cooling: a fan is faster for now, at {raised.Ours}%.";
            if (pending) return "Cooling: restore pending.";
            var read = new List<string>(); if (!double.IsNaN(chip)) read.Add($"graphics {chip:0} °C"); if (!double.IsNaN(rpm)) read.Add($"graphics fan {rpm:0} rpm");
            return "Cooling: not changed by PerfLimiter. " + (read.Count == 0 ? "No compatible readings found." : char.ToUpperInvariant(read[0][0]) + string.Join(", ", read).Substring(1) + ".");
        }
        /// What the active power plan says right now, next to what the chosen profile asked for. It reads only.
        internal List<(string Label, string Value)> PowerState()
        {
            var p = Profile;
            try { var scheme = PowerPlan.Active(); return PlanState.Lines(Battery.Mains, PowerPlan.NameOfScheme(scheme), (s, ac) => PowerPlan.Read(scheme, s, ac), p.Wants()); }
            catch (Win32Exception e) { return new() { ("Power plan", "Windows didn’t answer. " + e.Message) }; }
        }
        /// Fans the person saw in the BIOS.
        internal List<Seen> Bios { get => Seen.Read(Settings["bios"]); set => Settings["bios"] = Seen.Write(value); }
        /// Devices pinned to the top of the Cooling page.
        internal List<string> Pinned { get => Shelf.Read(Settings["pinned"]); set => Settings["pinned"] = Shelf.Write(value); }
        /// Fans the person described as connected to the power supply only.
        internal List<string> PowerOnly { get => Powered.Read(Settings["powered"]); set => Settings["powered"] = Powered.Write(value); }
        internal double ZoneLow = double.NaN, ZoneHigh = double.NaN;
        readonly ChargeReminder reminder = new();

        readonly object gate = new(); readonly Timer timer; readonly Stopwatch clock = Stopwatch.StartNew(); long lastIdle, lastAll; int ticks; bool visible = true, closed; long batteryAt = -100000;
        internal readonly string StartNote; readonly bool looks;

        // ---- who goes first. An effect check holds the engine for about seven seconds. Whoever wants to change something says so before
        // waiting: the check sees it within a moment and ends. The window never waits at all, it shows how things stood last.
        int hurry, releasing;
        sealed class Turn : IDisposable
        {
            readonly Engine e;
            internal Turn(Engine e, bool release)
            {
                this.e = e; Interlocked.Increment(ref e.hurry); if (release) Interlocked.Increment(ref e.releasing);
                Monitor.Enter(e.gate); Interlocked.Decrement(ref e.hurry); if (release) Interlocked.Decrement(ref e.releasing);
            }
            public void Dispose() { try { e.Publish(); } finally { Monitor.Exit(e.gate); } }
        }
        /// release: everything goes back, so a check that ends for it need not set the values again.
        Turn First(bool release = false) => new(this, release);
        /// How things stand, for the window, the tray icon and the small panel.
        internal sealed class Standing { internal bool Changed, Owed, Fan, Unsure; internal int Paused; internal Rule[] Rules = new Rule[0], Active = new Rule[0]; }
        Standing standing = new();
        /// Live when the engine is free. While a reading or an effect check holds it, how things stood just before.
        internal Standing Stand { get { if (Monitor.TryEnter(gate)) try { Publish(); } finally { Monitor.Exit(gate); } return Volatile.Read(ref standing); } }
        void Publish()
        {
            bool plan = PowerPlan.Changed, fan = cooling?.Now != null, noted = Commander.Noted; var active = Rules.Where(r => r.Percent > 0 && r.Covered > 0).ToArray();
            Volatile.Write(ref standing, new Standing
            {
                Changed = Profile != Profile.All[0] || Awake.On || plan || GpuLimit.On || fan || active.Length > 0, Owed = Profile == Profile.All[0] && plan,
                Fan = fan || noted, Unsure = !fan && noted, Paused = Rules.Count(r => r.Paused), Rules = Rules.ToArray(), Active = active,
            });
        }

        /// only: for a report. It reads, and neither restores nor changes anything: another copy may be running and have its limits in place.
        internal Engine(INv nv = null, bool only = false)
        {
            looks = only; Gpus = new Gpus(nv ?? Nvml.Open()); timer = new Timer(_ => Tick(), null, Timeout.Infinite, Timeout.Infinite);
            if (only) { leftover = new(); return; }
            // Values an earlier run could not put back, for example after a power cut.
            try { if (PowerPlan.Changed) StartNote = PowerPlan.Restore() ? "The last run ended early. Your Windows power settings are back to normal." : "Some Windows power settings from the last run could not be put back yet. PerfLimiter tries again every half minute."; }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or Win32Exception) { StartNote = "Could not check the power settings of the last run. PerfLimiter tries again every half minute. " + e.Message; }
            foreach (string l in Settings.Rules) if (Rule.Parse(l) is { } r) Rules.Add(r);
            // Saved limits that were released by hand stay released, as long as their app has not been opened anew.
            string[] released; try { released = Data.Read(Released); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { released = new string[0]; }
            foreach (string line in released)
                if (line.Split(new[] { '|' }, 2) is { Length: 2 } p && long.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out long since) && since > 0 && RuleFor(p[1]) is { Percent: > 0 } kept)
                { kept.Paused = kept.Restored = true; kept.Since = since; }
            leftover = Earlier(); powerAgain = DateTime.UtcNow.AddSeconds(30);
        }
        internal void Start() { Schedule(1); if (Commander.Noted && RestoreCooling() is { } no) Tell("Cooling", no, true); if (Settings.Is("profile.keep") && Profile.Find(Settings["profile"]) is { } p && p != Profile.All[0] && SetProfile(p) is { } bad) Tell(p.Name, "Could not switch this profile on. " + bad, true); }

        // Once a second while somebody is looking. Every three seconds in the tray; every second again while a limit or an alert needs it.
        int Interval => visible || cooling != null || Rules.Any(r => r.Percent > 0 && !r.Paused) ? 1000 : 3000;
        internal bool Visible { get => visible; set { if (visible == value) return; visible = value; if (value) Schedule(1); } }
        void Schedule(int ms) { try { timer.Change(ms, Timeout.Infinite); } catch (ObjectDisposedException) { } }

        void Tick()
        {
            bool ran = false;
            try { if (Volatile.Read(ref hurry) == 0 && Monitor.TryEnter(gate, 0)) try { if (closed) return; ran = true; Fail(); Sample(); CoolingTick(clock.Elapsed.TotalSeconds); GoalTick(DateTime.UtcNow); AwakeTick(DateTime.UtcNow); Publish(); Over("PerfLimiter"); } finally { Monitor.Exit(gate); } }
            catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or COMException) { TellOnce("PerfLimiter", "A reading failed. " + e.Message, "A reading failed, so the numbers may be old. " + e.Message); }
            if (ran) Updated?.Invoke();
            if (!closed) Schedule(Interval);
        }
        internal void Sample()
        {
            lock (gate)
            {
                var r = new Reading { At = clock.Elapsed.TotalSeconds };
                if (GetSystemTimes(out long idle, out long k, out long u))
                {
                    long all = k + u - lastAll; if (lastAll > 0 && all > 0) r.Cpu = Math.Min(100, Math.Max(0, 100.0 * (all - (idle - lastIdle)) / all));
                    lastAll = k + u; lastIdle = idle;
                }
                var m = new Mem { Size = (uint)Marshal.SizeOf(typeof(Mem)) };
                if (GlobalMemoryStatusEx(ref m) && m.Physical > 0)
                { r.MemoryTotal = (long)m.Physical; r.MemoryUsed = (long)(m.Physical - m.Free); r.Memory = 100.0 * r.MemoryUsed / r.MemoryTotal; r.CommitTotal = (long)m.Page; r.CommitUsed = (long)(m.Page - m.FreePage); }
                Dictionary<int, double> busy = null; Dictionary<int, long> own = null; Dictionary<string, double> load = null; Dictionary<string, List<KeyValuePair<string, double>>> kinds = null; List<KeyValuePair<string, double>> dedicated = null, shared = null;
                if (Counters.Collect())
                {
                    if (Counters.Read("speed") is { Count: > 0 } s && BaseMhz > 0 && s[0].Value > 0) r.Mhz = BaseMhz * s[0].Value / 100;
                    if (Counters.Read("engines") is { } e) { (load, busy) = PerfLimiter.Gpus.Busy(e); kinds = PerfLimiter.Gpus.Engines(e); }
                    dedicated = Counters.Read("dedicated"); shared = Counters.Read("shared");
                    if (Counters.Read("own") is { } o) { own = new(); foreach (var v in o) if (PerfLimiter.Gpus.Split(v.Key, out int pid, out _, out _) && pid > 0) own[pid] = (own.TryGetValue(pid, out long x) ? x : 0) + (long)v.Value; }
                    if (Counters.Read("zone") is { } z)
                        foreach (var v in z) { double c = v.Value / 10 - 273.15; if (c is > 5 and < 125 && v.Key != "_Total" && r.Zones.All(x => x.Key != v.Key.TrimStart('\\'))) { r.Zones.Add(new(v.Key.TrimStart('\\'), c)); if (!(c <= r.Zone)) { r.Zone = c; r.ZoneName = v.Key.TrimStart('\\'); } } }
                    if (Counters.Read("meter") is { } w)
                    { double mw = 0; foreach (var v in w) if (v.Key.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0 && v.Key.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase)) mw += v.Value; r.Meters = w.Where(v => v.Key != "_Total" && v.Value is > 0 and < 2e6).GroupBy(v => v.Key).Select(g => g.First()).ToList(); if (mw is > 0 and < 2e6) r.CpuWatts = mw / 1000; }
                }
                if (!double.IsNaN(r.Zone)) { ZoneLow = double.IsNaN(ZoneLow) ? r.Zone : Math.Min(ZoneLow, r.Zone); ZoneHigh = double.IsNaN(ZoneHigh) ? r.Zone : Math.Max(ZoneHigh, r.Zone); }
                Gpus.Update(load, dedicated, shared, visible);
                GpuLimit.Compare(Gpus.All.Select(g => g.Nv));
                foreach (var g in Gpus.All) g.Engines = kinds != null && kinds.TryGetValue(g.Luid, out var mine) ? mine : null;
                // Asking a battery wakes its controller: every five seconds is enough.
                if (clock.ElapsedMilliseconds - batteryAt >= 5000 || Now.Battery == null && ticks < 2) { batteryAt = clock.ElapsedMilliseconds; r.Battery = Battery.Read(); } else r.Battery = Now.Battery;
                discharge.Add(r.Battery);
                Table.Update(busy, own); r.Processes = Table.Apps.Sum(a => a.Parts.Count);
                Cpu.Add(r.At, r.Cpu); Memory.Add(r.At, r.Memory); Gpu.Add(r.At, Gpus.All.Count == 0 ? double.NaN : Gpus.All.Max(g => double.IsNaN(g.Load) ? -1 : g.Load) is >= 0 and var top ? top : double.NaN);
                (r.Chip, r.Firmware) = Heat.Series(Now.Chip, Now.Firmware, Gpus.All.Select(g => (g.Luid, g.Name, g.Temperature)), r.Zones);
                ChipHeat.Add(r.At, r.Chip.Value, r.Chip.Key, r.Chip.Name); ZoneHeat.Add(r.At, r.Firmware.Value, r.Firmware.Key, r.Firmware.Name); Power.Add(r.At, r.CpuWatts);
                Now = r; ticks++; Leftovers();
                if (reminder.Check(r.Battery, Settings.Is("charge.remind")) is { } unplug) Tell("Battery", unplug, false);
                Keep();
                Past.See(r.At, Replay.Facts(Profile, Custom, Rules, GpuLimit.On ? GpuLimit.Milliwatts : 0, r.Battery));
            }
        }

        internal double WarnAgain = 600;      // seconds between two memory warnings for one app
        internal const int SnoozeMinutes = 60;
        const string Released = "released.txt";

        // ---- limits of an earlier run that ended together with its recovery process. Only the end of the app ends them.
        List<LimitNotes.Line> leftover;      // null: the list could not be read yet
        readonly HashSet<string> named = new(StringComparer.OrdinalIgnoreCase);
        static List<LimitNotes.Line> Earlier() { try { return LimitNotes.Running(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException) { return null; } }
        void Leftovers()
        {
            if (leftover is { Count: 0 } || leftover == null && ticks > 10) return;
            // Read again each time: the recovery process of a run that has just crashed may still be taking them off.
            // The same list also has the limits of this run: those are in force and no leftovers. A failed reading changes nothing.
            if (Earlier() is { } read) leftover = read.Where(x => Rules.All(r => r.Job?.Name != x.Job)).ToList();
            if (leftover == null) return;
            foreach (var app in Table.Apps)
            {
                if (leftover.Find(x => app.Parts.Any(p => p.Id == x.Id && p.Born == x.Born)) is not { } old) continue;
                app.Leftover = true; app.Blocked ??= $"PerfLimiter ended before it could take its {old.Percent}% limit off this app, so the app may still have it. Close the app and open it again: that ends the old limit, and then a new one can be set.";
                if (ticks >= 3 && named.Add(app.Path)) Tell(app.Name, app.Blocked, true);
            }
        }

        // ---- limits for single apps
        /// Asked for every row of the app list, so it looks at the rules only and not at everything Stand tells.
        internal Rule RuleFor(string path)
        {
            Predicate<Rule> its = r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase);
            if (Monitor.TryEnter(gate)) try { return Rules.Find(its); } finally { Monitor.Exit(gate); }
            return Array.Find(Volatile.Read(ref standing).Rules, its);
        }
        internal Rule[] ActiveRules() => Stand.Active;
        /// Minutes until a limit ends by itself; 0 when it has no end.
        internal double MinutesLeft(Rule r) => r.Percent > 0 && !r.Paused && r.Until > 0 ? Math.Max(0, r.Until - clock.Elapsed.TotalSeconds) / 60 : 0;

        /// Null when done, otherwise the reason. 0 percent releases: a rule for "every time" stays saved and waits until the app is opened anew.
        /// A limit for some minutes changes only what is in force: the saved percent stays.
        internal string Limit(string path, int percent, int minutes = 0)
        {
            using (First())
            {
                var app = Table.Find(path); var r = Find(path, app?.Name);
                try
                {
                    if (percent == 0) { Free(r); Tidy(); return null; }
                    if (percent is < 5 or > 95) throw new ArgumentOutOfRangeException(nameof(percent));
                    if (app == null) throw new InvalidOperationException("The app isn’t running.");
                    if (app.Blocked != null) throw new InvalidOperationException(app.Blocked);
                    int old = r.Percent; bool wasPaused = r.Paused, wasLost = r.Lost; long since = r.Since; double until = r.Until; int? stored = r.Stored; r.Stored = minutes > 0 && r.Keep ? r.Kept : null; r.Percent = percent; r.Refused.Clear(); r.Paused = false; r.Until = minutes > 0 ? clock.Elapsed.TotalSeconds + minutes * 60 : 0;
                    try { Cover(r, app); if (r.Covered == 0) throw new InvalidOperationException(r.Problem ?? "Windows didn’t accept a limit for this app."); }
                    catch
                    {
                        r.Percent = old;
                        if (old == 0) Release(r);
                        else if (wasPaused) { Release(r); r.Percent = old; r.Paused = true; r.Since = since; }
                        else if (wasLost) { Release(r); r.Percent = old; r.Lost = true; }
                        else try { r.Job?.Set(old); } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { Release(r); }
                        if (r.Percent > 0) { r.Until = until; r.Stored = stored; }
                        throw;
                    }
                    Tidy(); return null;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { Tidy(); return e.Message; }
            }
        }
        internal void Alert(string path, long mb) { using (First()) { var r = Find(path, Table.Find(path)?.Name); if (r.AlertMb != mb) r.SnoozedUntil = 0; r.AlertMb = mb; r.Above = false; r.WarnedAt = -1e9; Tidy(); } }
        /// Keeps the memory warning of one app quiet for some minutes. 0: it may warn again at once. Held until PerfLimiter quits.
        internal void Snooze(string path, int minutes)
        {
            using (First())
            {
                if (RuleFor(path) is not { AlertMb: > 0 } r) return;
                r.SnoozedUntil = minutes > 0 ? clock.Elapsed.TotalSeconds + minutes * 60 : 0; r.Above = false; r.WarnedAt = -1e9;
            }
        }
        /// Minutes left of a snooze, 0 when the warning is on.
        internal double SnoozeLeft(string path) { return RuleFor(path) is { } r ? Math.Max(0, r.SnoozedUntil - clock.Elapsed.TotalSeconds) / 60 : 0; }
        internal void KeepRule(string path, bool on) { using (First()) { var r = Find(path, Table.Find(path)?.Name); if (r.Keep != on) r.Stored = null; r.Keep = r.KeepAlert = on; if (!on && r.Paused) Release(r); Tidy(); } }
        /// Ends the limit and deletes the saved rule. A memory alert is something else: it stays, and stays saved if it was. The next limit is not saved by itself.
        internal string Forget(string path) { using (First()) try { var r = Find(path, null); Release(r); r.Keep = false; r.KeepAlert &= r.AlertMb > 0; Tidy(); return null; } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return e.Message; } }
        void Free(Rule r, List<string> later = null)
        {
            int p = r.Kept; Release(r, later);
            if (p <= 0) return;
            // The next reading compares the start times once. The app may have been closed since the last one, and opened again before the next.
            r.Percent = p; r.Paused = r.Restored = true;
            // Not running at the last reading, or nothing was read yet: what runs of it now was started before this moment and is released.
            r.Since = Table.Find(r.Path) is { } app ? app.Parts.Max(x => x.Born) : DateTime.UtcNow.ToFileTimeUtc();
        }
        Rule Find(string path, string name)
        {
            var r = Rules.Find(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
            if (r == null) Rules.Add(r = new Rule { Path = path }); if (name != null) r.Name = name; return r;
        }
        void Release(Rule r, List<string> later = null)
        {
            r.Job?.Set(0); Unnote(r, later); r.Percent = 0; r.Stored = null; r.Paused = false; r.Restored = false; r.Lost = false; r.Since = 0; r.Until = 0; r.Covered = r.Total = 0; r.Problem = null;      // the job itself stays: Windows keeps an app in it until the app ends
        }
        void Note(Rule r, App app)
        {
            if (r.NotedPercent == r.Percent && app.Parts.All(p => r.Noted.Contains(p.Key))) return;
            r.Noted = new HashSet<(int, long)>(app.Parts.Select(p => p.Key)); r.NotedPercent = r.Percent;
            try { LimitNotes.Set(r.Job.Name, r.Percent, r.Path, r.Noted.Select(k => (k.Item1, k.Item2))); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException) { }      // the recovery process is there all the same
        }
        /// later: the job's name goes there instead, so that a list held by another program doesn't delay the next app.
        void Unnote(Rule r, List<string> later = null)
        {
            if (r.Noted.Count == 0 || r.Job == null) return;
            r.Noted.Clear(); r.NotedPercent = 0; if (later != null) later.Add(r.Job.Name); else Erase(r.Job.Name);
        }
        static void Erase(params string[] jobs) { try { LimitNotes.Remove(jobs); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException) { } }
        /// The app has ended, and its job with it.
        void Discard(Rule r)
        {
            if (r.Job == null) return;
            Unnote(r); Guard.Forget(r.Job.Name); r.Job.Dispose(); r.Job = null;
        }
        void Tidy()
        {
            // "Every time this app runs" can be chosen before the limit itself: that choice waits as long as the app is open.
            foreach (var r in Rules.Where(r => r.Percent == 0 && r.AlertMb == 0 && (r.Job == null && !r.Keep && !r.KeepAlert || Table.Find(r.Path) == null)).ToList()) { Discard(r); Rules.Remove(r); }
            Settings.Rules = Rules.Where(r => r.Saved).Select(r => r.Line).ToList(); Settings.Save();
            NoteReleased();
            if (!NeedsGuard) Guard.End();
        }
        // Which saved limits are released by hand, so that a restart of PerfLimiter doesn't put them back on an app that is still running.
        void NoteReleased()
        {
            var lines = Rules.Where(r => r.Keep && r.Paused && r.Percent > 0 && r.Since > 0).Select(r => r.Since.ToString(CultureInfo.InvariantCulture) + "|" + r.Path).ToList();
            try { if (lines.Count > 0) Data.Write(Released, lines); else Data.Delete(Released); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        bool NeedsGuard => PowerPlan.Changed || cooling?.Now != null || Rules.Any(r => r.Percent > 0 && !r.Paused && !r.Lost && r.Job != null);

        // Puts every process of the app under one limit. Processes the app starts later join by themselves; ones started another way are picked up here.
        void Cover(Rule r, App app)
        {
            if (r.Job == null) { var j = new RateJob(); try { Guard.Protect(j.Name); } catch { j.Dispose(); throw; } r.Job = j; } else Guard.Protect(r.Job.Name);
            Note(r, app);
            if (r.Job.Read() != r.Percent) r.Job.Set(r.Percent);
            int covered = 0; string problem = null;
            foreach (var p in app.Parts)
            {
                if (r.Refused.Contains(p.Key)) { problem ??= r.Problem; continue; }
                try
                {
                    using var h = Processes.OpenForLimit(p); IntPtr raw = h.DangerousGetHandle();
                    if (!r.Job.Contains(raw)) r.Job.Attach(raw);
                    covered++;
                }
                catch (Win32Exception e) { r.Refused.Add(p.Key); problem = e.NativeErrorCode == 5 ? "Windows doesn’t allow it for this app: it is protected or has limits of its own." : e.Message; }
                catch (InvalidOperationException e) { r.Refused.Add(p.Key); problem = e.Message; }
            }
            r.Covered = covered; r.Total = app.Parts.Count; r.Problem = covered < app.Parts.Count ? problem : null; r.Lost = false;
        }

        void Keep()
        {
            foreach (var r in Rules.ToList())
            {
                var app = Table.Find(r.Path);
                if (app == null)
                {
                    if (r.Job != null) { Discard(r); r.Covered = r.Total = 0; r.Refused.Clear(); if (r.Kept == 0) { if (r.Percent > 0) Tell(r.Name, "The app was closed, so its limit ended.", false); r.Percent = 0; r.Stored = null; Tidy(); } }
                    if (r.Stored is { } own) { r.Percent = own; r.Stored = null; }      // the limit for some minutes ended with the app; the saved one waits for the next start
                    r.Above = false; r.Paused = false; r.Restored = false; r.Lost = false; r.Since = 0; r.Until = 0; continue;
                }
                r.Name = app.Name;
                // A release from before this start counts for the app as it was then. Opened anew, every process is younger, and the rule applies.
                if (r.Restored) { r.Restored = false; if (!app.Parts.Any(x => x.Born <= r.Since)) { r.Paused = false; r.Since = 0; } }
                if (r.Percent > 0 && !r.Paused && r.Until > 0 && Now.At >= r.Until)
                    try { int was = r.Percent; Free(r); Tidy(); Tell(r.Name, $"The time is over: the {was}% CPU limit is off." + (r.Paused ? " The saved rule stays and applies when the app is opened again." : ""), false); }
                    catch (Exception e) when (e is Win32Exception or InvalidOperationException) { Tell(r.Name, "The CPU limit could not be taken off. " + e.Message, true); }
                if (app.Leftover) { r.Covered = 0; r.Total = app.Parts.Count; r.Problem = app.Blocked; }
                else if (r.Percent > 0 && !r.Paused && (!r.Lost || ticks % 5 == 0))
                    try { Cover(r, app); }
                    catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                    {
                        // A saved rule stays saved. It is not in force now, and every fifth reading tries again.
                        int percent = r.Percent; double until = r.Until; int? stored = r.Stored; bool again = r.Lost, saved = r.Kept > 0; Release(r);
                        if (saved) { r.Percent = percent; r.Until = until; r.Stored = stored; r.Lost = true; }
                        r.Problem = e.Message;
                        if (!again) Tell(r.Name, "The CPU limit was taken off. " + e.Message + (saved ? " The saved rule stays, and PerfLimiter tries again." : ""), true);
                        Tidy();
                    }
                bool above = r.AlertMb > 0 && app.Memory >> 20 >= r.AlertMb, quiet = Now.At < r.SnoozedUntil;
                if (above && !quiet && !r.Above && Now.At - r.WarnedAt >= WarnAgain) { r.WarnedAt = Now.At; Tell(r.Name, $"Uses {app.Memory / 1073741824.0:0.0} GB of memory, more than your {r.AlertMb / 1024.0:0.#} GB alert. The next warning comes in 10 minutes at the earliest. On the Apps page you can snooze it for an hour.", false); }
                r.Above = !quiet && (above || r.Above && app.Memory >> 20 >= r.AlertMb * 9 / 10);       // a little lower before it can warn again
            }
            if (Profile == Profile.All[0] && !Custom) { Over("Power plan"); return; } if (ticks % 5 != 0) return;
            // A goal that is over, but waits for its next try: its values may be back in part. That was no other program, and the try brings the profile under it back.
            bool waits = Running?.Pending != null;
            try
            {
                if (PowerPlan.ChangedScheme() is { } s && s != PowerPlan.Active()) { Back(); Tell("Power plan", "You switched the Windows power plan, so PerfLimiter went back to Balanced.", false); }
                else if (!waits && PowerPlan.Changed && !PowerPlan.Holds()) { Back(); Tell("Power plan", "Another program changed the processor settings. That choice stays, and PerfLimiter went back to Balanced.", false); }
                else if (PowerPlan.Changed && !Guard.Alive) Guard.Protect();
                else if (!waits && !PowerPlan.Changed && Profile.Wants().Count > 0) { Back(); Tell("Power plan", "The original Windows power settings were restored, so PerfLimiter went back to Balanced.", false); }
                Over("Power plan");
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or TimeoutException or IOException or UnauthorizedAccessException) { TellOnce("Power plan", e.Message, "The power plan could not be checked. " + e.Message); }
        }
        void Back() { powerAgain = DateTime.UtcNow.AddSeconds(30); if (!PowerPlan.Restore()) Tell("Power plan", "Windows refused to take some values back. PerfLimiter tries again every half minute.", true); Awake.Set(false); Profile = Profile.All[0]; Custom = false; Running = null; if (!NeedsGuard) Guard.End(); }

        // ---- profiles and the limit for the whole processor
        internal string SetProfile(Profile p) => Change(p, false);
        /// How long a profile keeps the PC awake, in minutes; 0: until it is released. A goal that is over, but waits for its restore, no longer decides about it.
        internal int AwakeMinutes => Settings.Number("awake.minutes", 0, 0, 1440);
        internal void KeepAwakeFor(int minutes) { using (First()) { Settings["awake.minutes"] = minutes.ToString(CultureInfo.InvariantCulture); if ((Running is { AwakeBack: true } over ? over.Under : Profile).Awake) Awake.Set(true, AwakeMinutes); AwakeChosen(); } }
        /// Ends keeping awake once its time is over. The profile stays.
        internal void AwakeTick(DateTime now) { lock (gate) { if (!Awake.Over(now)) return; Awake.Set(false); } Tell("Keep awake", "The time is over. Windows may let the PC sleep again.", false); }
        /// The "maximum processor state" of Windows in percent; boost off is optional.
        internal string SetCpu(int max, bool boostOff) =>
            max >= 100 && !boostOff ? Change(Profile.All[0], false) : Change(new Profile { Id = "custom", Name = "Custom", Glyph = "\uE9E9", CpuMax = Math.Max(20, Math.Min(100, max)), Boost = boostOff ? 0 : null }, true);
        string Change(Profile p, bool custom)
        {
            using (First())
            {
                try
                {
                    var wants = p.Wants();
                    if (wants.Count > 0) { Guard.Protect(); PowerPlan.Set(wants); }
                    else if (!PowerPlan.Restore())
                    {
                        // The choice counts all the same. Only the values Windows kept still have to go back, and that is tried again.
                        powerAgain = DateTime.UtcNow.AddSeconds(30); Awake.Set(p.Awake, AwakeMinutes); Settings["profile"] = custom ? "" : p.Id;
                        if (Running is { } over) { over.Under = p; over.UnderCustom = custom; over.UnderAwake = false; over.AwakeBack = true; Hold(over, Refused); } else { Profile = p; Custom = custom; }
                        return PowerPlan.Waits ? "PerfLimiter has changed the power plan for another Windows account on this PC. Your earlier values stay on record until it is released there: then choose Release everything, or start PerfLimiter again." : "Windows refused to take some values back. PerfLimiter tries again every half minute.";
                    }
                    Awake.Set(p.Awake, AwakeMinutes); Profile = p; Custom = custom; Running = null; Settings["profile"] = custom ? "" : p.Id;
                    if (!NeedsGuard) Guard.End();
                    return null;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or TimeoutException or IOException or UnauthorizedAccessException) { SetAgain(); if (!NeedsGuard) Guard.End(); return e.Message; }
            }
        }

        // ---- after sleep: read everything again, and name what is not as it was left. What keeps limits in place puts app limits back at the next reading.
        internal List<string> Woke()
        {
            using (First())
            {
                var lost = new List<string>(); if (closed) return lost;
                try
                {
                    if (PowerPlan.ChangedScheme() is { } s)
                    {
                        if (s != PowerPlan.Active()) lost.Add("the Windows power plan is another one");
                        else if (!PowerPlan.Holds()) lost.Add("the processor settings of the power plan were changed");
                    }
                    else if (Profile.Wants().Count > 0) lost.Add("the processor settings of the power plan are back to what they were before");
                }
                catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException) { lost.Add("the power plan can’t be read (" + e.Message + ")"); }
                foreach (var r in Rules.Where(r => r.Percent > 0 && !r.Paused && !r.Lost && r.Job != null).ToList())
                    try { if (r.Job.Read() != r.Percent) lost.Add("the CPU limit of " + r.Name + " was off"); }
                    catch (Exception e) when (e is Win32Exception or InvalidOperationException) { lost.Add("the CPU limit of " + r.Name + " can’t be read (" + e.Message + ")"); }
                var names = Gpus.All.Select(g => g.Name).ToList(); Gpus.Rescan(visible); foreach (var g in Gpus.All) names.Remove(g.Name);
                foreach (string gone in names) lost.Add(gone + " is no longer listed");
                if (GpuLimit.On) { var read = Gpus.Nv?.Read(); GpuLimit.Compare(read); foreach (var c in GpuLimit.Cards) if (GpuLost(c.Uuid, c.Milliwatts, read) is { } card) lost.Add(card); }
                if (RestoreCooling() is { } fan) lost.Add("a fan may still be set faster. " + fan);
                return lost;
            }
        }
        /// Null while the driver still has the limit that was set.
        internal static string GpuLost(string uuid, int milliwatts, List<NvState> now) =>
            now?.Find(x => x.Uuid == uuid) is not { } card ? "the card with the GPU power limit is not reported" : card.Limit != milliwatts ? $"the GPU power limit is now {card.Limit / 1000.0:0} W" : null;

        /// Balanced is chosen, but Windows refused to take some values back: they are still on record.
        internal bool RestoreOwed => Stand.Owed;
        /// The answer to a question about the state for a window that must not wait: null while something else, such as a measurement, holds the engine.
        internal bool? Glance(Func<bool> ask) { if (!Monitor.TryEnter(gate, 100)) return null; try { return ask(); } finally { Monitor.Exit(gate); } }
        internal bool Changed => Stand.Changed;
        internal int Paused => Stand.Paused;
        /// Everything back to normal now. Saved rules stay saved. Null when done, otherwise what is left.
        internal string ReleaseAll(bool leaving = false)
        {
            using (First(true))
            {
                // Nothing here waits for something slower: limits first, then the graphics card and the power plan side by side, and the notes at the end.
                var bad = new List<string>(); var noted = new List<string>(); powerAgain = DateTime.UtcNow.AddSeconds(30);
                foreach (var r in Rules) try { Free(r, noted); } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { bad.Add(r.Name + ": " + e.Message); }      // one that fails must not keep the rest from going back
                var gpu = System.Threading.Tasks.Task.Run(() => GpuLimit.Release());
                try { if (!PowerPlan.Restore()) bad.Add("Some power settings are still changed." + (leaving ? "" : " PerfLimiter tries again every half minute.")); } catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException or Win32Exception) { bad.Add(e.Message); }
                Awake.Set(false); Profile = Profile.All[0]; Custom = false; Running = null;
                if (gpu.GetAwaiter().GetResult() is { } g) bad.Add("GPU: " + g);
                if (RestoreCooling() is { } f) bad.Add("Cooling: " + f);
                if (noted.Count > 0) Erase(noted.ToArray());
                if (!leaving) { Settings["profile"] = ""; Tidy(); }
                if (bad.Count == 0) Guard.End();
                return bad.Count == 0 ? null : string.Join(" ", bad);
            }
        }
        void Tell(string title, string text, bool problem) => Told?.Invoke(title, text, problem);
        public void Dispose()
        {
            using (First(true))
            {
                if (closed) return; closed = true; timer.Dispose();
                if (!looks && ReleaseAll(true) != null) Guard.Abandon();       // rules marked "every time" stay in the settings file
                Guard.Dispose(); GpuLimit.Dispose(); Counters.Dispose(); Gpus.Dispose();
                foreach (var r in Rules) r.Job?.Dispose();
            }
        }

        // ---- does it work here? A short load on every core, with the setting and without it.
        internal sealed class Effect
        {
            internal readonly List<(double Speed, double Mhz)> With = new(), Without = new();
            internal double MhzWith => With.Average(x => x.Mhz); internal double MhzWithout => Without.Average(x => x.Mhz);
            internal double Change => 100 * (1 - With.Average(x => x.Speed) / Without.Average(x => x.Speed));
            /// When each load ran, in engine seconds, and what was measured: for the graph.
            internal readonly List<(double From, double To, bool Set)> Ran = new();
            internal DateTime Made; internal string For;
            /// Before (without the setting) and after (with it), one line per thing measured.
            internal List<(string Label, string Without, string With)> Rows()
            {
                string Ghz(double mhz) => double.IsNaN(mhz) ? "Not reported" : (mhz / 1000).ToString("0.0") + " GHz";
                return new() { ("Work per second", "100%", (100 - Change).ToString("0") + "%"), ("Processor speed", Ghz(MhzWithout), Ghz(MhzWith)) };
            }
            internal string Verdict => Clear ? $"{Math.Abs(Change):0}% {(Change > 0 ? "less" : "more")} work per second with this setting." : $"No clear effect on this PC ({Change:0}% difference). The maker’s firmware, the Windows power mode or a virtual machine can overrule it.";
            internal string Mark => $"work done {100 - Change:0}% with, 100% without";
            /// Only a difference well above the difference between equal runs counts, and only if the processor really ran at another speed.
            internal bool Clear
            {
                get
                {
                    double Spread(List<(double Speed, double Mhz)> l) => 100 * (l.Max(x => x.Speed) / l.Min(x => x.Speed) - 1);
                    return Math.Abs(Change) >= 5 && Math.Abs(Change) > 2 * Math.Max(Spread(With), Spread(Without)) && !(Math.Abs(MhzWith / MhzWithout - 1) < .02);
                }
            }
        }
        /// The last check of this run of the app, also after the setting was released. Null: none was made.
        internal Effect LastEffect { get; private set; }
        /// Keeps a check's result and marks on the processor graph when it ran.
        internal void Keep(Effect e, string what)
        {
            e.For = what; e.Made = DateTime.Now; LastEffect = e;
            foreach (var x in e.Ran) Cpu.Note(x.From, x.To, x.Set, (x.Set ? "Effect check, with the setting: " : "Effect check, without it: ") + e.Mark);
        }
        /// A profile made only of plugged-in values changes nothing on battery, so there is nothing to compare there. The same for battery values while plugged in.
        internal static bool Idle(List<Want> wants, bool? mains) => mains is bool ac && wants.Count > 0 && !wants.Any(w => w.Sides.Contains(ac));
        internal Effect TryOut(int ms = 1200)
        {
            lock (gate)
            {
                var wants = Profile.Wants(); if (wants.Count == 0 || Idle(wants, Battery.Mains)) return null;
                var e = new Effect(); Cpu.Gap(clock.Elapsed.TotalSeconds);
                (double Speed, double Mhz) Timed(bool set) { double from = clock.Elapsed.TotalSeconds; var x = Load(ms); e.Ran.Add((from, clock.Elapsed.TotalSeconds, set)); return x; }
                try
                {
                    for (int i = 0; i < 2; i++)
                    {
                        if (i > 0) { PowerPlan.Set(wants); Pause(300); }
                        e.With.Add(Timed(true)); if (!PowerPlan.Restore()) throw new InvalidOperationException("Windows refused to take the setting back for the comparison."); Pause(300); e.Without.Add(Timed(false));
                    }
                }
                finally { if (Volatile.Read(ref releasing) == 0) { Guard.Protect(); PowerPlan.Set(wants); } }      // a release that waits takes everything back anyway
                Keep(e, Custom ? "your own setting" : (Running != null ? "the goal " : "the profile ") + Profile.Name);
                return e;
            }
        }
        /// The same for the window: the result, or the sentence to show instead. Stopped: it began and could not go on, which may have left the setting off.
        internal (Effect Result, string Why, bool Stopped) CheckEffect(int ms = 1200)
        {
            try
            {
                if (TryOut(ms) is { } x) return (x, null, false);
                return (null, Idle(Profile.Wants(), Battery.Mains) ? Battery.Mains == true ? "This goal applies only on battery, so there is nothing to compare while the PC is plugged in." : "This profile applies only while the PC is plugged in, so there is nothing to compare on battery." : "There is nothing to compare right now.", false);
            }
            catch (OperationCanceledException) { return (null, "The check stopped, because something was changed or released meanwhile. Nothing was measured.", false); }
            catch (Exception q) when (q is InvalidOperationException or Win32Exception or TimeoutException or IOException or UnauthorizedAccessException) { return (null, "The check stopped. " + q.Message + " “What Windows has now” shows whether the setting is still in force.", true); }
        }
        /// Waits in short steps. Ends the check when somebody waits for the engine.
        void Pause(int ms)
        {
            var w = Stopwatch.StartNew();
            while (true)
            {
                if (Volatile.Read(ref hurry) > 0) throw new OperationCanceledException();
                long left = ms - w.ElapsedMilliseconds; if (left <= 0) return; Thread.Sleep((int)Math.Min(25, left));
            }
        }
        (double Speed, double Mhz) Load(int ms)
        {
            using var c = new Counters(("speed", @"\Processor Information(_Total)\% Processor Performance"));
            long total = 0; var go = new ManualResetEventSlim(); var w = new Stopwatch(); bool stop = false;
            var all = Enumerable.Range(0, Environment.ProcessorCount).Select(_ => { var t = new Thread(() => { go.Wait(); long n = 0; double x = 1.1; while (!Volatile.Read(ref stop)) { for (int i = 0; i < 2000; i++) x = x * 1.0000001 + 1e-9; n++; } GC.KeepAlive(x); Interlocked.Add(ref total, n); }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; t.Start(); return t; }).ToList();
            double mhz;
            try { go.Set(); Pause(250); c.Collect(); w.Start(); Pause(ms); c.Collect(); mhz = c.Read("speed") is { Count: > 0 } s ? BaseMhz * s[0].Value / 100 : double.NaN; }
            finally { Volatile.Write(ref stop, true); foreach (var t in all) t.Join(); w.Stop(); }
            return (total / (w.Elapsed.TotalSeconds + .25), mhz);
        }
    }
}
