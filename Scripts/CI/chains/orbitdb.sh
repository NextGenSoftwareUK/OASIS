#!/usr/bin/env bash
# Starts the repository's OrbitDB storage service (Helia + @orbitdb/core, loopback HTTP, bearer token) and writes the OrbitDB harness settings to $1.
set -euo pipefail
settings="$1"
service="$PWD/Providers/Other/NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS/StorageService"
data="$RUNNER_TEMP/orbitdb"
mkdir -p "$data"
npm ci --prefix "$service" --no-audit --no-fund
token="$(openssl rand -hex 32)"
OASIS_ORBITDB_STORAGE_TOKEN="$token" nohup node "$service/storage-service.mjs" "$data/db" 18900 >"$data/service.log" 2>&1 &
for attempt in $(seq 1 90); do
  if grep -q ready "$data/service.log"; then break; fi
  [[ "$attempt" != 90 ]] || { cat "$data/service.log"; exit 1; }
  sleep 2
done
printf 'ORBITDBOASIS_SERVICEURL=http://127.0.0.1:18900\nORBITDBOASIS_SERVICETOKEN=%s\nORBITDBOASIS_ENCRYPTIONKEY=%s\n' "$token" "$(head -c 32 /dev/urandom | base64 -w0)" > "$settings"
