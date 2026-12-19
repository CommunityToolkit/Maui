#!/usr/bin/env bash
# Bounded CI watcher. Returns within MAX seconds so an agent's prompt cache stays warm.
# Usage: ci-wait.sh <owner/repo> <run id> [<max seconds, default 270>] [early|complete] [<file of failed job names already reported>]
# Prints COMPLETED, NEW_FAILURES (then one job name per line, also appended to the file), STILL_RUNNING or GH_ERROR <message>. Exits 0.
# Why early mode: a long matrix often shows a broken job hours before the run ends, so review a failed job at once.
# Why the script records the names itself: a reworded list would make every later call report the same jobs again.
# Why GH_ERROR: a wrong run id or lost login must not look like a run that is merely still going.
repo=${1:?usage: ci-wait.sh <owner/repo> <run id> [max seconds] [early|complete] [seen-file]}
run=${2:?run id}
max=${3:-270}
mode=${4:-early}
seen=${5:-}
poll_seconds=${POLL_SECONDS:-120}
start=$SECONDS
polled=0
last_error=
while true; do
  json=$(gh run view "$run" -R "$repo" --json status,jobs 2>/dev/null)
  if [ -n "$json" ]; then
    polled=1
    if [ "$(printf '%s' "$json" | jq -r .status)" = completed ]; then echo COMPLETED; exit 0; fi
    if [ "$mode" = early ]; then
      failed=$(printf '%s' "$json" | jq -r '.jobs[] | select(.conclusion=="failure" or .conclusion=="timed_out") | .name')
      if [ -n "$seen" ] && [ -s "$seen" ]; then failed=$(printf '%s\n' "$failed" | grep -vxF -f "$seen" || true); fi
      if [ -n "$failed" ]; then
        if [ -n "$seen" ]; then mkdir -p "$(dirname "$seen")"; printf '%s\n' "$failed" >> "$seen"; fi
        echo NEW_FAILURES; printf '%s\n' "$failed"; exit 0
      fi
    fi
  else
    last_error=$(gh run view "$run" -R "$repo" --json status 2>&1 >/dev/null | head -1)
  fi
  if [ $((SECONDS - start + poll_seconds)) -gt "$max" ]; then
    if [ "$polled" = 1 ]; then echo STILL_RUNNING; else echo "GH_ERROR $last_error"; fi
    exit 0
  fi
  sleep "$poll_seconds"
done
