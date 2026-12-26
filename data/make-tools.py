#!/usr/bin/env python3
"""Writes data/tools.json, the reviewed list of official tools and known cooling controllers.
The app embeds it and the website uses a copy, so both give the same advice.

USB numbers: facts from the Linux kernel's hwmon drivers and liquidctl. No code of either is used here.
Links: publisher pages. A link shows that a tool exists, never that it fits a certain PC."""
import json, os, urllib.parse

CHECKED = "2026-12-22"
T = []
def tool(id, name, publisher, url, does, check, guide=None, run=(), kind="fan"):
    T.append(dict(id=id, name=name, publisher=publisher, url=url, guide=guide or "", does=does, check=check, run=list(run), kind=kind))

tool("asus-board", "Armoury Crate (Fan Xpert)", "ASUS", "https://www.asus.com/supportonly/armoury%20crate/helpdesk_download/", "Fan curves for the headers of many ASUS mainboards.",
     "Not every board generation has Fan Xpert. On older boards use the exact board’s support page, or Q-Fan in the UEFI setup.", "https://www.asus.com/support/faq/1050426/", ["ArmouryCrate", "ArmouryCrate.Service", "ArmouryCrate.UserSessionHelper"])
tool("asus-laptop", "Armoury Crate", "ASUS", "https://www.asus.com/supportonly/armoury%20crate/helpdesk_download/", "Operating modes, and on some ROG and TUF models a fan curve.",
     "A manual curve depends on the model and on whether it is plugged in.", "https://rog.asus.com/us/support/faq/1047107/", ["ArmouryCrate", "ArmouryCrate.Service", "ArmouryCrate.UserSessionHelper"])
tool("msi-board", "MSI Center (Cooling Wizard)", "MSI", "https://www.msi.com/Landing/MSI-Center", "Fan curves for the headers of supported MSI mainboards.",
     "Look for Cooling Wizard. If it isn’t there, use Hardware Monitor in the board’s UEFI setup.", "https://download.msi.com/manual/mb/MSICENTER.pdf#page=35", ["MSI.CentralServer", "MSI Center", "MSICenter"])
tool("gigabyte-board", "GIGABYTE Control Center", "GIGABYTE", "https://www.gigabyte.com/Consumer/Software/GIGABYTE-Control-Center", "FAN Control module for supported GIGABYTE and AORUS boards.",
     "Confirm that the FAN Control module is offered for this board. The UEFI setup has Smart Fan.", "", ["GigabyteControlCenter"])
tool("asrock-board", "ASRock A-Tuning", "ASRock", "https://www.asrock.com/support/index.asp", "FAN-Tastic Tuning on supported ASRock boards.",
     "Choose the exact board and open its Downloads. The UEFI setup has a hardware monitor page.", "", ["A-Tuning"])
tool("fan-control", "Fan Control", "Rémi Mercier (Rem0o)", "https://getfancontrol.com/", "Fan curves for many mainboards of different makers.",
     "Check your exact board first. Never run two programs that write to the same fans.", "https://getfancontrol.com/docs/", ["FanControl"])
tool("icue", "Corsair iCUE", "Corsair", "https://www.corsair.com/us/en/s/icue", "Fans, pumps and readings of supported Corsair controllers and power supplies.",
     "Check the exact cooler or controller. A lighting output alone cannot turn a fan faster.", "", ["iCUE", "Corsair.Service", "iCUEDevicePluginHost"])
tool("cam", "NZXT CAM", "NZXT", "https://nzxt.com/software/cam", "Fans and pump of supported NZXT controllers and Kraken coolers.",
     "Only fans plugged into that controller are managed there. A fan on the mainboard stays with the board.", "https://support.nzxt.com/hc/en-us/articles/1260800535090-NZXT-CAM-FAQ-General-Questions", ["NZXT CAM", "NZXT-CAM"])
tool("l-connect", "L-Connect 3", "LIAN LI", "https://lian-li.com/l-connect3/", "Speed of supported UNI FAN controllers.",
     "Match the controller family, and check whether the mainboard owns the speed at the moment.", "", ["L-Connect 3", "L-Connect-Service"])
