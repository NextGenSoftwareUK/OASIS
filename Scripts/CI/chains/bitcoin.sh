#!/usr/bin/env bash
# Starts a Bitcoin regtest node with Esplora and Kubo, funds a throwaway storage key and writes the harness settings
# to $1. The same images and funding as the Bitcoin storage verification; these coins exist only on this node.
set -euo pipefail
settings="$1"
docker run -d --name esplora -p 127.0.0.1:3002:80 \
  blockstream/esplora@sha256:1d5c64df311cce3e7ab6fd5749f8e65c20099186014c058e561cbf52085ef6db \
  bash -c '/srv/explorer/run.sh bitcoin-regtest explorer' >/dev/null
docker run -d --name kubo -p 127.0.0.1:5001:5001 \
  ipfs/kubo@sha256:97ece99cfccea95613ab3634f761d0200e9e8b1f49294b5428e19b5b9056759d daemon --offline >/dev/null
api=http://127.0.0.1:3002/regtest/api
bitcoin() { docker exec esplora /srv/explorer/bitcoin/bin/bitcoin-cli -conf=/data/.bitcoin.conf -datadir=/data/bitcoin -regtest "$@"; }
# Esplora indexes the regtest chain before it answers; under load that takes minutes, so wait up to eight.
for attempt in $(seq 1 240); do
  if curl -fsS "$api/blocks/tip/height" >/dev/null 2>&1 && curl -fsS -X POST http://127.0.0.1:5001/api/v0/version >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 240 ]] || { docker logs --tail 40 esplora; docker logs --tail 20 kubo; exit 1; }
  sleep 2
done
bitcoin -named createwallet wallet_name=oasis-regtest >/dev/null
miner="$(bitcoin -rpcwallet=oasis-regtest getnewaddress)"
bitcoin -rpcwallet=oasis-regtest generatetoaddress 101 "$miner" >/dev/null
# A throwaway regtest key in the WIF form the provider takes, and its native SegWit address.
work="$(mktemp -d "$RUNNER_TEMP/btc.XXXXXXXX")"
openssl ecparam -name secp256k1 -genkey -noout -out "$work/key.pem"
openssl ec -in "$work/key.pem" -outform DER -out "$work/key.der" 2>/dev/null
openssl ec -in "$work/key.pem" -pubout -conv_form compressed -outform DER -out "$work/pub.der" 2>/dev/null
read -r wif address < <(WORK="$work" python3 - <<'PY'
import hashlib, os
work = os.environ['WORK']
der = open(work + '/key.der', 'rb').read()
secret = der[7:39]  # SEC1: SEQUENCE, version 1, then the 32-byte private key octet string
assert der[5:7] == bytes([4, 32])
public = open(work + '/pub.der', 'rb').read()[-33:]
alphabet = '123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz'
payload = bytes([0xEF]) + secret + bytes([1])
raw = payload + hashlib.sha256(hashlib.sha256(payload).digest()).digest()[:4]
number, wif = int.from_bytes(raw, 'big'), ''
while number:
    number, digit = divmod(number, 58)
    wif = alphabet[digit] + wif
charset = 'qpzry9x8gf2tvdw0s3jn54khce6mua7l'
def polymod(values):
    check = 1
    for value in values:
        top = check >> 25
        check = ((check & 0x1ffffff) << 5) ^ value
        for bit, generator in enumerate((0x3b6a57b2, 0x26508e6d, 0x1ea119fa, 0x3d4233dd, 0x2a1462b3)):
            if (top >> bit) & 1:
                check ^= generator
    return check
program = hashlib.new('ripemd160', hashlib.sha256(public).digest()).digest()
accumulator, bits, data = 0, 0, [0]
for byte in program:
    accumulator, bits = (accumulator << 8) | byte, bits + 8
    while bits >= 5:
        bits -= 5
        data.append((accumulator >> bits) & 31)
hrp = 'bcrt'
expanded = [ord(c) >> 5 for c in hrp] + [0] + [ord(c) & 31 for c in hrp]
checksum = polymod(expanded + data + [0] * 6) ^ 1
data += [(checksum >> 5 * (5 - i)) & 31 for i in range(6)]
print(wif, hrp + '1' + ''.join(charset[d] for d in data))
PY
)
rm -rf -- "${work:?}"
for output in $(seq 1 40); do
  bitcoin -rpcwallet=oasis-regtest -named sendtoaddress address="$address" amount=0.5 fee_rate=2 >/dev/null
  # The mempool rejects long chains of unconfirmed spends, so confirm every ten payments.
  if (( output % 10 == 0 )); then bitcoin generatetoaddress 1 "$miner" >/dev/null; fi
done
bitcoin generatetoaddress 1 "$miner" >/dev/null
for attempt in $(seq 1 120); do
  if [[ "$(curl -fsS "$api/address/$address/utxo" | jq '[.[] | select(.status.confirmed)] | length')" == 40 ]]; then break; fi
  [[ "$attempt" != 120 ]]
  sleep 1
done
printf '%s\n' "OASIS_LOCAL_BITCOIN_API=$api" "OASIS_LOCAL_BITCOIN_KEY=$wif" "OASIS_BITCOIN_KUBO_API=http://127.0.0.1:5001" \
  "OASIS_BITCOIN_STORAGE_KEY=$(openssl rand -base64 32)" > "$settings"
