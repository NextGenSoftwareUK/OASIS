#!/usr/bin/env bash
# Starts a local Miden network and Kubo, deploys and funds a throwaway storage account with the provider's SDK worker
# and writes the harness settings to $1. The same release and steps as the Miden storage verification.
set -euo pipefail
settings="$1"
version=v0.18.3 # the SDK worker pins the client line for this node release
root="$PWD"
node_source="$RUNNER_TEMP/miden-node"
git clone --depth 1 --branch "$version" https://github.com/0xMiden/miden-node "$node_source"
for service in node validator genesis ntx-builder remote-prover funding-service network-monitor note-transport; do
  name="$(tr 'a-z-' 'A-Z_' <<<"$service")"
  export "MIDEN_${name}_IMAGE=ghcr.io/0xmiden/miden-${service}:${version}"
done
# The stack's own bootstrap-validator container now and then exits on a first start; a clean start is the remedy it expects.
for attempt in 1 2 3; do
  if (cd "$node_source" && docker compose -p oasis-miden up -d --quiet-pull sequencer funding-service); then break; fi
  [[ "$attempt" != 3 ]]
  echo "::warning::the Miden stack did not start (attempt $attempt); starting it again from scratch"
  (cd "$node_source" && docker compose -p oasis-miden down -v --remove-orphans) || true
done
docker run -d --name kubo -p 127.0.0.1:5001:5001 \
  ipfs/kubo@sha256:97ece99cfccea95613ab3634f761d0200e9e8b1f49294b5428e19b5b9056759d daemon --offline >/dev/null
for attempt in $(seq 1 120); do
  if nc -z 127.0.0.1 57291 && nc -z 127.0.0.1 50401 && curl -fsS -X POST http://127.0.0.1:5001/api/v0/version >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 120 ]]
  sleep 5
done
bridge="$(find "$root/Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.MidenOASIS.TestHarness/bin" \
  -type d -name MidenSdkBridge -print -quit)"
sh Docker/install-miden-sdk.sh "$bridge"
work="$(mktemp -d "$RUNNER_TEMP/miden-store.XXXXXXXX")"
mkdir "$work/deploy" "$work/harness"
account_seed="$(openssl rand -hex 32)"; key_seed="$(openssl rand -hex 32)"
echo "::add-mask::$account_seed"; echo "::add-mask::$key_seed"
request="$(jq -cn --arg a "$account_seed" --arg k "$key_seed" \
  '{id:1,operation:"deploy",rpcUrl:"http://127.0.0.1:57291",accountSeed:$a,keySeed:$k,faucetUrl:"http://127.0.0.1:50401"}')"
reply="$(printf '%s\n' "$request" | (cd "$bridge" && OASIS_MIDEN_SDK_STORE_FILE="$work/deploy/store.db" node worker.mjs) |
  sed -n 's/^@@OASIS-MIDEN@@//p')"
jq -e '.ok' <<<"$reply" >/dev/null || { jq -c '{ok, error}' <<<"$reply" >&2; exit 1; }
printf '%s\n' "MIDENOASIS_NETWORK=local" "OASIS_MIDEN_RPC_URL=http://127.0.0.1:57291" \
  "OASIS_MIDEN_STORAGE_ACCOUNT=$(jq -r .result.accountId <<<"$reply")" "OASIS_MIDEN_STORAGE_KEY_SEED=$key_seed" \
  "OASIS_MIDEN_KUBO=http://127.0.0.1:5001" "OASIS_MIDEN_STORAGE_KEY=$(openssl rand -base64 32)" \
  "OASIS_MIDEN_SDK_STORE_FILE=$work/harness/store.db" > "$settings"