tool("aquasuite", "aquasuite", "Aqua Computer", "https://aquacomputer.de/software.html", "Fans, pumps, flow and temperatures of Aqua Computer devices.",
     "Some features depend on the device and on a license.", "", ["aquasuite", "AquaComputerService"])
tool("legion", "Legion Space", "Lenovo", "https://support.lenovo.com/us/en/solutions/ht517560-legion-space", "Thermal Mode on supported Legion laptops.",
     "Some models use another Lenovo package. Follow Lenovo’s guidance for your exact model.", "", ["LegionSpace"])
tool("alienware", "Alienware Command Center", "Dell", "https://www.dell.com/support/home/en-us?app=drivers", "Thermal features of supported Alienware and Dell gaming PCs.",
     "Choose your exact model under Drivers & Downloads and confirm the thermal features in its guide.", "", ["AWCC", "AWCC.Service"])
tool("omen", "OMEN Gaming Hub", "HP", "https://www.omen.com/us/en/omen-gaming-hub.html", "Performance Control on supported OMEN and Victus PCs.",
     "Some models only have presets and no fan curve of their own.", "", ["OmenCommandCenterBackground", "HP.OMEN.OmenCommandCenter", "OMEN Gaming Hub"])
tool("predator", "PredatorSense", "Acer", "https://www.acer.com/us-en/support/drivers-and-manuals", "Fan modes on supported Predator notebooks.",
     "Choose the exact model on Acer’s support page and use the utility listed there.", "", ["PredatorSense", "PSSvc"])
tool("nvidia", "NVIDIA app", "NVIDIA", "https://www.nvidia.com/en-us/software/nvidia-app/", "Performance panel for supported GeForce cards.",
     "A control that is missing there can be a restriction of the card.", "https://www.nvidia.com/en-us/geforce/news/gfecnt/202411/nvidia-app-download-and-features/", ["NVIDIA app"], "gpu")
tool("afterburner", "MSI Afterburner", "MSI", "https://www.msi.com/Landing/afterburner/graphics-cards", "Fan curves for many desktop graphics cards of any maker.",
     "For a fan curve only: leave voltage and clocks alone, and don’t run it next to another tuning tool.", "", ["MSIAfterburner"], "gpu-fan")
tool("adrenalin", "AMD Software: Adrenalin Edition", "AMD", "https://www.amd.com/en/support/download/drivers.html", "Fan Tuning and Power Tuning for supported Radeon cards.",
     "Check Fan Tuning and Power Tuning separately under Performance. Laptops may leave both to their maker.", "https://www.amd.com/en/resources/support-articles/faqs/DH3-020.html", ["RadeonSoftware"], "gpu")
tool("intel", "Intel Graphics Software", "Intel", "https://www.intel.com/content/www/us/en/products/details/discrete-gpus/arc/software/graphics-software.html", "Controls that supported Intel Arc cards expose.",
     "Integrated graphics have no fan of their own.", "", ["IntelGraphicsSoftware"], "gpu")
tool("hwinfo", "HWiNFO", "REALiX", "https://www.hwinfo.com/download/", "Shows many more sensors. It reads only.",
     "Look at the sensor’s name and unit. It can’t add a missing wire or sensor.", "", ["HWiNFO64", "HWiNFO32"], "sensor")
tool("lhm", "Libre Hardware Monitor", "Libre Hardware Monitor project", "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases", "Shows mainboard sensors, open source.",
     "Some sensors need its driver. Keep the security features of Windows on.", "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor", ["LibreHardwareMonitor"], "sensor")

