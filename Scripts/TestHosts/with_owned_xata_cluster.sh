#!/usr/bin/env bash
# Start the pinned Xata CI cluster for a qualification command.
set -euo pipefail
[[ $# -ge 2 ]]
reference=$1
shift
fixture_dir=$(mktemp -d "$RUNNER_TEMP/sandy-xata.XXXXXXXX")
cluster="sandy-xata-$GITHUB_RUN_ID"
export KUBECONFIG="$fixture_dir/kubeconfig"
export PATH="$fixture_dir:$PATH"
cleanup() {
  local status=$? teardown=0
  trap - EXIT
  if [[ -n "${tilt_pid:-}" ]]; then
    kill -- "-$tilt_pid" 2>/dev/null || true
    wait "$tilt_pid" 2>/dev/null || true
  fi
  if [[ -x "$fixture_dir/kind" ]]; then
    kind delete cluster --name "$cluster" || teardown=1
    local remaining
    remaining=$(docker ps -aq --filter "label=io.x-k8s.kind.cluster=$cluster") || teardown=1
    [[ -z "$remaining" ]] || teardown=1
  fi
  if [[ -n "${restore_inotify_instances:-}" ]]; then
    sudo sysctl -q -w "fs.inotify.max_user_instances=$restore_inotify_instances" || teardown=1
  fi
  rm -rf -- "$fixture_dir" || teardown=1
  if (( teardown != 0 )); then
    printf 'Owned Xata cluster teardown failed.\n' >&2
    exit 1
  fi
  exit "$status"
}
trap cleanup EXIT
# Kind, Tilt and WEB4 share this ephemeral runner's inotify user quota.
current_inotify_instances=$(sysctl -n fs.inotify.max_user_instances)
if (( current_inotify_instances < 1024 )); then
  restore_inotify_instances=$current_inotify_instances
  sudo sysctl -q -w fs.inotify.max_user_instances=1024
fi
curl --fail --silent --show-error --location --proto '=https' \
  https://kind.sigs.k8s.io/dl/v0.31.0/kind-linux-amd64 -o "$fixture_dir/kind"
echo 'eb244cbafcc157dff60cf68693c14c9a75c4e6e6fedaf9cd71c58117cb93e3fa  kind' | (cd "$fixture_dir" && sha256sum --check --status)
chmod 0755 "$fixture_dir/kind"
curl --fail --silent --show-error --location --proto '=https' \
  https://github.com/tilt-dev/tilt/releases/download/v0.35.1/tilt.0.35.1.linux.x86_64.tar.gz -o "$fixture_dir/tilt.tar.gz"
echo '065fd7ced548e30e2959f4b46273e987b9a46c5b78cf94da6946b84e7e3b3396  tilt.tar.gz' | (cd "$fixture_dir" && sha256sum --check --status)
tar -xzf "$fixture_dir/tilt.tar.gz" -C "$fixture_dir" tilt
kind create cluster --name "$cluster" --wait 8m
test "$(kubectl config current-context)" = "kind-$cluster"
(
  cd "$reference"
  exec setsid tilt up --stream -- core envoy-auth
) > "$fixture_dir/tilt.log" 2>&1 &
tilt_pid=$!
deadline=$((SECONDS + 2500))
while true; do
  status=$(curl --silent --max-time 3 -H 'Host: localhost' --output /dev/null --write-out '%{http_code}' http://127.0.0.1:5081/organizations || true)
  if [[ "$status" = 401 || "$status" = 403 ]] && kubectl -n xata rollout status deployment/auth --timeout=3s; then break; fi
  if (( SECONDS >= deadline )) || ! kill -0 "$tilt_pid" 2>/dev/null; then
    kubectl get deployments,pods -A
    printf 'Xata gateway readiness failed with HTTP %s.\n' "$status"
    exit 1
  fi
  sleep 10
done
# Give this isolated run its own CA for the native branch hostname.
umask 077
export OASIS_XATA_GATEWAY_CA="$fixture_dir/ca.pem"
openssl req -new -x509 -newkey rsa:2048 -nodes -days 1 -sha256 \
  -subj "/CN=OASIS owned Xata CI $GITHUB_RUN_ID" -addext 'basicConstraints=critical,CA:TRUE' \
  -keyout "$fixture_dir/ca.key" -out "$OASIS_XATA_GATEWAY_CA" 2>"$fixture_dir/openssl.log"
openssl req -new -newkey rsa:2048 -nodes -subj '/CN=*.127.0.0.1.nip.io' \
  -keyout "$fixture_dir/tls.key" -out "$fixture_dir/tls.csr" 2>>"$fixture_dir/openssl.log"
printf '%s\n' 'subjectAltName=DNS:*.127.0.0.1.nip.io' 'extendedKeyUsage=serverAuth' > "$fixture_dir/tls.ext"
openssl x509 -req -days 1 -sha256 -in "$fixture_dir/tls.csr" -CA "$OASIS_XATA_GATEWAY_CA" \
  -CAkey "$fixture_dir/ca.key" -CAcreateserial -extfile "$fixture_dir/tls.ext" \
  -out "$fixture_dir/tls.crt" 2>>"$fixture_dir/openssl.log"
chmod 0444 "$OASIS_XATA_GATEWAY_CA"
kubectl -n xata rollout status deployment/gateway --timeout=5m
kubectl -n xata create secret tls gateway-secret --cert="$fixture_dir/tls.crt" --key="$fixture_dir/tls.key" \
  --dry-run=client -o json | jq '{data}' |
  kubectl -n xata patch secret gateway-secret --type=merge --patch-file=/dev/stdin
kubectl -n xata rollout restart deployment/gateway
kubectl -n xata rollout status deployment/gateway --timeout=3m
"$@"
