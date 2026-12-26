#!/usr/bin/env python3
"""Writes "Find my cooling options" into site/index.html from data/tools.json, the list the app embeds too."""
import html, json, os, re, sys, urllib.parse
root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
tools = {t["id"]: t for t in json.load(open(os.path.join(root, "data", "tools.json"), encoding="utf-8"))["tools"]}
checked = json.load(open(os.path.join(root, "data", "tools.json"), encoding="utf-8"))["checked"]
# What a visitor picks. A pair is (what they have, tool); a triple without a tool is (what they have, title, text).
GROUPS = [
    ("board", "Mainboard", [("ASUS", "asus-board"), ("MSI", "msi-board"), ("GIGABYTE or AORUS", "gigabyte-board"), ("ASRock", "asrock-board"), ("Another maker", "fan-control"),
        ("Any mainboard", "UEFI setup", "Most boards have a page for fan curves in their setup, often called Q-Fan, Smart Fan or Hardware Monitor. It works without any program. Your board’s manual says how to open it.")]),
    ("laptop", "Laptop", [("ASUS ROG or TUF", "asus-laptop"), ("Lenovo Legion", "legion"), ("Alienware or Dell G", "alienware"), ("HP OMEN or Victus", "omen"), ("Acer Predator", "predator"),
        ("Another laptop", "Your maker’s support page", "Look up your exact model there. Many laptops offer only modes such as quiet or cool, or nothing at all. Tools for desktop boards rarely fit.")]),
    ("controller", "Fan controller", [("Corsair", "icue"), ("NZXT", "cam"), ("LIAN LI", "l-connect"), ("Aqua Computer", "aquasuite"),
        ("A lighting hub", "No speed control", "A hub for lighting only changes colors. The fans get their speed from the plug they are connected to.")]),
    ("gpu", "Graphics card", [("NVIDIA GeForce", "nvidia"), ("AMD Radeon", "adrenalin"), ("Intel Arc", "intel"), ("Fan curve, desktop card", "afterburner"),
        ("In a laptop", "Your laptop maker’s tool", "Graphics and processor often share their fans. Start with the tool of the laptop’s maker.")]),
    ("wiring", "Power cable only", [("A fan on a power cable", "Software can’t reach it", "A fan that only gets power from the power supply always runs at one speed. For control, it has to be plugged into a fan header or a controller. Check first how much current that plug can deliver, and switch the PC off before you change a cable."),
        ("Several fans on one splitter", "One speed for all", "They share one control signal, and usually only one of them reports its speed.")]),
    ("sensors", "Sensors", [("Many sensors, read only", "hwinfo"), ("Open source", "lhm")]),
]
e = html.escape
def card(c):
    if len(c) == 3: return f'<li><p class="have">{e(c[0])}</p><h4>{e(c[1])}</h4><p>{e(c[2])}</p></li>'
    t = tools[c[1]]; host = urllib.parse.urlparse(t["url"]).hostname.removeprefix("www.")
    more = f' <a href="{e(t["guide"])}" rel="noopener" aria-label="Instructions for {e(t["name"])}">Instructions</a>' if t["guide"] else ""
    return (f'<li><p class="have">{e(c[0])}</p><h4>{e(t["name"])}</h4><p>{e(t["does"])} {e(t["check"])}</p>'
            f'<p class="go"><a href="{e(t["url"])}" rel="noopener" aria-label="Official page of {e(t["name"])}">Official page</a>{more}<span>{e(t["publisher"])} · {e(host)}</span></p></li>')
out = ['<section class="find wrap" id="cooling" aria-labelledby="cooling-h">',
       '  <div class="find-intro"><div><p class="kicker">Example list</p><h2 id="cooling-h">Find my cooling options.</h2></div><p>Pick what you have. This list knows nothing about your PC and checks nothing on it. In the app, <strong>Cooling &amp; power</strong> looks at your real hardware.</p></div>',
       '  <div class="seg-btn find-pick" role="group" aria-label="What do you want to control?" hidden>' + "".join(f'<button type="button" data-find="{k}" aria-pressed="false">{e(n)}</button>' for k, n, _ in GROUPS) + '</div>']
for k, n, cards in GROUPS: out += [f'  <div class="find-group" data-group="{k}"><h3>{e(n)}</h3><ul>', *("    " + card(c) for c in cards), '  </ul></div>']
out += [f'  <p class="find-note">Official pages, checked on {checked}. A tool here may still not fit your exact model. Use only one program at a time for the same fans. <a href="https://github.com/OpenIteration/PerfLimiter-Windows/blob/main/docs/COMPATIBILITY.md">View compatibility</a></p>', '</section>']
missing = set(tools) - {c[1] for _, _, g in GROUPS for c in g if len(c) == 2}
if missing: sys.exit("not on the page: " + ", ".join(missing))
p = os.path.join(root, "site", "index.html"); s = open(p, encoding="utf-8").read(); a, b = "<!-- cooling: written by data/make-site.py -->\n", "<!-- /cooling -->\n"
if a not in s: s = s.replace('<section class="shots wrap"', a + b + '<section class="shots wrap"', 1)
new = s[:s.index(a) + len(a)] + "\n".join(out) + "\n" + s[s.index(b):]
if "--check" in sys.argv: sys.exit(0 if new == open(p, encoding="utf-8").read() else "site/index.html is older than data/tools.json: run data/make-site.py")
open(p, "w", encoding="utf-8").write(new); print(sum(len(g) for _, _, g in GROUPS), "options")
