"""Temporarily point ONE service's Mongo connection string at the previous Atlas user, or back at the current one.
Used while the per-environment Atlas users cannot reach the extra databases (before the holon conversion lands).
Only the service you name changes. The connection string is read from a local backup file and written to Railway;
it is never printed (only the Atlas username is shown). Run by David.
  python point_prod_web4_mongo.py --env prod --service WEB4 --use old --dry-run
  python point_prod_web4_mongo.py --env prod --service WEB4 --use old     # before the hotfix deploy
  python point_prod_web4_mongo.py --env prod --service WEB4 --use new     # after the holon fix is live
old = C:\\Source\\BACKUP\\<ENV>\\OASIS_DNA.json.pre-2026-12-14.bak, new = the current backup OASIS_DNA.json.
"""
import argparse, os, re, sys
import rotate_dna_secret as r

PATH = "OASIS.StorageProviders.MongoDBOASIS.ConnectionString"
ap = argparse.ArgumentParser()
ap.add_argument("--env", choices=list(r.ENVS), required=True)
ap.add_argument("--service", required=True, help="service name prefix, for example WEB4")
ap.add_argument("--use", choices=["old", "new"], required=True)
ap.add_argument("--dry-run", action="store_true")
a = ap.parse_args()

current_backup = r.BACKUPS[a.env]
source = current_backup + ".pre-2026-12-14.bak" if a.use == "old" else current_backup
if not os.path.exists(source):
    sys.exit(f"Backup not found: {source}")
with open(source, encoding="utf-8-sig", newline="") as f:
    value = r.get_path(r.load_dna(f.read()), PATH)
if not isinstance(value, str) or not value.startswith("mongodb"):
    sys.exit("No Mongo connection string in that backup; nothing changed.")

def user(cs):
    m = re.match(r"mongodb(?:\+srv)?://([^:/@]+):", cs)
    return m.group(1) if m else "?"

import json, re as _re
if a.service.upper() == "ALL":
    matches = [s for s in r.services() if _re.match(r"WEB(4|5|6|7|8|9|10) ", s["name"].upper())]
else:
    matches = [s for s in r.services() if s["name"].upper().startswith(a.service.upper())]
if not matches or (a.service.upper() != "ALL" and len(matches) != 1):
    sys.exit(f"Expected exactly one service starting with {a.service}, found {len(matches)}; nothing changed.")
eid = r.ENVS[a.env]
for svc in matches:
    raw, nparts = r.dna_of(eid, svc["id"])
    if not raw:
        print(f"{svc['name']}: no OASIS_DNA_JSON, skipped"); continue
    now = r.get_path(json.loads(raw.lstrip("\ufeff")), PATH)
    print(f"{a.env} {svc['name']}: Atlas user now '{user(now)}' -> '{user(value)}' ({a.use})")
    if now == value:
        print("  already set, skipped"); continue
    if a.dry_run:
        continue
    updated, compared = r.set_path_text(raw, PATH, value)
    written = r.write_dna(eid, svc["id"], updated, nparts, [r.esc(value)], r.upsert_variable)
    back, back_parts = r.dna_of(eid, svc["id"])
    print("  Written and read back OK" if back == updated and back_parts == written else "  WRITE NOT CONFIRMED - check this service",
          f"({written} part(s), {compared} other settings unchanged). Railway redeploys it now.")
print("Dry run: nothing changed." if a.dry_run else "Done.")
