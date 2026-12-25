#!/usr/bin/env bash
# Builds the on-chain programs a local Solana validator needs, from their source at fixed commits, so tests read no public
# network. Usage: build-solana-programs.sh <solana release bin dir> <output dir>
# Prints the solana-test-validator arguments that load them, one per line. Add a program by adding one line to PROGRAMS.
set -euo pipefail
bin="$(cd "$1" && pwd)"
mkdir -p "$2"
out="$(cd "$2" && pwd)"

# name | repository | commit | program's Cargo.toml | built file | program id | sha256 of the built file
# An empty sha256 means no build has been recorded yet: the run prints it, to be written here.
PROGRAMS='
token-metadata|https://github.com/metaplex-foundation/mpl-token-metadata|99fe7d181c73bb659d24002945cf4f01a6a5b216|programs/token-metadata/program/Cargo.toml|token_metadata.so|metaqbxxUerdq28cj1RbAWkYQm3ybzjb6a8bt518x1s|
bubblegum|https://github.com/metaplex-foundation/mpl-bubblegum|79e1a1954bddb7fe5dcd52a5570a66a9f7d465e4|programs/bubblegum/program/Cargo.toml|bubblegum.so|BGUMAp9Gq7iTEuizy4pqaxsTyUCBK68MDfK752saRPUY|
account-compression|https://github.com/metaplex-foundation/mpl-account-compression|eb704f9019e976217bbcecd3900de65b47357575|programs/account-compression/Cargo.toml|mpl_account_compression.so|mcmt6YrQEMKw8Mw43FmpRLmf7BqRnFMKmAcbxE3xkAW|
noop|https://github.com/metaplex-foundation/mpl-account-compression|eb704f9019e976217bbcecd3900de65b47357575|programs/noop/Cargo.toml|mpl_noop.so|mnoopTCrg4p8ry25e4bcWA9XZjbNjMTfgYVGGEdRsf3|
core|https://github.com/metaplex-foundation/mpl-core|8c5cee35199a7d103e181de7b13f2e20b1e20103|programs/mpl-core/Cargo.toml|mpl_core_program.so|CoREENxT6tW1HoK8ypY1SxRMZTcVPm7R94rH4PZNhX7d|
'

while IFS='|' read -r name repo commit manifest file id sha; do
  [[ -n "$name" ]] || continue
  [[ "$commit" =~ ^[a-f0-9]{40}$ ]]
  src="$out/src/$name"
  git init -q "$src"
  git -C "$src" fetch -q --depth 1 "$repo" "$commit"
  git -C "$src" checkout -q FETCH_HEAD
  PATH="$bin:$PATH" cargo-build-sbf --manifest-path "$src/$manifest" --sbf-out-dir "$out" >&2
  test -f "$out/$file"
  built="$(sha256sum "$out/$file" | cut -d' ' -f1)"
  if [[ -z "$sha" ]]; then
    echo "UNRECORDED sha256 for $name: $built" >&2
  elif [[ "$sha" != "$built" ]]; then
    echo "$name: built sha256 $built, recorded $sha" >&2
    exit 1
  fi
  printf '%s\n' --bpf-program "$id" "$out/$file"
done <<< "$PROGRAMS"
