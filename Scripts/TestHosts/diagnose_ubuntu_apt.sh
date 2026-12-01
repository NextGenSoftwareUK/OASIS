#!/usr/bin/env bash
# Isolated CI BuildKit diagnostic only. No installs, retries, mirror changes,
# disabled verification, package publication, private credentials or business I/O.
set -u
printf 'diagnostic=ubuntu-https-negotiation-v1\n'
grep -E '^(NAME|VERSION_ID)=' /etc/os-release
printf 'fd_limit='; ulimit -n
for name in pids.current pids.max memory.current memory.max; do
  if test -r "/sys/fs/cgroup/$name"; then printf 'cgroup_%s=' "$name"; cat "/sys/fs/cgroup/$name"; fi
done
for name in http_proxy https_proxy HTTP_PROXY HTTPS_PROXY ALL_PROXY; do
  if test -n "${!name-}"; then printf 'proxy_variable_present=%s\n' "$name"; fi
done
dpkg-query -W -f='${Package} ${Version}\n' apt libc6 libgnutls30t64 ca-certificates curl openssl 2>/dev/null
printf 'version_query_exit=%s\n' "$?"
for host in archive.ubuntu.com security.ubuntu.com; do
  printf '\nhost=%s\n' "$host"
  getent ahostsv4 "$host" | head -n 9
  timeout 6 bash -c 'exec 3<>/dev/tcp/$1/443' bash "$host"
  printf 'tcp_443_exit=%s\n' "$?"
  if command -v openssl >/dev/null; then
    timeout 12 openssl s_client -brief -connect "$host:443" -servername "$host" -verify_hostname "$host" -verify_return_error </dev/null
    printf 'openssl_tls_exit=%s\n' "$?"
  else printf 'openssl_binary=absent\n'; fi
  if command -v curl >/dev/null; then
    curl -q --retry 0 --connect-timeout 5 --max-time 12 --proto '=https' --head --silent --show-error --output /dev/null \
      --write-out 'curl_http=%{http_code} remote_ip=%{remote_ip} tcp_seconds=%{time_connect} tls_seconds=%{time_appconnect} total_seconds=%{time_total}\n' \
      "https://$host/ubuntu/dists/noble/InRelease"
    printf 'curl_tls_exit=%s\n' "$?"
  else printf 'curl_binary=absent\n'; fi
  target="/tmp/oasis-public-apt-$host.InRelease"
  test ! -e "$target" || exit 2
  timeout 15 /usr/lib/apt/apt-helper -o Acquire::Retries=0 -o Acquire::https::Timeout=10 -o Acquire::http::Timeout=10 \
    download-file "https://$host/ubuntu/dists/noble/InRelease" "$target"
  printf 'apt_tls_exit=%s\n' "$?"
  if test -f "$target"; then wc -c < "$target"; rm -- "$target"; fi
done
printf 'diagnostic_complete=true\n'
