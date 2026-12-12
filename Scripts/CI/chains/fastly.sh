#!/usr/bin/env bash
# Runs the OASIS KV Compute service on Fastly's official local runtime Viceroy 0.22.0 with an empty KV store (the FastlyOASIS
# native storage fixture; no Fastly account is involved) and writes the Fastly harness settings to $1.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/fastly"
mkdir -p "$fixture"
cargo install viceroy --version 0.22.0 --locked --root "$fixture/viceroy-bin" --quiet
viceroy="$fixture/viceroy-bin/bin/viceroy"
[[ "$("$viceroy" --version)" == "viceroy 0.22.0" ]]
compute_dir="$PWD/Providers/Storage/NextGenSoftware.OASIS.API.Providers.FastlyOASIS/ComputeService"
npm ci --prefix "$compute_dir" --no-audit --no-fund
npm run build --prefix "$compute_dir"
export OASIS_FASTLY_SERVICE_TOKEN="$(openssl rand -hex 32)"
Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.FastlyOASIS.IntegrationTests/fixture/start-viceroy.sh \
  "$fixture" "$viceroy" "$compute_dir/bin/main.wasm" viceroy-harness 17681 >/dev/null
printf 'FASTLYOASIS_SERVICEURL=http://127.0.0.1:17681\nFASTLYOASIS_SERVICETOKEN=%s\n' "$OASIS_FASTLY_SERVICE_TOKEN" > "$settings"