# Further facts per tool, taken only from the texts here and the app's own matching. Empty means: not known.
EVIDENCE = "Publisher page. Not tried on a PC by this project."
FACTS = {   # id: models, operations, Windows or driver needs, conflicts, maker support page
    "asus-board": ("Many ASUS mainboards; not every board generation", ["fan curves"], "", "", "https://www.asus.com/support/"),
    "asus-laptop": ("Some ASUS ROG and TUF laptops", ["operating modes", "fan curve on some models"], "", "", ""),
    "msi-board": ("Supported MSI mainboards", ["fan curves"], "", "", "https://www.msi.com/support"),
    "gigabyte-board": ("Supported GIGABYTE and AORUS mainboards", ["fan curves"], "", "", "https://www.gigabyte.com/Support"),
    "asrock-board": ("Supported ASRock mainboards", ["fan curves"], "", "", "https://www.asrock.com/support/index.asp"),
    "fan-control": ("Many mainboards of different makers", ["fan curves"], "", "Another program that writes to the same fans", ""),
    "icue": ("Supported Corsair controllers, coolers and power supplies", ["fan speed", "pump speed", "readings"], "", "", ""),
    "cam": ("Supported NZXT controllers and Kraken coolers", ["fan speed", "pump speed"], "", "", ""),
    "l-connect": ("Supported LIAN LI UNI FAN controllers", ["fan speed"], "", "The mainboard, while it owns the speed", ""),
    "aquasuite": ("Aqua Computer devices", ["fan speed", "pump speed", "readings"], "Some features depend on a license", "", ""),
    "legion": ("Supported Lenovo Legion laptops", ["thermal modes"], "", "", ""),
    "alienware": ("Supported Alienware and Dell gaming PCs", ["thermal modes"], "", "", ""),
    "omen": ("Supported HP OMEN and Victus PCs", ["performance modes"], "", "", ""),
    "predator": ("Supported Acer Predator notebooks", ["fan modes"], "", "", ""),
    "nvidia": ("Supported GeForce cards", ["power and performance settings"], "", "", ""),
    "afterburner": ("Many desktop graphics cards of any maker", ["graphics fan curves"], "", "Another graphics tuning tool", ""),
    "adrenalin": ("Supported Radeon cards", ["fan tuning", "power tuning"], "", "", ""),
    "intel": ("Supported Intel Arc cards", ["controls the card exposes"], "", "", ""),
    "hwinfo": ("", ["read only"], "", "", ""),
    "lhm": ("", ["read only"], "Its driver, for some sensors", "", ""),
}
assert set(FACTS) == {t["id"] for t in T}
for t in T:
    models, operations, needs, conflicts, support = FACTS[t["id"]]
    t.update(models=models, operations=operations, needs=needs, conflicts=conflicts, support=support, evidence=EVIDENCE, checked=CHECKED)

C = []
# A device may carry its USB revision ("rev", four digits) and HID usage ("usage", "page:usage") as third and fourth value.
# None is verified yet, so none is given: then the USB numbers alone decide.
def usb(tool, kind, vendor, items):
    for pid, name, *more in items: C.append(dict(usb=f"{vendor}:{pid}", name=name, kind=kind, tool=tool, rev=more[0] if more else "", usage=more[1] if len(more) > 1 else "", checked=CHECKED))
usb("icue", "fans", "1b1c", [("0c10", "Corsair Commander PRO"), ("0c1c", "Corsair Commander CORE"), ("0c2a", "Corsair Commander CORE XT"), ("0c32", "Corsair Commander ST"), ("1d00", "Corsair Obsidian 1000D fan controller")])
usb("icue", "cooler", "1b1c", [("0c18", "Corsair H100i Platinum"), ("0c19", "Corsair H100i Platinum SE"), ("0c17", "Corsair H115i Platinum"), ("0c29", "Corsair H60i Pro XT"), ("0c20", "Corsair H100i Pro XT"), ("0c21", "Corsair H115i Pro XT"), ("0c22", "Corsair H150i Pro XT"),
    ("0c35", "Corsair iCUE H100i Elite RGB"), ("0c36", "Corsair iCUE H115i Elite RGB"), ("0c37", "Corsair iCUE H150i Elite RGB"), ("0c40", "Corsair iCUE H100i Elite RGB"), ("0c41", "Corsair iCUE H150i Elite RGB"),
    ("0c02", "Corsair H80i GT"), ("0c03", "Corsair H100i GTX"), ("0c07", "Corsair H110i GTX"), ("0c08", "Corsair H80i v2"), ("0c09", "Corsair H100i v2"), ("0c0a", "Corsair H115i")])
