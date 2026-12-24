#!/usr/bin/env bash
# Run one build or test command while holding one of a fixed number of shared build slots.
#
# Several agents and worktrees build on the same PC. Each dotnet build or test run uses
# about two cores even with -m:2, so too many at once saturates the CPU. Every build or
# test command goes through this wrapper; editing code needs no slot.
#
# Usage:
#   Scripts/TestHosts/with_build_slot.sh <owner-label> -- <command> [args...]
# Example:
#   Scripts/TestHosts/with_build_slot.sh b22b -- dotnet test path/To.UnitTests -m:2 -nr:false -p:UseSharedCompilation=false
#
# Settings (environment):
#   OASIS_BUILD_SLOTS               number of slots (default 2)
#   OASIS_BUILD_SLOT_DIR            shared slot folder (default $HOME/.oasis-build-slots)
#   OASIS_BUILD_SLOT_STALE_SECONDS  a slot held longer than this is treated as abandoned (default 7200)
#   OASIS_BUILD_SLOT_POLL_SECONDS   wait between attempts while all slots are busy (default 15)
#
#   OASIS_BUILD_PRIORITY            1 puts this build ahead of the normal queue (Tech Lead only)
#
# Builds are served in the order they asked. Each one holds a ticket in <slot dir>/queue until it gets a slot; a ticket
# whose process has gone is removed.
#
# A slot is a folder created with mkdir, which is atomic. The holder file records the
# process id, start time and owner. A slot whose holder process has gone, or which is older
# than the stale limit, is reclaimed. The slot is released when the command exits.
set -euo pipefail

if [ "$#" -lt 3 ] || [ "$2" != "--" ]; then
  echo "usage: $0 <owner-label> -- <command> [args...]" >&2
  exit 2
fi

owner="$1"
shift 2

slots="${OASIS_BUILD_SLOTS:-2}"
dir="${OASIS_BUILD_SLOT_DIR:-$HOME/.oasis-build-slots}"
stale_seconds="${OASIS_BUILD_SLOT_STALE_SECONDS:-7200}"
poll_seconds="${OASIS_BUILD_SLOT_POLL_SECONDS:-15}"

# A value the arithmetic below cannot use would let the command run without a slot, so it is refused here.
for setting in "OASIS_BUILD_SLOTS=$slots" "OASIS_BUILD_SLOT_STALE_SECONDS=$stale_seconds" "OASIS_BUILD_SLOT_POLL_SECONDS=$poll_seconds"; do
  case "${setting#*=}" in ''|*[!0-9]*|0*) echo "${setting%%=*} must be a positive whole number" >&2; exit 2 ;; esac
done

mkdir -p "$dir/queue"

lane=5
[ "${OASIS_BUILD_PRIORITY:-0}" = "1" ] && lane=1
ticket="$dir/queue/$lane-$(date -u +%s%N)-$$"
printf '%s\n%s\n' "$$" "$owner" > "$ticket"

# Sets why to the reason the slot is abandoned, or returns 1 while it is in use.
abandoned() {
  local slot="$1" now pid started age
  now=$(date -u +%s)
  pid=$(sed -n 1p "$slot/holder" 2>/dev/null || true)
  started=$(sed -n 2p "$slot/holder" 2>/dev/null || true)
  case "$started" in ''|*[!0-9]*) started="" ;; esac
  if [ -n "$pid" ] && [ -n "$started" ]; then
    age=$(( now - started ))
    why="$(sed -n 3p "$slot/holder" 2>/dev/null || echo unknown), pid $pid, ${age}s"
    ! kill -0 "$pid" 2>/dev/null || [ "$age" -gt "$stale_seconds" ]
  else
    # No holder file yet, or one still being written: abandoned only if it stays like that for a minute.
    started=$(stat -c %Y "$slot" 2>/dev/null || echo "$now")
    why="no holder"
    [ $(( now - started )) -gt 60 ]
  fi
}

