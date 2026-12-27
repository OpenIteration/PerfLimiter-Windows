// The processor part of the active Windows power plan, through the documented power functions.
//
// These settings stay in Windows until somebody changes them, also after a crash or a power cut. So the
// original values are written to disk before the first change, and three things can put them back: the app,
// the recovery process, and the next start (Windows runs "--restore" once at the next sign-in).
// A value that somebody else changed in the meantime is left alone: the newest choice wins.
//
// The plan belongs to the whole PC, the record to one Windows account. So only one signed-in session at a time may
// hold a change: two would each take the other's value for the original one.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;

namespace PerfLimiter
{
    internal struct Want { internal Guid Setting; internal int Value; internal bool PluggedInOnly, BatteryOnly; internal bool[] Sides => PluggedInOnly ? new[] { true } : BatteryOnly ? new[] { false } : new[] { true, false }; }      // Sides: true is plugged in

    internal sealed class PowerPlan
    {
        internal static readonly Guid
            Processor = new("54533251-82be-4824-96c1-47b60b740d00"),
            MaxState = new("bc5038f7-23e0-4960-96da-33abaf5935ec"), MaxState1 = new("bc5038f7-23e0-4960-96da-33abaf5935ed"),
            MinState = new("893dee8e-2bef-41e0-89c6-b55d0929964c"), MinState1 = new("893dee8e-2bef-41e0-89c6-b55d0929964d"),
            Boost = new("be337238-0d82-4146-a960-4f3749d470c7"),
            Preference = new("36687f9e-e3a5-4dbf-b1dc-15eb381c6863"), Preference1 = new("36687f9e-e3a5-4dbf-b1dc-15eb381c6864");
        /// The one name of each setting: for goals, the Overview, Performance and messages.
        internal static string NameOf(Guid s) => s == MaxState ? "Maximum processor state" : s == MaxState1 ? "Maximum processor state (performance cores)"
            : s == MinState ? "Minimum processor state" : s == MinState1 ? "Minimum processor state (performance cores)" : s == Boost ? "Processor boost"
            : s == Preference ? "Energy preference" : s == Preference1 ? "Energy preference (performance cores)" : s.ToString();

        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("powrprof.dll")] static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr sub, IntPtr setting, byte[] buffer, ref uint size);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        const string Journal = "restore.txt", Outcome = "last-restore.txt", OnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce", OnceName = "PerfLimiter.Restore";

        sealed class Entry
        {
            internal Guid Scheme, Setting; internal bool Ac; internal uint Original, Applied, Prior;
            public override string ToString() => string.Join("|", Scheme, Setting, Ac ? "ac" : "dc", Original, Applied, Prior);
            internal static Entry Parse(string line)
            {
                var p = line.Split('|');
                return p.Length == 6 && Guid.TryParse(p[0], out var s) && Guid.TryParse(p[1], out var t) && uint.TryParse(p[3], out var o) && uint.TryParse(p[4], out var a) && uint.TryParse(p[5], out var b)
                    ? new Entry { Scheme = s, Setting = t, Ac = p[2] == "ac", Original = o, Applied = a, Prior = b } : null;
            }
        }

        internal static Guid Active()
        {
            uint e = PowerGetActiveScheme(IntPtr.Zero, out IntPtr p);
            if (e != 0) throw new Win32Exception((int)e);
            try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); } finally { LocalFree(p); }
        }
        internal static int? Read(Guid scheme, Guid setting, bool ac)
        {
            Guid sub = Processor;
            uint e = ac ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out uint v) : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out v);
            return e == 0 ? (int)v : null;
        }
        /// The plan's name as Windows shows it, or null. People can rename plans, so it never goes into the report.
        internal static string NameOfScheme(Guid scheme)
        {
            var b = new byte[1024]; uint size = 1024;
            return PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, b, ref size) == 0 && size is > 1 and <= 1024 ? System.Text.Encoding.Unicode.GetString(b, 0, (int)size).TrimEnd('\0') : null;
        }
        static uint Write(Guid scheme, Guid setting, bool ac, uint v)
        {
            Guid sub = Processor;
            return ac ? PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, v) : PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, v);
        }

        static List<Entry> Load() => Data.Read(Journal).Select(Entry.Parse).Where(e => e != null).ToList();
        static void Store(List<Entry> all)
        {
            if (all.Count > 0) { Data.Write(Journal, all.Select(e => e.ToString())); Once(true); }
            else { Data.Delete(Journal); Once(false); }
        }
        static void Once(bool on)
        {
            using var k = Registry.CurrentUser.CreateSubKey(OnceKey);
            if (k == null) return;
            if (!on) { k.DeleteValue(OnceName, false); return; }
            using var me = Process.GetCurrentProcess();
            k.SetValue(OnceName, "\"" + me.MainModule.FileName + "\" --restore");
        }
        // One lock for all accounts of this PC.
        static Mutex Shared()
        {
            const string name = @"Global\PerfLimiter.PowerPlan"; const MutexRights use = MutexRights.Synchronize | MutexRights.Modify;
            for (int i = 0; ; i++)
            {
                if (Mutex.TryOpenExisting(name, use, out var there)) return there;
                var rights = new MutexSecurity(); rights.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), use, AccessControlType.Allow));
                try { return new Mutex(false, name, out _, rights); } catch (UnauthorizedAccessException) when (i < 3) { }      // another account made it just now
            }
        }

        // Held by the app while its change is on record. Windows takes both away when the process ends, however it ends.
        internal const string OwnerName = @"Global\PerfLimiter.PowerPlan.Owner";
        static readonly string OwnerHere = OwnerName + "." + Account();
        static EventWaitHandle owner, ownerHere;
        static string Account() { using var me = WindowsIdentity.GetCurrent(); return me.User.Value; }
        static bool Take()
        {
            if (owner != null) return true;
            EventWaitHandle here = null, all = null; bool made = false;
            try { here = new EventWaitHandle(false, EventResetMode.ManualReset, OwnerHere); all = new EventWaitHandle(false, EventResetMode.ManualReset, OwnerName, out made); }
            catch (UnauthorizedAccessException) { }       // it is there and belongs to another account
            if (!made) { all?.Dispose(); here?.Dispose(); return false; }
            owner = all; ownerHere = here; return true;
        }
        static void Leave() { owner?.Dispose(); ownerHere?.Dispose(); owner = ownerHere = null; }
        static bool There(string name)
        {
            try { if (!EventWaitHandle.TryOpenExisting(name, out var e)) return false; e.Dispose(); return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
        /// Another Windows account has a change in the plan now. A record of this account waits until that one is gone.
        static bool Elsewhere() => owner == null && There(OwnerName) && !There(OwnerHere);

        /// A record of this account is there, and has to wait for the other one.
        internal static bool Waits => Changed && Elsewhere();

        static T Locked<T>(Func<T> work)
        {
            using var m = Shared();
            bool mine = false;
            try
            {
                try { mine = m.WaitOne(8000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) throw new TimeoutException("Another PerfLimiter process is changing the power plan.");
                return work();
            }
            finally { if (mine) m.ReleaseMutex(); }
        }

        internal static bool Changed => Data.Exists(Journal);
        /// The plan these changes belong to, or null without changes.
        internal static Guid? ChangedScheme() { var j = Load(); return j.Count == 0 ? null : j[0].Scheme; }

        /// Makes exactly these changes and takes back earlier ones that are no longer wanted. Everything is undone if Windows refuses a part.
        internal static void Set(IReadOnlyCollection<Want> wants) => Locked(() =>
        {
            if (!Take()) throw new InvalidOperationException("PerfLimiter has changed the power plan for another Windows account or session on this PC. Release it there first.");
            try { return Put(wants); } finally { if (!Changed) Leave(); }
        });
#if TESTS
        internal static int Refusals;      // how many of the next changes Windows is said to refuse
        internal static int Kept;          // how many of the next restores Windows is said to refuse
#endif
        static int Put(IReadOnlyCollection<Want> wants)
        {
            Guid scheme = Active();
            var all = Load();
            // Somebody else changed a value since. That is the one to come back to, not the one from before.
            foreach (var e in all.FindAll(x => x.Scheme == scheme))
                if (Read(scheme, e.Setting, e.Ac) is int v && v != (int)e.Applied && v != (int)e.Prior) e.Original = e.Applied = e.Prior = (uint)v;
            var target = new Dictionary<(Guid, bool), uint>();
            foreach (var w in wants)
                foreach (bool ac in w.Sides)
                    if (Read(scheme, w.Setting, ac) != null) target[(w.Setting, ac)] = (uint)w.Value;     // an absent setting means this PC has no such cores
            // A minimum above the new maximum would undo it.
            foreach (var (max, min) in new[] { (MaxState, MinState), (MaxState1, MinState1) })
                foreach (bool ac in new[] { true, false })
                    if (target.TryGetValue((max, ac), out uint m) && Original(all, scheme, min, ac) is int now && now > m) target[(min, ac)] = m;
            if (target.Count == 0 && wants.Count > 0) throw new InvalidOperationException("This Windows power plan has no such processor setting.");

            Undo(all, e => e.Scheme != scheme || !target.ContainsKey((e.Setting, e.Ac)));
            foreach (var t in target)
            {
                var e = all.Find(x => x.Scheme == scheme && x.Setting == t.Key.Item1 && x.Ac == t.Key.Item2);
                if (e == null) all.Add(e = new Entry { Scheme = scheme, Setting = t.Key.Item1, Ac = t.Key.Item2, Original = (uint)Read(scheme, t.Key.Item1, t.Key.Item2).Value, Applied = t.Value, Prior = t.Value });
                else { e.Prior = e.Applied; e.Applied = t.Value; }
            }
            Store(all);
            string refused = null;
#if TESTS
            if (Refusals > 0) { Refusals--; refused = "Refused, for a check."; }
#endif
            foreach (var e in all)
            {
                uint r = Write(e.Scheme, e.Setting, e.Ac, e.Applied);
                if (r != 0) { refused = NameOf(e.Setting) + ": " + new Win32Exception((int)r).Message; break; }
                if (Read(e.Scheme, e.Setting, e.Ac) != (int)e.Applied) { refused = NameOf(e.Setting) + ": Windows kept another value."; break; }
            }
            if (all.Count > 0 && refused == null) { uint r = PowerSetActiveScheme(IntPtr.Zero, ref scheme); if (r != 0) refused = new Win32Exception((int)r).Message; }
            if (refused != null) { Undo(all, _ => true); Store(all); throw new InvalidOperationException(refused); }
            return 0;
        }

        /// What a release would leave for each value of this plan: the one from before, or the newer choice of somebody else. The record is read once, for all of them.
        internal static Func<Guid, bool, int?> Later(Guid scheme)
        {
            var all = Load();
            return (setting, ac) =>
            {
                int? now = Read(scheme, setting, ac); var e = all.Find(x => x.Scheme == scheme && x.Setting == setting && x.Ac == ac);
                return e != null && (now == (int)e.Applied || now == (int)e.Prior) ? (int)e.Original : now;
            };
        }
        static int? Original(List<Entry> all, Guid scheme, Guid setting, bool ac) =>
            all.Find(x => x.Scheme == scheme && x.Setting == setting && x.Ac == ac) is { } e ? (int)e.Original : Read(scheme, setting, ac);

        /// How many values were written back, and how many were left as they are (changed by somebody else, plan gone, or already right).
        static (int Back, int Left) Undo(List<Entry> all, Predicate<Entry> which)
        {
            var schemes = new HashSet<Guid>(); int back = 0, left = 0;
            foreach (var e in all.FindAll(which))
            {
                int? now = Read(e.Scheme, e.Setting, e.Ac);
                bool ours = now == (int)e.Applied || now == (int)e.Prior;
                if (now == null || !ours || now == (int)e.Original) { all.Remove(e); schemes.Add(e.Scheme); left++; continue; }       // plan deleted, changed by somebody else, or already right
                if (Write(e.Scheme, e.Setting, e.Ac, e.Original) == 0 && Read(e.Scheme, e.Setting, e.Ac) == (int)e.Original) { all.Remove(e); schemes.Add(e.Scheme); back++; }
            }
            // Windows only takes over changed values when the plan is activated again. Never switch to another plan here.
            Guid active = Active();
            if (schemes.Contains(active)) PowerSetActiveScheme(IntPtr.Zero, ref active);
            return (back, left);
        }

        /// Puts every original value back. False: Windows refused some, and they stay on record for the next try.
        internal static bool Restore()
        {
            if (!Changed) { Leave(); return true; }
            try
            {
                return Locked(() =>
                {
                    if (Elsewhere()) { Remember("put off, because PerfLimiter has changed the power plan for another Windows account"); return false; }
#if TESTS
                    if (Kept > 0) { Kept--; return false; }
#endif
                    var all = Load(); var (back, left) = Undo(all, _ => true); Store(all); if (all.Count == 0) Leave();
                    Remember($"{back} values written back, {left} left as they were, {all.Count} not put back yet");
                    return all.Count == 0;
                });
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or TimeoutException or Win32Exception) { Remember("it did not finish, because the record or the power plan could not be used"); throw; }
        }
        // A time and counts, nothing else. Failing to write this note must never get in the way of the restore itself.
        static void Remember(string result)
        {
            try { Data.Write(Outcome, new[] { DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC|" + result }); }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
        }
        /// How the last attempt to put the power settings back ended, for the compatibility report.
        internal static string LastRestore
        {
            get
            {
                try { return Data.Read(Outcome).FirstOrDefault()?.Split('|') is { Length: 2 } p ? p[0] + ": " + p[1] + "." : "none has been needed."; }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { return "the note about it can't be read."; }
            }
        }

        /// For the sign-in, the installer and the recovery process: nobody is there to press a button again, so be stubborn.
        internal static bool RestoreForSure()
        {
            for (int i = 0; i < 8; i++)
            {
                if (i > 0) Thread.Sleep(250);
                try { if (Restore()) return true; } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or TimeoutException or Win32Exception) { }
            }
            try { if (Changed) Once(true); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { }      // Windows takes the entry away when it runs it
            return false;
        }

        /// True while Windows still has the values that were set.
        internal static bool Holds() => Load().All(e => Read(e.Scheme, e.Setting, e.Ac) == (int)e.Applied);
    }

    // What the active plan says right now, in words. "read" is handed in, so that the wording can be checked without a plan.
    internal static class PlanState
    {
        internal const string Gap = "Asked for, not in force";
        static readonly string[] BoostModes = { "off", "on", "aggressive", "efficient", "efficient aggressive", "aggressive up to the guaranteed level", "efficient aggressive up to the guaranteed level" };
        internal static string BoostWord(int v) => v >= 0 && v < BoostModes.Length ? BoostModes[v] : "mode " + v;
        internal static List<(string Label, string Value)> Lines(bool? mains, string plan, Func<Guid, bool, int?> read, IReadOnlyCollection<Want> wants)
        {
            string Both(Guid setting, Func<int, string> say)
            {
                int? ac = read(setting, true), dc = read(setting, false); if (ac == null && dc == null) return "Not in this power plan";
                string One(int? v) => v is int n ? say(n) : "not set"; return ac == dc ? One(ac) : One(ac) + " plugged in, " + One(dc) + " on battery";
            }
            var missing = new List<string>();
            foreach (var w in wants)
                foreach (bool ac in w.Sides)
                {
                    int? now = read(w.Setting, ac);
                    // The settings for performance cores are absent on most PCs, which is nothing to report.
                    if (now == null) { if (ac && w.Setting != PowerPlan.MaxState1 && w.Setting != PowerPlan.Preference1) missing.Add(PowerPlan.NameOf(w.Setting) + ": this plan has no such setting"); }
                    else if (now != w.Value) missing.Add($"{PowerPlan.NameOf(w.Setting)} {(ac ? "plugged in" : "on battery")}: asked for {w.Value}, Windows has {now}");
                }
            if (wants.Count > 0 && mains == false && wants.All(w => w.PluggedInOnly)) missing.Add("Nothing applies on battery: this profile works only while plugged in");
            if (wants.Count > 0 && mains == true && wants.All(w => w.BatteryOnly)) missing.Add("Nothing applies while plugged in: these values are for battery");
            List<(string, string)> lines = new()
            {
                ("Power source", mains is not bool m ? "Not reported" : m ? "Mains power" : "Battery"),
                ("Power plan", plan ?? "Name not reported"),
                (PowerPlan.NameOf(PowerPlan.MaxState), Both(PowerPlan.MaxState, v => v + "%")),
                (PowerPlan.NameOf(PowerPlan.Boost), Both(PowerPlan.Boost, BoostWord)),
                (PowerPlan.NameOf(PowerPlan.Preference) + " (0 work, 100 saving)", Both(PowerPlan.Preference, v => v.ToString(CultureInfo.InvariantCulture))),
            };
            // Some processors have two kinds of cores, and the plan has its own values for the fast ones. Shown only where it has them.
            foreach (var (setting, unit) in new[] { (PowerPlan.MaxState1, "%"), (PowerPlan.Preference1, "") })
                if (read(setting, true) != null || read(setting, false) != null) lines.Add((PowerPlan.NameOf(setting), Both(setting, v => v.ToString(CultureInfo.InvariantCulture) + unit)));
            lines.Add((Gap, wants.Count == 0 ? "Nothing is asked for" : missing.Count == 0 ? "Nothing: the plan has every value. The firmware can still overrule it." : string.Join(". ", missing)));
            return lines;
        }
    }

    // Keeps the PC awake while the app runs with this on. Windows forgets it by itself when the process ends.
    internal static class Awake
    {
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        static Thread holder; static ManualResetEvent stop; static DateTime ends = DateTime.MaxValue;
        internal static bool On => holder != null;
        /// When it ends by itself, in UTC. Null: it is off, or has no end.
        internal static DateTime? Ends => On && ends != DateTime.MaxValue ? ends : (DateTime?)null;
        /// On until this moment (UTC); null: until released.
        internal static void Keep(DateTime? until) { Set(true); ends = until ?? DateTime.MaxValue; }
        /// Whether a time was set and has passed.
        internal static bool Over(DateTime now) => On && now >= ends;
        /// How long the PC is still kept awake, in words; null when it isn't.
        internal static string Left(DateTime now)
        {
            if (!On) return null; if (ends == DateTime.MaxValue) return "until released";
            int m = (int)Math.Ceiling(Math.Max(0, (ends - now).TotalMinutes)); return m >= 60 ? $"{m / 60} h {m % 60:00} min left" : m + " min left";
        }
        /// Minutes 0: until released. Setting it again starts the time anew.
        internal static void Set(bool on, int minutes = 0)
        {
            ends = on && minutes > 0 ? DateTime.UtcNow.AddMinutes(minutes) : DateTime.MaxValue;
            if (on == On) return;
            if (!on) { stop.Set(); holder.Join(2000); holder = null; stop.Dispose(); return; }
            var s = stop = new ManualResetEvent(false);
            holder = new Thread(() => { SetThreadExecutionState(0x80000001); s.WaitOne(); SetThreadExecutionState(0x80000000); }) { IsBackground = true, Name = "Keep awake" };
            holder.Start();
        }
    }
}
