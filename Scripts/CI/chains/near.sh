#!/usr/bin/env bash
# Builds the OASIS NEAR storage contract, starts a NEAR sandbox with it deployed and writes the harness settings to $1.
# The same locked toolchain and deployment as the NEAR storage verification.
set -euo pipefail
settings="$1"
host=Scripts/TestHosts/near-local
(cd "$host" && npm ci --no-audit --no-fund && npm run build:contract)
(cd "$host" && nohup node start-harness-sandbox.mjs "$settings" >"$RUNNER_TEMP/near-sandbox.log" 2>&1 &)
for attempt in $(seq 1 120); do
  if [[ -s "$settings" ]]; then break; fi
  if ! pgrep -f start-harness-sandbox.mjs >/dev/null; then cat "$RUNNER_TEMP/near-sandbox.log"; exit 1; fi
  [[ "$attempt" != 120 ]]
  sleep 2
done
