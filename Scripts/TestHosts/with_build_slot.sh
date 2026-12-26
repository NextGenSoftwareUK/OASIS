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
#   OASIS_BUILD_SLOTS               number of slots (default 3)
#   OASIS_BUILD_SLOT_DIR            shared slot folder (default $HOME/.oasis-build-slots)
#   OASIS_BUILD_SLOT_STALE_SECONDS  a slot held longer than this is treated as abandoned (default 7200)
#   OASIS_BUILD_SLOT_POLL_SECONDS   wait between attempts while all slots are busy (default 15)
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

slots="${OASIS_BUILD_SLOTS:-3}"
dir="${OASIS_BUILD_SLOT_DIR:-$HOME/.oasis-build-slots}"
stale_seconds="${OASIS_BUILD_SLOT_STALE_SECONDS:-7200}"
poll_seconds="${OASIS_BUILD_SLOT_POLL_SECONDS:-15}"

case "$slots" in ''|*[!0-9]*|0) echo "OASIS_BUILD_SLOTS must be a positive integer" >&2; exit 2 ;; esac

mkdir -p "$dir"

reclaim_if_abandoned() {
  local slot="$1" now pid started age
  now=$(date -u +%s)
  if [ -f "$slot/holder" ]; then
    pid=$(sed -n 1p "$slot/holder" 2>/dev/null || true)
    started=$(sed -n 2p "$slot/holder" 2>/dev/null || true)
    case "$started" in ''|*[!0-9]*) started=0 ;; esac
    age=$(( now - started ))
    if [ -z "$pid" ] || ! kill -0 "$pid" 2>/dev/null || [ "$age" -gt "$stale_seconds" ]; then
      echo "with_build_slot: reclaiming abandoned $(basename "$slot") ($(sed -n 3p "$slot/holder" 2>/dev/null || echo unknown), pid ${pid:-none}, ${age}s)" >&2
      rm -rf "$slot"
    fi
  else
    # Created but no holder file yet: only reclaim if it has been like that for a minute.
    started=$(stat -c %Y "$slot" 2>/dev/null || echo "$now")
    if [ $(( now - started )) -gt 60 ]; then
      rm -rf "$slot"
    fi
  fi
}

acquired=""
waited=0
while [ -z "$acquired" ]; do
  for i in $(seq 1 "$slots"); do
    slot="$dir/slot$i"
    if mkdir "$slot" 2>/dev/null; then
      printf '%s\n%s\n%s\n' "$$" "$(date -u +%s)" "$owner" > "$slot/holder"
      acquired="$slot"
      break
    fi
    reclaim_if_abandoned "$slot"
  done
  if [ -z "$acquired" ]; then
    if [ "$waited" -eq 0 ]; then
      echo "with_build_slot: all $slots build slots busy, waiting ($owner)" >&2
    fi
    sleep "$poll_seconds"
    waited=$(( waited + poll_seconds ))
  fi
done

release() { rm -rf "$acquired"; }
trap release EXIT
trap 'release; exit 130' INT
trap 'release; exit 143' TERM

echo "with_build_slot: $owner holds $(basename "$acquired") after ${waited}s" >&2
"$@"
