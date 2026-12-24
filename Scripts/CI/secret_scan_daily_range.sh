#!/usr/bin/env bash
# Git log options for the daily catch-up secret scan: what reached Development and master since the last
# successful daily scan. Used by .github/workflows/gitleaks-daily.yml.
#
# Usage: secret_scan_daily_range.sh PREVIOUS_TIPS NEW_TIPS
#   PREVIOUS_TIPS   commit ids the last successful scan covered, one per line (may not exist)
#   NEW_TIPS        written with the ids this scan covers
# Prints the log options on stdout. The scan never starts later than the fixed commits below (the tips of
# Development and master on 17 December 2026), so work is only ever scanned again, never skipped.
# SCAN_START overrides them for the test.
set -euo pipefail

previous=$1
new=$2
start=${SCAN_START:-3b8c97c1a4183f0afe6ada7b9540bd43f160ca68 febcb88764cb7370edb13182d7a7e4051f8be7fd}

{ git rev-parse --verify "origin/Development^{commit}"; git rev-parse --verify "origin/master^{commit}"; } > "$new"

exclude=""
for sha in $start; do
  git cat-file -e "$sha^{commit}" || { echo "Starting commit $sha is missing" >&2; exit 1; }
  exclude="$exclude ^$sha"
done
if [ -f "$previous" ]; then
  while read -r sha; do
    if [[ "$sha" =~ ^[0-9a-f]{40}$ ]] && git cat-file -e "$sha^{commit}" 2>/dev/null; then
      exclude="$exclude ^$sha"
    fi
  done < <(tr -d '\r' < "$previous")
fi

echo "origin/Development origin/master$exclude"
