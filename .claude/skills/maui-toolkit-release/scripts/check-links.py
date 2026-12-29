#!/usr/bin/env python3
"""Check that every docs link in a notes file resolves to a page (and #anchor) in a docs clone.

Usage: check-links.py <notes.md> --rule "<URL prefix>=<docs path pattern>" --docs-clone <dir>
  --rule   how a published URL maps to a file in the docs clone. The pattern uses {path} for the part after the prefix.
           Example: "https://learn.example.com/dotnet/communitytoolkit/=docs/{path}.md"
           A path may also match {path}/index.md.
  --docs-clone  a clone checked out on the docs branch the release will link to
Prints one line per link; exits 1 if any link or anchor is missing.
"""
import argparse
import os
import re
import sys


def slugify(heading):
    text = re.sub(r"[`*_]", "", heading.strip().lower())
    text = re.sub(r"[^\w\- ]", "", text)
    return re.sub(r"\s", "-", text).strip("-")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("notes")
    parser.add_argument("--rule", required=True)
    parser.add_argument("--docs-clone", required=True)
    args = parser.parse_args()
    prefix, _, pattern = args.rule.partition("=")
    if not prefix or "{path}" not in pattern:
        parser.error('--rule must look like "<URL prefix>=<pattern with {path}>"')
    text = open(args.notes, encoding="utf-8").read()
    urls = sorted(set(u.rstrip(".,)") for u in re.findall(re.escape(prefix) + r"[^\s)>\]]+", text)))
    bad = 0
    for url in urls:
        rest = url[len(prefix):]
        path, _, anchor = rest.partition("#")
        path = path.rstrip("/").split("?")[0]
        candidates = [pattern.replace("{path}", path), pattern.replace("{path}", path + "/index")]
        found = next((c for c in candidates if os.path.isfile(os.path.join(args.docs_clone, c))), None)
        if not found:
            print("FAIL  no page for", url)
            bad += 1
            continue
        if anchor:
            page = open(os.path.join(args.docs_clone, found), encoding="utf-8").read()
            slugs = {slugify(h) for h in re.findall(r"^#{1,6}\s+(.+?)\s*#*$", page, flags=re.M)}
            slugs |= set(re.findall(r'<a\s+(?:name|id)="([^"]+)"', page))
            if anchor.lower() not in slugs:
                print("FAIL  anchor #%s not in %s (%s)" % (anchor, found, url))
                bad += 1
                continue
        print("OK    " + url)
    print("%d links, %d bad" % (len(urls), bad))
    sys.exit(1 if bad else 0)


main()
