#!/usr/bin/env python3
"""Says which native CQL restart jobs of the CI pipeline a change can affect.

  changed_native_cql.py <base-sha> <head-sha>    prints selected=["redis",...] for $GITHUB_OUTPUT

A provider is selected when the change touches it, a project it references (followed through ProjectReference), its
workflow or its test host scripts. Core, the dependency pins, the build settings and the pipeline select every one, and
so does anything that cannot be compared: a skipped job must only ever mean "nothing it uses changed".
"""
import json
import pathlib
import posixpath
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
PROVIDERS = {
    'qdrant': 'Qdrant', 'weaviate': 'Weaviate', 'redis': 'Redis', 'valkey': 'ValKey', 'dragonfly': 'Dragonfly',
    'keydb': 'KeyDB', 'couchdb': 'CouchDB', 'opensearch': 'OpenSearch', 'surrealdb': 'SurrealDB', 'arango': 'ArangoDB',
    'questdb': 'QuestDB',
}
EVERYTHING = re.compile(
    r'^(OASIS Architecture/NextGenSoftware\.OASIS\.API\.Core(/|$)|Docker/oasis-dependency-versions\.env$|'
    r'Directory\.|global\.json$|nuget\.config$|\.github/workflows/ci-cd\.yml$|Providers/Shared/|'
    r'Scripts/CI/changed_native_cql\.py$)', re.I)


def project_directories(marker):
    """Directories of the provider's projects and of everything they reference inside this repository."""
    pending = [p for p in ROOT.glob(f'Providers/**/*.{marker}OASIS*.csproj')]
    seen = set()
    while pending:
        project = pending.pop().resolve()
        if project in seen or not project.is_file():
            continue
        seen.add(project)
        for reference in re.findall(r'<ProjectReference\s+Include="([^"]+)"', project.read_text(encoding='utf-8-sig')):
            target = project.parent / reference.replace('\\', '/')
            pending.append(target)
    return {posixpath.normpath(p.parent.relative_to(ROOT).as_posix()) for p in seen if p.is_relative_to(ROOT)}


def selected(changed):
    if any(EVERYTHING.match(path) for path in changed):
        return sorted(PROVIDERS)
    result = []
    for name, marker in PROVIDERS.items():
        directories = tuple(d + '/' for d in project_directories(marker))
        own = re.compile(rf'(\.github/workflows/{name}-native-cql\.yml$|Scripts/TestHosts/.*({name}|vector-mongo))', re.I)
        if any(own.search(path) or path.startswith(directories) for path in changed):
            result.append(name)
    return sorted(result)


def main():
    base, head = (sys.argv[1:3] + ['', ''])[:2]
    try:
        if not re.fullmatch(r'[0-9a-f]{40}', base) or set(base) == {'0'}:
            raise ValueError('no base commit')
        changed = subprocess.run(['git', 'diff', '--name-only', '--no-renames', f'{base}...{head}'], cwd=ROOT, check=True,
                                 capture_output=True, text=True, encoding='utf-8').stdout.splitlines()
        chosen = selected(changed)
    except (ValueError, subprocess.CalledProcessError) as error:
        print(f'Cannot compare ({error}): selecting every provider.', file=sys.stderr)
        chosen = sorted(PROVIDERS)
    print(f'selected={json.dumps(chosen)}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
