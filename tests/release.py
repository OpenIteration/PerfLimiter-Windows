"""Tests of scripts/release.py and of the publishing step in windows.yml, with made-up releases. No network."""
import copy, hashlib, importlib.util, os, re, subprocess, tempfile
here = os.path.dirname(os.path.abspath(__file__)); spec = importlib.util.spec_from_file_location("release", os.path.join(here, "..", "scripts", "release.py")); r = importlib.util.module_from_spec(spec); spec.loader.exec_module(r)
passed = failed = 0
def ok(yes, name):
    global passed, failed
    if yes: passed += 1
    else: failed += 1; print("  FAIL", name)
def refused(*a):
    try: r.describe(*a); return None
    except SystemExit as e: return str(e)
# The page is of one kind: with the file names up to 0.3, or with those from 0.4.0 on. A made-up release of the same kind has to fit into it.
html = open(os.path.join(here, "..", "site", "index.html"), encoding="utf-8").read(); offered = re.search(r'id="pc-version">[^<]*<span>([^<]+)</span>', html).group(1)
FINAL = "9.8.7" if r.universal(offered) else "0.3.7"; TAG, SHA = f"v{FINAL}-preview.6", "a" * 40; V = TAG[1:]
def asset(n, d="b"): return {"name": n, "size": 10, "digest": "sha256:" + d * 64, "browser_download_url": r.link(TAG, n)}
def made(tag):
    names = list(r.files_of(tag[1:]).values())
    def one(n, d="b"): return {**asset(n, d), "browser_download_url": r.link(tag, n)}
    return {"tag_name": tag, "draft": False, "prerelease": "-preview" in tag, "published_at": "2026-01-01T00:00:00Z", "assets": [one(n, "bcd"[i]) for i, n in enumerate(names)] + [one(n + ".sha256") for n in names]}
REL = made(TAG); RUN = {"id": 77, "head_sha": SHA, "conclusion": "success"}
d = r.describe(TAG, REL, SHA, RUN); ok(d["channel"] == "preview" and not d["signed"], "a good release is described")
# Two kinds of names. A release up to 0.3 can still be described, and one kind never passes for the other.
old, new = r.describe("v0.3.0-preview.1", made("v0.3.0-preview.1"), SHA, RUN), r.describe("v0.4.0-preview.1", made("v0.4.0-preview.1"), SHA, RUN)
ok([(f["kind"], f["name"]) for f in old["files"]] == [("installer", "PerfLimiter-Windows-0.3.0-preview.1-x64-Setup.exe"), ("portable", "PerfLimiter-Windows-0.3.0-preview.1-x64.zip")] and old["architecture"] == "x64", "0.3.0-preview.1 is described with its own names")
ok([(f["kind"], f["name"]) for f in new["files"]] == [("installer", "PerfLimiter-Setup.exe"), ("portable", "PerfLimiter-Windows-0.4.0-preview.1-x64.zip"), ("portable-arm64", "PerfLimiter-Windows-0.4.0-preview.1-arm64.zip")] and new["architecture"] == "x64 and ARM64", "0.4.0-preview.1 has one installer and two ZIPs")
ok([r.universal(v) for v in ("0.2.0-preview.3", "0.3.0-preview.1", "0.3.12", "0.4.0-preview.1", "0.4.0", "0.10.0", "1.0.0")] == [False] * 3 + [True] * 4, "the names change with 0.4.0")
ok(old["platform"] == "Windows 11, or Windows 10 1903 and later" and new["platform"] == "Windows 11, or on Intel and AMD also Windows 10 1903 and later", "from 0.4.0 on, Windows 10 is named for Intel and AMD only; earlier records stay as they are")
for t, gone in [("v0.4.0-preview.1", n) for n in r.files_of("0.4.0-preview.1").values()] + [("v0.3.0-preview.1", n) for n in r.files_of("0.3.0-preview.1").values()]:
    for n in (gone, gone + ".sha256"):
        x = made(t); x["assets"] = [a for a in x["assets"] if a["name"] != n]; got = refused(t, x, SHA, RUN); ok(got and "missing: " + n in got, f"{t} is refused without {n} ({got})")
