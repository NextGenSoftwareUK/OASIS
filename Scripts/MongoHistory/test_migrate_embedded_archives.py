"""Offline tests for the pure planning step of migrate_embedded_archives_to_versions.py (no MongoDB needed).
Run: python -I -m unittest discover -s Scripts/MongoHistory -p "test_*.py"   (needs pymongo for the bson module)"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(__file__))
import migrate_embedded_archives_to_versions as m  # noqa: E402


def snap(key, version):
    return {"_id": key, "Version": version, "Name": "v%d" % version}


def archive(key, versions, schema=2):
    records = []
    for v in versions:
        s = snap(key, v)
        records.append({"bson": s, "sha256": m.digest(s)})
    return {"schema": schema, "records": records}


class PlanTests(unittest.TestCase):
    def test_every_bson_entry_becomes_a_version_record_and_the_field_can_go(self):
        doc = {"_id": "k1", "Version": 4, m.FIELD: archive("k1", [1, 2, 3])}
        rows, left, remaining = m.plan_record(doc)
        self.assertEqual([1, 2, 3], [r["Version"] for r in rows])
        self.assertEqual(0, left)
        self.assertIsNone(remaining)
        for r in rows:
            self.assertEqual("k1:" + r["sha256"], r["_id"])
            self.assertEqual("k1", r["Key"])

    def test_json_entries_stay_embedded(self):
        arch = archive("k2", [1])
        arch["records"].append({"json": "{}", "sha256": "x"})
        rows, left, remaining = m.plan_record({"_id": "k2", "Version": 3, m.FIELD: arch})
        self.assertEqual(1, len(rows))
        self.assertEqual(1, left)
        self.assertEqual(1, len(remaining["records"]))

    def test_checksum_mismatch_refuses(self):
        arch = archive("k3", [1])
        arch["records"][0]["sha256"] = "0" * 64
        with self.assertRaises(ValueError):
            m.plan_record({"_id": "k3", "Version": 2, m.FIELD: arch})

    def test_foreign_snapshot_refuses(self):
        arch = archive("other", [1])
        with self.assertRaises(ValueError):
            m.plan_record({"_id": "k4", "Version": 2, m.FIELD: arch})

    def test_record_without_archive_is_untouched(self):
        self.assertEqual(([], 0, None), m.plan_record({"_id": "k5", "Version": 1}))

    def test_planning_is_idempotent(self):
        doc = {"_id": "k6", "Version": 3, m.FIELD: archive("k6", [1, 2])}
        self.assertEqual(m.plan_record(doc), m.plan_record(doc))


if __name__ == "__main__":
    unittest.main()
