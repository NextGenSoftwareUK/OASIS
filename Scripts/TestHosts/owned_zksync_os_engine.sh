#!/usr/bin/env bash
# Reuse the published SSO deployment fixture with runner-loopback endpoints.
set -euo pipefail
[[ "${GITHUB_ACTIONS:-}" == true && "$GITHUB_RUN_ID" =~ ^[0-9]+$ && "$GITHUB_RUN_ATTEMPT" =~ ^[0-9]+$ ]]
fixture="$RUNNER_TEMP/oasis-sandy-zksync-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT"
stack="$GITHUB_WORKSPACE/SSO"
export COMPOSE_PROJECT_NAME="sandy-sso-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT"
export SANDY_SSO_L1_STATE="$fixture/l1-state.json"
compose=(docker compose -f "$stack/docker-compose.stack.yml" -f "$fixture/owner.yml")
cleanup() {
  [[ "$fixture" == "$RUNNER_TEMP"/oasis-sandy-zksync-* && ! -L "$fixture" ]]
  if [[ -f "$fixture/owner.yml" ]]; then
    "${compose[@]}" down --volumes --remove-orphans
    local compose_label="com.docker.compose.project=$COMPOSE_PROJECT_NAME"
    [[ -z "$(docker ps -aq --filter "label=$compose_label")" ]]
    [[ -z "$(docker volume ls -q --filter "label=$compose_label")" ]]
    [[ -z "$(docker network ls -q --filter "label=$compose_label")" ]]
  fi
  rm -rf -- "$fixture"
}
case "${1:-}" in
  cleanup) cleanup; exit ;;
  prepare) umask 077; mkdir "$fixture" ;;
  *) exit 2 ;;
esac
trap 'status=$?; if (( status != 0 )); then cleanup; fi' EXIT
cat > "$fixture/owner.yml" <<'YAML'
services:
  l1:
    ports: !override
      - "127.0.0.1:5010:5010"
    volumes:
      - ${SANDY_SSO_L1_STATE}:/l1-state.json:ro
    labels:
      owner: sandy-gpt
  zksyncos:
    ports: !override
      - "127.0.0.1:3050:3050"
    labels:
      owner: sandy-gpt
volumes:
  zksyncos_db:
    labels:
      owner: sandy-gpt
YAML
export SANDY_SSO_L1_STATE="$fixture/l1-state.json"
gzip -dc "$stack/dev/zksyncos/l1-state.json.gz" > "$SANDY_SSO_L1_STATE"
jq -e "type == \"object\"" "$SANDY_SSO_L1_STATE" >/dev/null
"${compose[@]}" up -d l1 zksyncos
for specification in l1:5010 zksyncos:3050; do
  service=${specification%:*}
  port=${specification#*:}
  container=$("${compose[@]}" ps -q "$service")
  docker inspect "$container" | jq -e --arg port "$port" '
    length == 1 and .[0].Config.Labels.owner == "sandy-gpt"
    and .[0].HostConfig.PortBindings == {($port + "/tcp"): [{HostIp: "127.0.0.1", HostPort: $port}]}
  ' >/dev/null
done
rpc=http://127.0.0.1:3050
for try in {1..60}; do
  if [[ "$(cast chain-id --rpc-url "$rpc" 2>/dev/null || true)" == 6565 ]]; then break; fi
  sleep 2
done
[[ "$(cast chain-id --rpc-url "$rpc")" == 6565 ]]

# The upstream bridge fixture moves local L1 funds to this throwaway deployer on the private L2.
key="$(python3 -c 'import pathlib,re,sys; t=pathlib.Path(sys.argv[1]).read_text(); print(re.search(r"^PRIVATE_KEY=.*?(0x[0-9a-fA-F]{64})",t,re.M).group(1))' "$stack/scripts/deploy-sso-contracts.sh")"
contracts_root="$GITHUB_WORKSPACE/SSOContracts"
mkdir -p "$fixture/bridge/js"
cp "$contracts_root"/{package.json,pnpm-lock.yaml} "$fixture/bridge/"
cp "$contracts_root/js/bridge-funds.ts" "$fixture/bridge/js/"
pnpm --dir "$fixture/bridge" install --frozen-lockfile --ignore-scripts --store-dir "$fixture/pnpm-store"
PRIVATE_KEY="$key" L1_RPC_URL=http://127.0.0.1:5010 L2_RPC_URL="$rpc" MIN_L2_BALANCE=1 BRIDGE_AMOUNT=2 \
  timeout 180 pnpm --dir "$fixture/bridge" exec tsx js/bridge-funds.ts
deployer="$(cast wallet address --private-key "$key")"
[[ "$(cast balance --rpc-url "$rpc" "$deployer")" != 0 ]]
cd "$contracts_root"
forge soldeer install
forge build
for contract in EOAKeyValidator SessionKeyValidator WebAuthnValidator; do
  target="src/modules/$contract.sol:$contract"
  forge create "$target" --rpc-url "$rpc" --private-key "$key" --legacy --broadcast --json > "$fixture/$contract.deployment.json"
  address="$(jq -er '.deployedTo | ascii_downcase' "$fixture/$contract.deployment.json")"
  [[ "$address" =~ ^0x[0-9a-f]{40}$ ]]
  forge inspect "$target" deployedBytecode > "$fixture/$contract.runtime"
  printf '%s\n' "$address" >> "$fixture/validators"
done
unset key

mapfile -t validators < "$fixture/validators"
for try in {1..180}; do
  code="$(cast code "${validators[2]}" --block finalized --rpc-url "$rpc" 2>/dev/null || true)"
  if [[ "$code" == "$(cat "$fixture/WebAuthnValidator.runtime")" ]]; then break; fi
  sleep 2
done
contracts=(EOAKeyValidator SessionKeyValidator WebAuthnValidator)
for index in 0 1 2; do
  code="$(cast code "${validators[$index]}" --block finalized --rpc-url "$rpc")"
  [[ "$code" == "$(cat "$fixture/${contracts[$index]}.runtime")" && "$code" != 0x ]]
done
genesis="$(cast block 0 --json --rpc-url "$rpc" | jq -er .hash)"
python3 - "$fixture" "$genesis" <<'PY'
import hashlib
import json
import pathlib
import sys

root = pathlib.Path(sys.argv[1])
addresses = (root / "validators").read_text().splitlines()
contracts = ("EOAKeyValidator", "SessionKeyValidator", "WebAuthnValidator")
modules = []
for address, name in zip(addresses, contracts, strict=True):
    code = (root / f"{name}.runtime").read_text().strip()
    modules.append({"address": address, "runtimeSha256": hashlib.sha256(bytes.fromhex(code[2:])).hexdigest()})
(root / "deployment.json").write_text(json.dumps({
    "chainId": "6565", "genesisHash": sys.argv[2], "modules": modules,
}), encoding="ascii")
PY
printf 'OASIS_SANDBOX_ZKSYNC_OS_DEPLOYMENT=%s\n' "$fixture/deployment.json" >> "$GITHUB_ENV"
