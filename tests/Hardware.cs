// The hardware scan against described PCs. None of them is real, and no result here says that a real device works.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PerfLimiter.Tests
{
    internal static class Hardware
    {
        internal static Inventory Desktop(params string[] usb) => new() { Maker = "", Board = "ASUSTeK COMPUTER INC.", BoardModel = "ROG STRIX B650-A GAMING WIFI", Bios = "3035", BiosDate = "11/07/2025", Usb = usb.ToList() };
        internal static Gpu Card(string name = "NVIDIA GeForce RTX 4080", uint vendor = 0x10DE, int bus = 1, int slot = 0) => new() { Name = name, Vendor = vendor, Bus = bus, Slot = slot, DedicatedTotal = 16L << 30, Luid = "luid_" + bus + "_" + slot };
        static readonly Reading None = new();
        static string All(Scan s) => string.Join("\n", s.Devices.Select(d => d.Name + ": " + d.Reason + " " + string.Join(" ", d.Channels.Select(c => c.Name + " " + c.Shown + " " + c.Reason)) + " " + string.Join(" ", d.Advice.Select(a => a.Tool?.Name + " " + a.Text))));
        static Device Of(Scan s, string key) => s.Devices.Find(d => d.Key == key);

        static byte[] Firmware(params (byte Type, byte[] Body, string[] Texts)[] parts)
        {
            var b = new List<byte>(); foreach (var p in parts) { b.Add(p.Type); b.Add((byte)(4 + p.Body.Length)); b.Add(0); b.Add(0); b.AddRange(p.Body); foreach (string t in p.Texts) { b.AddRange(Encoding.ASCII.GetBytes(t)); b.Add(0); } if (p.Texts.Length == 0) b.Add(0); b.Add(0); }
            return new byte[] { 0, 3, 3, 0 }.Concat(BitConverter.GetBytes(b.Count)).Concat(b).ToArray();
        }

        sealed class Green : INv { public List<NvState> Read() => new() { new NvState { Uuid = "GPU-1", Temperature = 44 } }; public string SetLimit(string u, int mw) => "not in this test"; public void Dispose() { } }

        sealed class Hub : IHidPort
        {
            internal readonly int[] Plug = { 2, 1, 0, 0, 0, 2 }, Duty = { 40, 55, -1, -1, -1, -1 }, Rpm = { 800, 1000, 0, 0, 0, 1200 }; internal bool Gone, Stuck, Deaf, Lame, Mute, Blind; internal int Stall = -1, Build = 212, Water = 2640; internal readonly List<string> Sets = new();
            public byte[] Ask(params byte[] c)
            {
                if (Gone) return null; var a = new byte[16]; int n = c.Length > 1 ? c[1] : 0; void Two(int v) { a[1] = (byte)(v >> 8); a[2] = (byte)v; }
                switch (c[0])
                {
                    case 0x02: a[2] = 9; a[3] = (byte)Build; break; case 0x20: for (int i = 0; i < 6; i++) a[1 + i] = (byte)Plug[i]; break; case 0x21: if (Mute) a[0] = 1; else Two(Stuck || n == Stall ? 0 : Lame ? 800 : Duty[n] < 0 ? Rpm[n] : Duty[n] * 20); break;
                    case 0x22: if (Duty[n] < 0) a[0] = 0x12; else a[1] = (byte)Duty[n]; break; case 0x23: Sets.Add(n + "=" + c[2]); if (!Deaf) Duty[n] = c[2]; break;
                    case 0x10: a[1] = a[2] = 1; break; case 0x11: if (n > 1 || Blind && n == 0) a[0] = 0x11; else Two(n == 0 ? Water : -150); break; case 0x12: Two(n == 0 ? 12050 : n == 1 ? 4960 : 3360); break; default: a[0] = 1; break;
                }
                return a;
            }
            public void Dispose() { }
        }
        static void Hubs()
        {
            var h = new Hub(); var c = new Commander(h); var s = c.Read(); Checks.Is(s.Firmware == "0.9.212" && s.Fans.Count == 3 && s.Fans[0].Rpm == 800 && s.Fans[0].Duty == 40 && s.Fans[2] is { Index: 5, Rpm: 1200, Duty: -1 } && s.Probes[0] == 26.4 && s.Probes[1] == -1.5 && double.IsNaN(s.Probes[2]) && s.Volts[0] == 12.05 && h.Sets.Count == 0, "simulated controller: speeds, probes and voltages are read, nothing is set");
            var scan = Scan.Make(Desktop(Commander.Usb), None, new Gpu[0], s); var d = Of(scan, "usb:1b1c:0c10#1"); Checks.Is(scan.FanSignals == 3 && scan.HeatSensors == 2 && scan.Controls == 0 && d.Route == Route.MonitorOnly && d.Channels.Any(x => x.Text == "Curve or target") && d.Channels.Any(x => x.Shown.Replace(',', '.') == "12.05 V"), "simulated controller: shown per plug, without a control", scan.Summary);
            Checks.Is(!Of(Scan.Make(Desktop(Commander.Usb, Commander.Usb), None, new Gpu[0], s), "usb:1b1c:0c10#1").Askable, "two equal controllers are not asked");
            Checks.Is(Commander.Qualified.Length == 0 && c.Raise(0, 80, 5, 0, null).StartsWith("Not tested yet") && h.Sets.Count == 0 && !Data.Exists("cooling.txt"), "faster fans stay locked in this version");

            Commander New(out Hub x) { Data.Delete("cooling.txt"); return new Commander(x = new Hub(), _ => true); }
            c = New(out h); Checks.Is(new[] { c.Raise(0, 80, 5, 0, "iCUE"), c.Raise(0, 80, 5, 0, null, 2), c.Raise(2, 80, 5, 0, null), c.Raise(5, 80, 5, 0, null), c.Raise(0, 40, 5, 0, null), c.Raise(0, 10, 5, 0, null), c.Raise(0, 101, 5, 0, null), c.Raise(0, 80, 0, 0, null), c.Raise(0, 80, 60, 0, null) }.All(x => x != null) && h.Sets.Count == 0 && !Data.Exists("cooling.txt"), "refused before anything is sent: owner, twins, empty plug, curve, slower, too much, too long");
            Checks.Is(c.Raise(0, 80, 5, 100, null) == null && h.Duty[0] == 80 && Data.Exists("cooling.txt") && c.Raise(1, 80, 5, 100, null) != null && c.Tick(110, null) == null && c.Now.Effect && c.Tick(399, null) == null && c.Tick(400, null).StartsWith("The time is over. The setting before is back") && h.Duty[0] == 40 && !Data.Exists("cooling.txt"), "faster for five minutes, with a measured effect, and back");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Duty[0] = 60; Checks.Is(c.Tick(5, null).Contains("That choice stays") && h.Duty[0] == 60 && c.Now == null && !Data.Exists("cooling.txt"), "a change by another program stays");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Duty[0] = -1; Checks.Is(c.Tick(5, null).Contains("That choice stays") && h.Sets.Count == 1, "so does a curve set by another program");
            c = New(out h); c.Raise(0, 80, 5, 0, null); Checks.Is(c.Tick(5, "iCUE").StartsWith("iCUE is running now") && h.Sets.Count == 1 && c.Now == null, "iCUE starts: no more commands");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Stuck = true; Checks.Is(c.Tick(5, null).StartsWith("The fan reports no speed any more. The setting before is back") && h.Duty[0] == 40, "lost speed signal: back at once");
            c = New(out h); h.Lame = true; c.Raise(0, 80, 5, 0, null); Checks.Is(c.Tick(5, null) == null && c.Tick(13, null).StartsWith("No measurable effect") && h.Duty[0] == 40, "no effect on the speed: it says so, and goes back");
            c = New(out h); h.Deaf = true; Checks.Is(c.Raise(0, 80, 5, 0, null).Contains("didn’t take the value") && c.Now == null && !Data.Exists("cooling.txt"), "a refused value is not shown as set");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Gone = true; Checks.Is(c.Tick(5, null).Contains("Restore unconfirmed") && c.Now == null && Data.Exists("cooling.txt"), "unplugged: restore unconfirmed, and remembered"); h.Gone = false; Checks.Is(new Commander(h).Recover() == null && h.Duty[0] == 40 && !Data.Exists("cooling.txt"), "back again: the setting before is restored");
            c = New(out h); c.Raise(0, 80, 5, 0, null); Checks.Is(new Commander(h).Recover() == null && h.Duty[0] == 40, "the program is gone: the next one restores. Until then the fan is faster, never slower"); c = New(out h); c.Raise(0, 80, 5, 0, null); h.Duty[0] = 65; new Commander(h).Recover(); Checks.Is(h.Duty[0] == 65 && !Data.Exists("cooling.txt"), "unless somebody chose another value since");
            c = New(out h); h.Stall = 0; Checks.Is(c.Raise(0, 80, 5, 0, null).Contains("reports no speed") && h.Sets.Count == 0 && !Data.Exists("cooling.txt"), "fan fault: a fan that stands still is not touched");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Stall = 0; Checks.Is(c.Tick(5, null).StartsWith("The fan reports no speed any more. The setting before is back") && h.Duty[0] == 40 && h.Duty[1] == 55, "fan fault: the raised fan stalls while the others turn: it is put back, the others stay");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Mute = true; Checks.Is(c.Tick(5, null).StartsWith("The fan reports no speed any more. The setting before is back") && h.Duty[0] == 40, "fan fault: the speed can't be asked any more: put back");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Deaf = true; Checks.Is(c.Tick(300, null).Contains("Restore unconfirmed: the fan may still be at 80%") && h.Duty[0] == 80 && Data.Exists("cooling.txt"), "fan fault: the controller ignores the way back: said so, and remembered"); h.Deaf = false; Checks.Is(new Commander(h).Recover() == null && h.Duty[0] == 40 && !Data.Exists("cooling.txt"), "and put back once it listens again");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Gone = true; Checks.Is(c.Release().StartsWith("Restore unconfirmed") && c.Now == null && new Commander(h).Recover().StartsWith("Restore unconfirmed") && Data.Exists("cooling.txt"), "device removed while releasing and recovering: unconfirmed both times, and the note stays"); Data.Delete("cooling.txt");
            foreach (string bad in new[] { "", "x", "1b1c:0c10 9 40 80", "1b1c:0c10 0 80 40", "1b1c:0c10 0 40 400", "1e71:3008 0 40 80" }) { h = new Hub(); h.Duty[0] = 80; Data.Write("cooling.txt", new[] { bad }); new Commander(h).Recover(); Checks.Is(h.Sets.Count == 0, "damaged note is ignored: \"" + bad + "\""); } Data.Delete("cooling.txt");
            // Heat and probes: nothing is taken over, and a faster fan is never slowed while it is hot
            c = New(out h); h.Water = 6500; bool hot = c.Raise(0, 80, 5, 0, null).Contains("65 °C"); h.Water = 2640; h.Blind = true; bool blind = c.Raise(0, 80, 5, 0, null).Contains("no sound reading"); h.Blind = false; h.Water = 20000;
            Checks.Is(hot && blind && c.Raise(0, 80, 5, 0, null).Contains("no sound reading") && h.Sets.Count == 0 && !Data.Exists("cooling.txt"), "heat, a silent probe or an impossible value: nothing is set");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Blind = true; Checks.Is(c.Tick(5, null).StartsWith("A temperature probe gives no sound reading any more. The setting before is back") && h.Duty[0] == 40, "a probe falls silent: back to the setting before");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Water = 6200; Checks.Is(c.Tick(5, null) == null && c.Tick(300, null).Contains("stays faster") && c.Tick(301, null) == null && h.Duty[0] == 80, "hot when the time is over: the fan stays faster, said once"); h.Water = 3000; Checks.Is(c.Tick(302, null).StartsWith("The time is over. The setting before is back") && h.Duty[0] == 40, "cool again: back");

            // Another firmware, a driver restart, a new connection
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Build = 213; Checks.Is(c.Tick(5, null).StartsWith("Another controller or firmware") && h.Sets.Count == 1 && c.Now == null && new Commander(h).Recover().StartsWith("Restore unconfirmed") && h.Sets.Count == 1 && Data.Exists("cooling.txt"), "another firmware answers: nothing more is sent, and the note stays"); Data.Delete("cooling.txt");
            c = New(out h); c.Raise(0, 80, 5, 0, null); var again = new Hub(); again.Duty[0] = 80; Checks.Is(c.Reconnect(again, 100) == null && c.Now is { Since: 100, Effect: false } && c.Release() == null && again.Duty[0] == 40, "new connection, setting still there: it is kept and can be released");
            c = New(out h); c.Raise(0, 80, 5, 0, null); again = new Hub(); Checks.Is(c.Reconnect(again, 100).StartsWith("The controller no longer has") && again.Sets.Count == 0 && c.Now == null && !Data.Exists("cooling.txt"), "new connection, setting gone: nothing is sent again");
            c = New(out h); c.Raise(0, 80, 5, 0, null); h.Gone = true; c.Tick(5, null); again = new Hub(); again.Duty[0] = 80; Checks.Is(c.Reconnect(again, 100) == null && again.Duty[0] == 40 && !Data.Exists("cooling.txt"), "plugged in again after it was gone: the setting before is restored");

            // A fan stopped on purpose is not a stalled one
            c = New(out h); h.Duty[0] = 0; Checks.Is(Of(Scan.Make(Desktop(Commander.Usb), None, new Gpu[0], c.Read()), "usb:1b1c:0c10#1").Channels.First(x => x.Key == "fan0").Reason.Contains("Stopped by its setting") && c.Raise(0, 50, 5, 0, null) == null && c.Tick(5, null) == null && c.Now.Effect, "a fan at 0% may be started");
            c = New(out h); h.Duty[0] = 0; h.Stall = 0; Checks.Is(c.Raise(0, 50, 5, 0, null) == null && c.Tick(5, null) == null && c.Tick(13, null).StartsWith("The fan reports no speed") && h.Duty[0] == 0, "one that doesn’t start in time goes back to 0%");

            Checks.Is(Commander.Owner(new[] { "explorer", "iCUE" }) == "iCUE" && Commander.Owner(new[] { "explorer" }) == null, "programs that use the controller are known"); Checks.Is(HidPort.Open(0x1b1c, 0x0c10, 64, 17, out string why) == null && why.Length > 0, "no such controller on this machine: a clean answer", HidPort.Paths().Length + " HID devices, none opened. " + why);
        }

        // PCs and controllers as they are described by their owners, and what the app may say about each. All simulated.
        static void Described()
        {
            Data.Delete("cooling.txt");
            // Four fans on one plug through a hub: one speed wire is passed on
            var h = new Hub(); Array.Clear(h.Plug, 0, 6); h.Plug[0] = 2; var scan = Scan.Make(Desktop(Commander.Usb), None, new Gpu[0], new Commander(h).Read()); var fans = Of(scan, "usb:1b1c:0c10#1").Channels.Where(c => c.Unit == "rpm").ToList();
            Checks.Is(scan.FanSignals == 1 && fans.Single().Reason.Contains(Connection.Group) && scan.Summary.StartsWith("1 fan speed signal") && scan.Summary.EndsWith("Signals are not a count of fans."), "a four-fan hub with one speed wire is one signal, said to be one of a group", scan.Summary);
            // A two-wire fan: powered through the plug, no speed wire
            h = new Hub(); h.Plug[0] = 1; h.Stall = 0; var two = Of(Scan.Make(Desktop(Commander.Usb), None, new Gpu[0], new Commander(h).Read()), "usb:1b1c:0c10#1").Channels.First(c => c.Key == "fan0");
            Checks.Is(two.Value == 0 && two.Reason.StartsWith("3 pins, set by voltage") && two.Reason.Contains("no speed (tach) wire"), "a two-wire fan shows 0 with every cause it can have", two.Reason);
            Checks.Is(new Commander(h, _ => true).Raise(0, 80, 5, 0, null).Contains("reports no speed") && h.Sets.Count == 0, "and it is not set, as no effect could be seen");
            // Fans on a power cable alone, as the person described them
            var wired = Of(Scan.Make(Desktop(), None, new Gpu[0], powered: new[] { "Front fan", "Rear fan" }), "board").Channels.Where(c => c.Key.StartsWith("powered:")).ToList();
            Checks.Is(wired.Count == 2 && wired.All(c => c.Route == Route.NoSignal && c.Text == "Power cable only" && c.At == default), "power-only fans: no signal, no control, no reading time");
            // No sensor driver at all. PerfLimiter loads none, so a missing, an unsigned and a blocked one look the same:
            // no number, and the way to a tool. A controller that Windows doesn't open is said to be so.
            var bare = Scan.Make(Desktop(), None, new Gpu[0]);
            Checks.Is(Of(bare, "board").Route == Route.NeedsDriver && Of(bare, "rails") is { Route: Route.NeedsDriver, Channels.Count: 0 } && bare.FanSignals == 0 && bare.Summary.Contains("Windows can’t see them"), "without a sensor driver: no number, no claim that there are no fans", bare.Summary);
            Data.Write("cooling.txt", new[] { "1b1c:0c10 0 40 80" });
            Checks.Is(Commander.RecoverFromNote(() => null, () => null).Contains("doesn’t answer") && Commander.Noted, "a controller that is offline or can’t be opened: unconfirmed, and remembered"); Data.Delete("cooling.txt");
            Checks.Is(new Commander(new Hub { Gone = true }).Read() == null, "an offline controller gives no values, not zeros");
            // A sensor that stopped being read
            var old = Of(Scan.Make(Desktop(), new Reading { Zones = new() { new("TZ00", 44) } }, new Gpu[0]), "zones"); var later = new Scan(); later.Devices.Add(old); new Statistics().Apply(later, DateTime.UtcNow.AddMinutes(5));
            Checks.Is(old.Channels[0].State == Validity.Stale && old.Channels[0].Trail.StartsWith("Old value"), "a stale sensor is called old", old.Channels[0].Trail);
            // Overheating: shown as measured, and nothing is taken over
            h = new Hub { Water = 7100 }; var read = new Commander(h).Read(); var probe = Of(Scan.Make(Desktop(Commander.Usb), None, new Gpu[0], read), "usb:1b1c:0c10#1").Channels.First(c => c.Key == "probe0");
            Checks.Is(probe.Value == 71 && probe.Heat && new Commander(h, _ => true).Raise(0, 80, 5, 0, null).Contains("71 °C") && h.Sets.Count == 0, "overheating: the value is shown and no fan is taken over");
        }
        // The app's own ways back for a faster fan, with a simulated controller. No real device is opened or asked.
        static void WaysBack()
        {
            Data.Delete("cooling.txt"); using var e = new Engine(); var h = new Hub(); string owner = null; e.OpenCooling = () => h.Gone ? null : h; e.CoolingOwner = () => owner; var told = new List<string>(); e.Told += (_, m, _) => told.Add(m);
            Commander Set() { h = new Hub(); var c = new Commander(h, _ => true); Checks.Is(c.Raise(0, 80, 5, 0, null) == null, "simulated fan is set"); e.Watch(c); return c; }
            Set(); Checks.Is(e.CoolingPending && e.Changed && !e.RestorePending && e.Guard.Alive, "a set fan counts as a change, and the recovery process runs");
            Checks.Is(e.RestoreCooling() == null && h.Duty[0] == 40 && !e.CoolingPending && !e.Changed && !e.Guard.Alive, "Restore automatic cooling: the setting before is back");
            Set(); Checks.Is(e.ReleaseAll() == null && h.Duty[0] == 40 && !e.CoolingPending, "Release everything puts the fan back too");
            Set(); e.CoolingTick(5); Checks.Is(h.Duty[0] == 80 && told.Count == 0, "watched, nothing to say"); e.CoolingTick(300); Checks.Is(h.Duty[0] == 40 && told.Last().StartsWith("The readings stopped for a while"), "old readings: the setting before is back");
            Set(); e.CoolingTick(5); owner = "iCUE"; e.CoolingTick(6); Checks.Is(h.Sets.Count == 1 && told.Last().StartsWith("iCUE is running now") && !e.CoolingPending, "another program takes the controller: nothing more is sent"); owner = null;
            Set(); h.Gone = true; e.CoolingTick(5); Checks.Is(e.RestorePending && e.RestoreCooling().StartsWith("Restore unconfirmed") && e.Woke().Any(x => x.Contains("may still be set faster")), "controller gone: unconfirmed, and said again after sleep");
            h.Gone = false; owner = "iCUE"; Checks.Is(e.CoolingDevices(10).Contains("sends nothing") && h.Sets.Count == 1, "back, but owned by another program"); owner = null;
            Checks.Is(e.CoolingDevices(11) == null && h.Duty[0] == 40 && !e.CoolingPending, "back again: the setting before is restored");
            Set(); h.Duty[0] = 40; Checks.Is(e.CoolingDevices(12).StartsWith("The controller no longer has") && h.Sets.Count == 1 && !e.CoolingPending, "reconnected without the setting: nothing is sent");
            Set(); e.Dispose(); Checks.Is(h.Duty[0] == 40 && !Data.Exists("cooling.txt"), "quitting or signing out puts the fan back");
        }
        // The NVIDIA driver's intended fan speed, from a simulated card. No real card and no real library.
        static void TargetSpeeds()
        {
            var info = Nvml.FanInfo.For(2); Checks.Is(info is { Version: 0x0100000C, Fan: 2, Speed: 0 } && System.Runtime.InteropServices.Marshal.SizeOf(typeof(Nvml.FanInfo)) == 12, "fan speed question: the shape and version NVIDIA's header names");
            Checks.Is(Nvml.Targets(2, i => i == 0 ? 1450 : double.NaN) is { Length: 2 } t && t[0] == 1450 && double.IsNaN(t[1]) && Nvml.Targets(2, _ => throw new EntryPointNotFoundException()) == null, "fan speed question: a fan without an answer has none, and a driver without the function gives nothing");
            var card = Card(); card.Nv = new NvState { Uuid = "GPU-1", Fans = new double[] { 42, 43 }, TargetRpm = new[] { 1450, double.NaN } };
            var scan = Scan.Make(Desktop(), None, new[] { card }); var all = Of(scan, "gpu1").Channels;
            Checks.Is(all.Single(c => c.Unit == "rpm") is { Name: "Fan 1 target speed", Value: 1450, Intended: true, Fan: false } one && one.Shown.EndsWith("rpm asked for") && all.Count(c => c.Unit == "%") == 2 && scan.FanSignals == 0, "an intended speed stands apart from the intended percent and is no speed signal", string.Join(" / ", all.Select(c => c.Name + " " + c.Shown)));
        }
        // The list to fill in in the BIOS, and the reader for a sensor log. The log below is written after the format's
        // description; no file that HWiNFO really wrote was tried.
        static void Paper()
        {
            var pc = Desktop(); var list = Checklist.Make(pc);
            Checks.Is(list.Contains("Mainboard: ASUSTeK COMPUTER INC. ROG STRIX B650-A GAMING WIFI") && list.Contains("BIOS: 3035, 11/07/2025") && list.Contains("CHA_FAN1            ________"), "checklist: board, BIOS version and blank lines for the headers", list);
            Checks.Is(Checklist.Support(pc) == "https://www.asus.com/support/" && Catalog.Allowed(Checklist.Support(pc)) && Checklist.Support(new Inventory { Board = "Some Maker" }) == null && Checklist.Support(new Inventory { Board = "ASUSTeK COMPUTER INC.", Laptop = true }) == null, "the board maker’s support page, only where it is on the reviewed list");
            string log = "Date,Time,\"CPU [°C]\",\"CPU Fan, rear [RPM]\",\"Core Clock [MHz]\",\"Pump [RPM]\",\n" + "22.12.2026,12:00:00.000,41,800,4200,2400,\n" + "22.12.2026,12:00:02.000,43.5,820,4300,Yes,\n"
                + "22.12.2026,12:00:04.000,44\n" + "Date,Time,\"CPU [°C]\",\"CPU Fan, rear [RPM]\",\"Core Clock [MHz]\",\"Pump [RPM]\",\n" + ",,\"CPU [#0]\",\"Board\",\"CPU [#0]\",\"Board\",\n";
            var read = SensorLog.Read(log);
            Checks.Is(read is { Count: 2 } && read[0] == ("CPU", 43.5, "°C") && read[1] == ("CPU Fan, rear", 820.0, "rpm"), "sensor log: the last complete line, speeds and temperatures only", read == null ? "null" : string.Join(" / ", read));
            Checks.Is(SensorLog.Read("name,value\na,1") == null && SensorLog.Read("Date,Time,\"CPU [°C]\"\n") == null && SensorLog.Read(null) == null, "another file is not taken for a sensor log");
        }
        // The video memory estimate, on described sizes
        static void Models()
        {
            var cards = new[] { Card(), Card("Intel UHD", 0x8086, 0, 2) }; cards[0].DedicatedTotal = 8L << 30; cards[1].DedicatedTotal = 128L << 20;
            string Say(string size, string layers, string context, string width, params Gpu[] on) => ModelMemory.Say(size, layers, context, width, on).Replace(',', '.');
            Checks.Is(ModelMemory.Context(32, 8192, 4096) == 4L << 30, "context: 32 layers, 8,192 tokens, width 4,096 are 4 GB at most");
            var fits = Say("4.4", "32", "4096", "4096", cards);
            Checks.Is(fits.StartsWith("Estimate: at most 6.4 GB (model 4.4 GB and context 2.0 GB).") && fits.Contains("NVIDIA GeForce RTX 4080 has 8.0 GB") && fits.Contains("1.6 GB are left"), "a model that fits, against the card with memory of its own", fits);
            Checks.Is(Say("4.4", "32", "8192", "4096", cards).Contains("that is not enough") && Say("4.4", "32", "4096", "4096", cards[1]).Contains("no graphics card with memory of its own"), "one that doesn’t fit, and a PC without such a card");
            Checks.Is(new[] { Say("", "32", "4096", "4096"), Say("4.4", "0", "4096", "4096"), Say("4.4", "32", "-1", "4096"), Say("4.4", "32", "4096", "wide") }.All(x => x.StartsWith("Fill in all four")), "missing or impossible numbers give no estimate");
        }
        // A laptop with two graphics chips, simulated. No real card is asked.
        static void Hybrid()
        {
            var big = Card("NVIDIA GeForce RTX 4060 Laptop GPU"); var small = Card("Intel UHD", 0x8086, 0, 2); small.DedicatedTotal = 128L << 20;
            var asked = new List<string>(); Gpus.Perf? Answer(Gpu g) { asked.Add(g.Name); return new Gpus.Perf { Temperature = 450, Fan = g.Integrated ? 0u : 1200u }; }
            var both = new Gpus(null, () => new List<Gpu> { big, small }, Answer);
            both.Update(null, null, null, false); Checks.Is(asked.SequenceEqual(new[] { "Intel UHD" }) && double.IsNaN(big.Temperature) && small.Temperature == 45 && both.Supports(big).Sensors == null, "two graphics chips and nothing on screen: the big one isn’t asked", string.Join(", ", asked));
            asked.Clear(); both.Update(null, null, null, true); Checks.Is(asked.Count == 2 && big.Temperature == 45 && big.FanRpm == 1200, "somebody looks: both are asked");
            asked.Clear(); both.Update(null, null, null, false); var can = both.Supports(big);
            Checks.Is(asked.Count == 1 && can is { Sensors: true, FanChannel: true, PowerTarget: null, FanPolicy: null, AutoReset: null } && can.Say().Contains("fan policy not asked"), "what a card has shown is kept while it sleeps; what was never asked stays unknown", can.Say());
            big.Luid = "luid_new"; bool kept = both.Supports(big).Sensors == true; big.Driver = "32.0.15.7283"; bool forgot = both.Supports(big).Sensors == null; big.Driver = ""; big.SubSys = 7;
            Checks.Is(kept && forgot && both.Supports(big).Sensors == null, "it is kept by model, place and driver, not by the number Windows gives at each start");
            Checks.Is(Gpus.DriverVersion(32L << 48 | 0L << 32 | 15L << 16 | 7283L) == "32.0.15.7283", "driver version");
            asked.Clear(); var desk = new Gpus(null, () => new List<Gpu> { Card() }, Answer); desk.Update(null, null, null, false); Checks.Is(asked.Count == 1, "a desktop card alone is asked in the tray too");
        }
        // USB revision and HID usage from hardware IDs, and a device that goes and comes back. Described devices.
        static void Revisions()
        {
            var hardware = new Dictionary<string, string[]>
            {
                [@"USB\VID_1B1C&PID_0C10\5B7F3A2C1111"] = new[] { @"USB\VID_1B1C&PID_0C10&REV_0100", @"USB\VID_1B1C&PID_0C10" },
                [@"HID\VID_1B1C&PID_0C10\7&1&0&0000"] = new[] { @"HID\VID_1B1C&PID_0C10&REV_0100", "HID_DEVICE_UP:FF00_U:0001", "HID_DEVICE" },
                [@"HID\VID_1E71&PID_3008&MI_01\7&1&0&0001"] = new[] { @"HID\VID_1E71&PID_3008&REV_0200&MI_01", "HID_DEVICE_UP:000C_U:0001" },
            };
            var (revisions, usages) = Inventory.Details(hardware.Keys.Concat(new[] { @"USB\ROOT_HUB30\4&1", "odd" }), id => hardware[id]);
            Checks.Is(revisions.Count == 2 && revisions["1b1c:0c10"].SequenceEqual(new[] { "0100" }) && revisions["1e71:3008"][0] == "0200" && usages["1b1c:0c10"].SequenceEqual(new[] { "ff00:0001" }) && usages["1e71:3008"][0] == "000c:0001", "revision and usage are read from hardware IDs, once per device");
            var pc = Desktop("1b1c:0c10"); pc.Revisions = revisions; pc.Usages = usages;
            bool Fits(string rev, string usage) => new Controller { Usb = "1b1c:0c10", Rev = rev, Usage = usage }.Fits(pc);
            Checks.Is(Fits("", "") && Fits("0100", "ff00:0001") && !Fits("0200", "") && !Fits("", "000c:0001") && !new Controller { Usb = "1b1c:0c10", Rev = "0100" }.Fits(Desktop("1b1c:0c10")), "an entry for one revision or usage holds for no other and for no unknown one");
            Checks.Is(Of(Scan.Make(pc, None, new Gpu[0]), "usb:1b1c:0c10#1").Link == "USB, revision 0100", "the revision is shown with the device");
            string Keys(params string[] usb) => string.Join(" ", Scan.Make(Desktop(usb), None, new Gpu[0]).Devices.Where(d => d.Key.StartsWith("usb")).Select(d => d.Key));
            string both = Keys("1b1c:0c10", "1e71:3008", "1b1c:0c10");
            Checks.Is(both == "usb:1b1c:0c10#1 usb:1e71:3008#1 usb:1b1c:0c10#2" && Keys("1e71:3008", "1b1c:0c10") == "usb:1e71:3008#1 usb:1b1c:0c10#1" && Keys("1b1c:0c10", "1e71:3008", "1b1c:0c10") == both && Keys() == "", "a device that goes and comes back is the same entry; two alike stay two", both);
        }
        // Power worked out from volts and amps of one line. Described values: no device here reports a current.
        static void DerivedPower()
        {
            var now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            Device Line(double volts, double amps, DateTime ampsAt, double measured = double.NaN)
            {
                var d = new Device { Key = "x" }; d.Channels.Add(new Channel { Key = "v", Unit = "V", Value = volts, Circuit = "12 V", At = now, Source = "Meter A" }); d.Channels.Add(new Channel { Key = "a", Unit = "A", Value = amps, Circuit = "12 V", At = ampsAt, Source = "Meter A" });
                if (!double.IsNaN(measured)) d.Channels.Add(new Channel { Key = "w", Unit = "W", Value = measured, Circuit = "12 V", At = now, Source = "Meter B" });
                Derived.Power(d, now); return d;
            }
            Channel Made(Device d) => d.Channels.Find(c => c.Calculated);
            var made = Made(Line(12050 / 1000.0, 750 / 1000.0, now));
            Checks.Is(made != null && Math.Abs(made.Value - 9.0375) < 1e-9 && made.Shown.Replace(',', '.') == "9.04 W" && made.Name.Contains("calculated") && made.Source == "Calculated from Meter A", "12.05 V and 0.75 A of one line are 9.04 W, marked as calculated", made?.Shown);
            Checks.Is(Made(Line(12.05, double.NaN, now)) == null && Made(Line(12.05, .75, now.AddSeconds(-30))) == null && Made(Line(12.05, .75, now.AddSeconds(-1))) == null && Line(12.05, .75, now).Channels.Count == 3, "a current that is missing, old or from another moment gives no power");
            var apart = Line(12, 1, now, 20); var close = Line(12, 1, now, 12.4);
            Checks.Is(apart.Channels.Count(c => c.Reason.Contains("Two sources disagree")) == 2 && close.Channels.All(c => !c.Reason.Contains("disagree")), "two sources for one line that differ say so; rounding doesn’t");
            var other = new Device { Key = "y" }; other.Channels.Add(new Channel { Unit = "V", Value = 12, Circuit = "12 V", At = now }); other.Channels.Add(new Channel { Unit = "A", Value = 1, Circuit = "5 V", At = now }); Derived.Power(other, now);
            Checks.Is(other.Channels.Count == 2, "volts and amps of different lines are never multiplied");
        }
        // When each value was read, and how it has moved
        static void Trails()
        {
            var seen = new Statistics(); var start = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
            Channel Read(double value, double second, double later = 0)
            {
                var s = new Scan(); var d = new Device { Key = "d", Name = "D" }; var c = new Channel { Key = "t", Unit = "°C", Value = value, At = start.AddSeconds(second) }; d.Channels.Add(c); s.Devices.Add(d);
                seen.Apply(s, start.AddSeconds(second + later)); return c;
            }
            Read(30, 0); Read(40, 1); Read(40, 1); var third = Read(35, 2);
            Checks.Is(third is { Count: 3, Low: 30, High: 40, Mean: 35, State: Validity.Valid } && third.Trail.Contains("Low 30, average 35, high 40 °C in 3 readings"), "each reading counts once: low, average and high", third.Trail);
            var old = Read(35, 2, 60); Checks.Is(old.State == Validity.Stale && old.Count == 3 && old.Trail.StartsWith("Old value, read "), "a value from a while ago is called old", old.Trail);
            var gone = Read(double.NaN, 3); Checks.Is(gone.State == Validity.Missing && gone.Count == 3 && gone.Trail.StartsWith("No reading at "), "a reading that is missing counts for nothing", gone.Trail);
            var scan = Scan.Make(Desktop(), new Reading { Zones = new() { new("TZ00", 30) } }, new Gpu[0]); Checks.Is(Of(scan, "zones").Channels[0].At != default && Of(scan, "zones").Channels[0].Trail.StartsWith("Read ") && new Channel { Text = "a note" }.Trail == "", "a scan says when a value was read; a note has no time");
        }
        // Fans the person described as fed by the power supply alone
        static void PowerCables()
        {
            var saved = Powered.Read(Powered.Write(new[] { "Front fan", " Rear  fan ", "front FAN" }));
            Checks.Is(saved.SequenceEqual(new[] { "Front fan", "Rear fan" }) && Powered.Read("|;x|a;b|" + new string('x', 25) + "|-").Count == 0 && Powered.Read(null).Count == 0 && Powered.Read(string.Join("|", Enumerable.Range(1, 40))).Count == 16, "power cable only: names are cleaned, doubles and junk are dropped");
            var scan = Scan.Make(Desktop(), None, new Gpu[0], null, null, saved); var fans = Of(scan, "board").Channels.Where(c => c.Key.StartsWith("powered:", StringComparison.Ordinal)).ToList();
            Checks.Is(fans.Count == 2 && fans.All(c => c.Route == Route.NoSignal && c.Shown == "Power cable only" && c.Reason.Contains("fan header") && c.Reason.Contains("controller") && c.Reason.Contains("Switch the PC off") && !c.Fan) && scan.FanSignals == 0, "power cable only: says what control needs and to switch off first, and is no signal");
            Checks.Is(fans.All(Report.Typed), "power cable only: the typed names stay out of the report");
        }

        // What the way a fan is connected means, in words, and on the plugs of a simulated controller
        static void Connections()
        {
            string all = string.Join("\n", Connection.All.Select(p => p.Name + ": " + p.Text));
            Checks.Is(new[] { "Two wires", "PWM or DC", "Power cable only", "No speed wire", "Splitter or hub" }.SequenceEqual(Connection.All.Select(p => p.Name)) && Connection.All.Last().Text.StartsWith("One reported RPM for this group") && all.Contains("tach"), "connections: two wires, PWM or DC, power only, a missing speed wire and a splitter are each explained");
            var hub = new Hub(); var fans = Of(Scan.Make(Desktop(Commander.Usb), None, new Gpu[0], new Commander(hub).Read()), "usb:1b1c:0c10#1").Channels;
            Checks.Is(fans.Single(c => c.Key == "fan0").Reason.StartsWith("4 pins, set by PWM. One reported RPM for this group") && fans.Single(c => c.Key == "fan1").Reason.StartsWith("3 pins, set by voltage (DC). One reported RPM for this group"), "connections: each plug says how it is driven, and that its speed is one for the group", fans.Single(c => c.Key == "fan0").Reason);
            hub.Stall = 1; fans = Of(Scan.Make(Desktop(Commander.Usb), None, new Gpu[0], new Commander(hub).Read()), "usb:1b1c:0c10#1").Channels;
            Checks.Is(fans.Single(c => c.Key == "fan1") is { Value: 0 } still && still.Reason.Contains(Connection.Zero), "connections: a zero keeps its open cause");
        }

        // Finding and pinning devices on the Cooling page, and typing a number beside a slider.
        static void Finding()
        {
            Device D(string key, string name, params string[] values) { var d = new Device { Key = key, Kind = "fans", Name = name, Link = "USB", Route = Route.MonitorOnly }; foreach (var v in values) d.Channels.Add(new Channel { Key = v, Name = v }); return d; }
            var hub = D("usb:1b1c:0c10#1", "Commander PRO", "Front fan", "Probe 1"); var card = D("gpu0", "Described graphics card", "Temperature");
            Checks.Is(Shelf.Matches(hub, "") && Shelf.Matches(hub, "  commander ") && Shelf.Matches(hub, "front usb") && Shelf.Matches(hub, "monitor only") && !Shelf.Matches(hub, "front radiator") && !Shelf.Matches(card, "commander"), "find a device: every word, in its name, connection, state or values");
            var pins = Shelf.Flip(Shelf.Flip(new List<string>(), hub.Key), card.Key);
            Checks.Is(Shelf.Read(Shelf.Write(pins)).SequenceEqual(new[] { hub.Key, card.Key }) && Shelf.Flip(pins, hub.Key).SequenceEqual(new[] { card.Key }) && pins.Count == 2 && Shelf.Read(null).Count == 0 && Shelf.Read("\t\ta\ta\t").SequenceEqual(new[] { "a" }), "pins: kept as written, unpinned again, each once");
            var many = new List<string>(); for (int i = 0; i < 40; i++) many = Shelf.Flip(many, "d" + i); Checks.Is(many.Count == Shelf.Most && many[0] == "d8", "pins: the list stays short");
            using (var e = new Engine()) { e.Pinned = pins; using var again = new Engine(); Checks.Is(again.Pinned.SequenceEqual(pins), "pins are in the settings"); e.Pinned = new List<string>(); }
            Checks.Is(Ui.U.Typed("55", 20, 100) == 55 && Ui.U.Typed(" 55 % ", 20, 100) == 55 && Ui.U.Typed("250 W", 100, 360) == 250 && Ui.U.Typed("5", 20, 100) == 20 && Ui.U.Typed("999", 20, 100) == 100 && double.IsNaN(Ui.U.Typed("", 20, 100)) && double.IsNaN(Ui.U.Typed("-5", 20, 100)) && double.IsNaN(Ui.U.Typed("5.5", 20, 100)) && double.IsNaN(Ui.U.Typed("fast", 20, 100)), "a typed number is held inside the range");
            Checks.Is(double.IsNaN(Ui.U.Typed("70%", 100, 360, watts: true)) && double.IsNaN(Ui.U.Typed("70 %", 100, 360, watts: true)) && Ui.U.Typed("245 W", 100, 360, watts: true) == 245, "percent typed where watts are asked for is not taken as watts");
        }
        // What a value is, what can be done with it and what PerfLimiter has set, for a described PC.
        static void Records()
        {
            var gpu = Card(); gpu.FanRpm = 1180; gpu.Watts = 212.4; gpu.Nv = new NvState { Uuid = "GPU-1", Limit = 320000, Usual = 320000, Min = 150000, Max = 320000 };
            var read = new Commander(new Hub()).Read(); var s = Scan.Make(Desktop(Commander.Usb), None, new[] { gpu }, read); const string key = "usb:" + Commander.Usb + "#1";
            Channel V(Scan scan, string device, string value) => Of(scan, device).Channels.Single(c => c.Key == value);
            var rpm = V(s, key, "fan0"); var duty = V(s, key, "duty0"); var limit = V(s, "gpu1", "limit"); var curve = V(s, key, "duty5");
            Checks.Is(rpm.Sample is { Value: 800, Unit: "rpm", Confidence: Confidence.Measured } && duty.Sample.Confidence == Confidence.Target && limit.Sample.Confidence == Confidence.Reported && curve.Sample is { Shown: "Curve or target", Confidence: Confidence.None } && rpm.Sample.Shown == rpm.Shown, "a sample says what kind of value it is");
            Checks.Is(rpm.Capability is { Reads: true, Sets: false } && limit.Capability.Sets && rpm.Change.Back == WayBack.Locked && duty.Change.Text == "Control: locked" && limit.Change.Back == WayBack.NothingSet, "without a control a value is locked");
            Checks.Is(Of(s, "gpu1") is { Owner: "the graphics driver and card", Primary: Act.Open, Next: "open the control", Confidence: Confidence.Measured } && Of(s, "gpu1").Can == "read values, change a value" && Of(s, key).Primary == Act.Read && Of(s, "board").Owner == "the mainboard’s firmware" && Of(s, key).At != default, "each device says who runs it, what can be done and what to do next", Of(s, "gpu1").Can);
            Scan.Mark(s, new[] { gpu }, "GPU-1", 250000, new Commander.Raised { Fan = 0, Before = 40, Ours = 80 }, false);
            Checks.Is(limit.Change is { Back: WayBack.OnRelease, Asked: "250 W" } && duty.Change is { Back: WayBack.OnRelease, Asked: "80%" } && Of(s, "gpu1").Owner == "PerfLimiter" && Of(s, key).Owner == "PerfLimiter" && Of(s, key).Route != Route.RestorePending && rpm.Change.Back == WayBack.Locked, "what PerfLimiter has set is shown on its row, with the way back");
            var gone = Scan.Make(Desktop(), None, new Gpu[0]); Scan.Mark(gone, new Gpu[0], null, 0, null, true);
            Checks.Is(Of(gone, key) is { Route: Route.RestorePending, Primary: Act.Restore } && Device.Say(Route.RestorePending) == "Restore pending" && Of(gone, key).Channels.Single().Change.Back == WayBack.Unconfirmed, "an unconfirmed way back shows, also when the controller is gone");
            Checks.Is(Scan.Make(Desktop(), None, new Gpu[0]).Summary.StartsWith("No compatible readings found. ") && !s.Summary.StartsWith("No compatible"), "no reading at all is said first", gone.Summary);
            var silent = Of(s, key).Channels.First(c => c.Key == "fan0"); silent.Value = double.NaN; silent.Reason = "";
            Checks.Is(silent.Failure == "The source gave no value this time." && duty.Failure == null && curve.Failure == null, "a missing value says why");
            Checks.Is(!Scan.Make(Desktop(), None, new Gpu[0]).Shared && s.Shared == Of(s, key).Channels.Any(c => c.Reason.Contains(Connection.Group)), "a shared signal is said once at the top");
            Checks.Is(Engine.Cooled(null, false, double.NaN, double.NaN) == "Cooling: not changed by PerfLimiter. No compatible readings found." && Engine.Cooled(null, false, 54, 1200) == "Cooling: not changed by PerfLimiter. Graphics 54 °C, graphics fan 1200 rpm."
                && Engine.Cooled(null, true, 54, 1200) == "Cooling: restore pending." && Engine.Cooled(new Commander.Raised { Ours = 80 }, false, 54, 1200) == "Cooling: a fan is faster for now, at 80%.", "the cooling line of the small panel");
        }
        internal static void Run()
        {
            // The list of tools: every link is on the short list of publishers, and nothing else can be opened.
            Checks.Is(Catalog.Tools.Count >= 20 && Catalog.Controllers.Count > 70 && Catalog.Tools.Values.All(t => Catalog.Allowed(t.Url) && (t.Guide.Length == 0 || Catalog.Allowed(t.Guide)) && t.Does.Length > 10 && t.Check.Length > 10) && Catalog.Controllers.Values.All(c => Catalog.Tools.ContainsKey(c.Tool)), "tool list: complete, every link on the list of publishers", Catalog.Tools.Count + " tools, " + Catalog.Controllers.Count + " controllers");
            Checks.Is(new[] { "http://www.asus.com/", "https://www.asus.com.example.org/", "https://asus.example/", "https://user@www.asus.com/", "https://www.asus.com:8443/", "file:///C:/x.exe", "javascript:alert(1)", "", "cmd.exe" }.All(u => !Catalog.Allowed(u)), "tool list: any other address is refused");

            // An ordinary desktop: board, NZXT cooler, a card whose power can be lowered and whose fans can't
            var gpu = Card(); gpu.FanRpm = 1180; gpu.Temperature = 61; gpu.Watts = 212.4; gpu.Nv = new NvState { Uuid = "GPU-1", Temperature = 61, Limit = 320000, Usual = 320000, Min = 150000, Max = 320000, Fans = new double[] { 42, 42, 42 } };
            var v = Desktop("1e71:3008", "046d:c52b"); var s = Scan.Make(v, None, new[] { gpu });
            Checks.Is(s.FanSignals == 1 && Of(s, "gpu1").Channels.Count(c => c.Intended) == 3 && Of(s, "gpu1").Channels[0].Reason.Contains("One speed signal"), "card with three fans and one speed signal: one signal, three targets, no invented count", s.Summary);
            Checks.Is(Of(s, "gpu1").Route == Route.Available && s.Controls == 1 && Of(s, "gpu1").Channels.All(c => !c.Fan || c.Route == Route.MonitorOnly), "power can be lowered while the fans stay read-only");
            Checks.Is(Of(s, "usb:1e71:3008#1") is { Route: Route.OwnTool } k && k.Advice.Single().Tool.Id == "cam" && k.Channels.Count == 0, "USB cooler: found by its number, no reading invented, NZXT CAM suggested");
            Checks.Is(Of(s, "board") is { Route: Route.NeedsDriver } b && b.Advice[0] is { Tool: null, Text: Scan.WiringFirst } && b.Advice[1].Tool.Id == "asus-board" && b.Advice.Any(a => a.Tool == null && a.Text.Contains("UEFI") && a.Text.Contains("3035")), "ASUS board: Fan Xpert and the UEFI setup are named", Of(s, "board").Reason);
            v.Running.Add("NZXT CAM"); s = Scan.Make(v, None, new[] { gpu }); Checks.Is(Of(s, "usb:1e71:3008#1").Route == Route.OtherApp && Of(s, "gpu1").Route == Route.Available, "CAM is running: only its own device is marked as managed by another app");

            // Matching the wrong thing is worse than no match
            s = Scan.Make(Desktop("1b1c:0c0b"), None, new Gpu[0]); Checks.Is(Of(s, "usb:1b1c:0c0b#1") is { Route: Route.NoSignal, Kind: "other" }, "lighting hub: no fan control is claimed", Of(s, "usb:1b1c:0c0b#1").Reason);
            s = Scan.Make(Desktop("1b1c:1b2d", "1b1c:1b2d", "1b1c:0c10", "1b1c:0c10"), None, new Gpu[0]); Checks.Is(Of(s, "usb?1b1c").Route == Route.Unknown && Of(s, "usb:1b1c:0c10#2")?.Name.EndsWith("(2)") == true && Of(s, "usb?1b1c").Advice.Count == 0, "an unknown Corsair device may be a keyboard; two equal controllers stay two"); Checks.Is(Of(s, "usb?1b1c").Reason.Contains("label") && Of(s, "usb?1b1c").Reason.Contains("box") && Of(s, "usb?1b1c").Reason.Contains("cables") && Of(s, "board").Advice[0].Text == Scan.WiringFirst, "an unknown device comes with ways to identify it, and the wiring is the first thing to check");
            v = new Inventory { Board = "Example Boards", BoardModel = "X1" }; s = Scan.Make(v, None, new Gpu[0]); Checks.Is(Of(s, "board").Advice[1] is { Match: "Check compatibility", Tool.Id: "fan-control" } && s.FanSignals == 0 && s.Summary.Contains("doesn’t mean your PC has no fans"), "unknown board: a tool to check, and an empty scan is not “no fans”", s.Summary);
            s = Scan.Make(new Inventory(), None, new Gpu[0]); Checks.Is(s.Devices.Count > 1 && s.Devices.SelectMany(d => new[] { d.Name, d.Reason }.Concat(d.Channels.Select(c => c.Reason)).Concat(d.Advice.Select(x => x.Text))).All(x => !x.Contains("  ") && !x.Contains(" .") && !x.Contains("()")), "a PC that names nothing: still a clean answer", s.Pc);

            // Laptops: the maker comes first
            v = new Inventory { Laptop = true, Maker = "LENOVO", Model = "Legion 5 16IRX8" }; var small = Card("NVIDIA GeForce RTX 4060 Laptop GPU"); small.Nv = new NvState { Uuid = "GPU-l" }; s = Scan.Make(v, None, new[] { small });
            Checks.Is(Of(s, "board") is { Route: Route.Firmware } l && l.Advice.Single().Tool.Id == "legion" && Of(s, "gpu1").Route == Route.MonitorOnly && Of(s, "gpu1").Advice[0].Tool == null && Of(s, "gpu1").Advice.All(a => a.Tool?.Id != "afterburner"), "gaming laptop: maker’s tool first, no desktop tuning tool, locked power");
            v = new Inventory { Laptop = true, Maker = "LENOVO", Model = "ThinkPad T14" }; s = Scan.Make(v, None, new Gpu[0]); Checks.Is(Of(s, "board").Advice.Single() is { Tool: null } t14 && t14.Text.Contains("LENOVO"), "other laptop: no tool that doesn’t fit, but a way forward");

            // Zero, missing and stale are different things
            var quiet = Card(); quiet.FanZero = true; quiet.Temperature = 38; s = Scan.Make(Desktop(), None, new[] { quiet }); Checks.Is(s.FanSignals == 0 && Of(s, "gpu1").Channels[0].Shown == "0 reported" && Of(s, "gpu1").Channels[0].Reason.StartsWith("Cause unknown"), "a reported zero is shown as it is, with an open cause");
            Checks.Is(Of(Scan.Make(Desktop(), None, new[] { Card() }), "gpu1").Channels.Single().Shown == "No reading", "no reading is no zero");
            Checks.Is(new Channel { Value = 12050 / 1000.0, Unit = "V" }.Shown.Replace(',', '.') == "12.05 V" && new Channel { Value = 750 / 1000.0, Unit = "A" }.Shown.Replace(',', '.') == "0.75 A", "12,050 mV is 12.05 V, 750 mA is 0.75 A"); Checks.Is(Of(Scan.Make(Desktop(), None, new Gpu[0]), "rails").Channels.Count == 0, "voltage rails without a sensor show no number");
            var r = new Reading(); r.Meters.Add(new("RAPL_Package0_PKG", 45200)); r.Meters.Add(new("RAPL_Package0_PP0", 30100)); r.Meters.Add(new("RAPL_Package0_DRAM", 3000)); r.Zones.Add(new("_TZ.TZ00", 27.8)); r.Zones.Add(new("_TZ.TZ01", 61)); r.Battery = new BatteryState { Volts = 15.42, Watts = -9.5, Count = 1 };
            s = Scan.Make(Desktop(), r, new Gpu[0]); Checks.Is(Of(s, "cpu").Channels.Select(c => c.Name).SequenceEqual(new[] { "Processor package", "Processor cores", "Memory" }) && Of(s, "cpu").Channels.Skip(1).All(c => c.Reason.Contains("Don’t add")) && Of(s, "zones").Channels.Count == 2 && s.HeatSensors == 2, "power domains and thermal zones keep their own names and are never added up"); Checks.Is(Of(s, "battery").Channels[1] is { Name: "Drawn from the battery", Value: 9.5 }, "battery power has a direction");
            var seen = new Statistics(); seen.Apply(s, DateTime.UtcNow); var later = Scan.Make(Desktop(), new Reading { Battery = r.Battery }, new Gpu[0]); seen.Apply(later, DateTime.UtcNow); Checks.Is(Of(later, "battery").Channels[1].Count == 1, "one battery answer counts once, however many readings show it");
            var charging = Scan.Make(Desktop(), new Reading { Battery = new BatteryState { Volts = 15.42, Watts = 30, Count = 1 } }, new Gpu[0]); seen.Apply(charging, DateTime.UtcNow); Checks.Is(Of(charging, "battery").Channels[1] is { Name: "Charging", Value: 30, Count: 1, Low: 30 } && Of(charging, "battery").Channels[1].Key != Of(later, "battery").Channels[1].Key, "charging and drawing are never averaged together");
            var low = Card(); low.Nv = new NvState { Uuid = "GPU-1", Limit = 150000, Usual = 320000, Min = 150000, Max = 320000 }; Checks.Is(Of(Scan.Make(Desktop(), None, new[] { low }), "gpu1").Route == Route.Available, "a card lowered to its minimum keeps its control");
            s = Scan.Make(new Inventory { Virtual = true, Maker = "Microsoft Corporation", Model = "Virtual Machine" }, None, new Gpu[0]); Checks.Is(Of(s, "board").Route == Route.NoSignal && s.Devices.All(d => d.Advice.Count == 0), "virtual machine: no advice to install fan tools");

            // Two equal cards: which is which must be certain
            var one = Card(bus: 1); var two = Card(bus: 2); NvState N(string id, int bus, int slot = 0) => new() { Uuid = id, Bus = bus, Slot = slot }; var pair = new List<Gpu> { one, two }; var nv = new List<NvState> { N("B", 2), N("A", 1) };
            Checks.Is(Gpus.Match(one, nv, pair)?.Uuid == "A" && Gpus.Match(two, nv, pair)?.Uuid == "B", "two equal cards are told apart by their place"); two.Bus = 1; Checks.Is(Gpus.Match(one, nv, pair) == null && Gpus.Match(two, nv, pair) == null, "the same place twice: no pairing, so no control"); two.Slot = 3; nv[0] = N("B", 1, 3); Checks.Is(Gpus.Match(two, nv, pair)?.Uuid == "B", "same bus, another slot: still certain"); one.Bus = -1; Checks.Is(Gpus.Match(one, nv, pair) == null, "an unknown place: no pairing"); Checks.Is(Gpus.Match(one, new List<NvState> { N("A", 9) }, new List<Gpu> { one, Card("Intel UHD", 0x8086, 0, 2) })?.Uuid == "A", "a single NVIDIA card needs no place");

            // One rule for the one temperature on the overview
            KeyValuePair<string, double> Z(string n, double c) => new(n, c); (string, string, double) G(string k, double c) => (k, "Card " + k, c); var zones = new[] { Z("TZ00", 74), Z("TZ01", 40) }; var h = Heat.Pick(null, new[] { G("a", 61) }, zones); Checks.Is(h.Value == 61 && !h.Zone && h.Name == "Card a", "61° graphics and a 74° firmware zone: graphics, by name");
            h = Heat.Pick(null, new[] { G("a", double.NaN) }, zones); Checks.Is(h.Value == 74 && h.Zone && h.Name == "TZ00", "no graphics reading: the hottest zone, and called one"); Checks.Is(!Heat.Pick("a", new[] { G("a", double.NaN) }, new KeyValuePair<string, double>[0]).Any && double.IsNaN(Heat.Pick(null, new (string, string, double)[0], new KeyValuePair<string, double>[0]).Value), "no sensor: no number"); Checks.Is(Heat.Pick("a", new[] { G("a", 60), G("b", 62) }, zones).Key == "a" && Heat.Pick("a", new[] { G("a", 60), G("b", 63) }, zones).Key == "b", "two cards: the shown one changes only at a clear difference");
            var hist = new History(); hist.Add(1, 50, "a"); hist.Add(2, 51, "a"); hist.Add(3, 70, "b"); var pts = hist.Get(false); Checks.Is(pts.Length == 4 && double.IsNaN(pts[2].Value) && pts[3].Value == 70, "another sensor starts a new line in the graph");
            var (chip, zone) = Heat.Series(default, default, new[] { G("a", 61) }, zones); Checks.Is(chip is { Value: 61, Zone: false, Name: "Card a" } && zone is { Value: 74, Zone: true, Name: "TZ00" }, "graphics chip and firmware zone are two series, each with its sensor's name");
            var (none, only) = Heat.Series(chip, zone, new[] { G("a", double.NaN) }, zones); Checks.Is(!none.Any && double.IsNaN(none.Value) && only is { Zone: true, Value: 74 }, "a zone never stands in for a missing graphics reading");
            var (still, gone) = Heat.Series(chip, zone, new[] { G("a", 61) }, new KeyValuePair<string, double>[0]); Checks.Is(still.Any && !gone.Any && double.IsNaN(gone.Value), "and the graphics chip never stands in for a missing zone");
            var named = new History(); named.Add(1, 50, "a", "Card a"); named.Add(2, 70, "b", "Card b"); Checks.Is(named.Get(false).Select(p => p.Label ?? "-").SequenceEqual(new[] { "Card a", "-", "Card b" }), "every point of a graph knows its sensor, and the gap between two sensors has none");

            // The board's version, as the firmware gives it
            var versioned = Desktop(); versioned.BoardVersion = "Rev 1.02"; s = Scan.Make(versioned, None, new Gpu[0]);
            Checks.Is(s.Pc.EndsWith("ROG STRIX B650-A GAMING WIFI (board version Rev 1.02)") && Of(s, "board").Link.Contains("Rev 1.02") && Of(s, "board").Advice[1].Tool.Id == "asus-board" && !Scan.Make(Desktop(), None, new Gpu[0]).Pc.Contains("board version"), "the board version is shown when the maker filled it in", s.Pc);

            // Devices that go away, simulated by lists without them
            var was = new Commander(new Hub()).Read(); var there = Scan.Make(Desktop(Commander.Usb), None, new Gpu[0], was); s = Scan.Make(Desktop(), None, new Gpu[0], was); Checks.Is(there.FanSignals == 3 && Of(there, "usb:1b1c:0c10#1") != null && Of(s, "usb:1b1c:0c10#1") == null && s.FanSignals == 0 && s.HeatSensors == 0, "an unplugged controller leaves the scan, with everything it had answered", s.Summary);
            var cards = new List<Gpu> { Card(bus: 1), Card("AMD Radeon RX 7800 XT", 0x1002, 2) }; var found = new Gpus(null, () => cards.ToList());
            Checks.Is(!found.Rescan() && found.All.Count == 2, "graphics: nothing changed, the list stays");
            var earlier = found.All; cards.RemoveAt(0); Checks.Is(found.Rescan() && found.All.Count == 1 && found.All[0].Vendor == 0x1002 && earlier.Count == 2, "graphics: a removed card leaves the list, and the old list is not disturbed");
            s = Scan.Make(Desktop(), None, found.All); Checks.Is(s.Devices.Count(d => d.Kind == "graphics") == 1 && s.Controls == 0, "and leaves the scan", s.Summary);
            cards.Add(Card(bus: 3)); Checks.Is(found.Rescan() && found.All.Count == 2, "graphics: a card that comes back in another place is listed again");
            Checks.Is(Gpus.Match(found.All[1], new List<NvState>(), found.All) == null, "NVIDIA's library lists no card any more: no pairing, so no control");
            var arriving = new List<Gpu>(); var green = new Gpus(new Green(), () => arriving.ToList()); arriving.Add(Card());
            Checks.Is(green.Rescan() && green.All[0].Nv?.Uuid == "GPU-1" && green.All[0].Temperature == 44, "graphics: a card that appears has NVIDIA's values at once, before the next reading");

            // Seen in the BIOS, typed in by the person
            var noon = new DateTime(2026, 12, 22, 12, 0, 0); var typed = new[] { Seen.Make(" CHA_FAN1 ", "820", noon), Seen.Make("AIO PUMP", "2900", noon) }; Checks.Is(typed.All(x => x != null) && Seen.Read(Seen.Write(typed)).Select(x => x.Name + x.Rpm + x.At).SequenceEqual(typed.Select(x => x.Name + x.Rpm + x.At)), "fans seen in the BIOS are remembered"); Checks.Is(new[] { Seen.Make("", "1", noon), Seen.Make("a;b", "1", noon), Seen.Make("a|b", "1", noon), Seen.Make("FAN", "-1", noon), Seen.Make("FAN", "fast", noon), Seen.Make("FAN", "99999", noon) }.All(x => x == null) && Seen.Read("x;y|;;|A;5;0|B;5;zz").Count == 0, "and nothing else is");
            s = Scan.Make(Desktop(), None, new Gpu[0], null, typed); Checks.Is(s.FanSignals == 0 && Of(s, "board").Channels.Single(c => c.Name == "CHA_FAN1") is { Shown: "820 rpm in the BIOS", Route: Route.Firmware }, "they stand next to the scan and never count as a signal of Windows");

            PowerCables(); DerivedPower(); Trails(); TargetSpeeds(); Paper(); Revisions(); Hybrid(); Models(); Finding(); Records();

            // What Windows and the firmware hand over
            Checks.Is(Inventory.UsbDevices(new[] { @"USB\VID_1E71&PID_3008\5B7F3A2C1111", @"USB\VID_1E71&PID_3008&MI_00\7&1&0&0000", @"USB\VID_1E71&PID_3008&MI_01\7&1&0&0001", @"USB\ROOT_HUB30\4&1", "odd" }).SequenceEqual(new[] { "1e71:3008" }), "USB list: parts of a device don’t count, and its serial number is dropped");
            var raw = Firmware((3, new byte[] { 0, 0x83 }, new string[0]), (27, new byte[] { 0, 0, 0x63, 0, 0, 0, 0, 0, 0, 0, 1 }, new[] { "CPU Fan" }), (27, new byte[] { 0, 0, 0x66, 0, 0, 0, 0, 0 }, new string[0]), (127, new byte[0], new string[0])); var sm = Inventory.Smbios(raw); Checks.Is(sm.Chassis == 3 && sm.Cooling.SequenceEqual(new[] { "CPU Fan (fan)", "case fan" }), "firmware description is read", string.Join(", ", sm.Cooling));
            var dice = new Random(7); bool calm = true; for (int i = 0; i < 4000; i++) { var x = (byte[])raw.Clone(); for (int j = 0; j < 4; j++) x[dice.Next(x.Length)] = (byte)dice.Next(256); try { Inventory.Smbios(i % 3 == 0 ? x.Take(dice.Next(x.Length)).ToArray() : x); } catch (Exception e) { calm = false; Checks.Info(e.GetType().Name); break; } } Checks.Is(calm, "4,000 damaged firmware descriptions do no harm");
            Checks.Is(new[] { "To Be Filled By O.E.M.", "Default string", "System manufacturer", "None", " ", "N/A" }.All(x => Inventory.Known(x) == "") && Inventory.Known(" ASRock ") == "ASRock", "texts nobody filled in are no names"); Checks.Is(Inventory.IsVirtual("Microsoft Corporation", "Virtual Machine") && !Inventory.IsVirtual("Microsoft Corporation", "Surface Laptop 7"), "virtual machines are recognized, a Surface isn’t one");

            Connections();

            // A Commander PRO, simulated. Reading, and faster fans with every way back.
            Hubs();
            WaysBack();
            Described();

            // This machine, for real
            var w = System.Diagnostics.Stopwatch.StartNew(); var me = Inventory.Read(); Checks.Info($"this machine, {w.ElapsedMilliseconds} ms: {me.Maker} {me.Model}, virtual {me.Virtual}, laptop {me.Laptop}, {me.Usb.Count} USB devices, {me.AcpiFans} ACPI fans, {me.Running.Count} programs running, {me.Installed.Count} installed, firmware names: {string.Join(", ", me.Described)}");
            Checks.Is(me.Maker.Length > 0 && me.Running.Count > 5 && me.Installed.Count > 0 && w.ElapsedMilliseconds < 5000, "the scan of this machine works without administrator rights"); Checks.Is(!PowerPlan.Changed && !Data.Exists("restore.txt"), "and changes nothing");
        }
    }
}
