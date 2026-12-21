#!/usr/bin/env bash
# Starts a disposable Synapse homeserver (loopback, no federation, rate limits lifted), registers one user, creates one private room
# and writes the Matrix harness settings to $1.
set -euo pipefail
settings="$1"
image=matrixdotorg/synapse:v1.138.0
dir="$RUNNER_TEMP/synapse"
mkdir -p "$dir"
# Docker Hub occasionally times out issuing a pull token; retry the pull a few times before giving up.
for attempt in 1 2 3 4; do docker pull -q "$image" && break; [[ "$attempt" != 4 ]]; sleep 15; done
docker run --rm -v "$dir:/data" -e SYNAPSE_SERVER_NAME=oasis.test -e SYNAPSE_REPORT_STATS=no "$image" generate
sudo python3 - "$dir/homeserver.yaml" <<'PY'
import sys
path = sys.argv[1]
text = open(path).read()
text = text.replace("  - port: 8008\n", "  - port: 8008\n    bind_addresses: ['127.0.0.1']\n", 1)
text = text.replace('trusted_key_servers:\n  - server_name: "matrix.org"\n', "trusted_key_servers: []\n")
text = text.rstrip("\n") + "\nrc_message:\n  per_second: 1000\n  burst_count: 1000\n"
open(path, "w").write(text)
PY
container="$(docker run -d --network host -v "$dir:/data" "$image")"
for attempt in $(seq 1 90); do
  if curl -fsS http://127.0.0.1:8008/health >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 90 ]] || { docker logs --tail 40 "$container"; exit 1; }
  sleep 2
done
password="$(openssl rand -hex 16)"
docker exec "$container" register_new_matrix_user -c /data/homeserver.yaml -u oasis -p "$password" --no-admin http://127.0.0.1:8008
token="$(curl -fsS -X POST http://127.0.0.1:8008/_matrix/client/v3/login \
  -d "{\"type\":\"m.login.password\",\"identifier\":{\"type\":\"m.id.user\",\"user\":\"oasis\"},\"password\":\"$password\"}" | jq -er .access_token)"
room="$(curl -fsS -X POST -H "Authorization: Bearer $token" http://127.0.0.1:8008/_matrix/client/v3/createRoom -d '{"preset":"private_chat"}' | jq -er .room_id)"
printf 'MATRIXOASIS_HOMESERVER=http://127.0.0.1:8008\nMATRIXOASIS_ACCESSTOKEN=%s\nMATRIXOASIS_ROOMID=%s\nMATRIXOASIS_ENCRYPTIONKEY=%s\n' \
  "$token" "$room" "$(head -c 32 /dev/urandom | base64 -w0)" > "$settings"
