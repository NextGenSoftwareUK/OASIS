#!/usr/bin/env bash
# Holon billing benchmark: frozen raw-MongoDB billing path vs the holon ledger path, on ONE local MongoDB replica set.
#
#   BENCH_MONGODB_URI=mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs Scripts/Benchmarks/run_holon_billing_benchmark.sh [out-dir] [extra benchmark args]
#
# Loopback only (the program refuses any other host). Never point this at Atlas, staging or production. No secrets.
# Exit code: 0 within budget, 1 over budget (added p95 latency >= 25 ms or storage >= 10x), 2 the benchmark itself failed.
# Defaults: 1,000 billed requests per side (storage is scaled to 10,000 records), 100 warm-up, 50 subscribers.
# The new side also prints MongoDB command counts, plans and top commands after every 250 requests (also saved as diagnostics.txt).
set -euo pipefail
cd "$(dirname "$0")/../.."
: "${BENCH_MONGODB_URI:?Set BENCH_MONGODB_URI to the local MongoDB replica set}"
out="${1:-benchmark-results}"
[ $# -gt 0 ] && shift
dotnet run --project ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks -c Release -m:2 -nr:false -p:UseSharedCompilation=false -- --out "$out" "$@"
