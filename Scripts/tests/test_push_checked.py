"""Runs push_checked against a real temporary repository and bare remote."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from push_checked import git, push


class PushCheckedTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        root = Path(self.temp.name)
        self.remote, self.work = root / "remote.git", root / "work"
        subprocess.run(["git", "init", "-q", "--bare", str(self.remote)], check=True)
        subprocess.run(["git", "init", "-q", str(self.work)], check=True)
        for key, value in (("user.name", "t"), ("user.email", "t@example.invalid")):
            git("config", key, value, cwd=self.work)
        git("remote", "add", "origin", str(self.remote), cwd=self.work)
        (self.work / "Docs").mkdir()
        self.write("Docs/a.md", "a")
        self.write("Docs/b.md", "b")
        self.commit("Docs")
        git("push", "-q", "origin", "HEAD:refs/heads/master", cwd=self.work)

    def tearDown(self):
        self.temp.cleanup()

    def write(self, name, text):
        (self.work / name).write_text(text)

    def commit(self, path):
        git("add", "-A", path, cwd=self.work)
        git("commit", "-qm", "c", cwd=self.work)

    def remote_head(self):
        return git("rev-parse", "master", cwd=self.remote)

    def test_named_change_is_pushed(self):
        self.write("Docs/a.md", "a2")
        self.commit("Docs")
        before = self.remote_head()
        self.assertEqual([], push("master", ["Docs/a.md"], cwd=self.work))
        self.assertNotEqual(before, self.remote_head())

    def test_staging_a_partial_checkout_is_refused(self):
        (self.work / "Docs/b.md").unlink()
        self.write("Docs/a.md", "a2")
        self.commit("Docs")
        before = self.remote_head()
        self.assertEqual(["D Docs/b.md"], push("master", ["Docs/a.md"], cwd=self.work))
        self.assertEqual(before, self.remote_head())

    def test_deletion_needs_permission_even_when_named(self):
        (self.work / "Docs/b.md").unlink()
        self.commit("Docs")
        self.assertEqual(["D Docs/b.md"], push("master", ["Docs/b.md"], cwd=self.work))
        self.assertEqual([], push("master", ["Docs/b.md"], allow_delete=True, cwd=self.work))


if __name__ == "__main__":
    unittest.main()
