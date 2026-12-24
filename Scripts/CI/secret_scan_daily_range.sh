#!/usr/bin/env bash
# Git log options for the daily catch-up secret scan: what reached Development and master since the last
# successful daily scan. Used by .github/workflows/gitleaks-daily.yml.
#
# Usage: secret_scan_daily_range.sh PREVIOUS_TIPS NEW_TIPS [FALLBACK_SINCE]
#   PREVIOUS_TIPS   commit ids the last successful scan covered, one per line (may not exist)
#   NEW_TIPS        written with the ids this scan covers
#   FALLBACK_SINCE  commit date to start from when no previous id is usable (default: 7 days ago)
# Prints the log options on stdout.
set -euo pipefail

previous=$1
new=$2
# No spaces or quotes: gitleaks splits its log options on spaces.
since=$(date -u -d "${3:-7 days ago}" +%Y-%m-%dT%H:%M:%SZ)

{ git rev-parse --verify origin/Development^{commit}; git rev-parse --verify origin/master^{commit}; } > "$new"

exclude=""
if [ -f "$previous" ]; then
  while read -r sha; do
    if [[ "$sha" =~ ^[0-9a-f]{40}$ ]] && git cat-file -e "$sha^{commit}" 2>/dev/null; then
      exclude="$exclude ^$sha"
    fi
  done < <(tr -d '\r' < "$previous")
fi

if [ -n "$exclude" ]; then
  echo "origin/Development origin/master$exclude"
else
  echo "No previous scan to start from; scanning commits since: $since" >&2
  echo "--since=$since origin/Development origin/master"
fi
