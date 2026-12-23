#!/usr/bin/env bash
# Print the tag-triggered build runs and whether any job waits at an environment (approval gate).
# Usage: [WORKFLOW="<workflow name>"] tag-build-watch.sh <owner/repo> <tag> [<tag>...]
# Run it about every 2 minutes from a shell loop or a cheap agent. Set WORKFLOW (the CI workflow's name, from the
# profile) when other workflows also run on tags; without it the newest run for the tag is shown.
[ $# -ge 2 ] || { echo "Usage: [WORKFLOW=<name>] tag-build-watch.sh <owner/repo> <tag> [<tag>...]" >&2; exit 2; }
repo=$1; shift
for tag in "$@"; do
  filter=()
  [ -n "${WORKFLOW:-}" ] && filter=(--workflow "$WORKFLOW")
  run=$(gh run list -R "$repo" --branch "$tag" ${filter[@]+"${filter[@]}"} --limit 1 --json databaseId,status,conclusion --jq 'if length==0 then "" else .[0] | "\(.databaseId) \(.status) \(.conclusion)" end' 2>/dev/null)
  if [ -z "$run" ]; then echo "$tag: no run yet"; continue; fi
  id=${run%% *}
  waiting=$(gh run view "$id" -R "$repo" --json jobs --jq '[.jobs[] | select(.status=="waiting") | .name] | join(", ")' 2>/dev/null)
  echo "$tag: run $id url=https://github.com/$repo/actions/runs/$id state=\"${run#* }\" waiting_jobs=\"${waiting}\""
done
