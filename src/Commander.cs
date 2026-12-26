// Corsair Commander PRO: a USB controller with six fan plugs, four temperature probes and the voltages of its power cable.
// Reading happens only when the person asks for it. Faster fans are written here and tested against a simulated controller,
// but stay locked: no real one has been tested. Facts about the commands: Linux' corsair-cpro driver. No code of it is used.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace PerfLimiter
{
    /// One question to a USB controller: a command, and its 16 byte answer. Null: no answer in time.
    internal interface IHidPort : IDisposable { byte[] Ask(params byte[] command); }

    internal sealed class Commander : IDisposable
    {
        internal const string Usb = "1b1c:0c10"; internal const int MostMinutes = 15; const string Journal = "cooling.txt";
        /// A probe at this temperature is too hot for PerfLimiter to take a fan over, or to give a faster one back.
        internal const double Hot = 60;
        /// Firmware versions on which raising a fan, its effect and the way back were tested with a real controller. None so far.
        internal static readonly string[] Qualified = { };
        // Programs that talk to this controller. Two at once mix up each other's answers.
        internal static string Owner(IEnumerable<string> running) => running.FirstOrDefault(x => x.ToLowerInvariant() is "icue" or "corsair.service" or "icuedevicepluginhost" or "fancontrol" or "signalrgb" or "openrgb" or "liquidctl" or "argusmonitor" or "hwinfo64" or "hwinfo32" or "librehardwaremonitor" or "aida64");

        internal sealed class Fan { internal int Index, Rpm = -1, Duty = -1; internal string Plug; }      // Duty -1: a curve or a speed target runs in the controller, and it can't be read back
        internal sealed class State { internal string Firmware = ""; internal readonly List<Fan> Fans = new(); internal readonly double[] Probes = { double.NaN, double.NaN, double.NaN, double.NaN }, Volts = { double.NaN, double.NaN, double.NaN }; internal bool Blind; internal DateTime At = DateTime.Now; }      // Blind: a probe gave no sound reading
        internal sealed class Raised { internal int Fan, Before, Ours, RpmBefore; internal double Since, Until; internal bool Effect, Held; internal string Firmware; }      // Held: kept faster past its time because of heat

        IHidPort port; readonly Func<string, bool> qualified; internal Raised Now { get; private set; } internal State Last { get; private set; }
        internal Commander(IHidPort p, Func<string, bool> tested = null) { port = p; qualified = tested ?? Qualified.Contains; }

        // The first byte of an answer is 0 when the command worked.
        byte[] Get(params byte[] c) => port.Ask(c) is { Length: 16 } a && a[0] == 0 ? a : null;
        static int Big(byte[] a) => a[1] << 8 | a[2];
        int Duty(int fan) => Get(0x22, (byte)fan) is { } a && a[1] <= 100 ? a[1] : -1;
        int Rpm(int fan) => Get(0x21, (byte)fan) is { } a ? Big(a) : -1;

        static string Version(byte[] fw) => fw == null ? null : fw[1] + "." + fw[2] + "." + fw[3];
        // The probes that are there. Blind: one of them, or the question which are there, got no sound answer.
        (double[] Values, bool Blind) Probes()
        {
            var values = new[] { double.NaN, double.NaN, double.NaN, double.NaN }; if (Get(0x10) is not { } there) return (values, true); bool blind = false;
            for (int i = 0; i < 4; i++) if (there[1 + i] == 1) { double t = Get(0x11, (byte)i) is { } a ? (short)Big(a) / 100.0 : double.NaN; if (t is >= -20 and <= 120) values[i] = t; else blind = true; }
            return (values, blind);
        }
        static double Hottest(double[] probes) => probes.Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max();

        /// Null when the controller doesn't answer. It changes nothing.
        internal State Read()
        {
            var s = new State(); if (Get(0x02) is not { } fw) return null; s.Firmware = Version(fw);
            if (Get(0x20) is { } plugs) for (int i = 0; i < 6; i++) if (plugs[1 + i] is 1 or 2) s.Fans.Add(new Fan { Index = i, Plug = plugs[1 + i] == 1 ? "3 pins" : "4 pins", Rpm = Rpm(i), Duty = Duty(i) });
            var (heat, blind) = Probes(); heat.CopyTo(s.Probes, 0); s.Blind = blind;
            for (int i = 0; i < 3; i++) if (Get(0x12, (byte)i) is { } v) s.Volts[i] = Big(v) / 1000.0;
            return Last = s;
        }

        /// Makes one fan faster for some minutes. Null when done, otherwise the reason. Never slower, and only if the setting before can be read and put back.
        internal string Raise(int fan, int percent, int minutes, double now, string owner, int alike = 1)
        {
            if (Now != null) return "One fan is already set. Release it first.";
            if (owner != null) return owner + " manages this controller. Close it first, or use it instead.";
            if (alike != 1) return "Two controllers of this kind are connected and can’t be told apart.";
            if (minutes is < 1 or > MostMinutes) return $"Choose 1 to {MostMinutes} minutes.";
            if (Read() is not { } s) return "The controller doesn’t answer.";
            if (!qualified(s.Firmware)) return $"Not tested yet with a real controller of firmware {s.Firmware}. Nothing was changed.";
            if (s.Blind) return "A temperature probe of this controller gives no sound reading. Nothing was changed.";
            if (Hottest(s.Probes) is var hot && hot >= Hot) return $"A probe reads {hot:0} °C. See to the heat first. Nothing was changed.";
            if (s.Fans.Find(x => x.Index == fan) is not { } f) return "No fan was found on this plug.";
            // At 0% a fan stands still on purpose and may be started. Standing still at any other setting is a fault.
            if (f.Rpm < 0 || f.Rpm == 0 && f.Duty != 0) return f.Duty > 0 ? $"This fan reports no speed, although it is set to {f.Duty}%. It may be blocked or its speed wire missing, so an effect couldn’t be checked." : "This fan reports no speed, so an effect couldn’t be checked.";
            if (f.Duty < 0) return "A curve or speed target runs in the controller. It can’t be read, so it couldn’t be put back.";
            if (percent > 100 || percent <= f.Duty) return $"Choose more than {f.Duty}%. PerfLimiter only makes a fan faster.";
            Data.Write(Journal, new[] { string.Join(" ", new object[] { Usb, fan, f.Duty, percent, s.Firmware }) });      // on the disk first
            Now = new Raised { Fan = fan, Before = f.Duty, Ours = percent, RpmBefore = f.Rpm, Since = now, Until = now + minutes * 60, Firmware = s.Firmware };
            if (Get(0x23, (byte)fan, (byte)percent) != null && Duty(fan) == percent) return null;
            return Release() ?? "The controller didn’t take the value. The setting before is back.";
        }

        /// Every second or two while a fan is set. Returns what the person has to know, or null.
        internal string Tick(double now, string owner)
        {
            if (Now is not { } n) return null;
            if (owner != null) { Forget(); return owner + $" is running now and owns the controller. PerfLimiter stopped. The fan was at {n.Ours}%."; }
            if (Version(Get(0x02)) is { } fw && fw != n.Firmware) { Now = null; return "Another controller or firmware answers now. Nothing more is sent. Restore unconfirmed."; }
            int duty = Duty(n.Fan); if (duty < 0 && Get(0x02) == null) { Now = null; return "The controller doesn’t answer any more. Restore unconfirmed: PerfLimiter tries again when it is back."; }
            if (duty != n.Ours) { Forget(); return "Another program changed this fan. That choice stays."; }
            // A fan that was stopped on purpose gets the same few seconds to start as any change gets to show.
            int rpm = Rpm(n.Fan); if (rpm < 0 || rpm == 0 && (n.RpmBefore > 0 || now - n.Since > 12)) return Back("The fan reports no speed any more.");
            var (heat, blind) = Probes(); double hot = Hottest(heat);
            if (blind && !(hot >= Hot)) return Back("A temperature probe gives no sound reading any more.");
            if (rpm > n.RpmBefore * 1.05 + 20) n.Effect = true; else if (!n.Effect && now - n.Since > 12) return Back("No measurable effect on the speed.");
            if (now < n.Until) return null;
            // Never slower while something is hot.
            if (!(hot >= Hot)) return Back("The time is over.");
            if (n.Held) return null; n.Held = true; return $"The time is over, but a probe reads {hot:0} °C. The fan stays faster until it is cooler, or until you release it.";
        }
        /// The driver restarted or the controller was plugged in again, so there is a new connection. What was set is
        /// asked for again, never assumed. Null when there is nothing to tell.
        internal string Reconnect(IHidPort fresh, double now)
        {
            port.Dispose(); port = fresh; if (Now is not { } n) return Recover();
            if (Version(Get(0x02)) != n.Firmware) { Now = null; return "Restore unconfirmed: the controller doesn’t answer as before. Nothing was sent."; }
            if (Duty(n.Fan) != n.Ours) { Forget(); return "The controller no longer has the faster setting. Nothing was sent."; }
            n.Effect = false; n.Since = now; return null;
        }
        string Back(string why) => why + " " + (Release() ?? "The setting before is back.");
        void Forget() { Now = null; Data.Delete(Journal); }

        /// Puts the setting before back, if the one in the controller is still ours. Null when confirmed.
        internal string Release() { if (Now is not { } n) return null; Now = null; return Restore(n.Fan, n.Before, n.Ours, n.Firmware); }
        string Restore(int fan, int before, int ours, string firmware)
        {
            if (firmware != null && Version(Get(0x02)) is { } fw && fw != firmware) return "Restore unconfirmed: another controller or firmware answers now. Nothing was sent.";
            int duty = Duty(fan); if (duty < 0 && Get(0x02) == null) return "Restore unconfirmed: the controller doesn’t answer.";
            if (duty == ours) { Get(0x23, (byte)fan, (byte)before); if (Duty(fan) != before) return $"Restore unconfirmed: the fan may still be at {ours}%."; }
            Data.Delete(Journal); return null;
        }
        /// After a crash or a power cut. The fan was only ever faster in the meantime, never slower.
        internal string Recover()
        {
            var p = (Data.Read(Journal).FirstOrDefault() ?? "").Split(' '); if (p.Length is not (4 or 5) || p[0] != Usb) return null;
            int N(string x) => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : -1; int fan = N(p[1]), before = N(p[2]), ours = N(p[3]);
            if (fan is < 0 or > 5 || before is < 0 or > 100 || ours <= before || ours > 100) { Data.Delete(Journal); return null; }
            return Restore(fan, before, ours, p.Length == 5 ? p[4] : null);
        }
        public void Dispose() { Release(); port.Dispose(); }

        /// A note on the disk says that a fan was set faster and not yet put back.
        internal static bool Noted => Data.Exists(Journal);
        /// Puts such a fan back, after a run that ended early or once the controller is there again. Null when nothing is left to do.
        internal static string RecoverFromNote(Func<IHidPort> open, Func<string> owner)
        {
            if (!Noted) return null;
            if (owner() is { } o) return "Restore unconfirmed: " + o + " is running and manages this controller, so PerfLimiter sends nothing.";
            using var port = open(); return port == null ? "Restore unconfirmed: the controller doesn’t answer." : new Commander(port).Recover();
        }
        /// The controller of this PC, or null. Only asked for when there is something to put back.
        internal static IHidPort OpenHere() => HidPort.Open(0x1b1c, 0x0c10, 64, 17, out _);
        internal static string OwnerHere() => Owner(Processes.Read().Select(p => Path.GetFileNameWithoutExtension(p.Image)));

        /// Reads the controller of this PC once. The state, or the reason why not.
        internal static (State State, string Bad) Look(Inventory v)
        {
            if (Owner(Processes.Read().Select(p => Path.GetFileNameWithoutExtension(p.Image))) is { } o) return (null, o + " is running and may be talking to this controller. Close it first, or read the values there.");
            if (v.Usb.Count(x => x == Usb) > 1) return (null, "Two controllers of this kind are connected and can’t be told apart.");
            using var port = HidPort.Open(0x1b1c, 0x0c10, 64, 17, out string bad); if (port == null) return (null, bad);
            var s = new Commander(port).Read(); return (s, s == null ? "The controller doesn’t answer." : null);
        }
    }

    // A HID device of exactly this maker, product and report size. Anything else is not opened for commands.
    internal sealed class HidPort : IHidPort
    {
        [StructLayout(LayoutKind.Sequential)] struct Attributes { internal int Size; internal ushort Vendor, Product, Version; }
        [StructLayout(LayoutKind.Sequential)] struct Caps { internal ushort Usage, Page, In, Out, Feature; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] internal ushort[] Rest; }
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_Size(out int length, ref Guid kind, string device, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List(ref Guid kind, string device, [Out] char[] buffer, int length, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes a);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out Caps caps);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_FlushQueue(SafeFileHandle h);

        readonly FileStream stream; readonly int outSize, inSize; bool dead;
        HidPort(SafeFileHandle h, int o, int i) { stream = new FileStream(h, FileAccess.ReadWrite, 1, true); outSize = o; inSize = i; }

        /// Paths of all HID devices. Listing them opens none.
        internal static string[] Paths()
        {
            var hid = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
            for (int t = 0; t < 4; t++) { if (CM_Get_Device_Interface_List_Size(out int n, ref hid, null, 0) != 0 || n < 2) break; var b = new char[n + 256]; int r = CM_Get_Device_Interface_List(ref hid, null, b, b.Length, 0); if (r == 0x1A) continue; if (r != 0) break; return new string(b).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries); }
            return new string[0];
        }
        internal static HidPort Open(int vendor, int product, int outSize, int inSize, out string bad)
        {
            string id = $"vid_{vendor:x4}&pid_{product:x4}"; var found = Paths().Where(p => p.ToLowerInvariant().Contains(id)).ToArray();
            if (found.Length != 1) { bad = found.Length == 0 ? "The controller is not there any more." : "This controller has more than one connection. That is not the known model."; return null; }
            var h = CreateFile(found[0], 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero); if (h.IsInvalid) { bad = "Windows doesn’t open the controller. " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message; h.Dispose(); return null; }
            var a = new Attributes { Size = Marshal.SizeOf(typeof(Attributes)) }; bool ok = HidD_GetAttributes(h, ref a) && a.Vendor == vendor && a.Product == product;
            if (ok && (ok = HidD_GetPreparsedData(h, out IntPtr d))) try { ok = HidP_GetCaps(d, out var c) == 0x110000 && c.Out == outSize && c.In == inSize; } finally { HidD_FreePreparsedData(d); }
            if (!ok) { h.Dispose(); bad = "The controller describes itself differently from the known model. PerfLimiter sent it nothing."; return null; }
            bad = null; return new HidPort(h, outSize, inSize);
        }
        public byte[] Ask(params byte[] command)
        {
            if (dead) return null; var send = new byte[outSize]; Array.Copy(command, 0, send, 1, command.Length); var got = new byte[inSize];
            try
            {
                HidD_FlushQueue(stream.SafeFileHandle); if (!stream.WriteAsync(send, 0, outSize).Wait(600)) { dead = true; return null; }
                var r = stream.ReadAsync(got, 0, inSize); if (!r.Wait(600) || r.Result != inSize) { dead = true; return null; } return got.Skip(1).ToArray();
            }
            catch (Exception e) when (e is AggregateException or IOException or UnauthorizedAccessException or ObjectDisposedException) { dead = true; return null; }
        }
        public void Dispose() { try { stream.Dispose(); } catch (IOException) { } }
    }
}