usb("icue", "lighting", "1b1c", [("0c0b", "Corsair Lighting Node PRO"), ("0c1a", "Corsair Lighting Node CORE")])
usb("icue", "psu", "1b1c", [("1c03", "Corsair HX550i"), ("1c04", "Corsair HX650i"), ("1c05", "Corsair HX750i"), ("1c06", "Corsair HX850i"), ("1c07", "Corsair HX1000i"), ("1c08", "Corsair HX1200i"), ("1c09", "Corsair RM550i"), ("1c0a", "Corsair RM650i"), ("1c0b", "Corsair RM750i"),
    ("1c0c", "Corsair RM850i"), ("1c0d", "Corsair RM1000i"), ("1c1e", "Corsair HX1000i"), ("1c1f", "Corsair HX1500i"), ("1c23", "Corsair HX1200i"), ("1c27", "Corsair HX1200i")])
usb("cam", "fans", "1e71", [("1714", "NZXT Smart Device"), ("1711", "NZXT Grid+ V3"), ("2006", "NZXT Smart Device V2"), ("200d", "NZXT Smart Device V2"), ("200f", "NZXT Smart Device V2"), ("2015", "NZXT H1 V2"),
    ("2009", "NZXT RGB & Fan Controller"), ("200e", "NZXT RGB & Fan Controller"), ("2010", "NZXT RGB & Fan Controller"), ("2011", "NZXT RGB & Fan Controller"), ("2019", "NZXT RGB & Fan Controller"), ("201f", "NZXT RGB & Fan Controller"), ("2020", "NZXT RGB & Fan Controller")])
usb("cam", "cooler", "1e71", [("170e", "NZXT Kraken X (X42 to X72)"), ("1715", "NZXT Kraken M22"), ("2007", "NZXT Kraken X (X53 to X73)"), ("2014", "NZXT Kraken X (X53 to X73)"), ("3008", "NZXT Kraken Z"), ("300e", "NZXT Kraken (2023)"), ("300c", "NZXT Kraken Elite (2023)"), ("3012", "NZXT Kraken Elite (2024)")])
usb("cam", "lighting", "1e71", [("2001", "NZXT HUE 2"), ("2002", "NZXT HUE 2 Ambient"), ("2012", "NZXT RGB Controller"), ("2021", "NZXT RGB Controller")])
usb("aquasuite", "fans", "0c70", [("f001", "Aqua Computer aquaero"), ("f00d", "Aqua Computer QUADRO"), ("f011", "Aqua Computer OCTO"), ("f0bd", "Aqua Computer poweradjust 3")])
usb("aquasuite", "cooler", "0c70", [("f00e", "Aqua Computer D5 NEXT pump"), ("f00b", "Aqua Computer aquastream ULTIMATE pump"), ("f0b6", "Aqua Computer aquastream XT pump")])
usb("aquasuite", "sensor", "0c70", [("f012", "Aqua Computer high flow NEXT"), ("f003", "Aqua Computer high flow"), ("f014", "Aqua Computer LEAKSHIELD"), ("f015", "Aqua Computer AMPINEL")])
usb("aquasuite", "lighting", "0c70", [("f00a", "Aqua Computer farbwerk"), ("f010", "Aqua Computer farbwerk 360")])

hosts = sorted({urllib.parse.urlparse(u).hostname for t in T for u in (t["url"], t["guide"], t["support"]) if u})
assert all(u.startswith("https://") for t in T for u in (t["url"], t["guide"], t["support"]) if u) and len({t["id"] for t in T}) == len(T) and len({c["usb"] for c in C}) == len(C) and {c["tool"] for c in C} <= {t["id"] for t in T}
here = os.path.dirname(os.path.abspath(__file__)); rows = lambda l: "[\n" + ",\n".join("  " + json.dumps(x, ensure_ascii=False) for x in l) + "\n]"
text = '{"checked": "%s",\n"hosts": %s,\n"tools": %s,\n"controllers": %s}\n' % (CHECKED, json.dumps(hosts), rows(T), rows(C)); json.loads(text)
open(os.path.join(here, "tools.json"), "w", encoding="utf-8").write(text); print(len(T), "tools,", len(C), "controllers,", len(hosts), "hosts")
