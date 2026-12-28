#!/usr/bin/env bash
# Holon billing benchmark: one billed charge, current raw collections vs holons, on ONE local MongoDB replica set.
#
#   BENCH_MONGODB_URI=mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs Scripts/Benchmarks/run_holon_billing_benchmark.sh [out-dir] [extra benchmark args]
#
# Loopback only (the program refuses any other host). Never point this at Atlas, staging or production. No secrets.
# Exit code: 0 holons no slower at median and p95, 1 slower, 2 the benchmark failed. No secrets.
set -euo pipefail
cd "$(dirname "$0")/../.."
: "${BENCH_MONGODB_URI:?Set BENCH_MONGODB_URI to the local MongoDB replica set}"
out="${1:-benchmark-results}"
[ $# -gt 0 ] && shift
dotnet run --project ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks -c Release -m:2 -nr:false -p:UseSharedCompilation=false -- --out "$out" "$@"
