#!/usr/bin/env bash
# GitHub Actions only: starts a pinned local Solana test validator for the rest of the job, so tests never
# contact a public Solana network. Writes OASIS_SOLANA_LOCAL_RPC (HTTPS), OASIS_SOLANA_LOCAL_GENESIS and
# SSL_CERT_FILE to GITHUB_ENV. The throwaway runner removes the processes and files with the job.
set -euo pipefail
: "${RUNNER_TEMP:?Run this in GitHub Actions.}" "${GITHUB_ENV:?Run this in GitHub Actions.}"
fixture="$(mktemp -d "$RUNNER_TEMP/oasis-solana.XXXXXXXX")"
proxy="$(cd "$(dirname "$0")" && pwd)/solana_rpc_tls_proxy.py"
curl --fail --silent --show-error --location --max-time 120 \
  https://github.com/anza-xyz/agave/releases/download/v4.3.0/solana-release-x86_64-unknown-linux-gnu.tar.bz2 \
  --output "$fixture/agave.tar.bz2"
echo "c97289a8abb1d0efb497d8b5cb285baabd9b7f8ea6647f5d145c5dc8ff3611e8  $fixture/agave.tar.bz2" | sha256sum --check
tar -xjf "$fixture/agave.tar.bz2" -C "$fixture"
rm -- "$fixture/agave.tar.bz2"
bin="$fixture/solana-release/bin"
"$bin/solana-keygen" new --silent --no-bip39-passphrase --outfile "$fixture/mint.json"
rpc=http://127.0.0.1:18899
nohup "$bin/solana-test-validator" --ledger "$fixture/ledger" --mint "$("$bin/solana-keygen" pubkey "$fixture/mint.json")" \
  --bind-address 127.0.0.1 --rpc-port 18899 --faucet-port 18900 --dynamic-port-range 18901-18927 --quiet \
  >"$fixture/validator.log" 2>&1 &
for attempt in $(seq 1 90); do
  slot="$(curl --silent --max-time 2 -H 'Content-Type: application/json' \
    --data '{"jsonrpc":"2.0","id":1,"method":"getSlot","params":[{"commitment":"finalized"}]}' \
    "$rpc" | jq -r '.result // 0')" || slot=0
  if [[ "$slot" =~ ^[0-9]+$ && "$slot" -gt 0 ]]; then break; fi
  if [[ "$attempt" == 90 ]]; then tail -40 "$fixture/validator.log"; exit 1; fi
  sleep 2
done
genesis="$("$bin/solana" genesis-hash --url "$rpc")"
[[ "$genesis" =~ ^[1-9A-HJ-NP-Za-km-z]{32,44}$ ]]
openssl req -x509 -newkey rsa:2048 -noenc -days 1 -subj '/CN=127.0.0.1' \
  -addext 'subjectAltName=IP:127.0.0.1' -keyout "$fixture/key.pem" -out "$fixture/cert.pem" 2>/dev/null
nohup python3 "$proxy" "$fixture/cert.pem" "$fixture/key.pem" 18899 18932 >"$fixture/proxy.log" 2>&1 &
curl --fail --silent --retry 10 --retry-all-errors --retry-delay 1 --max-time 5 --cacert "$fixture/cert.pem" \
  -H 'Content-Type: application/json' --data '{"jsonrpc":"2.0","id":1,"method":"getGenesisHash"}' \
  https://127.0.0.1:18932/ | jq -e --arg genesis "$genesis" '.result == $genesis' >/dev/null
cat /etc/ssl/certs/ca-certificates.crt "$fixture/cert.pem" > "$fixture/ca-bundle.pem"
{
  echo "OASIS_SOLANA_LOCAL_RPC=https://127.0.0.1:18932/"
  echo "OASIS_SOLANA_LOCAL_GENESIS=$genesis"
  echo "SSL_CERT_FILE=$fixture/ca-bundle.pem"
} >> "$GITHUB_ENV"
echo "Local Solana test validator ready at finalized slot $slot."
