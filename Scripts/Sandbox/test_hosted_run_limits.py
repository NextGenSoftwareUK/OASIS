import tempfile
import unittest
from pathlib import Path

from HostedRunLimits import RunLimits


class RunLimitsTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.now, self.slept = 100.0, []

    def limits(self, cap=3):
        def sleep(seconds):
            self.slept.append(seconds)
            self.now += seconds
        return RunLimits(Path(self.directory.name), cap, 2.0, lambda: self.now, sleep)

    def test_spacing_and_cap_hold_across_processes(self):
        self.limits().before("data/load-holon")
        self.limits().before("data/load-holon")
        self.assertEqual([2.0], self.slept)
        self.limits().before("data/load-holon")
        with self.assertRaisesRegex(RuntimeError, "call cap"):
            self.limits().before("data/load-holon")

    def test_first_429_stops_everything_but_fault_removal(self):
        with self.assertRaisesRegex(RuntimeError, "429"):
            self.limits().after(429)
        with self.assertRaisesRegex(RuntimeError, "Run stopped"):
            self.limits().before("data/save-holon")
        self.limits().before("sandbox/providers/MongoDBOASIS/online")
        self.limits().before("sandbox/faults")


if __name__ == "__main__":
    unittest.main()