def broken(word, change, sha=SHA, run=RUN, tag=TAG):
    x = copy.deepcopy(REL); change(x); got = refused(tag, x, sha, run); ok(got and word in got, f"refused: {word} ({got})")
none = lambda x: None
broken("draft", lambda x: x.update(draft=True)); broken("missing", lambda x: x["assets"].pop(1)); broken(".sha256", lambda x: x["assets"].pop()); broken("no checksum", lambda x: x["assets"][0].update(digest=None)); broken("strange address", lambda x: x["assets"][0].update(browser_download_url="https://github.com/OpenIteration/PerfLimiter/releases/download/v2.4.1/PerfLimiter-2.4.1.dmg"))
broken("disagree", lambda x: x.update(prerelease=False)); broken("another tag", lambda x: x.update(tag_name="v1.0.0")); broken("another commit", none, run={**RUN, "head_sha": "d" * 40}); broken("did not pass", none, run={**RUN, "conclusion": "failure"}); broken("not a version", none, tag="latest")
page = r.fill(html, d); ok(r.problems(page, d) == [], "the real page takes the facts of a release: " + str(r.problems(page, d)))
for name, bad in {"a stale checksum": page.replace("b" * 64, "e" * 64), "swapped checksums": page.replace("b" * 64, "X").replace("c" * 64, "b" * 64).replace("X", "c" * 64), "a left placeholder": page.replace("b" * 64, "HASHSETUP"), "another version": page.replace("</main>", "0.1.0-preview.1</main>"), "another repository": page.replace("PerfLimiter-Windows/releases/download", "PerfLimiter/releases/download", 1), "a “latest” link": page.replace("</main>", '<a href="https://github.com/OpenIteration/PerfLimiter/releases/latest"></a></main>'), "another test run": page.replace("actions/runs/77", "actions/runs/78")}.items(): ok(bad != page and r.problems(bad, d), "found: " + name)
# The link to the results names the version without its dots, so it has to be changed and checked by itself.
def linked(x, v): return x.replace("</main>", f'<a href="https://github.com/{r.REPO}/blob/main/docs/TESTING.md{r.anchor(v)}"></a></main>')
ok(r.anchor("0.4.0-preview.1") == "#results-for-040-preview1" and r.anchor("0.4.0") == "#results-for-040", "the link to the results is written as GitHub writes it")
moved = r.fill(linked(html, offered), d); ok(r.anchor(V) in moved and r.anchor(offered) not in moved and r.problems(moved, d) == [], "a new release links to its own results")
ok(any("results of another version" in x for x in r.problems(linked(page, "0.4.0-preview.1"), d)), "found: a link to the results of another version")
# The compatibility list has a row for every model of the list, so that a new model can't slip in as tested.
import json
listed = json.load(open(os.path.join(here, "..", "data", "tools.json"), encoding="utf-8"))["controllers"]; matrix = open(os.path.join(here, "..", "docs", "COMPATIBILITY.md"), encoding="utf-8").read()
missing = [c["usb"] for c in listed if f'| {c["usb"]} |' not in matrix]; ok(listed and not missing, "every model has its own row: " + ", ".join(missing))
# Preview or stable. A tag has one of two forms, and a stable one needs a physical PC in docs/TESTING.md.
def way(tag, version, testing, notes="Notes."):
    try: return r.route(tag, version, testing, notes)
    except SystemExit as e: return str(e)
