#!/bin/bash
# Preflight for local builds and tests: the sibling holochain-client-csharp clone must be on the commit CI and Railway build.
# A clone on any other commit fails to compile ONODE.WebAPI (and everything referencing it) with misleading errors.
# Usage: Scripts/Testing/check_holochain_pin.sh [path to the clone]   (default C:/Source/holochain-client-csharp)
set -euo pipefail
repo="$(cd "$(dirname "$0")/../.." && pwd)"
clone="${1:-${HOLOCHAIN_CLIENT_DIR:-/c/Source/holochain-client-csharp}}"
pin="$(grep -E '^[A-Z_]*HOLOCHAIN[A-Z_]*COMMIT=' "$repo/Docker/oasis-dependency-versions.env" | cut -d= -f2 | tr -d '\r"')"
[[ "$pin" =~ ^[0-9a-f]{40}$ ]] || { echo "No single 40-character HOLOCHAIN commit in the dependency manifest." >&2; exit 2; }
head="$(git -C "$clone" rev-parse HEAD)"
if [[ "$head" != "$pin" ]]; then
  echo "holochain-client-csharp is on $head, the pin is $pin ($clone)." >&2
  exit 1
fi
echo "holochain-client-csharp matches the pin $pin."
