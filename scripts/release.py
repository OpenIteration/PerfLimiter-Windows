#!/usr/bin/env python3
"""The website may only offer files that exist, belong to this release and were tested.

  release.py make v0.2.0-preview.3 RUN   after a release: reads it from GitHub, writes site/release.json and puts the
                                         version, links, checksums and test run into site/index.html
  release.py check                       site/index.html says the same as site/release.json. No network
  release.py route v0.2.0-preview.4      before a release: prints "preview" or "stable", or says why this tag may not be published
  release.py check --online              also: release, tag and test run on GitHub, and every file downloaded and counted

A checksum shows that a file is unchanged. It doesn't show who made it."""
import hashlib, json, os, re, sys, urllib.error, urllib.request
REPO = "OpenIteration/PerfLimiter-Windows"
HOME = os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."); ROOT = os.path.join(HOME, "site")
VERSION = r"\d+\.\d+\.\d+(?:-preview\.\d+)?"
PHYSICAL = r"^Physical PCs tested:[ \t]*(.*?)[ \t]*$"      # the one line in docs/TESTING.md that says it; a stable release needs a PC there
TESTED_PC = r"(?!(?:none|no|not|nothing|nobody|never|zero|untested)\b)\w[^,;:]*, Windows 1[01][^,;:]*, 20\d\d-\d\d-\d\d"      # one PC in that line: model, Windows version, date
PAGES = ("index.html", "gaming.html", "laptop.html")      # they say what kind of release is offered
def universal(version):
    """From 0.4.0 on, one installer serves both kinds of processor and there is a ZIP for each. Earlier releases keep the names they were published under."""
    return tuple(int(n) for n in version.split("-")[0].split(".")) >= (0, 4, 0)
def files_of(version):
    zips = f"PerfLimiter-Windows-{version}"
    if universal(version): return {"installer": "PerfLimiter-Setup.exe", "portable": zips + "-x64.zip", "portable-arm64": zips + "-arm64.zip"}
    return {"installer": zips + "-x64-Setup.exe", "portable": zips + "-x64.zip"}
def anchor(version): return "#results-for-" + version.replace(".", "")      # the heading "Results for <version>" in docs/TESTING.md, as GitHub links to it
def link(tag, name): return f"https://github.com/{REPO}/releases/download/{tag}/{name}"

def api(path):
    q = urllib.request.Request(f"https://api.github.com/repos/{REPO}/{path}", headers={"Accept": "application/vnd.github+json", "User-Agent": "release-check"})
    if os.environ.get("GITHUB_TOKEN"): q.add_header("Authorization", "Bearer " + os.environ["GITHUB_TOKEN"])
    with urllib.request.urlopen(q, timeout=30) as r: return json.load(r)

def physical(testing):
    """The PCs named in docs/TESTING.md, or None. Only one form counts, "2: model, Windows 11 24H2, 2027-01-31; model, …": there are too many ways to write "none"."""
    said = re.findall(PHYSICAL, testing, re.M); form = re.fullmatch(r"([1-9]\d?): (.+?)\.?", said[0]) if len(said) == 1 else None
    pcs = form.group(2).split("; ") if form else []
    return said[0] if form and len(pcs) == int(form.group(1)) and all(re.fullmatch(TESTED_PC, x, re.I | re.A) for x in pcs) else None

def unproven(words):
    """The sentences that say physical PCs are not tested, or that only virtual machines were."""
    return [x.strip() for x in re.split(r"(?<=[.!?])\s|\n", words) if re.search("physical", x, re.I) and re.search(r"\b(untested|not|never|no|none|only|still need)\b", x, re.I) or re.search(r"virtual machines (only|so far)", x, re.I)]

def unwritten(testing, version):
    """Why the part "Results for <version>" of docs/TESTING.md may not go out with a tag, or None. What is prepared in a comment is seen by nobody."""
    part = re.search(rf"^## Results for {re.escape(version)}\n(.*?)(?=^## |\Z)", re.sub("<!--.*?-->", "", testing, flags=re.S), re.M | re.S)
    if not part: return f"docs/TESTING.md has no part “Results for {version}”"
    if "to be filled in" in part.group(1): return f"the results for {version} in docs/TESTING.md still say “to be filled in”"
    return None if re.search(rf"query=branch%3Av{re.escape(version)}\)", part.group(1)) else f"the results for {version} in docs/TESTING.md don’t link to the run of the tag"

