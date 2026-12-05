#!/usr/bin/env bash
# Starts the BlueSkyOASIS PDS fixture (a local PLC directory and the official Bluesky PDS, nothing federated) and writes the
# BlueSky harness settings to $1. The harness then runs one save and load round trip against account oasis-async.test.
set -euo pipefail
settings="$1"
password="$(openssl rand -hex 16)"
bash Providers/Social/TestProjects/NextGenSoftware.OASIS.API.Providers.BlueSkyOASIS.IntegrationTests/start-pds-fixture.sh "$password"
printf 'BLUESKYOASIS_PDS_URL=http://127.0.0.1:12583\nBLUESKYOASIS_IDENTIFIER=oasis-async.test\nBLUESKYOASIS_PASSWORD=%s\nBLUESKYOASIS_ENCRYPTION_KEY_HEX=%s\n' \
  "$password" "$(openssl rand -hex 32)" > "$settings"
