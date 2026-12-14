"""The coverage workflow's project list: which test projects are measured, in which parallel shard, with which filter.

Usage:
  coverage_shards.py validate [--config C] [--repo R]   fail when the shard file and the repository disagree
  coverage_shards.py matrix   [--config C]              print the GitHub Actions matrix (one entry per shard)
  coverage_shards.py list SHARD [--config C]            print "<project>\t<test filter>" for each project in a shard

Scripts/CI/coverage-shards.json is the only place the measured projects are listed. validate fails when
  - a project matched by "measured" (for example every Providers/**/*.UnitTests.csproj) is in no shard and not excluded
    with a reason, so a new test project cannot be forgotten;
  - a project is listed twice, a listed path does not exist, or an exclusion is also listed in a shard;
  - a shard is empty or holds more than "max_projects_per_shard" projects (each shard must stay well under the runner
    time limit);
  - a filter override drops the default exclusion (NativeEngineFixture tests never run in this offline run);
  - a project whose sources use the owned replica-set Mongo or the CockroachDB engine is in a shard that does not start
    that engine.
Paths inside a git submodule that is not checked out (the plan job checks out without submodules) are not checked for
existence here; the shard job fails on a missing project instead.
"""
import argparse
import fnmatch
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_CONFIG = os.path.join(HERE, 'coverage-shards.json')
DEFAULT_REPO = os.path.normpath(os.path.join(HERE, '..', '..'))
SERVICES = ('mongo', 'cockroach')
# What a test source must contain to need each engine the shard job can start: the owned replica-set Mongo
# (127.0.0.1:27029, also published on 27017) and the CockroachDB engine.
MARKERS = {
    'mongo': re.compile(r'27029|127\.0\.0\.1:27017|localhost:27017|SUBSCRIPTION_TEST_MONGODB_URI|'
                        r'OASIS_COORDINATOR_TEST_MONGODB_URI|oasisRecoveryRs'),
    'cockroach': re.compile(r'OASIS_COCKROACH_TEST_CONNECTION'),
}
COMPILE_INCLUDE = re.compile(r'<Compile\s+Include="([^"]+)"')
SKIP_DIRS = {'bin', 'obj', 'node_modules', '.git', 'TestResults'}


def load(config_path):
    with open(config_path, encoding='utf-8') as f:
        return json.load(f)


def submodules(repo):
    path = os.path.join(repo, '.gitmodules')
    if not os.path.exists(path):
        return []
    with open(path, encoding='utf-8') as f:
        return [line.split('=', 1)[1].strip() for line in f if line.strip().startswith('path')]


def in_missing_submodule(repo, project, modules):
    """True when the project sits in a submodule whose working tree is not checked out."""
    for module in modules:
        if project.startswith(module + '/'):
            root = os.path.join(repo, module)
            return not os.path.isdir(root) or not os.listdir(root)
    return False


def walk(root):
    for directory, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in SKIP_DIRS]
        yield directory, files


def discover(repo, patterns, modules):
    """Every csproj under the repository (outside submodules) that matches one of the patterns, as a / path."""
    found = []
    for directory, files in walk(repo):
        rel_dir = os.path.relpath(directory, repo).replace(os.sep, '/')
        if rel_dir == '.':
            rel_dir = ''
        if any(rel_dir == m or rel_dir.startswith(m + '/') for m in modules):
            continue
        for name in files:
            if not name.endswith('.csproj'):
                continue
            rel = (rel_dir + '/' if rel_dir else '') + name
            if any(fnmatch.fnmatchcase(rel, pattern) for pattern in patterns):
                found.append(rel)
    return sorted(found)


