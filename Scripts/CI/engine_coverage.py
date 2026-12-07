"""Coverage from real-engine test jobs, counted by the coverage gate only when it was measured on the same source.

A passing engine job calls `stamp`, which turns its Cobertura report into a small JSON report per assembly. The report is
uploaded as an artifact named after the assembly and the hash of its source (the provider project, every project it
references including shared Core, and the pinned companion repositories). The gate computes that hash for the code it is
gating and looks for that exact name, so a report measured on other source is never found and nothing is reused.

Usage: engine_coverage.py stamp --assembly NAME --tests TEST.csproj --results DIR --out DIR
"""
import argparse
import hashlib
import io
import json
import os
import re
import subprocess
import sys
import zipfile

from coverage_summary import merge

PINS = 'Docker/oasis-dependency-versions.env'
EXTERNAL_PINS = ('LIBRARIES_COMMIT=', 'HOLOCHAIN_COMMIT=')
REFERENCE = re.compile(r'<ProjectReference\s+Include="([^"]+)"')


def tracked(root):
    """Returns {path: (mode, sha)} for everything in the index; a submodule is one entry with mode 160000."""
    out = subprocess.run(['git', '-C', root, 'ls-files', '-s', '-z'], check=True, capture_output=True).stdout
    files = {}
    for entry in out.decode('utf-8').split('\0'):
        if entry:
            meta, path = entry.split('\t', 1)
            mode, sha, _ = meta.split(' ')
            files[path] = (mode, sha)
    return files


def relative(root, path):
    """Repository-relative path with forward slashes, or None when the path is outside the repository."""
    rel = os.path.relpath(os.path.realpath(path), os.path.realpath(root)).replace(os.sep, '/')
    return None if rel == '..' or rel.startswith('../') else rel


def closure(root, project):
    """The project and every project inside the repository that it references, directly or not."""
    seen, queue = [], [project]
    while queue:
        current = queue.pop()
        if current in seen:
            continue
        path = os.path.join(root, current)
        if not os.path.isfile(path):
            raise SystemExit(f'Project not found (are submodules checked out?): {current}')
        seen.append(current)
        with open(path, encoding='utf-8-sig') as f:
            text = f.read()
        for include in REFERENCE.findall(text):
            target = relative(root, os.path.join(os.path.dirname(path), include.replace('\\', '/')))
            if target is not None:
                queue.append(target)
    return sorted(seen)


def source_hash(root, projects, files):
    submodules = [path for path, (mode, _) in files.items() if mode == '160000']
    entries = set()
    for project in projects:
        folder = os.path.dirname(project)
        owner = next((s for s in submodules if folder == s or folder.startswith(s + '/')), None)
        if owner:
            entries.add(f'{owner} {files[owner][1]}')
        else:
            entries.update(f'{path} {sha}' for path, (_, sha) in files.items() if path.startswith(folder + '/'))
    with open(os.path.join(root, PINS), encoding='utf-8-sig') as f:
        entries.update(line.strip() for line in f if line.startswith(EXTERNAL_PINS))
    return hashlib.sha256('\n'.join(sorted(entries)).encode('utf-8')).hexdigest()


def project_of(assembly, files):
    found = [path for path in files if path.rsplit('/', 1)[-1] == assembly + '.csproj' and not path.startswith('Archived/')]
    if len(found) != 1:
        raise SystemExit(f'Expected one project called {assembly}, found {found}')
    return found[0]


def hashes(root, assembly, test_project, files):
    """(hash of the code under test, hash of the test project and everything it builds)."""
    return (source_hash(root, closure(root, project_of(assembly, files)), files),
            source_hash(root, closure(root, test_project), files))


def artifact_name(assembly, source):
    return f'engine-coverage-{assembly}-{source[:24]}'


def relative_lines(root, lines):
    """Re-keys merged lines by repository-relative file, so reports from different checkouts merge line by line."""
    result = {}
    for (filename, number), entry in lines.items():
        rel = relative(root, filename)
        if rel is not None:
            result[(rel, number)] = list(entry)
    return result


def add_lines(into, lines):
    for key, (hit, covered, total) in lines.items():
        entry = into.setdefault(key, [False, 0, 0])
        entry[0] = entry[0] or hit
        entry[1] = max(entry[1], covered)
        entry[2] = max(entry[2], total)


def stamp(root, assembly, test_project, reports, files):
    lines = relative_lines(root, merge(reports).get(assembly, {}))
    if not any(entry[0] for entry in lines.values()):
        raise SystemExit(f'The engine tests covered no line of {assembly}; refusing to publish a report.')
    source, tests = hashes(root, assembly, test_project, files)
    return {'assembly': assembly, 'source': source, 'test_project': test_project, 'tests': tests,
            'lines': [[f, n, *entry] for (f, n), entry in sorted(lines.items())]}


def valid_lines(root, assembly, report, files):
    """The report's lines when it was measured on the current source and tests, otherwise None."""
    if report.get('assembly') != assembly or not files.get(report.get('test_project')):
        return None
    source, tests = hashes(root, assembly, report['test_project'], files)
    if report.get('source') != source or report.get('tests') != tests:
        return None
    return {(f, n): [hit, covered, total] for f, n, hit, covered, total in report['lines']}


def gh_api(path):
    return subprocess.run(['gh', 'api', path], check=True, capture_output=True).stdout


def download_reports(root, assembly, repository, files, api=gh_api):
    """Every report published by this repository for the current source of the assembly (newest first, at most five)."""
    name = artifact_name(assembly, source_hash(root, closure(root, project_of(assembly, files)), files))
    listing = json.loads(api(f'repos/{repository}/actions/artifacts?name={name}&per_page=20'))
    reports = []
    for artifact in listing.get('artifacts', []):
        run = artifact.get('workflow_run') or {}
        # A fork's run can upload an artifact of any name, so only runs of this repository's own branches count.
        if artifact.get('expired') or run.get('repository_id') is None or run.get('head_repository_id') != run.get('repository_id'):
            continue
        with zipfile.ZipFile(io.BytesIO(api(f'repos/{repository}/actions/artifacts/{artifact["id"]}/zip'))) as archive:
            reports.extend(json.loads(archive.read(n)) for n in archive.namelist() if n.endswith('.json'))
        if len(reports) >= 5:
            break
    return reports


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument('command', choices=['stamp'])
    parser.add_argument('--assembly', required=True, action='append')
    parser.add_argument('--tests', required=True)
    parser.add_argument('--results', required=True)
    parser.add_argument('--out', required=True)
    args = parser.parse_args(argv[1:])
    root = subprocess.run(['git', 'rev-parse', '--show-toplevel'], check=True, capture_output=True, text=True).stdout.strip()
    reports = [os.path.join(d, n) for d, _, names in os.walk(args.results) for n in names if n == 'coverage.cobertura.xml']
    if not reports:
        raise SystemExit(f'No coverage.cobertura.xml under {args.results}: coverage was not collected.')
    files = tracked(root)
    test_project = relative(root, args.tests)
    os.makedirs(args.out, exist_ok=True)
    for assembly in args.assembly:
        report = stamp(root, assembly, test_project, reports, files)
        with open(os.path.join(args.out, assembly + '.json'), 'w', encoding='utf-8') as f:
            json.dump(report, f, separators=(',', ':'))
        print(f'{artifact_name(assembly, report["source"])}: {sum(1 for l in report["lines"] if l[2])}/{len(report["lines"])} lines')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
