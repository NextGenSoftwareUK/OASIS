"""Before a service restarts: keep a copy of its SQLite file and list what exists only there, or is newer there.

Read-only on both sides. Nothing on the service is written, restarted or redeployed, and a sleeping service is skipped
rather than woken. Record contents are never read or printed: only id, type, dates and version.

  py -3 -B Scripts/DnaSync/sqlite-mongo-compare.py copy <dev|staging|prod> "WEB6 AI API"
  py -3 -B Scripts/DnaSync/sqlite-mongo-compare.py compare <dev|staging|prod> "WEB6 AI API" <copy folder>

The copy holds user data. It is kept under ~/.oasis-private/sqlite-copies/, which is outside every repository; never move
it into git, a docs repo or a temporary folder. compare opens a throwaway working copy, so the kept files never change.

Shared Atlas rule: small batches, a pause between calls, a hard cap on operations, no retries. compare stops before
reading a table whose MongoDB collection has no usable index on HolonId, and names that index in every query, so a
query fails rather than scans. Holon's index is partial, so only current records (those with a
ProviderUniqueStorageKey) are looked up; anything else is listed as "not found among current records".

Any row in AvatarWalletStore may be the only copy of that avatar's encrypted wallets: keep such a file.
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
DEFAULT_NAME = "OASISSqlLiteDb.sqlite"  # the provider's file name when no connection string is set
SOURCE = "source.json"  # written beside a copy: which file on the service it came from
MARKER = "/etc/hostname"  # listed with every search, so a failed connection is never read as "no files"
CURRENT_HOLON = {"ProviderUniqueStorageKey.0": {"$exists": True}}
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


def version_id(value):
    """Lower-case text form of a version id; None when missing or empty."""
    if value is None or value == "":
        return None
    from bson.binary import Binary, UuidRepresentation
    if isinstance(value, Binary):
        value = value.as_uuid(UuidRepresentation.CSHARP_LEGACY if value.subtype == 3 else UuidRepresentation.STANDARD)
    value = uuid.UUID(str(value))
    return str(value) if value.int else None


def sqlite_records(path, table):
    """One dict per row of the table, or [] if the file has no such table. No contents are read."""
    con = sqlite3.connect(path)
    try:
        columns = [r[1] for r in con.execute(f'PRAGMA table_info("{table}")')]
        if not columns:
            return []
        wanted = [c for c in ("Id", "HolonType", "Version", "VersionId", "ModifiedDate", "CreatedDate", "DeletedDate")
                  if c in columns]
        if "Id" not in wanted:
            raise SystemExit(f"Table {table} has no Id column; nothing was compared")
        records = []
        for row in con.execute("SELECT " + ", ".join(f'"{c}"' for c in wanted) + f' FROM "{table}"'):
            r = dict(zip(wanted, row))
            records.append({"id": str(uuid.UUID(str(r["Id"]))), "type": r.get("HolonType"), "version": r.get("Version") or 0,
                            "version_id": version_id(r.get("VersionId")),
                            "modified": parse_date(r.get("ModifiedDate")) or parse_date(r.get("CreatedDate")),
                            "deleted": parse_date(r.get("DeletedDate"))})
        return records
    finally:
        con.close()


def wallet_avatar_ids(path):
    """Avatar ids that have wallets in this file. WalletsJson is never selected."""
    con = sqlite3.connect(path)
    try:
        if not list(con.execute('PRAGMA table_info("AvatarWalletStore")')):
            return []
        return sorted(str(r[0]) for r in con.execute('SELECT AvatarId FROM "AvatarWalletStore"'))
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


class CapReached(Exception):
    pass


class Budget:
    """Every MongoDB call goes through here: a hard cap, and a pause between calls."""

    def __init__(self, maximum, pause):
        self.maximum, self.pause, self.used = maximum, pause, 0

    def take(self):
        if self.used >= self.maximum:
            raise CapReached()
        if self.used:
            time.sleep(self.pause)
        self.used += 1


def usable_index(collection, table):
    """Name of an index on HolonId that this script's query is allowed to use, or None."""
    for index in collection.list_indexes():
        if next(iter(index["key"])) != "HolonId":
            continue
        partial = index.get("partialFilterExpression")
        if partial is None or (table == "Holon" and dict(partial) == CURRENT_HOLON):
            return index["name"]
    return None


