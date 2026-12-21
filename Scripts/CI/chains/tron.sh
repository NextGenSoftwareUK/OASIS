#!/usr/bin/env bash
# Compiles the OASIS key-value contract, starts a local TRON network (TRE) and writes the harness settings to $1.
# The same pinned image and compiler as the TRON storage verification. The harness deploys the contract itself.
# The signing key is the well-known one that is funded only on this private network.
set -euo pipefail
settings="$1"
work="$(mktemp -d "$RUNNER_TEMP/oasis-tron.XXXXXXXX")"
image=tronbox/tre@sha256:cbf2973095933e3ae3237767082e29add2f9b647d7a4aebdfb7a953c6e5656ba
npm install --prefix "$work" --no-save --package-lock=false --no-audit --no-fund solc@0.8.26
WORK="$work" node - <<'JS'
const fs = require("node:fs");
const path = require("node:path");
const directory = process.env.WORK;
const solc = require(path.join(directory, "node_modules", "solc"));
if (!solc.version().startsWith("0.8.26+")) throw new Error("Solidity compiler version mismatch.");
const name = "OASISKeyValueStore.sol";
const content = fs.readFileSync("Providers/Shared/Contracts/" + name, "utf8");
const result = JSON.parse(solc.compile(JSON.stringify({
  language: "Solidity", sources: { [name]: { content } },
  settings: { evmVersion: "paris", optimizer: { enabled: true, runs: 200 },
    outputSelection: { "*": { "*": ["evm.bytecode.object"] } } },
})));
for (const error of result.errors ?? []) if (error.severity === "error") throw new Error(error.formattedMessage);
const bytecode = result.contracts[name].OASISKeyValueStore.evm.bytecode.object;
if (!/^(?:[a-fA-F0-9]{2})+$/.test(bytecode)) throw new Error("Invalid contract bytecode.");
fs.writeFileSync(path.join(directory, "storage.hex"), bytecode);
JS
docker run --detach --name tre --memory=2g --cpus=2 --log-opt max-size=10m \
  -p 127.0.0.1:9090:9090 -p 127.0.0.1:50051:50051 -p 127.0.0.1:50052:50052 \
  -e useDefaultPrivateKey=true -e accounts=2 -e NO_COLOR=1 "$image" >/dev/null
expected_genesis=0000000000000000c93baa76a4a508f798a96f59156d9eb17ecede8ec845df2f
genesis=""
for attempt in $(seq 1 90); do
  [[ "$(docker inspect --format '{{.State.Running}}' tre)" == true ]] || { docker logs --tail 40 tre; exit 1; }
  if [[ "$(curl --fail --silent --max-time 2 http://127.0.0.1:9090/healthcheck)" == OK ]] &&
     genesis="$(curl --fail --silent --max-time 5 -H 'Content-Type: application/json' --data '{"num":0}' \
       http://127.0.0.1:9090/wallet/getblockbynum | jq -er '.blockID | select(test("^[0-9a-f]{64}$"))')"; then break; fi
  [[ "$attempt" != 90 ]]
  sleep 2
done
[[ "$genesis" == "$expected_genesis" ]]
# A fresh TRE only has its genesis block until it starts producing blocks; a deployment built before that is rejected
# for its timestamps. Wait for a head block within a minute of now.
for attempt in $(seq 1 150); do
  head="$(curl -fsS -X POST http://127.0.0.1:9090/wallet/getnowblock | jq -r '.block_header.raw_data.timestamp // 0')"
  now="$(date +%s%3N)"
  echo "TRE head block time: $head  runner time: $now"
  if (( head > now - 60000 && head < now + 60000 )); then break; fi
  [[ "$attempt" != 150 ]]
  sleep 2
done
printf '%s\n' "OASIS_LOCAL_TRON_RPC=http://127.0.0.1:9090" "OASIS_LOCAL_TRON_FULL_GRPC=http://127.0.0.1:50051" \
  "OASIS_LOCAL_TRON_SOLIDITY_GRPC=http://127.0.0.1:50052" "OASIS_LOCAL_TRON_GENESIS=$genesis" \
  "OASIS_LOCAL_TRON_CHAIN_ID=0x${genesis: -8}" "OASIS_LOCAL_TRON_BYTECODE=$work/storage.hex" \
  "OASIS_TRON_STORAGE_PRIVATE_KEY=$(printf '%064x' 1)" "OASIS_TRON_STORAGE_ENCRYPTION_KEY=$(openssl rand -base64 32)" > "$settings"
