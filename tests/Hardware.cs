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

        sealed class Hub : IHidPort
        {
            internal readonly int[] Plug = { 2, 1, 0, 0, 0, 2 }, Duty = { 40, 55, -1, -1, -1, -1 }, Rpm = { 800, 1000, 0, 0, 0, 1200 }; internal bool Gone, Stuck, Deaf, Lame; internal readonly List<string> Sets = new();
            public byte[] Ask(params byte[] c)
            {
                if (Gone) return null; var a = new byte[16]; int n = c.Length > 1 ? c[1] : 0; void Two(int v) { a[1] = (byte)(v >> 8); a[2] = (byte)v; }
                switch (c[0])
                {
                    case 0x02: a[2] = 9; a[3] = 212; break; case 0x20: for (int i = 0; i < 6; i++) a[1 + i] = (byte)Plug[i]; break; case 0x21: Two(Stuck ? 0 : Lame ? 800 : Duty[n] < 0 ? Rpm[n] : Duty[n] * 20); break;
                    case 0x22: if (Duty[n] < 0) a[0] = 0x12; else a[1] = (byte)Duty[n]; break; case 0x23: Sets.Add(n + "=" + c[2]); if (!Deaf) Duty[n] = c[2]; break;
                    case 0x10: a[1] = a[2] = 1; break; case 0x11: if (n > 1) a[0] = 0x11; else Two(n == 0 ? 2640 : -150); break; case 0x12: Two(n == 0 ? 12050 : n == 1 ? 4960 : 3360); break; default: a[0] = 1; break;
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
            foreach (string bad in new[] { "", "x", "1b1c:0c10 9 40 80", "1b1c:0c10 0 80 40", "1b1c:0c10 0 40 400", "1e71:3008 0 40 80" }) { h = new Hub(); h.Duty[0] = 80; Data.Write("cooling.txt", new[] { bad }); new Commander(h).Recover(); Checks.Is(h.Sets.Count == 0, "damaged note is ignored: \"" + bad + "\""); } Data.Delete("cooling.txt");
            Checks.Is(Commander.Owner(new[] { "explorer", "iCUE" }) == "iCUE" && Commander.Owner(new[] { "explorer" }) == null, "programs that use the controller are known"); Checks.Is(HidPort.Open(0x1b1c, 0x0c10, 64, 17, out string why) == null && why.Length > 0, "no such controller on this machine: a clean answer", HidPort.Paths().Length + " HID devices, none opened. " + why);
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
            Checks.Is(Of(s, "board") is { Route: Route.NeedsDriver } b && b.Advice[0].Tool.Id == "asus-board" && b.Advice.Any(a => a.Tool == null && a.Text.Contains("UEFI") && a.Text.Contains("3035")), "ASUS board: Fan Xpert and the UEFI setup are named", Of(s, "board").Reason);
            v.Running.Add("NZXT CAM"); s = Scan.Make(v, None, new[] { gpu }); Checks.Is(Of(s, "usb:1e71:3008#1").Route == Route.OtherApp && Of(s, "gpu1").Route == Route.Available, "CAM is running: only its own device is marked as managed by another app");

            // Matching the wrong thing is worse than no match
            s = Scan.Make(Desktop("1b1c:0c0b"), None, new Gpu[0]); Checks.Is(Of(s, "usb:1b1c:0c0b#1") is { Route: Route.NoSignal, Kind: "other" }, "lighting hub: no fan control is claimed", Of(s, "usb:1b1c:0c0b#1").Reason);
            s = Scan.Make(Desktop("1b1c:1b2d", "1b1c:1b2d", "1b1c:0c10", "1b1c:0c10"), None, new Gpu[0]); Checks.Is(Of(s, "usb?1b1c").Route == Route.Unknown && Of(s, "usb:1b1c:0c10#2")?.Name.EndsWith("(2)") == true && Of(s, "usb?1b1c").Advice.Count == 0, "an unknown Corsair device may be a keyboard; two equal controllers stay two");
            v = new Inventory { Board = "Example Boards", BoardModel = "X1" }; s = Scan.Make(v, None, new Gpu[0]); Checks.Is(Of(s, "board").Advice[0] is { Match: "Check compatibility", Tool.Id: "fan-control" } && s.FanSignals == 0 && s.Summary.Contains("doesn’t mean your PC has no fans"), "unknown board: a tool to check, and an empty scan is not “no fans”", s.Summary);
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
            s = Scan.Make(new Inventory { Virtual = true, Maker = "Microsoft Corporation", Model = "Virtual Machine" }, None, new Gpu[0]); Checks.Is(Of(s, "board").Route == Route.NoSignal && s.Devices.All(d => d.Advice.Count == 0), "virtual machine: no advice to install fan tools");

            // Two equal cards: which is which must be certain
            var one = Card(bus: 1); var two = Card(bus: 2); NvState N(string id, int bus, int slot = 0) => new() { Uuid = id, Bus = bus, Slot = slot }; var pair = new List<Gpu> { one, two }; var nv = new List<NvState> { N("B", 2), N("A", 1) };
            Checks.Is(Gpus.Match(one, nv, pair)?.Uuid == "A" && Gpus.Match(two, nv, pair)?.Uuid == "B", "two equal cards are told apart by their place"); two.Bus = 1; Checks.Is(Gpus.Match(one, nv, pair) == null && Gpus.Match(two, nv, pair) == null, "the same place twice: no pairing, so no control"); two.Slot = 3; nv[0] = N("B", 1, 3); Checks.Is(Gpus.Match(two, nv, pair)?.Uuid == "B", "same bus, another slot: still certain"); one.Bus = -1; Checks.Is(Gpus.Match(one, nv, pair) == null, "an unknown place: no pairing"); Checks.Is(Gpus.Match(one, new List<NvState> { N("A", 9) }, new List<Gpu> { one, Card("Intel UHD", 0x8086, 0, 2) })?.Uuid == "A", "a single NVIDIA card needs no place");

            // One rule for the one temperature on the overview
            KeyValuePair<string, double> Z(string n, double c) => new(n, c); (string, string, double) G(string k, double c) => (k, "Card " + k, c); var zones = new[] { Z("TZ00", 74), Z("TZ01", 40) }; var h = Heat.Pick(null, new[] { G("a", 61) }, zones); Checks.Is(h.Value == 61 && !h.Zone && h.Name == "Card a", "61° graphics and a 74° firmware zone: graphics, by name");
            h = Heat.Pick(null, new[] { G("a", double.NaN) }, zones); Checks.Is(h.Value == 74 && h.Zone && h.Name == "TZ00", "no graphics reading: the hottest zone, and called one"); Checks.Is(!Heat.Pick("a", new[] { G("a", double.NaN) }, new KeyValuePair<string, double>[0]).Any && double.IsNaN(Heat.Pick(null, new (string, string, double)[0], new KeyValuePair<string, double>[0]).Value), "no sensor: no number"); Checks.Is(Heat.Pick("a", new[] { G("a", 60), G("b", 62) }, zones).Key == "a" && Heat.Pick("a", new[] { G("a", 60), G("b", 63) }, zones).Key == "b", "two cards: the shown one changes only at a clear difference");
            var hist = new History(); hist.Add(1, 50, "a"); hist.Add(2, 51, "a"); hist.Add(3, 70, "b"); var pts = hist.Get(false); Checks.Is(pts.Length == 4 && double.IsNaN(pts[2].Value) && pts[3].Value == 70, "another sensor starts a new line in the graph");

            // Seen in the BIOS, typed in by the person
            var noon = new DateTime(2026, 12, 22, 12, 0, 0); var typed = new[] { Seen.Make(" CHA_FAN1 ", "820", noon), Seen.Make("AIO PUMP", "2900", noon) }; Checks.Is(typed.All(x => x != null) && Seen.Read(Seen.Write(typed)).Select(x => x.Name + x.Rpm + x.At).SequenceEqual(typed.Select(x => x.Name + x.Rpm + x.At)), "fans seen in the BIOS are remembered"); Checks.Is(new[] { Seen.Make("", "1", noon), Seen.Make("a;b", "1", noon), Seen.Make("a|b", "1", noon), Seen.Make("FAN", "-1", noon), Seen.Make("FAN", "fast", noon), Seen.Make("FAN", "99999", noon) }.All(x => x == null) && Seen.Read("x;y|;;|A;5;0|B;5;zz").Count == 0, "and nothing else is");
            s = Scan.Make(Desktop(), None, new Gpu[0], null, typed); Checks.Is(s.FanSignals == 0 && Of(s, "board").Channels.Single(c => c.Name == "CHA_FAN1") is { Shown: "820 rpm in the BIOS", Route: Route.Firmware }, "they stand next to the scan and never count as a signal of Windows");

            // What Windows and the firmware hand over
            Checks.Is(Inventory.UsbDevices(new[] { @"USB\VID_1E71&PID_3008\5B7F3A2C1111", @"USB\VID_1E71&PID_3008&MI_00\7&1&0&0000", @"USB\VID_1E71&PID_3008&MI_01\7&1&0&0001", @"USB\ROOT_HUB30\4&1", "odd" }).SequenceEqual(new[] { "1e71:3008" }), "USB list: parts of a device don’t count, and its serial number is dropped");
            var raw = Firmware((3, new byte[] { 0, 0x83 }, new string[0]), (27, new byte[] { 0, 0, 0x63, 0, 0, 0, 0, 0, 0, 0, 1 }, new[] { "CPU Fan" }), (27, new byte[] { 0, 0, 0x66, 0, 0, 0, 0, 0 }, new string[0]), (127, new byte[0], new string[0])); var sm = Inventory.Smbios(raw); Checks.Is(sm.Chassis == 3 && sm.Cooling.SequenceEqual(new[] { "CPU Fan (fan)", "case fan" }), "firmware description is read", string.Join(", ", sm.Cooling));
            var dice = new Random(7); bool calm = true; for (int i = 0; i < 4000; i++) { var x = (byte[])raw.Clone(); for (int j = 0; j < 4; j++) x[dice.Next(x.Length)] = (byte)dice.Next(256); try { Inventory.Smbios(i % 3 == 0 ? x.Take(dice.Next(x.Length)).ToArray() : x); } catch (Exception e) { calm = false; Checks.Info(e.GetType().Name); break; } } Checks.Is(calm, "4,000 damaged firmware descriptions do no harm");
            Checks.Is(new[] { "To Be Filled By O.E.M.", "Default string", "System manufacturer", "None", " ", "N/A" }.All(x => Inventory.Known(x) == "") && Inventory.Known(" ASRock ") == "ASRock", "texts nobody filled in are no names"); Checks.Is(Inventory.IsVirtual("Microsoft Corporation", "Virtual Machine") && !Inventory.IsVirtual("Microsoft Corporation", "Surface Laptop 7"), "virtual machines are recognized, a Surface isn’t one");

            // A Commander PRO, simulated. Reading, and faster fans with every way back.
            Hubs();

            // This machine, for real
            var w = System.Diagnostics.Stopwatch.StartNew(); var me = Inventory.Read(); Checks.Info($"this machine, {w.ElapsedMilliseconds} ms: {me.Maker} {me.Model}, virtual {me.Virtual}, laptop {me.Laptop}, {me.Usb.Count} USB devices, {me.AcpiFans} ACPI fans, {me.Running.Count} programs running, {me.Installed.Count} installed, firmware names: {string.Join(", ", me.Described)}");
            Checks.Is(me.Maker.Length > 0 && me.Running.Count > 5 && me.Installed.Count > 0 && w.ElapsedMilliseconds < 5000, "the scan of this machine works without administrator rights"); Checks.Is(!PowerPlan.Changed && !Data.Exists("restore.txt"), "and changes nothing");
        }
    }
}
