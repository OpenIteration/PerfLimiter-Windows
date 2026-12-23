// What cools and powers this PC, as far as Windows, its drivers and the PC's own description tell.
// This file only reads. It opens no USB device, sends no command and needs no administrator rights. Commander.cs asks one known controller, when the person wants that.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PerfLimiter
{
    internal enum Route { Available, Group, MonitorOnly, Firmware, OtherApp, NeedsDriver, Unknown, NoSignal, OwnTool }

    /// One value or control of a device. What is measured, what can be changed and which tool helps are three separate facts.
    internal sealed class Channel
    {
        internal string Key, Name, Unit = "", Source = "", Text;          // Text: said instead of a number
        internal double Value = double.NaN; internal bool Intended;        // Intended: a target the controller reports, not a measurement
        internal bool Fan, Heat; internal Route Route = Route.MonitorOnly; internal string Reason = "";
        internal string Shown => Text ?? (double.IsNaN(Value) ? "No reading" : Value.ToString(Unit is "V" or "A" ? "0.00" : Unit == "W" ? "0.0" : "0") + " " + Unit + (Intended ? " asked for" : ""));
    }
    internal sealed class Advice { internal Tool Tool; internal string Text, Match; internal bool Installed, Running; }
    internal sealed class Device
    {
        internal string Key, Kind, Name, Link; internal Route Route; internal string Reason; internal readonly List<Channel> Channels = new(); internal readonly List<Advice> Advice = new(); internal string Page; internal bool Askable;      // Page: where PerfLimiter's own control is. Askable: a known controller that is read on request
        internal static string Say(Route r) => r switch
        {
            Route.Available => "Control available", Route.Group => "Group control", Route.MonitorOnly => "Monitor only", Route.Firmware => "Managed by firmware", Route.OtherApp => "Managed by another app",
            Route.NeedsDriver => "Needs a supported driver", Route.NoSignal => "No signal path", Route.OwnTool => "Needs its own tool", _ => "Connection unknown"
        };
    }
    internal sealed class Tool { internal string Id, Name, Publisher, Url, Guide, Does, Check, Kind; internal string[] Run; internal string Host => new Uri(Url).Host; }
    internal sealed class Controller { internal string Usb, Name, Kind, Tool; }

    // The reviewed list of official tools and known controllers, the same one the website uses. Links come from here and nowhere else.
    internal static class Catalog
    {
        internal static readonly string Checked; internal static readonly Dictionary<string, Tool> Tools = new(); internal static readonly Dictionary<string, Controller> Controllers = new(StringComparer.OrdinalIgnoreCase); static readonly HashSet<string> hosts = new(StringComparer.OrdinalIgnoreCase);
        static Catalog()
        {
            string json; using (var s = new StreamReader(typeof(Catalog).Assembly.GetManifestResourceStream("tools.json"), Encoding.UTF8)) json = s.ReadToEnd();
            var all = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json); string S(object o, string k) => (string)((Dictionary<string, object>)o)[k]; Checked = S(all, "checked");
            foreach (string h in (object[])all["hosts"]) hosts.Add(h);
            foreach (var t in (object[])all["tools"]) Tools[S(t, "id")] = new Tool { Id = S(t, "id"), Name = S(t, "name"), Publisher = S(t, "publisher"), Url = S(t, "url"), Guide = S(t, "guide"), Does = S(t, "does"), Check = S(t, "check"), Kind = S(t, "kind"), Run = ((object[])((Dictionary<string, object>)t)["run"]).Cast<string>().ToArray() };
            foreach (var c in (object[])all["controllers"]) Controllers[S(c, "usb")] = new Controller { Usb = S(c, "usb"), Name = S(c, "name"), Kind = S(c, "kind"), Tool = S(c, "tool") };
        }
        internal static bool Allowed(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && u.UserInfo.Length == 0 && hosts.Contains(u.Host);
    }

    // A fan the person saw in the BIOS and typed in. A note, never a measurement.
    internal sealed class Seen
    {
        internal string Name; internal int Rpm; internal DateTime At;
        internal static Seen Make(string name, string rpm, DateTime at) => Regex.Replace(name ?? "", @"\s+", " ").Trim() is var n && Regex.IsMatch(n, @"^[\p{L}\p{N}][\p{L}\p{N} _.+#/()-]{0,23}$") && int.TryParse(rpm?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int r) && r <= 20000 ? new Seen { Name = n, Rpm = r, At = at } : null;
        internal static List<Seen> Read(string saved) => (saved ?? "").Split('|').Select(x => x.Split(';')).Where(p => p.Length == 3 && long.TryParse(p[2], out long t) && t is > 0 and < 4000000000).Select(p => Make(p[0], p[1], DateTimeOffset.FromUnixTimeSeconds(long.Parse(p[2])).LocalDateTime)).Where(x => x != null).Take(16).ToList();
        internal static string Write(IEnumerable<Seen> all) => string.Join("|", all.Select(s => s.Name + ";" + s.Rpm.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";" + new DateTimeOffset(s.At).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    // What doesn't change from second to second. Read once, again on request and when Windows reports new hardware.
    internal sealed class Inventory
    {
        internal string Maker = "", Model = "", Board = "", BoardModel = "", Bios = "", BiosDate = ""; internal bool Laptop, Virtual;
        internal List<string> Usb = new(); internal int AcpiFans; internal List<string> Described = new();      // Usb: "1b1c:0c10", once per device
        internal HashSet<string> Running = new(StringComparer.OrdinalIgnoreCase); internal List<string> Installed = new(); internal DateTime At = DateTime.Now;

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_Size(out int length, string filter, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List(string filter, [Out] char[] buffer, int length, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] static extern uint GetSystemFirmwareTable(uint provider, uint id, byte[] buffer, uint size);
        [DllImport("powrprof.dll")] static extern int PowerDeterminePlatformRoleEx(int version);

        internal static Inventory Read()
        {
            var i = new Inventory();
            using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                string V(string n) => Known(k?.GetValue(n) as string); i.Maker = V("SystemManufacturer"); i.Model = V("SystemProductName"); i.Board = V("BaseBoardManufacturer"); i.BoardModel = V("BaseBoardProduct"); i.Bios = V("BIOSVersion"); i.BiosDate = V("BIOSReleaseDate");
            }
            i.Virtual = IsVirtual(i.Maker, i.Model); int chassis = 0;
            try { uint n = GetSystemFirmwareTable(0x52534D42, 0, null, 0); if (n is > 8 and < 1 << 20) { var b = new byte[n]; if (GetSystemFirmwareTable(0x52534D42, 0, b, n) == n) (chassis, i.Described) = Smbios(b); } } catch (EntryPointNotFoundException) { }
            // Portable, laptop, notebook, sub-notebook, tablet, convertible, detachable. Without that entry, Windows' own idea of the PC.
            i.Laptop = chassis is 8 or 9 or 10 or 14 or 30 or 31 or 32 || chassis is 0 or 1 or 2 && PowerDeterminePlatformRoleEx(2) is 2 or 8;
            i.Usb = UsbDevices(Ids("USB")); i.AcpiFans = Ids("ACPI").Count(x => x.StartsWith(@"ACPI\PNP0C0B\", StringComparison.OrdinalIgnoreCase));
            foreach (var p in Processes.Read()) if (p.Image.Length > 0) i.Running.Add(Path.GetFileNameWithoutExtension(p.Image)); i.Installed = Programs(); return i;
        }
        /// Texts makers forgot to fill in are no names.
        internal static string Known(string s)
        {
            s = Regex.Replace(s ?? "", @"\s+", " ").Trim();
            return Regex.IsMatch(s, @"^(|0+|x\.x|none|unknown|default string|not (applicable|available|specified)|n/a|o\.?e\.?m\.?|to be filled.*|system (manufacturer|product name|version|name)|base ?board.*|invalid)$", RegexOptions.IgnoreCase) ? "" : s;
        }
        internal static bool IsVirtual(string maker, string model) => Regex.IsMatch(maker + " | " + model, "virtual machine|vmware|virtualbox|innotek|qemu|\\bkvm\\b|\\bxen\\b|parallels|amazon ec2|google compute|openstack|bochs", RegexOptions.IgnoreCase);

        static List<string> Ids(string bus)
        {
            const uint present = 0x100, one = 1; for (int t = 0; t < 4; t++)
            {
                if (CM_Get_Device_ID_List_Size(out int n, bus, present | one) != 0 || n < 2) break; var b = new char[n + 256]; int r = CM_Get_Device_ID_List(bus, b, b.Length, present | one);
                if (r == 0x1A) continue; if (r != 0) break; return new string(b).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            }
            return new List<string>();
        }
        /// "USB\VID_1B1C&PID_0C10\number" becomes "1b1c:0c10". The last part can be a serial number: it is dropped here. "&MI_01" is a part of a device, not another one.
        internal static List<string> UsbDevices(IEnumerable<string> ids) => ids.Select(x => Regex.Match(x, @"^USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})\\", RegexOptions.IgnoreCase)).Where(m => m.Success).Select(m => (m.Groups[1].Value + ":" + m.Groups[2].Value).ToLowerInvariant()).ToList();

        static List<string> Programs()
        {
            var l = new List<string>(); foreach (var (root, path) in new[] { (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"), (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"), (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall") })
                try { using var k = root.OpenSubKey(path); foreach (string n in k?.GetSubKeyNames() ?? new string[0]) try { using var p = k.OpenSubKey(n); if (p?.GetValue("DisplayName") is string d && d.Length > 0) l.Add(d); } catch (System.Security.SecurityException) { } } catch (System.Security.SecurityException) { }
            return l;
        }

        /// The firmware's own description of the PC (SMBIOS): the kind of case, and cooling parts it names. It holds no live values. Fields with serial numbers are not looked at.
        internal static (int Chassis, List<string> Cooling) Smbios(byte[] raw)
        {
            int chassis = 0; var cooling = new List<string>(); int end = raw.Length < 8 ? 0 : Math.Min(raw.Length, 8 + BitConverter.ToInt32(raw, 4)), p = 8;
            while (p + 4 <= end && raw[p + 1] >= 4 && p + raw[p + 1] <= end)
            {
                int type = raw[p], size = raw[p + 1], s = p + size, q = s; while (q + 1 < end && (raw[q] != 0 || raw[q + 1] != 0)) q++;
                string Text(int n) { int a = s; for (int i = 1; n > 0 && a < q; i++) { int b = a; while (b < q && raw[b] != 0) b++; if (i == n) return Known(Encoding.ASCII.GetString(raw, a, b - a)); a = b + 1; } return ""; }
                if (type == 3 && size > 5 && chassis == 0) chassis = raw[p + 5] & 0x7f;
                if (type == 27 && size > 6) { string kind = (raw[p + 6] & 0x1f) switch { 3 => "fan", 4 => "blower", 5 => "chip fan", 6 => "case fan", 7 => "power supply fan", 8 => "heat pipe", 16 => "active cooling", 17 => "passive cooling", _ => "cooling part" }, name = size > 14 ? Text(raw[p + 14]) : ""; cooling.Add(name.Length > 0 ? name + " (" + kind + ")" : kind); }
                if (type == 127) break; p = q + 2;
            }
            return (chassis, cooling);
        }
    }

    // Puts the parts together. It only looks at what it is given, so tests can describe any PC.
    internal sealed class Scan
    {
        internal readonly List<Device> Devices = new(); internal string Pc = "", Summary = "";
        internal int FanSignals, HeatSensors, Controls;

        internal static Scan Make(Inventory v, Reading r, IList<Gpu> gpus, Commander.State hub = null, IList<Seen> bios = null)
        {
            var s = new Scan(); string board = string.Join(" ", new[] { v.Board, v.BoardModel }.Where(x => x.Length > 0)), pc = string.Join(" ", new[] { v.Maker, v.Model }.Where(x => x.Length > 0));
            s.Pc = v.Virtual ? "Virtual machine" + (pc.Length > 0 ? " (" + pc + ")" : "") : v.Laptop ? "Laptop: " + (pc.Length > 0 ? pc : "maker unknown") : "Desktop: " + (board.Length > 0 ? "mainboard " + board : pc.Length > 0 ? pc : "maker unknown");

            // ---- fans of the mainboard or the laptop
            var main = new Device { Key = "board", Kind = "fans", Name = v.Virtual ? "Fans of this PC" : v.Laptop ? "Laptop fans" : "Mainboard fan headers", Link = v.Virtual ? "" : v.Laptop ? "The laptop’s own controller" : board.Length > 0 ? board : "Mainboard" }; s.Devices.Add(main);
            string setup = v.Bios.Length > 0 ? $" (version {v.Bios}{(v.BiosDate.Length > 0 ? ", " + v.BiosDate : "")})" : "";
            if (v.Virtual) { main.Route = Route.NoSignal; main.Reason = "This Windows runs in a virtual machine. The fans belong to the real computer underneath and can’t be seen from here."; }
            else if (v.Laptop)
            {
                main.Route = Route.Firmware; main.Reason = "Windows gives no fan speed here. The laptop’s firmware runs the fans, and a shared heat pipe can couple the processor and graphics fan."; var a = v.Advise(LaptopTool(pc), "PC maker");
                if (a != null) main.Advice.Add(a); else main.Advice.Add(new Advice { Text = (v.Maker.Length > 0 ? "Look on " + v.Maker + "’s support page" : "Look on your maker’s support page") + " for your exact model. Many laptops offer quiet and performance modes there, or in the UEFI setup." });
            }
            else
            {
                main.Route = Route.NeedsDriver; main.Reason = "The mainboard’s sensor chip has no reader in Windows. Fans can be connected and spinning although nothing shows up here."; var a = v.Advise(BoardTool(v.Board), "Mainboard maker");
                if (a != null) main.Advice.Add(a); else if (v.Advise("fan-control", "Check compatibility") is { } any) main.Advice.Add(any);
                main.Advice.Add(new Advice { Text = $"Without extra software: the UEFI setup of the board{setup} shows its fan headers and usually has fan curves. Values there can differ from Windows, because load and sensors differ." });
            }
            if (!v.Virtual && v.Described.Count > 0) main.Channels.Add(new Channel { Key = "described", Name = "Named by the firmware", Text = string.Join(", ", v.Described.Take(6)), Route = Route.Firmware, Source = "Firmware description", Reason = "A description, not a measurement. It doesn’t prove that a fan is connected." });
            if (!v.Virtual && v.AcpiFans > 0) main.Channels.Add(new Channel { Key = "acpi", Name = "Fan objects of the firmware", Text = v.AcpiFans.ToString(), Route = Route.Firmware, Source = "Windows device list", Reason = "Windows can ask the firmware for cooling, but offers programs no speed and no control here." });

            if (!v.Virtual) foreach (var typed in bios ?? new Seen[0]) main.Channels.Add(new Channel { Key = "bios:" + typed.Name, Name = typed.Name, Text = typed.Rpm + " rpm in the BIOS", Route = Route.Firmware, Source = "Entered by you, " + typed.At.ToString("d MMM, HH:mm"), Reason = "Not visible in Windows. The value may have changed since." });

            // ---- controllers on USB, matched by their exact number
            var seen = new Dictionary<string, int>();
            foreach (string id in v.Usb)
            {
                if (!Catalog.Controllers.TryGetValue(id, out var c)) continue; seen[id] = seen.TryGetValue(id, out int n) ? n + 1 : 1; var a = v.Advise(c.Tool, "Exact USB device");
                var d = new Device { Key = "usb:" + id + "#" + seen[id], Kind = c.Kind == "psu" ? "power" : c.Kind == "sensor" ? "sensors" : c.Kind == "lighting" ? "other" : "fans", Name = c.Name + (seen[id] > 1 ? $" ({seen[id]})" : ""), Link = "USB" }; if (a != null) d.Advice.Add(a);
                d.Route = c.Kind == "lighting" ? Route.NoSignal : a is { Running: true } ? Route.OtherApp : Route.OwnTool; string who = a?.Tool.Name;
                d.Reason = c.Kind switch
                {
                    "lighting" => "This device controls lighting only. It has no connection to a fan motor.",
                    "psu" => "The power supply reports its values over USB to " + who + ". PerfLimiter doesn’t read them yet. Its fan and protections stay with the supply itself.",
                    _ => (a is { Running: true } ? who + " is running and manages this device. " : "") + "PerfLimiter found it by its USB number and sent it nothing. It can’t read or change it yet" + (a is { Running: true } ? "." : "; " + who + " can.")
                };
                if (id == Commander.Usb && v.Usb.Count(x => x == id) == 1 && d.Route != Route.OtherApp) { d.Askable = true; d.Route = Route.MonitorOnly; if (hub == null) d.Reason = "PerfLimiter found it by its USB number and sent it nothing. On request it asks for the speeds, probes and voltages. That is new and not yet tested with a real one."; else Hub(d, hub); }
                s.Devices.Add(d);
            }
            foreach (var g in v.Usb.Where(x => !Catalog.Controllers.ContainsKey(x)).GroupBy(x => x.Substring(0, 4)).Where(g => g.Key is "1b1c" or "1e71" or "0c70"))
            {
                string maker = g.Key switch { "1b1c" => "Corsair", "1e71" => "NZXT", _ => "Aqua Computer" };
                s.Devices.Add(new Device { Key = "usb?" + g.Key, Kind = "other", Name = (g.Count() == 1 ? "An unknown " : g.Count() + " unknown ") + maker + " USB device" + (g.Count() == 1 ? "" : "s"), Link = "USB " + string.Join(", ", g.Distinct()), Route = Route.Unknown, Reason = "It could be a cooler, a keyboard or anything else of this maker. PerfLimiter doesn’t guess and doesn’t try commands. If it is a cooler, please report its number." });
            }

            // ---- graphics
            int at = 0; foreach (var g in gpus)
            {
                at++; var d = new Device { Key = "gpu" + at, Kind = "graphics", Name = g.Name + (gpus.Count(x => x.Name == g.Name) > 1 ? $" ({at})" : ""), Link = g.Integrated ? "Part of the processor" : g.Bus >= 0 ? "PCI Express, bus " + g.Bus : "Display driver" }; s.Devices.Add(d);
                var fans = g.Nv?.Fans; string shared = fans is { Length: > 1 } ? $"One speed signal for a card with {fans.Length} fans." : "";
                if (!double.IsNaN(g.FanRpm)) d.Channels.Add(new Channel { Key = "rpm", Name = "Fan speed", Value = g.FanRpm, Unit = "rpm", Source = "Display driver", Fan = true, Reason = shared });
                else if (g.FanZero) d.Channels.Add(new Channel { Key = "rpm", Name = "Fan speed", Text = "0 reported", Source = "Display driver", Reason = "Cause unknown: many cards stop their fans when cool, and some drivers write 0 when they have no reading." });
                for (int f = 0; f < (fans?.Length ?? 0); f++) if (!double.IsNaN(fans[f])) d.Channels.Add(new Channel { Key = "fan" + f, Name = fans.Length > 1 ? $"Fan {f + 1} target" : "Fan target", Value = fans[f], Unit = "%", Intended = true, Source = "NVIDIA driver", Reason = "What the driver asks for. It isn’t a measured speed." });
                if (!g.Integrated && !d.Channels.Any()) d.Channels.Add(new Channel { Key = "rpm", Name = "Fan speed", Route = v.Virtual ? Route.NoSignal : Route.MonitorOnly, Source = "Display driver", Reason = "The driver reports none." });
                if (!double.IsNaN(g.Temperature)) d.Channels.Add(new Channel { Key = "heat", Name = "Temperature", Value = g.Temperature, Unit = "°C", Source = double.IsNaN(g.Nv?.Temperature ?? double.NaN) ? "Display driver" : "NVIDIA driver", Heat = true });
                if (!double.IsNaN(g.Watts)) d.Channels.Add(new Channel { Key = "watts", Name = "Power", Value = g.Watts, Unit = "W", Source = "NVIDIA driver", Reason = "Drawn now. The limit below is a different number." }); else if (!double.IsNaN(g.PowerShare)) d.Channels.Add(new Channel { Key = "share", Name = "Power", Value = g.PowerShare, Unit = "% of its maximum", Source = "Display driver", Reason = "The driver names no watts." });
                bool can = g.Nv is { Usual: > 0 } nv && nv.Min < Math.Min(nv.Usual, nv.Limit); d.Route = can ? Route.Available : Route.MonitorOnly;
                if (can) { d.Page = "performance"; d.Channels.Add(new Channel { Key = "limit", Name = "Power limit", Value = g.Nv.Limit / 1000.0, Unit = "W", Source = "NVIDIA driver", Route = Route.Available, Reason = $"PerfLimiter can lower it to {g.Nv.Min / 1000.0:0} W. Experimental: tested with a simulated card only." }); s.Controls++; }
                d.Reason = v.Virtual ? "The graphics hardware of a virtual machine is simulated." : g.Integrated ? "No fan of its own: the processor’s cooler does that work." : can ? "The power limit can be lowered here. The card itself runs its fans." : "PerfLimiter shows what the driver reports. The card itself runs its fans.";
                if (v.Virtual || g.Integrated) continue; string id = g.Vendor switch { 0x10DE => "nvidia", 0x1002 or 0x1022 => "adrenalin", 0x8086 => "intel", _ => null };
                if (v.Laptop) d.Advice.Add(new Advice { Text = "In a laptop the maker’s tool comes first. Desktop tuning tools often don’t fit laptop graphics." }); if (id != null && v.Advise(id, "Graphics maker") is { } own) d.Advice.Add(own); if (!v.Laptop && id != "adrenalin" && v.Advise("afterburner", "Check compatibility") is { } ab) d.Advice.Add(ab);
            }

            // ---- processor, firmware zones, battery
            var cpu = new Device { Key = "cpu", Kind = "sensors", Name = "Processor", Link = "Windows energy meter", Route = Route.MonitorOnly };
            foreach (var m in r.Meters) cpu.Channels.Add(new Channel { Key = "meter:" + m.Key, Name = Domain(m.Key), Value = m.Value / 1000, Unit = "W", Source = "Energy meter “" + m.Key + "”", Reason = m.Key.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase) ? "The whole processor package." : "Part of another domain. Don’t add these numbers up." });
            cpu.Reason = cpu.Channels.Count > 0 ? "Power by domain, as the processor itself counts it." : "No power reading: this PC has no energy meter that Windows can read."; if (cpu.Channels.Count == 0) cpu.Route = v.Virtual ? Route.NoSignal : Route.NeedsDriver; s.Devices.Add(cpu);
            if (r.Zones.Count > 0)
            {
                var z = new Device { Key = "zones", Kind = "sensors", Name = "Thermal zones of the firmware", Link = "ACPI", Route = Route.Firmware, Reason = "Places the PC’s maker chose. None of them is known to be the processor core, and some PCs report a fixed value." }; s.Devices.Add(z);
                foreach (var t in r.Zones) z.Channels.Add(new Channel { Key = "zone:" + t.Key, Name = t.Key, Value = t.Value, Unit = "°C", Source = "Firmware", Heat = true, Route = Route.Firmware });
            }
            if (r.Battery is { } b)
            {
                var d = new Device { Key = "battery", Kind = "sensors", Name = "Battery", Link = "Battery driver", Route = Route.MonitorOnly, Reason = b.Count > 1 ? "Several packs. The voltage is that of one pack; voltages are never added." : "Read from the battery’s own controller." }; s.Devices.Add(d);
                d.Channels.Add(new Channel { Key = "volts", Name = "Voltage", Value = b.Volts, Unit = "V", Source = "Battery" }); if (!double.IsNaN(b.Watts)) d.Channels.Add(new Channel { Key = "watts", Name = b.Watts > 0 ? "Charging" : "Drawn from the battery", Value = Math.Abs(b.Watts), Unit = "W", Source = "Battery" });
            }
            if (!v.Virtual)
            {
                var rails = new Device { Key = "rails", Kind = "sensors", Name = "12 V, 5 V and 3.3 V rails, chipset, water and flow", Link = "Mainboard sensor chip", Route = Route.NeedsDriver, Reason = "No verified sensor that Windows can read. PerfLimiter shows no number rather than a wrong one." }; s.Devices.Add(rails);
                foreach (string id in new[] { "hwinfo", "lhm" }) if (v.Advise(id, "Reads only") is { } a) rails.Advice.Add(a);
            }
            s.FanSignals = s.Devices.Sum(d => d.Channels.Count(c => c.Fan)); s.HeatSensors = s.Devices.Sum(d => d.Channels.Count(c => c.Heat)); int boxes = s.Devices.Count(d => d.Key.StartsWith("usb:", StringComparison.Ordinal));
            string N(int n, string one, string many) => n == 0 ? "No " + many : n == 1 ? "1 " + one : n + " " + many;
            s.Summary = N(s.FanSignals, "fan speed signal", "fan speed signals") + ", " + N(s.HeatSensors, "temperature", "temperatures").ToLowerInvariant() + ", " + N(boxes, "USB controller", "USB controllers").Replace("No ", "no ") + " and " + N(s.Controls, "control", "controls").Replace("No ", "no ") + " found." + (s.FanSignals == 0 && !v.Virtual ? " That doesn’t mean your PC has no fans: it means that Windows can’t see them." : v.Virtual ? "" : " Signals are not a count of fans.");
            return s;
        }
        // What a Commander PRO answered. Its own setting is a target, the speed is measured, and a curve inside it can't be read.
        static void Hub(Device d, Commander.State h)
        {
            string at = "Controller, " + h.At.ToString("HH:mm:ss"); d.Reason = $"Read once at {h.At:HH:mm:ss}, firmware {h.Firmware}. Making a fan faster for some minutes is prepared, but stays off until it was tested with a real controller.";
            foreach (var f in h.Fans)
            {
                d.Channels.Add(new Channel { Key = "fan" + f.Index, Name = "Fan " + (f.Index + 1), Value = f.Rpm < 0 ? double.NaN : f.Rpm, Unit = "rpm", Source = at, Fan = f.Rpm >= 0, Reason = f.Plug + (f.Rpm == 0 ? ". Zero can mean stopped, no speed wire or no fan." : ". A splitter reports only one of its fans.") });
                d.Channels.Add(new Channel { Key = "duty" + f.Index, Name = $"Fan {f.Index + 1} setting", Value = f.Duty, Unit = "%", Intended = true, Text = f.Duty < 0 ? "Curve or target" : null, Source = at, Reason = f.Duty < 0 ? "It runs inside the controller and can’t be read back." : "A fixed setting, not a measured speed." });
            }
            for (int i = 0; i < 4; i++) if (!double.IsNaN(h.Probes[i])) d.Channels.Add(new Channel { Key = "probe" + i, Name = "Probe " + (i + 1), Value = h.Probes[i], Unit = "°C", Source = at, Heat = true, Reason = "Wherever this probe was placed." });
            for (int i = 0; i < 3; i++) if (!double.IsNaN(h.Volts[i])) d.Channels.Add(new Channel { Key = "volt" + i, Name = new[] { "12 V", "5 V", "3.3 V" }[i] + " at the controller", Value = h.Volts[i], Unit = "V", Source = at, Reason = "Measured at its own power cable. It says nothing about other parts." });
        }
        static string Domain(string meter)
        {
            var m = Regex.Match(meter, @"Package(\d+)_(\w+)$", RegexOptions.IgnoreCase); if (!m.Success) return meter; string p = m.Groups[1].Value == "0" ? "" : " " + (int.Parse(m.Groups[1].Value) + 1);
            return m.Groups[2].Value.ToUpperInvariant() switch { "PKG" => "Processor package" + p, "PP0" => "Processor cores" + p, "PP1" => "Integrated graphics" + p, "DRAM" => "Memory" + p, _ => meter };
        }
        static string BoardTool(string maker) { string m = maker.ToLowerInvariant(); return m.Contains("asustek") || m == "asus" ? "asus-board" : m.Contains("micro-star") || m == "msi" ? "msi-board" : m.Contains("gigabyte") ? "gigabyte-board" : m.Contains("asrock") ? "asrock-board" : null; }
        static string LaptopTool(string pc)
        {
            string m = pc.ToLowerInvariant(); bool Has(params string[] w) => w.Any(m.Contains);
            return Has("asus") && Has("rog", "tuf") ? "asus-laptop" : Has("lenovo") && Has("legion") ? "legion" : Has("alienware") || Has("dell") && Regex.IsMatch(m, @"\bg1[5-7]\b") ? "alienware" : Has("omen", "victus") ? "omen" : Has("acer") && Has("predator") ? "predator" : null;
        }
    }
    internal static class Advising
    {
        internal static Advice Advise(this Inventory v, string id, string match)
        {
            if (id == null || !Catalog.Tools.TryGetValue(id, out var t)) return null; string plain = Regex.Replace(t.Name, @"\s*\(.*\)$", "");
            return new Advice { Tool = t, Match = match, Running = t.Run.Any(v.Running.Contains), Installed = v.Installed.Any(x => x.IndexOf(plain, StringComparison.OrdinalIgnoreCase) >= 0), Text = t.Does + " " + t.Check };
        }
    }
}
