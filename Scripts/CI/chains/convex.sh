#!/usr/bin/env bash
# Starts a self-hosted Convex backend, deploys the provider's companion (its pinned convex 1.48.0 CLI) and writes the Convex harness settings to $1.
set -euo pipefail
settings="$1"
companion="$PWD/Providers/Cloud/NextGenSoftware.OASIS.API.Providers.ConvexOASIS/Companion"
# Registries occasionally fail a pull; retry it before giving up.
pull() { for attempt in 1 2 3 4; do docker pull -q "$1" && return 0; sleep 15; done; return 1; }
<<<<<<< HEAD
# The backend image verified with the 1.48 CLI in run 46962824323.
image=ghcr.io/convex/convex-backend@sha256:2b4141b902e6557e4f238f0dd40d2cd5ab77f5094995d4d0339570a186549bf4
pull "$image"
docker run -d --name convex -p 127.0.0.1:3210:3210 -p 127.0.0.1:3211:3211 "$image" >/dev/null
=======
pull ghcr.io/convex/convex-backend:latest
docker run -d --name convex -p 127.0.0.1:3210:3210 -p 127.0.0.1:3211:3211 ghcr.io/convex/convex-backend:latest >/dev/null
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/convex/convex-backend:latest
>>>>>>> origin/Development
for attempt in $(seq 1 90); do
  if curl -fsS http://127.0.0.1:3210/version >/dev/null 2>&1; then break; fi
  [[ "$attempt" != 90 ]] || { docker logs --tail 40 convex; exit 1; }
  sleep 2
done
admin="$(docker exec convex ./generate_admin_key.sh | tail -1)"
[[ -n "$admin" ]]
npm ci --prefix "$companion" --no-audit --no-fund
# npm leaves install scripts it has not been told to allow unrun; esbuild needs its platform binary to bundle the functions.
node "$companion/node_modules/esbuild/install.js"
(cd "$companion" && CONVEX_SELF_HOSTED_URL=http://127.0.0.1:3210 CONVEX_SELF_HOSTED_ADMIN_KEY="$admin" \
  npx --no-install convex dev --once --typecheck disable --codegen disable)
printf 'CONVEXOASIS_DEPLOYMENTURL=http://127.0.0.1:3210\nCONVEXOASIS_DEPLOYKEY=%s\nOASIS_CONVEX_STORAGE_KEY=%s\n' "$admin" "$(head -c 32 /dev/urandom | base64 -w0)" > "$settings"
