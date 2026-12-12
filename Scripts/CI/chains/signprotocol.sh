#!/usr/bin/env bash
# Starts the SignProtocolOASIS fixture (a local Hardhat chain 31337 with the Sign Protocol SP contract at a pinned commit) and
# writes the Sign Protocol harness settings to $1. The harness registers its storage schema, then runs one round trip.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/sign-protocol"
mkdir -p "$fixture"
Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS.IntegrationTests/fixture/start-sign-protocol.sh "$fixture" >/dev/null
grep -E '^OASIS_SIGN_(RPC|CHAIN_ID|SP_ADDRESS|ASYNC_KEY)=' "$fixture/settings.env" > "$settings"
