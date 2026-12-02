#!/usr/bin/env bash
# Boots the offline fake ship ~zod (pinned Vere runtime and pill, %oasis desk installed) and writes the Urbit harness settings to $1.
# A fake ship never contacts the live Urbit network.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/urbit-fixture"
mkdir -p "$fixture"
eval "$(bash Providers/Other/TestProjects/NextGenSoftware.OASIS.API.Providers.UrbitOASIS.IntegrationTests/fixture/start-urbit-fixture.sh "$fixture")"
printf 'URBITOASIS_SHIPURL=%s\nURBITOASIS_LOGINCODE=%s\n' "$OASIS_URBIT_URL" "$OASIS_URBIT_CODE" > "$settings"
