// Graphics adapters: names and memory from DXGI; load and memory use from the counters Task Manager shows;
// temperature, fan and power share from the display driver through Windows; watts from NVIDIA's own library.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace PerfLimiter
{
    internal sealed class Gpu
    {
        internal string Name, Luid; internal uint Vendor, Device; internal long DedicatedTotal, SharedTotal; internal uint LuidLow; internal int LuidHigh;
        internal int Bus = -1, Slot = -1; internal bool FanZero;      // FanZero: the driver answered, and wrote 0 for the fan
        internal uint SubSys; internal string Driver = "";             // the card maker's variant, and the version of its display driver
        internal double Load = double.NaN, Temperature = double.NaN, FanRpm = double.NaN, FanShare = double.NaN, PowerShare = double.NaN, Watts = double.NaN, Clock = double.NaN;
        internal long DedicatedUsed = -1, SharedUsed = -1;
        internal List<KeyValuePair<string, double>> Engines;      // load of each kind of engine, busiest first; null: not counted
        internal NvState Nv;               // null: not an NVIDIA GPU, or its driver library is absent
        internal string Maker => Vendor switch { 0x10DE => "NVIDIA", 0x1002 or 0x1022 => "AMD", 0x8086 => "Intel", 0x5143 or 0x4D4F4351 => "Qualcomm", 0x1414 => "Microsoft", _ => "Unknown maker" };
        // Qualcomm's graphics are always part of the processor.
        internal bool Integrated => DedicatedTotal < 1L << 30 && Vendor is 0x8086 or 0x1002 || Vendor is 0x5143 or 0x4D4F4351;
    }
    internal sealed class NvState { internal string Uuid; internal int Bus = -1, Slot = -1; internal double[] Fans, TargetRpm; internal double Temperature = double.NaN, Watts = double.NaN, FanShare = double.NaN, Clock = double.NaN; internal int Limit, Usual, Min, Max; /* milliwatts, 0 = not supported */ }

    // What one kind of card in one place with one driver has shown. Null: never asked, so not known. The LUID is no part of
    // it: it changes with every start of Windows and of the driver.
    internal sealed class GpuSupport
    {
        internal bool? Sensors, PowerTarget, FanChannel, FanPolicy, AutoReset;      // the last two: PerfLimiter sets no fan, so it never asks
        internal static string Key(Gpu g) => $"{g.Vendor:x4}:{g.Device:x4}:{g.SubSys:x8}, bus {g.Bus}.{g.Slot}, driver {(g.Driver.Length > 0 ? g.Driver : "unknown")}";
        internal string Say()
        {
            static string S(bool? v) => v == null ? "not asked" : v.Value ? "yes" : "no";
            return $"sensors {S(Sensors)}, power target {S(PowerTarget)}, fan channel {S(FanChannel)}, fan policy {S(FanPolicy)}, automatic fan reset {S(AutoReset)}";
        }
    }

    // Whether a local AI model fits in video memory. Arithmetic on numbers from the model's description, not a measurement.
    internal static class ModelMemory
    {
        /// What the context takes, at most: a key and a value of 2 bytes each, per layer, position and unit of width. Models that share heads need less.
        internal static long Context(int layers, int context, int width) => 4L * layers * context * width;
        /// The sentence to show, from the fields as typed.
        internal static string Say(string weights, string layers, string context, string width, IEnumerable<Gpu> cards)
        {
            bool Whole(string s, int most, out int v) => int.TryParse(s?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out v) && v >= 1 && v <= most;
            if (!Rule.TryGigabytes(weights, out double size) | !Whole(layers, 1000, out int l) | !Whole(context, 4_000_000, out int c) | !Whole(width, 65536, out int w))
                return "Fill in all four: the size of the model file in GB, and layers, context length and embedding width as whole numbers.";
            string G(double bytes) => (bytes / 1073741824.0).ToString("0.0") + " GB";
            double kept = Context(l, c, w), need = size * 1073741824.0 + kept; string sum = $"Estimate: at most {G(need)} (model {G(size * 1073741824.0)} and context {G(kept)}).";
            var card = cards.Where(g => !g.Integrated && g.DedicatedTotal > 0).OrderByDescending(g => g.DedicatedTotal).FirstOrDefault();
            if (card == null) return sum + " This PC has no graphics card with memory of its own to compare with.";
            return sum + $" {card.Name} has {G(card.DedicatedTotal)} of its own video memory: " + (need <= card.DedicatedTotal ? $"{G(card.DedicatedTotal - need)} are left for the program that runs the model and for your screen." : "that is not enough, so part of the model would be kept in normal memory and run much more slowly.");
        }
    }

    internal sealed class Gpus : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Desc { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Name; internal uint Vendor, Device, SubSys, Revision; internal UIntPtr Video, System, Shared; internal uint Low; internal int High; internal uint Flags; }
        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAdapter1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent(); void EnumOutputs(); void GetDesc(); [PreserveSig] int CheckInterfaceSupport(ref Guid type, out long version);
            [PreserveSig] int GetDesc1(out Desc d);
        }
        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFactory1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent(); void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
            [PreserveSig] int EnumAdapters1(uint i, out IAdapter1 a);
        }
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid id, [MarshalAs(UnmanagedType.Interface)] out IFactory1 f);

        [StructLayout(LayoutKind.Sequential)] struct OpenLuid { internal uint Low; internal int High; internal uint Adapter; }
        [StructLayout(LayoutKind.Sequential)] struct Query { internal uint Adapter; internal int Kind; internal IntPtr Data; internal int Size; }
        [StructLayout(LayoutKind.Sequential)] internal struct Perf { internal uint Index; internal ulong Memory, MemoryMax, MemoryMaxOc, Bandwidth, Pcie; internal uint Fan, Power, Temperature; internal byte State; }
        [StructLayout(LayoutKind.Sequential)] struct Address { internal uint Bus, Device, Function; }
        [StructLayout(LayoutKind.Sequential)] struct Segments { internal ulong Video, System, Shared; }
        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref OpenLuid o);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint a);

        internal static List<Gpu> Find()
        {
            var list = new List<Gpu>(); Guid id = typeof(IFactory1).GUID; IFactory1 f = null;
            try
            {
                if (CreateDXGIFactory1(ref id, out f) < 0 || f == null) return list;
                for (uint i = 0; f.EnumAdapters1(i, out var a) >= 0 && a != null; i++)
                {
                    if (a.GetDesc1(out var d) >= 0 && (d.Flags & 2) == 0 && !(d.Vendor == 0x1414 && d.Device == 0x8c))      // no software renderer
                        list.Add(new Gpu { Name = d.Name.Trim(), Vendor = d.Vendor, Device = d.Device, SubSys = d.SubSys, Driver = Driver(a), DedicatedTotal = (long)d.Video, SharedTotal = (long)d.Shared, LuidLow = d.Low, LuidHigh = d.High, Luid = LuidName(d.High, d.Low) });
                    Marshal.ReleaseComObject(a);
                }
            }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { } catch (COMException) { }
            finally { if (f != null) Marshal.ReleaseComObject(f); }
            foreach (var g in list) if (Ask(g, 6, new Address(), out var where) && where.Bus < 256) { g.Bus = (int)where.Bus; g.Slot = (int)where.Device; }
            // A 32-bit program gets memory sizes from DXGI that end at 4 GB. The display driver gives the whole number.
            if (IntPtr.Size == 4) foreach (var g in list) if (Ask(g, 3, new Segments(), out var room) && room.Video + room.Shared > 0) { g.DedicatedTotal = (long)room.Video; g.SharedTotal = (long)room.Shared; }
            return list.GroupBy(g => g.Luid).Select(g => g.First()).ToList();
        }
        static string Driver(IAdapter1 a) { var device = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); return a.CheckInterfaceSupport(ref device, out long v) >= 0 ? DriverVersion(v) : ""; }
        internal static string DriverVersion(long v) => $"{(v >> 48) & 0xffff}.{(v >> 32) & 0xffff}.{(v >> 16) & 0xffff}.{v & 0xffff}";
        internal static string LuidName(int high, uint low) => string.Format(CultureInfo.InvariantCulture, "luid_0x{0:X8}_0x{1:X8}", high, low);

        static bool Ask<T>(Gpu g, int kind, T input, out T answer) where T : struct
        {
            answer = input; var o = new OpenLuid { Low = g.LuidLow, High = g.LuidHigh }; int size = Marshal.SizeOf(typeof(T)); IntPtr p = IntPtr.Zero;
            try
            {
                if (D3DKMTOpenAdapterFromLuid(ref o) != 0) return false;
                try
                {
                    p = Marshal.AllocHGlobal(size); Marshal.StructureToPtr(input, p, false);
                    var q = new Query { Adapter = o.Adapter, Kind = kind, Data = p, Size = size };
                    if (D3DKMTQueryAdapterInfo(ref q) != 0) return false;
                    answer = (T)Marshal.PtrToStructure(p, typeof(T)); return true;
                }
                finally { D3DKMTCloseAdapter(ref o.Adapter); }
            }
            catch (EntryPointNotFoundException) { return false; }
            finally { if (p != IntPtr.Zero) Marshal.FreeHGlobal(p); }
        }

        internal List<Gpu> All { get; private set; }
        internal readonly INv Nv;
        readonly Func<List<Gpu>> find;
        readonly Func<Gpu, Perf?> ask; readonly Dictionary<string, GpuSupport> known = new();
        internal Gpus(INv nv, Func<List<Gpu>> look = null, Func<Gpu, Perf?> read = null) { Nv = nv; find = look ?? new Func<List<Gpu>>(Find); ask = read ?? (g => Ask(g, 62, new Perf(), out var p) ? p : (Perf?)null); All = find(); }
        /// What this kind of card has shown so far.
        internal GpuSupport Supports(Gpu g) { lock (known) return known.TryGetValue(GpuSupport.Key(g), out var s) ? s : new GpuSupport(); }
        /// After a card came or went, or its driver restarted. True when the list changed. A new list replaces the old one, so a reader of the old one is not disturbed.
        internal bool Rescan(bool seen = true)
        {
            var now = find(); if (now.Select(g => g.Luid).SequenceEqual(All.Select(g => g.Luid))) return false;
            All = now; Update(null, null, null, seen); return true;      // filled at once: a page built now must not take a new card for one without NVIDIA's control or a sensor
        }

        // "pid_1234_luid_0x00000000_0x0000C5D7_phys_0_eng_0_engtype_3D". Only parts of one engine may be added up.
        internal static bool Split(string instance, out int pid, out string luid, out string engine)
        {
            pid = 0; luid = engine = null;
            int l = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase); if (l < 0) return false;
            string rest = instance.Substring(l); int hash = rest.IndexOf('#'); if (hash > 0) rest = rest.Substring(0, hash);
            var p = rest.Split('_'); if (p.Length < 3) return false;
            luid = "luid_" + p[1].Replace("0X", "0x") + "_" + p[2].Replace("0X", "0x"); engine = rest;
            if (instance.StartsWith("pid_", StringComparison.OrdinalIgnoreCase)) int.TryParse(instance.Substring(4, Math.Max(0, l - 5)), NumberStyles.None, CultureInfo.InvariantCulture, out pid);
            return true;
        }
        /// The busiest engine of every adapter, and of every process.
        internal static (Dictionary<string, double> Adapters, Dictionary<int, double> Processes) Busy(IEnumerable<KeyValuePair<string, double>> engines)
        {
            var whole = new Dictionary<string, (string Luid, double Sum)>(StringComparer.OrdinalIgnoreCase); var own = new Dictionary<(int, string), double>();
            foreach (var e in engines)
            {
                if (e.Value < 0 || !Split(e.Key, out int pid, out string luid, out string engine)) continue;
                whole[engine] = (luid, (whole.TryGetValue(engine, out var w) ? w.Sum : 0) + e.Value);
                if (pid > 0) own[(pid, engine)] = (own.TryGetValue((pid, engine), out double o) ? o : 0) + e.Value;
            }
            var a = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); var p = new Dictionary<int, double>();
            foreach (var w in whole.Values) a[w.Luid] = Math.Min(100, Math.Max(a.TryGetValue(w.Luid, out double v) ? v : 0, w.Sum));
            foreach (var o in own) p[o.Key.Item1] = Math.Min(100, Math.Max(p.TryGetValue(o.Key.Item1, out double v) ? v : 0, o.Value));
            return (a, p);
        }
        /// On every adapter the busiest engine of each kind, named as Windows names it (3D, Copy, VideoDecode ...), busiest first.
        internal static Dictionary<string, List<KeyValuePair<string, double>>> Engines(IEnumerable<KeyValuePair<string, double>> engines)
        {
            var whole = new Dictionary<string, (string Luid, string Kind, double Sum)>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in engines)
            {
                if (e.Value < 0 || !Split(e.Key, out _, out string luid, out string engine)) continue;
                int at = engine.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase); if (at < 0 || engine.Length == at + 8) continue;
                whole[engine] = (luid, engine.Substring(at + 8), (whole.TryGetValue(engine, out var w) ? w.Sum : 0) + e.Value);
            }
            return whole.Values.GroupBy(x => x.Luid, StringComparer.OrdinalIgnoreCase).ToDictionary(a => a.Key, a => a.GroupBy(x => x.Kind).Select(k => new KeyValuePair<string, double>(k.Key, Math.Min(100, k.Max(x => x.Sum)))).OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).ToList(), StringComparer.OrdinalIgnoreCase);
        }
        internal static string EngineText(List<KeyValuePair<string, double>> engines)
        {
            if (engines == null || engines.Count == 0) return "not counted by Windows";
            var busy = engines.Where(x => x.Value >= 1).Take(4).Select(x => x.Key + " " + x.Value.ToString("0", CultureInfo.InvariantCulture) + "%").ToList();
            return busy.Count == 0 ? "all idle" : string.Join(", ", busy);
        }
        /// The card's own memory and the normal memory it borrows. Two different places: never added up.
        internal static string MemoryText(Gpu g)
        {
            string Part(long used, long total) => (used < 0 ? "not counted" : Size(used)) + (total > 0 ? " of " + Size(total) : "");
            static string Size(long b) => b >= 1L << 30 ? (b / 1073741824.0).ToString("0.0") + " GB" : (b >> 20).ToString("N0") + " MB";
            return "dedicated " + Part(g.DedicatedUsed, g.DedicatedTotal) + "; shared " + Part(g.SharedUsed, g.SharedTotal);
        }
        static long Sum(List<KeyValuePair<string, double>> list, string luid)
        {
            if (list == null) return -1; double s = 0; bool any = false;
            foreach (var v in list) if (Split(v.Key, out _, out string l, out _) && string.Equals(l, luid, StringComparison.OrdinalIgnoreCase)) { s += v.Value; any = true; }
            return any ? (long)s : -1;
        }

        internal void Update(Dictionary<string, double> load, List<KeyValuePair<string, double>> dedicated, List<KeyValuePair<string, double>> shared, bool seen)
        {
            // In a laptop with two graphics chips, asking NVIDIA again and again keeps the big one awake and drains the battery. So only while somebody looks.
            // The same holds for the question to its display driver: the chip that is part of the processor is always asked.
            bool asleep = !seen && All.Any(g => g.Integrated);
            var nv = !asleep ? Nv?.Read() : null;
            foreach (var g in All)
            {
                g.Load = load == null ? double.NaN : load.TryGetValue(g.Luid, out double v) ? v : 0;
                g.DedicatedUsed = Sum(dedicated, g.Luid); g.SharedUsed = Sum(shared, g.Luid);
                g.Temperature = g.FanRpm = g.PowerShare = g.FanShare = g.Watts = g.Clock = double.NaN; g.Nv = null; g.FanZero = false;
                bool may = !asleep || g.Integrated;
                if (may && ask(g) is { } p)
                {
                    // Drivers leave fields they don't fill at zero. Zero degrees or zero power is "no reading", not a measurement.
                    if (p.Temperature is > 0 and < 1500) g.Temperature = p.Temperature / 10.0;
                    if (p.Fan is > 0 and < 20000) g.FanRpm = p.Fan;
                    g.FanZero = p.Fan == 0 && p.Temperature > 0;
                    if (p.Power is > 0 and < 3000) g.PowerShare = p.Power / 10.0;
                }
                if (nv != null && g.Vendor == 0x10DE)
                {
                    var n = Match(g, nv, All);
                    if (n != null) { g.Nv = n; g.Watts = n.Watts; g.FanShare = n.FanShare; g.Clock = n.Clock; if (!double.IsNaN(n.Temperature)) g.Temperature = n.Temperature; }
                }
                if (may) Learn(g);
            }
        }
        void Learn(Gpu g)
        {
            lock (known)
            {
                string key = GpuSupport.Key(g); if (!known.TryGetValue(key, out var can)) known[key] = can = new GpuSupport();
                // Once seen stays seen: a sensor that is silent for a moment is still there.
                can.Sensors = can.Sensors == true || !double.IsNaN(g.Temperature) || !double.IsNaN(g.FanRpm) || !double.IsNaN(g.PowerShare) || !double.IsNaN(g.Watts);
                can.FanChannel = can.FanChannel == true || !double.IsNaN(g.FanRpm) || g.FanZero || g.Nv?.Fans?.Length > 0;
                if (g.Nv != null) can.PowerTarget = g.Nv.Usual > 0 && g.Nv.Min < g.Nv.Usual;
            }
        }
        /// Which of NVIDIA's cards this one is. Only a certain answer counts: with two possible ones there is none, and so no control.
        internal static NvState Match(Gpu g, List<NvState> nv, List<Gpu> all)
        {
            var mine = all.Where(x => x.Vendor == 0x10DE).ToList(); if (nv.Count == 1 && mine.Count == 1) return nv[0];
            bool Same(int bus, int slot) => g.Bus >= 0 && bus == g.Bus && slot == g.Slot; var fit = nv.Where(x => Same(x.Bus, x.Slot)).ToList();
            return fit.Count == 1 && mine.Count(x => Same(x.Bus, x.Slot)) == 1 ? fit[0] : null;
        }
        public void Dispose() => Nv?.Dispose();
    }

    // NVIDIA's management library. It comes with the driver, in System32. Nothing else is ever loaded.
    internal interface INv : IDisposable { List<NvState> Read(); string SetLimit(string uuid, int milliwatts); }

    internal sealed class Nvml : INv
    {
        const string Lib = "nvml.dll"; const DllImportSearchPath Only = DllImportSearchPath.System32; const CallingConvention C = CallingConvention.Cdecl;      // as in NVIDIA's header; only x86 has more than one
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        struct Pci { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)] internal string Legacy; internal uint Domain, Bus, Device, Id, SubSys; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string BusId; }
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlInit_v2();
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlShutdown();
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetCount_v2(out uint n);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
        [DllImport(Lib, CallingConvention = C, CharSet = CharSet.Ansi), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetHandleByUUID(string uuid, out IntPtr d);
        [DllImport(Lib, CallingConvention = C, CharSet = CharSet.Ansi), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetUUID(IntPtr d, StringBuilder uuid, uint size);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetPciInfo_v3(IntPtr d, out Pci p);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetTemperature(IntPtr d, int sensor, out uint c);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetPowerUsage(IntPtr d, out uint mw);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetFanSpeed(IntPtr d, out uint percent);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetNumFans(IntPtr d, out uint n);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr d, uint fan, out uint percent);
        // nvmlFanSpeedInfo_v1_t of NVIDIA's header. The first field says which shape it is: its size, and version 1 in the top byte.
        [StructLayout(LayoutKind.Sequential)] internal struct FanInfo { internal uint Version, Fan, Speed; internal static FanInfo For(uint fan) => new() { Version = 12 | 1 << 24, Fan = fan }; }
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr d, ref FanInfo info);      // read only; newer drivers
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetClockInfo(IntPtr d, int kind, out uint mhz);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetPowerManagementLimit(IntPtr d, out uint mw);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetPowerManagementDefaultLimit(IntPtr d, out uint mw);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceGetPowerManagementLimitConstraints(IntPtr d, out uint min, out uint max);
        [DllImport(Lib, CallingConvention = C), DefaultDllImportSearchPaths(Only)] static extern int nvmlDeviceSetPowerManagementLimit(IntPtr d, uint mw);

        bool open;
        internal static Nvml Open()
        {
            try { return nvmlInit_v2() == 0 ? new Nvml { open = true } : null; }
            catch (DllNotFoundException) { return null; } catch (EntryPointNotFoundException) { return null; } catch (BadImageFormatException) { return null; }
        }
        static NvState State(IntPtr d)
        {
            var s = new NvState(); var id = new StringBuilder(96);
            if (nvmlDeviceGetUUID(d, id, 96) != 0) return null; s.Uuid = id.ToString();
            if (nvmlDeviceGetPciInfo_v3(d, out var p) == 0) { s.Bus = (int)p.Bus; s.Slot = (int)p.Device; }
            if (nvmlDeviceGetTemperature(d, 0, out uint v) == 0) s.Temperature = v;
            if (nvmlDeviceGetPowerUsage(d, out v) == 0) s.Watts = v / 1000.0;
            if (nvmlDeviceGetFanSpeed(d, out v) == 0) s.FanShare = v;
            // What the driver asks of each fan, not a measured speed. Older drivers don't have these two.
            try { if (nvmlDeviceGetNumFans(d, out uint fans) == 0 && fans is > 0 and < 9) { s.Fans = new double[fans]; for (uint i = 0; i < fans; i++) s.Fans[i] = nvmlDeviceGetFanSpeed_v2(d, i, out v) == 0 ? v : double.NaN; } } catch (EntryPointNotFoundException) { }
            // The speed the driver intends for each fan. It is no measurement either, and a driver may lack the function.
            if (s.Fans != null) s.TargetRpm = Targets(s.Fans.Length, i => { var f = FanInfo.For(i); return nvmlDeviceGetFanSpeedRPM(d, ref f) == 0 ? f.Speed : double.NaN; });
            if (nvmlDeviceGetClockInfo(d, 0, out v) == 0) s.Clock = v;
            if (nvmlDeviceGetPowerManagementLimit(d, out uint now) == 0 && nvmlDeviceGetPowerManagementDefaultLimit(d, out uint usual) == 0 && nvmlDeviceGetPowerManagementLimitConstraints(d, out uint min, out uint max) == 0)
            { s.Limit = (int)now; s.Usual = (int)usual; s.Min = (int)min; s.Max = (int)max; }
            return s;
        }
        /// Asks once per fan. Null where the driver's library has no such function.
        internal static double[] Targets(int fans, Func<uint, double> ask)
        {
            var rpm = new double[fans];
            try { for (uint i = 0; i < fans; i++) rpm[i] = ask(i); } catch (EntryPointNotFoundException) { return null; }
            return rpm;
        }
        public List<NvState> Read()
        {
            var list = new List<NvState>();
            try
            {
                if (!open || nvmlDeviceGetCount_v2(out uint n) != 0) return list;
                for (uint i = 0; i < n; i++) if (nvmlDeviceGetHandleByIndex_v2(i, out var d) == 0 && State(d) is { } s) list.Add(s);
            }
            catch (EntryPointNotFoundException) { }
            return list;
        }
        public string SetLimit(string uuid, int milliwatts)
        {
            if (nvmlDeviceGetHandleByUUID(uuid, out var d) != 0) return "The graphics card is gone.";
            return nvmlDeviceSetPowerManagementLimit(d, (uint)milliwatts) switch
            { 0 => null, 3 => "The NVIDIA driver doesn't allow a power limit on this card.", 4 => "Windows denied administrator rights.", 2 => "The driver rejected this value.", var e => "The NVIDIA driver refused (code " + e + ")." };
        }
        public void Dispose() { if (open) { open = false; nvmlShutdown(); } }
    }
}
