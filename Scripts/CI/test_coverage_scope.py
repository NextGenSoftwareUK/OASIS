import unittest

from coverage_scope import scope

# Leaf <- Middle <- MiddleTests; Other <- OtherTests
PROJECTS = {
    'Leaf/Leaf.csproj': ('Leaf', [], [], 'Leaf'),
    'Middle/Middle.csproj': ('Middle', ['Leaf/Leaf.csproj'], ['Shared/*.cs'], 'Middle'),
    'MiddleTests/T.csproj': ('MiddleTests', ['Middle/Middle.csproj'], [], 'MiddleTests'),
    'Sub/Other/Other.csproj': ('Sub/Other', [], [], 'Other'),
    'OtherTests/O.csproj': ('OtherTests', ['Sub/Other/Other.csproj'], [], 'OtherTests'),
}
TESTS = ['MiddleTests/T.csproj', 'OtherTests/O.csproj']


class Scope(unittest.TestCase):
    def test_a_change_selects_the_tests_and_assemblies_that_depend_on_it(self):
        run, names = scope(['Leaf/A.cs'], TESTS, PROJECTS)
        self.assertEqual(['MiddleTests/T.csproj'], run)
        self.assertEqual(['Leaf', 'Middle', 'MiddleTests'], names)

    def test_a_changed_submodule_and_a_linked_file_count(self):
        self.assertEqual(['OtherTests/O.csproj'], scope(['Sub'], TESTS, PROJECTS)[0])
        self.assertEqual(['MiddleTests/T.csproj'], scope(['Shared/B.cs'], TESTS, PROJECTS)[0])

    def test_a_change_outside_every_project_measures_nothing(self):
        self.assertEqual(([], []), scope(['Scripts/other.py'], TESTS, PROJECTS))

    def test_the_workflow_and_build_files_measure_everything(self):
        for path in ('.github/workflows/coverage.yml', 'Scripts/CI/coverage-baseline.json', 'Directory.Build.props'):
            self.assertEqual((TESTS, None), scope([path], TESTS, PROJECTS))


if __name__ == '__main__':
    unittest.main()
