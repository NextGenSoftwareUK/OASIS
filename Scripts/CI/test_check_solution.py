import unittest

import check_solution


class SolutionCheckTests(unittest.TestCase):
    def test_reports_only_unlisted_projects_without_a_reason(self):
        solution = 'Project("{x}") = "A", "Folder\\A\\A.csproj", "{y}"'
        files = ["Folder/A/A.csproj", "Folder/B/B.csproj", "Archived/C/C.csproj", "Folder/B/B.cs"]
        self.assertEqual(["Folder/B/B.csproj"], check_solution.missing_projects(files, solution))


if __name__ == "__main__":
    unittest.main()
