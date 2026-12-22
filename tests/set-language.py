"""Sets the language of every DooDesch mod in a test slot, for screenshots in a fixed language.

    python tests/set-language.py --game "<slot folder>/Schedule I" --lang en

Writes the shared preference [DooDesch] Language (auto | en | de | ...). MelonLoader rewrites the file when the game
quits, so the game has to be closed. Use --lang auto to go back to the language of the system.
"""
import argparse
import os
import re
import sys


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--game", required=True, help="the slot's game folder, the one with UserData in it")
    ap.add_argument("--lang", required=True)
    a = ap.parse_args()
    if "_mptest" not in a.game.replace("\\", "/").lower():
        sys.exit("FAIL: %s is not a test slot" % a.game)
    path = os.path.join(a.game, "UserData", "MelonPreferences.cfg")
    if not os.path.exists(path):
        sys.exit("FAIL: %s not found" % path)
    with open(path, encoding="utf-8", newline="") as f:
        text = f.read()
    eol = "\r\n" if "\r\n" in text else "\n"
    line = 'Language = "%s"' % a.lang
    section = re.search(r"(?m)^\[DooDesch\][ \t]*\r?\n(?:(?!\[).*(?:\r?\n|$))*", text)
    if not section:
        text = text.rstrip() + eol + eol + "[DooDesch]" + eol + line + eol
    else:
        body, n = re.subn(r"(?m)^Language = [^\r\n]*", line, section.group(0))
        if not n:
            body = body.replace("[DooDesch]" , "[DooDesch]" + eol + line, 1)
        text = text[:section.start()] + body + text[section.end():]
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text)
    print("PASS: %s, %s" % (line, path))


if __name__ == "__main__":
    main()
