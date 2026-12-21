#!/usr/bin/env bash
set -euo pipefail

project=$1
federation_test=$2
state=/var/tmp/oasis-cosmic-mongo
container=
mkdir -m 700 "$state"
cleanup() {
    if [[ -n "$container" ]]; then
        docker rm -f -v "$container" >/dev/null
    fi
    rm -rf -- "$state"
}
trap cleanup EXIT

container="$(docker create --label owner=mira-gpt --publish 127.0.0.1:27039:27039 \
    mongo:8.0.15 --port 27039 --replSet cosmicLinuxDemoRs --bind_ip_all)"
docker start "$container" >/dev/null
for attempt in {1..30}; do
    if docker exec "$container" mongosh --quiet --port 27039 --eval 'quit(db.adminCommand({ping:1}).ok === 1 ? 0 : 1)'; then
        break
    fi
    test "$attempt" -lt 30
    sleep 1
done

jq -n --arg id "$container" '{containerId:$id,port:27039,replica:"cosmicLinuxDemoRs"}' > "$state/store.json"
export OASIS_COSMIC_LINUX_MONGO_STATE="$state"
export OASIS_MONGO_REPLICA_SET_CONNECTION='mongodb://127.0.0.1:27039/?replicaSet=cosmicLinuxDemoRs&serverSelectionTimeoutMS=3000'

for test_class in LinuxMongoDemoEnvironmentTests "$federation_test"; do
    dotnet test "$project" --no-build --filter "FullyQualifiedName~$test_class" \
        --results-directory "$state" --logger "trx;LogFileName=$test_class.trx" -m:2 -nr:false
    python3 - "$state/$test_class.trx" <<'PY'
import sys
import xml.etree.ElementTree as ET

counters = ET.parse(sys.argv[1]).find(".//{*}Counters").attrib
if counters["total"] != "1" or counters["passed"] != "1":
    raise SystemExit(f"Expected one passing federation fixture test: {counters}")
PY
done
test -f "$state/replica-init.json"
test ! -e "$state/replica-init.pending.json"
