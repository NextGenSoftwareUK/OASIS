#!/usr/bin/env python3
"""Choose the provider jobs of ci-cd.yml for this run.

A pull request runs the backends whose provider projects (and the providers those reference) it changes, plus the
representative backend when shared code changes. Every other event runs all of them.

Usage (in a checkout of the pull-request merge commit): python3 Scripts/CI/provider_plan.py <event-name>
Prints two GITHUB_OUTPUT lines: backends=<matrix JSON> and native=<names of the *-native-cql workflows to call>.
"""
import json
import pathlib
import re
import subprocess
import sys

import yaml

NATIVE = ["qdrant", "weaviate", "redis", "valkey", "dragonfly", "keydb", "couchdb", "opensearch", "surrealdb", "arango",
          "questdb"]
REPRESENTATIVE = ["MongoDB"]
# Code that every provider is built on, and the files that decide what runs.
SHARED = ("OASIS Architecture/", "ONODE/", "Providers/Shared/", "HoloNET-ORM", "Docker/oasis-dependency-versions.env",
          "Directory.Build.", "global.json", "Scripts/CI/provider_", ".github/workflows/ci-cd.yml")
REFERENCE = re.compile(r'<ProjectReference\s+Include="([^"]+)"')
NAME = re.compile(r"NextGenSoftware\.OASIS\.API\.Providers\.(\w+?OASIS)\b")


def provider_folders(project_folder, root):
    """The provider project folders a test project is built from (shared and Core code are handled separately)."""
    seen, pending = set(), sorted((root / project_folder).glob("*.csproj"))
    if not pending:
        raise SystemExit(f"no project in {project_folder}")
    while pending:
        project = pending.pop().resolve()
        if project in seen or not project.is_file():
            continue
        seen.add(project)
        for include in REFERENCE.findall(project.read_text(encoding="utf-8-sig")):
            target = project.parent / include.replace("\\", "/")
            if NAME.search(target.name):
                pending.append(target)
    folders = {p.parent.relative_to(root).as_posix() + "/" for p in seen}
    return {f for f in folders if f.startswith("Providers/") and not f.startswith("Providers/Shared/")}


def plan(event, changed, backends, root):
    if event != "pull_request":
        return backends, NATIVE
    changed_names = {m.group(1).lower() for path in changed for m in [NAME.search(path)] if m}
    shared = any(path.startswith(SHARED) for path in changed)
    chosen = [b for b in backends
              if (shared and b["name"] in REPRESENTATIVE)
              or any(path.startswith(tuple(provider_folders(b["project"], root))) for path in changed)]
    # A backend built on a changed provider (KeyDB on Redis, say) brings its own workflow with it.
    native = [n for n in NATIVE
              if f"{n}oasis" in changed_names or f"{n}dboasis" in changed_names
              or any(b["name"] not in REPRESENTATIVE and b["name"].lower().startswith(n) for b in chosen)
              or f".github/workflows/{n}-native-cql.yml" in changed]
    return chosen, native


def main(argv):
    root = pathlib.Path(__file__).resolve().parents[2]
    event = argv[1]
    changed = []
    if event == "pull_request":
        # The checkout is the merge commit, so its first parent is the base branch.
        changed = subprocess.check_output(["git", "-C", str(root), "diff", "--name-only", "--no-renames", "HEAD^1", "HEAD"],
                                          text=True, encoding="utf-8").splitlines()
    backends = yaml.safe_load((root / "Scripts/CI/provider_integration_backends.yml").read_text(encoding="utf-8"))
    chosen, native = plan(event, changed, backends, root)
    print("backends=" + json.dumps(chosen, separators=(",", ":")))
    print("native=" + json.dumps(native, separators=(",", ":")))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
