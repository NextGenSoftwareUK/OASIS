"""Tests for sqlite-mongo-compare.py against a real throwaway MongoDB (MONGODB_TEST_URI) and real SQLite files.

Run by .github/workflows/sqlite-mongo-compare.yml. They fail, rather than skip, if no MongoDB is available.
"""
import base64
import datetime as dt
import hashlib
import importlib.util
import json
import os
import sqlite3
import tempfile
import unittest
import uuid

import pymongo
from bson.binary import Binary, UuidRepresentation

spec = importlib.util.spec_from_file_location(
    "compare", os.path.join(os.path.dirname(__file__), "..", "sqlite-mongo-compare.py"))
c = importlib.util.module_from_spec(spec)
spec.loader.exec_module(c)

T = dt.datetime(2026, 12, 1, 10, 0, 0)


NAME = "OASISSQLLiteDB.db"
DATE = "2026-12-01 10:00:00.0000000"


def make_sqlite(folder, rows=(), avatars=(), details=(), wallets=()):
    """rows are (id, version, date[, version id])."""
    con = sqlite3.connect(os.path.join(folder, NAME))
    for table, records in (("Holon", rows), ("Avatar", avatars), ("AvatarDetail", details)):
        con.execute(f"CREATE TABLE {table} (Id TEXT, HolonType INTEGER, Version INTEGER, VersionId TEXT, ModifiedDate TEXT, "
                    "CreatedDate TEXT, DeletedDate TEXT, Name TEXT)")
        con.executemany(f"INSERT INTO {table} VALUES (?, 1, ?, ?, ?, ?, '0001-01-01 00:00:00', 'SECRET CONTENT')",
                        [(str(r[0]).upper(), r[1], str(r[3]).upper() if len(r) > 3 else None, r[2], r[2]) for r in records])
    con.execute("CREATE TABLE AvatarWalletStore (AvatarId TEXT, WalletsJson TEXT)")
    con.executemany("INSERT INTO AvatarWalletStore VALUES (?, 'SECRET CONTENT')", [(str(w),) for w in wallets])
    con.commit()
    con.close()
    with open(os.path.join(folder, c.SOURCE), "w") as f:
        json.dump({"file": NAME}, f)


def doc(holon_id, version=1, date=T, **more):
    return {"HolonId": holon_id, "Version": version, "ModifiedDate": date, "ProviderUniqueStorageKey": [{"Key": "k"}], **more}


def stages(plan):
    if isinstance(plan, dict):
        return ([plan["stage"]] if "stage" in plan else []) + [s for v in plan.values() for s in stages(v)]
    return [s for v in plan for s in stages(v)] if isinstance(plan, list) else []