def tested(line, rest="Windows 10, sleep."): return f"# Tests\n\n{line}\n\n## What is not tested\n\n{rest}\n\n## The website\n\nA physical PC is not mentioned here.\n"
PC = "Example Desktop 5, Windows 11 24H2, 2027-01-31"; no, yes = tested("Physical PCs tested: none.", "Physical PCs, Windows 10."), tested("Physical PCs tested: 1: " + PC + ".")
ok(way("v1.2.0-preview.4", "1.2.0-preview.4", no) == "preview" and way("v1.2.0-preview.12", "1.2.0-preview.12", yes) == "preview", "a preview tag is a preview, whatever was tested")
ok(way("v1.2.0", "1.2.0", yes) == "stable", "a stable tag is stable once a physical PC was tested")
ok(way("v1.2.0", "1.2.0", tested("", f"Physical PCs tested: 1: {PC}.\n\nWindows 10.")) == "stable" and "still lists" in way("v1.2.0", "1.2.0", tested("", f"Physical PCs tested: 1: {PC}.\n\nPhysical laptops.")), "the line may stand in the list of what is not tested, as it does")
for t in ["1.2.0", "v1.2", "v1.2.0-rc1", "v1.2.0-preview", "v1.2.0-preview.4.1", "v1.2.0-Preview.4", "v1.2.0+5", "v1.2.0\n", "v1.2.0 ", "v١.2.0", "latest", ""]: ok("is neither" in way(t, t[1:], yes), f"no release: {t!r}")
ok("Common.props" in way("v1.2.0", "1.2.0-preview.4", yes) and "Common.props" in way("v1.2.0-preview.5", "1.2.0-preview.4", yes), "a tag for another version than the program is refused")
for line in ["", "Physical PCs tested: none.", "Physical PCs tested: None yet", "Physical PCs tested:", "Physical PCs tested: –", "Physical PCs tested: not yet", "Physical PCs tested: 0", "Physical PCs tested: pending", "Physical PCs tested: a laptop\nPhysical PCs tested: none.", f"Physical PCs tested: 1: {PC}\nPhysical PCs tested: none."] + ["Physical PCs tested: " + x for x in ["**none**.", "- none", "(none)", "zero", "nobody has tried one", "still none", "never", "a laptop", f"0: {PC}", f"2: {PC}", "1: none", f"1: {PC}; {PC}", "1: none, Windows 11, 2027-01-31", "1: Example Desktop 5, Windows 11", PC]]: ok("names no physical PC" in way("v1.2.0", "1.2.0", tested(line)), f"no stable release with {line!r}")
ok("still lists" in way("v1.2.0", "1.2.0", tested(f"Physical PCs tested: 1: {PC}.", "Physical laptops.")) and "still lists" in way("v1.2.0", "1.2.0", f"Physical PCs tested: 1: {PC}.\n"), "nor while the list of what is not tested names them, or is missing")
ok("RELEASE.md" in way("v1.2.0", "1.2.0", yes, "**This is an unsigned preview.**"), "nor with the notes of a preview")
ok(way("v1.2.0", "1.2.0", tested(f"Physical PCs tested: 2: {PC}; Example Laptop, Windows 10 22H2, 2027-02-01.")) == "stable", "two PCs are named the same way")
for old in ["Preview 3 makes putting your settings back more reliable.", "Windows 10 and physical PCs are untested.", "It was not tried on a physical PC.", "Tested on virtual machines only."]: ok("RELEASE.md" in way("v1.2.0", "1.2.0", yes, "This release is unsigned.\n" + old), "no stable release with these notes: " + old)
ok(way("v1.2.0", "1.2.0", yes, "**New since 0.2.0-preview.4**\nThis release is unsigned. It was tested on one physical PC.") == "stable", "notes may name an earlier preview and a tested PC")
# What a tag points to has to be written: no empty places, and a link to the run of that tag.
def part(body, version="1.2.0-preview.4"): return f"# Tests\n\n## Results for {version}\n\n{body}\n\n## What is not tested\n\nto be filled in\n"
LINK = "[The run](https://github.com/someone/something/actions/workflows/windows.yml?query=branch%3Av1.2.0-preview.4)"; EMPTY = "| Checks | to be filled in after the run |"
ok(r.unwritten(part(LINK + "\n\n<!-- later:\n" + EMPTY + "\n-->"), "1.2.0-preview.4") is None, "results that link to the run of the tag may go out, with a table prepared in a comment")
for body, version, word in [(LINK + "\n\n" + EMPTY, "1.2.0-preview.4", "still say"), ("| Checks | 900 |", "1.2.0-preview.4", "don’t link"), (LINK, "1.2.0-preview.40", "don’t link"), (LINK, "1.2.0-preview.5", "has no part")]:
    ok(word in (r.unwritten(part(body, version if word != "has no part" else "1.2.0-preview.4"), version) or ""), f"no tag while the results {word} ({version})")
