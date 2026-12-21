import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from check_cosmic_verified import problems, read_names

KNOWN = {"aoasis", "boasis"}


class CheckCosmicVerifiedTests(unittest.TestCase):
    def test_clean_list(self):
        self.assertEqual([], problems(["AOASIS", "BOASIS"], KNOWN, {"doc": 2}))

    def test_provider_listed_twice_fails_even_with_other_casing(self):
        self.assertIn("listed twice: aOASIS (also as AOASIS)", problems(["AOASIS", "aOASIS"], KNOWN, {"doc": 1}))

    def test_unknown_provider_and_wrong_headline_fail(self):
        found = problems(["COASIS"], KNOWN, {"doc": 2})
        self.assertEqual(["no provider project for: COASIS", "doc says 2, the list has 1 providers"], found)

    def test_comments_and_blank_lines_are_ignored(self):
        self.assertEqual(["AOASIS"], read_names("# note\n\n AOASIS \n"))


if __name__ == "__main__":
    unittest.main()
