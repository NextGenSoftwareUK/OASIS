#!/usr/bin/env bash
# Starts a disposable Gaia hub and reader (v2.8.1, pinned by digest, disk driver) and writes the BlockStack harness settings to $1.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/gaia"
mkdir -p "$dir/disk"
chmod 777 "$dir/disk"
echo '{"port":8008,"diskSettings":{"storageRootDirectory":"/gaia-disk"}}' > "$dir/reader.json"
echo '{"port":4000,"serverName":"127.0.0.1:4000","driver":"disk","readURL":"http://127.0.0.1:8008/","diskSettings":{"storageRootDirectory":"/gaia-disk"},"proofsConfig":{"proofsRequired":0},"requireCorrectHubUrl":false}' > "$dir/hub.json"
docker run -d --name gaia-reader --network host -v "$dir/disk:/gaia-disk" -v "$dir/reader.json:/config.json:ro" -e CONFIG_PATH=/config.json \
  blockstack/gaia-reader@sha256:11c3be163e58b9ebc4b99f00dbb43395f20019ee576da69348f09f560f7b30eb >/dev/null
docker run -d --name gaia-hub --network host -v "$dir/disk:/gaia-disk" -v "$dir/hub.json:/config.json:ro" -e CONFIG_PATH=/config.json \
  blockstack/gaia-hub@sha256:3da1e0d8b5e323cb1df49d604f1b320942a0978dea9b3cf62e8d2b683131de6d >/dev/null
for attempt in $(seq 1 60); do
  if curl -fsS http://127.0.0.1:4000/hub_info >/dev/null 2>&1 && curl -sS -o /dev/null http://127.0.0.1:8008/ 2>/dev/null; then break; fi
  [[ "$attempt" != 60 ]] || { docker logs --tail 40 gaia-hub; docker logs --tail 20 gaia-reader; exit 1; }
  sleep 1
done
printf 'OASIS_GAIA_HUB=http://127.0.0.1:4000\n' > "$settings"