def asked(tag, papers):
    """What the command "route" says to a tag, with made-up documents in place of the real ones."""
    real, r.text = r.text, lambda *path: papers[path[-1]]
    try: r.main(["route", tag]); return "let through"
    except SystemExit as e: return str(e)
    finally: r.text = real
got = asked("v1.2.0-preview.4", {"Common.props": "<VersionPrefix>1.2.0</VersionPrefix><VersionSuffix>preview.4</VersionSuffix>", "TESTING.md": part(LINK + "\n\n" + EMPTY), "RELEASE.md": "Notes."})
ok("still say" in got, f"the command that the workflow runs refuses such a tag, too ({got})")
def words(*path): return open(os.path.join(here, "..", *path), encoding="utf-8").read()
now, notes, version = words("docs", "TESTING.md"), words("RELEASE.md"), r.built()
ok(len(re.findall(r.PHYSICAL, now, re.M)) == 1, "docs/TESTING.md has the line about physical PCs once")
ok(re.fullmatch(r.VERSION, version) and way("v" + version, version, now, notes) == ("preview" if "-" in version else "stable"), "the version in Common.props may be released: " + version)
final = version.split("-")[0]
if not r.physical(now): ok("no stable release" in way("v" + final, final, now, notes), "with the documents of today, a stable tag is refused")
STABLE = made("v" + FINAL)
ok(r.describe("v" + FINAL, STABLE, SHA, RUN, yes)["tests"]["not_on"] == ["Windows 10"] and r.describe("v" + FINAL, STABLE, SHA, RUN, no)["tests"]["not_on"] == d["tests"]["not_on"] == ["physical PCs", "Windows 10"], "the website says physical PCs were tested only where the documents do")
ok(r.describe("v" + FINAL, STABLE, SHA, RUN, yes)["channel"] == "stable", "a stable release is described as stable")
# After a stable release no page may go on calling it a preview, or saying that no physical PC was tested.
stable = r.describe("v" + FINAL, STABLE, SHA, RUN, yes); after = r.fill(html, stable); told = " / ".join(r.problems(after, stable)); ok("speaks of a preview" in told and "physical PCs still need testing" in told and "virtual machines only" in told, "the page of a preview doesn't fit a stable release: " + told)
def reworded(x): return re.sub(r"(?<!-)\bpreview\b", "release", re.sub("Windows 10 and physical PCs still need testing", "Windows 10 still needs testing", re.sub(r"tested on virtual machines (only|so far)|It was tested on virtual machines only: [^<]*", "tested", x.replace("No physical PC was tested so far.", ""))), flags=re.I)
ok(r.problems(reworded(after), stable) == [], "and fits once its words are changed: " + str(r.problems(reworded(after), stable)))
for p in r.PAGES:
    x = words("site", p); ok(r.wording(x, stable) and r.wording(reworded(x), stable) == [], p + ": the words of a preview are found for a stable release"); ok(r.wording(x, d) == [] and r.wording(reworded(x), d), p + ": a preview has to be called one")
ok([x.split(":")[0] for x in r.guides(stable)].count("gaming.html") and [x.split(":")[0] for x in r.guides(stable)].count("laptop.html") and r.guides(d) == [], "the release check reads the two guides as well")

