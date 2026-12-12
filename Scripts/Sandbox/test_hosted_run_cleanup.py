import importlib.util
import json
import os
import tempfile
import unittest
from unittest import mock
from pathlib import Path

SPEC = importlib.util.spec_from_file_location("cleanup", Path(__file__).with_name("Cleanup-HostedHyperdriveRouting.py"))
module = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(module)


class CleanupTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.state = Path(self.temporary.name)
        self.calls = []
        self.failing = set()

    def tearDown(self):
        self.temporary.cleanup()

    def record(self, label, identity):
        (self.state / (label + ".acknowledged.json")).write_text(json.dumps({"id": identity}))

    def session(self, state, label, *, allow_create):
        assert allow_create is False
        identity = json.loads((state / (label + ".acknowledged.json")).read_text())["id"]
        return {"id": identity}, identity

    def call(self, route, token, method):
        self.calls.append((method, route, token))
        if token in self.failing:
            raise RuntimeError("HTTP acceptance failed: 503")
        return {"result": {"avatarId": token, "avatarRemoved": True, "holonsRemoved": 1, "failures": [], "retained": ["audit rows"]}}

    def run_cleanup(self):
        return module.cleanup(self.state, self.session, self.call)

    def test_deletes_only_recorded_ids_and_lists_what_is_kept(self):
        self.record("owner", "o")
        self.record("foreign", "f")
        report = self.run_cleanup()
        self.assertEqual(["f", "o"], report["deleted"])
        self.assertEqual(["audit rows"], report["retained"])
        self.assertEqual([("DELETE", "sandbox/session", "f"), ("DELETE", "sandbox/session", "o")], self.calls)

    def test_part_way_failure_is_reported_and_a_second_run_finishes_only_that_one(self):
        self.record("owner", "o")
        self.record("foreign", "f")
        self.failing = {"o"}
        first = self.run_cleanup()
        self.assertEqual(["f"], first["deleted"])
        self.assertEqual("o", first["unconfirmed"][0]["avatarId"])
        self.failing = set()
        self.calls.clear()
        second = self.run_cleanup()
        self.assertEqual((["o"], ["f"]), (second["deleted"], second["alreadyDeleted"]))
        self.assertEqual([("DELETE", "sandbox/session", "o")], self.calls)

    def test_unacknowledged_creation_is_listed_and_nothing_is_sent_for_it(self):
        (self.state / "owner.intent.json").write_text("{}")
        report = self.run_cleanup()
        self.assertEqual("owner", report["unconfirmed"][0]["label"])
        self.assertEqual([], self.calls)


class IsolatedBaseTests(unittest.TestCase):
    def test_only_loopback_is_accepted(self):
        credentials = module.flow.session_credentials
        with mock.patch.dict(os.environ, {"OASIS_ISOLATED_BASE": "http://127.0.0.1:5080/api/"}):
            self.assertEqual("http://127.0.0.1:5080/api/", credentials.isolated_base())
        with mock.patch.dict(os.environ, {"OASIS_ISOLATED_BASE": "http://dev.api.web4.oasisomniverse.one/api/"}):
            with self.assertRaises(RuntimeError):
                credentials.isolated_base()


if __name__ == "__main__":
    unittest.main()
