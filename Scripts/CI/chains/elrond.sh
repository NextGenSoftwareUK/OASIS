#!/usr/bin/env bash
# Starts the MultiversX chain simulator and an offline Kubo node (both pinned by digest), keeps the simulator producing blocks and writes
# the Elrond harness settings to $1. Simulator funds only.
set -euo pipefail
settings="$1"
docker run -d --name chainsimulator -p 127.0.0.1:18085:8085 docker.io/multiversx/chainsimulator@sha256:5e574583c1d69060244b87ced1daa408c961abe804aa11929fa999e321876f4d >/dev/null
docker run -d --name kubo -p 127.0.0.1:15001:5001 ipfs/kubo@sha256:97ece99cfccea95613ab3634f761d0200e9e8b1f49294b5428e19b5b9056759d daemon --offline >/dev/null
for attempt in $(seq 1 120); do
  if curl -fsS http://127.0.0.1:18085/network/config >/dev/null 2>&1 && curl -fsS -X POST http://127.0.0.1:15001/api/v0/version >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 120 ]] || { docker logs --tail 40 chainsimulator; exit 1; }
  sleep 2
done
chain="$(curl -fsS http://127.0.0.1:18085/network/config | jq -er '.data.config.erd_chain_id')"
# The simulator only advances when asked; produce a block every 500 ms for the rest of the job.
nohup setsid bash -c 'while true; do curl -fsS -X POST http://127.0.0.1:18085/simulator/generate-blocks/1 >/dev/null 2>&1; sleep 0.5; done' >/dev/null 2>&1 &
printf 'OASIS_MULTIVERSX_PROXY=http://127.0.0.1:18085\nOASIS_MULTIVERSX_CHAIN_ID=%s\nOASIS_MULTIVERSX_KUBO=http://127.0.0.1:15001\n' "$chain" > "$settings"