class CompareTests(unittest.TestCase):
    def setUp(self):
        self.client = pymongo.MongoClient(os.environ["MONGODB_TEST_URI"], serverSelectionTimeoutMS=10000)
        self.database = self.client["compare_test_" + uuid.uuid4().hex[:8]]
        # The provider's real Holon index: unique and partial.
        self.database["Holon"].create_index("HolonId", name="ux_holon_public_identity_canonical", unique=True,
                                            partialFilterExpression=c.CURRENT_HOLON)
        for table in ("Avatar", "AvatarDetail"):
            self.database[table].create_index("HolonId", unique=True)
        self.folder = tempfile.TemporaryDirectory()

    def tearDown(self):
        self.client.drop_database(self.database.name)
        self.client.close()
        self.folder.cleanup()

    def found(self, result, table="Holon"):
        return {r["id"]: r["why"] for r in result["differences"][table]}

    def test_lists_missing_newer_and_divergent_records_and_changes_nothing(self):
        same, legacy, only, higher, newer, parent, diverged, edit, keyless = (uuid.uuid4() for _ in range(9))
        a, b = uuid.uuid4(), uuid.uuid4()
        std = lambda u: Binary.from_uuid(u, UuidRepresentation.STANDARD)
        make_sqlite(self.folder.name, [(same, 1, DATE), (legacy, 1, DATE), (only, 1, DATE), (higher, 3, DATE),
                                       (newer, 1, "2026-12-02 10:00:00"), (parent, 1, DATE, a), (diverged, 1, DATE, a),
                                       (edit, 3, DATE, a), (keyless, 1, DATE)], wallets=[same])
        self.database["Holon"].insert_many([
            doc(str(same)), doc(Binary.from_uuid(legacy, UuidRepresentation.CSHARP_LEGACY)), doc(std(higher), 2),
            doc(str(newer)), doc(str(parent), 2, PreviousVersionId=std(a)), doc(str(diverged), 2, PreviousVersionId=std(b)),
            doc(str(edit), 3, T + dt.timedelta(days=1), VersionId=std(b)),
            {"HolonId": str(keyless), "Version": 1, "ModifiedDate": T},
        ])
        with open(os.path.join(self.folder.name, NAME), "rb") as f:
            original = f.read()

        result = c.compare(self.database, self.folder.name, c.Budget(20, 0), batch=2)

        self.assertTrue(result["complete"])
        self.assertEqual(self.found(result), {
            str(only): "not found among current records", str(keyless): "not found among current records",
            str(higher): "higher version in SQLite", str(newer): "newer date in SQLite",
            str(diverged): "older here, not checked", str(edit): "different edit"})
        self.assertEqual(result["wallet_avatar_ids"], [str(same)])
        self.assertNotIn("SECRET CONTENT", repr(result))
        with open(os.path.join(self.folder.name, NAME), "rb") as f:
            self.assertEqual(f.read(), original)
        self.assertEqual(self.database["Holon"].count_documents({}), 8)

    def test_compares_avatars_and_avatar_details(self):
        kept, lost = uuid.uuid4(), uuid.uuid4()
        make_sqlite(self.folder.name, avatars=[(kept, 1, DATE), (lost, 1, DATE)], details=[(kept, 2, DATE)])
        self.database["Avatar"].insert_one(doc(str(kept)))
        self.database["AvatarDetail"].insert_one(doc(str(kept)))
        result = c.compare(self.database, self.folder.name, c.Budget(20, 0), batch=10)
        self.assertEqual(self.found(result, "Avatar"), {str(lost): "not found among current records"})
        self.assertEqual(self.found(result, "AvatarDetail"), {str(kept): "higher version in SQLite"})

    def test_the_query_uses_the_index(self):
        self.database["Holon"].insert_many([doc(str(uuid.uuid4())) for _ in range(200)])
        collection = self.database["Holon"]
        cursor = c.lookup(collection, "Holon", [str(uuid.uuid4())], 1).hint(c.usable_index(collection, "Holon"))
        plan = stages(cursor.explain()["queryPlanner"]["winningPlan"])
        self.assertIn("IXSCAN", plan)
        self.assertNotIn("COLLSCAN", plan)

    def test_reports_what_it_read_before_the_operation_cap(self):
        make_sqlite(self.folder.name, [(uuid.uuid4(), 1, DATE) for _ in range(5)])
        result = c.compare(self.database, self.folder.name, c.Budget(3, 0), batch=1)
        self.assertFalse(result["complete"])
        self.assertEqual((result["compared"]["Holon"], len(result["differences"]["Holon"])), (2, 2))

    def test_refuses_without_a_usable_index(self):
        self.database["Holon"].drop_indexes()
        self.database["Holon"].create_index("HolonId", partialFilterExpression={"Version": {"$gt": 1}})
        make_sqlite(self.folder.name, [(uuid.uuid4(), 1, DATE)])
        with self.assertRaisesRegex(SystemExit, "no usable index"):
            c.compare(self.database, self.folder.name, c.Budget(10, 0), batch=10)


def database_bytes():
    with tempfile.TemporaryDirectory() as folder:
        make_sqlite(folder, [(uuid.uuid4(), 1, DATE) for _ in range(50)])
        with open(os.path.join(folder, NAME), "rb") as f:
            return f.read()


