#!/usr/bin/env bash
# Starts a Flow emulator from the pinned Flow CLI v2.19.0, deploys the OasisKv contract through the provider's pinned SDK
# bridge (as in .github/workflows/flow-native-storage.yml) and writes the Flow harness settings to $1.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/flow"
mkdir -p "$dir/cli"
bridge_dir="$PWD/Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.FlowOASIS/SdkBridge"
(cd "$bridge_dir" && npm ci --no-audit --no-fund)
curl -fsSL --retry 3 https://github.com/onflow/flow-cli/releases/download/v2.19.0/flow-cli-v2.19.0-linux-amd64.tar.gz -o "$dir/cli/flow.tgz"
echo "6d9cf90011b91cceaa193b7e864be991f343066babd3c4c5f67c4fa0f7813d88  $dir/cli/flow.tgz" | sha256sum -c
tar -xzf "$dir/cli/flow.tgz" -C "$dir/cli"
flow="$(find "$dir/cli" -type f -name 'flow*' -perm -u+x | head -n 1)"
"$flow" version
key="$(openssl rand -hex 32)"
address=f8d6e0586b0a20c7
printf '{"networks":{"emulator":"127.0.0.1:3569"},"accounts":{"emulator-account":{"address":"%s","key":"%s"}}}\n' "$address" "$key" > "$dir/flow.json"
(cd "$dir" && nohup "$flow" emulator --service-priv-key "$key" --service-sig-algo ECDSA_P256 --service-hash-algo SHA3_256 \
  --rest-port 8888 > "$dir/emulator.log" 2>&1 &)
for attempt in $(seq 1 60); do
  if curl -fsS 'http://127.0.0.1:8888/v1/blocks?height=sealed' >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 60 ]] || { tail -n 40 "$dir/emulator.log"; exit 1; }
  sleep 1
done
printf '{"operation":"deploy","endpoint":"http://127.0.0.1:8888","signer":{"address":"%s","privateKey":"%s","keyId":0,"algorithm":"ECDSA_P256"}}' "$address" "$key" \
  | node "$bridge_dir/bridge.mjs" | python3 -c "import json,sys; d=json.load(sys.stdin); assert d['ok'], d.get('error'); print('OasisKv deployed:', d['result'])"
printf 'OASIS_FLOW_ACCESS_NODE=http://127.0.0.1:8888\nOASIS_FLOW_SERVICE_ADDRESS=%s\nOASIS_FLOW_SERVICE_KEY=%s\nOASIS_FLOW_SDK_BRIDGE=%s\n' \
  "$address" "$key" "$bridge_dir/bridge.mjs" > "$settings"
