#!/usr/bin/env bash
# Starts the disposable local Tableland network (Hardhat chain 31337 plus the validator; needs Node 20) and writes the harness settings to $1.
# The registry address and the funded key are the deterministic local-Hardhat values the native storage suite already uses; no real funds exist.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/tableland"
mkdir -p "$fixture"
bash Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.TablelandOASIS.IntegrationTests/fixture/start-tableland.sh "$fixture"
printf 'TABLELAND_RPC_URL=http://127.0.0.1:8545\nTABLELAND_VALIDATOR_URL=http://127.0.0.1:8080/\nTABLELAND_REGISTRY=0xe7f1725E7734CE288F8367e1Bb143E90bb3F0512\nTABLELAND_CHAIN_ID=31337\nTABLELAND_PRIVATE_KEY=0x59c6995e998f97a5a0044966f0945389dc9e86dae88c7a8412f4603b6b78690d\nTABLELAND_ENCRYPTION_KEY=%s\n' "$(head -c 32 /dev/urandom | base64 -w0)" > "$settings"
