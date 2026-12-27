// Which processes have a CPU limit, on the disk before the limit is set.
//
// Only the app and the recovery process hold a limit's job. If both are ended while the limited app goes on running,
// nothing can take the limit off any more: Windows keeps a process in its job until it ends. A new PerfLimiter reads
// here which apps that may be, and says so instead of showing a limit of its own.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace PerfLimiter
{
    internal static class LimitNotes
    {
        const string Name = "limited.txt";
        internal sealed class Line
        {
            internal int Id, Percent; internal long Born; internal string Job, Path;
            public override string ToString() => string.Join("|", Id.ToString(CultureInfo.InvariantCulture), Born.ToString(CultureInfo.InvariantCulture), Percent.ToString(CultureInfo.InvariantCulture), Job, Path);
            internal static Line Parse(string line)
            {
                var p = line.Split(new[] { '|' }, 5);
                return p.Length == 5 && int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out int id) && long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out long born) && int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out int percent) && percent is >= 5 and <= 95
                    ? new Line { Id = id, Born = born, Percent = percent, Job = p[3], Path = p[4] } : null;
            }
        }
        /// Replaces what is noted for this job.
        internal static void Set(string job, int percent, string path, IEnumerable<(int Id, long Born)> parts) => Change(all =>
        {
            all.RemoveAll(x => x.Job == job);
            all.AddRange(parts.Select(p => new Line { Id = p.Id, Born = p.Born, Percent = percent, Job = job, Path = path }));
        });
        /// These limits are off, or their apps have ended.
        internal static void Remove(params string[] jobs) { if (Data.Exists(Name)) Change(all => all.RemoveAll(x => jobs.Contains(x.Job))); }
        /// The noted processes that are still running. The others are taken off the list.
        internal static List<Line> Running()
        {
            var found = new List<Line>(); if (!Data.Exists(Name)) return found;
            Change(all =>
            {
                var alive = new HashSet<(int, long)>(Processes.Read().Select(p => p.Key));
                if (alive.Count > 0) all.RemoveAll(x => !alive.Contains((x.Id, x.Born)));       // no list at all is a failed reading
                found.AddRange(all);
            });
            return found;
        }
        // The app and the recovery process may both be here.
        static void Change(Action<List<Line>> work)
        {
            using var m = new Mutex(false, @"Local\PerfLimiter.LimitNotes"); bool mine = false;
            try
            {
                try { mine = m.WaitOne(4000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) throw new TimeoutException("Another PerfLimiter process is using the list of limits.");
                var all = Data.Read(Name).Select(Line.Parse).Where(x => x != null).ToList(); var before = all.Select(x => x.ToString()).ToList(); work(all);
                var after = all.Select(x => x.ToString()).ToList(); if (after.SequenceEqual(before)) return;
                if (after.Count > 0) Data.Write(Name, after); else Data.Delete(Name);
            }
            finally { if (mine) m.ReleaseMutex(); }
        }
    }
}
