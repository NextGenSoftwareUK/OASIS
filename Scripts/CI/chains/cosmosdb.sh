#!/usr/bin/env bash
# Starts the Azure Cosmos DB Linux emulator, trusts its self-signed certificate and writes the harness settings to $1.
# The key is the emulator's published well-known key (the same one the harness has always used), not a secret.
set -euo pipefail
settings="$1"
docker run -d --name cosmosdb -p 127.0.0.1:8081:8081 -p 127.0.0.1:10250-10255:10250-10255 \
  -e AZURE_COSMOS_EMULATOR_PARTITION_COUNT=25 -e AZURE_COSMOS_EMULATOR_ENABLE_DATA_PERSISTENCE=false -e AZURE_COSMOS_EMULATOR_IP_ADDRESS_OVERRIDE=127.0.0.1 \
  mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:latest >/dev/null
for attempt in $(seq 1 180); do
  if curl -fsSk https://127.0.0.1:8081/_explorer/emulator.pem -o "$RUNNER_TEMP/emulator.crt" && [[ -s "$RUNNER_TEMP/emulator.crt" ]]; then break; fi
  [[ "$attempt" != 180 ]] || { docker logs --tail 60 cosmosdb; exit 1; }
  sleep 5
done
sudo cp "$RUNNER_TEMP/emulator.crt" /usr/local/share/ca-certificates/cosmos-emulator.crt
sudo update-ca-certificates
printf 'OASIS_COSMOSDB_ENDPOINT=https://127.0.0.1:8081\nOASIS_COSMOSDB_KEY=C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==\n' > "$settings"
