#!/usr/bin/env python3
"""Create GitHub releases (with discussions) from a plan. Dry run unless --go.

Usage: publish-releases.py <plan.json> [--go] [--log <file>]

plan.json:
  {"repo": "owner/repo", "target": "<full commit sha>",
   "releases": [{"tag": "1.2.0", "title": "v1.2.0: Headline", "notes": "path/to/body.md",
                 "latest": true, "discussion_category": "Announcements", "prerelease": false}]}
Releases are created in the order listed. A tag that already exists is skipped. Each created URL is appended to the log.
"""
import argparse
import json
import pathlib
import shlex
import subprocess
import sys


def tag_exists(repo, tag):
    result = subprocess.run(["gh", "api", "repos/%s/git/refs/tags/%s" % (repo, tag)], capture_output=True, text=True)
    return result.returncode == 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("plan")
    parser.add_argument("--go", action="store_true", help="really create the releases")
    parser.add_argument("--log", default="published-releases.log")
    args = parser.parse_args()

    plan = json.loads(pathlib.Path(args.plan).read_text(encoding="utf-8"))
    repo, target = plan["repo"], plan["target"]
    if len(target) != 40:
        sys.exit("target must be a full 40-character commit sha, not '%s'" % target)
    for release in plan["releases"]:
        notes = pathlib.Path(release["notes"])
        if not notes.is_file():
            sys.exit("notes file not found: %s" % notes)
        size = len(notes.read_text(encoding="utf-8"))
        if size > 125000:
            sys.exit("%s: body is %d characters (limit 125,000)" % (release["tag"], size))
    for release in plan["releases"]:
        command = ["gh", "release", "create", release["tag"], "-R", repo, "--target", target,
                   "--title", release["title"], "--notes-file", release["notes"],
                   "--latest=%s" % ("true" if release.get("latest") else "false")]
        if release.get("discussion_category"):
            command += ["--discussion-category", release["discussion_category"]]
        if release.get("prerelease"):
            command.append("--prerelease")
        print(" ".join(shlex.quote(part) for part in command))
        if not args.go:
            continue
        if tag_exists(repo, release["tag"]):
            print("tag %s already exists: skip" % release["tag"])
            continue
        url = subprocess.run(command, capture_output=True, text=True, check=True).stdout.strip()
        line = "%s %s" % (release["tag"], url)
        print(line)
        with open(args.log, "a", encoding="utf-8") as log:
            log.write(line + "\n")
    if not args.go:
        print("dry run: nothing created. Add --go after the maintainer's go-ahead.")


main()
