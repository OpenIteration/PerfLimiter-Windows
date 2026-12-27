// Counters that come back, and a fault of the reading loop that is said once. The first Windows preview did both, and the later app had lost them.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace PerfLimiter.Tests
{
    internal static class Steady
    {
        const string Cpu = @"\Processor(_Total)\% Processor Time", Nothing = @"\PerfLimiter No Such Object(*)\Nothing";
        internal static void Run() { Late(); Broken(); Said(); Held(); }

        static bool Reads(Counters c, string key) { c.Collect(); Thread.Sleep(300); return c.Collect() && c.Read(key) is { Count: > 0 }; }
        /// Windows knows a counter only some time after the start.
        static void Late()
        {
            Counters.Blind = "cpu";
            try
            {
                using var c = new Counters(("cpu", Cpu), ("memory", @"\Memory\Available Bytes"));
                bool without = !c.Has("cpu") && c.Read("cpu") == null && Reads(c, "memory"); Counters.Blind = null;
                int n = 2; while (!c.Has("cpu") && n < 100) { c.Collect(); n++; }      // Reads took the first two
                Checks.Is(without && n == 20 && Reads(c, "cpu") && Reads(c, "memory"), "counters: one that Windows didn't know at the start is found later, and the others go on", $"after {n} readings");
            }
            finally { Counters.Blind = null; }
            using var never = new Counters(("cpu", Cpu), ("nothing", Nothing)); for (int i = 0; i < 600; i++) never.Collect();
            Checks.Is(never.Tries == 3 && !never.Has("nothing") && Reads(never, "cpu"), "counters: one this PC doesn't have is looked for three times in the first 420 readings", never.Tries);
            for (int i = 0; i < 1100; i++) never.Collect(); Checks.Is(never.Tries == 4 && Reads(never, "cpu"), "counters: and only every 1200 readings after that", never.Tries);
        }
        static void Broken()
        {
            using var c = new Counters(("cpu", Cpu)); bool before = Reads(c, "cpu"); c.Break(); int n = 0; while (!c.Collect() && n < 100) n++;
            Checks.Is(before && n == 15 && Reads(c, "cpu"), "counters: after readings that failed one after the other they are opened again", $"{n} failed");
            c.Dispose(); bool any = false; for (int i = 0; i < 20; i++) any |= c.Collect(); Checks.Is(!any && !c.Has("cpu"), "counters: closed ones stay closed");
        }
        static void Said()
        {
            var r = new Repeats(); bool first = r.Goes("a", 0), other = r.Goes("b", 1), on = Enumerable.Range(1, 100).All(i => r.Goes("a", i * 15)), later = r.Goes("a", 1500 + Repeats.Quiet + 1);
            Checks.Is(!first && !other && on && !later, "a fault that goes on is said once, another one at once, and the same one again after it was gone");
        }
        /// Another program holds the record of the power settings while the app looks at it at every fifth reading.
        static void Held()
        {
            using var e = new Engine(); var told = new List<string>(); e.Told += (t, m, bad) => { if (bad && t == "Power plan") told.Add(m); };
            string no = e.SetCpu(60, false), shown;
            using (new FileStream(Data.File("restore.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) { for (int i = 0; i < 15; i++) e.Sample(); shown = e.Fault; }
            Checks.Is(no == null && told.Count == 1, "a record that can't be read three times in a row is one message", no ?? told.Count + " told"); Checks.Is(shown?.StartsWith("The power plan could not be checked. ") == true, "and it stays in view while it goes on", shown);
            Checks.Is(Checks.Until(() => { e.Sample(); return e.Fault == null; }, 20000), "it goes by itself when the record can be read again", e.Fault);
            string left = e.ReleaseAll(); Checks.Is(left == null && !PowerPlan.Changed, "and the power settings go back as soon as it can be read", left);
        }
    }
}
