#!/usr/bin/env bash
# Starts Marqo (pinned by digest) on the port the MarqoOASIS harness defaults to (8882).
set -euo pipefail
: > "$1"
docker run -d --name marqo -p 127.0.0.1:8882:8882 docker.io/marqoai/marqo@sha256:4f27a71cb8f1a0447c123735ff848cf117ffb53291b109f94fdfba5b3c2b8c2d >/dev/null
for attempt in $(seq 1 300); do
  if curl -fsS http://127.0.0.1:8882/indexes >/dev/null; then exit 0; fi
  sleep 2
done
docker logs --tail 40 marqo
exit 1
