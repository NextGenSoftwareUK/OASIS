#!/usr/bin/env bash
# Starts the OASIS KV Compute service on Fastly's official local runtime (Viceroy) with an empty, in-memory KV store
# "oasis_kv" and secret store "oasis_secrets" (service_token read from a fixture file). Prints the Viceroy pid.
#   start-viceroy.sh <fixture dir> <viceroy binary> <main.wasm> <name> <port>
# Env OASIS_FASTLY_SERVICE_TOKEN: the bearer token (32+ chars). All files stay inside <fixture dir>/<name>.
set -euo pipefail
fixture="$1"; viceroy="$2"; wasm="$3"; name="$4"; port="$5"
[[ -n "${OASIS_FASTLY_SERVICE_TOKEN:-}" && ${#OASIS_FASTLY_SERVICE_TOKEN} -ge 32 ]] || { echo "OASIS_FASTLY_SERVICE_TOKEN (32+ chars) is required" >&2; exit 1; }
[[ "$name" =~ ^[a-z0-9-]+$ && "$port" =~ ^[0-9]+$ ]] || { echo "invalid name or port" >&2; exit 1; }
dir="$fixture/$name"
mkdir -m 700 "$dir"
( umask 077; printf '%s' "$OASIS_FASTLY_SERVICE_TOKEN" > "$dir/service_token" )
cat > "$dir/fastly.toml" <<EOF
manifest_version = 3
name = "oasis-kv-compute-service"
language = "javascript"

[local_server.kv_stores]
oasis_kv = []

[[local_server.secret_stores.oasis_secrets]]
key = "service_token"
file = "$dir/service_token"
EOF
"$viceroy" serve -C "$dir/fastly.toml" --addr "127.0.0.1:$port" "$wasm" >"$dir/viceroy.log" 2>&1 &
pid=$!
for _ in $(seq 1 60); do
  if ! kill -0 "$pid" 2>/dev/null; then cat "$dir/viceroy.log" >&2; echo "Viceroy exited" >&2; exit 1; fi
  code="$(curl -s -o /dev/null -w '%{http_code}' -H "Authorization: Bearer $OASIS_FASTLY_SERVICE_TOKEN" "http://127.0.0.1:$port/health" || true)"
  if [[ "$code" == 200 ]]; then echo "$pid"; exit 0; fi
  sleep 1
done
kill -TERM "$pid" 2>/dev/null || true
cat "$dir/viceroy.log" >&2
echo "Viceroy never became ready on port $port" >&2
exit 1
