#!/usr/bin/env python3
"""Checks that the ignore rules never hide source code.

The root .gitignore keeps files named after private keys or secrets out of git (``*private*``, ``*secret*``).
Before it re-included source code, the same rule also hid code such as ``PrivateKeyValueBackend.cs``: a new file
with "private" or "secret" in its name did not show in ``git status`` and was easy to leave out of a commit.

This check fails when:

* a tracked source file is matched by an ignore rule (it was force-added, so its siblings would be hidden), or
* a probe source file named after a private key or secret would be ignored, or
* a probe key or secret file would NOT be ignored (the rule must still keep those out of git).

Run from the repository root: ``python3 Scripts/check_ignored_source_files.py``.
"""

from __future__ import annotations

import subprocess
import sys
from pathlib import Path

SOURCE_SUFFIXES = (".cs", ".csproj", ".proto", ".ts", ".tsx", ".py", ".md")
WORKFLOW_DIR = ".github/workflows/"

# Source files that must be tracked even though their names mention a private key or a secret.
MUST_TRACK = (
    "OASIS Architecture/Probe/privatekeyprobe.cs",
    "OASIS Architecture/Probe/secretstoreprobe.cs",
    "Probe/probe.private.csproj",
    "Probe/private_probe.proto",
    "Probe/src/privatekeyprobe.ts",
    "Probe/src/privatekeyprobe.tsx",
    "Scripts/private_probe.py",
    "Docs/Devs/private-probe.md",
    ".github/workflows/private-probe.yml",
    ".github/workflows/secret-probe.yml",
)

# Key and secret files that must stay ignored.
MUST_IGNORE = (
    "private-key.json",
    "Probe/client_secret.json",
    "Probe/my_private_key",
    "Probe/secrets",
    "Probe/secret.txt",
    "Probe/private.env",
    "Probe/secrets.yml",
    "Probe/deploy/private.yml",
    "Probe/id.pem",
    "Probe/wallet.key",
)


def is_source(path: str) -> bool:
    return path.endswith(SOURCE_SUFFIXES) or (path.startswith(WORKFLOW_DIR) and path.endswith((".yml", ".yaml")))


def git(root: Path, *args: str) -> subprocess.CompletedProcess:
    return subprocess.run(["git", "-C", str(root), *args], capture_output=True, check=False)


def ignored(root: Path, paths: tuple[str, ...]) -> set[str]:
    """Returns the paths the ignore rules match. The paths need not exist."""
    result = subprocess.run(
        ["git", "-C", str(root), "check-ignore", "--no-index", "-z", "--stdin"],
        input=b"\0".join(path.encode("utf-8") for path in paths) + b"\0",
        capture_output=True,
        check=False,
    )
    if result.returncode not in (0, 1):
        raise RuntimeError("git check-ignore failed: " + result.stderr.decode("utf-8", "replace"))
    return {path for path in result.stdout.decode("utf-8").split("\0") if path}


def tracked_source_files_matched_by_ignore_rules(root: Path) -> list[str]:
    result = git(root, "ls-files", "-c", "-i", "--exclude-standard", "-z")
    if result.returncode != 0:
        raise RuntimeError("git ls-files failed: " + result.stderr.decode("utf-8", "replace"))
    return sorted(path for path in result.stdout.decode("utf-8").split("\0") if path and is_source(path))


def problems(root: Path) -> list[str]:
    found = [f"tracked source file is matched by an ignore rule: {path}"
             for path in tracked_source_files_matched_by_ignore_rules(root)]

    hidden = ignored(root, MUST_TRACK)
    found += [f"a new source file named like this would be ignored: {path}" for path in MUST_TRACK if path in hidden]

    kept_out = ignored(root, MUST_IGNORE)
    found += [f"a key or secret file named like this would NOT be ignored: {path}" for path in MUST_IGNORE if path not in kept_out]
    return found


def main(argv: list[str]) -> int:
    root = Path(argv[1]) if len(argv) > 1 else Path.cwd()
    found = problems(root)
    if found:
        print("Ignore rules and source files disagree:")
        for problem in found:
            print("  - " + problem)
        print("Fix the root .gitignore so source code is tracked and key/secret files stay ignored.")
        return 1
    print("Ignore rules keep key and secret files out and track source code.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
