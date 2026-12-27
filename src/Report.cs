// What this PC supports, and why something is missing. No names, serial numbers or file paths.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace PerfLimiter
{
    internal enum Support { Works, ReadOnly, Missing }
    internal sealed class Check { internal string Area, Text, Tool; internal Support State; }      // Tool: an entry of the reviewed list that helps where PerfLimiter can't

    internal static class Report
    {
        internal static string Windows
        {
            get
            {
                using var machine = Arch.LocalMachine(); using var k = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                string name = k?.GetValue("ProductName") as string ?? "Windows", build = k?.GetValue("CurrentBuildNumber") as string ?? "?";
                if (int.TryParse(build, out int b) && b >= 22000 && name.StartsWith("Windows 10", StringComparison.Ordinal)) name = "Windows 11" + name.Substring(10);      // Windows 11 still calls itself 10 here
                return $"{name} {k?.GetValue("DisplayVersion")} (build {build}.{k?.GetValue("UBR")})";
            }
        }
        internal static List<Check> Checks(Engine e, Reading r = null)
        {
            r ??= e.Now; var list = new List<Check>(); void Add(string area, Support s, string text, string tool = null) => list.Add(new Check { Area = area, State = s, Text = text, Tool = tool });
            bool virtualPc = e.Hardware?.Virtual ?? Inventory.IsVirtual(Maker, ""); string Fits(string tool) => virtualPc ? null : tool;
            Add("CPU use", double.IsNaN(r.Cpu) ? Support.Missing : Support.ReadOnly, double.IsNaN(r.Cpu) ? "Windows has given no reading of the processor use yet." : "Measured by Windows.");
            Add("CPU speed", double.IsNaN(r.Mhz) ? Support.Missing : Support.ReadOnly, double.IsNaN(r.Mhz) ? "Windows reports no processor speed here." : "Average of all cores, the same source as Task Manager.");
            Add("CPU power", double.IsNaN(r.CpuWatts) ? Support.Missing : Support.ReadOnly, double.IsNaN(r.CpuWatts) ? r.Meters.Count > 0 ? "Windows has energy meters on this PC, but none for the whole processor." : "This PC has no energy meter that Windows can read. A program would need a driver of its own, and PerfLimiter installs none." : "Processor package, from the energy meter in the processor.", double.IsNaN(r.CpuWatts) ? Fits("hwinfo") : null);
            Add("Firmware temperature zone", double.IsNaN(r.Zone) ? Support.Missing : Support.ReadOnly, double.IsNaN(r.Zone) ? "Windows offers no processor temperature without a special driver, and this PC reports no thermal zone either."
                : "Not the processor core: a thermal zone the PC’s firmware reports" + (e.ZoneHigh - e.ZoneLow < 0.05 ? ". It hasn’t changed since the start; some PCs report a fixed value." : "."), double.IsNaN(r.Zone) ? Fits("hwinfo") : null);
            bool plan = false; try { plan = PowerPlan.Read(PowerPlan.Active(), PowerPlan.MaxState, true) != null; } catch (System.ComponentModel.Win32Exception) { }
            Add("CPU limit and profiles", plan ? Support.Works : Support.Missing, plan ? "Through the Windows power plan. “Check the effect” shows what it does on this PC." : "The active power plan has no processor settings.");
            Add("CPU limit for one app", Support.Works, "Through Windows job objects. Apps that run as administrator, belong to Windows or protect themselves are left out.");
            if (e.Gpus.All.Count == 0) Add("Graphics", Support.Missing, "Windows reports no graphics hardware, only a basic display.");
            foreach (var g in e.Gpus.All)
            {
                var have = new List<string>(); var not = new List<string>(); void Has(string n, bool y) => (y ? have : not).Add(n);
                Has("load", !double.IsNaN(g.Load)); Has("memory", g.DedicatedUsed >= 0 || g.SharedUsed >= 0); Has("temperature", !double.IsNaN(g.Temperature)); Has("fan", !double.IsNaN(g.FanRpm) || !double.IsNaN(g.FanShare)); Has("power", !double.IsNaN(g.Watts) || !double.IsNaN(g.PowerShare));
                Add(g.Name, Support.ReadOnly, (have.Count > 0 ? "Reports " + string.Join(", ", have) + ". " : "") + (not.Count > 0 ? "No reading for " + string.Join(", ", not) + "." : ""));
                bool can = g.Nv is { Usual: > 0 } n && n.Min < n.Usual;      // the limit in force now plays no part
                Add("GPU power limit", can ? Support.Works : Support.Missing, can ? $"{g.Nv.Min / 1000.0:0}–{g.Nv.Usual / 1000.0:0} W through the NVIDIA driver. Experimental: tested with a simulated card only, so it is off until you allow it." : g.Vendor switch
                {
                    0x10DE => "The NVIDIA driver allows no power limit on this card. That is usual on laptops.",
                    0x1002 or 0x1022 => "Not available in this version. AMD Software: Adrenalin has a power setting for many Radeon cards.",
                    0x8086 => "Intel’s driver offers no power limit that PerfLimiter can use.", _ => "This maker’s driver offers no power limit that PerfLimiter can use."
                }, can || g.Integrated ? null : Fits(g.Vendor switch { 0x10DE => "nvidia", 0x1002 or 0x1022 => "adrenalin", 0x8086 => "intel", _ => null }));
            }
            // From what the scan found. Before the first scan nothing is known about the fans.
            var found = e.Hardware == null ? null : e.Scan(r); const string more = "The page Cooling & power lists every device that can be found, and says for each one what is possible.";
            Add("Fans and cooling", found == null ? Support.Missing : found.Devices.Any(d => d.Kind == "fans" && d.Channels.Any(c => c.Capability.Sets)) ? Support.Works : found.FanSignals > 0 ? Support.ReadOnly : Support.Missing, (found == null ? "This PC has not been scanned yet." : found.Summary) + " " + more);
            Add("Battery", r.Battery == null ? Support.Missing : Support.ReadOnly, r.Battery == null ? "This PC has no battery." : double.IsNaN(r.Battery.Health) ? "Charge only. This battery doesn’t report its capacity." : "Charge, power and capacity from the battery itself.");
            if (r.Battery != null) Add("Charge limit", Support.Missing, "Windows has no public setting for it. Many makers offer one in their own tool: " + ChargeTool() + ".");
            return list;
        }
        static string Maker { get { using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"); return (k?.GetValue("SystemManufacturer") + " " + k?.GetValue("SystemProductName")).ToLowerInvariant(); } }
        static string Tool(string other) => Maker switch { var m when m.Contains("lenovo") => "Lenovo Vantage", var m when m.Contains("asus") => "MyASUS or Armoury Crate", var m when m.Contains("dell") || m.Contains("alienware") => "Dell Power Manager, MyDell or Alienware Command Center",
            var m when m.Contains("hp") || m.Contains("hewlett") => "HP’s BIOS setup or OMEN Gaming Hub", var m when m.Contains("micro-star") || m.Contains("msi") => "MSI Center", var m when m.Contains("acer") => "Acer Care Center or NitroSense", var m when m.Contains("samsung") => "Samsung Settings",
            var m when m.Contains("surface") => "the Surface app", var m when m.Contains("razer") => "Razer Synapse", var m when m.Contains("lg ") => "LG Control Center", _ => other };
        static string ChargeTool() => Tool("the one for your laptop, or the BIOS setup");

        /// The report is written for whoever helps, so its numbers look the same whatever the region of the PC.
        internal static string Text(Engine e)
        {
            var region = CultureInfo.CurrentCulture; CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try { return Write(e); } finally { CultureInfo.CurrentCulture = region; }
        }
        static string Write(Engine e)
        {
            var r = e.Now; var s = e.Scan(r); var b = new StringBuilder(); b.AppendLine("PerfLimiter " + Program.Version + ", compatibility report").AppendLine(Windows).AppendLine(Arch.Say(Arch.Program, Arch.Windows)).AppendLine($"{Engine.CpuName}, {Environment.ProcessorCount} logical processors, {r.MemoryTotal / 1073741824.0:0} GB memory");
            b.AppendLine("Made " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC from what Windows, the drivers and the firmware report.");
            b.AppendLine("Test method: values were read, no load was run and nothing was changed to make this report. \"control\" means the app offers a control here, not that it was tried on this PC.").AppendLine();
            foreach (var c in Checks(e, r)) b.AppendLine($"[{(c.State == Support.Works ? "control" : c.State == Support.ReadOnly ? "reading" : "not available")}] {c.Area}: {c.Text}");
            string F(double v, string unit) => double.IsNaN(v) ? "none" : v.ToString("0.#", CultureInfo.InvariantCulture) + " " + unit;
            string Sensor(Heat h) => h.Any ? F(h.Value, "°C") + " (" + h.Name + ")" : "none";
            b.AppendLine().AppendLine($"Reading of {r.Taken.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} UTC: CPU {F(r.Cpu, "%")}, {F(r.Mhz, "MHz")}, {F(r.CpuWatts, "W")}, memory {F(r.Memory, "%")}");
            b.AppendLine($"Graphics chip temperature: {Sensor(r.Chip)}").AppendLine($"Firmware zone temperature, not the processor core: {Sensor(r.Firmware)}");
            foreach (var g in e.Gpus.All) b.AppendLine($"GPU {g.Maker} {g.Name}: {F(g.Load, "%")}, {F(g.Temperature, "°C")}, fan {F(g.FanRpm, "rpm")} {F(g.FanShare, "%")}, power {F(g.Watts, "W")} {F(g.PowerShare, "% of its maximum")}, memory {(g.DedicatedUsed < 0 ? "none" : (g.DedicatedUsed >> 20) + " MB")} of {g.DedicatedTotal >> 20} MB").AppendLine($"    Card {GpuSupport.Key(g)}: {e.Gpus.Supports(g).Say()}");
            b.AppendLine().AppendLine(PowerPlan.Changed ? "Power settings changed by PerfLimiter are on record now." : "No power setting changed by PerfLimiter is on record now.").AppendLine("Last restore of power settings: " + PowerPlan.LastRestore);
            b.AppendLine().AppendLine("Cooling & power, list of tools checked on " + Catalog.Checked).AppendLine(s.Pc).AppendLine(s.Summary);
            foreach (var d in s.Devices)
            {
                b.AppendLine($"[{Device.Say(d.Route).ToLowerInvariant()}] {d.Name}{(d.Link.Length > 0 ? " (" + d.Link + ")" : "")}: {d.Reason} {d.RunBy}");
                foreach (var c in d.Channels.Where(c => !Typed(c))) b.AppendLine($"    {c.Name}: {c.Sample.Shown} ({Sample.Say(c.Sample.Confidence)}), source: {c.Source}{(c.Trail.Length > 0 ? ". " + c.Trail : "")}{(c.Change.Back != WayBack.Locked ? ". " + c.Change.Text : "")}");
                if (d.Channels.Count(c => c.Key.StartsWith("bios:", StringComparison.Ordinal)) is > 0 and var typed) b.AppendLine($"    {typed} fans were seen in the BIOS and typed in");
                if (d.Channels.Count(c => c.Key.StartsWith("powered:", StringComparison.Ordinal)) is > 0 and var wired) b.AppendLine($"    {wired} fans were described as connected to power only");
                foreach (var a in d.Advice.Where(a => a.Tool != null)) b.AppendLine($"    suggested: {a.Tool.Name} by {a.Tool.Publisher}, {a.Tool.Url} ({a.Match}{(a.Running ? ", running" : a.Installed ? ", installed" : "")})");
            }
            return b.ToString();
        }
        /// What the person typed, names included. It is counted in the report and never copied into it.
        internal static bool Typed(Channel c) => c.Key.StartsWith("bios:", StringComparison.Ordinal) || c.Key.StartsWith("powered:", StringComparison.Ordinal);
        /// The line under a part of the list: for something that is not available it says that this is the reason.
        internal static string Why(Check c) => c.State == Support.Missing ? "Why unavailable? " + c.Text : c.Text;
        /// Writes the report to a file the person chose. Null when done, otherwise the reason.
        internal static string Save(string path, string text)
        {
            try { File.WriteAllText(path, text); return null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException) { return "The report could not be saved. " + e.Message; }
        }
        internal static string Make() { using var e = new Engine(only: true); for (int i = 0; i < 4; i++) { e.Sample(); Thread.Sleep(700); } return Text(e); }
    }
}
