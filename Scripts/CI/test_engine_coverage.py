"""Tests the line merge and the stale-report rule on a real temporary git repository."""
import io
import json
import os
import subprocess
import tempfile
import unittest
import zipfile

import engine_coverage as engine
from coverage_summary import add_engine_reports, merge, summarise

REPORT = '''<?xml version="1.0"?>
<coverage><sources><source>{source}</source></sources><packages><package name="Prov"><classes>
<class name="A" filename="Prov/A.cs"><lines>
<line number="1" hits="{h1}" branch="False" /><line number="2" hits="{h2}" branch="False" />
<line number="3" hits="0" branch="False" />
</lines></class></classes></package></packages></coverage>'''


class EngineCoverage(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.addCleanup(temp.cleanup)
        self.root = os.path.realpath(temp.name)
        self.write('Docker/oasis-dependency-versions.env', 'LIBRARIES_COMMIT=aaa\nOTHER_COMMIT=1\n')
        self.write('Core/Core.csproj', '<Project />')
        self.write('Core/C.cs', 'one')
        self.write('Prov/Prov.csproj', '<Project><ProjectReference Include="..\\Core\\Core.csproj" /></Project>')
        self.write('Prov/A.cs', 'code')
        self.write('Tests/Tests.csproj', '<Project><ProjectReference Include="..\\Prov\\Prov.csproj" /></Project>')
        subprocess.run(['git', 'init', '-q', self.root], check=True)
        self.commit()

    def write(self, path, text):
        full = os.path.join(self.root, path)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, 'w', encoding='utf-8') as f:
            f.write(text)

    def commit(self):
        subprocess.run(['git', '-C', self.root, 'add', '-A'], check=True, capture_output=True)

    def cobertura(self, name, h1, h2):
        self.write(f'out/{name}.xml', REPORT.format(source=self.root, h1=h1, h2=h2))
        return os.path.join(self.root, 'out', name + '.xml')

    def stamp(self):
        return engine.stamp(self.root, 'Prov', 'Tests/Tests.csproj', [self.cobertura('engine', 0, 1)], engine.tracked(self.root))

    def gate(self, reports):
        unit = merge([self.cobertura('unit', 1, 0)])
        missing = add_engine_reports(self.root, unit, {'Prov': {'line_rate': 60.0, 'branch_rate': 0.0}}, 'o/r',
                                     download=lambda *_: reports)
        return summarise(unit)['Prov'], missing

    def test_lines_are_merged_once(self):
        summary, missing = self.gate([self.stamp(), self.stamp()])
        self.assertEqual((summary['lines_covered'], summary['lines'], missing), (2, 3, {}))

    def test_a_report_for_other_source_does_not_count(self):
        for path in ('Prov/A.cs', 'Core/C.cs', 'Tests/Tests.csproj', 'Docker/oasis-dependency-versions.env'):
            with self.subTest(path=path):
                report = self.stamp()
                with open(os.path.join(self.root, path), encoding='utf-8') as f:
                    original = f.read()
                self.write(path, original.replace('aaa', 'bbb') + ('<!-- changed -->' if path.endswith('proj') else '')
                           if 'env' in path or path.endswith('proj') else original + ' changed')
                self.commit()
                summary, missing = self.gate([report])
                self.assertEqual(summary['lines_covered'], 1)
                self.assertIn('not measured', missing['Prov'])
                self.write(path, original)
                self.commit()

    def test_no_report_is_not_measured(self):
        self.assertIn('not measured', self.gate([])[1]['Prov'])

    def test_a_run_that_covered_nothing_publishes_nothing(self):
        with self.assertRaises(SystemExit):
            engine.stamp(self.root, 'Prov', 'Tests/Tests.csproj', [self.cobertura('none', 0, 0)], engine.tracked(self.root))

    def test_only_reports_from_this_repository_are_downloaded(self):
        packed = io.BytesIO()
        with zipfile.ZipFile(packed, 'w') as archive:
            archive.writestr('Prov.json', json.dumps({'assembly': 'Prov'}))
        listing = {'artifacts': [
            {'id': 1, 'expired': False, 'workflow_run': {'repository_id': 5, 'head_repository_id': 9}},
            {'id': 2, 'expired': True, 'workflow_run': {'repository_id': 5, 'head_repository_id': 5}},
            {'id': 3, 'expired': False, 'workflow_run': {'repository_id': 5, 'head_repository_id': 5}}]}
        asked = []

        def api(path):
            asked.append(path)
            return packed.getvalue() if path.endswith('/zip') else json.dumps(listing).encode()

        reports = engine.download_reports(self.root, 'Prov', 'o/r', engine.tracked(self.root), api)
        self.assertEqual(reports, [{'assembly': 'Prov'}])
        self.assertEqual(asked[1:], ['repos/o/r/actions/artifacts/3/zip'])


if __name__ == '__main__':
    unittest.main()
