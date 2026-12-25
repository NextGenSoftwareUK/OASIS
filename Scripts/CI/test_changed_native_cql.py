import unittest

import changed_native_cql as cql


class ChangedNativeCqlTests(unittest.TestCase):
    def test_core_and_pins_select_every_provider(self):
        for path in ['OASIS Architecture/NextGenSoftware.OASIS.API.Core', 'Docker/oasis-dependency-versions.env']:
            self.assertEqual(cql.selected([path]), sorted(cql.PROVIDERS), path)

    def test_a_provider_change_selects_it(self):
        path = 'Providers/Storage/NextGenSoftware.OASIS.API.Providers.QdrantOASIS/QdrantOASIS.cs'
        self.assertIn('qdrant', cql.selected([path]))
        self.assertNotIn('questdb', cql.selected([path]))

    def test_an_unrelated_change_selects_nothing(self):
        self.assertEqual(cql.selected(['Web/index.html']), [])

    def test_every_provider_has_a_project_and_a_workflow(self):
        for name, marker in cql.PROVIDERS.items():
            self.assertTrue(cql.project_directories(marker), name)
            self.assertTrue((cql.ROOT / '.github' / 'workflows' / f'{name}-native-cql.yml').is_file(), name)


if __name__ == '__main__':
    unittest.main()
