#!/usr/bin/env bash
# Runs a local Holochain 0.7.1 conductor (the official release binaries, the version the shipped OASIS hApp is built for) with an
# in-process keystore and its admin interface on 127.0.0.1:18888, and writes the Holo harness settings to $1.
set -euo pipefail
settings="$1"
dir="$RUNNER_TEMP/holochain"
mkdir -p "$dir/bin"
base=https://github.com/holochain/holochain/releases/download/holochain-0.7.1
for tool in holochain hc; do
  curl -fsSL --retry 3 "$base/$tool-x86_64-unknown-linux-gnu" -o "$dir/bin/$tool"
  chmod +x "$dir/bin/$tool"
done
export PATH="$dir/bin:$PATH"
holochain --version
hc --version
# A sandbox conductor with no app installed (the provider installs the hApp itself), admin port fixed so the harness can reach it.
(cd "$dir" && echo pass | hc sandbox --piped -f=18888 create --root "$dir" --in-process-lair -d oasis-harness network mem)
# 'network mem' still configures the public test bootstrap server, so dead peers of other runs are found and calls time out.
sed -i "s#bootstrap_url:.*#bootstrap_url: http://127.0.0.1:9/#" "$dir"/oasis-harness/conductor-config.yaml
grep -q "bootstrap_url: http://127.0.0.1:9/" "$dir"/oasis-harness/conductor-config.yaml
(cd "$dir" && nohup sh -c 'echo pass | hc sandbox --piped -f=18888 run --all' >"$dir/conductor.log" 2>&1 &)
for attempt in $(seq 1 90); do
  if (exec 3<>/dev/tcp/127.0.0.1/18888) 2>/dev/null; then break; fi
  [[ "$attempt" != 90 ]] || { cat "$dir/conductor.log"; exit 1; }
  sleep 2
done
cat "$dir/conductor.log"
printf 'OASIS_HOLO_ADMIN_URI=ws://127.0.0.1:18888\n' > "$settings"
