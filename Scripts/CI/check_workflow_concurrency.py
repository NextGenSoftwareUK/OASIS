#!/usr/bin/env python3
"""Fail when a push or pull-request workflow has no top-level concurrency group.

Usage: python3 Scripts/CI/check_workflow_concurrency.py [workflow-folder]
Add the missing groups with: python3 Scripts/CI/add_workflow_concurrency.py
"""
import pathlib
import sys

import yaml

TRIGGERS = {"push", "pull_request", "pull_request_target"}


def load(path):
    return yaml.safe_load(path.read_bytes().decode("utf-8-sig"))


def events(workflow):
    # PyYAML reads the bare key "on" as the boolean True.
    on = workflow.get(True, workflow.get("on"))
    if on is None:
        return set()
    return {on} if isinstance(on, str) else set(on)


def missing(folder):
    found = []
    for path in sorted(folder.glob("*.y*ml")):
        workflow = load(path)
        if not events(workflow) & TRIGGERS:
            continue
        concurrency = workflow.get("concurrency")
        group = concurrency.get("group") if isinstance(concurrency, dict) else concurrency
        if not group:
            found.append(path)
    return found


def main(argv):
    folder = pathlib.Path(argv[1] if len(argv) > 1 else ".github/workflows")
    if not folder.is_dir():
        print(f"::error::{folder} is not a folder")
        return 2
    found = missing(folder)
    for path in found:
        print(f"::error file={path.as_posix()}::push/PR workflow without a concurrency group. "
              "Run python3 Scripts/CI/add_workflow_concurrency.py")
    print(f"{len(found)} push/PR workflow(s) without a concurrency group")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
