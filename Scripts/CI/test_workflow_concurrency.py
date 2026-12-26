#!/usr/bin/env python3
"""Tests for the workflow concurrency lint and the script that adds the groups."""
import contextlib
import io
import pathlib
import sys
import tempfile
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import add_workflow_concurrency as adder  # noqa: E402
import check_workflow_concurrency as lint  # noqa: E402

BODY = "name: x\non:\n  {on}\njobs:\n  a:\n    runs-on: ubuntu-latest\n    steps:\n      - run: 'true'\n"


class WorkflowConcurrencyTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = pathlib.Path(temp.name)
        quiet = contextlib.redirect_stdout(io.StringIO())
        quiet.__enter__()
        self.addCleanup(quiet.__exit__, None, None, None)

    def write(self, name, on, newline="\n"):
        path = self.folder / name
        path.write_bytes(BODY.format(on=on).replace("\n", newline).encode())
        return path

    def test_lint_fails_until_the_group_is_added(self):
        self.write("build.yml", "push:")
        self.assertEqual(1, lint.main(["", str(self.folder)]))
        self.assertEqual(0, adder.main(["", str(self.folder)]))
        self.assertEqual(0, lint.main(["", str(self.folder)]))

    def test_manual_and_scheduled_workflows_need_no_group(self):
        path = self.write("manual.yml", "workflow_dispatch:")
        before = path.read_bytes()
        adder.main(["", str(self.folder)])
        self.assertEqual(before, path.read_bytes())

    def test_protected_refs_get_a_group_of_their_own(self):
        path = self.write("build.yml", "pull_request:")
        adder.main(["", str(self.folder)])
        concurrency = lint.load(path)["concurrency"]
        for ref in ("refs/heads/Development", "refs/heads/master", "refs/tags/", "refs/heads/release/"):
            self.assertIn(ref, concurrency["group"])
            self.assertIn(ref, concurrency["cancel-in-progress"])
        self.assertIn("github.run_id", concurrency["group"])

    def test_release_deploy_migration_and_gitleaks_are_never_cancelled(self):
        for name in ("release.yml", "publish-x.yml", "deploy.yml", "data-migration.yml", "gitleaks.yml"):
            path = self.write(name, "push:")
            adder.main(["", str(self.folder)])
            concurrency = lint.load(path)["concurrency"]
            self.assertFalse(concurrency["cancel-in-progress"], name)
            self.assertTrue(concurrency["group"].endswith("${{ github.run_id }}"), name)

    def test_a_reusable_workflow_only_cancels_its_own_direct_runs(self):
        path = self.write("shared.yml", "push:\n  workflow_call:")
        adder.main(["", str(self.folder)])
        self.assertIn("/shared.yml@", lint.load(path)["concurrency"]["group"])

    def test_line_endings_are_kept(self):
        path = self.write("windows.yml", "push:", newline="\r\n")
        adder.main(["", str(self.folder)])
        raw = path.read_bytes()
        self.assertEqual(raw.count(b"\n"), raw.count(b"\r\n"))

    def test_the_repository_passes(self):
        workflows = pathlib.Path(__file__).resolve().parents[2] / ".github" / "workflows"
        self.assertEqual([], [p.name for p in lint.missing(workflows)])


if __name__ == "__main__":
    unittest.main()
