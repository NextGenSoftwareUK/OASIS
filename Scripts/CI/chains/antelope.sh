#!/usr/bin/env bash
# Starts a single-producer Antelope chain (AntelopeIO Spring, pinned and checksummed), deploys the checked-in OASIS contract to a
# fixture account and writes the Antelope harness settings to $1. The same fixture as the native storage verification.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/antelope"
mkdir -p "$fixture/wallet"
curl --fail --silent --show-error --location --max-time 120 \
  https://github.com/AntelopeIO/spring/releases/download/v1.2.2/antelope-spring_1.2.2_amd64.deb --output "$fixture/spring.deb"
echo "531ed1c965f94dd7732f5e900401f132170769c45b7589819a0ba1336627687a  $fixture/spring.deb" | sha256sum --check
sudo apt-get install -y -q "$fixture/spring.deb"
keys="$(cleos create key --to-console)"
private="$(sed -n 's/^Private key: //p' <<< "$keys")"
public="$(sed -n 's/^Public key: //p' <<< "$keys")"
[[ -n "$private" && -n "$public" ]]
jq -n --arg key "$public" --arg timestamp "$(date -u +%Y-%m-%dT%H:%M:%S.000)" '{initial_timestamp:$timestamp, initial_key:$key}' >"$fixture/genesis.json"
nohup nodeos --data-dir "$fixture/chain" --config-dir "$fixture/config" --genesis-json "$fixture/genesis.json" \
  --http-server-address 127.0.0.1:18888 --p2p-listen-endpoint 127.0.0.1:19876 \
  --plugin eosio::chain_api_plugin --plugin eosio::producer_plugin --enable-stale-production \
  --producer-name eosio --signature-provider "$public=KEY:$private" >"$fixture/node.log" 2>&1 &
nohup keosd --wallet-dir "$fixture/wallet" --http-server-address 127.0.0.1:18900 --unix-socket-path "$fixture/keosd.sock" >"$fixture/wallet.log" 2>&1 &
endpoint=http://127.0.0.1:18888
for attempt in $(seq 1 60); do
  if info="$(curl --fail --silent --max-time 2 "$endpoint/v1/chain/get_info")" && jq -e '.head_block_num > 1' <<< "$info" >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 60 ]] || { tail -40 "$fixture/node.log"; exit 1; }
  sleep 1
done
chain_id="$(jq -er '.chain_id' <<< "$info")"
cli=(cleos --url "$endpoint" --wallet-url http://127.0.0.1:18900)
"${cli[@]}" wallet create --to-console >"$fixture/wallet-password"
"${cli[@]}" wallet import --private-key "$private"
"${cli[@]}" create account eosio oasisfixture "$public" "$public"
"${cli[@]}" set contract oasisfixture Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EOSIOOASIS/SmartContracts/build/oasis oasis.wasm oasis.abi -p oasisfixture@active
# The set-contract transaction is only "executed locally": wait until the node serves the contract's ABI and has produced a few more blocks.
head="$(curl -fsS "$endpoint/v1/chain/get_info" | jq -r .head_block_num)"
for attempt in $(seq 1 60); do
  abi="$(curl -fsS -X POST "$endpoint/v1/chain/get_abi" -d '{"account_name":"oasisfixture"}' || true)"
  now="$(curl -fsS "$endpoint/v1/chain/get_info" | jq -r .head_block_num)"
  if jq -e '(["setdetail","softdetail","harddetail"] - [.abi.actions[].name]) == []' <<< "$abi" >/dev/null 2>&1 && (( now >= head + 4 )); then break; fi
  [[ "$attempt" != 60 ]] || { echo "the OASIS contract was not confirmed on the local chain" >&2; tail -40 "$fixture/node.log"; exit 1; }
  sleep 1
done
printf 'OASIS_ANTELOPE_ENDPOINT=%s\nOASIS_ANTELOPE_ACCOUNT=oasisfixture\nOASIS_ANTELOPE_CHAIN_ID=%s\nOASIS_ANTELOPE_PRIVATE_KEY=%s\n' "$endpoint" "$chain_id" "$private" > "$settings"
