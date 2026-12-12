#!/usr/bin/env bash
# Starts the BigQuery emulator (goccy/bigquery-emulator, pinned) with one project and dataset and writes the BigQuery harness settings to $1.
set -euo pipefail
settings="$1"
docker run -d --name bigquery -p 127.0.0.1:9050:9050 ghcr.io/goccy/bigquery-emulator:0.8.1 --project=demo --dataset=app >/dev/null
for attempt in $(seq 1 60); do
  if curl -fsS http://127.0.0.1:9050/bigquery/v2/projects/demo/datasets/app >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 60 ]] || { docker logs --tail 40 bigquery; exit 1; }
  sleep 1
done
printf 'BIGQUERY_EMULATOR_HOST=127.0.0.1:9050\nBIGQUERY_PROJECT=demo\nBIGQUERY_DATASET=app\n' > "$settings"
