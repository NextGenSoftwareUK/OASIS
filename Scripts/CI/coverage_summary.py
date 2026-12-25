"""Merge coverlet Cobertura reports into a per-project coverage table and fail when coverage drops.

Usage: coverage_summary.py <reports glob root> <baseline json> <output dir> [--update-baseline]

Several test projects can cover the same assembly, so lines and branches are merged per assembly (a line counts as covered
when any report hit it). Writes coverage-summary.md and coverage-summary.json to the output directory. Exits 1 when any
assembly in the baseline now has lower line or branch coverage, or has disappeared from the reports, so a drop cannot pass
unnoticed. With --update-baseline the current figures are written to the baseline instead (run it after raising coverage).
"""
import glob
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

CONDITION = re.compile(r'\((\d+)/(\d+)\)')


def merge(report_paths):
    """Returns {assembly: {(file, line): [hit, branches_covered, branches_total]}}."""
    assemblies = {}
    for path in report_paths:
        root = ET.parse(path).getroot()
        # Coverlet writes filenames relative to the report's own common root, which differs with the set of assemblies a
        # test project loads, so they are joined to that root before reports are merged.
        sources = [source.text for source in root.iter('source') if source.text]
        for package in root.iter('package'):
            lines = assemblies.setdefault(package.get('name'), {})
            for cls in package.iter('class'):
                filename = cls.get('filename')
                if len(sources) == 1:
                    filename = os.path.normpath(os.path.join(sources[0], filename))
                for line in cls.iter('line'):
                    key = (filename, int(line.get('number')))
                    hit = int(line.get('hits', '0')) > 0
                    covered, total = 0, 0
                    if line.get('branch') == 'True':
                        match = CONDITION.search(line.get('condition-coverage', ''))
                        if match:
                            covered, total = int(match.group(1)), int(match.group(2))
                    entry = lines.setdefault(key, [False, 0, 0])
                    entry[0] = entry[0] or hit
                    entry[1] = max(entry[1], covered)
                    entry[2] = max(entry[2], total)
    return assemblies


def summarise(assemblies):
    summary = {}
    for name, lines in assemblies.items():
        valid = len(lines)
        covered = sum(1 for entry in lines.values() if entry[0])
        branches = sum(entry[2] for entry in lines.values())
        branches_covered = sum(entry[1] for entry in lines.values())
        summary[name] = {
            'lines': valid, 'lines_covered': covered,
            'line_rate': round(100.0 * covered / valid, 2) if valid else 100.0,
            'branches': branches, 'branches_covered': branches_covered,
            'branch_rate': round(100.0 * branches_covered / branches, 2) if branches else 100.0,
        }
    return summary


def drops(summary, baseline):
    """Lists every assembly whose line or branch rate is below its baseline, or that no longer reports."""
    found = []
    for name, base in sorted(baseline.items()):
        now = summary.get(name)
        if now is None:
            found.append(f'{name}: no coverage reported (baseline {base["line_rate"]}% lines)')
            continue
        for rate in ('line_rate', 'branch_rate'):
            if now[rate] < base[rate]:
                found.append(f'{name}: {rate.replace("_", " ")} {now[rate]}% < baseline {base[rate]}%')
    return found


def table(summary):
    lines = sum(s['lines'] for s in summary.values())
    covered = sum(s['lines_covered'] for s in summary.values())
    branches = sum(s['branches'] for s in summary.values())
    branches_covered = sum(s['branches_covered'] for s in summary.values())
    out = ['# Coverage by project', '',
           f'Total: lines {covered}/{lines} ({100.0 * covered / lines if lines else 100.0:.2f}%), '
           f'branches {branches_covered}/{branches} ({100.0 * branches_covered / branches if branches else 100.0:.2f}%).', '',
           '| Project | Lines | Line % | Branches | Branch % |', '|---|---|---|---|---|']
    for name, s in sorted(summary.items(), key=lambda kv: (kv[1]['line_rate'], kv[0])):
        out.append(f'| {name} | {s["lines_covered"]}/{s["lines"]} | {s["line_rate"]} | '
                   f'{s["branches_covered"]}/{s["branches"]} | {s["branch_rate"]} |')
    return '\n'.join(out) + '\n'


def main(argv):
    if len(argv) < 4:
        print(__doc__)
        return 2
    root, baseline_path, out_dir = argv[1:4]
    reports = sorted(glob.glob(os.path.join(root, '**', 'coverage.cobertura.xml'), recursive=True))
    if not reports:
        print(f'No coverage.cobertura.xml under {root}: coverage was not collected.')
        return 1
    summary = summarise(merge(reports))
    os.makedirs(out_dir, exist_ok=True)
    with open(os.path.join(out_dir, 'coverage-summary.json'), 'w', encoding='utf-8') as f:
        json.dump(summary, f, indent=1, sort_keys=True)
    markdown = table(summary)
    with open(os.path.join(out_dir, 'coverage-summary.md'), 'w', encoding='utf-8') as f:
        f.write(markdown)
    print(markdown)
    if '--update-baseline' in argv:
        with open(baseline_path, 'w', encoding='utf-8') as f:
            json.dump(summary, f, indent=1, sort_keys=True)
            f.write('\n')
        print(f'Baseline written to {baseline_path}.')
        return 0
    if not os.path.exists(baseline_path):
        # No baseline yet: nothing can be compared, so this fails. The measured figures are left in the output directory
        # as coverage-baseline.json, ready to be committed.
        with open(os.path.join(out_dir, 'coverage-baseline.json'), 'w', encoding='utf-8') as f:
            json.dump(summary, f, indent=1, sort_keys=True)
            f.write('\n')
        print(f'COVERAGE BASELINE MISSING: commit {baseline_path} from coverage-baseline.json in the coverage artifact.')
        return 1
    with open(baseline_path, encoding='utf-8') as f:
        baseline = json.load(f)
    # A pull request run measures only some assemblies completely (coverage_scope.py); only those are compared.
    only = [name for name in os.environ.get('COVERAGE_GATE_ONLY', '').split('\n') if name]
    if only:
        baseline = {name: value for name, value in baseline.items() if name in only}
        print('Compared with the baseline: ' + (', '.join(sorted(baseline)) or 'no assembly in it'))
    found = drops(summary, baseline)
    for line in found:
        print('COVERAGE DROP: ' + line)
    return 1 if found else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
