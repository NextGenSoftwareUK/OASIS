#!/usr/bin/env bash
# Starts the disposable single-validator Celestia devnet used by the native storage tests and writes the harness settings to $1.
set -euo pipefail
settings="$1"
eval "$(bash Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.CelestiaOASIS.IntegrationTests/fixture/start-celestia.sh)"
printf 'OASIS_CELESTIA_URL=%s\nOASIS_CELESTIA_TOKEN=%s\n' "$OASIS_CELESTIA_URL" "$OASIS_CELESTIA_TOKEN" > "$settings"
