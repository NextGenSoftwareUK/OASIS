#!/usr/bin/env bash
# Starts a local GUN relay (the reference gun package serving /gun over WebSocket) and writes the GUN harness settings to $1.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/gun"
mkdir -p "$dir"
(cd "$dir" && npm init -y >/dev/null && npm install --no-audit --no-fund gun@0.2020.1240)
cat > "$dir/relay.cjs" <<'JS'
const server = require('http').createServer().listen(8765, '127.0.0.1');
require('gun')({ web: server, file: process.env.GUN_DATA, radisk: false, localStorage: false });
JS
(cd "$dir" && GUN_DATA="$dir/data" nohup node relay.cjs >"$dir/relay.log" 2>&1 &)
for attempt in $(seq 1 30); do
  if (exec 3<>/dev/tcp/127.0.0.1/8765) 2>/dev/null; then break; fi
  [[ "$attempt" != 30 ]] || { cat "$dir/relay.log"; exit 1; }
  sleep 1
done
printf 'GUNOASIS_RELAYURL=http://127.0.0.1:8765\nGUNOASIS_ENCRYPTIONKEY=%s\n' "$(head -c 32 /dev/urandom | base64 -w0)" > "$settings"
