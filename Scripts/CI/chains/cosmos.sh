#!/usr/bin/env bash
# Builds the OASIS CosmWasm contract, deploys it to a local wasmd and writes the harness settings to $1.
# The same steps and pinned images as the Cosmos storage verification; the keys exist only on this local chain.
set -euo pipefail
settings="$1"
rustup toolchain install 1.99.0 --profile minimal --component rust-src --target wasm32-unknown-unknown
RUSTUP_TOOLCHAIN=1.99.0 CARGO_NET_OFFLINE=false bash Scripts/TestHosts/build-cosmos-contract.sh
image=cosmwasm/wasmd@sha256:3741178a4d747fd5cf281550ab4ac30d771163af1c543f9da503c411a1691773
chain=oasis-cosmos-local
container="$(docker create --name wasmd --publish 127.0.0.1:26657:26657 --entrypoint sh "$image" -ec '
  sh /tmp/oasis-wasmd-init.sh
  exec wasmd start --home /root/.wasmd --rpc.laddr tcp://0.0.0.0:26657 --minimum-gas-prices 0.025stake
')"
docker cp Scripts/TestHosts/wasmd-init.sh "$container:/tmp/oasis-wasmd-init.sh"
docker cp /var/tmp/oasis-cosmos-contract-target/wasm32-unknown-unknown/release/oasis_cosmos_storage.wasm "$container:/tmp/oasis.wasm"
docker start "$container"
for attempt in $(seq 1 90); do
  if curl --fail --silent --max-time 2 http://127.0.0.1:26657/status |
     jq -e --arg chain "$chain" '.result.node_info.network == $chain and (.result.sync_info.latest_block_height | tonumber) > 1' >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 90 ]]
  sleep 2
done
cli=(docker exec "$container" wasmd)
flags=(--from owner --keyring-backend test --chain-id "$chain" --gas 5000000 --fees 125000stake --yes --output json)
confirm() {
  local hash
  hash="$(jq -er 'select(.code == 0) | .txhash' <<< "$1")"
  for attempt in $(seq 1 30); do
    if "${cli[@]}" query tx "$hash" --output json 2>/dev/null | jq -e '.code == 0' >/dev/null; then return 0; fi
    sleep 1
  done
  return 1
}
confirm "$("${cli[@]}" tx wasm store /tmp/oasis.wasm "${flags[@]}")"
code="$("${cli[@]}" query wasm list-code --output json | jq -er '.code_infos[0].code_id')"
confirm "$("${cli[@]}" tx wasm instantiate "$code" '{}' --label oasis-storage --no-admin "${flags[@]}")"
address="$("${cli[@]}" query wasm list-contract-by-code "$code" --output json | jq -er '.contracts[0]')"
key="$("${cli[@]}" keys export owner --keyring-backend test --unarmored-hex --unsafe --yes 2>/dev/null)"
[[ "$key" =~ ^[a-fA-F0-9]{64}$ ]]
echo "::add-mask::$key"
printf '%s\n' "OASIS_LOCAL_COSMOS_RPC=http://127.0.0.1:26657" "OASIS_LOCAL_COSMOS_CHAIN=$chain" "OASIS_LOCAL_COSMOS_KEY=$key" \
  "OASIS_LOCAL_COSMOS_CONTRACT=$address" "OASIS_COSMOS_STORAGE_ENCRYPTION_KEY=$(openssl rand -base64 32)" > "$settings"
