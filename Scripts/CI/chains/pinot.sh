#!/usr/bin/env bash
# Starts Apache Pinot (pinned by digest, empty quickstart cluster) on the ports the PinotOASIS harness defaults to (broker 8000, controller 9000).
set -euo pipefail
: > "$1"
docker run -d --name pinot -p 127.0.0.1:9000:9000 -p 127.0.0.1:8000:8000 docker.io/apachepinot/pinot@sha256:922d95a946546b377e9e7a8c208e138bdc91c904d2d6397a89a64a6593c03915 QuickStart -type EMPTY >/dev/null
for attempt in $(seq 1 150); do
  if curl -fsS http://127.0.0.1:9000/health >/dev/null && curl -fsS http://127.0.0.1:8000/health >/dev/null; then exit 0; fi
  sleep 2
done
docker logs --tail 40 pinot
exit 1
