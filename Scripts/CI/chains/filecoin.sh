#!/usr/bin/env bash
# Starts a disposable local Filecoin (Lotus 2k) devnet, funds a fresh FEVM owner key and deploys the Web3Core storage contracts, then writes
# the Filecoin harness settings to $1. Local test FIL only; the RPC is loopback.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/filecoin"
mkdir -p "$fixture"
bash Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.FilecoinOASIS.IntegrationTests/Fixture/start-lotus-devnet.sh "$fixture"
set -a; source "$fixture/settings.env"; set +a
printf 'FILECOINOASIS_HOSTURI=%s\nFILECOINOASIS_CHAINPRIVATEKEY=%s\nFILECOINOASIS_CONTRACTADDRESS=%s\nFILECOINOASIS_CHAINID=%s\nOASIS_WEB3CORE_STORAGE_ENCRYPTION_KEY=%s\n' \
  "$OASIS_FILECOIN_FEVM_RPC" "$OASIS_FILECOIN_FEVM_PRIVATE_KEY" "$OASIS_FILECOIN_FEVM_CONTRACT_ASYNC" "$OASIS_FILECOIN_FEVM_CHAIN_ID" "$OASIS_WEB3CORE_STORAGE_ENCRYPTION_KEY" > "$settings"
