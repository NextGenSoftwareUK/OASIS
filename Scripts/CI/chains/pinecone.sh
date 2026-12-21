#!/usr/bin/env bash
# Starts Pinecone Local (pinned by digest) with one serverless dense index of dimension 1 and writes the Pinecone harness settings to $1.
set -euo pipefail
settings="$1"
# Registries occasionally fail a pull; retry it before giving up.
pull() { for attempt in 1 2 3 4; do docker pull -q "$1" && return 0; sleep 15; done; return 1; }
pull ghcr.io/pinecone-io/pinecone-index@sha256:d60708292452e1e1d0740da86f653706a73b3682f302e1f0c18908f59e7ec7e0
docker run -d --name pinecone --network host -e PORT=15081 -e INDEX_TYPE=serverless -e VECTOR_TYPE=dense -e DIMENSION=1 -e METRIC=cosine \
  ghcr.io/pinecone-io/pinecone-index@sha256:d60708292452e1e1d0740da86f653706a73b3682f302e1f0c18908f59e7ec7e0 >/dev/null
for attempt in $(seq 1 90); do
  if curl -fsS -X POST -H 'Api-Key: pclocal' -H 'X-Pinecone-API-Version: 2026-07' -H 'Content-Type: application/json' -d '{}' \
       http://127.0.0.1:15081/describe_index_stats | grep -q '"dimension":1'; then break; fi
  [[ "$attempt" != 90 ]] || { docker logs --tail 40 pinecone; exit 1; }
  sleep 2
done
printf 'PINECONE_URL=http://127.0.0.1:15081\nPINECONE_API_KEY=pclocal\n' > "$settings"
