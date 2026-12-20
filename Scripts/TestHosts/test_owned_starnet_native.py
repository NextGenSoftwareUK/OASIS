"""Prove the native mint fixtures cannot start in a foreign environment."""
import json
import os
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

from owned_starnet_arweave import provision_arweave
from owned_starnet_solana import provision_solana, base58_encode
from owned_starnet_sui import provision_sui
from owned_starnet_tron import provision_tron


class OwnedStarnetNativeGuardTests(unittest.TestCase):
    fixtures = (provision_arweave, provision_solana, provision_sui, provision_tron)
    def test_requires_ci_and_exact_run_marker(self):
        docker = Mock()
        for fixture in self.fixtures:
            for ci, marker in [('false', 'oasis_startup_123_1'), ('true', 'unexpected')]:
                with self.subTest(fixture=fixture.__name__, marker=marker):
                    with patch.dict(os.environ, {'GITHUB_ACTIONS': ci}):
                        with self.assertRaisesRegex(RuntimeError, 'CI-owned environment'):
                            fixture(docker, 'owned', marker, [], None, None, None)
        docker.assert_not_called()

    def test_rejects_network_without_internal_owner(self):
        marker = 'oasis_startup_123_1'
        for fixture in self.fixtures:
            for internal, owner in [(False, marker), (True, 'other')]:
                with self.subTest(fixture=fixture.__name__, internal=internal, owner=owner):
                    docker = Mock(return_value=SimpleNamespace(stdout=json.dumps([
                        {'Internal': internal, 'Labels': {'oasis.startup.owner': owner}},
                    ])))
                    with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true'}):
                        with self.assertRaisesRegex(RuntimeError, 'owned internal network'):
                            fixture(docker, 'owned', marker, [], None, None, None)
                    docker.assert_called_once_with('network', 'inspect', 'owned')

    def test_solana_key_encoding_keeps_leading_zero_bytes(self):
        self.assertEqual('112', base58_encode(bytes([0, 0, 1])))
        self.assertEqual('1Ldp', base58_encode(bytes([0, 1, 2, 3])))


if __name__ == '__main__':
    unittest.main()
