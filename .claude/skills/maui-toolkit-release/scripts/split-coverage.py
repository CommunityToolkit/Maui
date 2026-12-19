#!/usr/bin/env python3
"""Split a CI coverage summary into discussion comments: top, reply and final key.

Usage: split-coverage.py <summary.md> --sha <short sha> --run-url <url> --outdir <dir> \
          --strip-prefix "<namespace prefix>" --reply-match "<regex>" --footer-file <file> [--key-start "<text>"] \
          [--branch <default branch>] [--top-pointer "<text>"] [--reply-intro "<text>"]

  summary.md      markdown summary of the coverage report: a header (with the scale line), then one <details> per package,
                  then <details><summary>How this report is made</summary> at the end
  --strip-prefix  removed from the start of class names in table rows, to stay under the comment limit
  --reply-match   regex; a <details> whose summary matches it (followed by ':') goes in the reply, for example
                  "\\.(Analyzers|SourceGenerators)" for tools that ship inside the packages
  --branch        the branch the report was built from (default: main)
  --top-pointer   sentence at the end of the top comment that points to the reply (default: the .NET analyzers wording)
  --reply-intro   first line of the reply (default: the .NET analyzers wording); the prefix note is appended to it
  --key-start     the line that starts the scale line (default: the red marker line "🔴 below 60%")
The defaults fit the CommunityToolkit.Maui summary.md shape described here. A report of another shape: write the comments
by hand from the layout below.
Writes comment-top.md, comment-reply.md, comment-key.md and warns about files over 65,536 characters.
Layout (a maintainer-approved standard):
  top   = intro line + header and totals + one <details> per package + pointer to the reply + footer
  reply = the shipped tools' <details> + footer
  key   = the scale line (no heading) + <details>How this report is made</details> + footer; post it as the FINAL reply
Check the output against the report whenever its structure changes.
"""
import argparse
import pathlib
import re
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("summary")
    parser.add_argument("--sha", required=True)
    parser.add_argument("--run-url", required=True)
    parser.add_argument("--outdir", required=True)
    parser.add_argument("--strip-prefix", default="")
    parser.add_argument("--reply-match", default=r"\.(Analyzers|SourceGenerators)")
    parser.add_argument("--footer-file", required=True)
    parser.add_argument("--branch", default="main")
    parser.add_argument("--top-pointer", default="The analyzers, code fixes and source generators that ship inside these packages are in the reply below.")
    parser.add_argument("--reply-intro", default="**Code coverage of the analyzers, code fixes and source generators** that ship inside the NuGet packages.")
    parser.add_argument("--key-start", default="\U0001F534 below 60%")
    args = parser.parse_args()

    text = pathlib.Path(args.summary).read_text(encoding="utf-8")
    footer = pathlib.Path(args.footer_file).read_text(encoding="utf-8").strip()
    out = pathlib.Path(args.outdir)
    out.mkdir(parents=True, exist_ok=True)
    prefix = args.strip_prefix

    if "<details>" not in text:
        sys.exit("no <details> blocks in the summary")
    header, rest = text.split("<details>", 1)
    rest = "<details>" + rest
    marker = "<details><summary>How this report is made</summary>"
    if marker not in rest:
        sys.exit("no 'How this report is made' block found")
    how_index = rest.index(marker)
    how = rest[how_index:].strip()
    blocks = re.findall(r"<details><summary>.*?</details>", rest[:how_index], flags=re.S)

    def strip_prefix(block):
        if not prefix:
            return block
        return re.sub(r"^\|" + re.escape(prefix), "|", block, flags=re.M)

    is_tool = re.compile(r"<summary>[^<]*" + args.reply_match + r"[^<]*:")
    packages = [strip_prefix(b) for b in blocks if not is_tool.search(b)]
    tools = [strip_prefix(b) for b in blocks if is_tool.search(b)]

    lines = header.strip().splitlines()
    key = next((l for l in lines if l.startswith(args.key_start)), None)
    if key is None:
        sys.exit("scale line starting with '%s' not found in the header" % args.key_start)
    header_without_key = "\n".join(l for l in lines if l != key).strip()
    leave_out = " Class names in the tables leave out `%s`" % prefix if prefix else ""

    top = ("\U0001F389 **Code coverage of this release**, from `%s` at %s ([CI run](%s)).%s\n\n%s\n\n%s" % (
        args.branch, args.sha, args.run_url, leave_out, header_without_key, "\n".join(packages)))
    if tools:
        top += "\n\n" + args.top_pointer
    top += "\n\n" + footer + "\n"
    reply = ("%s%s\n\n%s\n\n%s\n" % (
        args.reply_intro, " Class names leave out `%s`" % prefix if prefix else "", "\n".join(tools), footer))
    final = key + "\n\n" + how + "\n\n" + footer + "\n"
    for name, body in (("comment-top.md", top), ("comment-reply.md", reply), ("comment-key.md", final)):
        if name == "comment-reply.md" and not tools:
            continue
        (out / name).write_text(body, encoding="utf-8")
        print(name, len(body), "chars", "(over the 65,536 limit!)" if len(body) > 65536 else "")


main()
