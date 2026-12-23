#!/usr/bin/env bash
# Runs a command against an owned Agave test validator (Linux x86-64), then stops it and removes its files.
#   Scripts/TestHosts/with-local-agave.sh <command> [arguments]
# The command gets SOLANA_RPC_URL and OASIS_SOLANA_FRESH_KEYPAIR (a new key that holds the test ledger's coins).
set -euo pipefail
umask 077
(( $# > 0 )) || { echo "Usage: $0 <command> [arguments]" >&2; exit 2; }
version=4.3.0
sha256=c97289a8abb1d0efb497d8b5cb285baabd9b7f8ea6647f5d145c5dc8ff3611e8
work="$(mktemp -d "${RUNNER_TEMP:-/tmp}/oasis-agave.XXXXXXXX")"
validator=""
cleanup() {
  if [[ -n "$validator" ]]; then
    kill -TERM "$validator" 2>/dev/null || true
    for _ in {1..20}; do kill -0 "$validator" 2>/dev/null || break; sleep 0.25; done
    kill -KILL "$validator" 2>/dev/null || true
    wait "$validator" 2>/dev/null || true
  fi
  rm -rf -- "$work"
}
trap cleanup EXIT
curl --fail --silent --show-error --location --max-time 120 --output "$work/agave.tar.bz2" \
  "https://github.com/anza-xyz/agave/releases/download/v$version/solana-release-x86_64-unknown-linux-gnu.tar.bz2"
echo "$sha256  $work/agave.tar.bz2" | sha256sum --check
tar -xjf "$work/agave.tar.bz2" -C "$work"
rm -- "$work/agave.tar.bz2"
bin="$work/solana-release/bin"
export OASIS_SOLANA_FRESH_KEYPAIR="$work/keypair.json"
export SOLANA_RPC_URL=http://127.0.0.1:18899
"$bin/solana-keygen" new --silent --no-bip39-passphrase --outfile "$OASIS_SOLANA_FRESH_KEYPAIR"
"$bin/solana-test-validator" --ledger "$work/ledger" --mint "$("$bin/solana-keygen" pubkey "$OASIS_SOLANA_FRESH_KEYPAIR")" \
  --bind-address 127.0.0.1 --rpc-port 18899 --faucet-port 18900 --dynamic-port-range 18901-18927 --quiet >"$work/validator.log" 2>&1 &
validator=$!
for attempt in {1..90}; do
  kill -0 "$validator" 2>/dev/null || { tail -40 "$work/validator.log"; exit 1; }
  slot="$(curl --silent --max-time 2 -H 'Content-Type: application/json' "$SOLANA_RPC_URL" \
    --data '{"jsonrpc":"2.0","id":1,"method":"getSlot","params":[{"commitment":"finalized"}]}' | jq -r '.result // 0')" || slot=0
  [[ "$slot" =~ ^[0-9]+$ && "$slot" -gt 0 ]] && break
  [[ "$attempt" == 90 ]] && { tail -40 "$work/validator.log"; exit 1; }
  sleep 2
done
"$@"
