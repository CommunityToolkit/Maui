#!/usr/bin/env bash
# Build one docs branch from several docs PR heads, with merge commits in PR-number order. Dry run unless --go.
# Usage: combine-docs-prs.sh <docs-clone> <base-branch> <new-branch> <pr number>... [--trailers <file>] [--go]
#   --trailers  lines "<pr number>=Name <id+login@users.noreply.github.com>"; each becomes a Co-authored-by trailer in that
#               PR's merge commit, so the docs repo's squash message credits every contributor.
# Merge commits keep every original commit and author. If a merge conflicts, the script stops: resolve it, commit, and
# rerun for the remaining PRs (they are skipped when their head is already merged).
set -e
[ $# -ge 4 ] || { sed -n '2,7p' "$0" >&2; exit 2; }
clone=$1; base=$2; branch=$3; shift 3
go=0; trailers=; prs=
while [ $# -gt 0 ]; do
  case "$1" in
    --go) go=1 ;;
    --trailers) shift; trailers=$1 ;;
    *) prs="$prs $1" ;;
  esac
  shift
done
sorted=$(for n in $prs; do echo "$n"; done | sort -n)
repo=$(cd "$clone" && gh repo view --json nameWithOwner --jq .nameWithOwner)
[ "$go" = 1 ] && git -C "$clone" fetch -q origin "$base"
echo "docs repo $repo, base origin/$base, new branch $branch"
for n in $sorted; do
  title=$(gh pr view "$n" -R "$repo" --json title --jq .title)
  echo "  would merge #$n: $title"
  [ "$go" = 1 ] || continue
  git -C "$clone" fetch -q origin "pull/$n/head:refs/pr/$n" 2>/dev/null || git -C "$clone" fetch -q origin "pull/$n/head" 
  if ! git -C "$clone" rev-parse -q --verify "refs/heads/$branch" >/dev/null; then git -C "$clone" checkout -q -b "$branch" "origin/$base"; else git -C "$clone" checkout -q "$branch"; fi
  if git -C "$clone" merge-base --is-ancestor "refs/pr/$n" HEAD 2>/dev/null; then echo "    already merged"; continue; fi
  msg="Merge $repo#$n: $title"
  if [ -n "$trailers" ] && grep -q "^$n=" "$trailers"; then
    msg="$msg"$'\n'
    while IFS= read -r line; do msg="$msg"$'\n'"Co-authored-by: ${line#*=}"; done < <(grep "^$n=" "$trailers")
  fi
  git -C "$clone" merge --no-ff -m "$msg" "refs/pr/$n" || { echo "conflict merging #$n: resolve, commit, rerun" >&2; exit 1; }
done
[ "$go" = 1 ] || echo "dry run: nothing changed. Add --go to merge."