def sources(repo, project):
    """The C# files a test project compiles: its own folder plus files it links with <Compile Include>."""
    project_path = os.path.join(repo, project)
    project_dir = os.path.dirname(project_path)
    files = []
    for directory, names in walk(project_dir):
        files.extend(os.path.join(directory, n) for n in names if n.endswith('.cs'))
    with open(project_path, encoding='utf-8-sig') as f:
        for include in COMPILE_INCLUDE.findall(f.read()):
            linked = os.path.normpath(os.path.join(project_dir, include.replace('\\', '/')))
            if '*' not in linked and os.path.isfile(linked):
                files.append(linked)
    return files


def needed_services(repo, project):
    needed = set()
    for path in sources(repo, project):
        with open(path, encoding='utf-8', errors='replace') as f:
            text = f.read()
        needed.update(name for name, marker in MARKERS.items() if marker.search(text))
    return needed


def filter_for(config, project):
    return config.get('filters', {}).get(project, config['default_filter'])


def validate(config, repo):
    errors = []
    modules = submodules(repo)
    limit = config.get('max_projects_per_shard')
    owner = {}
    for shard, spec in config['shards'].items():
        projects = spec.get('projects', [])
        if not projects:
            errors.append(f'shard {shard} has no projects')
        if limit and len(projects) > limit:
            errors.append(f'shard {shard} has {len(projects)} projects, more than max_projects_per_shard {limit}')
        for key in spec:
            if key not in ('projects', 'web4_controller') + SERVICES:
                errors.append(f'shard {shard} has unknown setting {key}')
        for project in projects:
            if project in owner:
                errors.append(f'{project} is listed in both {owner[project]} and {shard}')
                continue
            owner[project] = shard
            if not os.path.isfile(os.path.join(repo, project)):
                if not in_missing_submodule(repo, project, modules):
                    errors.append(f'{project} (shard {shard}) does not exist')
                continue
            for service in sorted(needed_services(repo, project)):
                if not spec.get(service):
                    errors.append(f'{project} uses {service} but shard {shard} does not start it')
    excluded = config.get('excluded', {})
    for project, reason in excluded.items():
        if not str(reason).strip():
            errors.append(f'excluded {project} has no reason')
        if project in owner:
            errors.append(f'{project} is excluded but also listed in shard {owner[project]}')
        if not os.path.isfile(os.path.join(repo, project)) and not in_missing_submodule(repo, project, modules):
            errors.append(f'excluded {project} does not exist')
    for project in discover(repo, config['measured'], modules):
        if project not in owner and project not in excluded:
            errors.append(f'{project} is not measured: add it to a shard in coverage-shards.json (or exclude it with '
                          f'a reason)')
    default = config['default_filter']
    for project, expression in config.get('filters', {}).items():
        if project not in owner:
            errors.append(f'filter for {project}, which is in no shard')
        if default not in expression.split('&'):
            errors.append(f'filter for {project} drops the default exclusion {default}')
    return errors


def matrix(config):
    return {'include': [{'shard': name, 'projects': len(spec['projects']),
                         'web4_controller': bool(spec.get('web4_controller')),
                         **{service: bool(spec.get(service)) for service in SERVICES}}
                        for name, spec in config['shards'].items()]}


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument('command', choices=('validate', 'matrix', 'list'))
    parser.add_argument('shard', nargs='?')
    parser.add_argument('--config', default=DEFAULT_CONFIG)
    parser.add_argument('--repo', default=DEFAULT_REPO)
    args = parser.parse_args(argv[1:])
    config = load(args.config)
    if args.command == 'validate':
        errors = validate(config, args.repo)
        for error in errors:
            print('COVERAGE SHARDS: ' + error)
        if not errors:
            total = sum(len(spec['projects']) for spec in config['shards'].values())
            print(f'coverage-shards.json: {total} projects in {len(config["shards"])} shards, every measured project '
                  f'listed once.')
        return 1 if errors else 0
    if args.command == 'matrix':
        print(json.dumps(matrix(config), separators=(',', ':')))
        return 0
    if args.shard not in config['shards']:
        print(f'unknown shard {args.shard}')
        return 2
    for project in config['shards'][args.shard]['projects']:
        print(f'{project}\t{filter_for(config, project)}')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
