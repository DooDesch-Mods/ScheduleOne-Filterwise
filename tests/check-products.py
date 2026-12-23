"""Checks the filters in the Products app and the picker's hover names in a running Debug build, one PASS or FAIL each.

    python tests/check-products.py --slot <slot> [--shots <folder>]
    python Workspace/tools/beta048/s1beta.py --test <this file> --slot mptest7 [--shots <folder>]     (the 0.4.8 copy)

The game must be in a loaded save with a few discovered products. Chips and boxes are pressed through their own click
listeners, the search text goes through the field's own change listener.
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import time
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = os.path.join(HERE, "..", "..", "Workspace", "tools")
S1 = os.path.join(TOOLS, "bridge", "s1.py")
sys.path.insert(0, os.path.join(TOOLS, "slots"))
import slots as register  # noqa: E402

args = None
failed = 0


def s1(*parts):
    r = subprocess.run([sys.executable, S1, "--slot", args.slot, *parts], capture_output=True, text=True,
                       encoding="utf-8", errors="replace")
    if r.returncode:
        print("      s1 %s exit %d: %s" % (parts[0], r.returncode, (r.stdout + r.stderr).strip()[-400:]))
    return r.stdout


def bridge(command, **arguments):
    body = json.dumps({"id": "fw-%d" % time.time_ns(), "command": command, "args": arguments, "timeoutMs": 12000}).encode()
    request = urllib.request.Request("http://127.0.0.1:%d/command" % register.SLOTS[args.slot]["port"], data=body,
                                     headers={"Content-Type": "application/json"})
    answer = json.loads(urllib.request.urlopen(request, timeout=30).read())
    if not answer.get("ok"):
        print("      bridge %s: %s" % (command, answer.get("error")))
    return answer


def run(command):
    return s1("run", command)


def state():
    return run("fwprod state")


def check(name, ok, detail):
    global failed
    failed += 0 if ok else 1
    print("%s  %s%s" % ("PASS" if ok else "FAIL", name, "" if ok else "\n" + detail.strip()[-1500:]))


def shot(label):
    if args.shots:
        path = s1("shot").strip().splitlines()[-1]
        kept = os.path.join(args.shots, label.replace(" ", "-") + ".png")
        os.makedirs(args.shots, exist_ok=True)
        shutil.copy(path, kept)
        print("      shot %s" % kept)


def order(text):
    m = re.search(r"order: (.*)", text)
    return m.group(1).strip() if m else ""


def main():
    global args
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", required=True)
    ap.add_argument("--shots", metavar="FOLDER", help="copies a screenshot of each state there")
    args = ap.parse_args()

    bridge("phone", open=True)
    time.sleep(1.5)
    # The home screen names the app in the game's language.
    if not any(bridge("ui_click", query=name).get("ok") for name in ("Products", "Produkte")):
        print("      on screen: %s" % json.dumps(bridge("ui_find", query=""))[:3000])
    time.sleep(1.5)
    run("fwprod clear")
    t = state()
    print("      " + "\n      ".join(l[-220:] for l in t.splitlines() if "controls:" in l or "order:" in l))
    check("the Products app is open", "app open" in t, t)
    check("the search field is there", re.search(r"search field present", t) is not None, t)
    chips = re.search(r"chip row at sibling \d+ (\d+)x(\d+):(.*?);", t)
    widths = [int(w) for w in re.findall(r"(?:off|ON) (\d+)px\]", chips.group(3))] if chips else []
    check("six chips, each wide enough for its word", len(widths) >= 5 and min(widths) > 40, t)
    check("the 'No products match.' line is built", "no-match line hidden" in t, t)
    everything = order(t)
    check("products are shown without a filter", len(everything) > 0 and "no visible" not in everything, t)
    shot("open")

    first = re.split(r"[,|]", everything)[0].split(":")[-1].strip()
    t = run("fwprod search " + first) + state()
    check("search for '%s' keeps it and hides others" % first, first in order(t) and order(t) != everything, t)
    shot("search")
    t = run("fwprod search zzzz") + state()
    check("a search without a match shows the line", "no-match line showing" in t, t)
    shot("no match")
    t = run("fwprod search") + state()
    check("an empty search shows everything again", order(t) == everything, t)

    t = run("fwprod chip type") + state()
    check("the type chip filters", re.search(r"filter: .*type Marijuana", t) is not None and " ON " in t, t)
    shot("type")
    run("fwprod type all")
    t = run("fwprod chip sort") + state()
    check("the sort chip changes its word", re.search(r"filter: .*sort az", t) is not None and " ON " in t, t)
    run("fwprod sort default")

    t = run("fwprod effect open")
    check("the effect list opens", "effect list" in t.lower() and "no effect list" not in t, t)
    ids = re.search(r"products: (.*)", run("fwprod effect list"))
    effect = ids.group(1).split(",")[0].strip() if ids else ""
    t = run("fwprod effect " + effect)
    check("an effect box ticks", "ticked" in t and "unticked" not in t, t)
    shot("effect")
    run("fwprod effect close")
    run("fwprod effect clear")
    run("fwprod clear")
    t = state()
    check("clearing everything shows every product again", order(t) == everything, t)
    bridge("phone", open=False)
    time.sleep(1)

    run("fwpick")
    time.sleep(1.5)
    t = run("fwstate")
    names = re.search(r"hover names: (.*)", t)
    check("tiles carry a name for the game's tooltip", bool(names) and names.group(1).count("'") >= 6 and "''" not in names.group(1), t)
    shot("picker")
    run("fwui close")

    log = s1("log", "-n", "6000")
    bad = [l for l in log.splitlines() if "[Filterwise]" in l and re.search(r"\[(error|warning)\]|ERROR|WARNING", l, re.I)]
    check("no Filterwise warning or error in the log", not bad, "\n".join(bad))

    print("%s: %d failed" % ("PASS" if not failed else "FAIL", failed))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