# The publishing step itself, run with a program in place of gh that only writes down what it was told.
flow = words(".github", "workflows", "windows.yml"); publish = flow.split("\n  publish:\n")[1]
jobs = set(re.findall(r"^  (\w+):$", flow.split("\njobs:\n")[1], re.M)) - {"publish"}; waits = set(re.search(r"needs: \[([^\]]*)\]", publish).group(1).split(", "))
ok(waits == jobs and {"route", "check"} <= waits and "CHANNEL: ${{ needs.route.outputs.channel }}" in publish and "startsWith(github.ref, 'refs/tags/v')" in publish, "publishing waits for every other job, the rules and the tests among them, and needs a tag")
ok('python3 scripts/release.py route "$TAG"' in flow.split("\n  check:\n")[0] and "python3 tests/release.py" in flow.split("\n  check:\n")[0], "the workflow asks these rules")
ok(all(re.search(r"\bos: \[[^\]]*\b" + m + r"\b", flow) for m in ("windows-2022", "windows-2025", "windows-11-arm")), "the workflow tests on the three machines that the website names")
step = "\n".join(x[10:] for x in publish.split("      - name: Verify and publish\n")[1].split("        run: |\n")[1].splitlines())
def published(channel, version, damage=False, without=None):
    with tempfile.TemporaryDirectory() as at:
        os.makedirs(os.path.join(at, "dist")); os.makedirs(os.path.join(at, "bin")); told = os.path.join(at, "told")
        for n in r.files_of(version).values():
            if n == without: continue
            open(os.path.join(at, "dist", n), "wb").write(b"x"); open(os.path.join(at, "dist", n + ".sha256"), "w").write(hashlib.sha256(b"y" if damage else b"x").hexdigest() + "  " + n + "\n")
        gh = os.path.join(at, "bin", "gh"); open(gh, "w").write('#!/bin/sh\nprintf "%s\\n" "$@" > "$TOLD"\n'); os.chmod(gh, 0o755)
        env = {"PATH": os.path.join(at, "bin") + os.pathsep + os.environ["PATH"], "TOLD": told, "TAG": "v" + version, "CHANNEL": channel, "GITHUB_REPOSITORY": "someone/something"}
        end = subprocess.run(["bash", "-e", "-c", step], cwd=at, env=env, capture_output=True, text=True).returncode
        return end, open(told).read().splitlines() if os.path.exists(told) else []
# The version that Common.props builds decides which names the step has to know.
P = final + "-preview.4"; every = sorted(f"dist/{n}{x}" for n in r.files_of(final).values() for x in ("", ".sha256")); every_p = sorted(f"dist/{n}{x}" for n in r.files_of(P).values() for x in ("", ".sha256"))
def sent(said): return sorted(x for x in said if x.startswith("dist/"))
end, said = published("preview", P); ok(end == 0 and said[:3] == ["release", "create", "v" + P] and "--prerelease" in said and "--latest=false" in said and "--latest" not in said and "--verify-tag" in said and sent(said) == every_p, f"a preview is published as a prerelease ({end} {said})")
end, said = published("stable", final); ok(end == 0 and sent(said) == every and "--latest" in said and "--prerelease" not in said and "--latest=false" not in said and "--verify-tag" in said, f"a stable release is published as the latest one ({end} {said})")
for channel in ["", "Stable", "preview stable"]: ok(published(channel, final) == (1, []), f"nothing is published for {channel!r}")
for n in r.files_of(P).values():
    end, said = published("preview", P, without=n); ok(end != 0 and not said, "nothing is published without " + n)
end, said = published("preview", P, damage=True); ok(end != 0 and not said, "nothing is published when a checksum is wrong")
# The number stands in the program and in the papers: a tag is refused if they disagree, so that shows here first.
root = os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."); read = lambda name: open(os.path.join(root, name), encoding="utf-8").read()
props, first = read("Common.props"), re.search(r"^## (\S+)$", read("CHANGELOG.md"), re.M)
built = "-".join(x for x in (re.search(f"<Version{part}>(.*?)</Version{part}>", props) for part in ("Prefix", "Suffix")) if x for x in [x.group(1)] if x)
ok(first and built == first.group(1), f"the program and CHANGELOG.md have the same version: {built} and {first and first.group(1)}")
print(f"release: {passed} checks passed, {failed} failed"); raise SystemExit(1 if failed else 0)
