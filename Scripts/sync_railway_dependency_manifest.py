#!/usr/bin/env python3
"""Synchronize Railway's private dependency pins with parent gitlinks."""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
MANIFEST = ROOT / "Docker" / "oasis-dependency-versions.env"
GITLINKS = {
    "OASIS_API_CORE_COMMIT": "OASIS Architecture/NextGenSoftware.OASIS.API.Core",
    "OASIS_ONODE_CORE_COMMIT": "ONODE/NextGenSoftware.OASIS.API.ONODE.Core",
    "ONODE_MANAGER_COMMIT": "ONODE/ONODEManager",
    "STAR_ODK_COMMIT": "STAR ODK",
    "OASIS_WEB6_COMMIT": "WEB6",
    "OGENGINE_CLIENT_COMMIT": "OASIS Omniverse/OGEngineClient",
    "HOLONET_ORM_COMMIT": "HoloNET-ORM",
}


def gitlink_commit(path: str, source: str) -> str:
    # HEAD/index modes resolve the parent gitlink and are safe for uninitialized
    # submodules. Working-tree mode is explicit and is only used after a workflow
    # has initialized and advanced every submodule checkout.
    if source == "working-tree":
        command = ["git", "-C", path, "rev-parse", "HEAD"]
    else:
        tree = "HEAD" if source == "head" else ""
        command = ["git", "rev-parse", f"{tree}:{path}"]

    result = subprocess.run(
        command,
        cwd=ROOT,
        text=True,
        capture_output=True,
    )
    if result.returncode:
        raise RuntimeError(f"Cannot resolve parent gitlink {path}: {result.stderr.strip()}")
    commit = result.stdout.strip()
    if not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise RuntimeError(f"Gitlink {path} returned an invalid commit: {commit}")
    return commit


def candidate_gitlinks(commit_ref: str) -> dict[str, str]:
    result = subprocess.run(
        ["git", "ls-tree", "-z", "--full-tree", commit_ref, "--", *GITLINKS.values()],
        cwd=ROOT,
        encoding="utf-8",
        capture_output=True,
    )
    if result.returncode:
        raise RuntimeError(f"Cannot read candidate gitlinks: {result.stderr.strip()}")

    pins = {}
    for entry in result.stdout.split("\0"):
        if not entry:
            continue
        fields, path = entry.split("\t", 1)
        mode, object_type, object_id = fields.split()
        if mode != "160000" or object_type != "commit" or not re.fullmatch(r"[0-9a-f]{40}", object_id):
            raise RuntimeError(f"Candidate path {path} is not a valid gitlink")
        pins[path] = object_id
    missing = set(GITLINKS.values()) - pins.keys()
    if missing:
        raise RuntimeError(f"Candidate missing gitlinks: {', '.join(sorted(missing))}")
    return pins


SIBLING_KEY = re.compile(r"^[A-Z][A-Z0-9_]*$")


def copy_sibling_pins(target: str, source: str) -> tuple[str, list[str]]:
    """Copy every pin that no parent gitlink regenerates (sibling repositories such as the libraries,
    Holochain client and HoloNET sandbox) from the source manifest into the target, adding keys the
    target lacks. Gitlink pins are left alone: they are regenerated from the parent gitlinks."""
    changes: list[str] = []
    copied = 0
    for line in source.splitlines():
        key, sep, value = line.partition("=")
        if not sep or not SIBLING_KEY.fullmatch(key) or key in GITLINKS:
            continue
        if not value.strip():
            raise RuntimeError(f"Source manifest has an empty {key}")
        copied += 1
        pattern = re.compile(rf"(?m)^{re.escape(key)}=(.*)$")
        match = pattern.search(target)
        if match is None:
            target = target + ("" if target.endswith("\n") or not target else "\n") + f"{key}={value}\n"
            changes.append(f"{key}: added {value}")
        elif match.group(1) != value:
            target = pattern.sub(lambda _: f"{key}={value}", target, count=1)
            changes.append(f"{key}: {match.group(1)} -> {value}")
    if copied == 0:
        raise RuntimeError("Source manifest has no sibling dependency pins")
    return target, changes


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--check",
        action="store_true",
        help="report drift without changing the manifest",
    )
    parser.add_argument(
        "--source",
        choices=("head", "index", "working-tree"),
        default="head",
        help=("where to resolve gitlinks: committed HEAD, the staged index, or "
              "initialized submodule working trees"),
    )
    parser.add_argument(
        "--check-ref",
        metavar="COMMIT",
        help="verify the manifest and gitlinks stored in a commit without touching the checkout",
    )
    parser.add_argument(
        "--siblings-from",
        metavar="MANIFEST",
        help=("copy every pin that no gitlink regenerates (sibling repositories) from this manifest "
              "into the Railway manifest, adding missing keys, and exit"),
    )
    args = parser.parse_args()
    if args.siblings_from:
        if args.check or args.check_ref or args.source != "head":
            parser.error("--siblings-from cannot be combined with --check, --check-ref or --source")
        try:
            updated, sibling_changes = copy_sibling_pins(
                MANIFEST.read_text(encoding="utf-8"), Path(args.siblings_from).read_text(encoding="utf-8"))
        except (OSError, RuntimeError) as exc:
            print(f"FAIL: {exc}")
            return 1
        for change in sibling_changes:
            print(f"  - {change}")
        MANIFEST.write_text(updated, encoding="utf-8")
        print(f"Sibling pins copied into {MANIFEST.relative_to(ROOT)} ({len(sibling_changes)} changed)")
        return 0
    if args.check_ref and not re.fullmatch(r"[0-9a-f]{40}", args.check_ref):
        parser.error("--check-ref requires a full commit SHA")
    if args.check_ref and args.source != "head":
        parser.error("--check-ref cannot be combined with an index or working-tree source")

    changes: list[str] = []

    try:
        if args.check_ref:
            entry = f"{args.check_ref}:{MANIFEST.relative_to(ROOT).as_posix()}"
            result = subprocess.run(["git", "show", entry], cwd=ROOT, encoding="utf-8", capture_output=True)
            if result.returncode:
                raise RuntimeError(f"Cannot read the candidate Railway manifest: {result.stderr.strip()}")
            updated = result.stdout
        else:
            updated = MANIFEST.read_text(encoding="utf-8")

        pins = candidate_gitlinks(args.check_ref) if args.check_ref else None
        for key, path in GITLINKS.items():
            commit = pins[path] if pins is not None else gitlink_commit(path, args.source)
            pattern = re.compile(rf"(?m)^{re.escape(key)}=([0-9a-f]{{40}})$")
            match = pattern.search(updated)
            if not match:
                raise RuntimeError(f"Manifest is missing a valid {key}=<40-character SHA> entry")
            if match.group(1) != commit:
                changes.append(f"{key}: {match.group(1)} -> {commit}")
                updated = pattern.sub(f"{key}={commit}", updated, count=1)
    except (OSError, RuntimeError) as exc:
        print(f"FAIL: {exc}")
        return 1

    if not changes:
        print("Railway manifest already matches the parent repository gitlinks.")
        return 0

    print("Railway manifest drift:")
    for change in changes:
        print(f"  - {change}")

    if args.check or args.check_ref:
        return 1

    MANIFEST.write_text(updated, encoding="utf-8")
    print(f"Updated {MANIFEST.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
