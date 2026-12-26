"""Tests for coverage_summary.py on real Cobertura-shaped reports written to a temporary directory."""
import json
import os
import tempfile
import unittest
from unittest import mock

from coverage_summary import drops, main, merge, summarise

REPORT = '''<?xml version="1.0" encoding="utf-8"?>
<coverage line-rate="0" branch-rate="0" version="1.9">
  <packages>
    <package name="OASIS.Core" line-rate="0" branch-rate="0">
      <classes>
        <class name="A" filename="A.cs" line-rate="0" branch-rate="0">
          <lines>
            <line number="1" hits="{h1}" branch="False" />
            <line number="2" hits="{h2}" branch="True" condition-coverage="{c2}" />
          </lines>
        </class>
      </classes>
    </package>
  </packages>
</coverage>'''


class CoverageSummary(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        # A pull request job sets COVERAGE_GATE_ONLY for the real gate; these tests choose their own scope.
        environment = mock.patch.dict(os.environ)
        environment.start()
        self.addCleanup(environment.stop)
        os.environ.pop('COVERAGE_GATE_ONLY', None)

    def write(self, name, **values):
        path = os.path.join(self.dir.name, name, 'coverage.cobertura.xml')
        os.makedirs(os.path.dirname(path))
        with open(path, 'w', encoding='utf-8') as f:
            f.write(REPORT.format(**values))
        return path

    def test_reports_for_the_same_assembly_are_merged(self):
        first = self.write('one', h1=1, h2=0, c2='0% (0/2)')
        second = self.write('two', h1=0, h2=3, c2='50% (1/2)')
        summary = summarise(merge([first, second]))['OASIS.Core']
        self.assertEqual((2, 2, 100.0), (summary['lines'], summary['lines_covered'], summary['line_rate']))
        self.assertEqual((1, 2, 50.0), (summary['branches_covered'], summary['branches'], summary['branch_rate']))

    def test_reports_with_different_source_roots_merge_the_same_file(self):
        paths = []
        for name, source, filename in (('one', '/repo/', 'Core/A.cs'), ('two', '/repo/Core/', 'A.cs')):
            path = self.write(name, h1=int(name == 'one'), h2=int(name == 'two'), c2='0% (0/2)')
            with open(path, encoding='utf-8') as f:
                text = f.read().replace('<packages>', f'<sources><source>{source}</source></sources><packages>')
            with open(path, 'w', encoding='utf-8') as f:
                f.write(text.replace('filename="A.cs"', f'filename="{filename}"'))
            paths.append(path)
        summary = summarise(merge(paths))['OASIS.Core']
        self.assertEqual((2, 2), (summary['lines'], summary['lines_covered']))

    def test_any_drop_or_missing_assembly_is_reported(self):
        now = {'OASIS.Core': {'line_rate': 49.99, 'branch_rate': 80.0}}
        base = {'OASIS.Core': {'line_rate': 50.0, 'branch_rate': 80.0}, 'OASIS.Gone': {'line_rate': 10.0, 'branch_rate': 0.0}}
        found = drops(now, base)
        self.assertEqual(2, len(found))
        self.assertIn('OASIS.Core: line rate 49.99% < baseline 50.0%', found)
        self.assertTrue(found[1].startswith('OASIS.Gone: no coverage reported'))
        self.assertEqual([], drops(base, base))

    def test_gate_fails_on_a_drop_and_passes_at_the_baseline(self):
        self.write('one', h1=1, h2=1, c2='100% (2/2)')
        baseline = os.path.join(self.dir.name, 'baseline.json')
        out = os.path.join(self.dir.name, 'out')
        self.assertEqual(0, main(['x', self.dir.name, baseline, out, '--update-baseline']))
        self.assertEqual(0, main(['x', self.dir.name, baseline, out]))
        with open(baseline, encoding='utf-8') as f:
            raised = json.load(f)
        raised['OASIS.Core']['line_rate'] = 100.01
        with open(baseline, 'w', encoding='utf-8') as f:
            json.dump(raised, f)
        self.assertEqual(1, main(['x', self.dir.name, baseline, out]))
        self.assertTrue(os.path.exists(os.path.join(out, 'coverage-summary.md')))

    def test_gate_compares_only_the_assemblies_the_run_measured(self):
        self.write('one', h1=1, h2=0, c2='0% (0/2)')
        baseline = os.path.join(self.dir.name, 'baseline.json')
        out = os.path.join(self.dir.name, 'out')
        with open(baseline, 'w', encoding='utf-8') as f:
            json.dump({'OASIS.Core': {'line_rate': 100.0, 'branch_rate': 0.0}}, f)
        os.environ['COVERAGE_GATE_ONLY'] = 'OASIS.Other'
        self.assertEqual(0, main(['x', self.dir.name, baseline, out]))
        os.environ['COVERAGE_GATE_ONLY'] = 'OASIS.Other\nOASIS.Core'
        self.assertEqual(1, main(['x', self.dir.name, baseline, out]))

    def test_missing_baseline_fails_and_leaves_one_to_commit(self):
        self.write('one', h1=1, h2=0, c2='0% (0/2)')
        out = os.path.join(self.dir.name, 'out')
        self.assertEqual(1, main(['x', self.dir.name, os.path.join(self.dir.name, 'none.json'), out]))
        with open(os.path.join(out, 'coverage-baseline.json'), encoding='utf-8') as f:
            self.assertEqual(50.0, json.load(f)['OASIS.Core']['line_rate'])

    def test_no_reports_fails(self):
        self.assertEqual(1, main(['x', self.dir.name, os.path.join(self.dir.name, 'b.json'), self.dir.name]))


if __name__ == '__main__':
    unittest.main()
