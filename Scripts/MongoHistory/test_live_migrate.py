"""Runs the migration against a real MongoDB and proves no version is lost.
Needs OASIS_MONGO_MIGRATION_TEST_URI (a throwaway server) and pymongo; it fails, never skips, without them."""
import os
import sys
import unittest
import uuid

sys.path.insert(0, os.path.dirname(__file__))
import migrate_embedded_archives_to_versions as m  # noqa: E402


class LiveMigrationTests(unittest.TestCase):
    def test_dry_run_writes_nothing_and_apply_keeps_every_version(self):
        from bson import ObjectId
        from pymongo import MongoClient
        uri = os.environ.get("OASIS_MONGO_MIGRATION_TEST_URI")
        self.assertTrue(uri, "set OASIS_MONGO_MIGRATION_TEST_URI to a throwaway MongoDB")
        client = MongoClient(uri, serverSelectionTimeoutMS=15000)
        name = "oasis_migration_test_" + uuid.uuid4().hex[:8]
        database = client[name]
        try:
            expected = {}
            for family in m.FAMILIES:
                for n in range(3):
                    key = ObjectId()
                    records = []
                    for version in range(1, 201):
                        snapshot = {"_id": key, "Version": version, "Name": "v%d" % version}
                        records.append({"bson": snapshot, "sha256": m.digest(snapshot)})
                    database[family].insert_one({"_id": key, "Version": 201, m.FIELD: {"schema": 2, "records": records}})
                    expected[(family, key)] = list(range(1, 201))

            m.migrate(database, apply=False, log=lambda *_: None)
            for family in m.FAMILIES:
                self.assertEqual(0, database[family + m.SUFFIX].count_documents({}))
                self.assertEqual(3, database[family].count_documents({m.FIELD: {"$exists": True}}))

            for _ in range(2):  # the second run proves it is safe to repeat
                m.migrate(database, apply=True, log=lambda *_: None)
            for (family, key), versions in expected.items():
                rows = list(database[family + m.SUFFIX].find({"Key": key}).sort("Version", 1))
                self.assertEqual(versions, [row["Version"] for row in rows])
                for row in rows:
                    self.assertEqual("v%d" % row["Version"], row["bson"]["Name"])
                    self.assertEqual(row["sha256"], m.digest(row["bson"]))
                self.assertNotIn(m.FIELD, database[family].find_one({"_id": key}))
        finally:
            client.drop_database(name)


if __name__ == "__main__":
    unittest.main()
