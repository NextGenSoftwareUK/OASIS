#!/usr/bin/env bash
# Checks secret_scan_daily_range.sh against a throwaway repository.
set -euo pipefail
script="$(cd "$(dirname "$0")" && pwd)/secret_scan_daily_range.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
git init -q .
git config user.email ci@example.invalid
git config user.name ci
commit() { git commit -q --allow-empty -m "$1"; git rev-parse HEAD; }
publish() { git update-ref "refs/remotes/origin/$1" "$2"; }
count() { eval "git rev-list --count $1"; }
check() { [ "$2" = "$3" ] || { echo "FAIL $1: expected $3, got $2"; exit 1; }; echo "ok $1"; }

base=$(commit base)
publish master "$base"
publish Development "$base"

export SCAN_START="$base"

# First run: no previous list, so it starts from the fixed commits.
old=$(commit "after the start")
publish Development "$old"
opts=$(bash "$script" none tips1)
check "first run starts from the fixed commits" "$(count "$opts")" 1

# Commits tagged to skip CI reach Development, and one reaches master.
a=$(commit "docs [skip ci]")
b=$(commit "more [skip ci]")
publish Development "$b"
publish master "$a"
opts=$(bash "$script" tips1 tips2)
check "scans what arrived since the last success" "$(count "$opts")" 2

# A failed day does not move the starting point.
c=$(commit "next day")
publish Development "$c"
opts=$(bash "$script" tips1 tips3)
check "a failed day is covered again" "$(count "$opts")" 3

# Nothing new.
opts=$(bash "$script" tips3 tips4)
check "nothing new scans nothing" "$(count "$opts")" 0

# Ids that no longer exist leave only the fixed start.
printf '%040d\n' 1 > gone
opts=$(bash "$script" gone tips5)
check "unknown ids start from the fixed commits" "$(count "$opts")" 4
