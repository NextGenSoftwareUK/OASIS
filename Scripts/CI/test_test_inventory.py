import unittest

import test_inventory as inventory


class InventoryTests(unittest.TestCase):
    files = [
        "Providers/Storage/A/A.csproj",
        "Providers/Storage/TestProjects/A.UnitTests/A.UnitTests.csproj",
        "Providers/Storage/TestProjects/A.UnitTests/Sub/Tests.cs",
        "Providers/Storage/TestProjects/A.TestHarness/A.TestHarness.csproj",
        "Docs/WIP/Archive/Old/Old.csproj",
        "WEB6/B/B.csproj",
    ]
    contents = {"Providers/Storage/TestProjects/A.UnitTests/Sub/Tests.cs": "[Fact] a; [TestMethod] b; [TestClass] c;"}

    def rows(self):
        return inventory.build_inventory(self.files, self.contents.__getitem__)

    def test_components_are_matched_to_their_test_projects(self):
        a, b = self.rows()
        self.assertEqual(("A", "Providers/Storage", 2, None, 0),
                         (a["name"], a["area"], a["unit"], a["integration"], a["harness"]))
        self.assertEqual(("B", "WEB6", None), (b["name"], b["area"], b["unit"]))

    def test_document_reports_done_over_total(self):
        text = inventory.render(self.rows())
        self.assertIn("| Unit test project | 1/2 |", text)
        self.assertIn("| All three | 0/2 |", text)
        self.assertIn("| A | `Providers/Storage/A` | 2 | - | yes |", text)


if __name__ == "__main__":
    unittest.main()
