#!/usr/bin/env bash
# Compare a SKILL.md's metadata.version with the latest release of its metadata.source.
# Usage: check-skill-update.sh <path to SKILL.md>
# Prints one line: UP_TO_DATE <version> | NEWER <version> <url> | SKIPPED <reason>. Always exits 0.
skill=${1:-}
[ -f "$skill" ] || { echo "SKIPPED no SKILL.md given"; exit 0; }
front=$(awk '/^---[[:space:]]*$/{n++; next} n==1{print} n>=2{exit}' "$skill")
version=$(printf '%s\n' "$front" | sed -n 's/^[[:space:]]*version:[[:space:]]*"\{0,1\}\([^"]*\)"\{0,1\}[[:space:]]*$/\1/p' | head -1)
source_repo=$(printf '%s\n' "$front" | sed -n 's/^[[:space:]]*source:[[:space:]]*"\{0,1\}\([^"]*\)"\{0,1\}[[:space:]]*$/\1/p' | head -1)
[ -n "$version" ] && [ -n "$source_repo" ] || { echo "SKIPPED no metadata.version or metadata.source"; exit 0; }
command -v gh >/dev/null 2>&1 || { echo "SKIPPED gh not installed"; exit 0; }
latest=$(gh api "repos/$source_repo/releases/latest" --jq '.tag_name + " " + .html_url' 2>/dev/null) || { echo "SKIPPED no release found for $source_repo"; exit 0; }
tag=${latest%% *}; url=${latest#* }
latest_version=${tag#v}
if [ "$latest_version" = "$version" ]; then
  echo "UP_TO_DATE $version"
else
  newest=$(printf '%s\n%s\n' "$version" "$latest_version" | sort -t. -k1,1n -k2,2n -k3,3n | tail -1)
  if [ "$newest" = "$latest_version" ]; then echo "NEWER $latest_version $url"; else echo "UP_TO_DATE $version (ahead of the latest release $latest_version)"; fi
fi
exit 0
