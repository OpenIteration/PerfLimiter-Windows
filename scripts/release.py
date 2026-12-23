#!/usr/bin/env python3
"""The website may only offer files that exist, belong to this release and were tested.

  release.py make v0.2.0-preview.3 RUN   after a release: reads it from GitHub, writes site/release.json and puts the
                                         version, links, checksums and test run into site/index.html
  release.py check                       site/index.html says the same as site/release.json. No network
  release.py check --online              also: release, tag and test run on GitHub, and every file downloaded and counted

A checksum shows that a file is unchanged. It doesn't show who made it."""
import hashlib, json, os, re, sys, urllib.error, urllib.request
REPO = "OpenIteration/PerfLimiter-Windows"
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "site")
VERSION = r"\d+\.\d+\.\d+(?:-preview\.\d+)?"
def files_of(version): return {"installer": f"PerfLimiter-Windows-{version}-x64-Setup.exe", "portable": f"PerfLimiter-Windows-{version}-x64.zip"}
def link(tag, name): return f"https://github.com/{REPO}/releases/download/{tag}/{name}"

def api(path):
    q = urllib.request.Request(f"https://api.github.com/repos/{REPO}/{path}", headers={"Accept": "application/vnd.github+json", "User-Agent": "release-check"})
    if os.environ.get("GITHUB_TOKEN"): q.add_header("Authorization", "Bearer " + os.environ["GITHUB_TOKEN"])
    with urllib.request.urlopen(q, timeout=30) as r: return json.load(r)

def describe(tag, release, commit, run):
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
        "platform": "Windows 11, or Windows 10 1903 and later", "architecture": "x64", "signed": False,
        "tests": {"run": run["id"], "commit": commit, "on": ["Windows 11 (virtual, Arm, through emulation)", "Windows Server 2025 (virtual)", "Windows Server 2022 (virtual)"], "not_on": ["physical PCs", "Windows 10"]}, "files": files}

def fill(html, d):
    old = re.search(r'id="pc-version">[^<]*<span>([^<]+)</span>', html)
    if not old: sys.exit("the page names no version")
    html = re.sub(r"actions/runs/\w+", f"actions/runs/{d['tests']['run']}", html.replace(old.group(1), d["version"]))
    for f in d["files"]:
        html, n = re.subn(r'(\.' + re.escape(f["name"].rsplit(".", 1)[1]) + r'\.sha256">SHA-256</a></p>\s*<div class="checksum"><code>)[^<]*', lambda m: m.group(1) + f["sha256"], html)
        if n != 1: sys.exit("no place for the checksum of " + f["name"])
    return html

def problems(html, d):
    bad = []; allowed = {f["url"] for f in d["files"]} | {f["url"] + ".sha256" for f in d["files"]}
    found = set(re.findall(r'https://github\.com/[^"\s]+/releases/(?:download|latest)[^"\s]*', html))
    bad += ["unknown download: " + x for x in sorted(found - allowed)] + ["not offered: " + f["url"] for f in d["files"] if f["url"] not in found]
    shown = re.findall(r'([^/"]+)\.sha256">SHA-256</a></p>\s*<div class="checksum"><code>([^<]*)', html)
    if sorted(shown) != sorted((f["name"], f["sha256"]) for f in d["files"]): bad.append("the checksums on the page are not those of the release")
    bad += ["other version on the page: " + v for v in sorted(set(re.findall(r"\d+\.\d+\.\d+-preview\.\d+", html)) - {d["version"]})]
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

def main(a):
    page, facts = os.path.join(ROOT, "index.html"), os.path.join(ROOT, "release.json")
    if a[:1] == ["make"] and len(a) == 3:
        d = describe(a[1], api("releases/tags/" + a[1]), commit_of(a[1]), api("actions/runs/" + a[2])); html = fill(open(page, encoding="utf-8").read(), d)
        if bad := problems(html, d): sys.exit("\n".join(bad))
        open(facts, "w", encoding="utf-8").write(json.dumps(d, indent=1) + "\n"); open(page, "w", encoding="utf-8").write(html); print("site:", d["version"], d["commit"][:7]); return
    if a[:1] != ["check"]: sys.exit(__doc__)
    if not os.path.exists(facts): sys.exit("site/release.json is missing: run release.py make after the release")
    d = json.load(open(facts, encoding="utf-8")); bad = problems(open(page, encoding="utf-8").read(), d)
    if "--online" in a:
        now = describe(d["tag"], api("releases/tags/" + d["tag"]), commit_of(d["tag"]), api(f"actions/runs/{d['tests']['run']}"))
        if now != d: bad.append("GitHub says something else than site/release.json")
        for f in d["files"]: bad += fetch(f)
    print("\n".join(bad) if bad else f"release {d['version']}: page, links and checksums agree" + (", files downloaded and counted" if "--online" in a else "")); sys.exit(1 if bad else 0)
if __name__ == "__main__":
    try: main(sys.argv[1:])
    except (urllib.error.URLError, TimeoutError, KeyError) as e: sys.exit(f"could not check, so nothing goes online: {type(e).__name__} {e}")
