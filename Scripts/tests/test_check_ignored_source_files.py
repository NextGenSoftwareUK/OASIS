"""Runs check_ignored_source_files against real temporary repositories that use the repository's .gitignore."""
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
from check_ignored_source_files import problems  # noqa: E402

ROOT_GITIGNORE = SCRIPTS.parent / ".gitignore"


class CheckIgnoredSourceFilesTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.repo = Path(self.temp.name) / "repo"
        self.repo.mkdir()
        self.git("init", "-q")
        for key, value in (("user.name", "t"), ("user.email", "t@example.invalid"), ("core.autocrlf", "false")):
            self.git("config", key, value)

    def tearDown(self):
        self.temp.cleanup()

    def git(self, *args):
        return subprocess.run(["git", "-C", str(self.repo), *args], check=True, capture_output=True, text=True).stdout

    def write(self, name, text="x"):
        path = self.repo / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def test_the_repository_gitignore_tracks_source_and_ignores_key_files(self):
        shutil.copyfile(ROOT_GITIGNORE, self.repo / ".gitignore")
        self.write("Managers/privatekeyvaluebackend.cs")
        self.write("Docs/secret-rotation.md")
        self.write("private-key.json")
        self.write("client_secret.json")

        untracked = self.git("ls-files", "-o", "--exclude-standard").splitlines()

        self.assertEqual([], problems(self.repo))
        self.assertIn("Managers/privatekeyvaluebackend.cs", untracked)
        self.assertIn("Docs/secret-rotation.md", untracked)
        self.assertNotIn("private-key.json", untracked)
        self.assertNotIn("client_secret.json", untracked)

    def test_a_rule_that_hides_source_files_is_reported(self):
        (self.repo / ".gitignore").write_text("*private*\n*secret*\n*.pem\n*.key\n")
        self.write("Managers/privatekeyvaluebackend.cs")
        self.git("add", "-f", "Managers/privatekeyvaluebackend.cs")

        found = problems(self.repo)

        self.assertIn("tracked source file is matched by an ignore rule: Managers/privatekeyvaluebackend.cs", found)
        self.assertTrue(any("new source file named like this would be ignored" in problem for problem in found))

    def test_a_rule_that_lets_key_files_in_is_reported(self):
        (self.repo / ".gitignore").write_text("*.pem\n")

        found = problems(self.repo)

        self.assertIn("a key or secret file named like this would NOT be ignored: private-key.json", found)
        self.assertIn("a key or secret file named like this would NOT be ignored: Probe/client_secret.json", found)


if __name__ == "__main__":
    unittest.main()
