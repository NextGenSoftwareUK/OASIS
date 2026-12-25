#!/usr/bin/env bash
# One-off copy of WEB6 agent schedule definitions from the old Mongo collection web6_agent_schedules into holons.
# Dry run by default (prints what would be copied); pass --apply to write. Safe to re-run: schedules already copied are skipped,
# ids are preserved, the old collection is only read. Run history (web6_agent_schedule_runs) is not copied.
#
# Needs in the environment (never put them in this file):
#   WEB6_SCHEDULE_COPY_MONGODB_URI   connection string of the database the old collection is in
#   WEB6_SCHEDULE_COPY_DATABASE      name of that database
# and the WEB6 host's own configuration (OASIS_DNA_JSON) for the environment being migrated, so it writes to that environment's holons.
# Do not run against dev, staging or production without David's approval (see ACTIONS-FOR-DAVID.md).
set -euo pipefail
mode=dry-run
[ "${1:-}" = "--apply" ] && mode=apply
root="$(cd "$(dirname "$0")/../.." && pwd)"
WEB6_SCHEDULE_COPY="$mode" dotnet run --project "$root/WEB6/NextGenSoftware.OASIS.Web6.WebAPI" -c Release