reclaim_if_abandoned() {
  local slot="$1" why="" lock="$dir/reclaim.lock"
  [ -d "$slot" ] && abandoned "$slot" || return 0
  # One reclaimer at a time, and the slot is read again inside the lock: by now another build may have reclaimed it
  # and taken it, and that new holder must not be removed.
  if ! mkdir "$lock" 2>/dev/null; then
    [ $(( $(date -u +%s) - $(stat -c %Y "$lock" 2>/dev/null || date -u +%s) )) -gt 60 ] && rmdir "$lock" 2>/dev/null
    return 0
  fi
  if [ -d "$slot" ] && abandoned "$slot"; then
    echo "with_build_slot: reclaiming abandoned $(basename "$slot") ($why)" >&2
    rm -rf "$slot"
  fi
  rmdir "$lock" 2>/dev/null || true
}

# Prints how many live builds are ahead of this one.
builds_ahead() {
  local entry pid ahead=0
  for entry in "$dir"/queue/*; do
    [ "$entry" = "$ticket" ] && break
    pid="${entry##*-}"
    if kill -0 "$pid" 2>/dev/null; then
      ahead=$(( ahead + 1 ))
    else
      rm -f "$entry"
    fi
  done
  echo "$ahead"
}

acquired=""
release() { rm -f "$ticket"; if [ -n "$acquired" ]; then rm -rf "$acquired"; fi; }
# Deletes old build output from idle worktrees, at most once an hour and in the background, so it never delays a build.
# Off unless <slot dir>/clean-root holds the path of the worktrees folder. Results go to <slot dir>/clean.log.
clean_idle_output() {
  local root stamp="$dir/last-clean" cleaner pid text script
  cleaner="$(dirname "${BASH_SOURCE[0]}")/clean_idle_build_output.py"
  [ -s "$dir/clean-root" ] && [ -f "$cleaner" ] || return 0
  [ -z "$(find "$stamp" -mmin -60 2>/dev/null)" ] || return 0
  touch "$stamp"
  root="$(head -n 1 "$dir/clean-root")"
  # Worktrees in use: any live process working in one, and any named by a running or waiting build or the script it runs.
  {
    readlink /proc/[0-9]*/cwd
    for pid in $(ls "$dir/queue" | sed 's/.*-//') $(sed -n 1p "$dir"/slot*/holder); do
      text="$(tr '\0' ' ' < "/proc/$pid/cmdline")" || continue
      printf '%s\n' "$text"
      for script in $(printf '%s' "$text" | grep -oE '[^ ]+\.sh'); do cat "$script"; done
    done
  } 2>/dev/null | tr '\\' '/' | grep -oE "$(basename "$root")/+[A-Za-z0-9._-]+" | sed 's#.*/##' | sort -u > "$dir/busy"
  nohup "$([ -n "$(command -v py)" ] && echo py || echo python3)" "$cleaner" "$root" --busy-file "$dir/busy" --apply \
    > "$dir/clean.log" 2>&1 < /dev/null &
}

trap 'release; clean_idle_output || true' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
waited=0
while [ -z "$acquired" ]; do
  ahead=$(builds_ahead)
  # Only as many builds as there are free slots may try, so the first in line is never beaten to a slot.
  free=0
  for i in $(seq "$slots" -1 1); do [ -d "$dir/slot$i" ] || free=$(( free + 1 )); done
  for i in $(seq "$slots" -1 1); do
    slot="$dir/slot$i"
    if [ "$ahead" -lt "$free" ] && mkdir "$slot" 2>/dev/null; then
      printf '%s\n%s\n%s\n' "$$" "$(date -u +%s)" "$owner" > "$slot/holder"
      acquired="$slot"
      break
    fi
    reclaim_if_abandoned "$slot"
  done
  if [ -z "$acquired" ]; then
    if [ "$waited" -eq 0 ]; then
      echo "with_build_slot: waiting for a build slot, $ahead ahead ($owner)" >&2
    fi
    sleep "$poll_seconds"
    waited=$(( waited + poll_seconds ))
  fi
done

rm -f "$ticket"

echo "with_build_slot: $owner holds $(basename "$acquired") after ${waited}s" >&2
"$@"
