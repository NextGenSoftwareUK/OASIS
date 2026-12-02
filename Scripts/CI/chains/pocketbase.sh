#!/usr/bin/env bash
# Runs PocketBase (official release, checksum verified), creates a superuser and the three OASIS collections, and writes the harness settings to $1.
set -euo pipefail
settings="$1"
version=0.28.4
dir="$RUNNER_TEMP/pocketbase"
mkdir -p "$dir"
base="https://github.com/pocketbase/pocketbase/releases/download/v$version"
zip="pocketbase_${version}_linux_amd64.zip"
curl -fsSL "$base/$zip" -o "$dir/$zip"
curl -fsSL "$base/checksums.txt" -o "$dir/checksums.txt"
(cd "$dir" && grep " $zip\$" checksums.txt | sha256sum --check)
(cd "$dir" && unzip -q -o "$zip" pocketbase)
email="oasis-harness@example.com"
password="$(openssl rand -hex 16)"
"$dir/pocketbase" superuser upsert "$email" "$password" --dir "$dir/pb_data"
(cd "$dir" && nohup ./pocketbase serve --http 127.0.0.1:8090 --dir "$dir/pb_data" >"$dir/server.log" 2>&1 &)
for attempt in $(seq 1 60); do
  if curl -fsS http://127.0.0.1:8090/api/health >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 60 ]] || { cat "$dir/server.log"; exit 1; }
  sleep 1
done
token="$(curl -fsS -X POST http://127.0.0.1:8090/api/collections/_superusers/auth-with-password \
  -H 'Content-Type: application/json' -d "{\"identity\":\"$email\",\"password\":\"$password\"}" | jq -er .token)"
create() { # <name> <fields json>
  local body status
  body="$(mktemp)"
  status="$(curl -sS -o "$body" -w '%{http_code}' -X POST http://127.0.0.1:8090/api/collections -H "Authorization: $token" -H 'Content-Type: application/json' \
    -d "{\"name\":\"$1\",\"type\":\"base\",\"fields\":$2,\"indexes\":[\"CREATE UNIQUE INDEX idx_$1_oasis_id ON $1 (oasis_id)\"]}")"
  [[ "$status" == 200 ]] || { echo "creating $1 returned $status: $(cat "$body")" >&2; exit 1; }
}
text='{"type":"text"'
create oasis_avatars "[{\"name\":\"oasis_id\",$text},{\"name\":\"username\",$text},{\"name\":\"email\",$text},{\"name\":\"is_deleted\",\"type\":\"bool\"},{\"name\":\"data_json\",$text,\"max\":0}]"
create oasis_avatar_details "[{\"name\":\"oasis_id\",$text},{\"name\":\"username\",$text},{\"name\":\"email\",$text},{\"name\":\"data_json\",$text,\"max\":0}]"
create oasis_holons "[{\"name\":\"oasis_id\",$text},{\"name\":\"parent_holon_id\",$text},{\"name\":\"holon_type\",\"type\":\"number\"},{\"name\":\"is_deleted\",\"type\":\"bool\"},{\"name\":\"data_json\",$text,\"max\":0}]"
printf 'POCKETBASEOASIS_BASEURL=http://127.0.0.1:8090\nPOCKETBASEOASIS_ADMINEMAIL=%s\nPOCKETBASEOASIS_ADMINPASSWORD=%s\n' "$email" "$password" > "$settings"
