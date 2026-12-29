#!/usr/bin/env python3
"""Usage: faithful.py <old.md> <new.md>
Lists content lines of old.md that are missing from new.md (indentation and list markers ignored).
Run it after restructuring notes; every MISSING line must be explained."""
import re
import sys


def content_lines(path):
    out = []
    with open(path, encoding="utf-8") as handle:
        for line in handle.read().splitlines():
            text = re.sub(r"^\s*(?:[-*]|\d+\.)\s+", "", line).strip()
            if text and not re.match(r"^(#{1,6} |</?(details|summary|dl|dd)|```)", text):
                out.append(text)
    return out


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    old, new = content_lines(sys.argv[1]), set(content_lines(sys.argv[2]))
    missing = [line for line in old if line not in new]
    print("%d content lines in old, %d missing in new" % (len(old), len(missing)))
    for line in missing:
        print("MISSING:", line[:200])


main()
