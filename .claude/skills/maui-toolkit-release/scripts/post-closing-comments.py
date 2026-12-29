#!/usr/bin/env python3
"""Comment on docs PRs that a combined PR replaces, and close your own. Dry run unless --post.

Usage: post-closing-comments.py <combined-pr-number> --repo <owner/repo> --comments <file> --self <your login> [--post] [--log <file>]
The comments file has one section per old PR: "## #<number> (@<author>)" then the comment, which must contain COMBINED_PR.
Without --post it only prints. With --post it comments on every listed open PR and closes only the PRs that --self opened;
other authors' PRs get the comment only (their PR, their decision to close). Posting needs the maintainer's go-ahead.
"""
import argparse
import pathlib
import re
import subprocess
import sys


def parse(text):
    parts = re.split(r"^## #(\d+) \(@([^)]+)\)\s*$", text, flags=re.M)
    for i in range(1, len(parts), 3):
        yield int(parts[i]), parts[i + 1], parts[i + 2].strip()


def run(*command):
    return subprocess.run(list(command), capture_output=True, text=True, check=True).stdout.strip()


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("combined", type=int)
    parser.add_argument("--repo", required=True)
    parser.add_argument("--comments", required=True)
    parser.add_argument("--self", dest="me", required=True)
    parser.add_argument("--post", action="store_true")
    parser.add_argument("--log", default="posted-comments.log")
    args = parser.parse_args()

    entries = list(parse(pathlib.Path(args.comments).read_text(encoding="utf-8")))
    if not entries or any("COMBINED_PR" not in body for _, _, body in entries):
        sys.exit("every comment must mention COMBINED_PR; check the comments file")
    for number, author, body in entries:
        body = body.replace("COMBINED_PR", "#%d" % args.combined)
        close = author == args.me
        print("--- #%d @%s %s\n%s\n" % (number, author, "comment + close" if close else "comment only", body))
        if not args.post:
            continue
        state = run("gh", "pr", "view", str(number), "-R", args.repo, "--json", "state", "--jq", ".state")
        if state != "OPEN":
            print("skip #%d: %s" % (number, state))
            continue
        url = run("gh", "pr", "comment", str(number), "-R", args.repo, "--body", body)
        with open(args.log, "a", encoding="utf-8") as log:
            log.write("#%d comment %s\n" % (number, url))
        if close:
            run("gh", "pr", "close", str(number), "-R", args.repo)
            with open(args.log, "a", encoding="utf-8") as log:
                log.write("#%d closed\n" % number)
    print("%d PRs, %d to close" % (len(entries), sum(1 for _, a, _ in entries if a == args.me)))
    if not args.post:
        print("dry run: nothing posted. Add --post after the maintainer's go-ahead.")


main()
