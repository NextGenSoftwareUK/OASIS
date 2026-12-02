#!/usr/bin/env bash
# Runs the Firebase Realtime Database emulator (pinned jar, checksum verified) with open rules and the OASIS indexes, and writes the harness settings to $1.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/firebase"
mkdir -p "$dir"
curl -fsSL 'https://storage.googleapis.com/firebase-preview-drop/emulator/firebase-database-emulator-v4.11.2.jar' -o "$dir/database.jar"
echo 'b70d99344caf17c98b6f910fa8f6edf32a7c016cb1035e8915f70d38901eb97f  database.jar' | (cd "$dir" && sha256sum -c)
ns=demo-oasis-harness
url=http://127.0.0.1:19091
(cd "$dir" && nohup java -Xms64m -Xmx256m -XX:ActiveProcessorCount=2 -jar database.jar --host 127.0.0.1 --port 19091 --single_project_mode Error >"$dir/server.log" 2>&1 &)
for attempt in $(seq 1 60); do
  if curl -fsS --max-time 3 -H 'Authorization: Bearer owner' "$url/.json?ns=$ns" | jq -e '. == null' >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 60 ]] || { cat "$dir/server.log"; exit 1; }
  sleep 1
done
curl -fsS --max-time 5 -X PUT -H 'Authorization: Bearer owner' -H 'Content-Type: application/json' \
  -d '{"rules":{".read":true,".write":true,"oasis_avatars":{".indexOn":["username","email"]},"oasis_avatar_details":{".indexOn":["username","email"]},"oasis_holons":{".indexOn":["parentHolonId"]}}}' \
  "$url/.settings/rules.json?ns=$ns" >/dev/null
printf 'FIREBASEOASIS_DATABASEURL=%s\nOASIS_FIREBASE_NAMESPACE=%s\n' "$url" "$ns" > "$settings"
