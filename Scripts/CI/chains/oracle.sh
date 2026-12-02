#!/usr/bin/env bash
# Starts Oracle Database Free (gvenzl image) with an application user and writes the OracleDB harness settings to $1.
set -euo pipefail
settings="$1"
password="$(openssl rand -hex 12)"
docker run -d --name oracle -p 127.0.0.1:1521:1521 -e ORACLE_PASSWORD="$password" -e APP_USER=oasis -e APP_USER_PASSWORD="$password" \
  gvenzl/oracle-free:23.7-slim-faststart >/dev/null
for attempt in $(seq 1 120); do
  if docker exec oracle healthcheck.sh >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 120 ]] || { docker logs --tail 40 oracle; exit 1; }
  sleep 5
done
printf 'ORACLEDBOASIS_CONNECTIONSTRING=User Id=oasis;Password=%s;Data Source=127.0.0.1:1521/FREEPDB1\n' "$password" > "$settings"
