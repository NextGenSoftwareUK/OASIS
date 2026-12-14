"""Tests for coverage_shards.py on real project trees written to a temporary directory, and on the checked-in shard list."""
import contextlib
import io
import json
import os
import tempfile
import unittest

from coverage_shards import DEFAULT_CONFIG, DEFAULT_REPO, load, main, matrix, needed_services, validate

A = 'Providers/Storage/TestProjects/A.UnitTests/A.UnitTests.csproj'
B = 'Providers/Blockchain/TestProjects/B.UnitTests/B.UnitTests.csproj'
CORE = 'Core.UnitTests/Core.UnitTests.csproj'
SUB = 'STAR ODK/Star.UnitTests/Star.UnitTests.csproj'
DEFAULT = 'TestCategory!=NativeEngineFixture'


class CoverageShards(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.repo = self.dir.name
        self.write('.gitmodules', '[submodule "STAR ODK"]\n\tpath = STAR ODK\n\turl = https://example.invalid/star\n')
        os.makedirs(os.path.join(self.repo, 'STAR ODK'))
        for project in (A, B, CORE):
            self.project(project)
        self.config = {
            'measured': ['*.UnitTests.csproj'], 'max_projects_per_shard': 2, 'default_filter': DEFAULT, 'filters': {},
            'excluded': {},
            'shards': {'core': {'web4_controller': True, 'mongo': True, 'cockroach': False, 'projects': [CORE, SUB]},
                       'providers': {'mongo': False, 'cockroach': False, 'projects': [A, B]}},
        }

    def write(self, rel, text):
        path = os.path.join(self.repo, rel)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, 'w', encoding='utf-8') as f:
            f.write(text)

    def project(self, rel, compile_include=None, source='public class T {}'):
        include = f'<ItemGroup><Compile Include="{compile_include}" /></ItemGroup>' if compile_include else ''
        self.write(rel, f'<Project Sdk="Microsoft.NET.Sdk">{include}</Project>')
        self.write(os.path.join(os.path.dirname(rel), 'T.cs'), source)

    def test_a_complete_shard_list_is_valid(self):
        self.assertEqual([], validate(self.config, self.repo))

    def test_a_new_project_in_no_shard_fails(self):
        self.project('Providers/Social/TestProjects/C.UnitTests/C.UnitTests.csproj')
        errors = validate(self.config, self.repo)
        self.assertEqual(1, len(errors))
        self.assertIn('C.UnitTests.csproj is not measured', errors[0])

    def test_an_exclusion_needs_a_reason_and_cannot_also_be_listed(self):
        self.project('Providers/Template/X.UnitTests/X.UnitTests.csproj')
        self.config['excluded'] = {'Providers/Template/X.UnitTests/X.UnitTests.csproj': 'scaffold'}
        self.assertEqual([], validate(self.config, self.repo))
        self.config['excluded'] = {'Providers/Template/X.UnitTests/X.UnitTests.csproj': ' ', A: 'listed too'}
        errors = validate(self.config, self.repo)
        self.assertTrue(any('has no reason' in e for e in errors))
        self.assertTrue(any('is excluded but also listed in shard providers' in e for e in errors))

    def test_a_project_listed_twice_fails(self):
        self.config['shards']['core']['projects'] = [CORE, A]
        self.assertIn(f'{A} is listed in both core and providers', validate(self.config, self.repo))

    def test_a_missing_path_fails_unless_its_submodule_is_not_checked_out(self):
        self.config['shards']['providers']['projects'] = [A, B, 'Providers/Gone.UnitTests/Gone.UnitTests.csproj']
        self.config['max_projects_per_shard'] = 3
        self.assertEqual(['Providers/Gone.UnitTests/Gone.UnitTests.csproj (shard providers) does not exist'],
                         validate(self.config, self.repo))
        self.config['shards']['providers']['projects'] = [A, B]
        self.write('STAR ODK/README', 'checked out')
        self.assertEqual([f'{SUB} (shard core) does not exist'], validate(self.config, self.repo))

    def test_a_shard_over_the_limit_or_empty_fails(self):
        self.config['max_projects_per_shard'] = 1
        self.config['shards']['empty'] = {'projects': []}
        errors = validate(self.config, self.repo)
        self.assertIn('shard core has 2 projects, more than max_projects_per_shard 1', errors)
        self.assertIn('shard empty has no projects', errors)

    def test_a_project_that_uses_mongo_through_a_linked_file_needs_a_mongo_shard(self):
        self.write('Providers/Shared/TestSupport/Fixture.cs',
                   'const string uri="mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs";')
        self.project(A, compile_include='../../../Shared/TestSupport/Fixture.cs')
        self.assertEqual({'mongo'}, needed_services(self.repo, A))
        self.assertEqual([f'{A} uses mongo but shard providers does not start it'], validate(self.config, self.repo))
        self.config['shards']['providers']['mongo'] = True
        self.assertEqual([], validate(self.config, self.repo))

    def test_a_project_that_uses_cockroach_needs_a_cockroach_shard(self):
        self.project(B, source='var c = Environment.GetEnvironmentVariable("OASIS_COCKROACH_TEST_CONNECTION");')
        self.assertEqual([f'{B} uses cockroach but shard providers does not start it'],
                         validate(self.config, self.repo))

    def test_a_filter_must_keep_the_default_exclusion_and_name_a_listed_project(self):
        self.config['filters'] = {A: 'TestCategory!=LiveNetwork', 'Nope.csproj': DEFAULT + '&TestCategory!=X'}
        errors = validate(self.config, self.repo)
        self.assertIn(f'filter for {A} drops the default exclusion {DEFAULT}', errors)
        self.assertIn('filter for Nope.csproj, which is in no shard', errors)

    def test_an_unknown_shard_setting_fails(self):
        self.config['shards']['providers']['postgres'] = True
        self.assertIn('shard providers has unknown setting postgres', validate(self.config, self.repo))

    def test_matrix_and_list_give_each_shard_its_engines_projects_and_filters(self):
        self.assertEqual({'include': [
            {'shard': 'core', 'projects': 2, 'web4_controller': True, 'mongo': True, 'cockroach': False},
            {'shard': 'providers', 'projects': 2, 'web4_controller': False, 'mongo': False, 'cockroach': False}]},
            matrix(self.config))
        self.config['filters'] = {B: DEFAULT + '&TestCategory!=LiveNetwork'}
        path = os.path.join(self.repo, 'shards.json')
        with open(path, 'w', encoding='utf-8') as f:
            json.dump(self.config, f)
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            self.assertEqual(0, main(['x', 'list', 'providers', '--config', path]))
        self.assertEqual(f'{A}\t{DEFAULT}\n{B}\t{DEFAULT}&TestCategory!=LiveNetwork\n', out.getvalue())
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(2, main(['x', 'list', 'nope', '--config', path]))
            self.assertEqual(0, main(['x', 'validate', '--config', path, '--repo', self.repo]))


class CheckedInShardList(unittest.TestCase):
    def test_the_repository_shard_list_is_valid(self):
        config = load(DEFAULT_CONFIG)
        self.assertEqual([], validate(config, DEFAULT_REPO))
        self.assertTrue(8 <= len(config['shards']) <= 12, 'the run is split into about 8-10 parallel shards')
        self.assertIn('core', config['shards'])
        self.assertTrue(config['shards']['core'].get('web4_controller'))


if __name__ == '__main__':
    unittest.main()
