#!/usr/bin/env python3
"""Add a concurrency group to every push or pull-request workflow that has none.

Only superseded runs on pull requests and on work branches are cancelled. Runs on
Development, master, main, release branches and tags get a group of their own, so
they are neither cancelled nor dropped from the queue (GitHub drops an older
*pending* run of a group even when cancel-in-progress is false). The same applies
to release, publish, deploy and migration workflows, and to gitleaks, which scans
only the commits of its own push.

Usage: python3 Scripts/CI/add_workflow_concurrency.py [workflow-folder]
"""
import pathlib
import re
import sys

import yaml

from check_workflow_concurrency import events, load, missing

NEVER_CANCEL = re.compile(r"release|publish|deploy|migrat|gitleaks", re.I)


def block(path, workflow, newline):
    stem = path.stem
    lines = ["concurrency:"]
    if NEVER_CANCEL.search(path.name):
        lines += ["  # Never cancelled: every run has its own group.",
                  f"  group: {stem}-${{{{ github.run_id }}}}",
                  "  cancel-in-progress: false"]
    else:
        condition = ("(github.event_name == 'pull_request' || github.event_name == 'push')"
                     " && github.ref != 'refs/heads/Development' && github.ref != 'refs/heads/master'"
                     " && github.ref != 'refs/heads/main' && !startsWith(github.ref, 'refs/heads/release/')"
                     " && !startsWith(github.ref, 'refs/tags/')")
        if "workflow_call" in events(workflow):
            # In a called workflow github.* describes the caller. A call must not share a group
            # with a direct run of this file for the same push.
            condition += f" && contains(github.workflow_ref, '/{path.name}@')"
        lines += ["  # Only superseded pull-request and work-branch runs are cancelled.",
                  f"  group: {stem}-${{{{ ({condition}) && github.ref || github.run_id }}}}",
                  f"  cancel-in-progress: ${{{{ {condition} }}}}"]
    return (newline.join(lines) + newline + newline).encode("utf-8")


def add(path):
    raw = path.read_bytes()
    newline = "\r\n" if b"\r\n" in raw else "\n"
    workflow = load(path)
    if "concurrency" in workflow:
        raise SystemExit(f"{path}: has a concurrency entry without a group; fix it by hand")
    jobs = re.search(rb"^jobs:", raw, re.M)
    if not jobs:
        raise SystemExit(f"{path}: no top-level jobs: line")
    updated = raw[:jobs.start()] + block(path, workflow, newline) + raw[jobs.start():]
    # The edit must parse and must change nothing but the new key.
    parsed = yaml.safe_load(updated.decode("utf-8-sig"))
    parsed.pop("concurrency")
    if parsed != workflow:
        raise SystemExit(f"{path}: the edit changed more than the concurrency key")
    path.write_bytes(updated)


def main(argv):
    folder = pathlib.Path(argv[1] if len(argv) > 1 else ".github/workflows")
    found = missing(folder)
    for path in found:
        add(path)
    print(f"added a concurrency group to {len(found)} workflow(s)")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
