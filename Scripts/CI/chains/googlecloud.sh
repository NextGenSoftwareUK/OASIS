#!/usr/bin/env bash
# Starts the three Google emulators the provider uses (fake-gcs-server for Storage, the Firestore emulator jar for Firestore and the
# BigQuery emulator, all pinned) and writes the Google Cloud harness settings to $1. No Google project or credentials are involved.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/google"
mkdir -p "$dir"
docker run -d --name fake-gcs -p 127.0.0.1:4443:4443 fsouza/fake-gcs-server:1.53.1 -scheme http -port 4443 -public-host 127.0.0.1:4443 >/dev/null
docker run -d --name bigquery -p 127.0.0.1:9050:9050 ghcr.io/goccy/bigquery-emulator:0.8.1 --project=demo --dataset=oasis_data >/dev/null
curl -fsSL 'https://storage.googleapis.com/firebase-preview-drop/emulator/cloud-firestore-emulator-v1.22.0.jar' -o "$dir/firestore.jar"
echo '9b6498b7f62714d67f48f59b3818883cd682dbcd46b9f59511de81c97bb5166c  firestore.jar' | (cd "$dir" && sha256sum -c)
(cd "$dir" && nohup java -Xms128m -Xmx1g -jar firestore.jar --host 127.0.0.1 --port 18080 --webchannel_port 18081 --websocket_port 18082 --project_id demo >"$dir/firestore.log" 2>&1 &)
curl -sS --retry 40 --retry-all-errors --retry-delay 2 --max-time 5 http://127.0.0.1:18080/ >/dev/null || { cat "$dir/firestore.log"; exit 1; }
curl -sS --retry 20 --retry-all-errors --retry-delay 2 --max-time 5 http://127.0.0.1:4443/storage/v1/b >/dev/null
curl -fsS -X POST -H 'Content-Type: application/json' -d '{"name":"oasis-storage"}' 'http://127.0.0.1:4443/storage/v1/b?project=demo' >/dev/null
curl -sS --retry 30 --retry-all-errors --retry-delay 1 --max-time 3 -f http://127.0.0.1:9050/bigquery/v2/projects/demo/datasets/oasis_data >/dev/null
printf 'STORAGE_EMULATOR_HOST=http://127.0.0.1:4443\nFIRESTORE_EMULATOR_HOST=127.0.0.1:18080\nBIGQUERY_EMULATOR_HOST=127.0.0.1:9050\nGOOGLECLOUDOASIS_PROJECTID=demo\nGOOGLECLOUDOASIS_BUCKETNAME=oasis-storage\nGOOGLECLOUDOASIS_BIGQUERYDATASETID=oasis_data\nGOOGLECLOUDOASIS_ENABLEBIGQUERY=false\n' > "$settings"
