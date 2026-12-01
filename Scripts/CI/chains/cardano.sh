#!/usr/bin/env bash
# Starts a local Cardano devnet (yaci-devkit) and Kubo and writes the harness settings to $1.
# The same setup as the Cardano storage verification; the harness funds its own throwaway key from the devnet.
set -euo pipefail
settings="$1"
docker run -d --name kubo -p 127.0.0.1:5001:5001 \
  ipfs/kubo@sha256:97ece99cfccea95613ab3634f761d0200e9e8b1f49294b5428e19b5b9056759d daemon --offline >/dev/null
devkit="$(mktemp -d "$RUNNER_TEMP/yaci.XXXXXXXX")"
(cd "$devkit" && nohup npx --yes @bloxbean/yaci-devkit@0.12.0 up --enable-yaci-store > "$devkit/devkit.log" 2>&1 &)
for attempt in $(seq 1 180); do
  if curl -fsS http://127.0.0.1:8080/api/v1/blocks/latest >/dev/null 2>&1 &&
     curl -fsS -X POST http://127.0.0.1:5001/api/v0/version >/dev/null 2>&1; then break; fi
  if [[ "$attempt" == 180 ]]; then tail -40 "$devkit/devkit.log"; exit 1; fi
  sleep 2
done
printf '%s\n' "OASIS_LOCAL_CARDANO_API=http://127.0.0.1:8080/api/v1" "OASIS_LOCAL_CARDANO_KUBO=http://127.0.0.1:5001" \
  "OASIS_LOCAL_CARDANO_TOPUP_URL=http://127.0.0.1:10000/local-cluster/api/addresses/topup" > "$settings"
