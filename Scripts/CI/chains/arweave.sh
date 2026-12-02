#!/usr/bin/env bash
# Starts a disposable arlocal gateway (pinned lockfile), mints one freshly generated wallet and writes the Arweave harness settings to $1.
set -euo pipefail
settings="$1"
tests_dir="$PWD/Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.ArweaveOASIS.IntegrationTests"
bridge="$PWD/Providers/Storage/NextGenSoftware.OASIS.API.Providers.ArweaveOASIS/SdkBridge/bridge.mjs"
work="$RUNNER_TEMP/arweave"
mkdir -p "$work"
npm ci --prefix "$(dirname "$bridge")" --no-audit --no-fund
npm ci --prefix "$tests_dir/arlocal" --no-audit --no-fund
(cd "$tests_dir/arlocal" && nohup npx --no-install arlocal 1984 >"$work/arlocal.log" 2>&1 &)
for attempt in $(seq 1 60); do
  if curl -fsS http://127.0.0.1:1984/info >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 60 ]] || { cat "$work/arlocal.log"; exit 1; }
  sleep 2
done
gateway=http://127.0.0.1:1984
echo "{\"operation\":\"generateWallet\",\"gateway\":\"$gateway\"}" | node "$bridge" >"$work/wallet.out"
jq -ec .wallet "$work/wallet.out" >"$work/wallet.json"
curl -fsS "$gateway/mint/$(jq -er .address "$work/wallet.out")/1000000000000000" >/dev/null
curl -fsS "$gateway/mine" >/dev/null
rm -- "$work/wallet.out"
printf 'ARWEAVEOASIS_WALLETJSON=%s\nARWEAVEOASIS_GATEWAYURL=%s\nARWEAVEOASIS_SDKBRIDGEPATH=%s\nARWEAVEOASIS_MINEAFTERPOST=true\n' \
  "$(cat "$work/wallet.json")" "$gateway" "$bridge" > "$settings"
