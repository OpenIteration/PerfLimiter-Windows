// The NVIDIA power limit needs administrator rights. Only this small part gets them: a second copy of the program that
// knows two commands, and one question: which limit of ours a card has. It accepts nothing above the card's normal limit or above the limit it had before, and puts the earlier limit back when the app
// asks, ends or crashes. The driver also forgets the limit when the PC restarts.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PerfLimiter
{
    internal static class GpuAgent
    {
        internal static int Main(string pipe)
        {
            if (!Regex.IsMatch(pipe, "^PerfLimiter-[0-9a-f]{32}$")) return 2;
            using var nv = Nvml.Open();
            using var p = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Identification);
            try { p.Connect(8000); } catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return 1; }
            using var r = new StreamReader(p); using var w = new StreamWriter(p) { AutoFlush = true };
            return Serve(r, w, nv);
        }

        internal const string Unsure = "The graphics card could not be read, so the earlier power limit is not confirmed. The lower one may still be set until the PC restarts.";
        internal const string OwnerName = @"Global\PerfLimiter.GpuLimit.Owner.", Elsewhere = "PerfLimiter has lowered this card for another Windows account. Release it there first.";
        /// pause: milliseconds between two tries to read a card that doesn't answer; twelve tries come after the first.
        internal static int Serve(TextReader r, TextWriter w, INv nv, int pause = 250)
        {
            var before = new Dictionary<string, (int Old, int Ours)>(); var held = new Dictionary<string, EventWaitHandle>();
            // Held for a card as long as its limit is on record here. Windows takes it away when this process ends, however it ends.
            // Another account's administrator part must not take our limit for the card's own: it would put that one back at its end.
            bool Take(string uuid)
            {
                if (held.ContainsKey(uuid)) return true;
                for (int i = 0; ; i++)
                {
                    try { var mine = new EventWaitHandle(false, EventResetMode.ManualReset, OwnerName + uuid.Replace('\\', '_'), out bool made); if (made) { held[uuid] = mine; return true; } mine.Dispose(); }
                    catch (UnauthorizedAccessException) { }       // it is there and belongs to another account
                    if (i == 3) return false;
                    Thread.Sleep(pause);      // the part of a copy that has just ended may still be putting the limit back
                }
            }
            void Forget(string uuid) { before.Remove(uuid); if (held.TryGetValue(uuid, out var mine)) { mine.Dispose(); held.Remove(uuid); } }
            int left = 0;       // a limit the last restore found that is neither ours nor the earlier one
            string Restore(string only = null)      // only: this card. Another one keeps its limit
            {
                left = 0;
                for (int i = 0; ; i++)
                {
                    string bad = null; bool unread = false; var cards = nv.Read();
                    foreach (var b in before.Where(x => only == null || x.Key == only).ToList())
                    {
                        // Without a reading nothing is known about the limit: it stays on record.
                        if (cards.Find(x => x.Uuid == b.Key) is not { Limit: > 0 } now) { unread = true; continue; }
                        // The driver or another tool changed it since: that value stays, and the answer names it.
                        if (now.Limit != b.Value.Ours && now.Limit != b.Value.Old) left = now.Limit;
                        if (now.Limit == b.Value.Ours && now.Limit != b.Value.Old && nv.SetLimit(b.Key, b.Value.Old) is { } e) bad = e; else Forget(b.Key);
                    }
                    if (!unread) return bad;
                    if (i == 12) return bad ?? Unsure;
                    Thread.Sleep(pause);
                }
            }
            string Do(string line)
            {
                if (nv == null) return "The NVIDIA driver library is not available.";
                if (line == "restore") return Restore();
                var p = line.Split(' ');
                if (p.Length != 3 || p[0] != "set" || !int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out int mw)) return "Unknown command.";
                var s = nv.Read().Find(x => x.Uuid == p[1]);
                if (s == null || s.Usual == 0) return "This card has no adjustable power limit.";
                int old = before.TryGetValue(p[1], out var b) ? b.Old : s.Limit;
                if (mw < s.Min || mw > Math.Min(s.Usual, s.Max)) return "Outside the range the driver allows.";
                if (mw > old) return "That is above the limit the card had before. PerfLimiter only lowers it.";
                if (!Take(p[1])) return Elsewhere;
                before[p[1]] = (old, mw);
                string bad = nv.SetLimit(p[1], mw);
                if (bad == null && nv.Read().Find(x => x.Uuid == p[1])?.Limit != mw) bad = "The driver kept another limit.";
                if (bad != null) { before[p[1]] = (old, nv.Read().Find(x => x.Uuid == p[1]) is { Limit: > 0 } kept ? kept.Limit : mw); if (Restore(p[1]) is { } still && still != bad) bad += " " + still; }
                return bad;
            }
            try { while (r.ReadLine() is { } line) { if (line.StartsWith("has ", StringComparison.Ordinal)) { w.WriteLine("has " + (before.TryGetValue(line.Substring(4), out var now) ? now.Ours : 0).ToString(CultureInfo.InvariantCulture)); w.Flush(); continue; } string bad = Do(line); w.WriteLine(bad != null ? "no " + bad : line == "restore" && left > 0 ? "left " + left.ToString(CultureInfo.InvariantCulture) : "ok"); w.Flush(); } }
            catch (IOException) { }
            try { return nv == null || Restore() == null ? 0 : 3; } finally { foreach (var mine in held.Values) mine.Dispose(); }
        }
    }

    // The app's side of it.
    internal sealed class GpuLimit : IDisposable
    {
        NamedPipeServerStream pipe; StreamReader reader; StreamWriter writer;
        // One question at a time: a release can come while a limit is being set, or while Windows still asks for the rights.
        readonly object talking = new(), starting = new(); int releases;
        internal const string Meanwhile = "The limit was released meanwhile, so it was not set.";
        /// Starts the administrator part for this pipe. Tests put a thread of their own here.
        internal Func<string, IDisposable> Launch = name =>
            Process.Start(new ProcessStartInfo(Processes.OwnPath, "--gpu-agent " + name) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
        /// One card with a limit of ours. Instead: the driver's limit when it is no longer the one that was set (after sleep or a driver restart, or by another tool); null while it holds.
        internal sealed class Lowered { internal string Uuid; internal int Milliwatts; internal int? Instead; }
        Lowered[] cards = new Lowered[0];      // replaced as a whole, the newest last
        internal Lowered[] Cards => Volatile.Read(ref cards);
        /// The limit of this card. Null: PerfLimiter has set none.
        internal Lowered For(string uuid) => Array.Find(Cards, c => c.Uuid == uuid);
        void Put(string uuid, int milliwatts) { var next = Cards.Where(c => c.Uuid != uuid).ToList(); if (milliwatts > 0) next.Add(new Lowered { Uuid = uuid, Milliwatts = milliwatts }); Volatile.Write(ref cards, next.ToArray()); }
        internal bool On => Cards.Length > 0;
        /// The card that was set last.
        internal string Uuid => Cards.LastOrDefault()?.Uuid;
        internal int Milliwatts => Cards.LastOrDefault()?.Milliwatts ?? 0;
        internal int? Instead => Cards.LastOrDefault()?.Instead;
        /// After Release: a limit that was found in place and left there; 0 when the earlier one is back.
        internal int Left { get; private set; }
        /// Only a card that was read says anything; without it, what was known before stays.
        internal static int? Other(int? before, string uuid, int asked, IEnumerable<NvState> read) =>
            read?.FirstOrDefault(c => c?.Uuid == uuid) is { Limit: > 0 } card ? (card.Limit == asked ? (int?)null : card.Limit) : before;
        internal void Compare(IEnumerable<NvState> read) { var seen = read?.ToList(); foreach (var c in Cards) c.Instead = Other(c.Instead, c.Uuid, c.Milliwatts, seen); }

        /// Null when done, otherwise the reason. Windows asks for administrator rights the first time.
        internal string Set(string uuid, int milliwatts)
        {
            int before = Volatile.Read(ref releases);
            lock (starting) if (writer == null && Start() is { } no) return no;      // two cards at once: one administrator part, asked for once. A release doesn't wait here
            lock (talking)
            {
                if (before != releases) { if (!On) Close(); return Meanwhile; }
                // The release that was still under way above, or a question without an answer, has closed the pipe since.
                if (writer == null) return Meanwhile;
                if (Ask("set " + uuid + " " + milliwatts.ToString(CultureInfo.InvariantCulture)) is { } bad)
                {
                    // The card is back at its earlier limit, or keeps one of ours when that was refused too. The others are as they were.
                    has = -1; if (writer != null && Ask("has " + uuid) == null && has >= 0) Put(uuid, has);
                    return bad;
                }
                Put(uuid, milliwatts); Left = 0; return null;
            }
        }
        /// Who may talk through the pipe: this account, and an administrator, because in an ordinary account Windows starts the part as the administrator who agreed.
        internal static PipeSecurity Who()
        {
            var who = new PipeSecurity();
            using (var me = WindowsIdentity.GetCurrent()) who.AddAccessRule(new PipeAccessRule(me.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            who.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            return who;
        }
        string Start()
        {
            string name = "PerfLimiter-" + Guid.NewGuid().ToString("N");
            var mine = pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 1024, 1024, Who());
            try
            {
                using var agent = Launch(name);
                var wait = mine.WaitForConnectionAsync();
                if (!wait.Wait(12000)) { Close(); return "The administrator part did not start."; }
            }
            catch (Win32Exception e) { Close(); return e.NativeErrorCode == 1223 ? "You declined the administrator request. Nothing was changed." : e.Message; }
            catch (AggregateException) { Close(); return "The administrator part did not start."; }
            reader = new StreamReader(mine); writer = new StreamWriter(mine) { AutoFlush = true };
            return null;
        }
        int has;      // the last answer to "has"
        string Ask(string line)
        {
            try
            {
                writer.WriteLine(line); var from = reader; var a = Task.Run(() => from.ReadLine());
                if (a.Wait(8000) && a.Result is { } said)
                {
                    if (said == "ok") return null;
                    if (said.StartsWith("left ", StringComparison.Ordinal) && int.TryParse(said.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out int mw)) { Left = mw; return null; }
                    if (said.StartsWith("has ", StringComparison.Ordinal) && int.TryParse(said.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out int ours)) { has = ours; return null; }
                    return said.StartsWith("no ", StringComparison.Ordinal) ? said.Substring(3) : "Unclear answer.";
                }
            }
            catch (IOException) { } catch (AggregateException) { } catch (ObjectDisposedException) { }
            Close(); return "The administrator part stopped answering, so the earlier power limit is not confirmed. A lower one may still be set until the PC restarts.";
        }
        internal string Release()
        {
            Interlocked.Increment(ref releases);
            lock (talking)
            {
                Left = 0; if (writer == null) return null;       // nothing was ever set: no administrator part, or none yet
                string bad = Ask("restore"); if (bad == null) Close();
                return bad;
            }
        }
        void Close() { Volatile.Write(ref cards, new Lowered[0]); pipe?.Dispose(); pipe = null; reader = null; writer = null; }
        public void Dispose() { Release(); Close(); }
    }
}
