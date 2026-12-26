#!/usr/bin/env bash
# Checks with_build_slot.sh in a private slot folder: first come first served, priority first, slot and ticket
# released, and the command's exit code kept.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
dir="$(mktemp -d)"
trap 'rm -rf "$dir"' EXIT
export OASIS_BUILD_SLOT_DIR="$dir" OASIS_BUILD_SLOTS=1 OASIS_BUILD_SLOT_POLL_SECONDS=1
slot() { bash "$here/with_build_slot.sh" "$@" 2>/dev/null; }

slot a -- bash -c "echo a >> '$dir/order'; sleep 4" & sleep 1
slot b -- bash -c "echo b >> '$dir/order'" & sleep 1
slot c -- bash -c "echo c >> '$dir/order'" & sleep 1
OASIS_BUILD_PRIORITY=1 slot p -- bash -c "echo p >> '$dir/order'" &
wait

order="$(tr '\n' ' ' < "$dir/order")"
[ "$order" = "a p b c " ] || { echo "FAIL: served in the order '$order', expected 'a p b c'"; exit 1; }
rc=0; slot f -- bash -c "exit 7" || rc=$?
[ "$rc" = 7 ] || { echo "FAIL: exit code $rc, expected 7"; exit 1; }
[ ! -e "$dir/slot1" ] && [ -z "$(ls -A "$dir/queue")" ] || { echo "FAIL: a slot or ticket was left behind"; exit 1; }
# A holder that is still being written is left alone; one whose process has gone is reclaimed.
mkdir "$dir/slot1"; : > "$dir/slot1/holder"
slot g -- true & waiter=$!; sleep 3
kill -0 "$waiter" 2>/dev/null && [ -d "$dir/slot1" ] || { echo "FAIL: a half-written slot was taken"; exit 1; }
printf '%s\n%s\n%s\n' 999999999 "$(date -u +%s)" gone > "$dir/slot1/holder"
wait "$waiter"
[ ! -e "$dir/slot1" ] || { echo "FAIL: an abandoned slot was not reclaimed"; exit 1; }

# A setting the script cannot use is refused; the command is never run without a slot.
rc=0; OASIS_BUILD_SLOT_POLL_SECONDS=0.2 slot h -- bash -c "echo ran > '$dir/ran'" || rc=$?
[ "$rc" = 2 ] && [ ! -e "$dir/ran" ] || { echo "FAIL: a bad setting was accepted"; exit 1; }

# Builds starting and finishing together never overlap on one slot: each start is followed by its own end.
for n in 1 2 3 4 5 6; do
  slot "s$n" -- bash -c "echo in >> '$dir/held'; sleep 1; echo out >> '$dir/held'" &
done
wait
held="$(tr '\n' ' ' < "$dir/held")"
[ "$held" = "in out in out in out in out in out in out " ] || { echo "FAIL: overlap or a build never ran: $held"; exit 1; }
echo "PASS"
