#!/usr/bin/env bash
# Runs the HyperDrive database lane on this PC from an already built Release checkout: the HyperDrive Core unit tests
# and the account failover test against a real MongoDB and Neo4j in containers. It builds nothing.
#
# Usage: Scripts/TestHosts/run_database_lane_local.sh <checkout built in Release> [start-free-MB] [floor-MB] [failover-only]
#
# It waits (up to 60 minutes) for start-free-MB before Docker work, and removes its containers if free memory drops
# below floor-MB or free commit (physical plus page file) below 1024 MB. failover-only skips the unit tests.
# LANE_LOG=<file> keeps the failover test's full output, LANE_FILTER=<dotnet test filter> replaces the failover filter. Docker Desktop is left running. Exit 0 only when every requested test run passes.
set -uo pipefail
CHECKOUT="${1:?usage: run_database_lane_local.sh <checkout> [start-free-MB] [floor-MB]}"
START="${2:-4500}"
FLOOR="${3:-2048}"
ONLY="${4:-}"
CORE="OASIS Architecture/NextGenSoftware.OASIS.API.Core"
cd "$CHECKOUT" || exit 1

free() { python -c "import psutil;print(psutil.virtual_memory().available//2**20)"; }
commit_left() { python -c "import ctypes as c
class M(c.Structure): _fields_=[('l',c.c_ulong),('load',c.c_ulong)]+[(n,c.c_ulonglong) for n in 'tp ap tpf apf tv av ev'.split()]
m=M(); m.l=c.sizeof(m); c.windll.kernel32.GlobalMemoryStatusEx(c.byref(m)); print(m.apf>>20)"; }
WATCH=""
cleanup() {
  [ -n "$WATCH" ] && kill "$WATCH" 2>/dev/null
  # Neo4j first: it holds the most memory.
  docker rm -f -v atlas-neo4j >/dev/null 2>&1
  docker rm -f -v atlas-mongo >/dev/null 2>&1
  echo "left after cleanup: containers=$(docker ps -a --filter label=owner=atlas -q | wc -l)"
}

echo "free MB at start $(free), waiting for $START"
for i in $(seq 1 360); do [ "$(free)" -ge "$START" ] && break; sleep 10; done
[ "$(free)" -ge "$START" ] || { echo "NOT RUN: MEMORY STOP free=$(free)MB"; exit 3; }
if ! docker info >/dev/null 2>&1; then
  "/c/Program Files/Docker/Docker/Docker Desktop.exe" >/dev/null 2>&1 &
  for i in $(seq 1 90); do docker info >/dev/null 2>&1 && break; sleep 4; done
fi
docker info >/dev/null 2>&1 || { echo "NOT RUN: Docker did not start"; exit 1; }
trap cleanup EXIT
echo "free MB with Docker up $(free)"
[ "$(free)" -ge "$FLOOR" ] || { echo "NOT RUN: MEMORY STOP before containers"; exit 3; }

docker run -d --name atlas-neo4j --label owner=atlas --memory 768m -p 127.0.0.1:17687:7687 \
  -e NEO4J_AUTH=neo4j/oasis-local-test-only -e NEO4J_server_memory_heap_initial__size=256m \
  -e NEO4J_server_memory_heap_max__size=256m -e NEO4J_server_memory_pagecache_size=64m neo4j:5.26.12 >/dev/null || exit 1
docker run -d --name atlas-mongo --label owner=atlas --memory 512m -p 127.0.0.1:27029:27029 mongo:8.0.15 \
  --port 27029 --replSet oasisRecoveryRs --bind_ip_all --setParameter enableTestCommands=1 --wiredTigerCacheSizeGB 0.25 >/dev/null || exit 1
( while sleep 5; do m=$(free); k=$(commit_left); if [ "$m" -lt "$FLOOR" ] || [ "$k" -lt 1024 ]; then echo "MEMORY STOP free=${m}MB commit=${k}MB"; docker rm -f -v atlas-neo4j atlas-mongo >/dev/null 2>&1; break; fi; done ) &
WATCH=$!
for i in $(seq 1 90); do docker exec atlas-neo4j cypher-shell -u neo4j -p oasis-local-test-only 'RETURN 1' >/dev/null 2>&1 && break; sleep 2; done
for i in $(seq 1 60); do docker exec atlas-mongo mongosh --port 27029 --quiet --eval 'db.adminCommand({ping:1})' >/dev/null 2>&1 && break; sleep 1; done
docker exec atlas-mongo mongosh --port 27029 --quiet --eval 'rs.initiate({_id:"oasisRecoveryRs",members:[{_id:0,host:"127.0.0.1:27029"}]})'
for i in $(seq 1 60); do docker exec atlas-mongo mongosh --port 27029 --quiet --eval 'if(!db.hello().isWritablePrimary) quit(1)' >/dev/null 2>&1 && break; sleep 1; done
echo "free MB before tests $(free)"

export SUBSCRIPTION_TEST_MONGODB_URI="mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000" \
  OASIS_OWNED_NEO4J_URI=bolt://127.0.0.1:17687 OASIS_OWNED_NEO4J_PASSWORD=oasis-local-test-only
status=0
if [ "$ONLY" != failover-only ]; then
echo "== HyperDrive contracts (Core unit tests, no engine)"
dotnet test "${CORE}.UnitTests" -c Release --no-build --filter "FullyQualifiedName~HyperDrive" -nologo 2>&1 |
  grep -a -E "^ *(Failed|Skipped) |Passed!|Failed!|Error Message|No test matches" -A2 | cut -c1-260 | head -60
[ "${PIPESTATUS[0]}" = 0 ] || status=1
fi
echo "== account failover (real MongoDB and Neo4j)"
dotnet test "${CORE}.HyperDrive.IntegrationTests" -c Release --no-build --filter "${LANE_FILTER:-FullyQualifiedName~AccountFailoverKeepsSecrets}" -nologo -v n 2>&1 | tee "${LANE_LOG:-/dev/null}" |
  grep -a -E "^ *(Passed|Failed|Skipped) |Passed!|Failed!|Total tests|Test Run|No test matches|Error Message" -A1 | cut -c1-260 | head -60
[ "${PIPESTATUS[0]}" = 0 ] || status=1
echo "free MB after tests $(free)"
echo "lane exit status $status"
exit $status
