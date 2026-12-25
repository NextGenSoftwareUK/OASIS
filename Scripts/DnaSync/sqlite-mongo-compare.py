"""Before a service restarts: keep a copy of its SQLite file and list what exists only there, or is newer there.

Read-only on both sides. Nothing on the service is written, restarted or redeployed, and a sleeping service is skipped
rather than woken. Record contents are never read or printed: only id, type, dates and version.

  py -3 -B Scripts/DnaSync/sqlite-mongo-compare.py copy <dev|staging|prod> "WEB6 AI API"
  py -3 -B Scripts/DnaSync/sqlite-mongo-compare.py compare <dev|staging|prod> "WEB6 AI API" <copy folder>

The copy holds user data. It is kept under ~/.oasis-private/sqlite-copies/, which is outside every repository; never move
it into git, a docs repo or a temporary folder. compare opens a throwaway working copy, so the kept files never change.

Shared Atlas rule: small batches, a pause between calls, a hard cap on operations, no retries. compare stops before
reading anything if the MongoDB collection has no index on HolonId, so it cannot cause repeated collection scans.
"""
import argparse
import base64
import datetime as dt
import hashlib
import json
import os
import re
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import time
import uuid

HERE = os.path.dirname(os.path.abspath(__file__))
TABLES = ("Holon", "Avatar", "AvatarDetail")  # SQLite table name = MongoDB collection name
FILE_NAME = "OASISSQLLiteDB.db"
KEEP = os.path.join(os.path.expanduser("~"), ".oasis-private", "sqlite-copies")
NOT_SET = dt.datetime(1, 1, 1)


def parse_date(value):
    """A naive UTC datetime, or None when the value is missing or .NET's DateTime.MinValue."""
    if value is None or value == "":
        return None
    if isinstance(value, str):
        text = value.strip().replace("T", " ").rstrip("Z")
        text = re.sub(r"(\.\d{6})\d+", r"\1", text)
        value = dt.datetime.fromisoformat(text)
    if value.tzinfo:
        value = value.astimezone(dt.timezone.utc).replace(tzinfo=None)
    return None if value.year <= 1 else value


def sqlite_records(path, table):
    """[{id, type, version, modified, deleted}] from one table, or [] if the file has no such table."""
    con = sqlite3.connect(path)
    try:
        columns = [r[1] for r in con.execute(f'PRAGMA table_info("{table}")')]
        if not columns:
            return []
        wanted = [c for c in ("Id", "HolonType", "Version", "ModifiedDate", "CreatedDate", "DeletedDate") if c in columns]
        if "Id" not in wanted:
            raise SystemExit(f"Table {table} has no Id column; nothing was compared")
        records = []
        for row in con.execute("SELECT " + ", ".join(f'"{c}"' for c in wanted) + f' FROM "{table}"'):
            r = dict(zip(wanted, row))
            records.append({"id": str(uuid.UUID(str(r["Id"]))), "type": r.get("HolonType"), "version": r.get("Version") or 0,
                            "modified": parse_date(r.get("ModifiedDate")) or parse_date(r.get("CreatedDate")),
                            "deleted": parse_date(r.get("DeletedDate"))})
        return records
    finally:
        con.close()


def other_tables(path):
    """Row counts of every non-empty table this script does not compare, so nothing is passed over silently."""
    con = sqlite3.connect(path)
    try:
        names = [r[0] for r in con.execute("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'")]
        counts = {n: con.execute(f'SELECT COUNT(*) FROM "{n}"').fetchone()[0] for n in names if n not in TABLES}
        return {n: c for n, c in sorted(counts.items()) if c}
    finally:
        con.close()


class Budget:
    """Every MongoDB call goes through here: a hard cap, and a pause between calls."""

    def __init__(self, maximum, pause):
        self.maximum, self.pause, self.used = maximum, pause, 0

    def take(self):
        if self.used >= self.maximum:
            raise SystemExit(f"Stopped at the cap of {self.maximum} MongoDB operations; the comparison is NOT complete")
        if self.used:
            time.sleep(self.pause)
        self.used += 1


