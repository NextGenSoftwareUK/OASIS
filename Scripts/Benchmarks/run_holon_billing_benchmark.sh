#!/usr/bin/env bash
# Holon billing benchmark: frozen raw-MongoDB billing path vs the holon ledger path, on ONE local MongoDB replica set.
#
#   BENCH_MONGODB_URI=mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs Scripts/Benchmarks/run_holon_billing_benchmark.sh [out-dir] [extra benchmark args]
#
# Loopback only (the program refuses any other host). Never point this at Atlas, staging or production. No secrets.
# Exit code: 0 within budget, 1 over budget (added p95 latency >= 5 ms or storage >= 2x), 2 the benchmark itself failed.
# Defaults: 10,000 billed requests per side (also the 10,000 records measured for storage), 200 warm-up, 50 subscribers.
set -euo pipefail
cd "$(dirname "$0")/../.."
: "${BENCH_MONGODB_URI:?Set BENCH_MONGODB_URI to the local MongoDB replica set}"
out="${1:-benchmark-results}"
[ $# -gt 0 ] && shift
dotnet run --project ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks -c Release -m:2 -nr:false -p:UseSharedCompilation=false -- --out "$out" "$@"
