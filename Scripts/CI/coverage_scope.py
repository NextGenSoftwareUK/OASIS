"""Choose what the coverage run measures.

Usage: coverage_scope.py --all | --changed <file of changed paths>

The test projects come from coverage-test-projects.txt. For a pull request:
- touched projects are those owning a changed file (by folder, linked file, or a changed submodule that holds them);
- the test projects run are those that reference a touched project, directly or indirectly;
- the assemblies compared with the baseline are the touched ones and everything that depends on them. Every test project
  referencing one of those also references a touched project, so each compared assembly is measured completely.
A change to the coverage workflow or scripts, or to a solution-wide build file, measures everything.

Writes `projects` and `gate` to GITHUB_OUTPUT (an empty gate means compare everything).
"""
import fnmatch
import os
import pathlib
import re
import sys
import xml.etree.ElementTree as ET

HERE = 'Scripts/CI/'
FULL = ('.github/workflows/coverage.yml', HERE + 'coverage*', 'Directory.Build.*', 'Directory.Packages.props',
        'global.json', 'nuget.config', 'NuGet.config', 'NuGet.Config')


def load_projects(root):
    """{project path: (folder, referenced project paths, linked file patterns, assembly name)}, paths relative to root."""
    projects = {}
    for path in root.rglob('*.csproj'):
        relative = path.relative_to(root).as_posix()
        if '/bin/' in relative or '/obj/' in relative or 'node_modules/' in relative:
            continue
        folder = path.parent.relative_to(root).as_posix()
        references, links, name = [], [], path.stem
        for element in ET.parse(path).getroot().iter():
            tag = element.tag.rsplit('}', 1)[-1]
            if tag == 'AssemblyName' and element.text and '$(' not in element.text:
                name = element.text.strip()
            include = element.get('Include')
            if not include or '$(' in include:
                continue
            target = os.path.normpath(os.path.join(folder, include.replace('\\', '/'))).replace('\\', '/')
            if tag == 'ProjectReference':
                references.append(target)
            elif tag in ('Compile', 'Content', 'None', 'EmbeddedResource') and include.startswith('..'):
                links.append(target)
        projects[relative] = (folder, references, links, name)
    return projects


def closure(project, projects):
    seen, todo = set(), [project]
    while todo:
        current = todo.pop()
        if current in seen or current not in projects:
            continue
        seen.add(current)
        todo.extend(projects[current][1])
    return seen


def touched(changed, projects):
    found = set()
    for path in changed:
        # The deepest project folder holding the file owns it.
        owners = [(len(folder), name) for name, (folder, _, _, _) in projects.items()
                  if folder == '.' or path.startswith(folder + '/')]
        if owners:
            deepest = max(length for length, _ in owners)
            found.update(name for length, name in owners if length == deepest)
        # A changed submodule appears as its folder alone; a linked file belongs to whoever links it.
        found.update(name for name, (folder, _, links, _) in projects.items()
                     if folder == path or folder.startswith(path + '/') or any(fnmatch.fnmatch(path, l) for l in links))
    return found


def scope(changed, tests, projects):
    """Returns (test projects to run, assembly names to compare); names is None when everything is measured."""
    if any(fnmatch.fnmatch(path, pattern) for path in changed for pattern in FULL):
        return list(tests), None
    missing = [test for test in tests if test not in projects]
    if missing:
        raise SystemExit('Listed test projects that do not exist: ' + ', '.join(missing))
    hit = touched(changed, projects)
    run = [test for test in tests if closure(test, projects) & hit]
    names = sorted({projects[name][3] for name in projects if closure(name, projects) & hit})
    return run, names if run else []


def test_list(root):
    lines = (root / HERE / 'coverage-test-projects.txt').read_text(encoding='utf-8').splitlines()
    return [line.strip() for line in lines if line.strip() and not line.startswith('#')]


def output(name, lines):
    target = os.environ.get('GITHUB_OUTPUT')
    text = f'{name}<<END_OF_LIST\n' + ''.join(line + '\n' for line in lines) + 'END_OF_LIST\n'
    if target:
        with open(target, 'a', encoding='utf-8') as f:
            f.write(text)
    print(text, end='')


def main(argv):
    root = pathlib.Path(__file__).resolve().parents[2]
    tests = test_list(root)
    if argv[1:] == ['--all']:
        run, names = tests, None
    elif len(argv) == 3 and argv[1] == '--changed':
        changed = [line for line in pathlib.Path(argv[2]).read_text(encoding='utf-8').splitlines() if line]
        run, names = scope(changed, tests, load_projects(root))
    else:
        print(__doc__)
        return 2
    output('projects', run)
    output('gate', names or [])
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