def lookup(collection, table, ids, batch):
    """The cursor for one batch of ids. Ids may be stored as text or as either binary UUID form."""
    from bson.binary import Binary, UuidRepresentation
    values = []
    for i in ids:
        u = uuid.UUID(i)
        values += [i, Binary.from_uuid(u, UuidRepresentation.STANDARD), Binary.from_uuid(u, UuidRepresentation.CSHARP_LEGACY)]
    query = {"HolonId": {"$in": values}}
    if table == "Holon":
        query.update(CURRENT_HOLON)
    return collection.find(query, {"_id": 0, "HolonId": 1, "Version": 1, "VersionId": 1, "PreviousVersionId": 1,
                                   "ModifiedDate": 1, "CreatedDate": 1}, batch_size=batch * 3, max_time_ms=10000)


def mongo_records(collection, table, index, ids, budget, batch, found):
    """Fills found {id: record} one batch at a time, so a stop at the cap keeps what was read."""
    for start in range(0, len(ids), batch):
        budget.take()
        chunk = ids[start:start + batch]
        for doc in lookup(collection, table, chunk, batch).hint(index):
            record = {"version": doc.get("Version") or 0, "version_id": version_id(doc.get("VersionId")),
                      "previous": version_id(doc.get("PreviousVersionId")),
                      "modified": parse_date(doc.get("ModifiedDate")) or parse_date(doc.get("CreatedDate"))}
            key = version_id(doc["HolonId"])
            best = found.get(key)
            if not best or (record["version"], record["modified"] or NOT_SET) > (best["version"], best["modified"] or NOT_SET):
                found[key] = record
        yield chunk


def differences(local, remote, tolerance=dt.timedelta(seconds=1)):
    """SQLite records that MongoDB lacks, or may not contain the latest state of (dates: MongoDB keeps milliseconds)."""
    out = []
    for r in local:
        other = remote.get(r["id"])
        if other is None:
            why = "not found among current records"
        elif r["version"] > other["version"]:
            why = "higher version in SQLite"
        elif r["version"] < other["version"]:
            if r["version_id"] and r["version_id"] == other["previous"]:
                continue
            why = "older here, not checked"
        elif r["version_id"] and other["version_id"] and r["version_id"] != other["version_id"]:
            why = "different edit"
        elif r["modified"] and (other["modified"] is None or r["modified"] - other["modified"] > tolerance):
            why = "newer date in SQLite"
        else:
            continue
        out.append({"id": r["id"], "why": why, "type": r["type"], "version": r["version"],
                    "modified": r["modified"] and r["modified"].isoformat(), "deleted": bool(r["deleted"])})
    return out


def compare(database, folder, budget, batch):
    """database is a pymongo Database; folder holds a copy made by `copy`. result["complete"] is False if capped."""
    with open(os.path.join(folder, SOURCE), encoding="utf-8") as f:
        name = json.load(f)["file"]
    if not os.path.exists(os.path.join(folder, name)):
        raise SystemExit(f"{os.path.join(folder, name)} does not exist")
    result = {"complete": True, "differences": {}, "compared": {}, "in_sqlite": {}}
    with tempfile.TemporaryDirectory(dir=folder) as work:
        for part in (name, name + "-wal"):
            if os.path.exists(os.path.join(folder, part)):
                shutil.copy2(os.path.join(folder, part), os.path.join(work, part))
        path = os.path.join(work, name)
        result["wallet_avatar_ids"] = wallet_avatar_ids(path)
        result["other_tables"] = other_tables(path)
        tables = {t: sqlite_records(path, t) for t in TABLES}
        result["in_sqlite"] = {t: len(r) for t, r in tables.items()}
        try:
            for table, local in tables.items():
                if not local:
                    continue
                collection = database[table]
                budget.take()
                index = usable_index(collection, table)
                if not index:
                    raise SystemExit(f"{table} has no usable index on HolonId; nothing was read from it and the "
                                     "comparison is NOT complete")
                remote, done = {}, []
                try:
                    for chunk in mongo_records(collection, table, index, [r["id"] for r in local], budget, batch, remote):
                        done += chunk
                finally:
                    checked = set(done)
                    result["compared"][table] = len(done)
                    result["differences"][table] = differences([r for r in local if r["id"] in checked], remote)
        except CapReached:
            result["complete"] = False
    return result


def verify_copy(folder, expected, name):
    """This PC can return wrong data, so each written file is read back twice and compared with the hash taken on the
    service, and SQLite's integrity check is run on a throwaway copy. A failed copy is left in place, unmarked."""
    failed = f"THE COPY FAILED VERIFICATION and must not be relied on; do not restart the service. Folder: {folder}"
    for part, digest in expected.items():
        for _ in range(2):
            with open(os.path.join(folder, part), "rb") as f:
                if hashlib.sha256(f.read()).hexdigest() != digest:
                    raise SystemExit(f"{part} read back differently. {failed}")
    with tempfile.TemporaryDirectory(dir=folder) as work:
        for part in expected:
            shutil.copy2(os.path.join(folder, part), os.path.join(work, part))
        try:
            con = sqlite3.connect(os.path.join(work, name))
            try:
                answer = [r[0] for r in con.execute("PRAGMA integrity_check")]
            finally:
                con.close()
        except sqlite3.DatabaseError:
            answer = []
        if answer != ["ok"]:
            raise SystemExit(f"SQLite integrity check failed. {failed}")


