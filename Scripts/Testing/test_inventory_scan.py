"""Inventory of unit, integration and harness test projects per component, across the parent repo and its submodules."""
import subprocess, re, sys, collections, json
import os
WT = sys.argv[1]; MODS = sys.argv[2]
MAP = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'test-project-map.json'), encoding='utf-8'))
def git(*a, cwd=WT, gd=None):
    cmd = ['git'] + (['--git-dir', gd] if gd else []) + list(a)
    return subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, encoding='utf-8', errors='replace').stdout
trees = [('', None, 'HEAD')]
for line in git('submodule', 'status').splitlines():
    sha, path = line[1:41], line[42:].split(' (')[0]
    trees.append((path + '/', MODS + '/' + path, sha))
TEST_KIND = [('unit', re.compile(r'\.(UnitTests?|Tests?|Test\.Unit|Specs)$', re.I)),
             ('integration', re.compile(r'\.(IntegrationTests?|Integration\.Tests|E2E\.?Tests|EndToEndTests)$', re.I)),
             ('harness', re.compile(r'\.(TestHarness|TestHarnesses|Harness)$', re.I))]
TESTATTR = re.compile(r'\[(Fact|Theory|Test|TestMethod|TestCase|DataTestMethod)\b')
projects = []
for prefix, gd, rev in trees:
    files = git('ls-tree', '-r', '--name-only', rev, gd=gd).splitlines()
    for f in files:
        if not f.endswith('.csproj'): continue
        name = f.rsplit('/', 1)[-1][:-7]
        folder = f.rsplit('/', 1)[0] if '/' in f else ''
        kind = next((k for k, rx in TEST_KIND if rx.search(name)), MAP.get('_kinds', {}).get(name))
        projects.append(dict(path=prefix + f, name=name, kind=kind, tree=(prefix, gd, rev), folder=folder))
# count test attributes per test project folder
def count_tests(p):
    prefix, gd, rev = p['tree']
    out = git('grep', '-c', '-E', r'\[(Fact|Theory|Test|TestMethod|TestCase|DataTestMethod)\b', rev, '--', p['folder'] + '/*.cs', gd=gd)
    return sum(int(l.rsplit(':', 1)[1]) for l in out.splitlines() if ':' in l)
EXCLUDE = re.compile(r'(^|/)(Archived|archive|Obsolete|Samples?|Examples?|Templates?|TemplateFiles|Legacy|bin|obj|node_modules|Tests|TestProjects|TestHosts|TestSupport|Benchmarks?)(/|$)|\.Template|(TestSupport|Fixtures?|Benchmarks?|TestCommon|Testing)$', re.I)
comps = [p for p in projects if p['kind'] is None and not EXCLUDE.search(p['path'])]
tests = [p for p in projects if p['kind']]
by = collections.defaultdict(list)
for t in tests:
    base = t['name']
    for _, rx in TEST_KIND: base = rx.sub('', base)
    by[base.lower()].append(t)
rows = []
for c in comps:
    found = {k: [t for t in by.get(c['name'].lower(), []) if t['kind'] == k] for k, _ in TEST_KIND}
    mapped = MAP.get(c['name'], {})
    for k, _ in TEST_KIND:
        for tn in mapped.get(k, []):
            found[k] += [t for t in tests if t['name'] == tn and t['kind'] == k and t not in found[k]]
    rows.append(dict(project=c['name'], path=c['path'], **{k: bool(v) for k, v in found.items()},
                     tests={k: sum(count_tests(t) for t in v) for k, v in found.items()}))
json.dump(rows, open(sys.argv[3], 'w'), indent=1)
orphan = [t['path'] for t in tests if not any(r['project'].lower() == (lambda b: b)(re.sub(r'\.(UnitTests?|Tests?|IntegrationTests?|TestHarness|Harness)$','',t['name'],flags=re.I)).lower() for r in rows)]
print(len(projects), 'csproj;', len(comps), 'components;', len(tests), 'test projects;', len(orphan), 'test projects not matched to a component')
for k, _ in TEST_KIND: print(k, sum(r[k] for r in rows), '/', len(rows))
