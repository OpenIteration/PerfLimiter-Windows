// A fault that is there at every reading is one message, not one every second. While it lasts, the window and the small panel show it.
using System.Collections.Generic;
using System.Linq;

namespace PerfLimiter
{
    internal sealed class Repeats
    {
        /// Seconds without the fault after which it counts as a new one. The power plan is looked at every fifth reading, in the tray that is every 15 seconds.
        internal const double Quiet = 40;
        readonly Dictionary<string, double> seen = new();
        /// Whether this was already said and has gone on since. Every answer starts the quiet time anew.
        internal bool Goes(string text, double now)
        {
            lock (seen)
            {
                foreach (string old in seen.Where(x => now - x.Value > Quiet).Select(x => x.Key).ToList()) seen.Remove(old);
                bool known = seen.ContainsKey(text); seen[text] = now; return known;
            }
        }
    }

    internal sealed partial class Engine
    {
        readonly Repeats repeats = new();
        /// Seconds a fault stays in view at least, so that one failed reading can be read too.
        const double InView = 8;
        readonly Dictionary<string, (string Text, string Shown, double At)> faults = new();      // by title: what is wrong now
        /// For problems the reading loop meets by itself. An answer to something the person did is always said. "shown" is what the window says for as long as it lasts.
        void TellOnce(string title, string text, string shown)
        {
            double now = clock.Elapsed.TotalSeconds; lock (faults) faults[title] = (text, shown, now);
            if (!repeats.Goes(title + "\n" + text, now)) Tell(title, text, true);
        }
        /// The same work went well.
        void Over(string title) { lock (faults) if (faults.TryGetValue(title, out var f) && clock.Elapsed.TotalSeconds - f.At >= InView) faults.Remove(title); }
        /// The faults that go on, in words. Null: none.
        internal string Fault { get { lock (faults) return faults.Count == 0 ? null : string.Join("\n", faults.Values.Select(f => f.Shown)); } }
        internal bool IsFault(string title, string text) { lock (faults) return faults.TryGetValue(title, out var f) && f.Text == text; }

        // Left out of the app: only the checks have a body for it.
        partial void Fail();
#if TESTS
        internal volatile string Failing;      // every reading fails with this message
        partial void Fail() { if (Failing is { } why) throw new System.IO.IOException(why); }
#endif
    }
}
