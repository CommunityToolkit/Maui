#!/usr/bin/env bash
# Render a notes file with GitHub's own markdown renderer (creates nothing on GitHub) to check <details>/<dl> nesting.
# Usage: render-check.sh <notes.md> <owner/repo> > out.html
set -e
[ $# -eq 2 ] || { echo "Usage: render-check.sh <notes.md> <owner/repo> > out.html" >&2; exit 2; }
jq -n --rawfile t "$1" --arg c "$2" '{text:$t,mode:"gfm",context:$c}' | gh api markdown --input -
