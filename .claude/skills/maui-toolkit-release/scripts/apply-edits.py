#!/usr/bin/env python3
"""Apply pre-verified release-note edits for a PR that merges after the notes were drafted.

Usage:
  apply-edits.py <edits.json> --clone <git clone> --verified-head <sha> --merge-sha <sha> \
      --feature-path <path> [--feature-path <path> ...] --notes-dir <dir> --main-notes <main.md> \
      [--no-fetch] [--previous-last-line "<exact last What's Changed line>"] [--apply] [--reviewed] [--force]

edits.json:
  {"notes_edits":[{"file","old_text","new_text"}], "docs_edits":[...], "whats_changed_line":"* ...",
   "whats_changed_lines":[{"file","line","after"}]}
  whats_changed_line goes into --main-notes. whats_changed_lines adds a line to any other notes file, for a PR that
  belongs in a sibling package's notes too (file: path; line: "* ..."; after: the exact line to insert after, or omit
  it to use the last line of that file's "## What's Changed" list).
  Files are paths (absolute, or relative to --notes-dir). The text MERGE_SHA in new_text, whats_changed_line and each whats_changed_lines line becomes the short merge sha.

What it does:
  1. Code-diff guard: diffs the feature paths between the verified head and the merge commit. If code changed it prints the
     diff and stops. Pass --reviewed only after reading a diff that touches comments or docs only.
  2. Checks that every old_text occurs exactly once.
  3. Places the What's Changed line after --previous-last-line (merge order). Without that option it takes the last
     line of the "## What's Changed" list that starts with '* '.
  4. Refuses to run twice: stops if the main notes already contain the PR's pull/<n> URL from whats_changed_line, or if the
     pre-<sha8>/ backup folder exists (a second run would overwrite the backup with already-edited text). --force overrides.
  5. Without --apply it only reports. With --apply it backs up every notes file in --notes-dir to pre-<sha8>/ and writes.
"""
import argparse
import json
import pathlib
import re
import shutil
import subprocess
import sys


def git(clone, *args):
    return subprocess.run(["git", "-C", clone, *args], capture_output=True, text=True, check=True).stdout


def resolve(notes_dir, name):
    path = pathlib.Path(name)
    return path if path.is_absolute() else notes_dir / path


def last_whats_changed_line(text):
    lines = text.splitlines(keepends=True)
    start = next((i for i, l in enumerate(lines) if l.startswith("## What's Changed")), None)
    if start is None:
        sys.exit("no '## What's Changed' heading in the main notes")
    last = None
    for line in lines[start + 1:]:
        if line.startswith("#"):
            break
        if line.startswith("* "):
            last = line
    if last is None:
        sys.exit("no list item under What's Changed")
    return last if last.endswith("\n") else last + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("edits")
    parser.add_argument("--clone", required=True)
    parser.add_argument("--verified-head", required=True)
    parser.add_argument("--merge-sha", required=True)
    parser.add_argument("--feature-path", action="append", default=[], required=True)
    parser.add_argument("--notes-dir", required=True)
    parser.add_argument("--main-notes", required=True)
    parser.add_argument("--previous-last-line")
    parser.add_argument("--no-fetch", action="store_true", help="do not run git fetch in the clone")
    parser.add_argument("--apply", action="store_true")
    parser.add_argument("--reviewed", action="store_true")
    parser.add_argument("--force", action="store_true", help="run even if the PR is already in the notes or the backup exists")
    args = parser.parse_args()

    notes_dir = pathlib.Path(args.notes_dir)
    if not args.no_fetch:
        git(args.clone, "fetch", "-q", "origin")
    changed = git(args.clone, "diff", "--stat", args.verified_head, args.merge_sha, "--", *args.feature_path).strip()
    if changed and not args.reviewed:
        print(git(args.clone, "diff", args.verified_head, args.merge_sha, "--", *args.feature_path))
        sys.exit("Feature files changed after %s. Re-verify the edits, or rerun with --reviewed if the diff is comments or docs only." % args.verified_head)
    print("OK: code-diff guard passed (%s..%s)" % (args.verified_head, args.merge_sha))

    spec = json.loads(pathlib.Path(args.edits).read_text(encoding="utf-8"))
    full = git(args.clone, "rev-parse", args.merge_sha).strip()
    main_path = resolve(notes_dir, args.main_notes)
    original_main = main_path.read_text(encoding="utf-8")
    pr_match = re.search(r"/pull/(\d+)", spec["whats_changed_line"])
    if pr_match and not args.force and re.search(r"pull/%s(\D|$)" % pr_match.group(1), original_main):
        sys.exit("pull/%s is already in %s: these edits were applied before. Never re-run an insert. Use --force only after reading the notes." % (pr_match.group(1), main_path))
    backup = notes_dir / ("pre-" + full[:8])
    if backup.exists() and not args.force:
        sys.exit("%s already exists: edits for this merge were applied before. Use --force to overwrite." % backup)
    files = {}
    for key in ("notes_edits", "docs_edits", "drafts_edits"):
        for index, edit in enumerate(spec.get(key, [])):
            path = resolve(notes_dir, edit["file"])
            text = files.get(path) if path in files else path.read_text(encoding="utf-8")
            count = text.count(edit["old_text"])
            if count != 1:
                sys.exit("%s[%d] old_text found %d times in %s" % (key, index, count, path))
            files[path] = text.replace(edit["old_text"], edit["new_text"])
    for path in list(files):
        files[path] = files[path].replace("MERGE_SHA", full[:8])

    main_text = files[main_path] if main_path in files else original_main
    anchor = args.previous_last_line.rstrip("\n") + "\n" if args.previous_last_line else last_whats_changed_line(main_text)
    if main_text.count(anchor) != 1:
        sys.exit("the previous last What's Changed line is not found exactly once; place the new line by hand in merge order")
    new_line = spec["whats_changed_line"].rstrip("\n").replace("MERGE_SHA", full[:8]) + "\n"
    files[main_path] = main_text.replace(anchor, anchor + new_line)
    for item in spec.get("whats_changed_lines", []):
        path = resolve(notes_dir, item["file"])
        text = files[path] if path in files else path.read_text(encoding="utf-8")
        after = item["after"].rstrip("\n") + "\n" if item.get("after") else last_whats_changed_line(text)
        if text.count(after) != 1:
            sys.exit("whats_changed_lines: the 'after' line is not found exactly once in %s" % path)
        files[path] = text.replace(after, after + item["line"].rstrip("\n").replace("MERGE_SHA", full[:8]) + "\n")
    print("all edits apply cleanly (%d file(s))" % len(files))
    if not args.apply:
        print("dry run: nothing written. Add --apply to write.")
        return

    backup.mkdir(exist_ok=args.force)
    for source in notes_dir.glob("*.md"):
        shutil.copy(source, backup / source.name)
    for path, text in files.items():
        path.write_text(text, encoding="utf-8")
        print("wrote", path)
    print("backup in", backup)


main()
