#!/usr/bin/env bash
# Starts the disposable local Radix Babylon network of the native storage suite (the OASIS Scrypto package is built by the pinned
# scrypto-builder; one babylon-node validator with a faucet, pinned by digest) and writes the Radix harness settings to $1.
set -euo pipefail
settings="$1"
export fixture="$RUNNER_TEMP/oasis-native.radix"
mkdir -p "$fixture"
container=""
# The fixture script is meant to be sourced; it appends the node container id to $container and exports the endpoints.
source Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.RadixOASIS.IntegrationTests/fixture/start-radix-fixture.sh
printf 'OASIS_RADIX_CORE_API=%s\nOASIS_RADIX_ENGINE_STATE_API=%s\nOASIS_RADIX_PACKAGE_DIR=%s\n' \
  "$OASIS_RADIX_CORE_API" "$OASIS_RADIX_ENGINE_STATE_API" "$OASIS_RADIX_PACKAGE_DIR" > "$settings"
