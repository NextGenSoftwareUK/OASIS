#!/usr/bin/env python3
"""Run a command in a new checkout of a pushed commit, then remove the checkout.

    python Scripts/ReleaseChain/with_fresh_checkout.py <commit> [--repo DIR] -- <command...>

A branch can build and pass in its author's folder while the commit does not: an ignore rule or a forgotten "git add"
leaves a file on disk that git never took. So before a production batch is called final, build and test it this way.
The checkout is made beside DIR (default: the current folder), because projects reach sibling repositories with
relative paths such as ..\\..\\holochain-client-csharp. The commit must be on origin. Exit code is the command's, or 1 when the checkout cannot be made.
"""
import argparse
import os
import shutil
import subprocess
import sys
import tempfile

from check_release_chain import PIN_PATHS, git


def run(repo, *args):
    done = git(repo, *args)
    if done.returncode:
        raise SystemExit(f"git {' '.join(args)} failed: {done.stderr.strip()}")
    return done.stdout.strip()


def on_path(command):
    """The command with its program found on PATH. Windows otherwise looks in System32 first, where "bash" is WSL's."""
    return [shutil.which(command[0]) or command[0], *command[1:]]


def main(argv=None):
    argv = list(sys.argv[1:] if argv is None else argv)
    if "--" not in argv or argv.index("--") == len(argv) - 1:
        raise SystemExit("give the command to run after --")
    split = argv.index("--")
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("commit")
    parser.add_argument("--repo", default=".")
    args = parser.parse_args(argv[:split])
    repo = os.path.abspath(args.repo)

    sha = run(repo, "rev-parse", "--verify", args.commit + "^{commit}")
    run(repo, "fetch", "-q", "origin")
    if not run(repo, "branch", "-r", "--contains", sha):
        raise SystemExit(f"{sha} is on no origin branch: push it first")

    checkout = tempfile.mkdtemp(prefix="oasis-fresh-", dir=os.path.dirname(repo))
    run(repo, "worktree", "add", "-q", "--detach", checkout, sha)
    try:
        links = run(checkout, "ls-tree", "-r", sha)
        present = [path for path in PIN_PATHS.values() if any(line.endswith("\t" + path) for line in links.splitlines())]
        if present:
            run(checkout, "submodule", "update", "--init", "-q", "--", *present)
        print(f"fresh checkout of {sha} at {checkout}", flush=True)
        return subprocess.run(on_path(argv[split + 1:]), cwd=checkout).returncode
    finally:
        git(repo, "worktree", "remove", "--force", "--force", checkout)
        if os.path.exists(checkout):
            print(f"could not remove {checkout}; remove it by hand", file=sys.stderr)


if __name__ == "__main__":
    sys.exit(main())
