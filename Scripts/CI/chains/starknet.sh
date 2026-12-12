#!/usr/bin/env bash
# Starts starknet-devnet and Kubo, deploys the OasisKv contract and writes the harness settings to $1.
# The same steps and pinned image as the Starknet storage verification. Needs scarb on PATH.
set -euo pipefail
settings="$1"
provider=Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.StarknetOASIS
(cd "$provider/contracts" && scarb build)
npm ci --prefix "$provider/SdkBridge" --ignore-scripts --no-audit --no-fund
docker run -d --name starknet -p 127.0.0.1:15050:5050 \
  docker.io/shardlabs/starknet-devnet-rs@sha256:45c9a0e56ea39aa76c1860bfc6011046694295311a35d7d1efce6bad0d6c88ed >/dev/null
docker run -d --name kubo -p 127.0.0.1:5001:5001 \
  ipfs/kubo@sha256:97ece99cfccea95613ab3634f761d0200e9e8b1f49294b5428e19b5b9056759d daemon --offline >/dev/null
for attempt in $(seq 1 90); do
  if curl -fsS http://127.0.0.1:15050/is_alive >/dev/null 2>&1 &&
     curl -fsS -X POST http://127.0.0.1:5001/api/v0/version >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 90 ]]
  sleep 2
done
deployed="$(mktemp "$RUNNER_TEMP/starknet.XXXXXXXX")"
node "$provider/SdkBridge/devnet-setup.mjs" http://127.0.0.1:15050/rpc http://127.0.0.1:15050 \
  "$provider/contracts/target/dev/oasis_kv_OasisKv.contract_class.json" \
  "$provider/contracts/target/dev/oasis_kv_OasisKv.compiled_contract_class.json" > "$deployed"
set -a; source "$deployed"; set +a
rm -f -- "$deployed"
printf '%s\n' "STARKNETOASIS_CHAINID=$OASIS_STARKNET_CHAIN_ID" "STARKNETOASIS_RPCURL=http://127.0.0.1:15050/rpc" \
  "STARKNETOASIS_CONTRACTADDRESS=$OASIS_STARKNET_CONTRACT" "STARKNETOASIS_ACCOUNTCLASSHASH=$OASIS_STARKNET_ACCOUNT_CLASS" \
  "STARKNETOASIS_PRIVATEKEY=$OASIS_STARKNET_STORAGE_KEY" "STARKNETOASIS_KUBOAPI=http://127.0.0.1:5001" \
  "STARKNETOASIS_ENCRYPTIONKEY=$(openssl rand -base64 32)" "OASIS_STARKNET_SDK_BRIDGE=$PWD/$provider/SdkBridge/bridge.mjs" > "$settings"
