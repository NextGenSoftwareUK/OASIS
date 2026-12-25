"""Tests .githooks/pre-push against a throwaway local remote. Never touches a real remote."""
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

HOOK = Path(__file__).resolve().parents[2] / ".githooks" / "pre-push"


class PrePushHookTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="oasis-pre-push-"))
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.remote, self.work = self.tmp / "remote.git", self.tmp / "work"
        self.run_git(self.tmp, "init", "-q", "--bare", str(self.remote))
        self.run_git(self.tmp, "init", "-q", "-b", "Development", str(self.work))
        for key, value in (("user.name", "t"), ("user.email", "t@example.invalid"), ("commit.gpgsign", "false")):
            self.run_git(self.work, "config", key, value)
        self.commit("first")
        self.run_git(self.work, "remote", "add", "origin", str(self.remote))
        self.run_git(self.work, "push", "-q", "origin", "Development", "Development:master", "Development:main",
                     "Development:release/2026-12-25", "Development:topic", "Development:other")
        (self.work / ".githooks").mkdir()
        shutil.copy(HOOK, self.work / ".githooks" / "pre-push")
        os.chmod(self.work / ".githooks" / "pre-push", 0o755)
        self.run_git(self.work, "config", "core.hooksPath", ".githooks")

    def run_git(self, cwd, *args, allow=None, check=True):
        env = {k: v for k, v in os.environ.items() if k != "OASIS_ALLOW_BRANCH_DELETE"}
        if allow is not None:
            env["OASIS_ALLOW_BRANCH_DELETE"] = allow
        return subprocess.run(["git", *args], cwd=cwd, env=env, check=check, capture_output=True, text=True)

    def commit(self, name):
        (self.work / name).write_text(name)
        self.run_git(self.work, "add", name)
        self.run_git(self.work, "commit", "-q", "-m", name)

    def push(self, *refspecs, allow=None):
        return self.run_git(self.work, "push", "origin", *refspecs, allow=allow, check=False)

    def remote_branches(self):
        out = self.run_git(self.remote, "for-each-ref", "--format=%(refname:short)", "refs/heads").stdout
        return set(out.split())

    def test_normal_push(self):
        self.commit("second")
        result = self.push("Development:topic")
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_empty_variable_is_refused(self):
        sha = ""
        result = self.push(f"{sha}:refs/heads/topic")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("would delete the branch 'topic'", result.stderr)
        self.assertIn("empty shell variable", result.stderr)
        self.assertIn("OASIS_ALLOW_BRANCH_DELETE='topic'", result.stderr)
        self.assertIn("topic", self.remote_branches())

    def test_deliberate_deletion(self):
        result = self.push(":topic", allow="topic")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn("topic", self.remote_branches())

    def test_allow_needs_the_exact_name(self):
        for allow in ("top", "topic2", "*", "other"):
            self.assertNotEqual(self.push(":topic", allow=allow).returncode, 0, allow)
        self.assertIn("topic", self.remote_branches())

    def test_protected_branches_even_when_allowed(self):
        for branch in ("Development", "master", "main", "release/2026-12-25"):
            result = self.push(f":{branch}", allow=branch)
            self.assertNotEqual(result.returncode, 0, branch)
            self.assertIn(f"protected branch '{branch}'", result.stderr)
            self.assertIn(branch, self.remote_branches())

    def test_several_refs_in_one_push(self):
        self.commit("second")
        result = self.push("Development:topic", ":other")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("other", self.remote_branches())
        result = self.push(":topic", ":other", allow="topic other")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertFalse({"topic", "other"} & self.remote_branches())

    def test_pin_check_still_runs(self):
        for name, text in (("Scripts/sync_railway_dependency_manifest.py", "raise SystemExit(1)\n"),
                           ("Docker/Dockerfile.web4", "FROM scratch\n")):
            path = self.work / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text)
            self.run_git(self.work, "add", name)
        self.run_git(self.work, "commit", "-q", "-m", "pins")
        result = self.push("Development:topic")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("dependency pins do not match", result.stderr)


if __name__ == "__main__":
    unittest.main()
