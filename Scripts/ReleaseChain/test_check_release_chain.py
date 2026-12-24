"""python -m unittest discover -s Scripts/ReleaseChain"""
import os
import shutil
import stat
import subprocess
import tempfile
import sys
import unittest

import with_fresh_checkout

import check_release_chain as chain

CORE = chain.PIN_PATHS["OASIS_API_CORE_COMMIT"]


def git(repo, *args):
    return subprocess.run(["git", "-C", repo, "-c", "user.name=t", "-c", "user.email=t@t", "-c", "commit.gpgsign=false",
                           *args], check=True, capture_output=True, text=True).stdout.strip()


def commit(repo, name, text):
    with open(os.path.join(repo, name), "w") as handle:
        handle.write(text)
    git(repo, "add", name)
    git(repo, "commit", "-qm", text)
    return git(repo, "rev-parse", "HEAD")


def pushed_repository(root):
    """A clone holding one pushed commit with kept.txt."""
    origin, work = os.path.join(root, "origin.git"), os.path.join(root, "work")
    subprocess.run(["git", "init", "-q", "--bare", origin], check=True)
    subprocess.run(["git", "clone", "-q", origin, work], check=True, capture_output=True)
    for args in (["config", "user.email", "t@example.org"], ["config", "user.name", "t"]):
        subprocess.run(["git", "-C", work, *args], check=True)
    open(os.path.join(work, "kept.txt"), "w").close()
    subprocess.run(["git", "-C", work, "add", "kept.txt"], check=True)
    subprocess.run(["git", "-C", work, "commit", "-qm", "one"], check=True)
    subprocess.run(["git", "-C", work, "push", "-q", "origin", "HEAD"], check=True, capture_output=True)
    return work


def writable(function, path, _):
    os.chmod(path, stat.S_IWRITE)
    function(path)


class ReleaseChainTests(unittest.TestCase):
    def setUp(self):
        self.repo = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.repo, onerror=writable)
        git(self.repo, "init", "-q")
        core = os.path.join(self.repo, CORE)
        os.makedirs(core)
        git(core, "init", "-q")
        self.core = [commit(core, "a", "one"), commit(core, "a", "two")]
        git(core, "checkout", "-qb", "side", self.core[0])
        self.core.append(commit(core, "b", "side"))  # does not contain "two"
        os.makedirs(os.path.join(self.repo, "Docker"))

    def release(self, link, pin):
        git(self.repo, "update-index", "--add", "--cacheinfo", f"160000,{link},{CORE}")
        return commit(self.repo, chain.MANIFEST, f"OASIS_API_CORE_COMMIT={pin}\n# {link} {pin}\n")

    def statuses(self, previous, new):
        rows, ok = chain.check(self.repo, previous, new)
        return ok, {status for status, *_ in rows}

    def test_a_later_release_passes(self):
        old = self.release(self.core[0], self.core[0])
        new = self.release(self.core[1], self.core[1])
        self.assertEqual((True, {"ok"}), self.statuses(old, new))

    def test_a_pin_that_drops_a_commit_fails(self):
        old = self.release(self.core[1], self.core[1])
        new = self.release(self.core[2], self.core[2])
        ok, statuses = self.statuses(old, new)
        self.assertFalse(ok)
        self.assertIn("MISSING", statuses)

    def test_a_pin_left_behind_its_link_fails(self):
        old = self.release(self.core[0], self.core[0])
        new = self.release(self.core[1], self.core[0])
        ok, statuses = self.statuses(old, new)
        self.assertFalse(ok)
        self.assertIn("MISMATCH", statuses)

    def test_a_commit_that_is_not_there_is_not_a_pass(self):
        old = self.release(self.core[0], self.core[0])
        new = self.release("1" * 40, "1" * 40)
        ok, statuses = self.statuses(old, new)
        self.assertFalse(ok)
        self.assertIn("UNCHECKED", statuses)

    def test_a_commit_the_checkout_lacks_is_fetched(self):
        core = os.path.join(self.repo, CORE)
        origin = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, origin, onerror=writable)
        git(origin, "clone", "-q", core, "copy")
        copy = os.path.join(origin, "copy")
        later = commit(copy, "c", "only upstream")
        git(core, "remote", "add", "origin", copy)
        git(core, "checkout", "-q", self.core[1])
        old = self.release(self.core[1], self.core[1])
        git(core, "merge-base", "--is-ancestor", self.core[0], self.core[1])
        new = self.release(later, later)
        rows, _ = chain.check(self.repo, old, new)
        self.assertNotIn("UNCHECKED", {status for status, *_ in rows})

    def test_an_earlier_parent_commit_fails(self):
        old = self.release(self.core[0], self.core[0])
        new = self.release(self.core[1], self.core[1])
        self.assertFalse(self.statuses(new, old)[0])


class FreshCheckoutTests(unittest.TestCase):
    def test_the_program_run_is_the_one_on_the_path(self):
        found = with_fresh_checkout.on_path(["git", "--version"])
        self.assertEqual(found, [shutil.which("git"), "--version"])
        self.assertEqual(with_fresh_checkout.on_path(["no-such-program"]), ["no-such-program"])

    def test_the_checkout_is_made_beside_the_repository(self):
        with tempfile.TemporaryDirectory() as folder:
            work = pushed_repository(folder)
            where = os.path.join(folder, "where.txt")
            code = with_fresh_checkout.main(["HEAD", "--repo", work, "--", sys.executable, "-c",
                                             f"import os; open({where!r}, 'w').write(os.path.dirname(os.getcwd()))"])
            self.assertEqual(code, 0)
            with open(where) as made:
                self.assertEqual(os.path.realpath(made.read()), os.path.realpath(os.path.dirname(work)))

    def test_a_file_git_never_took_is_not_in_the_checkout(self):
        with tempfile.TemporaryDirectory() as root:
            work = pushed_repository(root)
            open(os.path.join(work, "left-out.txt"), "w").close()

            seen = "import os,sys; sys.exit(0 if os.path.exists('kept.txt') and not os.path.exists('left-out.txt') else 3)"
            code = with_fresh_checkout.main(["HEAD", "--repo", work, "--", sys.executable, "-c", seen])

            self.assertEqual(0, code)
            listed = subprocess.run(["git", "-C", work, "worktree", "list"], capture_output=True, text=True).stdout
            self.assertEqual(1, len(listed.strip().splitlines()))


if __name__ == "__main__":
    unittest.main()
