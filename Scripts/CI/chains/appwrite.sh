#!/usr/bin/env bash
# Starts the disposable self-hosted Appwrite used by the native storage suite and writes the Appwrite harness settings to $1.
set -euo pipefail
settings="$1"
fixture="$RUNNER_TEMP/appwrite.env"
bash Providers/Cloud/TestProjects/NextGenSoftware.OASIS.API.Providers.AppwriteOASIS.IntegrationTests/fixture/start-appwrite.sh start "$fixture"
set -a; . "$fixture"; set +a
printf 'APPWRITEOASIS_APPWRITEURL=%s\nAPPWRITEOASIS_PROJECTID=%s\nAPPWRITEOASIS_APIKEY=%s\nAPPWRITEOASIS_DATABASEID=%s\nAPPWRITEOASIS_COLLECTIONID=oasis_async\n' \
  "$OASIS_APPWRITE_ENDPOINT" "$OASIS_APPWRITE_PROJECT" "$OASIS_APPWRITE_KEY" "$OASIS_APPWRITE_DATABASE" > "$settings"
