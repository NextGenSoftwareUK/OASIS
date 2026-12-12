#!/usr/bin/env bash
# Builds the OASIS records contract, starts a local substrate-contracts-node, deploys the contract and writes the
# harness settings to $1. The same pinned tools and steps as the Polkadot storage verification. The signer is the
# public fixture seed of this private development chain only.
set -euo pipefail
settings="$1"
tools="$(mktemp -d "$RUNNER_TEMP/oasis-polkadot.XXXXXXXX")"
install_binaryen() {
  local filename="binaryen-version_$1-x86_64-linux.tar.gz"
  curl --fail --silent --show-error --location --max-time 120 \
    "https://github.com/WebAssembly/binaryen/releases/download/version_$1/$filename" --output "$tools/$filename"
  echo "$2  $tools/$filename" | sha256sum --check
  tar -xzf "$tools/$filename" -C "$tools"
}
install_binaryen 120 ddb097af51d1bdb17300d986b0de7d97422f1933dedb4c9eda3510e0bf4076cc
install_binaryen 124 0290c3779fedf592b8da0ded3032ff55c41a2b7bfa2d6bf7b7bac6f0e6e28963
rustup toolchain install 1.88.0 --profile minimal --target wasm32-unknown-unknown
sdk="$PWD/Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.PolkadotOASIS/SdkBridge"
(
  export PATH="$tools/binaryen-version_120/bin:$PATH" CARGO_NET_OFFLINE=false
  export OASIS_POLKADOT_WASM_LOWERER="$tools/binaryen-version_124/bin/wasm-opt"
  bash Scripts/TestHosts/Build-ReusablePolkadotRecords.sh records
)
npm ci --prefix "$sdk" --no-audit --no-fund
node "$sdk/verify-record-contract-artifact.mjs" records

curl --fail --silent --show-error --location --max-time 120 \
  https://github.com/paritytech/substrate-contracts-node/releases/download/v0.42.0/substrate-contracts-node-linux.tar.gz \
  --output "$tools/node.tar.gz"
echo "a631b4e83dd05e4beaccbd770be709ac41914183d443116c2e4d244161590265  $tools/node.tar.gz" | sha256sum --check
tar -xzf "$tools/node.tar.gz" -C "$tools"
binary="$(find "$tools" -type f -name substrate-contracts-node -print -quit)"
echo "b5e30ad4bcf37ab0a875f88c690460cf68a0847c03e74045d15bb16513892991  $binary" | sha256sum --check
chmod u+x "$binary"
"$binary" build-spec --chain dev --raw --disable-default-bootnode |
  jq -e 'select(.id == "dev" and .chainType == "Development") |
    .properties={tokenDecimals:12,tokenSymbol:"UNIT",ss58Format:42} | .relay_chain="rococo-local" | .para_id=1000' >"$tools/chain-spec.json"
openssl rand -out "$tools/node-key" 32
nohup "$binary" --chain "$tools/chain-spec.json" --alice --force-authoring --base-path "$tools/ledger" \
  --node-key-file "$tools/node-key" --rpc-port 19944 --listen-addr /ip4/127.0.0.1/tcp/19945 --no-prometheus --no-telemetry \
  --no-mdns --out-peers 0 --in-peers 0 --offchain-worker never --state-pruning archive --blocks-pruning archive \
  --database rocksdb --name oasis-ci-polkadot >"$tools/node.log" 2>&1 &
genesis=0xe8cf5d7d636a08721efaa17acc52ed3d895fe2468dccb2520cc8e249ddb6b208
for attempt in $(seq 1 60); do
  if curl --fail --silent --max-time 2 -H 'Content-Type: application/json' \
       --data '{"jsonrpc":"2.0","id":1,"method":"chain_getBlockHash","params":[0]}' http://127.0.0.1:19944 |
     jq -e --arg genesis "$genesis" '.result == $genesis' >/dev/null 2>&1; then break; fi
  if [[ "$attempt" == 60 ]]; then tail -40 "$tools/node.log"; exit 1; fi
  sleep 1
done
export OASIS_POLKADOT_LOCAL_NATIVE=1 OASIS_POLKADOT_FRESH_STORAGE=1 OASIS_POLKADOT_STORAGE_CONFORMANCE=1
export OASIS_POLKADOT_SDK_BRIDGE="$sdk/bridge.mjs"
export OASIS_POLKADOT_RECORD_EVIDENCE="$PWD/TestResults/PolkadotFreshStorage"
export OASIS_POLKADOT_LOCAL_BOOTSTRAP_JOURNAL="$PWD/TestResults/PolkadotCurrent/fresh-storage-funding.json"
mkdir -p "$OASIS_POLKADOT_RECORD_EVIDENCE" "$PWD/TestResults/PolkadotCurrent"
(cd "$sdk" && node bootstrap-local-native.mjs && node bootstrap-local-record-owner.mjs)
store="$OASIS_POLKADOT_RECORD_EVIDENCE/fresh-record-store.json"
printf '%s\n' "OASIS_LOCAL_POLKADOT_RPC=http://127.0.0.1:19944" "OASIS_LOCAL_POLKADOT_GENESIS=$genesis" \
  "OASIS_LOCAL_POLKADOT_KEY=0x$(printf '02%.0s' $(seq 1 32))" "OASIS_POLKADOT_SDK_BRIDGE=$sdk/bridge.mjs" \
  "OASIS_POLKADOT_STORAGE_CONTRACT_ACCOUNT_ID=$(jq -er .contractAccountId "$store")" \
  "OASIS_POLKADOT_STORAGE_CODE_HASH=$(jq -er .contractCodeHash "$store")" \
  "OASIS_POLKADOT_STORAGE_OWNER_ACCOUNT_ID=$(jq -er .ownerAccountId "$store")" \
  "OASIS_POLKADOT_STORAGE_ENCRYPTION_KEY=$(openssl rand -base64 32)" > "$settings"
