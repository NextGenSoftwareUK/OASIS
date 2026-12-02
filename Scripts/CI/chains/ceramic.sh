#!/usr/bin/env bash
# Starts the disposable Ceramic fixture of the native storage suite (ceramic-one 0.58.0 pinned by digest plus the repository's
# storage service, loopback only) and writes the Ceramic harness settings to $1.
set -euo pipefail
settings="$1"
export fixture="$RUNNER_TEMP/oasis-native.ceramic"
mkdir -p "$fixture"
# The fixture script is meant to be sourced; it sets $container and $relays for cleanup, which a CI job does not need.
source Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.CeramicOASIS.IntegrationTests/start-ceramic-fixture.sh
printf 'CERAMICOASIS_SERVICE_URL=%s\nCERAMICOASIS_SERVICE_TOKEN=%s\nCERAMICOASIS_ENCRYPTION_KEY=%s\n' \
  "$OASIS_CERAMIC_ASYNC_SERVICE" "$OASIS_CERAMIC_STORAGE_TOKEN" "$(openssl rand -hex 32)" > "$settings"
