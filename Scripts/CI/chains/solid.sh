#!/usr/bin/env bash
# Starts a local Community Solid Server (pinned to the version the hosted sandbox uses) with the file-root configuration,
# whose root container is open to everyone, and writes the SOLID harness settings to $1.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/css"
mkdir -p "$dir/data"
(cd "$dir" && npm init -y >/dev/null && npm install --no-audit --no-fund @solid/community-server@7.1.8)
(cd "$dir" && nohup node node_modules/@solid/community-server/bin/server.js -c @css:config/file-root.json -f data -p 13000 -l warn >"$dir/css.log" 2>&1 &)
for attempt in $(seq 1 60); do
  if curl -fsS -o /dev/null http://localhost:13000/; then break; fi
  if ! pgrep -f community-server >/dev/null; then cat "$dir/css.log"; exit 1; fi
  [[ "$attempt" != 60 ]]
  sleep 2
done
echo "OASIS_SOLID_POD_URL=http://localhost:13000/" > "$settings"
