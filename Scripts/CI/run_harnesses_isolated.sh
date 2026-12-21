#!/usr/bin/env bash
# Runs the TestHarnesses named in HARNESS_ONLY with outbound traffic blocked (loopback only), so they can only reach
# the local network the job started. Usage: run_harnesses_isolated.sh <results directory> <settings file>
set -euo pipefail
out="$1"; settings="$2"
mkdir -p "$out"
sudo groupadd -f noegress
sudo iptables -I OUTPUT -m owner --gid-owner noegress ! -d 127.0.0.0/8 -j REJECT
sudo ip6tables -I OUTPUT -m owner --gid-owner noegress ! -d ::1/128 -j REJECT
restricted=(sudo setpriv --reuid="$(id -u)" --regid="$(getent group noegress | cut -d: -f3)" --clear-groups)
if "${restricted[@]}" timeout 20 curl -sS -o /dev/null https://github.com; then echo "egress block is not effective" >&2; exit 1; fi
mapfile -t chain < <(cat "$settings" 2>/dev/null)
"${restricted[@]}" env "${chain[@]}" PATH="$PATH" DOTNET_ROOT="${DOTNET_ROOT:-/usr/share/dotnet}" HOME="$HOME" \
  HARNESS_ONLY="${HARNESS_ONLY:?}" HARNESS_TIMEOUT="${HARNESS_TIMEOUT:-180}" python3 Scripts/CI/run_testharnesses.py "$out"
