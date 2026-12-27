// Battery facts from the battery driver itself.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PerfLimiter
{
    internal sealed class BatteryState
    {
        internal double Percent = double.NaN, Watts = double.NaN, Volts = double.NaN, Health = double.NaN;     // Watts: plus while charging, minus while discharging
        internal long Design, Full, Remaining; internal int Cycles; internal bool PluggedIn, Charging, Discharging; internal int Count;
        internal DateTime Taken = DateTime.UtcNow;       // when the battery answered: one answer is shown for several readings
    }
    // A message, if the person asked for it, when the battery reaches a level while plugged in. It cannot stop the charging.
    internal sealed class ChargeReminder
    {
        internal const int Level = 80; bool said;
        /// The message to show, once for each time the level is reached; otherwise null.
        internal string Check(BatteryState b, bool wanted)
        {
            if (b == null || !b.PluggedIn || b.Percent < Level - 5) said = false;
            if (!wanted || said || b == null || !b.PluggedIn || !(b.Percent >= Level)) return null;
            said = true; return $"The battery is at {b.Percent:0}% and still plugged in. Unplug it if you want to keep it near {Level}%: PerfLimiter can’t stop the charging.";
        }
    }
    internal static class Battery
    {
        [StructLayout(LayoutKind.Sequential)] struct Interface { internal int Size; internal Guid Class; internal int Flags; internal IntPtr Reserved; }
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(ref Guid c, string e, IntPtr w, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid c, uint i, ref Interface d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref Interface d, IntPtr detail, int size, out int needed, IntPtr info);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inSize, byte[] output, int outSize, out int got, IntPtr o);
        [StructLayout(LayoutKind.Sequential)] struct SystemPower { internal byte Ac, Flag, Percent, Saver; internal int Seconds, FullSeconds; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SystemPower s);

        internal static bool PluggedIn => GetSystemPowerStatus(out var s) && s.Ac == 1;
        internal static bool Saver => GetSystemPowerStatus(out var s) && s.Saver == 1;
        /// Mains or battery. Null: Windows doesn't say.
        internal static bool? Mains => GetSystemPowerStatus(out var s) && s.Ac <= 1 ? s.Ac == 1 : null;

        /// What one pack answered. Status false: it gave no status.
        internal struct Pack { internal uint Can; internal long Design, Full; internal int Cycles; internal bool Status; internal uint State, Left, Millivolts; internal int Rate; }

        /// Null: this PC has no battery.
        internal static BatteryState Read()
        {
            if (!GetSystemPowerStatus(out var s) || s.Flag == 255 || (s.Flag & 128) != 0) return null;
            var packs = new List<Pack>();
            foreach (string path in Paths())
            {
                using var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                var tag = new byte[4];
                if (h.IsInvalid || !DeviceIoControl(h, 0x294040, new byte[4], 4, tag, 4, out _, IntPtr.Zero) || BitConverter.ToInt32(tag, 0) == 0) continue;
                var ask = new byte[12]; Buffer.BlockCopy(tag, 0, ask, 0, 4); var info = new byte[36];
                if (!DeviceIoControl(h, 0x294044, ask, 12, info, 36, out _, IntPtr.Zero)) continue;
                var pack = new Pack { Can = BitConverter.ToUInt32(info, 0), Design = BitConverter.ToUInt32(info, 12), Full = BitConverter.ToUInt32(info, 16), Cycles = BitConverter.ToInt32(info, 32) };
                var wait = new byte[20]; Buffer.BlockCopy(tag, 0, wait, 0, 4); var st = new byte[16];
                if (DeviceIoControl(h, 0x29404c, wait, 20, st, 16, out _, IntPtr.Zero))
                { pack.Status = true; pack.State = BitConverter.ToUInt32(st, 0); pack.Left = BitConverter.ToUInt32(st, 4); pack.Millivolts = BitConverter.ToUInt32(st, 8); pack.Rate = BitConverter.ToInt32(st, 12); }
                packs.Add(pack);
            }
            return Combine(s.Ac == 1, s.Percent, packs);
        }
        /// All packs as one battery. A total is only given when every pack counts into it; voltages are never added.
        internal static BatteryState Combine(bool pluggedIn, int percent, IEnumerable<Pack> packs)
        {
            var b = new BatteryState { PluggedIn = pluggedIn }; if (percent is >= 0 and <= 100) b.Percent = percent;
            double watts = 0; bool unitless = false, unrated = false;
            foreach (var p in packs)
            {
                if ((p.Can & 0x80000000) == 0 || (p.Can & 0x20000000) != 0) continue;             // a UPS or backup cell
                b.Count++; bool relative = (p.Can & 0x40000000) != 0; unitless |= relative;       // relative: capacity and rate have no unit
                b.Design += p.Design; b.Full += p.Full; b.Cycles = Math.Max(b.Cycles, p.Cycles);
                if (!p.Status) { unrated = true; continue; }
                b.Charging |= (p.State & 4) != 0; b.Discharging |= (p.State & 2) != 0;
                if (p.Left != 0xffffffff) b.Remaining += p.Left;
                if (p.Millivolts is > 0 and < 100000) b.Volts = p.Millivolts / 1000.0;
                if (relative || p.Rate == int.MinValue) unrated = true; else watts += p.Rate / 1000.0;
            }
            if (b.Count > 0 && !unrated) b.Watts = watts;
            if (unitless) b.Design = b.Full = b.Remaining = 0;                                     // so no health in mWh
            if (b.Design > 0 && b.Full > 0) b.Health = Math.Min(100, 100.0 * b.Full / b.Design);
            return b;
        }
        static List<string> Paths()
        {
            var list = new List<string>(); var c = new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a"); IntPtr set = SetupDiGetClassDevs(ref c, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) return list;
            try
            {
                for (uint i = 0; i < 8; i++)
                {
                    var d = new Interface { Size = Marshal.SizeOf(typeof(Interface)) };
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref c, i, ref d)) break;
                    SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out int size, IntPtr.Zero);
                    if (size is < 8 or > 8192) continue;
                    IntPtr p = Marshal.AllocHGlobal(size);
                    try { Marshal.WriteInt32(p, IntPtr.Size == 8 ? 8 : 6);      // the size of the fixed part, which 32-bit Windows packs without a gap
                        if (SetupDiGetDeviceInterfaceDetail(set, ref d, p, size, out _, IntPtr.Zero)) list.Add(Marshal.PtrToStringUni(IntPtr.Add(p, 4))); }
                    finally { Marshal.FreeHGlobal(p); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return list;
        }
    }
}
