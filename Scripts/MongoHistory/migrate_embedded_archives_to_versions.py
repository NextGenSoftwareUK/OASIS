#!/usr/bin/env python
"""Move embedded revision archives (OasisHolonRevisionArchive) out of OASIS Mongo records into version records.

Background: older MongoDBOASIS builds copied the full previous document into an archive embedded in the SAME document
on every save, so a frequently saved record grew without bound toward MongoDB's 16 MB limit. Current builds keep
one version record per archived revision in a sibling collection "<family>_versions" of the same database and never
extend an embedded archive. This script moves what older builds already embedded.

Layout of a version record (must match MongoHolonVersionStore.cs):
    _id    = "<native _id>:<SHA-256 hex (upper case) of the snapshot BSON>"
    Key    = the record's native _id
    Version= logical version of the snapshot
    sha256 = the same digest
    bson   = the exact archived snapshot

Safety:
  * DRY RUN BY DEFAULT. Nothing is written without --apply.
  * Connection string only from the environment variable named by --uri-env (default OASIS_MONGO_MIGRATION_URI); never
    from the command line or the repository.
  * Order per record: (1) upsert every version record by _id (idempotent), (2) remove the embedded field with a
    compare-and-set on the exact document seen (_id, Version, ProviderRevisionId-equivalent: the whole archive value).
    A record that changed meanwhile is skipped and reported; re-run to pick it up. Interrupted runs are safe to resume.
  * Only the three OASIS families in ONE named database are touched (--database is required, no default). Needs pymongo (pip install pymongo, ideally in a venv).
  * JSON-format legacy entries ("json" instead of "bson") cannot be converted without guessing BSON types: they are
    left embedded and counted as "left_embedded_json".
  * Run it on a copy/staging database first. It must not be run against a shared or production database without
    David's explicit yes (see Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md).
Usage:
    python Scripts/MongoHistory/migrate_embedded_archives_to_versions.py --database OASISAPI_STAGING            # dry run
    python Scripts/MongoHistory/migrate_embedded_archives_to_versions.py --database OASISAPI_STAGING --apply
"""
import argparse
import hashlib
import os
import sys

FIELD = "OasisHolonRevisionArchive"
SUFFIX = "_versions"
FAMILIES = ("Holon", "Avatar", "AvatarDetail")


def digest(snapshot):
    import bson
    return hashlib.sha256(bson.encode(snapshot)).hexdigest().upper()


def plan_record(document):
    """Pure: returns (version_records, left_json, remaining_archive_or_None) for one record, no I/O.

    version_records: list of version-record documents to upsert.
    A record with only convertible entries has remaining_archive None (field can be removed).
    """
    archive = document.get(FIELD)
    if archive is None:
        return [], 0, None
    if not isinstance(archive, dict) or not isinstance(archive.get("records"), list):
        raise ValueError("malformed archive on %r" % (document.get("_id"),))
    key = document["_id"]
    rows, left, kept = [], 0, []
    for entry in archive["records"]:
        snapshot = entry.get("bson") if isinstance(entry, dict) else None
        if snapshot is None:
            left += 1
            kept.append(entry)
            continue
        sha = digest(snapshot)
        if entry.get("sha256") != sha:
            raise ValueError("archive checksum mismatch on %r; refusing to migrate" % (key,))
        if snapshot.get("_id") != key:
            raise ValueError("archived snapshot identity differs from its record on %r" % (key,))
        rows.append({"_id": "%s:%s" % (key, sha), "Key": key, "Version": int(snapshot["Version"]),
                     "sha256": sha, "bson": snapshot})
    remaining = {"schema": archive.get("schema", 2), "records": kept} if kept else None
    return rows, left, remaining


def migrate(database, apply, log=print):
    totals = {"records_with_archive": 0, "version_records": 0, "removed_embedded": 0,
              "left_embedded_json": 0, "skipped_changed": 0}
    from pymongo import ReplaceOne
    from pymongo.write_concern import WriteConcern
    for family in FAMILIES:
        coll = database.get_collection(family, write_concern=WriteConcern(w="majority", j=True))
        versions = database.get_collection(family + SUFFIX, write_concern=WriteConcern(w="majority", j=True))
        counts = {"records": 0, "versions": 0, "removed": 0}
        for document in coll.find({FIELD: {"$exists": True}}):
            rows, left, remaining = plan_record(document)
            totals["records_with_archive"] += 1
            counts["records"] += 1
            totals["left_embedded_json"] += left
            counts["versions"] += len(rows)
            if not apply:
                continue
            if rows:
                versions.create_index([("Key", 1), ("Version", 1)])
                versions.bulk_write([ReplaceOne({"_id": r["_id"]}, r, upsert=True) for r in rows], ordered=False)
                totals["version_records"] += len(rows)
            # compare-and-set on the exact archive value we read
            update = {"$unset": {FIELD: ""}} if remaining is None else {"$set": {FIELD: remaining}}
            result = coll.update_one({"_id": document["_id"], FIELD: document[FIELD]}, update)
            if result.matched_count == 1:
                totals["removed_embedded"] += 1
                counts["removed"] += 1
            else:
                totals["skipped_changed"] += 1
        log("%s: %d record(s) with an embedded archive, %d archived revision(s) %s, %d embedded archive(s) removed"
            % (family, counts["records"], counts["versions"], "migrated" if apply else "would be migrated", counts["removed"]))
    return totals


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--database", required=True, help="the OASIS database to migrate (no default)")
    parser.add_argument("--uri-env", default="OASIS_MONGO_MIGRATION_URI", help="environment variable holding the connection string")
    parser.add_argument("--apply", action="store_true", help="write changes (default is a dry run)")
    args = parser.parse_args(argv)
    uri = os.environ.get(args.uri_env)
    if not uri:
        print("Set %s to the connection string (never pass it on the command line)." % args.uri_env, file=sys.stderr)
        return 2
    from pymongo import MongoClient
    client = MongoClient(uri, serverSelectionTimeoutMS=15000)
    print("MODE: %s on database %s" % ("APPLY" if args.apply else "DRY RUN (nothing is written)", args.database))
    totals = migrate(client[args.database], args.apply)
    print("TOTAL: " + ", ".join("%s=%d" % kv for kv in sorted(totals.items())))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
