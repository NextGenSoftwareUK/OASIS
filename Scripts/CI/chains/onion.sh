#!/usr/bin/env bash
# Publishes one OASIS storage service as an onion service on a private loopback Tor network (3 authorities, 2 relays,
# 1 client; the OnionOASIS conformance fixture), never the public Tor network, and writes the ONION harness settings to $1.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/onion"
mkdir -p "$fixture"
# Mask the packaged system Tor before installing so it never starts and joins the public network.
sudo systemctl mask tor.service tor@default.service
sudo apt-get install -y -q tor
service_dir="$PWD/Providers/Other/NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS/StorageService"
npm ci --prefix "$service_dir" --no-audit --no-fund
token="$(openssl rand -hex 32)"
OASIS_ORBITDB_STORAGE_TOKEN="$token" nohup node "$service_dir/storage-service.mjs" "$fixture/store" 18931 >"$fixture/store.log" 2>&1 &
for attempt in $(seq 1 60); do
  if grep -q ready "$fixture/store.log"; then break; fi
  [[ "$attempt" != 60 ]] || { cat "$fixture/store.log"; exit 1; }
  sleep 2
done
Providers/Other/TestProjects/NextGenSoftware.OASIS.API.Providers.OnionOASIS.IntegrationTests/Fixture/start-loopback-tor-network.sh \
  "$fixture" 19150 store=18931
printf 'ONION_SERVICE_URL=http://%s\nONION_SERVICE_TOKEN=%s\nONION_SOCKS_HOST=127.0.0.1\nONION_SOCKS_PORT=19150\n' \
  "$(cat "$fixture/tor/store.onion")" "$token" > "$settings"
