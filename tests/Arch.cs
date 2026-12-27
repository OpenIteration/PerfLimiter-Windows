// The three builds: structure sizes, what Windows answers through them, and --check-start.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace PerfLimiter.Tests
{
    internal static class ArchChecks
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        // From the headers of the Windows SDK and of NVML: bytes with 8-byte pointers, and with 4-byte pointers.
        static readonly (string Type, int Wide, int Narrow)[] Sizes =
        {
            ("PerfLimiter.RateJob+Rate", 8, 8), ("PerfLimiter.Counters+Item", 24, 24), ("PerfLimiter.Engine+Mem", 64, 64),
            ("PerfLimiter.Gpus+Desc", 312, 296), ("PerfLimiter.Gpus+OpenLuid", 12, 12), ("PerfLimiter.Gpus+Query", 24, 16), ("PerfLimiter.Gpus+Perf", 64, 64), ("PerfLimiter.Gpus+Address", 12, 12), ("PerfLimiter.Gpus+Segments", 24, 24),
            ("PerfLimiter.Nvml+Pci", 68, 68), ("PerfLimiter.Nvml+FanInfo", 12, 12), ("PerfLimiter.Battery+Interface", 32, 28), ("PerfLimiter.Battery+SystemPower", 12, 12),
            ("PerfLimiter.HidPort+Attributes", 12, 12), ("PerfLimiter.HidPort+Caps", 64, 64), ("PerfLimiter.Ui.Theme+Margins", 16, 16),
        };
        static readonly (string Type, string Field, int Wide, int Narrow)[] Places =
        {
            ("PerfLimiter.Counters+Item", "Status", 8, 8), ("PerfLimiter.Counters+Item", "Value", 16, 16), ("PerfLimiter.Gpus+Desc", "Shared", 288, 280), ("PerfLimiter.Gpus+Desc", "Low", 296, 284),
            ("PerfLimiter.Gpus+Query", "Size", 16, 12), ("PerfLimiter.Gpus+Perf", "Fan", 48, 48), ("PerfLimiter.Battery+Interface", "Reserved", 24, 24), ("PerfLimiter.Engine+Mem", "Physical", 8, 8),
        };

        /// line: writing the line hangs too.
        internal static int Late(bool line) { StartCheck.Hold = 60000; if (line) StartCheck.HoldLine = 60000; return StartCheck.Run(1500); }
        internal static void Run() { ByHand(); Kind(); Structures(); Answers(); Rights(); Start(); }
        /// Says which data folder a check program uses that was started like this. Not inlined, so that Main itself never touches Data.
        [MethodImpl(MethodImplOptions.NoInlining)] internal static int Folder() { Console.WriteLine(Data.Folder); return 0; }

        // This test program itself, started without check.ps1.
        static void ByHand()
        {
            var how = new ProcessStartInfo(Processes.OwnPath, "--folder") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }; how.EnvironmentVariables.Remove("PERFLIMITER_DATA");
            using (var p = Process.Start(how)) { string said = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); Checks.Is(p.ExitCode == 0 && string.Equals(said, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data"), StringComparison.OrdinalIgnoreCase), "checks started by hand use a data folder of their own", said); }
            using (var p = Checks.Start(Processes.OwnPath, "no-such-part", true)) { string said = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); Checks.Is(p.ExitCode == 2 && said.StartsWith("Unknown: no-such-part. Parts: logic, ", StringComparison.Ordinal) && !said.Contains("passed"), "an unknown part is refused, with the list of parts", said); }
        }

        static void Kind()
        {
            bool wide = IntPtr.Size == 8; Checks.Info(Arch.Say(Arch.Program, Arch.Windows));
            Checks.Is((Arch.Program is Arch.X64 or Arch.Arm64) ? wide : Arch.Program == Arch.X86 && !wide, "the program knows what it was built for", Arch.Name(Arch.Program)); Checks.Is(Arch.Windows is Arch.X64 or Arch.Arm64 or Arch.X86, "and what Windows runs on", Arch.Name(Arch.Windows));
            string named = Arch.Program == Arch.X64 ? "amd64" : Arch.Program == Arch.Arm64 ? "arm64" : "x86", file = Encoding.ASCII.GetString(File.ReadAllBytes(Processes.OwnPath));
            Checks.Is(file.Contains("processorArchitecture=\"" + named + "\"") && file.Contains("version=\"" + Program.Version.Split('-')[0] + ".0\""), "its manifest names the same processor and version", named);
            Checks.Is(Arch.Say(Arch.X64, Arch.Arm64).StartsWith("Program: x64. Windows: ARM64. Emulated: yes", StringComparison.Ordinal) && Arch.Say(Arch.X86, Arch.Arm64).Contains("Emulated: yes") && Arch.Say(Arch.Arm64, Arch.Arm64) == "Program: ARM64. Windows: ARM64. Emulated: no." && Arch.Say(Arch.X64, Arch.X64).EndsWith("Emulated: no.", StringComparison.Ordinal) && Arch.Say(Arch.X86, Arch.X64).EndsWith("Emulated: no.", StringComparison.Ordinal), "emulation is named only where a program is translated");
            using (var e = new Engine(only: true)) { e.Sample(); Checks.Is(Report.Text(e).Contains(Arch.Say(Arch.Program, Arch.Windows)), "the report names the program, Windows and emulation"); }
            Checks.Is(new Gpu { Vendor = 0x4D4F4351 }.Integrated && new Gpu { Vendor = 0x8086 }.Integrated && !new Gpu { Vendor = 0x10DE }.Integrated && !new Gpu { Vendor = 0x1002, DedicatedTotal = 8L << 30 }.Integrated, "graphics inside the processor: Qualcomm’s too");
        }
        static void Structures()
        {
            var all = typeof(Program).Assembly; bool wide = IntPtr.Size == 8; Type Of(string name) => all.GetType(name, true);
            var wrong = Sizes.Select(s => (s.Type, Is: Marshal.SizeOf(Of(s.Type)), Want: wide ? s.Wide : s.Narrow)).Where(s => s.Is != s.Want).Select(s => $"{s.Type}: {s.Is}, not {s.Want}").ToList();
            Checks.Is(wrong.Count == 0, $"{Sizes.Length} structures have the size Windows expects with {IntPtr.Size}-byte pointers", wrong.Count == 0 ? null : string.Join("; ", wrong));
            var off = Places.Select(p => (p.Type, p.Field, Is: Marshal.OffsetOf(Of(p.Type), p.Field).ToInt32(), Want: wide ? p.Wide : p.Narrow)).Where(p => p.Is != p.Want).Select(p => $"{p.Type}.{p.Field}: {p.Is}, not {p.Want}").ToList();
            Checks.Is(off.Count == 0, "and their fields are in the right place", off.Count == 0 ? null : string.Join("; ", off));
            var calls = all.GetTypes().Where(t => t.Namespace is "PerfLimiter" or "PerfLimiter.Ui").SelectMany(t => t.GetMethods(Any)).Where(m => (m.Attributes & MethodAttributes.PinvokeImpl) != 0).ToList();
            foreach (string t in calls.SelectMany(m => m.GetParameters()).Select(p => p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType).Where(t => t.IsValueType && t.Assembly == all).Select(t => t.FullName).Distinct().Where(t => Sizes.All(s => s.Type != t))) Checks.Info("NOT CHECKED: the size of " + t + " is not in the list of this check");
            var nv = calls.Select(m => m.GetCustomAttribute<DllImportAttribute>()).Where(d => d.Value == "nvml.dll").ToList(); Checks.Is(nv.Count > 0 && nv.All(d => d.CallingConvention == CallingConvention.Cdecl), "NVIDIA’s functions are called the way its header says", nv.Count);
        }
        // What Windows writes into the structures, compared with what .NET says.
        static void Answers()
        {
            using var own = Process.GetCurrentProcess(); using var child = Checks.Start(Processes.OwnPath, "--busy 0");
            try
            {
                var list = Processes.Read(); var me = list.FirstOrDefault(p => p.Id == own.Id); var made = list.FirstOrDefault(p => p.Id == child.Id);
                Checks.Is(me.Image == Path.GetFileName(Processes.OwnPath) && me.Session == own.SessionId && Math.Abs(me.Born - own.StartTime.ToFileTimeUtc()) < 10_000_000 && me.Memory > 1 << 20 && me.Cpu > 0, "the list of programs: name, session, start and memory of this one are right", $"{me.Image}, session {me.Session}, {me.Memory >> 20} MB");
                Checks.Is(made.Id == child.Id && made.Parent == own.Id, "and a program started here has this one as its parent", made.Parent);
            }
            finally { Checks.Stop(child); }
            using var c = new Counters(("id", @"\Process(*)\ID Process")); c.Collect(); var ids = c.Read("id"); string name = Path.GetFileNameWithoutExtension(Processes.OwnPath);
            Checks.Is(ids != null && ids.Any(x => x.Value == own.Id && x.Key.StartsWith(name, StringComparison.OrdinalIgnoreCase)), "a counter with many entries: name and value belong together", ids?.Count);
        }

        static void Rights()
        {
            Checks.Is(((DefaultDllImportSearchPathsAttribute)Attribute.GetCustomAttribute(typeof(Program).Assembly, typeof(DefaultDllImportSearchPathsAttribute)))?.Paths == DllImportSearchPath.System32, "Windows' libraries are taken from Windows' own folder");
            using var me = WindowsIdentity.GetCurrent(); var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var rules = GpuLimit.Who().GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
            bool May(SecurityIdentifier who, PipeAccessRights what) => rules.Any(r => r.AccessControlType == AccessControlType.Allow && r.IdentityReference.Equals(who) && (r.PipeAccessRights & what) == what);
            Checks.Is(rules.Count == 2 && May(me.User, PipeAccessRights.FullControl) && May(admins, PipeAccessRights.ReadWrite) && !May(admins, PipeAccessRights.CreateNewInstance), "administrator part: this account and an administrator can talk to the app, nobody else", rules.Count);
            // The mark of a copy that is ending or has crashed is still there for a moment. The next copy has to wait for it, not leave.
            string name = @"Local\PerfLimiter.Check." + Guid.NewGuid().ToString("N"); bool taken, stays;
            var ending = new EventWaitHandle(false, EventResetMode.AutoReset, name); var clears = System.Threading.Tasks.Task.Run(() => { Thread.Sleep(600); ending.Dispose(); }); var took = Stopwatch.StartNew();
            using (Program.Claim(name, false, 20000, out taken)) { } clears.Wait(); Checks.Is(taken && took.ElapsedMilliseconds >= 500, "a start while the copy before is still ending: waits, then takes its place", $"{taken}, {took.ElapsedMilliseconds} ms");
            using (var runs = new EventWaitHandle(false, EventResetMode.AutoReset, name))
            {
                using (Program.Claim(name, false, 300, out stays)) { } Checks.Is(!stays && !runs.WaitOne(0), "a start at sign-in while a copy runs: leaves it alone");
                using (Program.Claim(name, true, 300, out stays)) { } Checks.Is(!stays && runs.WaitOne(0) && !runs.WaitOne(0), "a start by hand while a copy runs: calls it once");
            }
            // Stands in for a copy that was started as administrator: it is there, and this one may not call it.
            var closed = new EventWaitHandleSecurity(); closed.AddAccessRule(new EventWaitHandleAccessRule(me.User, EventWaitHandleRights.ReadPermissions, AccessControlType.Allow));
            using var other = new EventWaitHandle(false, EventResetMode.AutoReset, Program.WakeName, out bool made, closed); bool refused = false;
            try { EventWaitHandle.OpenExisting(Program.WakeName).Dispose(); } catch (UnauthorizedAccessException) { refused = true; }
            if (!made || !refused) { Checks.Is(false, "a copy that can't be called could be made for this check", $"{made} {refused}"); return; }
            var w = Stopwatch.StartNew(); int quit = Program.Main(new[] { "--quit" }), start = Program.Main(new[] { "--tray" });
            Checks.Is(quit == 1 && start == 0 && w.Elapsed.TotalSeconds < 5, "a copy that runs as administrator: --quit says that it still runs, and a start at sign-in ends in order", $"{quit}, {start}, {w.Elapsed.TotalSeconds:0.0} s");
        }

        static string Plan()
        {
            var scheme = PowerPlan.Active(); var all = new[] { PowerPlan.MaxState, PowerPlan.MaxState1, PowerPlan.MinState, PowerPlan.MinState1, PowerPlan.Boost, PowerPlan.Preference, PowerPlan.Preference1 };
            return scheme + " " + string.Join(" ", all.SelectMany(s => new[] { PowerPlan.Read(scheme, s, true), PowerPlan.Read(scheme, s, false) }).Select(v => v?.ToString() ?? "-"));
        }
        static (int Code, string Line, bool Shown, double Seconds) Try(string how)
        {
            var w = Stopwatch.StartNew(); using var p = Checks.Start(Processes.OwnPath, how, true); bool shown = false;
            while (!p.WaitForExit(50) && w.ElapsedMilliseconds < 95000) shown |= Processes.WithWindow().Contains(p.Id);
            double seconds = w.Elapsed.TotalSeconds; if (!p.HasExited) { Checks.Stop(p); return (-1, "it did not end", shown, seconds); }
            return (p.ExitCode, p.StandardOutput.ReadToEnd().TrimEnd('\r', '\n'), shown, seconds);
        }
        static void Start()
        {
            string plan = Plan(), settings = Data.File("settings.txt"); Data.Write("settings.txt", new[] { "theme=light", "profile=saver", "profile.keep=1", "future=1", "junk" }); byte[] before = File.ReadAllBytes(settings);
            try
            {
                // Stands in for a copy that is running. It must not be called.
                using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, Program.WakeName))
                {
                    var t = Try("--check-start"); Checks.Is(t.Code == 0 && t.Line.Contains(", start check: passed") && !t.Line.Contains("\n") && t.Seconds < 95, "--check-start: passes and says so in one line", $"{t.Code}, {t.Seconds:0.0} s, {t.Line}");
                    Checks.Is(!t.Shown && !wake.WaitOne(0), "--check-start: shows no window and leaves a running copy alone"); Checks.Is(Plan() == plan && !PowerPlan.Changed && File.ReadAllBytes(settings).SequenceEqual(before), "--check-start: changes neither Windows nor the settings, also with a saved profile");
                }
                using (new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.None)) { var t = Try("--check-start"); Checks.Is(t.Code == StartCheck.Failed && t.Line.Contains("failed at the settings"), "--check-start: settings that can't be read are a failure", $"{t.Code}, {t.Line}"); }
                File.WriteAllText(StartCheck.Note, "PerfLimiter, start check: passed in an earlier run");
                var late = Try("--check-start-late"); Checks.Is(late.Code == StartCheck.Late && late.Line.Contains("took too long") && late.Seconds < 15, "--check-start: a start that hangs is ended", $"{late.Code}, {late.Seconds:0.0} s, {late.Line}");
                var mute = Try("--check-start-late line"); Checks.Is(mute.Code == StartCheck.Late && mute.Line.Length == 0 && mute.Seconds < 15, "--check-start: it is ended also when the line can't be written", $"{mute.Code}, {mute.Seconds:0.0} s, {mute.Line}");
                Checks.Is(!File.Exists(StartCheck.Note), "--check-start: the line of an earlier check is gone");
            }
            finally { Data.Delete("settings.txt"); File.Delete(StartCheck.Note); }
        }
    }
}
