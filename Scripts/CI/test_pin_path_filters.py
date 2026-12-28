import unittest

import pin_path_filters as pins

WORKFLOW = """on:
  push:
    branches: [Development]
    paths:
      - 'Directory.Build.targets'
      - 'Docker/oasis-dependency-versions.env'
      - "OASIS Architecture/NextGenSoftware.OASIS.API.Core/**"
jobs:
  build:
    steps:
      - run: |
          cat 'Docker/oasis-dependency-versions.env'
"""


class PinPathFilterTests(unittest.TestCase):
    def test_removes_only_the_shared_trigger_paths(self):
        result = pins.trim(WORKFLOW)
        self.assertEqual(pins.shared_paths(result), [])
        self.assertIn("- 'Directory.Build.targets'", result)
        self.assertIn("cat 'Docker/oasis-dependency-versions.env'", result)
        self.assertIn('workflow_dispatch', pins.triggers(result))

    def test_reports_the_shared_paths(self):
        self.assertEqual(pins.shared_paths(WORKFLOW), sorted([pins.ENV, pins.CORE + '/**']))


if __name__ == '__main__':
    unittest.main()