def mongo_records(collection, ids, budget, batch):
    """{id: {version, modified}} for the ids found. Ids may be stored as text or as either binary UUID form."""
    from bson.binary import Binary, UuidRepresentation
    found = {}
    for start in range(0, len(ids), batch):
        values = []
        for i in ids[start:start + batch]:
            u = uuid.UUID(i)
            values += [i, Binary.from_uuid(u, UuidRepresentation.STANDARD), Binary.from_uuid(u, UuidRepresentation.CSHARP_LEGACY)]
        budget.take()
        cursor = collection.find({"HolonId": {"$in": values}},
                                 {"_id": 0, "HolonId": 1, "Version": 1, "ModifiedDate": 1, "CreatedDate": 1},
                                 batch_size=batch * 3, max_time_ms=10000)
        for doc in cursor:
            key = doc["HolonId"]
            if isinstance(key, Binary):
                representation = UuidRepresentation.CSHARP_LEGACY if key.subtype == 3 else UuidRepresentation.STANDARD
                key = key.as_uuid(representation)
            record = {"version": doc.get("Version") or 0,
                      "modified": parse_date(doc.get("ModifiedDate")) or parse_date(doc.get("CreatedDate"))}
            key = str(uuid.UUID(str(key)))
            best = found.get(key)
            if not best or (record["version"], record["modified"] or NOT_SET) > (best["version"], best["modified"] or NOT_SET):
                found[key] = record
    return found


def differences(local, remote, tolerance=dt.timedelta(seconds=1)):
    """Records only in SQLite, or newer there by version or by date (MongoDB keeps milliseconds only)."""
    out = []
    for r in local:
        other = remote.get(r["id"])
        if other is None:
            why = "only in SQLite"
        elif r["version"] > other["version"]:
            why = "higher version in SQLite"
        elif r["modified"] and (other["modified"] is None or r["modified"] - other["modified"] > tolerance):
            why = "newer date in SQLite"
        else:
            continue
        out.append({"id": r["id"], "why": why, "type": r["type"], "version": r["version"],
                    "modified": r["modified"] and r["modified"].isoformat(), "deleted": bool(r["deleted"])})
    return out


def compare(database, folder, budget, batch):
    """database is a pymongo Database; folder holds a copy made by `copy`."""
    main_file = os.path.join(folder, FILE_NAME)
    if not os.path.exists(main_file):
        raise SystemExit(f"{main_file} does not exist")
    result = {"differences": {}, "compared": {}}
    with tempfile.TemporaryDirectory(dir=folder) as work:
        for name in os.listdir(folder):
            if name.startswith(FILE_NAME):
                shutil.copy2(os.path.join(folder, name), os.path.join(work, name))
        path = os.path.join(work, FILE_NAME)
        for table in TABLES:
            local = sqlite_records(path, table)
            result["compared"][table] = len(local)
            if not local:
                continue
            collection = database[table]
            budget.take()
            if not any(next(iter(index["key"])) == "HolonId" for index in collection.list_indexes()):
                raise SystemExit(f"{table} has no index on HolonId; nothing was read from it and the comparison is NOT complete")
            remote = mongo_records(collection, [r["id"] for r in local], budget, batch)
            result["differences"][table] = differences(local, remote)
        result["other_tables"] = other_tables(path)
    return result


def copy_files(run, folder, searched=("/data", "/app")):
    """run(command list) -> stdout text, run inside the service. Copies the SQLite file and its -wal and -shm files,
    checking by SHA-256 that each arrived intact and did not change while it was being copied."""
    paths = sorted(p for p in run(["find", *searched, "-type", "f", "-name", FILE_NAME + "*"]).split() if p)
    mains = [p for p in paths if p.endswith("/" + FILE_NAME)]
    if not mains:
        return []
    if len(mains) > 1:
        raise SystemExit(f"More than one {FILE_NAME} found ({', '.join(mains)}); nothing was copied")
    wanted = [p for p in paths if p in (mains[0], mains[0] + "-wal", mains[0] + "-shm")]

    def hashes():
        return {p: run(["sha256sum", p]).split()[0] for p in wanted if not p.endswith("-shm")}

    before = hashes()
    contents = {p: base64.b64decode("".join(run(["base64", p]).split()), validate=True) for p in wanted}
    if hashes() != before or any(hashlib.sha256(contents[p]).hexdigest() != h for p, h in before.items()):
        raise SystemExit("The files changed or were damaged while being copied; nothing was kept. Run it again.")
    os.makedirs(folder, exist_ok=True)
    for p, data in contents.items():
        with open(os.path.join(folder, p.rsplit("/", 1)[1]), "xb") as f:
            f.write(data)
    return wanted