def refuse_unsafe_folder(folder):
    """The copies hold user data: never inside a git repository or a synced folder."""
    path = os.path.realpath(folder)
    synced = ("onedrive", "dropbox", "google drive", "icloud")
    if any(word in part.lower() for part in path.split(os.sep) for word in synced):
        raise SystemExit(f"{path} looks like a synced folder; nothing was copied")
    while os.path.dirname(path) != path:
        if os.path.exists(os.path.join(path, ".git")):
            raise SystemExit(f"{path} is a git repository; nothing was copied")
        path = os.path.dirname(path)


def copy_files(run, folder, path):
    """run(command list) -> stdout text, run inside the service. path is the SQLite file named by the connection string,
    or None for the provider's default. Copies it and its -wal file (SQLite rebuilds -shm), checking by SHA-256 that
    each arrived intact and that nothing changed or appeared while copying."""
    if path is None:
        path = run(["printenv", "HOME"]).strip() + "/.local/share/Database/" + DEFAULT_NAME
    elif not path.startswith("/"):
        path = run(["readlink", "/proc/1/cwd"]).strip() + "/" + path.removeprefix("./")
    directory, name = path.rsplit("/", 1)

    def search():
        lines = [line.strip() for line in run(["ls", "-1A", directory, MARKER]).splitlines()]
        if MARKER not in lines:
            raise SystemExit("The search on the service did not answer; nothing was copied")
        return sorted(line for line in lines if line in (name, name + "-wal"))

    names = search()
    if name not in names:
        return []
    wanted = [directory + "/" + n for n in names]

    def hashes():
        return {p: run(["sha256sum", p]).split()[0] for p in wanted}

    before = hashes()
    contents = {p: base64.b64decode("".join(run(["base64", p]).split()), validate=True) for p in wanted}
    if search() != names or hashes() != before or any(hashlib.sha256(contents[p]).hexdigest() != h for p, h in before.items()):
        raise SystemExit("The files changed or were damaged while being copied; nothing was kept. Run it again.")
    os.makedirs(folder, exist_ok=True)
    for p, data in contents.items():
        with open(os.path.join(folder, p.rsplit("/", 1)[1]), "xb") as f:
            f.write(data)
    verify_copy(folder, {p.rsplit("/", 1)[1]: h for p, h in before.items()}, name)
    with open(os.path.join(folder, SOURCE), "w", encoding="utf-8") as f:  # written only for a copy that passed
        json.dump({"file": name, "sha256": {p.rsplit("/", 1)[1]: h for p, h in before.items()}}, f)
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
            if done.returncode:
                raise SystemExit(f"{command[0]} on the service failed with exit code {done.returncode}")
            return done.stdout

        dna = d.load_dna(d.dna_of(env_id, service["id"])[0])
        configured = d.get_path(dna, "OASIS.StorageProviders.SQLLiteDBOASIS.ConnectionString") or ""
        match = re.search(r"Data Source\s*=\s*([^;]+)", configured, re.I)
        if configured and not match:
            raise SystemExit("The SQLite connection string has no Data Source; nothing was copied")
        folder = os.path.join(KEEP, a.env, a.service.split()[0], time.strftime("%Y%m%d-%H%M%S"))
        refuse_unsafe_folder(folder)
        files = copy_files(run, folder, match.group(1).strip() if match else None)
        print(f"{a.env} {a.service}: copied {', '.join(files)} to {folder}" if files else
              f"{a.env} {a.service}: no SQLite file at the configured path; nothing to copy")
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
    for table, count in result["in_sqlite"].items():
        print(f"{table}: {count} in SQLite, {result['compared'].get(table, 0)} compared, "
              f"{len(result['differences'].get(table, []))} listed")
        for r in result["differences"].get(table, []):
            print(f"  {r['id']}  {r['why']}; type {r['type']}; version {r['version']}; {r['modified']}"
                  + ("; deleted" if r["deleted"] else ""))
    if result["wallet_avatar_ids"]:
        print("KEEP THIS FILE: it holds wallets for avatars", ", ".join(result["wallet_avatar_ids"]))
    print("Other tables with rows (not compared):", result["other_tables"] or "none")
    print(f"{budget.used} MongoDB operations. Report: {report}")
    if not result["complete"]:
        raise SystemExit(f"Stopped at the cap of {budget.maximum} MongoDB operations; the comparison is NOT complete")


if __name__ == "__main__":
    main()
