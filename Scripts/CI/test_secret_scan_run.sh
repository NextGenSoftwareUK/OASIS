#!/usr/bin/env bash
# Checks secret_scan_run.sh with a real gitleaks against a throwaway repository.
# Uses the image in GITLEAKS_IMAGE when set (CI), otherwise the gitleaks on PATH.
set -euo pipefail
script="$(cd "$(dirname "$0")" && pwd)/secret_scan_run.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
chmod 755 "$work"
cd "$work"
if [ -n "${GITLEAKS_IMAGE:-}" ]; then
  export GITLEAKS="docker run --rm -e GIT_CONFIG_COUNT -e GIT_CONFIG_KEY_0 -e GIT_CONFIG_VALUE_0 -v $work:/repo $GITLEAKS_IMAGE" GITLEAKS_REPO=/repo
fi
git init -q .
git config user.email ci@example.invalid
git config user.name ci
git config core.autocrlf false
commit() { git add -A; git commit -q --allow-empty -m "$1"; git rev-parse HEAD; }
expect() { # name exit-code log-options
  local got=0
  bash "$script" report.json "$3" > out.txt 2>&1 || got=$?
  [ "$got" = "$2" ] || { echo "FAIL $1: expected exit $2, got $got"; cat out.txt; exit 1; }
  echo "ok $1"
}
printf 'out.txt\nreport.json\n' > .git/info/exclude
# A random value made on the spot; it exists only in this temporary repository.
made_up() { printf 'api_key = "%s"\n' "$(od -An -v -N48 -tx1 /dev/urandom | tr -d ' \n')"; }

echo one > file.txt
base=$(commit base)
echo two >> file.txt
clean=$(commit clean)
expect "a clean range passes" 0 "$base..$clean"
expect "an empty range passes" 0 "$clean..$clean"
expect "a range that does not exist fails" 2 "0000000000000000000000000000000000000001..$clean"

made_up > added.txt
found=$(commit found)
expect "a made-up value fails the scan" 1 "$clean..$found"

# A value added only while resolving a merge.
git checkout -q -b side "$clean"
echo side > side.txt
side=$(commit side)
git checkout -q -b main "$clean"
echo main > main.txt
commit main > /dev/null
git merge -q --no-commit --no-ff "$side" > /dev/null 2>&1
made_up > resolved.txt
merged=$(commit merged)
expect "the ordinary pass does not see merge-only content" 0 "$clean..$merged"
expect "the merge pass finds merge-only content" 1 "--merges --remerge-diff $clean..$merged"
