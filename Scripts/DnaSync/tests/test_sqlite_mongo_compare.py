"""Tests for sqlite-mongo-compare.py against a real throwaway MongoDB (MONGODB_TEST_URI) and real SQLite files.

Run by .github/workflows/sqlite-mongo-compare.yml. They fail, rather than skip, if no MongoDB is available.
"""
import base64
import datetime as dt
import hashlib
import importlib.util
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


def make_sqlite(folder, rows):
    con = sqlite3.connect(os.path.join(folder, c.FILE_NAME))
    con.execute("CREATE TABLE Holon (Id TEXT, HolonType INTEGER, Version INTEGER, ModifiedDate TEXT, CreatedDate TEXT, "
                "DeletedDate TEXT, Name TEXT)")
    con.executemany("INSERT INTO Holon VALUES (?, 1, ?, ?, ?, '0001-01-01 00:00:00', 'SECRET CONTENT')",
                    [(str(i).upper(), v, m, m) for i, v, m in rows])
    con.execute("CREATE TABLE RefreshTokens (Id TEXT)")
    con.execute("INSERT INTO RefreshTokens VALUES ('x')")
    con.commit()
    con.close()


class CompareTests(unittest.TestCase):
    def setUp(self):
        self.client = pymongo.MongoClient(os.environ["MONGODB_TEST_URI"], serverSelectionTimeoutMS=10000)
        self.database = self.client["compare_test_" + uuid.uuid4().hex[:8]]
        self.database["Holon"].create_index("HolonId")
        self.folder = tempfile.TemporaryDirectory()

    def tearDown(self):
        self.client.drop_database(self.database.name)
        self.client.close()
        self.folder.cleanup()

    def test_lists_only_missing_and_newer_records_and_changes_nothing(self):
        same, legacy, only, higher, newer, older = (uuid.uuid4() for _ in range(6))
        date = "2026-12-01 10:00:00.0000000"
        make_sqlite(self.folder.name, [(same, 1, date), (legacy, 1, date), (only, 1, date), (higher, 3, date),
                                       (newer, 1, "2026-12-02 10:00:00"), (older, 1, date)])
        std = lambda u: Binary.from_uuid(u, UuidRepresentation.STANDARD)
        self.database["Holon"].insert_many([
            {"HolonId": str(same), "Version": 1, "ModifiedDate": T},
            {"HolonId": Binary.from_uuid(legacy, UuidRepresentation.CSHARP_LEGACY), "Version": 1, "ModifiedDate": T},
            {"HolonId": std(higher), "Version": 2, "ModifiedDate": T},
            {"HolonId": str(newer), "Version": 1, "ModifiedDate": T},
            {"HolonId": str(older), "Version": 2, "ModifiedDate": T + dt.timedelta(days=1)},
        ])
        with open(os.path.join(self.folder.name, c.FILE_NAME), "rb") as f:
            original = f.read()

        result = c.compare(self.database, self.folder.name, c.Budget(10, 0), batch=2)

        found = {r["id"]: r["why"] for r in result["differences"]["Holon"]}
        self.assertEqual(found, {str(only): "only in SQLite", str(higher): "higher version in SQLite",
                                 str(newer): "newer date in SQLite"})
        self.assertEqual(result["other_tables"], {"RefreshTokens": 1})
        self.assertNotIn("SECRET CONTENT", repr(result))
        with open(os.path.join(self.folder.name, c.FILE_NAME), "rb") as f:
            self.assertEqual(f.read(), original)
        self.assertEqual(self.database["Holon"].count_documents({}), 5)

    def test_stops_at_the_operation_cap(self):
        make_sqlite(self.folder.name, [(uuid.uuid4(), 1, "2026-12-01 10:00:00") for _ in range(5)])
        with self.assertRaisesRegex(SystemExit, "NOT complete"):
            c.compare(self.database, self.folder.name, c.Budget(3, 0), batch=1)

    def test_refuses_without_an_index_on_holon_id(self):
        self.database["Holon"].drop_indexes()
        self.database["Holon"].insert_one({"HolonId": "x"})
        make_sqlite(self.folder.name, [(uuid.uuid4(), 1, "2026-12-01 10:00:00")])
        with self.assertRaisesRegex(SystemExit, "no index"):
            c.compare(self.database, self.folder.name, c.Budget(10, 0), batch=10)


class CopyTests(unittest.TestCase):
    def service(self, files, damage=False):
        def run(command):
            if command[0] == "find":
                return "\n".join(files)
            data = files[command[1]]
            if command[0] == "sha256sum":
                return hashlib.sha256(data).hexdigest() + "  " + command[1]
            return base64.encodebytes(data[:-1] if damage else data).decode()
        return run

    def test_copies_the_file_and_its_journal_intact(self):
        files = {"/data/" + c.FILE_NAME: os.urandom(5000), "/data/" + c.FILE_NAME + "-wal": os.urandom(200)}
        with tempfile.TemporaryDirectory() as root:
            folder = os.path.join(root, "copy")
            c.copy_files(self.service(files), folder)
            for path, data in files.items():
                with open(os.path.join(folder, path.rsplit("/", 1)[1]), "rb") as f:
                    self.assertEqual(f.read(), data)

    def test_keeps_nothing_when_a_transfer_is_damaged(self):
        with tempfile.TemporaryDirectory() as root:
            folder = os.path.join(root, "copy")
            with self.assertRaisesRegex(SystemExit, "damaged"):
                c.copy_files(self.service({"/app/" + c.FILE_NAME: b"0123456789"}, damage=True), folder)
            self.assertFalse(os.path.exists(folder))

    def test_reports_a_service_with_no_file(self):
        with tempfile.TemporaryDirectory() as root:
            self.assertEqual(c.copy_files(self.service({}), os.path.join(root, "copy")), [])


if __name__ == "__main__":
    unittest.main()
