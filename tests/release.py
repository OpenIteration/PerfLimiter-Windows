"""Tests of scripts/release.py with made-up releases. No network."""
import copy, importlib.util, os
here = os.path.dirname(os.path.abspath(__file__)); spec = importlib.util.spec_from_file_location("release", os.path.join(here, "..", "scripts", "release.py")); r = importlib.util.module_from_spec(spec); spec.loader.exec_module(r)
passed = failed = 0
def ok(yes, name):
    global passed, failed
    if yes: passed += 1
    else: failed += 1; print("  FAIL", name)
def refused(*a):
    try: r.describe(*a); return None
    except SystemExit as e: return str(e)
TAG, SHA = "v9.8.7-preview.6", "a" * 40; V = TAG[1:]
def asset(n, d="b"): return {"name": n, "size": 10, "digest": "sha256:" + d * 64, "browser_download_url": r.link(TAG, n)}
names = list(r.files_of(V).values()); REL = {"tag_name": TAG, "draft": False, "prerelease": True, "published_at": "2026-01-01T00:00:00Z", "assets": [asset(names[0], "b"), asset(names[1], "c")] + [asset(n + ".sha256") for n in names]}; RUN = {"id": 77, "head_sha": SHA, "conclusion": "success"}
d = r.describe(TAG, REL, SHA, RUN); ok(d["channel"] == "preview" and d["architecture"] == "x64" and not d["signed"] and len(d["files"]) == 2, "a good release is described")
def broken(word, change, sha=SHA, run=RUN, tag=TAG):
    x = copy.deepcopy(REL); change(x); got = refused(tag, x, sha, run); ok(got and word in got, f"refused: {word} ({got})")
none = lambda x: None
broken("draft", lambda x: x.update(draft=True)); broken("missing", lambda x: x["assets"].pop(1)); broken(".sha256", lambda x: x["assets"].pop()); broken("no checksum", lambda x: x["assets"][0].update(digest=None)); broken("strange address", lambda x: x["assets"][0].update(browser_download_url="https://github.com/OpenIteration/PerfLimiter/releases/download/v2.4.1/PerfLimiter-2.4.1.dmg"))
broken("disagree", lambda x: x.update(prerelease=False)); broken("another tag", lambda x: x.update(tag_name="v1.0.0")); broken("another commit", none, run={**RUN, "head_sha": "d" * 40}); broken("did not pass", none, run={**RUN, "conclusion": "failure"}); broken("not a version", none, tag="latest")
html = open(os.path.join(here, "..", "site", "index.html"), encoding="utf-8").read(); page = r.fill(html, d); ok(r.problems(page, d) == [], "the real page takes the facts of a release: " + str(r.problems(page, d)))
for name, bad in {"a stale checksum": page.replace("b" * 64, "e" * 64), "swapped checksums": page.replace("b" * 64, "X").replace("c" * 64, "b" * 64).replace("X", "c" * 64), "a left placeholder": page.replace("b" * 64, "HASHSETUP"), "another version": page.replace("</main>", "0.1.0-preview.1</main>"), "another repository": page.replace("PerfLimiter-Windows/releases/download", "PerfLimiter/releases/download", 1), "a “latest” link": page.replace("</main>", '<a href="https://github.com/OpenIteration/PerfLimiter/releases/latest"></a></main>'), "another test run": page.replace("actions/runs/77", "actions/runs/78")}.items(): ok(bad != page and r.problems(bad, d), "found: " + name)
# The compatibility list has a row for every model of the list, so that a new model can't slip in as tested.
import json
listed = json.load(open(os.path.join(here, "..", "data", "tools.json"), encoding="utf-8"))["controllers"]; matrix = open(os.path.join(here, "..", "docs", "COMPATIBILITY.md"), encoding="utf-8").read()
missing = [c["usb"] for c in listed if f'| {c["usb"]} |' not in matrix]; ok(listed and not missing, "every model has its own row: " + ", ".join(missing))
print(f"release: {passed} checks passed, {failed} failed"); raise SystemExit(1 if failed else 0)