def service_context(env, name):
    sys.path.insert(0, os.path.join(HERE, "..", "Security"))
    sys.path.insert(0, os.path.join(HERE, "..", "Railway"))
    import deploy_production as deploy
    import rotate_dna_secret as d
    service = next((s for s in d.services() if s["name"] == name), None)
    if not service:
        raise SystemExit(f"No service named {name}")
    return deploy, d, service


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("action", choices=["copy", "compare"])
    ap.add_argument("env", choices=["dev", "staging", "prod"])
    ap.add_argument("service")
    ap.add_argument("folder", nargs="?", help="compare: the folder a copy run printed")
    ap.add_argument("--batch", type=int, default=50)
    ap.add_argument("--pause", type=float, default=1.0)
    ap.add_argument("--max-operations", type=int, default=100)
    a = ap.parse_args()
    deploy, d, service = service_context(a.env, a.service)
    env_id = d.ENVS[a.env]

    if a.action == "copy":
        q = ("query($p:String!,$e:String!,$s:String!){deployments(first:5,input:{projectId:$p,environmentId:$e,"
             "serviceId:$s}){edges{node{status}}}}")
        states = [e["node"]["status"] for e in
                  deploy.gql(None, q, {"p": deploy.PROJECT, "e": env_id, "s": service["id"]})["deployments"]["edges"]]
        live = next((s for s in states if s in ("SUCCESS", "SLEEPING")), None)
        if live != "SUCCESS":
            raise SystemExit(f"{a.env} {a.service}: state is {live}; not connecting, so that it is not woken")
        cli = shutil.which("railway") or "railway"

        def run(command):
            done = subprocess.run([cli, "ssh", "-p", deploy.PROJECT, "-e", env_id, "-s", service["id"], "--", *command],
                                  capture_output=True, text=True, timeout=600, stdin=subprocess.DEVNULL)
            if done.returncode and command[0] != "find":
                raise SystemExit(f"{command[0]} on the service failed with exit code {done.returncode}")
            return done.stdout

        folder = os.path.join(KEEP, a.env, a.service.split()[0], time.strftime("%Y%m%d-%H%M%S"))
        files = copy_files(run, folder)
        print(f"{a.env} {a.service}: copied {', '.join(files)} to {folder}" if files else
              f"{a.env} {a.service}: no {FILE_NAME} on the service; nothing to copy")
        return

    if not a.folder:
        raise SystemExit("compare needs the folder a copy run printed")
    import pymongo
    from bson.codec_options import CodecOptions, DatetimeConversion
    dna = d.load_dna(d.dna_of(env_id, service["id"])[0])
    root = "OASIS.StorageProviders.MongoDBOASIS."
    try:
        client = pymongo.MongoClient(d.get_path(dna, root + "ConnectionString"), retryReads=False,
                                     serverSelectionTimeoutMS=15000, appname="oasis-sqlite-compare")
        database = client.get_database(d.get_path(dna, root + "DBName"), read_preference=pymongo.ReadPreference.SECONDARY_PREFERRED,
                                       codec_options=CodecOptions(datetime_conversion=DatetimeConversion.DATETIME_CLAMP))
        budget = Budget(a.max_operations, a.pause)
        result = compare(database, a.folder, budget, a.batch)
    except pymongo.errors.PyMongoError as error:
        raise SystemExit(f"MongoDB error ({type(error).__name__}); the comparison is NOT complete") from None
    report = os.path.join(a.folder, "comparison.json")
    with open(report, "w", encoding="utf-8") as f:
        json.dump(result, f, indent=2)
    for table, count in result["compared"].items():
        print(f"{table}: {count} in SQLite, {len(result['differences'].get(table, []))} only there or newer there")
        for r in result["differences"].get(table, []):
            print(f"  {r['id']}  {r['why']}; type {r['type']}; version {r['version']}; {r['modified']}"
                  + ("; deleted" if r["deleted"] else ""))
    print("Other tables with rows (not compared):", result["other_tables"] or "none")
    print(f"{budget.used} MongoDB operations. Report: {report}")


if __name__ == "__main__":
    main()
