#!/usr/bin/env bash
set -euo pipefail
umask 077
if [[ "$PWD" != /owned || ! -v OASIS_STARNET_SUI_PREPARE || "$OASIS_STARNET_SUI_PREPARE" != true ]]; then
  echo 'The Sui preparation must run in its owned CI container.' >&2
  exit 1
fi
# Match the immutable official binary and framework used by the existing Sui native qualification.
curl --fail --silent --show-error --location --max-time 240 https://github.com/MystenLabs/sui/releases/download/testnet-v1.81.1/sui-testnet-v1.81.1-ubuntu-x86_64.tgz --output sui.tgz
printf '%s  %s\n' d921910fdedf5ae2bc3f08a7236c57819a457ce53a8cc60c85f3653c7831b5d4 sui.tgz | sha256sum --check
entry=$(tar -tzf sui.tgz | awk '/(^|\/)sui$/ {print}')
[[ -n "$entry" && $(printf '%s' "$entry" | wc -l) == 0 ]]
tar -xOzf sui.tgz "$entry" > sui
chmod u+x sui
rm sui.tgz
./sui --version | grep -F '1.81.1'
mkdir -p framework contracts/deps network
curl --fail --silent --show-error --location --max-time 180 https://codeload.github.com/MystenLabs/sui/tar.gz/e04cf9aa915cb6c069092733bebc3648755998e2 | tar -xz --no-same-owner --directory framework --strip-components=4 --wildcards '*/crates/sui-framework/packages/sui-framework/*' '*/crates/sui-framework/packages/move-stdlib/*'
test -f framework/sui-framework/Move.toml
test -f framework/move-stdlib/Move.toml
ln -s /owned/framework/sui-framework contracts/deps/sui-framework
ln -s /owned/framework/move-stdlib contracts/deps/move-stdlib
export SUI_CONFIG_DIR=/owned/network
./sui move test --path /owned/contracts --build-env mainnet
./sui move build --path /owned/contracts --build-env mainnet --dump-bytecode-as-base64 --no-tree-shaking > /owned/compiled-package.json
npm ci --prefix /owned/SdkBridge --ignore-scripts --no-audit --no-fund
