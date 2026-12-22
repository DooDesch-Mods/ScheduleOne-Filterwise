"""Records the picker as a captioned GIF from real screenshots of a running Debug build.

    python tests/record-picker.py --slot <slot> --out <file.gif>

Every step presses the picker's own buttons (fwui), then one screenshot is taken and cropped to the filter window.
Changes the filter of the nearest storage slot: use a throwaway save. Needs Pillow. The clip is for the public mod
pages, so it stops when the mod does not run in English: set-language.py --lang en, before the game starts.
"""
import argparse
import os
import subprocess
import sys
import time

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
S1 = os.path.join(HERE, "..", "..", "Workspace", "tools", "bridge", "s1.py")

STEPS = [
    (["fwpick"], "Press + Add", 1600),
    (["fwui tick ogkush"], "Click an item: saved right away", 1300),
    (["fwui tick sourdiesel"], "Click the next one, no Shift", 1300),
    (["fwui search c"], "Type to search", 500),
    (["fwui search coc"], "Type to search", 900),
    (["fwui enter"], "Enter ticks the first match", 1500),
    (["fwui search", "fwui all Packaging"], "\"All\" ticks the whole group", 1700),
    (["fwui all Packaging"], "One more click clears it", 1300),
    (["fwui close"], "Esc or a click outside: done", 1800),
]


def s1(slot, *parts):
    r = subprocess.run([sys.executable, S1, "--slot", slot, *parts], capture_output=True, text=True, encoding="utf-8", errors="replace")
    if r.returncode:
        sys.exit("FAIL: s1 %s: %s" % (" ".join(parts), (r.stdout + r.stderr)[-600:]))
    return r.stdout


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--crop", default="780,470,1420,975", help="left,top,right,bottom in a 1920x1080 screenshot")
    a = ap.parse_args()
    box = tuple(int(v) for v in a.crop.split(","))
    font = ImageFont.truetype("segoeuib.ttf", 22)
    frames, times = [], []
    if "'Other'" not in s1(a.slot, "run", "fwheadings"):
        sys.exit("FAIL: the mod does not run in English, see set-language.py")
    s1(a.slot, "run", "fwdemo Example mod")
    for commands, caption, ms in STEPS:
        for c in commands:
            s1(a.slot, "run", c)
        time.sleep(0.6)
        shot = Image.open(s1(a.slot, "shot").strip().splitlines()[-1]).convert("RGB").crop(box)
        frame = Image.new("RGB", (shot.width, shot.height + 44), (24, 24, 24))
        frame.paste(shot, (0, 44))
        ImageDraw.Draw(frame).text((14, 8), caption, font=font, fill=(255, 255, 255))
        frames.append(frame)
        times.append(ms)
    frames[0].save(a.out, save_all=True, append_images=frames[1:], duration=times, loop=0)
    sheet = Image.new("RGB", (frames[0].width * 3, frames[0].height * 3))
    for i, f in enumerate(frames):
        sheet.paste(f, (i % 3 * f.width, i // 3 * f.height))
    sheet.save(os.path.splitext(a.out)[0] + "-steps.png")
    print("PASS: %d frames, %s" % (len(frames), a.out))


if __name__ == "__main__":
    main()