def route(tag, version, testing, notes):
    """"preview" for vX.Y.Z-preview.N, "stable" for vX.Y.Z, or SystemExit with the reason. Nothing else is a release."""
    if not re.fullmatch("v" + VERSION, tag, re.A): sys.exit(f"not published: {tag} is neither vX.Y.Z nor vX.Y.Z-preview.N")
    if tag != "v" + version: sys.exit(f"not published: the tag is {tag}, but Common.props builds {version}")
    if "-preview." in tag: return "preview"
    bad = []; untested = re.search(r"^## What is not tested\n(.*?)(?=^## |\Z)", re.sub(PHYSICAL, "", testing, flags=re.M), re.M | re.S)      # that line itself stands there too
    if not physical(testing): bad.append("docs/TESTING.md names no physical PC that was tested, in the form “1: model, Windows 11 24H2, 2027-01-31”")
    if not untested or re.search("physical", untested.group(1), re.I): bad.append("docs/TESTING.md still lists physical PCs as not tested")
    if re.search(r"unsigned preview|\bpreview \d|\bthis (is an? )?preview", notes, re.I): bad.append("RELEASE.md still calls this a preview")
    if old := unproven(notes): bad.append("RELEASE.md still says: " + old[0])
    if bad: sys.exit("no stable release: " + "; ".join(bad))
    return "stable"

def describe(tag, release, commit, run, testing=""):
    """The facts of one release, or SystemExit with what is wrong with it."""
    bad = []; version = tag[1:] if re.fullmatch("v" + VERSION, tag) else sys.exit("not a version tag: " + tag)
    if release.get("tag_name") != tag: bad.append("the release belongs to another tag")
    if release.get("draft"): bad.append("the release is a draft")
    if bool(release.get("prerelease")) != ("-preview" in version): bad.append("preview or not: tag and release disagree")
    if run.get("head_sha") != commit: bad.append("the tests ran on another commit")
    if run.get("conclusion") != "success": bad.append("the tests of this commit did not pass")
    files = []; assets = {a["name"]: a for a in release.get("assets", [])}
    for kind, name in files_of(version).items():
        a = assets.get(name)
        if not a or a.get("state", "uploaded") != "uploaded": bad.append("missing: " + name); continue
        if a.get("browser_download_url") != link(tag, name): bad.append("strange address: " + name)
        digest = (a.get("digest") or "").removeprefix("sha256:")
        if not re.fullmatch("[0-9a-f]{64}", digest): bad.append("no checksum: " + name)
        if name + ".sha256" not in assets: bad.append("missing: " + name + ".sha256")
        files.append({"kind": kind, "name": name, "url": link(tag, name), "size": a.get("size"), "sha256": digest})
    if bad: sys.exit("not fit for the website: " + "; ".join(bad))
    return {"product": "PerfLimiter for Windows", "repository": REPO, "version": version, "tag": tag, "commit": commit, "channel": "preview" if release["prerelease"] else "stable", "published": release["published_at"],
        "platform": "Windows 11, or on Intel and AMD also Windows 10 1903 and later" if universal(version) else "Windows 11, or Windows 10 1903 and later", "architecture": "x64 and ARM64" if universal(version) else "x64", "signed": False,
        "tests": {"run": run["id"], "commit": commit, "on": ["Windows 11 (virtual, Arm)" if universal(version) else "Windows 11 (virtual, Arm, through emulation)", "Windows Server 2025 (virtual)", "Windows Server 2022 (virtual)"], "not_on": (["physical PCs"] if "-preview" in version or not physical(testing) else []) + ["Windows 10"]}, "files": files}

def fill(html, d):
    old = re.search(r'id="pc-version">[^<]*<span>([^<]+)</span>', html)
    if not old: sys.exit("the page names no version")
    html = re.sub(r"actions/runs/\w+", f"actions/runs/{d['tests']['run']}", html.replace(old.group(1), d["version"]))
    html = re.sub(r"#results-for-[\w-]+", anchor(d["version"]), html)
    for f in d["files"]:
        html, n = re.subn("(/" + re.escape(f["name"]) + r'\.sha256">SHA-256</a></p>\s*<div class="checksum"><code>)[^<]*', lambda m: m.group(1) + f["sha256"], html)
        if n != 1: sys.exit("no place for the checksum of " + f["name"])
    return html

def wording(html, d):
    """What a page says about the kind of release must fit the one it offers. The names of versions don't count."""
    text = re.sub(r"<[^>]+>", " ", re.sub(VERSION, "", html)); preview = re.search(r"[^.\n]*\bpreview\b[^.\n]*", text, re.I)
    if d["channel"] == "preview": return [] if preview else ["the page doesn't say that this is a preview"]
    return (["the page still speaks of a preview: " + " ".join(preview.group().split())] if preview else []) + ["the page still says: " + " ".join(x.split()) for x in unproven(text)]

