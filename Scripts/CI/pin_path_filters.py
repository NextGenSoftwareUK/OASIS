#!/usr/bin/env python3
"""Keeps a dependency pin change from starting every provider workflow.

Every build reads Docker/oasis-dependency-versions.env and compiles Core, so a workflow that lists either in its push or
pull_request paths starts on every pin bump. Only the workflows in PRIORITY may. The others run when their own code,
tests or workflow file change, and pin-full-run.yml starts them on the night after a shared pin changed.

  python3 Scripts/CI/pin_path_filters.py           # check (CI)
  python3 Scripts/CI/pin_path_filters.py --apply   # remove the shared paths and list the trimmed workflows
"""
import pathlib
import re
import sys

import yaml

ROOT = pathlib.Path(__file__).resolve().parents[2]
WORKFLOWS = ROOT / '.github' / 'workflows'
FULL_RUN_LIST = ROOT / 'Scripts' / 'CI' / 'pin-full-run.txt'
ENV = 'Docker/oasis-dependency-versions.env'
CORE = 'OASIS Architecture/NextGenSoftware.OASIS.API.Core'
SHARED = {ENV, CORE, CORE + '/**'}

# Main CI and coverage have no path list for these, so they run on every change already.
PRIORITY = {
    'edge-runtime-validation',        # compiles Core for the edge
    'holo-unity-portable-compiler',   # compiles Core for Unity
    'hyperdrive-contract-validation',
    'qualify-railway-pinned-checkouts',  # tests the pins themselves
    'sandbox-contract-native-data',
    'signup-mongo-web4',              # priority provider: MongoDB
    'mongo-postal-native-import',     # priority provider: MongoDB
    'sqlite-chinook-native-import',   # priority provider: SQLite
    'web4-place-transport-schema',
    'web7-integration',
    'mongodb-native-storage',         # priority provider: MongoDB
    'neo4j-native-storage',           # priority provider: Neo4j
    'local-stores-native-storage',    # priority provider: SQLite
    'publish-mcp',                    # release pipeline, needs a version: never started by the nightly run
}

LINE = re.compile(r'^\s*-\s*([\'"]?)(?P<path>.+?)\1\s*(#.*)?$')


def triggers(text):
    document = yaml.safe_load(text)
    on = document.get(True, document.get('on'))
    return on if isinstance(on, dict) else {}


def shared_paths(text):
    on = triggers(text)
    return sorted({p for event in ('push', 'pull_request') for p in ((on.get(event) or {}).get('paths') or []) if p in SHARED})


def trim(text):
    """Removes the shared paths from the on: block only, and makes sure the workflow can be started by hand."""
    out, in_on = [], False
    for line in text.splitlines(keepends=True):
        if re.match(r'^(on|"on"|\'on\'):', line):
            in_on = True
        elif in_on and re.match(r'^[A-Za-z_]', line):
            in_on = False
        match = LINE.match(line.rstrip('\r\n')) if in_on else None
        if match and match.group('path') in SHARED:
            continue
        out.append(line)
    result = ''.join(out)
    if 'workflow_dispatch' not in triggers(result):
        newline = '\r\n' if '\r\n' in result else '\n'
        result = re.sub(r'^(on:[ \t]*\r?\n)', lambda m: m.group(1) + '  workflow_dispatch:' + newline, result, count=1, flags=re.M)
    return result


def main():
    apply = '--apply' in sys.argv[1:]
    listed = set(FULL_RUN_LIST.read_text(encoding='utf-8').split()) if FULL_RUN_LIST.exists() else set()
    problems = []
    for path in sorted(WORKFLOWS.glob('*.yml')):
        text = path.read_bytes().decode('utf-8')
        if path.stem in PRIORITY or not shared_paths(text):
            continue
        if not apply:
            problems.append(f'{path.name}: paths list {", ".join(shared_paths(text))}')
            continue
        new = trim(text)
        if shared_paths(new) or 'workflow_dispatch' not in triggers(new):
            problems.append(f'{path.name}: could not be rewritten')
            continue
        path.write_bytes(new.encode('utf-8'))
        listed.add(path.stem)
    if apply:
        FULL_RUN_LIST.write_bytes(('\n'.join(sorted(listed)) + '\n').encode('utf-8'))
    for name in sorted(listed):
        workflow = WORKFLOWS / f'{name}.yml'
        if not workflow.exists() or 'workflow_dispatch' not in triggers(workflow.read_text(encoding='utf-8')):
            problems.append(f'{FULL_RUN_LIST.name}: {name} is missing or cannot be started by hand')
    for problem in problems:
        print(problem)
    if problems:
        print('A dependency pin change must not start these. Run: python3 Scripts/CI/pin_path_filters.py --apply')
        return 1
    print(f'OK: only the priority workflows watch the shared pins; {len(listed)} run on the nightly full run.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
