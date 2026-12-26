#!/usr/bin/env python3
"""Asks every address in data/tools.json whether it still answers. Needs the network, so no check runs it by itself.
A maker's site may refuse automated requests: open those in a browser before changing anything.
An answer shows that the page exists, never that its tool fits a certain PC."""
import json, os, sys, urllib.error, urllib.request

data = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "tools.json"), encoding="utf-8"))
bad = 0
for tool in data["tools"]:
    for field in ("url", "guide", "support"):
        address = tool[field].split("#")[0]
        if not address: continue
        try:
            with urllib.request.urlopen(urllib.request.Request(address, headers={"User-Agent": "Mozilla/5.0 link check"}), timeout=20) as answer:
                said, final = str(answer.status), answer.geturl()
        except urllib.error.HTTPError as error: said, final, bad = str(error.code), address, bad + 1
        except (urllib.error.URLError, TimeoutError, OSError) as error: said, final, bad = str(error), address, bad + 1
        moved = "" if final.split("?")[0].rstrip("/") == address.split("?")[0].rstrip("/") else " -> " + final
        print(f"{said:>4}  {tool['id']:<15} {field:<8} {address}{moved}")
print(bad, "did not answer")
sys.exit(1 if bad else 0)