def problems(html, d):
    bad = wording(html, d); allowed = {f["url"] for f in d["files"]} | {f["url"] + ".sha256" for f in d["files"]}
    found = set(re.findall(r'https://github\.com/[^"\s]+/releases/(?:download|latest)[^"\s]*', html))
    bad += ["unknown download: " + x for x in sorted(found - allowed)] + ["not offered: " + f["url"] for f in d["files"] if f["url"] not in found]
    shown = re.findall(r'([^/"]+)\.sha256">SHA-256</a></p>\s*<div class="checksum"><code>([^<]*)', html)
    if sorted(shown) != sorted((f["name"], f["sha256"]) for f in d["files"]): bad.append("the checksums on the page are not those of the release")
    bad += ["other version on the page: " + v for v in sorted(set(re.findall(r"\d+\.\d+\.\d+-preview\.\d+", html)) - {d["version"]})]
    bad += ["results of another version: " + x for x in sorted(set(re.findall(r"#results-for-[\w-]+", html)) - {anchor(d["version"])})]
    if f"actions/runs/{d['tests']['run']}\"" not in html or len(set(re.findall(r"actions/runs/(\w+)", html))) != 1: bad.append("the page links to another test run")
    if d["tests"]["commit"] != d["commit"]: bad.append("the tests ran on another commit")
    if re.search("HASHSETUP|HASHZIP|RUNID", html): bad.append("a placeholder is left")
    return bad

def commit_of(tag):
    o = api("git/ref/tags/" + tag)["object"]
    return o["sha"] if o["type"] == "commit" else api("git/tags/" + o["sha"])["object"]["sha"]
def fetch(f):
    h = hashlib.sha256(); size = 0
    with urllib.request.urlopen(urllib.request.Request(f["url"], headers={"User-Agent": "release-check"}), timeout=60) as r:
        while part := r.read(1 << 20): h.update(part); size += len(part)
    with urllib.request.urlopen(urllib.request.Request(f["url"] + ".sha256", headers={"User-Agent": "release-check"}), timeout=60) as r: note = r.read(400).decode().split()[0].lower()
    return [] if (h.hexdigest(), size, note) == (f["sha256"], f["size"], f["sha256"]) else ["the published file is another one: " + f["name"]]

def text(*path): return open(os.path.join(HOME, *path), encoding="utf-8").read()
def guides(d): return [p + ": " + x for p in PAGES[1:] for x in wording(text("site", p), d)]
def built():
    """The version that Common.props gives the program."""
    p = text("Common.props"); prefix, suffix = (re.search(f"<{n}>([^<]*)</{n}>", p) for n in ("VersionPrefix", "VersionSuffix"))
    return prefix.group(1) + ("-" + suffix.group(1) if suffix and suffix.group(1) else "")

def main(a):
    if a[:1] == ["route"] and len(a) == 2:
        way = route(a[1], built(), text("docs", "TESTING.md"), text("RELEASE.md"))
        if why := unwritten(text("docs", "TESTING.md"), built()): sys.exit("not published: " + why)
        print(way); return
    page, facts = os.path.join(ROOT, "index.html"), os.path.join(ROOT, "release.json")
    if a[:1] == ["make"] and len(a) == 3:
        d = describe(a[1], api("releases/tags/" + a[1]), commit_of(a[1]), api("actions/runs/" + a[2]), text("docs", "TESTING.md")); html = fill(open(page, encoding="utf-8").read(), d)
        if bad := problems(html, d) + guides(d): sys.exit("\n".join(bad))
        open(facts, "w", encoding="utf-8").write(json.dumps(d, indent=1) + "\n"); open(page, "w", encoding="utf-8").write(html); print("site:", d["version"], d["commit"][:7]); return
    if a[:1] != ["check"]: sys.exit(__doc__)
    if not os.path.exists(facts): sys.exit("site/release.json is missing: run release.py make after the release")
    d = json.load(open(facts, encoding="utf-8")); bad = problems(open(page, encoding="utf-8").read(), d) + guides(d)
    if "--online" in a:
        now = describe(d["tag"], api("releases/tags/" + d["tag"]), commit_of(d["tag"]), api(f"actions/runs/{d['tests']['run']}"), text("docs", "TESTING.md"))
        if now != d: bad.append("GitHub says something else than site/release.json")
        for f in d["files"]: bad += fetch(f)
    print("\n".join(bad) if bad else f"release {d['version']}: page, links and checksums agree" + (", files downloaded and counted" if "--online" in a else "")); sys.exit(1 if bad else 0)
if __name__ == "__main__":
    try: main(sys.argv[1:])
    except (urllib.error.URLError, TimeoutError, KeyError) as e: sys.exit(f"could not check, so nothing goes online: {type(e).__name__} {e}")
