#!/usr/bin/env python3
"""Find the pull request of every first-parent commit in a range. Shared by list-range.sh and check-notes.py.

Usage: range_prs.py --clone <git clone> --range PREV..TARGET [--repo <owner/repo>] [--out <file>]

A commit's PR number comes from, in order:
  1. a squash-merge subject ending in "(#123)"
  2. a merge-commit subject "Merge pull request #123 from ..."
  3. (only with --repo) GitHub's own link: gh api repos/<repo>/commits/<sha>/pulls, which covers rebase merges
A commit with none of these is a direct commit. Output, one line per commit: <sha>|<pr number or ->|<subject>
"""
import argparse
import re
import subprocess
import sys


def pr_from_subject(subject):
    squash = re.search(r"\(#(\d+)\)\s*$", subject)
    if squash:
        return squash.group(1)
    merge = re.match(r"Merge pull request #(\d+)\b", subject)
    return merge.group(1) if merge else None


def pr_from_github(repo, sha):
    result = subprocess.run(["gh", "api", "repos/%s/commits/%s/pulls" % (repo, sha), "--jq", ".[0].number // empty"],
                            capture_output=True, text=True)
    number = result.stdout.strip()
    return number if result.returncode == 0 and number.isdigit() else None


def find_prs(clone, rng, repo=None):
    log = subprocess.run(["git", "-C", clone, "log", "--first-parent", "--format=%H|%s", rng],
                         capture_output=True, text=True, check=True).stdout.splitlines()
    commits = []
    for line in log:
        sha, _, subject = line.partition("|")
        number = pr_from_subject(subject) or (pr_from_github(repo, sha) if repo else None)
        commits.append((sha, number, subject))
    return commits


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--clone", required=True)
    parser.add_argument("--range", required=True)
    parser.add_argument("--repo")
    parser.add_argument("--out")
    args = parser.parse_args()
    lines = ["%s|%s|%s" % (sha, number or "-", subject) for sha, number, subject in find_prs(args.clone, args.range, args.repo)]
    text = "\n".join(lines) + ("\n" if lines else "")
    if args.out:
        with open(args.out, "w", encoding="utf-8") as handle:
            handle.write(text)
    else:
        sys.stdout.write(text)


if __name__ == "__main__":
    main()
