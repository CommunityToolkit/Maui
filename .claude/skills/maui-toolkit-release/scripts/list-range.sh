#!/usr/bin/env bash
# Collect everything about the range PREV..TARGET into an output folder. Creates nothing on GitHub.
# Usage: list-range.sh <owner/repo> <prev-tag> <target-sha-or-branch> <outdir> [<clone dir>]
# Without a clone dir, the current directory must be a clone of the repo. Pass the clone as the 5th argument when running from elsewhere.
# Set NO_FETCH=1 to skip the git fetch (read-only use of someone else's clone).
# Writes: main-commits.txt, merged-prs.json, direct-commits.txt, generated-notes.md
set -e
if [ $# -lt 4 ]; then echo "Usage: list-range.sh <owner/repo> <prev-tag> <target> <outdir> [<clone dir>]" >&2; exit 2; fi
repo=$1; prev=$2; target=$3; out=$4; clone=${5:-.}
mkdir -p "$out"
[ -n "${NO_FETCH:-}" ] || git -C "$clone" fetch -q origin --tags
case "$target" in *[!0-9a-f]*|"") target_ref="origin/$target" ;; *) target_ref=$target ;; esac
git -C "$clone" rev-parse -q --verify "$target_ref^{commit}" >/dev/null || target_ref=$target
git -C "$clone" log --first-parent --format='%h|%cI|%an|%s' "$prev..$target_ref" > "$out/main-commits.txt"
since=$(git -C "$clone" log -1 --format=%cI "$prev")
base=$(gh api "repos/$repo" --jq .default_branch)
gh pr list -R "$repo" --state merged --base "$base" --limit 1000 --search "merged:>=${since%%T*}" \
  --json number,title,author,labels,mergedAt,mergeCommit > "$out/merged-prs.json"
# PR numbers from squash subjects, "Merge pull request #N" subjects, and GitHub's commit-to-PR link (rebase merges)
here=$(cd "$(dirname "$0")" && pwd)
python3 "$here/range_prs.py" --clone "$clone" --range "$prev..$target_ref" --repo "$repo" --out "$out/commit-prs.txt"
# Why: the date filter also lists PRs merged after the target, which pkgmap.py cannot diff in a clone that lacks them.
numbers=$(awk -F'|' '$2 != "-" {print $2}' "$out/commit-prs.txt" | jq -R 'tonumber' | jq -s .)
jq --argjson n "$numbers" '[.[] | select(.number as $x | $n | index($x))]' "$out/merged-prs.json" > "$out/merged-prs.filtered" && mv "$out/merged-prs.filtered" "$out/merged-prs.json"
awk -F'|' '$2 == "-" {print}' "$out/commit-prs.txt" | cut -d'|' -f1,3- > "$out/direct-commits.txt"
gh api "repos/$repo/releases/generate-notes" -f tag_name="next" -f target_commitish="$base" -f previous_tag_name="$prev" --jq .body > "$out/generated-notes.md" 2>/dev/null || echo "(generate-notes failed; skip)" > "$out/generated-notes.md"
echo "range $prev..$target_ref: $(wc -l < "$out/main-commits.txt" | tr -d ' ') first-parent commits, $(jq length "$out/merged-prs.json") merged PRs listed, $(wc -l < "$out/direct-commits.txt" | tr -d ' ') commits without a PR number"
echo "note: merged-prs.json holds the PRs found in the range; main-commits.txt is the authority for the range"
