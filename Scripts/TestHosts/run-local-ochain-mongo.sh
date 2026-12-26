#!/usr/bin/env bash
# Runs the OCHAIN MongoDB checks from .github/workflows/ochain.yml on this machine: the harness, the integration tests
# and the existing seal tests, against one MongoDB replica set in a container that is always removed afterwards.
#
# It needs a running Docker engine and never starts one. Build first, so that the container only lives for the tests:
#   bash ~/.oasis-build-slots/with_build_slot.sh olly -- bash Scripts/TestHosts/run-local-ochain-mongo.sh build
#   bash ~/.oasis-build-slots/with_build_slot.sh olly -- bash Scripts/TestHosts/run-local-ochain-mongo.sh test <results folder>
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

harness="OASIS Architecture/NextGenSoftware.OASIS.API.Core.OChain.TestHarness"
tests="OASIS Architecture/NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests"
flags=(-c Release -m:2 -nr:false -p:UseSharedCompilation=false)

if [ "${1:-}" = build ]; then
  dotnet build "$harness" "${flags[@]}" -v:minimal
  dotnet build "$tests" "${flags[@]}" -v:minimal
  exit 0
fi
if [ "${1:-}" != test ] || [ -z "${2:-}" ]; then
  echo "usage: $0 build | test <results folder>" >&2
  exit 2
fi

mkdir -p "$2"
results="$(cd "$2" && pwd)"
image=mongo:8.0.15
name=ochain-mongo-olly
port=27029
docker info >/dev/null
had_image="$(docker images --quiet "$image")"

clean_up() {
  docker rm --force --volumes "$name" >/dev/null 2>&1 || true
  if [ -z "$had_image" ]; then docker rmi "$image" >/dev/null 2>&1 || true; fi
  if [ -n "$(docker ps --all --quiet --filter "name=^$name\$")" ]; then echo "The container $name is still there" >&2; fi
}
trap clean_up EXIT
docker run --detach --name "$name" --label owner=olly --memory 1g -p "127.0.0.1:$port:$port" "$image" \
  --port "$port" --replSet oasisRecoveryRs --bind_ip_all --wiredTigerCacheSizeGB 0.25

wait_for() {
  for _ in $(seq 1 60); do
    if docker exec "$name" mongosh --port "$port" --quiet --eval "$1" >/dev/null 2>&1; then return 0; fi
    sleep 1
  done
  echo "MongoDB did not become ready" >&2
  return 1
}
wait_for 'db.adminCommand({ping:1})'
docker exec "$name" mongosh --port "$port" --quiet \
  --eval "rs.initiate({_id:\"oasisRecoveryRs\",members:[{_id:0,host:\"127.0.0.1:$port\"}]})"
wait_for 'if(!db.hello().isWritablePrimary) quit(1)'

export SUBSCRIPTION_TEST_MONGODB_URI="mongodb://127.0.0.1:$port/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000"
failed=0
dotnet run --no-build -c Release --project "$harness" -- mongo "$SUBSCRIPTION_TEST_MONGODB_URI" | tee "$results/harness.txt" || failed=1
for suite in integration:OChainRealProviderTests seal:SealVerificationRoutingTests; do
  dotnet test "$tests" --no-build -c Release --filter "FullyQualifiedName~${suite#*:}" \
    --logger "console;verbosity=normal" --logger "trx;LogFileName=${suite%%:*}.trx" --results-directory "$results" || failed=1
done
exit "$failed"
