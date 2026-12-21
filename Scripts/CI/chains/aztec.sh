#!/usr/bin/env bash
# Starts an Aztec local network (with its Anvil L1) and Kubo, deploys the OasisKv contract with the provider's SDK worker
# and writes the harness settings to $1. The same pinned image and steps as the Aztec storage verification.
set -euo pipefail
settings="$1"
image=aztecprotocol/aztec@sha256:fc81f2d449753d89d1c9e47ebafe8b7e662ed498028466338a9da5e39ecd4871
network="oasis-aztec-$RANDOM$RANDOM"
docker network create "$network" >/dev/null
docker run -d --name l1 --network "$network" --network-alias l1 --entrypoint anvil "$image" \
  --silent -p 8545 --host 0.0.0.0 --chain-id 31337 >/dev/null
docker run -d --name aztec --network "$network" -p 127.0.0.1:18080:8080 \
  -e ETHEREUM_HOSTS=http://l1:8545 -e L1_CHAIN_ID=31337 -e LOG_LEVEL=info "$image" start --local-network >/dev/null
docker run -d --name kubo -p 127.0.0.1:5001:5001 \
  ipfs/kubo@sha256:97ece99cfccea95613ab3634f761d0200e9e8b1f49294b5428e19b5b9056759d daemon --offline >/dev/null
rpc() { curl -fsS -X POST -H 'content-type: application/json' -d "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"$1\",\"params\":[]}" http://127.0.0.1:18080; }
for attempt in $(seq 1 120); do
  if rpc node_getBlockNumber >/dev/null 2>&1 && curl -fsS -X POST http://127.0.0.1:5001/api/v0/version >/dev/null 2>&1; then break; fi
  [[ "$(docker inspect -f '{{.State.Running}}' aztec)" == true ]] || { docker logs --tail 60 aztec; exit 1; }
  [[ "$attempt" != 120 ]]
  sleep 5
done
bridge="$(find "$PWD/Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.AztecOASIS.TestHarness/bin" \
  -type d -name AztecSdkBridge -print -quit)"
test -f "$bridge/worker.mjs" && test -f "$bridge/OasisKv.json"
account="$(cd "$bridge" && node test-account.mjs)"
secret="$(jq -r .secret <<<"$account")"; salt="$(jq -r .salt <<<"$account")"; signing="$(jq -r .signingKey <<<"$account")"
echo "::add-mask::$secret"; echo "::add-mask::$signing"
init="$(jq -cn --arg s "$secret" --arg a "$salt" --arg k "$signing" \
  '{id:1,operation:"init",nodeUrl:"http://127.0.0.1:18080",secret:$s,salt:$a,signingKey:$k}')"
replies="$(printf '%s\n%s\n' "$init" '{"id":2,"operation":"deploy"}' | (cd "$bridge" && LOG_LEVEL=warn node worker.mjs) |
  sed -n 's/^@@OASIS-AZTEC@@//p')"
jq -e -s 'length == 2 and all(.ok)' <<<"$replies" >/dev/null || { echo "$replies" | jq -c '{id, ok, error}' >&2; exit 1; }
printf '%s\n' "AZTECOASIS_APIBASEURL=http://127.0.0.1:18080" "AZTECOASIS_NETWORK=local-network" \
  "AZTECOASIS_STORAGECONTRACT=$(jq -r -s '.[1].result.address' <<<"$replies")" "AZTECOASIS_STORAGESECRET=$secret" \
  "AZTECOASIS_STORAGESALT=$salt" "AZTECOASIS_STORAGESIGNINGKEY=$signing" "AZTECOASIS_KUBOAPI=http://127.0.0.1:5001" \
  "AZTECOASIS_ENCRYPTIONKEY=$(openssl rand -base64 32)" > "$settings"
