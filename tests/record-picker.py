"""Records the picker as a captioned GIF from real screenshots of a running Debug build.

    python tests/record-picker.py --slot <slot> --out <file.gif>

Every step presses the picker's own buttons (fwui), then one screenshot is taken and cropped to the filter window. The
fold and the hop are filmed slowed down and played back at real speed.
Empties and changes the filter of the nearest storage slot: use a throwaway save. Needs Pillow. The clip is for the public mod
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

# Commands, caption, how long the last picture stays (ms), seconds of movement to film.
PACE = 30
STEPS = [
    (["fwpick"], "Press + Add", 1600, 0.3),
    (["fwui tick ogkush"], "Click an item: saved right away", 1300, 0.17),
    (["fwui tick sourdiesel"], "Click the next one, no Shift", 1300, 0.17),
    (["fwui search c"], "Type to search", 500, 0),
    (["fwui search coc"], "Type to search", 900, 0),
    (["fwui enter"], "Enter ticks the first match", 1500, 0.17),
    (["fwui search", "fwui all Packaging"], "\"All\" ticks the whole group", 1700, 0),
    (["fwui all Packaging"], "One more click clears it", 1300, 0),
    (["fwui close"], "Esc or a click outside: done", 1800, 0.18),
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
    ap.add_argument("--scale", default="1", help="the game's interface scale, 0.7 to 1.5; the crop has to fit it")
    a = ap.parse_args()
    box = tuple(int(v) for v in a.crop.split(","))
    font = ImageFont.truetype("segoeuib.ttf", 22)
    frames, times, last = [], [], []

    def picture(caption):
        shot = Image.open(s1(a.slot, "shot").strip().splitlines()[-1]).convert("RGB").crop(box)
        frame = Image.new("RGB", (shot.width, shot.height + 44), (24, 24, 24))
        frame.paste(shot, (0, 44))
        ImageDraw.Draw(frame).text((14, 8), caption, font=font, fill=(255, 255, 255))
        return frame

    if "'Other'" not in s1(a.slot, "run", "fwheadings"):
        sys.exit("FAIL: the mod does not run in English, see set-language.py")
    s1(a.slot, "run", "fwdemo Example mod")
    s1(a.slot, "run", "fwscale " + a.scale)
    s1(a.slot, "run", "fwui close")
    s1(a.slot, "run", "fwpick")
    time.sleep(1.5)
    # The speed can only be set while the picker is open, and the first step films it opening.
    s1(a.slot, "run", "fwui pace %d" % PACE)
    s1(a.slot, "run", "fwui close")
    if "holds no item" not in s1(a.slot, "run", "fwclear"):
        sys.exit("FAIL: the slot could not be emptied, so the captions would not match")
    time.sleep(0.2 * PACE)
    frames.append(picture("Press + Add"))
    times.append(900)
    for commands, caption, ms, moving in STEPS:
        if frames[1:]:
            s1(a.slot, "run", "fwui pace %d" % (PACE if moving else 1))
        for c in commands:
            s1(a.slot, "run", c)
        began = at = time.time()
        while moving and at - began < moving * PACE:
            frames.append(picture(caption))
            now = time.time()
            times.append(max(20, int((now - at) * 1000 / PACE)))
            at = now
        s1(a.slot, "run", "fwui pace 1")
        time.sleep(0.6)
        frames.append(picture(caption))
        times.append(ms)
        last.append(frames[-1])
    sheet = Image.new("RGB", (last[0].width * 3, last[0].height * 3))
    for i, f in enumerate(last):
        sheet.paste(f, (i % 3 * f.width, i // 3 * f.height))
    sheet.save(os.path.splitext(a.out)[0] + "-steps.png")
    # One palette for the whole clip: a palette per frame makes the colours jump.
    palette = sheet.quantize(256, method=Image.Quantize.FASTOCTREE)
    frames = [f.quantize(palette=palette, dither=Image.Dither.NONE) for f in frames]
    frames[0].save(a.out, save_all=True, append_images=frames[1:], duration=times, loop=0)
    print("PASS: %d frames, %s" % (len(frames), a.out))


if __name__ == "__main__":
    main()
