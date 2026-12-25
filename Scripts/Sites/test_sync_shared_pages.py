import pathlib
import tempfile
import unittest

import sync_shared_pages

SOURCE = pathlib.Path(sync_shared_pages.__file__).parent


class SyncSharedPagesTests(unittest.TestCase):
    def test_check_reports_a_drifted_copy_and_sync_repairs_it(self):
        with tempfile.TemporaryDirectory() as folder:
            repos = pathlib.Path(folder)
            for site in sync_shared_pages.PAGES["providers.html"]:
                (repos / site).mkdir()
            self.assertEqual(3, len(sync_shared_pages.sync(SOURCE, repos, check=False)))
            (repos / "Web4Site" / "providers.html").write_text("edited by hand")
            self.assertEqual(["Web4Site/providers.html"], sync_shared_pages.sync(SOURCE, repos, check=True))
            sync_shared_pages.sync(SOURCE, repos, check=False)
            self.assertEqual([], sync_shared_pages.sync(SOURCE, repos, check=True))

    def test_a_missing_repository_is_an_error(self):
        with tempfile.TemporaryDirectory() as folder, self.assertRaises(SystemExit):
            sync_shared_pages.sync(SOURCE, pathlib.Path(folder), check=True)


if __name__ == "__main__":
    unittest.main()