class CopyTests(unittest.TestCase):
    def test_a_corrupt_database_fails_verification_and_is_not_marked(self):
        data = bytearray(database_bytes())
        data[100:4096] = os.urandom(3996)
        with tempfile.TemporaryDirectory() as root:
            folder = os.path.join(root, "copy")
            with self.assertRaisesRegex(SystemExit, "integrity check failed"):
                c.copy_files(self.service({"/app/" + NAME: bytes(data)}), folder, "/app/" + NAME)
            self.assertFalse(os.path.exists(os.path.join(folder, c.SOURCE)))

    def test_a_file_that_reads_back_differently_fails(self):
        with tempfile.TemporaryDirectory() as folder:
            with open(os.path.join(folder, NAME), "wb") as f:
                f.write(b"changed")
            with self.assertRaisesRegex(SystemExit, "read back differently"):
                c.verify_copy(folder, {NAME: hashlib.sha256(b"original").hexdigest()}, NAME)

    def test_refuses_a_git_or_synced_folder(self):
        with tempfile.TemporaryDirectory() as root:
            os.makedirs(os.path.join(root, "repo", ".git"))
            for folder, reason in ((os.path.join(root, "repo", "copy"), "git repository"),
                                   (os.path.join(root, "OneDrive", "copy"), "synced folder")):
                with self.assertRaisesRegex(SystemExit, reason):
                    c.refuse_unsafe_folder(folder)

    def service(self, files, damage=False, connected=True):
        def run(command):
            if command[0] == "printenv":
                return "/root\n"
            if command[0] == "readlink":
                return "/app\n"
            if command[0] == "ls":
                if not connected:
                    return ""
                names = [p.rsplit("/", 1)[1] for p in files if p.rsplit("/", 1)[0] == command[2]]
                return "\n".join([command[3], "", command[2] + ":", *names])
            data = files[command[1]]
            if command[0] == "sha256sum":
                return hashlib.sha256(data).hexdigest() + "  " + command[1]
            return base64.encodebytes(data[:-1] if damage else data).decode()
        return run

    def test_copies_the_file_and_its_journal_but_not_shm(self):
        files = {"/data/" + NAME: database_bytes(), "/data/" + NAME + "-wal": os.urandom(200),
                 "/data/" + NAME + "-shm": os.urandom(10)}
        with tempfile.TemporaryDirectory() as root:
            folder = os.path.join(root, "copy")
            c.copy_files(self.service(files), folder, "/data/" + NAME)
            self.assertEqual(sorted(os.listdir(folder)), [NAME, NAME + "-wal", c.SOURCE])
            with open(os.path.join(folder, NAME), "rb") as f:
                self.assertEqual(f.read(), files["/data/" + NAME])

    def test_resolves_relative_and_default_paths(self):
        for configured, location in ((NAME, "/app/" + NAME), (None, "/root/.local/share/Database/" + c.DEFAULT_NAME)):
            with tempfile.TemporaryDirectory() as root:
                copied = c.copy_files(self.service({location: database_bytes()}), os.path.join(root, "copy"), configured)
                self.assertEqual(copied, [location])

    def test_keeps_nothing_when_a_transfer_is_damaged(self):
        with tempfile.TemporaryDirectory() as root:
            folder = os.path.join(root, "copy")
            with self.assertRaisesRegex(SystemExit, "damaged"):
                c.copy_files(self.service({"/app/" + NAME: b"0123456789"}, damage=True), folder, "/app/" + NAME)
            self.assertFalse(os.path.exists(folder))

    def test_a_failed_search_is_not_reported_as_no_file(self):
        with tempfile.TemporaryDirectory() as root:
            with self.assertRaisesRegex(SystemExit, "did not answer"):
                c.copy_files(self.service({}, connected=False), root, "/data/" + NAME)
            self.assertEqual(c.copy_files(self.service({}), root, "/data/" + NAME), [])


if __name__ == "__main__":
    unittest.main()
