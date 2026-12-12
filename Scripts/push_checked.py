#!/usr/bin/env python3
"""Pushes HEAD to a branch only if it changes exactly the files you name.

    python Scripts/push_checked.py master "Docs/a.md" "Docs/b.md"

Compares every commit being pushed with the current remote branch tip and refuses on any file not named, any deletion
(unless --allow-delete), or if HEAD is not a fast-forward of the remote branch.
"""
import subprocess
import sys


def git(*args, cwd=None):
    return subprocess.run(["git", "-c", "core.quotepath=off", *args], cwd=cwd, check=True,
                          capture_output=True, text=True, encoding="utf-8").stdout


def unexpected(name_status, intended, allow_delete=False):
    """name_status: `git diff --name-status --no-renames` output; returns the changes that must stop the push."""
    found = []
    for line in name_status.splitlines():
        status, path = line.split("\t", 1)
        if path not in intended or (status == "D" and not allow_delete):
            found.append(f"{status} {path}")
    return found


def push(branch, files, allow_delete=False, remote="origin", cwd=None):
    git("fetch", "-q", remote, branch, cwd=cwd)
    base = git("rev-parse", "FETCH_HEAD", cwd=cwd).strip()
    head = git("rev-parse", "HEAD", cwd=cwd).strip()
    if subprocess.run(["git", "merge-base", "--is-ancestor", base, head], cwd=cwd).returncode != 0:
        return [f"HEAD is not a fast-forward of {remote}/{branch}"]
    found = unexpected(git("diff", "--name-status", "--no-renames", base, head, cwd=cwd), set(files), allow_delete)
    if not found:
        git("push", "-q", remote, f"{head}:refs/heads/{branch}", cwd=cwd)
    return found


def main(argv):
    allow_delete = "--allow-delete" in argv
    args = [a for a in argv if a != "--allow-delete"]
    if len(args) < 2:
        print(__doc__)
        return 2
    found = push(args[0], args[1:], allow_delete)
    if found:
        print(f"NOT PUSHED: {len(found)} unexpected change(s):")
        print("\n".join(found[:20]))
        return 1
    print(f"Pushed to {args[0]}.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
