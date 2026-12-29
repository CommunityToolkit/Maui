#!/usr/bin/env python3
"""Map every PR merged since the last release to the packages it touches.

Usage (pass the clone, or run inside it):
  pkgmap.py <merged-prs.json> [--clone <git clone>] --pkg "Name=glob,glob" [--pkg "Name2=glob"] [--shared "glob,glob"] [--out pr-packages.json]

  --clone          the repo clone where git diff runs (default: the current folder); a wrong folder is an error
  merged-prs.json  from list-range.sh (gh pr list --json number,title,author,labels,mergedAt,mergeCommit)
  --pkg            a package name and comma-separated path globs (fnmatch; '**' and '*' both match any characters)
  --shared         globs that count for every package (for example Directory.Build.props, global.json)
Output: one line per PR, and the JSON file (default: pr-packages.json next to the input).
"""
import argparse
import collections
import fnmatch
import json
import os
import subprocess


def matches(path, globs):
    return any(fnmatch.fnmatch(path, g) for g in globs)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("prs_json")
    parser.add_argument("--pkg", action="append", default=[], required=True)
    parser.add_argument("--clone", default=".")
    parser.add_argument("--shared", default="")
    parser.add_argument("--out")
    args = parser.parse_args()

    packages = {}
    for spec in args.pkg:
        name, _, globs = spec.partition("=")
        if not globs:
            parser.error("--pkg needs Name=glob,glob")
        packages[name] = [g.strip() for g in globs.split(",") if g.strip()]
    shared = [g.strip() for g in args.shared.split(",") if g.strip()]

    with open(args.prs_json, encoding="utf-8") as handle:
        prs = json.load(handle)
    result = []
    for pr in sorted(prs, key=lambda p: p["mergedAt"]):
        sha = pr["mergeCommit"]["oid"]
        listing = subprocess.run(["git", "-C", args.clone, "diff", "--name-only", sha + "^1", sha], capture_output=True, text=True)
        if listing.returncode != 0:
            raise SystemExit("git diff failed for PR #%s (%s) in %s: %s\nPass --clone <the repo clone> and fetch it first." % (
                pr["number"], sha, os.path.abspath(args.clone), listing.stderr.strip()))
        files = listing.stdout.split()
        counts = collections.Counter()
        for path in files:
            for name, globs in packages.items():
                if matches(path, globs):
                    counts[name] += 1
            if shared and matches(path, shared):
                counts["ALL-build"] += 1
        result.append({"number": pr["number"], "title": pr["title"], "author": pr["author"]["login"],
                       "labels": [label["name"] for label in pr["labels"]], "mergedAt": pr["mergedAt"],
                       "sha": sha, "files": len(files), "pkgs": dict(counts)})
    out = args.out or os.path.join(os.path.dirname(os.path.abspath(args.prs_json)), "pr-packages.json")
    with open(out, "w", encoding="utf-8") as handle:
        json.dump(result, handle, indent=1)
    for item in result:
        print(item["number"], item["author"][:14].ljust(14), str(item["pkgs"]).ljust(60), item["title"][:90])
    print("wrote", out)


main()
