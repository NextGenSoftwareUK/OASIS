#!/usr/bin/env bash
# Agave 3.0.14 uses std::fs when the container denies io_uring. Agave 4.3.0
# asserts on directory cleanup in fs/src/dirs.rs. Keep Docker isolation intact.
set -euo pipefail
umask 077
if [[ "$PWD" != /owned || ! -v OASIS_STARNET_SOLANA_PREPARE || "$OASIS_STARNET_SOLANA_PREPARE" != true ]]; then
  echo 'The Solana preparation must run in its owned CI container.' >&2
  exit 1
fi
curl --fail --silent --show-error --location --max-time 150   https://github.com/anza-xyz/agave/releases/download/v3.0.14/solana-release-x86_64-unknown-linux-gnu.tar.bz2   --output agave.tar.bz2
printf '%s  %s\n' 65614325423316a48f57f1ceeaa91ca78f4516e165e305b38c01873cf8c6b8b4 agave.tar.bz2 | sha256sum --check
tar -xjf agave.tar.bz2
rm agave.tar.bz2
./solana-release/bin/solana-test-validator --version | grep -F 'solana-test-validator 3.0.14 (src:f516a892;'
# Read the deployed test program only, before the fresh validator is started on an internal network.
# https://solana.com/developers/docs/tools/litesvm/testing-your-program/deploy
./solana-release/bin/solana program dump --url https://api.devnet.solana.com   metaqbxxUerdq28cj1RbAWkYQm3ybzjb6a8bt518x1s mpl_token_metadata.so
test -s mpl_token_metadata.so
sha256sum mpl_token_metadata.so > metadata-program.sha256
./solana-release/bin/solana-keygen new --silent --no-bip39-passphrase --outfile owner.json >/dev/null
./solana-release/bin/solana-keygen new --silent --no-bip39-passphrase --outfile recipient.json >/dev/null
./solana-release/bin/solana-keygen pubkey owner.json > owner-address.txt
./solana-release/bin/solana-keygen pubkey recipient.json > recipient-address.txt
