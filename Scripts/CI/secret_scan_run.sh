#!/usr/bin/env bash
# Runs gitleaks over a commit range and fails when the scan could not run, not only when it finds something.
# Used by .github/workflows/gitleaks.yml and gitleaks-daily.yml.
#
# Usage: secret_scan_run.sh REPORT [LOG_OPTS]     (run from the repository root; empty LOG_OPTS = all history)
#   GITLEAKS        command that starts gitleaks (default: gitleaks)
#   GITLEAKS_REPO   the repository's path as that command sees it (default: .)
# Exit: 0 clean, 1 findings, 2 the scan could not run.
set -uo pipefail

# git can fail to read a merge's remerge-diff through the commit-graph cache, so read without it.
# A container scanner gets these with: -e GIT_CONFIG_COUNT -e GIT_CONFIG_KEY_0 -e GIT_CONFIG_VALUE_0
export GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0=core.commitGraph GIT_CONFIG_VALUE_0=false

report=$1
opts=${2:-}
repo=${GITLEAKS_REPO:-.}
read -r -a scanner <<< "${GITLEAKS:-gitleaks}"

args=(git "$repo" --redact --no-banner --no-color --report-format json --report-path "$repo/$report" --exit-code 1)
[ -z "$opts" ] || args+=("--log-opts=$opts")

log=$(mktemp)
trap 'rm -f "$log"' EXIT
code=0
"${scanner[@]}" "${args[@]}" > "$log" 2>&1 || code=$?
cat "$log"

broken() { echo "::error::The scan could not run: $1"; exit 2; }
if grep -qE 'stderr is not empty|failed to scan| (ERR|FTL) ' "$log"; then broken "gitleaks reported an error"; fi
[ "$code" -le 1 ] || broken "gitleaks exited with $code"

# Commits that add text must be counted. A merge pass legitimately counts none.
if [ -n "$opts" ] && [[ "$opts" != *--merges* ]]; then
  # shellcheck disable=SC2086
  numstat=$(git log --format= --numstat --no-merges $opts) || broken "git could not read the range"
  if awk '$1 ~ /^[0-9]+$/ && $1 > 0 { found = 1 } END { exit !found }' <<< "$numstat" \
    && grep -qE '(^| )0 commits scanned' "$log"; then
    broken "the range adds content but no commit was scanned"
  fi
fi
exit "$code"
