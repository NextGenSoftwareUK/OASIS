#!/usr/bin/env python3
"""Fail when a test tagged RequiresSetting is not run by any workflow.

Provider unit tests tagged RequiresSetting (MSTest [TestCategory("RequiresSetting")] or xUnit
[Trait("Category", "RequiresSetting")]) are left out of a plain run by Providers/unit-tests.runsettings.
A workflow that provides their setting must pass -p:RunRequiresSetting=true (or /p:) to its dotnet test step
and must name the test's provider project, class or method. Tests that cannot run in a workflow are listed
with a reason in Scripts/requires_setting_manual_only.txt (one "Class.Method  reason" per line).
"""
import pathlib, re, sys

root = pathlib.Path(__file__).resolve().parent.parent
tag = re.compile(r'\[(?:TestCategory\("RequiresSetting"\)|Trait\("Category",\s*"RequiresSetting"\))\]')
method = re.compile(r'(?:public|internal)\s+(?:async\s+)?(?:static\s+)?(?:Task|void)\s+(\w+)\s*\(')
klass = re.compile(r'\bclass\s+(\w+)')

manual = {}
mf = root / 'Scripts' / 'requires_setting_manual_only.txt'
if mf.exists():
    for line in mf.read_text(encoding='utf-8').splitlines():
        if line.strip() and not line.startswith('#'):
            key, _, reason = line.strip().partition(' ')
            if not reason.strip():
                sys.exit(f'{key}: manual-only entries need a reason')
            manual[key] = reason.strip()

workflows = {}
for f in (root / '.github' / 'workflows').glob('*.yml'):
    text = f.read_text(encoding='utf-8', errors='replace')
    if re.search(r'[-/]p:RunRequiresSetting=true', text):
        workflows[f.name] = text

tests = []
for f in root.glob('Providers/**/*.cs'):
    parts = set(f.parts)
    if 'obj' in parts or 'bin' in parts or 'node_modules' in parts:
        continue
    text = f.read_text(encoding='utf-8-sig', errors='replace')
    if 'RequiresSetting' not in text:
        continue
    cls = None
    pending = False
    for line in text.splitlines():
        m = klass.search(line)
        if m and 'class' in line and not line.strip().startswith('//'):
            cls = m.group(1)
        if tag.search(line):
            pending = True
        m = method.search(line)
        if m and pending:
            pending = False
            project = next((p for p in f.parts if p.endswith('.UnitTests')), '')
            tests.append((cls or '?', m.group(1), project, f.relative_to(root).as_posix()))

errors = []
for cls, name, project, path in tests:
    if f'{cls}.{name}' in manual:
        continue
    short = re.sub(r'^NextGenSoftware\.OASIS\.API\.Providers\.|OASIS\.UnitTests$|\.UnitTests$', '', project)
    needles = [project, cls, name, f'project: {short}', f'{short}OASIS.UnitTests']
    covered = [w for w, text in workflows.items() if any(n and n in text for n in needles)]
    if not covered:
        errors.append(f'{cls}.{name} ({path}) is tagged RequiresSetting but no workflow with -p:RunRequiresSetting=true names it')
print(f'{len(tests)} RequiresSetting tests, {len(manual)} manual-only, {len(errors)} not run by any workflow')
for e in errors:
    print('ERROR:', e)
sys.exit(1 if errors else 0)
