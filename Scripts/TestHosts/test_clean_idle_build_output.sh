#!/usr/bin/env bash
# Checks clean_idle_build_output.py, and that with_build_slot.sh starts it, on throwaway worktree folders.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
root="$tmp/trees"; dir="$tmp/slots"; mkdir -p "$root" "$dir"
make() { # name: a repo with one project, built 8 hours ago, and a tracked bin folder elsewhere
  local t="$root/$1"; mkdir -p "$t/app/bin/Debug" "$t/app/obj" "$t/tool/bin" "$t/docs/bin"
  touch "$t/app/app.csproj" "$t/tool/tool.csproj"; echo x > "$t/app/bin/Debug/app.dll"; echo x > "$t/app/obj/a.json"
  echo keep > "$t/tool/bin/tracked.txt"; echo keep > "$t/docs/bin/note.txt"
  git -C "$t" init -q; git -C "$t" add app/app.csproj tool
  find "$t" -exec touch -d '8 hours ago' {} +
}
for n in idle recent busy waiting; do make "$n"; done
touch "$root/recent/app/bin/Debug/app.dll"
printf '%s\n' "$(cygpath -m "$root" 2>/dev/null || echo "$root")" > "$dir/clean-root"
export OASIS_BUILD_SLOT_DIR="$dir" OASIS_BUILD_SLOT_POLL_SECONDS=1
(cd "$root/busy" && exec sleep 25) & holder=$!
echo "cd $root/waiting" > "$tmp/job.sh"; echo "sleep 12" >> "$tmp/job.sh"
bash "$here/with_build_slot.sh" later -- bash "$tmp/job.sh" 2>/dev/null & later=$!; sleep 2
rc=0; bash "$here/with_build_slot.sh" t -- bash -c "exit 3" 2>/dev/null || rc=$?
[ "$rc" = 3 ] || { echo "FAIL: exit code $rc, expected 3"; exit 1; }
for _ in $(seq 20); do grep -q 'free space' "$dir/clean.log" 2>/dev/null && break; sleep 1; done
fail() { echo "FAIL: $1"; cat "$dir/clean.log" "$dir/busy"; exit 1; }
[ ! -e "$root/idle/app/bin" ] && [ ! -e "$root/idle/app/obj" ] || fail "idle output was not deleted"
[ -f "$root/idle/tool/bin/tracked.txt" ] || fail "a tracked file was deleted"
[ -f "$root/idle/docs/bin/note.txt" ] || fail "a bin folder without a project was deleted"
for n in recent busy waiting; do [ -f "$root/$n/app/bin/Debug/app.dll" ] || fail "$n output was deleted"; done
kill "$holder" 2>/dev/null || true; wait "$later" || true
echo "PASS"
