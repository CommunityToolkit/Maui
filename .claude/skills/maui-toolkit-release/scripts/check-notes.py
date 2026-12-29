#!/usr/bin/env python3
"""Check release notes bodies. Prints one line per check and exits 1 if any check failed.

Usage:
  check-notes.py --notes a.md [--notes b.md ...] [--main-notes main.md --clone <git clone> --prev <tag> --target <sha>
                 [--repo <owner/repo>]] [--compare [<file>=]<prev>...<new> ...] [--max-chars 125000]

Checks on every --notes file:
  - <details> and <dl> balanced, code fences even, no literal '**' left over outside code
  - size under --max-chars
  - the "(Scroll down to see X)" hint line (if present) is plain text and X equals a '## ' heading in the file
  - exactly one Full Changelog compare link; with --compare, that link names exactly <prev>...<new>.
    Each notes file has its own compare link: give --compare <file name>=<prev>...<new> once per file
    (for example --compare camera.md=8.0.0-camera...9.0.0-camera). A bare <prev>...<new> is allowed with one file only.
  - every in-body ](#anchor) link matches a '#', '##' or '###' heading in GitHub's anchor form
With --main-notes, --clone, --prev and --target: every first-parent PR number in PREV..TARGET appears as pull/<n> in the main notes.
PR numbers come from squash subjects "(#n)", "Merge pull request #n" and, with --repo, GitHub's commit-to-PR link (rebase merges).
The check FAILS when the range has commits but no PR was found.
"""
import argparse
import re
import os
import sys

# A vendored copy lives inside the repo clone: never leave a __pycache__ folder there.
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from range_prs import find_prs  # noqa: E402

failed = False


def report(ok, message):
    global failed
    if not ok:
        failed = True
    print(("OK    " if ok else "FAIL  ") + message)


def strip_code(text):
    return re.sub(r"```.*?```", "", text, flags=re.S)


def github_anchor(heading):
    # Underscores inside words (snake_case names) stay in GitHub's anchors; emphasis underscores do not.
    text = re.sub(r"[`*]|(?<!\w)_+|_+(?!\w)", "", heading.strip().lower())
    text = re.sub(r"[^\w\- ]", "", text, flags=re.U)
    return text.replace(" ", "-")


def check_file(path, max_chars, compare):
    text = open(path, encoding="utf-8").read()
    prose = strip_code(text)
    name = path.split("/")[-1]
    for tag in ("details", "dl"):
        opens, closes = len(re.findall("<%s>" % tag, text)), len(re.findall("</%s>" % tag, text))
        report(opens == closes, "%s: <%s> %d/%d" % (name, tag, opens, closes))
    fences = len(re.findall(r"^\s*```", text, flags=re.M))
    report(fences % 2 == 0, "%s: code fences %d (even)" % (name, fences))
    inline_stars = [l for l in prose.splitlines() if "**" in l and l.count("**") % 2 == 1]
    report(not inline_stars, "%s: unbalanced ** on %d line(s)" % (name, len(inline_stars)))
    report(len(text) <= max_chars, "%s: %d chars (limit %d)" % (name, len(text), max_chars))
    hint = re.search(r"^\(Scroll down to see (.+)\)\s*$", text, flags=re.M)
    if hint:
        headings = [h.strip() for h in re.findall(r"^## (.+)$", text, flags=re.M)]
        report(hint.group(1).strip() in headings, "%s: hint '%s' matches a ## heading" % (name, hint.group(1).strip()))
    elif re.search(r"^\[.*scroll down.*\]\(#", text, flags=re.M | re.I):
        report(False, "%s: the scroll hint is an anchor link; GitHub does not scroll, use plain text" % name)
    else:
        print("INFO  %s: no scroll hint line" % name)
    links = re.findall(r"compare/[^\s)]+", text)
    report(len(links) == 1, "%s: Full Changelog link %s" % (name, links[0] if len(links) == 1 else "count=%d" % len(links)))
    if compare:
        report(links == ["compare/" + compare], "%s: compare link names %s" % (name, compare))
    anchors = {github_anchor(h) for h in re.findall(r"^#{1,3} (.+)$", prose, flags=re.M)}
    bad = [a for a in re.findall(r"\]\(#([^)\s]+)\)", prose) if a not in anchors]
    report(not bad, "%s: in-body anchor links resolve%s" % (name, "" if not bad else "; no heading for: " + ", ".join("#" + a for a in bad)))


def check_every_pr(clone, prev, target, main_notes, repo):
    commits = find_prs(clone, "%s..%s" % (prev, target), repo)
    numbers = [number for _, number, _ in commits if number]
    text = open(main_notes, encoding="utf-8").read()
    missing = [n for n in numbers if not re.search(r"pull/%s(\D|$)" % n, text)]
    if commits and not numbers:
        report(False, "the range has %d commits but no PR was found; pass --repo so merge and rebase merges are looked up" % len(commits))
        return
    direct = len(commits) - len(numbers)
    report(not missing, "every first-parent PR since %s is listed (%d PRs, %d direct commits)%s" % (
        prev, len(numbers), direct, "" if not missing else "; missing: " + ", ".join("#" + n for n in missing)))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--notes", action="append", default=[])
    parser.add_argument("--main-notes")
    parser.add_argument("--clone")
    parser.add_argument("--prev")
    parser.add_argument("--target")
    parser.add_argument("--repo", help="owner/repo, to look up PRs of commits whose subject carries no number")
    parser.add_argument("--compare", action="append", default=[],
                        help="expected compare link per notes file: <file name>=<prev>...<new> (bare <prev>...<new> with one file)")
    parser.add_argument("--max-chars", type=int, default=125000)
    args = parser.parse_args()
    files = list(args.notes)
    if args.main_notes and args.main_notes not in files:
        files.append(args.main_notes)
    if not files:
        parser.error("give at least one --notes file")
    compare_for = {}
    for item in args.compare:
        name, sep, rng = item.rpartition("=")
        if sep:
            compare_for[os.path.basename(name)] = rng
        elif len(files) == 1 and len(args.compare) == 1:
            compare_for[os.path.basename(files[0])] = rng
        else:
            parser.error("with several notes files, give --compare <file name>=<prev>...<new> for each file")
    unknown = set(compare_for) - {os.path.basename(f) for f in files}
    if unknown:
        parser.error("--compare names a file that is not checked: " + ", ".join(sorted(unknown)))
    for path in files:
        check_file(path, args.max_chars, compare_for.get(os.path.basename(path)))
    if args.main_notes and args.clone and args.prev and args.target:
        check_every_pr(args.clone, args.prev, args.target, args.main_notes, args.repo)
    sys.exit(1 if failed else 0)


main()
