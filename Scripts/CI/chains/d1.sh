#!/usr/bin/env bash
# Serves a local D1 database on Cloudflare's official Miniflare runtime (pinned 4.20260730.0, integrity-checked) with its
# local explorer API, and writes the CloudflareD1 harness settings to $1. No Cloudflare account or api.cloudflare.com call.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/d1"
mkdir -p "$dir"
cd "$dir"
printf '{"private":true,"type":"module","dependencies":{"miniflare":"4.20260730.0"}}\n' > package.json
npm install --ignore-scripts --no-audit --no-fund
node -e '
const lock = require("./package-lock.json").packages["node_modules/miniflare"];
if (lock.version !== "4.20260730.0" || lock.integrity !== "sha512-1Z9SB9r/o//80UA02Re3QhtcecSHAyAjf5EcKBfQVlQrCg7Miy79hl2PvtkwFLIaJ5rcrOPdDcRr577okwZPsg==")
  throw new Error("Unexpected miniflare package: " + JSON.stringify(lock));'
cat > server.mjs <<'JS'
import { Miniflare } from 'miniflare';
import { writeFile } from 'node:fs/promises';
const mf = new Miniflare({
  host: '127.0.0.1', port: 8788, inspectorPort: 0, modules: true, compatibilityDate: '2026-01-01', unsafeLocalExplorer: true,
  d1Databases: { OASIS: 'oasis-harness' }, d1Persist: new URL('./d1-data/', import.meta.url).pathname,
  script: 'export default { fetch() { return new Response("OASIS D1 harness fixture"); } }'
});
const ready = await mf.ready;
await writeFile('ready.json', JSON.stringify({ explorerApi: new URL('/cdn-cgi/explorer/api/', ready).href }));
setInterval(() => {}, 1 << 30);
JS
nohup node server.mjs > server.log 2>&1 &
for attempt in $(seq 1 60); do
  [[ -s ready.json ]] && break
  [[ "$attempt" != 60 ]] || { cat server.log; exit 1; }
  sleep 2
done
printf 'CLOUDFLARED1OASIS_LOCALEXPLORER=%s\nCLOUDFLARED1OASIS_DATABASEID=oasis-harness\n' \
  "$(node -p 'require("./ready.json").explorerApi')" > "$settings"
