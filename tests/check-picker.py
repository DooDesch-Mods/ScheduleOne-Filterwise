"""Checks the item picker and the Products mod chip in a running Debug build, one PASS or FAIL per check.

    python tests/check-picker.py --slot <slot> [--shots]

The game must be in a loaded save. It changes the filter of the nearest storage slot, so use a throwaway save.
Buttons are pressed through their own click listeners. Mouse feel, Escape and hover names need a hand on the mouse.
--shots takes a screenshot at each state worth looking at and prints its path.
"""
import argparse
import os
import re
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
S1 = os.path.join(HERE, "..", "..", "Workspace", "tools", "bridge", "s1.py")
args = None
failed = 0


def s1(*parts):
    r = subprocess.run([sys.executable, S1, "--slot", args.slot, *parts], capture_output=True, text=True,
                       encoding="utf-8", errors="replace")
    if r.returncode:
        print("      s1 %s exit %d: %s" % (parts[0], r.returncode, (r.stdout + r.stderr).strip()[-400:]))
    return r.stdout


def run(command):
    return s1("run", command)


def state():
    return run("fwstate")


def check(name, ok, detail):
    global failed
    failed += 0 if ok else 1
    print("%s  %s%s" % ("PASS" if ok else "FAIL", name, "" if ok else "\n" + detail.strip()[-1500:]))


def shot(label):
    if args.shots:
        print("      shot %s: %s" % (label, s1("shot").strip().splitlines()[-1]))


def slot_items(text):
    m = re.search(r"slot filter (\w+) with (\d+) items", text)
    return (m.group(1), int(m.group(2))) if m else (None, -1)


def ticked(text):
    m = re.search(r"ticked (\d+), query", text)
    return int(m.group(1)) if m else -1


def sounds(text):
    m = re.search(r"sounds played: page (\d+), tick (\d+), mark (\d+)", text)
    return tuple(int(v) for v in m.groups()) if m else (0, 0, 0)


def main():
    global args
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", required=True)
    ap.add_argument("--shots", action="store_true")
    args = ap.parse_args()

    run("fwdemo")
    quiet = sounds(state())
    run("fwpick")
    time.sleep(1)
    t = state()
    check("picker opens in the game's window", "picker open" in t and "its search open" in t, t)
    if failed:
        sys.exit("FAIL: the picker did not open, the other checks need it")
    check("all hooks are in place", "MISSING" not in t and "hooks:" in t, t)
    check("search field has the keyboard", "search has the keyboard" in t, t)
    check("mod heading first, Other last and folded",
          re.search(r"headings: Demo heading\(2\).* \S+\(\d+,folded\)$", t, re.M) is not None, t)
    shot("open")

    # A slot that still holds the ticks of an earlier run would turn the clicks around.
    for item in ("ogkush", "sourdiesel"):
        if "[x]%s " % item in t:
            run("fwui tick " + item)
    t = state()
    before = slot_items(t)[1]
    check("opening turns a page", sounds(t)[0] == quiet[0] + 1, t)
    marks = sounds(t)[2]
    t = run("fwui tick ogkush") + state()
    check("a tick sounds like the marker", sounds(t)[2] == marks + 1, t)
    check("one click writes to the slot at once", slot_items(t)[1] == before + 1, t)
    t = run("fwui tick sourdiesel") + state()
    check("second click without Shift, picker stays open", slot_items(t)[1] == before + 2 and "picker open" in t, t)

    run("fwui search og k")
    t = state()
    check("search finds OG Kush as first match", "Enter ticks ogkush" in t, t)
    shot("search")
    t = run("fwui enter") + state()
    check("Enter toggles the first match", slot_items(t)[1] == before + 1, t)
    run("fwui enter")
    run("fwui search c")
    shot("one letter")
    run("fwui search zzzz")
    t = state()
    check("no match gives an empty list", "-> 0 matches" in t, t)
    run("fwui search")

    t = run("fwui all Packaging")
    s = state()
    m = re.search(r"Packaging (\d+)/(\d+)", s)
    check("All ticks the whole group", bool(m) and m.group(1) == m.group(2) and slot_items(s)[1] == ticked(s), t + s)
    shot("group")
    t = run("fwui all Packaging") + state()
    check("All again unticks the group", slot_items(t)[1] == before + 2, t)
    t = run("fwui fold filterwise:other") + state()
    check("Other unfolds", "now open" in t and ",folded)" not in t, t)
    run("fwui scroll 999")
    shot("other")

    run("fwui sweep 5")
    time.sleep(12)
    log = [l for l in s1("log", "-n", "400").splitlines() if re.search(r"(frame|picker) (at rest|sweeping)|the game.s tooltip", l)]
    print("\n".join("      " + l[-110:] for l in log[-5:]))
    own = re.search(r"picker sweeping .*p95 ([\d.]+).*max ([\d.]+)", "\n".join(log[-5:]))
    check("a fast sweep costs the picker under 1 ms a frame (p95) and 8 ms at worst", bool(own) and float(own.group(1)) < 1.0 and float(own.group(2)) < 8.0, "\n".join(log))

    run("fwui close")
    t = state()
    kind, count = slot_items(t)
    check("close keeps what was ticked", "picker closed" in t and "its search closed" in t and count == before + 2, t)
    run("fwpick")
    time.sleep(1)
    t = state()
    check("reopening shows the same ticks", ticked(t) == before + 2, t)
    run("fwui close")

    # Slowed down, so a screenshot lands inside the movement.
    run("fwpick")
    time.sleep(1)
    run("fwui pace 25")
    run("fwui tick ogkush")
    shot("hop")
    run("fwui close")
    time.sleep(1)
    shot("folding shut")
    run("fwpick")
    t = state()
    check("opens again while it still folds shut", "picker open" in t and "Last route: filterwise" in t, t)
    shot("folding open")
    run("fwui pace 1")
    time.sleep(1)
    run("fwui tick ogkush")
    shot("open after the fold")
    run("fwui close")
    time.sleep(0.5)
    shot("closed")

    run("fwpick pad")
    time.sleep(1)
    t = state()
    check("gamepad route opens the game's own list", "Last route: vanilla" in t and "its search open" in t, t)
    shot("vanilla")

    log = s1("log", "-n", "4000")
    bad = [l for l in log.splitlines() if "Filterwise" in l and re.search(r"\[(error|warning)\]|ERROR|WARNING", l, re.I)]
    check("no Filterwise warning or error in the log", not bad, "\n".join(bad))

    print("%s: %d failed" % ("PASS" if not failed else "FAIL", failed))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
