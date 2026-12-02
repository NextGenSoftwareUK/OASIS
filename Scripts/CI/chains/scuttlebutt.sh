#!/usr/bin/env bash
# Starts the repository's Scuttlebutt storage service (one signed feed, loopback HTTP, bearer token) and writes the harness settings to $1.
set -euo pipefail
settings="$1"
service="$PWD/Providers/Network/NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS/StorageService"
data="$RUNNER_TEMP/ssb"
mkdir -p "$data"
npm ci --prefix "$service" --no-audit --no-fund
token="$(openssl rand -hex 32)"
OASIS_SSB_STORAGE_TOKEN="$token" nohup node "$service/storage-service.cjs" "$data/feed" 18904 >"$data/service.log" 2>&1 &
for attempt in $(seq 1 90); do
  if grep -q ready "$data/service.log"; then break; fi
  [[ "$attempt" != 90 ]] || { cat "$data/service.log"; exit 1; }
  sleep 2
done
printf 'OASIS_SSB_SERVICE=http://127.0.0.1:18904\nOASIS_SSB_STORAGE_TOKEN=%s\n' "$token" > "$settings"
