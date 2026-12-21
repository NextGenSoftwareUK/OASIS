#!/usr/bin/env bash
# Starts the Hiero local node (@hashgraph/hedera-local 2.40.2), deploys the OASIS storage contract with the repository's deploy script and
# writes the Hashgraph harness settings to $1. The signing key is the local node's published genesis operator key, not a secret.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/oasis-hedera.harness"
mkdir -p "$fixture"
sdk="$PWD/Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.HashgraphOASIS/SdkBridge"
export npm_config_cache="$fixture/npm-cache"
npm ci --prefix "$sdk" --ignore-scripts --no-audit --no-fund
npm install --prefix "$fixture" --ignore-scripts --no-audit --no-fund --no-save solc@0.8.26
(umask 022; cd "$fixture" && FIRING_UP_RETRY_ATTEMPTS=1200 npm exec --yes --package=@hashgraph/hedera-local@2.40.2 -- hedera start --host=127.0.0.1 --accounts=1)
export OASIS_HEDERA_LOCAL_FIXTURE="$fixture" OASIS_HEDERA_SDK_BRIDGE="$sdk/bridge.mjs"
export OASIS_HEDERA_LOCAL_SIGNING_KEY=302e020100300506032b65700422042091132178e72057a1d7528025956fe39b0b847f200ab59b2fdd367017f3087137
node Scripts/TestHosts/Deploy-HederaLocalStorage.mjs "$fixture"
contract="$(jq -er '.contractId' "$fixture/deployment.json")"
[[ "$contract" =~ ^0\.0\.[1-9][0-9]*$ ]]
printf 'OASIS_HEDERA_SDK_BRIDGE=%s\nOASIS_HEDERA_LOCAL_CONTRACT_ID=%s\nOASIS_HEDERA_LOCAL_SIGNING_KEY=%s\nOASIS_HEDERA_LOCAL_ENCRYPTION_KEY=%s\n' \
  "$sdk/bridge.mjs" "$contract" "$OASIS_HEDERA_LOCAL_SIGNING_KEY" "$(openssl rand -base64 32)" > "$settings"
