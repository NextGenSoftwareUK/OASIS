#!/usr/bin/env bash
# Local Supabase-shaped stack: PostgreSQL with the OASIS schema, PostgREST (pinned, checksummed) with a signed service-role token, and nginx
# mapping /rest/v1/ to PostgREST as the Supabase gateway does. Writes the Supabase harness settings to $1.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/supabase"
mkdir -p "$dir"
archive="$dir/postgrest.tar.xz"
curl --fail --silent --show-error --location --max-time 90 --output "$archive" \
  https://github.com/PostgREST/postgrest/releases/download/v16.5/postgrest-v16.5-linux-static-x86-64.tar.xz
printf '%s  %s\n' 5099e7ada38f9f6846cd87c14c5f158b7c165f1e9959665ad412e61f4dceba95 "$archive" | sha256sum --check
tar -xJf "$archive" -C "$dir" postgrest
password="$(openssl rand -hex 24)"
docker run -d --name supabase-pg -p 127.0.0.1:15432:5432 -e POSTGRES_PASSWORD="$password" -e POSTGRES_DB=oasis postgres:16 >/dev/null
for attempt in $(seq 1 60); do
  if docker exec supabase-pg pg_isready -h 127.0.0.1 -U postgres -d oasis >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 60 ]] || exit 1
  sleep 2
done
sql() { docker exec -i supabase-pg psql -X -v ON_ERROR_STOP=1 -U postgres -d oasis; }
echo 'CREATE ROLE anon NOLOGIN; CREATE ROLE authenticated NOLOGIN; CREATE ROLE service_role NOLOGIN BYPASSRLS;' | sql
for part in storage replication outbound; do
  sql < "Providers/Cloud/NextGenSoftware.OASIS.API.Providers.SupabaseOASIS/supabase-$part-schema.sql" >/dev/null
done
secret="$(openssl rand -hex 32)"
token="$(PGRST_JWT_SECRET="$secret" python3 - <<'PY'
import base64, hashlib, hmac, json, os, time
def encode(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=")
claims = json.dumps({"role": "service_role", "exp": int(time.time()) + 3600}).encode()
body = encode(b'{"alg":"HS256","typ":"JWT"}') + b"." + encode(claims)
print((body + b"." + encode(hmac.digest(os.environ["PGRST_JWT_SECRET"].encode(), body, hashlib.sha256))).decode())
PY
)"
(cd "$dir" && PGRST_DB_SCHEMAS=public PGRST_SERVER_HOST=127.0.0.1 PGRST_SERVER_PORT=18091 PGRST_JWT_SECRET="$secret" \
  PGRST_DB_URI="postgresql://postgres:$password@127.0.0.1:15432/oasis" nohup ./postgrest >"$dir/postgrest.log" 2>&1 &)
curl -sS --retry 30 --retry-all-errors --retry-delay 1 --max-time 3 -f -H "Authorization: Bearer $token" \
  "http://127.0.0.1:18091/oasis_holons?select=id&limit=0" >/dev/null || { tail -30 "$dir/postgrest.log"; exit 1; }
cat > "$dir/nginx.conf" <<'CONF'
events {}
http {
  server {
    listen 127.0.0.1:18080;
    location /rest/v1/ { proxy_pass http://127.0.0.1:18091/; }
  }
}
CONF
docker run -d --name supabase-gateway --network host -v "$dir/nginx.conf:/etc/nginx/nginx.conf:ro" nginx:1.27 >/dev/null
for attempt in $(seq 1 30); do
  if curl -fsS -H "Authorization: Bearer $token" "http://127.0.0.1:18080/rest/v1/oasis_holons?select=id&limit=0" >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 30 ]] || { docker logs supabase-gateway; exit 1; }
  sleep 1
done
printf 'SUPABASEOASIS_SUPABASEURL=http://127.0.0.1:18080\nSUPABASEOASIS_APIKEY=%s\n' "$token" > "$settings"
