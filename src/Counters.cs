// Windows performance counters (PDH). A counter this PC doesn't have is left out; it never becomes a zero.
// Right after the sign-in, or while a driver is being replaced, Windows may not know a counter yet. So a missing one is
// looked for again, soon at first and then rarely, only while readings are taken anyway. If all readings fail, the question is asked anew.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PerfLimiter
{
    internal sealed class Counters : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string file, IntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr output);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        // PDH_FMT_COUNTERVALUE_ITEM. The value is a structure of its own with 8-byte alignment, so these places are the same for 4-byte and 8-byte pointers.
        [StructLayout(LayoutKind.Explicit, Size = 24)] struct Item { [FieldOffset(0)] internal IntPtr Name; [FieldOffset(8)] internal uint Status; [FieldOffset(16)] internal double Value; }

        IntPtr query, buffer; uint room; readonly Dictionary<string, IntPtr> counters = new();
        readonly (string Key, string Path)[] wanted; int since, failed; bool closed;      // since: readings since a missing counter was last looked for. failed: readings that failed one after the other
        internal int Tries { get; private set; }
#if TESTS
        internal static string Blind;      // the key of a counter Windows doesn't know for now
        internal void Break() { PdhCloseQuery(query); query = IntPtr.Zero; }
#endif
        internal Counters(params (string Key, string Path)[] wanted) { this.wanted = wanted; Open(); }
        void Open()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query); counters.Clear();
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
            Add(); PdhCollectQueryData(query);
        }
        void Add()
        {
            foreach (var w in wanted)
            {
#if TESTS
                if (w.Key == Blind) continue;
#endif
                if (!counters.ContainsKey(w.Key) && PdhAddEnglishCounter(query, w.Path, IntPtr.Zero, out var c) == 0) counters[w.Key] = c;
            }
        }
        internal bool Has(string key) => counters.ContainsKey(key);
        internal bool Collect()
        {
            if (closed) return false;
            // After 20 readings, 80 more and 320 more, then every 1200. Most PCs lack one of them for good, so it becomes rare, but it doesn't end.
            if (query != IntPtr.Zero && counters.Count < wanted.Length && ++since >= (Tries < 3 ? 20 << (2 * Tries) : 1200)) { since = 0; Tries++; Add(); }
            if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0) { failed = 0; return true; }
            if (++failed % 60 == 15) Open();      // a new question has no values yet: the next reading brings the first ones
            return false;
        }

        /// Every instance with its value. Null: no counter or no reading. The same name can come more than once.
        internal List<KeyValuePair<string, double>> Read(string key)
        {
            if (!counters.TryGetValue(key, out var c)) return null;
            for (int i = 0; i < 4; i++)
            {
                uint size = room, format = 0x200 | 0x8000;                        // double, not capped at 100
                uint status = PdhGetFormattedCounterArray(c, format, ref size, out uint count, room == 0 ? IntPtr.Zero : buffer);
                if (status == 0x800007D2) { if (size > 1 << 25) return null; Room(Math.Max(size + 4096, room * 2)); continue; }
                if (status != 0 || room == 0) return null;
                int stride = Marshal.SizeOf(typeof(Item)); var list = new List<KeyValuePair<string, double>>((int)count);
                for (int n = 0; n < count; n++)
                {
                    var v = (Item)Marshal.PtrToStructure(IntPtr.Add(buffer, n * stride), typeof(Item));
                    if (v.Status <= 1 && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value)) list.Add(new(Marshal.PtrToStringUni(v.Name) ?? "", v.Value));
                }
                return list;
            }
            return null;
        }
        void Room(uint size) { if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer); buffer = Marshal.AllocHGlobal((int)size); room = size; }
        public void Dispose()
        {
            closed = true; if (query != IntPtr.Zero) PdhCloseQuery(query); query = IntPtr.Zero;
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero; counters.Clear();
        }
    }
}
