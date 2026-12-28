import pathlib
import tempfile
import unittest

from check_skips import unexplained


def trx(*rows):
    body = ''.join(f'<UnitTestResult testName="{name}" outcome="{outcome}"/>' for name, outcome in rows)
    return f'<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>{body}</Results></TestRun>'


class CheckSkips(unittest.TestCase):
    def run_on(self, *rows, allowed=()):
        with tempfile.TemporaryDirectory() as folder:
            pathlib.Path(folder, 'a.trx').write_text(trx(*rows), encoding='utf-8')
            return unexplained(folder, dict(allowed))

    def test_an_unlisted_skip_is_reported(self):
        bad, _ = self.run_on(('A.B.Skipped', 'NotExecuted'), ('A.B.Ran', 'Passed'))
        self.assertEqual(['A.B.Skipped'], bad)

    def test_a_listed_skip_is_allowed_by_its_method_name(self):
        bad, explained = self.run_on(('A.B.Needs', 'NotExecuted'), allowed=[('Needs', 'why')])
        self.assertEqual(([], ['A.B.Needs: why']), (bad, explained))

    def test_no_results_is_a_failure(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertTrue(unexplained(folder, {})[0])


if __name__ == '__main__':
    unittest.main()
