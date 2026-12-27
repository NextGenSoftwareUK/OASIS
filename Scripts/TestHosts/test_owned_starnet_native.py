"""Prove the native mint fixtures cannot start in a foreign environment."""
import json
from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
from io import BytesIO
import os
import subprocess
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

from owned_starnet_arweave import provision_arweave, arweave_provider_config, RPC_PORT
from owned_starnet_mint import NativeStartupError, validator_failure, native_failure_code, public_relay_receipt
from owned_starnet_solana import provision_solana, base58_encode, verify_metaplex_binary, METAPLEX
from owned_starnet_sui import provision_sui, ready_chain
from owned_starnet_tron import configure_web4_tron_transport, confirmed_height, provision_tron, verify_funding_blocks, verify_web4_tron
from owned_starnet_hedera import OwnedStarnetHedera, configure_mint_provider
from owned_starnet_pinata import OwnedStarnetPinata


def pinata_reply(payload, status=200, **headers):
    response = BytesIO(payload)
    response.status = status
    response.headers = headers
    return response


class OwnedStarnetNativeGuardTests(unittest.TestCase):
    def test_arweave_keeps_wallet_and_inspected_gateway_together(self):
        endpoint = f'http://172.18.0.5:{RPC_PORT}'
        connection = 'walletjson=e30%3D&gateway=' + endpoint
        self.assertEqual(arweave_provider_config(dict(endpoint=endpoint, connection=connection)),
                         dict(ConnectionMode='External', LocalAddress='', ConnectionString=connection))
        for host in ('8.8.8.8', '127.0.0.1', '169.254.169.254'):
            other = f'http://{host}:{RPC_PORT}'
            with self.assertRaises(RuntimeError):
                arweave_provider_config(dict(endpoint=other, connection=connection.replace(endpoint, other)))
        for invalid in (endpoint, connection + '&gateway=https://arweave.net'):
            with self.assertRaises(RuntimeError):
                arweave_provider_config(dict(endpoint=endpoint, connection=invalid))

    fixtures = (provision_arweave, provision_solana, provision_sui, provision_tron)

    def test_validator_readiness_evidence_is_bounded(self):
        for running, oom, stage, expected in [
                (False, True, 'rpc', 'memory'), (False, False, 'genesis', 'validator-exited'),
                (True, False, 'finality', 'validator-finality'), (True, False, 'stalled', 'validator-stalled'),
                (True, False, 'private', 'startup')]:
            docker = Mock(side_effect=[
                SimpleNamespace(stdout=json.dumps(dict(Running=running, OOMKilled=oom))),
                SimpleNamespace(stderr='private', stdout='private')])
            failure = validator_failure(docker, 'owned', stage)
            self.assertEqual(expected, failure.reason)
            self.assertNotIn('private', str(failure))
            self.assertEqual(1 if oom else 2, docker.call_count)

    def test_validator_exit_code_is_classified_without_provider_output(self):
        for code, label in [(101, 'exit-101'), (0, 'exit-0'), (256, 'exited'), ('private', 'exited')]:
            docker = Mock(side_effect=[
                SimpleNamespace(stdout=json.dumps(dict(Running=False, ExitCode=code))),
                SimpleNamespace(stderr='private', stdout='private')])
            failure = validator_failure(docker, 'owned', 'rpc')
            self.assertEqual('validator-' + label, failure.reason)
            self.assertNotIn('private', str(failure))

    def test_agave_optional_probe_does_not_mask_progress_or_panic(self):
        probe = '[INFO agave_io_uring] io_uring NOT supported: Operation not permitted (os error 1)\n'
        for running, tail, expected in [
            (True, '', 'validator-finality'),
            (False, '', 'validator-exit-101'),
            (False, 'thread private panicked at /private/ledger/src/db.rs:11:7:\nprivate', 'validator-panic-ledger'),
            (False, 'thread private panicked at accounts-db/src/store.rs:10:2:\nprivate', 'validator-panic-accounts-db'),
            (False, 'thread private panicked at /private/src/secret.rs:1:1:\nprivate', 'validator-panic'),
            (False, 'thread private panicked at accounts-db/src/accounts_db.rs:1083:7:\nprivate', 'validator-accounts-db-1083'),
            (False, 'thread private panicked at library/core/src/x.rs:1:1:\n  1: solana_accounts_db::accounts_index::private', 'validator-accounts-index'),
            (False, 'thread private panicked at accounts-db/src/unlisted.rs:9999:1:\nprivate', 'validator-panic-accounts-db'),
            (False, 'thread private panicked at /private/solana-accounts-db-4.3.0/src/accounts_index/accounts_index_storage.rs:125:2:\nprivate', 'validator-index-storage-125'),
            (False, 'thread private panicked at accounts-db/src/accounts_db.rs:123456789:1:\nprivate', 'validator-panic-accounts-db'),
            (False, 'thread private panicked at private:\n  1: solana_accounts_db::secret::private', 'validator-panic-accounts-db'),
            (False, 'thread private panicked at private:\nfailed to spawn thread', 'thread-limit'),
            (False, 'thread private panicked at /private/solana-rpc-4.3.0/src/x.rs:4:1:\nprivate', 'validator-panic-rpc'),
            (False, 'thread private panicked at library/core/src/x.rs:1:1:\nprivate\n  2: solana_gossip::private', 'validator-panic-gossip'),
            (False, 'thread private panicked at private:\nindex out of bounds: private', 'validator-index'),
            (False, 'thread private panicked at private:\nThreadPoolBuildError private', 'validator-thread-pool'),
            (False, 'thread private panicked at private:\nToo many open files private', 'file-descriptors'),
            (False, 'Error: program file does not exist: private', 'program-missing'),
            (False, 'Error: failed to start validator: private', 'validator-init'),
            (False, 'earlier permission denied\nthread private panicked at private:\nAddress already in use', 'port-conflict'),
            (False, 'thread private panicked at private:\nOperation not permitted', 'operation-denied'),
        ]:
            docker = Mock(side_effect=[
                SimpleNamespace(stdout=json.dumps(dict(Running=running, ExitCode=101))),
                SimpleNamespace(stderr=probe + tail, stdout='')])
            failure = validator_failure(docker, 'owned', 'finality')
            self.assertEqual(expected, failure.reason)
            self.assertNotIn('private', str(failure))

    def test_agave_terminal_reason_precedes_unrelated_warnings_and_hides_paths(self):
        for detail, expected in [('ELF error: private', 'program-binary'),
                                 ('Failed to create ledger at private: Operation not permitted', 'operation-denied'),
                                 ('Failed to create ledger at private: unknown', 'ledger-create'),
                                 ('Blockstore error: private', 'blockstore')]:
            docker = Mock(side_effect=[
                SimpleNamespace(stdout=json.dumps(dict(Running=False, ExitCode=1))),
                SimpleNamespace(stderr='earlier permission denied', stdout='Error: failed to start validator: ' + detail)])
            failure = validator_failure(docker, 'owned', 'rpc')
            self.assertEqual(expected, failure.reason)
            self.assertNotIn('private', str(failure))

    def test_startup_categories_do_not_expose_provider_output(self):
        for output, category in [('STARNET_TRON_STAGE=nft-authority', 'tron-nft-authority'),
                                 ('STARNET_ARWEAVE_STAGE=bridge', 'arweave-bridge'),
                                 ('STARNET_ARWEAVE_STAGE=wallet private', 'startup'),
                                 ('STARNET_ARWEAVE_STAGE=private', 'startup'),
                                 ('STARNET_TRON_STAGE=private', 'startup'),
                                 ('STARNET_TRON_STAGE=storage-deploy private', 'startup'),
                                 ('UnspecifiedIpAddr(0.0.0.0)', 'invalid-advertised-address'),
                                 ('too many open files', 'file-descriptors'),
                                 ('requestSuiFromFaucetV2', 'sui-funding')]:
            failure = NativeStartupError('private\n' + output)
            self.assertNotIn('private', str(failure))
            self.assertEqual('line 0, ' + category, native_failure_code(failure, provision_solana))

    def test_tron_grpc_loopback_does_not_use_the_stripe_relay(self):
        env = {'HTTPS_PROXY': 'protected', 'https_proxy': 'protected'}
        tron = dict(full_grpc='http://127.0.0.1:50051', solidity_grpc='http://127.0.0.1:50052')
        configure_web4_tron_transport(env, tron)
        self.assertEqual({'HTTPS_PROXY': 'protected', 'https_proxy': 'protected', 'no_grpc_proxy': '127.0.0.1'}, env)
        for key in tron:
            other = {}
            with self.assertRaises(RuntimeError):
                configure_web4_tron_transport(other, {**tron, key: 'https://external.invalid'})
            self.assertEqual(other, {})

    def test_tron_web4_reports_only_fixed_transport_results(self):
        for code, expected in [(0, None), (21, 'full-node-http2'), (22, 'solidity-node-http2'),
                               (23, 'full-node-genesis'), (24, 'solidity-node-genesis'), (1, 'transport-process')]:
            docker = Mock(return_value=SimpleNamespace(returncode=code, stderr='sensitive'))
            self.assertEqual(verify_web4_tron(docker, 'owned-api'), expected)
            self.assertEqual(docker.call_args.args[:4], ('exec', 'owned-api', 'node', '-e'))
            self.assertEqual(docker.call_args.args[-2], 'owned-tron-transport')
            self.assertRegex(docker.call_args.args[-1], r'^[0-9a-f]{64}$')

    def test_tron_funding_requires_two_new_confirmed_blocks(self):
        verify_funding_blocks(10, [11, 13], 13)
        for blocks, latest in [(None, 13), ([11], 13), ([10, 12], 13), ([11, 11], 13),
                               ([12, 11], 13), ([11, 14], 13), ([11, 12], None), ([11, '12'], 13)]:
            with self.subTest(blocks=blocks, latest=latest), self.assertRaises(RuntimeError):
                verify_funding_blocks(10, blocks, latest)

    def test_tron_readiness_rejects_genesis_and_inconsistent_block_headers(self):
        opener = Mock()
        url = 'http://127.0.0.1:9090'
        for number, identity, expected in [(0, 0, None), (True, 1, None), (2, 3, None), (17, 17, 17)]:
            block = {'blockID': f'{identity:016x}' + 'a' * 48, 'block_header': {'raw_data': {'number': number}}}
            opener.open.return_value = BytesIO(json.dumps(block).encode())
            self.assertEqual(expected, confirmed_height(opener, url))
            self.assertEqual(url + '/walletsolidity/getnowblock', opener.open.call_args.args[0].full_url)

    def test_sui_requires_both_rpc_and_faucet_without_requesting_funds(self):
        opener = Mock()
        rpc, faucet = 'http://127.0.0.1:9000', 'http://127.0.0.1:9123'
        import json
        digest = 'A' * 44
        identity = json.dumps(dict(result=dict(sequenceNumber='0', digest=digest))).encode()
        for invalid in ('abcd1234', dict(sequenceNumber='1', digest=digest),
                        dict(sequenceNumber='0', digest='0' * 44), dict(sequenceNumber='0', digest='abcd1234')):
            opener.open.return_value = BytesIO(json.dumps(dict(result=invalid)).encode())
            self.assertIsNone(ready_chain(opener, rpc, faucet))
        opener.reset_mock()
        ok = BytesIO()
        ok.status = 200
        opener.open.side_effect = [BytesIO(b'{}'), BytesIO(identity), ConnectionRefusedError(),
                                   BytesIO(identity), ok]
        self.assertIsNone(ready_chain(opener, rpc, faucet))
        self.assertEqual(1, opener.open.call_count)
        self.assertIsNone(ready_chain(opener, rpc, faucet))
        self.assertEqual(digest, ready_chain(opener, rpc, faucet))
        request = json.loads(opener.open.call_args_list[0].args[0].data)
        self.assertEqual(('sui_getCheckpoint', ['0']), (request['method'], request['params']))
        self.assertEqual([faucet + '/', faucet + '/'], [call.args[0] for call in opener.open.call_args_list
                                                        if isinstance(call.args[0], str)])

    def test_relay_receipt_restricts_output_to_verified_cleanup_and_integer_counts(self):
        proof = dict(connections=2, ciphertextBytes=128, proxyStopped=True)
        self.assertEqual(proof, public_relay_receipt(dict(proof, host='private', token='private')))
        for change in (dict(proxyStopped=False), dict(connections=True), dict(ciphertextBytes='private')):
            with self.assertRaises(RuntimeError):
                public_relay_receipt(dict(proof, **change))

    def test_native_failure_identifies_fixture_without_echoing_container_output(self):
        for fixture in self.fixtures:
            for error, reason in [
                (RuntimeError('curl: 403 secret-value'), 'download'),
                (RuntimeError('secret-value'), 'startup'),
                (PermissionError('secret-value'), 'permission'),
                (subprocess.TimeoutExpired(['command', 'secret-value'], 1), 'timeout'),
            ]:
                with self.subTest(fixture=fixture.__name__, reason=reason):
                    with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true'}):
                        try:
                            fixture(Mock(side_effect=error), 'owned', 'oasis_startup_123_1', [], None, None, None)
                        except (RuntimeError, OSError, subprocess.TimeoutExpired) as failure:
                            self.assertRegex(native_failure_code(failure, fixture), rf'^line [1-9]\d*, {reason}$')
                        else:
                            self.fail('fixture ignored the Docker failure')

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

    @patch('owned_starnet_hedera.subprocess.run')
    def test_hedera_template_permissions_and_sanitized_failure(self, run):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'RUNNER_TEMP': os.getcwd()}):
            fixture = OwnedStarnetHedera(Mock(), 'oasis_startup_123_1', None)
        fixture.work = fixture.temp_root
        run.return_value = SimpleNamespace(returncode=0)
        for public, mask in ((True, 0o022), (False, 0o077)):
            fixture.run(['npm', 'ci'], 240, public_config=public)
            options = run.call_args.kwargs
            self.assertEqual(mask, options['umask'])
            self.assertEqual(mask, int(options['env']['npm_config_umask'], 8))
            self.assertNotIn('OASIS_HEDERA_LOCAL_SIGNING_KEY', options['env'])
        run.return_value = SimpleNamespace(returncode=1, stdout='private fixture', stderr='EACCES hidden data')
        with self.assertRaises(RuntimeError) as failure:
            fixture.run(['node', 'cli', 'start'], 900, public_config=True)
        self.assertEqual('Owned Hedera node startup failed (exit 1, permissions).', str(failure.exception))

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_partial_inventory_cannot_authorize_removal_or_prove_absence(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        first, second, unknown = ('Qm' + letter * 44 for letter in 'abc')
        def row(cid):
            return {'ipfs_pin_hash': cid}
        fixture.api = Mock(side_effect=[
            {'message': 'authenticated'}, {'rows': []},
            {'rows': [row(unknown), None]}, {'rows': [row(first), row(second)]},
            202, 200, None, {'rows': [row(None)]}, {'rows': []},
        ])
        fixture.contains_marker = Mock(side_effect={first: 'NFT', second: 'GeoNFT'}.__getitem__)
        with fixture:
            pass
        self.assertEqual(fixture.contains_marker.call_count, 2)
        self.assertEqual(fixture.api.call_count, 9)
        self.assertTrue(fixture.proof()['bothMetadataTypes'])
        self.assertEqual(fixture.remaining, 0)

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_cleanup_never_switches_an_explicit_gateway(self, sleep):
        from urllib.error import HTTPError
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                                     'OASIS_STARNET_PINATA_TEST_GATEWAY': 'gateway.pinata.cloud'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        fixture.api = Mock(return_value={'message': 'authenticated'})
        fixture.pinned = Mock(side_effect=[set()] + [{'Qm' + 'a' * 44}] * 10)
        fixture.opener.open = Mock(side_effect=[HTTPError('public', 403, 'Forbidden', {}, None) for _ in range(10)])
        with self.assertRaisesRegex(RuntimeError, 'pending=1'):
            with fixture:
                pass
        fixture.api.assert_called_once_with('/data/testAuthentication')

    def test_pinata_rejects_conflicting_inventory_before_and_after_writes(self):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        cid = 'Qm' + 'a' * 44
        row = json.dumps({'ipfs_pin_hash': cid})
        for body in ['{"rows":[' + row + '],"rows":[]}',
                     '{"rows":[{"ipfs_pin_hash":"' + cid + '","ipfs_pin_hash":"' + 'b' * 46 + '"}]}']:
            with self.subTest(body=body):
                fixture.opener.open = Mock(return_value=pinata_reply(body.encode(), 200))
                with self.assertRaisesRegex(RuntimeError, 'ambiguous'):
                    fixture.pinned()
                self.assertEqual(fixture.opener.open.call_args.args[0].get_method(), 'GET')

    def test_pinata_challenge_cannot_confirm_inventory_or_ownership(self):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        metadata = json.dumps({'title': 'Track 11 private NFT ' + fixture.title_ids['NFT'],
                               'description': 'Owned STARNET mint verification ' + fixture.marker}).encode()
        for headers in [{'cf-mitigated': 'Challenge'}, {'x-mitmproxy-blocked-reason': 'private'}]:
            fixture.opener.open = Mock(side_effect=[pinata_reply(b'{"rows":[]}', **headers),
                                                    pinata_reply(metadata, **headers)])
            with self.assertRaisesRegex(RuntimeError, 'intermediary'):
                fixture.pinned()
            with self.assertRaisesRegex(RuntimeError, 'intermediary'):
                fixture.contains_marker('Qm' + 'a' * 44)
            self.assertEqual([call.args[0].get_method() for call in fixture.opener.open.call_args_list], ['GET', 'GET'])

    def test_partial_pinata_json_cannot_confirm_inventory_or_ownership(self):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        metadata = json.dumps({'title': 'Track 11 private NFT ' + fixture.title_ids['NFT'],
                               'description': 'Owned STARNET mint verification ' + fixture.marker}).encode()
        for status, headers in [(206, {}), (200, {'Content-Range': 'bytes 0-10/500'}),
                                (200, {'Content-Length': '500'})]:
            fixture.opener.open = Mock(side_effect=[pinata_reply(b'{"rows":[]}', status, **headers),
                                                    pinata_reply(metadata, status, **headers)])
            with self.assertRaises(RuntimeError):
                fixture.pinned()
            with self.assertRaises(RuntimeError):
                fixture.contains_marker('Qm' + 'a' * 44)
            self.assertEqual([call.args[0].get_method() for call in fixture.opener.open.call_args_list], ['GET', 'GET'])

    def test_pinata_dashboard_domain_requires_a_safe_https_origin(self):
        for value in ('fixture.mypinata.cloud', 'https://fixture.mypinata.cloud',
                      'http://fixture.mypinata.cloud', 'fixture.mypinata.cloud.example.com',
                      'secret@fixture.mypinata.cloud', 'fixture.mypinata.cloud:8443',
                      'fixture.mypinata.cloud/path', 'fixture.mypinata.cloud?token=secret',
                      '//fixture.mypinata.cloud', '127.0.0.1'):
            with self.subTest(value=value), patch.dict(os.environ, {
                    'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                    'OASIS_STARNET_PINATA_TEST_GATEWAY': value}):
                if value in ('fixture.mypinata.cloud', 'https://fixture.mypinata.cloud'):
                    fixture = OwnedStarnetPinata('oasis_startup_123_1')
                    self.assertEqual(fixture.gateway, 'https://fixture.mypinata.cloud')
                    browser = fixture.browser_environment()
                    self.assertEqual(browser, {
                        'OASIS_STARNET_PINATA_TEST_GATEWAY': 'https://fixture.mypinata.cloud',
                        'OASIS_STARTUP_STARNET_PINATA_TITLE_MARKER': fixture.marker,
                        'OASIS_STARTUP_STARNET_PINATA_NFT_ID': fixture.title_ids['NFT'],
                        'OASIS_STARTUP_STARNET_PINATA_GEONFT_ID': fixture.title_ids['GeoNFT'],
                    })
                    self.assertNotIn(fixture.credential, json.dumps(browser))
                    self.assertTrue(fixture.connection.endswith('&gateway=https%3A%2F%2Ffixture.mypinata.cloud'))
                else:
                    with self.assertRaises(RuntimeError):
                        OwnedStarnetPinata('oasis_startup_123_1')

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_gateway_preflight_stops_before_writes(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                                     'OASIS_STARNET_PINATA_TEST_GATEWAY': 'https://fixture.mypinata.cloud'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
            fixture.api = Mock(return_value={'message': 'ok'})
            fixture.pinned = Mock(return_value={'a' * 46})
            fixture.opener = Mock()
            fixture.opener.open.side_effect = OSError()
            with self.assertRaisesRegex(RuntimeError, 'No new pins'):
                fixture.__enter__()
            request = fixture.opener.open.call_args.args[0]
            self.assertEqual(request.get_method(), 'GET')
            self.assertEqual(request.get_header('Accept'), 'application/json')
            self.assertEqual(request.host, 'fixture.mypinata.cloud')
            self.assertFalse(request.has_header('Authorization'))
            fixture.api.assert_called_once_with('/data/testAuthentication')

    def test_pinata_preflight_rejects_success_status_interstitials(self):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                                     'OASIS_STARNET_PINATA_TEST_GATEWAY': 'fixture.mypinata.cloud'}):
            for headers, hint in [({'cf-mitigated': 'Challenge'}, 'edge-challenge'),
                                  ({'x-mitmproxy-blocked-reason': 'private'}, 'proxy-denial')]:
                with self.subTest(hint=hint):
                    fixture = OwnedStarnetPinata('oasis_startup_123_1')
                    fixture.api = Mock(return_value={'message': 'ok'})
                    fixture.pinned = Mock(return_value={'Qm' + 'a' * 44})
                    fixture.opener = Mock()
                    fixture.opener.open.return_value = pinata_reply(b'<html>private</html>', **headers)
                    with self.assertRaisesRegex(RuntimeError, 'No new pins'):
                        fixture.__enter__()
                    self.assertEqual(fixture.preflight['dedicatedDenialHint'], hint)
                    self.assertNotIn('private', str(fixture.preflight))
                    fixture.api.assert_called_once_with('/data/testAuthentication')

    def test_pinata_preflight_rejects_partial_content_before_any_upload(self):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                                     'OASIS_STARNET_PINATA_TEST_GATEWAY': 'fixture.mypinata.cloud'}):
            for status in (200, 206):
                with self.subTest(status=status):
                    fixture = OwnedStarnetPinata('oasis_startup_123_1')
                    fixture.api = Mock(return_value={'message': 'ok'})
                    fixture.pinned = Mock(return_value={'Qm' + 'a' * 44})
                    fixture.opener = Mock()
                    fixture.opener.open.return_value = pinata_reply(b'{', status, **{'Content-Range': 'bytes 0-0/42'})
                    with self.assertRaisesRegex(RuntimeError, 'No new pins'):
                        fixture.__enter__()
                    fixture.api.assert_called_once_with('/data/testAuthentication')
                    self.assertEqual(fixture.preflight['failure'], 'incomplete response')

    @patch('owned_starnet_pinata.time.sleep')
    def test_gateway_retries_service_errors_but_stops_on_access_denied(self, sleep):
        from urllib.error import HTTPError
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                                     'OASIS_STARNET_PINATA_TEST_GATEWAY': 'fixture.mypinata.cloud'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
            fixture.api = Mock(return_value={'message': 'ok'})
            fixture.pinned = Mock(return_value={'Qm' + 'a' * 44})
            fixture.opener = Mock()
            fixture.opener.open.side_effect = [HTTPError('private', code, 'private', {}, None) for code in (503, 403)]
            with self.assertRaisesRegex(RuntimeError, 'dedicated, HTTP 403') as exc:
                fixture.__enter__()
            self.assertEqual(fixture.preflight, {'stage': 'gateway', 'gateway': 'dedicated', 'failure': 'HTTP 403'})
            self.assertNotIn('private', str(exc.exception))
            self.assertEqual(fixture.opener.open.call_count, 2)
            sleep.assert_called_once_with(1)
            fixture.api.assert_called_once_with('/data/testAuthentication')

    def test_pinata_classifies_gateway_denials_without_echoing_headers_or_body(self):
        from urllib.error import HTTPError
        from owned_starnet_pinata import gateway_denial_hint
        for headers, body, expected in [
            ({'cf-mitigated': 'challenge'}, b'private', 'edge-challenge'),
            ({'x-mitmproxy-blocked-reason': 'private'}, b'', 'proxy-denial'),
            ({}, b'CID private not pinned to your account', 'gateway-restricted'),
            ({}, b'Private account has been suspended', 'account-disabled'),
            ({}, b'Cloudflare Ray ID: private', 'edge-response'),
            ({}, b'Referrer not allowed: private', 'origin-policy'),
            ({}, b'{"code":"GATEWAY_RESTRICTED","message":"private"}', 'gateway-restricted'),
            ({}, b'{"error":"bandwidthLimitExceeded","account":"private"}', 'quota'),
            ({}, b'{"reason":"GATEWAY-DISABLED"}', 'gateway-disabled'),
            ({}, b'{"error":"CID_BLOCKED"}', 'content-policy'),
            ({}, b'cf-chl-private', 'edge-challenge'),
            ({}, b'X-Pinata-Gateway-Token required: private', 'gateway-key'),
            ({'Authorization': 'private'}, b'private', None),
        ]:
            denial = HTTPError('private', 403, 'private', headers, BytesIO(body))
            with denial:
                self.assertEqual(gateway_denial_hint(denial), expected)

    def test_pinata_second_inventory_probe_is_bounded_and_stops_on_access_policy(self):
        from contextlib import nullcontext
        from urllib.error import HTTPError
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                                     'OASIS_STARNET_PINATA_TEST_GATEWAY': 'fixture.mypinata.cloud'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        fixture.api = Mock(return_value={'message': 'ok'})
        fixture.pinned = Mock(return_value={'Qm' + c * 44 for c in 'abc'})
        for body, expected in [(b'', 2), (b'Gateway token required', 1)]:
            fixture.opener.open = Mock(side_effect=[
                HTTPError('private', 403, 'private', {}, BytesIO(body)),
                nullcontext(SimpleNamespace(headers={}, status=200, read=Mock(return_value=b'{')))])
            if expected == 2:
                self.assertIs(fixture.__enter__(), fixture)
            else:
                with self.assertRaisesRegex(RuntimeError, 'No new pins'):
                    fixture.__enter__()
            self.assertEqual(fixture.opener.open.call_count, expected)
            for call, c in zip(fixture.opener.open.call_args_list, 'ab'):
                request = call.args[0]
                self.assertEqual(request.full_url, 'https://fixture.mypinata.cloud/ipfs/Qm' + c * 44)
                self.assertFalse(request.has_header('Authorization'))

    def test_pinata_dedicated_denial_takes_priority_over_stale_pin(self):
        with patch.dict(os.environ, {
                'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                'OASIS_STARNET_PINATA_TEST_GATEWAY': 'test.mypinata.cloud'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
            fixture.api = Mock(return_value={'message': 'ok'})
            fixture.pinned = Mock(return_value={'Qm' + c * 44 for c in 'ab'})
            fixture.probe_pin = Mock(side_effect=['HTTP 403', 'HTTP 404'])
            with self.assertRaisesRegex(RuntimeError, 'dedicated, HTTP 403'):
                fixture.__enter__()
            self.assertEqual(fixture.preflight['failure'], 'HTTP 403')
            fixture.api.assert_called_once_with('/data/testAuthentication')

    def test_pinata_stale_pin_cannot_hide_public_denial_before_account_discovery(self):
        from contextlib import nullcontext
        from urllib.error import HTTPError
        for codes in [(403, 404), (404, 403)]:
            with self.subTest(codes=codes), patch.dict(os.environ, {
                    'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                    'OASIS_STARNET_PINATA_TEST_GATEWAY': ''}):
                fixture = OwnedStarnetPinata('oasis_startup_123_1')
                fixture.api = Mock(side_effect=[{'message': 'ok'}, {'data': {'rows': [{'domain': 'fixture'}]}}])
                fixture.pinned = Mock(return_value={'Qm' + c * 44 for c in 'ab'})
                fixture.opener.open = Mock(side_effect=[
                    HTTPError('private', code, 'private', {}, BytesIO()) for code in codes
                ] + [nullcontext(SimpleNamespace(headers={}, status=200, read=Mock(return_value=b'{')))])
                self.assertIs(fixture.__enter__(), fixture)
                requests = [call.args[0] for call in fixture.opener.open.call_args_list]
                self.assertEqual([req.host for req in requests],
                                 ['gateway.pinata.cloud', 'gateway.pinata.cloud', 'fixture.mypinata.cloud'])
                self.assertFalse(any(req.has_header('Authorization') for req in requests))
                self.assertEqual(fixture.preflight['stage'], 'readable')

    def test_pinata_reports_policy_types_without_disclosing_values(self):
        gateway_id = '271047c3-f45f-467e-bd19-fdba892bc311'
        for policy, expected in [
                ({'accessTokens': [{'value': 'private-key'}], 'allowedHosts': [],
                  'allowedIPAddresses': [{'value': 'private-ip'}]}, ['key', 'ip']),
                ({'allowedHosts': [{'value': 'private-host'}]}, ['host']),
                ({'allowedHosts': [], 'accessTokens': [], 'allowedIPAddresses': []}, []),
                (None, None)]:
            with self.subTest(expected=expected), patch.dict(os.environ, {
                    'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                    'OASIS_STARNET_PINATA_TEST_GATEWAY': ''}):
                fixture = OwnedStarnetPinata('oasis_startup_123_1')
                row = {'id': gateway_id, 'domain': 'fixture', 'restrict': True}
                details = {'data': {**row, 'settings': {'restriction_policies': policy}}}
                fixture.api = Mock(side_effect=[{'message': 'ok'}, {'data': {'rows': [row]}},
                                                details if policy is not None else OSError('private')])
                fixture.pinned = Mock(return_value={'Qm' + 'a' * 44})
                fixture.probe_pin = Mock(return_value='HTTP 403')
                with self.assertRaisesRegex(RuntimeError, 'dedicated, HTTP 403'):
                    fixture.__enter__()
                self.assertEqual(fixture.api.call_args.args, ('/v3/gateways/' + gateway_id,))
                self.assertEqual(fixture.preflight.get('accountGatewayPolicies'), expected)
                self.assertNotIn('private', str(fixture.preflight))
                self.assertNotIn(gateway_id, str(fixture.preflight))

    def test_pinata_reports_only_fixed_denial_hints_for_each_gateway(self):
        from urllib.error import HTTPError
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                                     'OASIS_STARNET_PINATA_TEST_GATEWAY': ''}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        fixture.api = Mock(side_effect=[{'message': 'ok'}, {'data': {'rows': [
            {'domain': 'fixture', 'restrict': True, 'private': 'never print'}]}}])
        fixture.pinned = Mock(return_value={'Qm' + 'a' * 44})
        fixture.opener.open = Mock(side_effect=[
            HTTPError('private', 403, 'private', {}, BytesIO(b'Bandwidth limit: private')),
            HTTPError('private', 403, 'private', {}, BytesIO(b'Gateway token required: private')),
        ])
        with self.assertRaisesRegex(RuntimeError, 'No new pins') as exc:
            fixture.__enter__()
        self.assertEqual(fixture.preflight, {
            'stage': 'gateway', 'gateway': 'dedicated', 'failure': 'HTTP 403',
            'publicDenialHint': 'quota', 'dedicatedDenialHint': 'gateway-key', 'accountGatewayRestrict': True,
        })
        self.assertNotIn('private', str(exc.exception))
        for call in fixture.opener.open.call_args_list:
            self.assertEqual(call.args[0].get_method(), 'GET')
            self.assertFalse(call.args[0].has_header('Authorization'))

    def test_pinata_discovers_only_one_valid_account_gateway_after_public_denial(self):
        from contextlib import nullcontext
        from urllib.error import HTTPError
        for domains in [['fixture'], ['other', 'fixture'], ['bad.example'], []]:
            with self.subTest(domains=domains), patch.dict(os.environ, {
                    'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                    'OASIS_STARNET_PINATA_TEST_GATEWAY': ''}):
                fixture = OwnedStarnetPinata('oasis_startup_123_1')
                fixture.api = Mock(side_effect=[{'message': 'ok'}, {'data': {'rows': [
                    {'domain': name} for name in domains]}}])
                fixture.pinned = Mock(return_value={'Qm' + 'a' * 44})
                fixture.opener = Mock()
                fixture.opener.open.side_effect = [
                    HTTPError('public', 403, 'Forbidden', {}, None),
                    nullcontext(SimpleNamespace(headers={}, status=200, read=Mock(return_value=b'{')))]
                if domains == ['fixture']:
                    self.assertIs(fixture.__enter__(), fixture)
                    request = fixture.opener.open.call_args.args[0]
                    self.assertEqual(request.host, 'fixture.mypinata.cloud')
                    self.assertFalse(request.has_header('Authorization'))
                    self.assertEqual(fixture.preflight, {'stage': 'readable', 'gateway': 'dedicated'})
                else:
                    with self.assertRaisesRegex(RuntimeError, 'No new pins'):
                        fixture.__enter__()
                    self.assertEqual(fixture.opener.open.call_count, 1)
                fixture.api.assert_called_with('/v3/ipfs/gateways')

    def test_pinata_preflight_requires_readable_content_and_never_sends_api_credentials(self):
        from contextlib import nullcontext
        for status, chunk in [(200, b''), (403, b'!'), (200, b'{')]:
            with self.subTest(status=status, chunk=chunk), patch.dict(os.environ, {
                    'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
                fixture = OwnedStarnetPinata('oasis_startup_123_1')
                fixture.api = Mock(return_value={'message': 'authenticated'})
                fixture.pinned = Mock(return_value={'Qm' + 'a' * 44})
                read = Mock(return_value=chunk)
                fixture.opener = Mock()
                fixture.opener.open.return_value = nullcontext(SimpleNamespace(headers={}, status=status, read=read))
                if status == 200 and chunk:
                    self.assertIs(fixture.__enter__(), fixture)
                else:
                    with self.assertRaisesRegex(RuntimeError, 'No new pins'):
                        fixture.__enter__()
                request = fixture.opener.open.call_args.args[0]
                self.assertEqual(request.get_method(), 'GET')
                self.assertFalse(request.has_header('Authorization'))
                if status == 200:
                    read.assert_called_once_with(1)
                else:
                    read.assert_not_called()
                fixture.api.assert_called_once_with('/data/testAuthentication')

    def test_hedera_mint_registration_declares_protocol_without_enabling_escrow(self):
        settings = {'TokenEscrowProtocol': None, 'TokenEscrowContractId': 'unused'}
        configure_mint_provider(settings, {'mirror': 'http://127.0.0.1:5551', 'consensus': '127.0.0.1:5552',
                                           'storageContractId': '0.0.4321'})
        self.assertEqual('id-bound-v1', settings['TokenEscrowProtocol'])
        self.assertEqual('', settings['TokenEscrowContractId'])
        self.assertEqual('', settings['NftEscrowContractId'])
        self.assertEqual('local', settings['Network'])
        self.assertEqual('298', settings['ChainId'])
        self.assertEqual({'127.0.0.1:5552': '0.0.3'}, settings['ConsensusNodes'])

    def test_hedera_routes_only_the_owned_network_addresses_through_web4_loopback(self):
        docker = Mock()
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'RUNNER_TEMP': os.getcwd()}):
            fixture = OwnedStarnetHedera(docker, 'oasis_startup_123_1', None)
        fixture.work = Path.cwd()
        fixture.settings = {'ownerPrivateKey': 'sensitive', 'mirror': 'wrong', 'consensus': 'wrong'}
        docker.return_value = SimpleNamespace(stdout=json.dumps([{
            'Internal': True, 'Labels': {'oasis.startup.owner': 'oasis_startup_123_1'}}]))
        def container(ip):
            return {'NetworkSettings': {'Networks': {'test-network': {'IPAddress': ip}}}}
        fixture.owned_container = Mock(side_effect=[{}, container('172.18.0.4'), {}, container('172.18.0.5')])
        settings = fixture.attach('test-network')
        self.assertEqual(settings['consensus'], '127.0.0.1:50211')
        self.assertEqual(settings['mirror'], 'http://127.0.0.1:5551')
        fixture.start_web4_relays('owned-api')
        self.assertEqual(docker.call_args.args[:5], ('exec', '-d', 'owned-api', 'node', '-e'))
        self.assertEqual(docker.call_args.args[-4:], ('owned-mint-relay', 'hedera', '172.18.0.4', '172.18.0.5'))
        self.assertNotIn('sensitive', str(docker.call_args))

    def test_hedera_web4_probe_reports_only_fixed_stage_and_never_keys(self):
        docker = Mock()
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'RUNNER_TEMP': os.getcwd()}):
            fixture = OwnedStarnetHedera(docker, 'oasis_startup_123_1', None)
        settings = {'consensus': '127.0.0.1:50211', 'storageContractId': '0.0.1010', 'collection': '0.0.1234', 'ownerPrivateKey': 'sensitive'}
        for code, stage in [(10, 'local configuration'), (11, 'SDK load'), (12, 'storage owner'),
                            (13, 'storage enumeration'), (14, 'local mirror readback'), (1, 'container process')]:
            docker.return_value = SimpleNamespace(returncode=code, stderr='sensitive')
            with self.assertRaisesRegex(RuntimeError, 'failed at ' + stage) as failure:
                fixture.verify_web4('owned-api', settings)
            self.assertNotIn('sensitive', str(failure.exception))
        docker.return_value = SimpleNamespace(returncode=0)
        fixture.verify_web4('owned-api', settings)
        self.assertEqual(docker.call_args.args[:4], ('exec', 'owned-api', 'node', '-e'))
        self.assertTrue(docker.call_args.args[-4].endswith('void verify();'))
        self.assertEqual(docker.call_args.args[-3:], ('127.0.0.1:50211', '0.0.1010', '0.0.1234'))
        self.assertNotIn('sensitive', str(docker.call_args))

    def test_hedera_compose_requires_exact_package_and_owned_id(self):
        import json
        docker = Mock()
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'RUNNER_TEMP': os.getcwd()}):
            fixture = OwnedStarnetHedera(docker, 'oasis_startup_123_1', None)
        fixture.work = fixture.temp_root / 'oasis-hedera.fixture'
        fixture.owned_ids = {'owned'}
        package = fixture.work / 'node_modules/@hashgraph/hedera-local'
        for identity, directory in [('owned', package), ('foreign', package), ('owned', fixture.work)]:
            labels = {'com.docker.compose.project.working_dir': str(directory)}
            docker.return_value.stdout = json.dumps([{'Id': identity, 'Config': {'Labels': labels}}])
            if identity == 'owned' and directory == package:
                self.assertEqual(fixture.owned_container('network-node')['Id'], identity)
            else:
                with self.assertRaisesRegex(RuntimeError, 'outside'):
                    fixture.owned_container('network-node')

    def test_hedera_requires_fresh_owned_runner_before_local_node_start(self):
        docker = Mock(return_value=SimpleNamespace(stdout='other-container'))
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'false'}):
            with self.assertRaisesRegex(RuntimeError, 'owned CI runner'):
                OwnedStarnetHedera(docker, 'oasis_startup_123_1', None)
        docker.assert_not_called()
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'RUNNER_TEMP': os.getcwd()}):
            fixture = OwnedStarnetHedera(docker, 'oasis_startup_123_1', None)
            with self.assertRaisesRegex(RuntimeError, 'before any other test container'):
                fixture.__enter__()
        docker.assert_called_once_with('ps', '-aq')

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_cleanup_requires_baseline_readback_without_repeating_deletes(self, sleep):
        existing, nft, geo = ('Qm' + c * 44 for c in 'abc')
        for recovered in (False, True):
            with self.subTest(recovered=recovered), patch.dict(os.environ, {
                    'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
                fixture = OwnedStarnetPinata('oasis_startup_123_1')
                fixture.baseline = {existing}
                fixture.api = Mock(return_value=202)
                fixture.contains_marker = Mock(side_effect={nft: 'NFT', geo: 'GeoNFT'}.__getitem__)
                fixture.pinned = Mock(side_effect=[{existing, nft, geo}, set()] +
                                      ([{existing}] if recovered else [set()] * 4))
                if recovered:
                    fixture.__exit__(None, None, None)
                    self.assertEqual(fixture.remaining, 0)
                    self.assertEqual(fixture.pinned.call_count, 3)
                else:
                    with self.assertRaisesRegex(RuntimeError, 'could not verify'):
                        fixture.__exit__(None, None, None)
                    self.assertIsNone(fixture.remaining)
                self.assertEqual(fixture.api.call_count, 2)
                for cid in (nft, geo):
                    fixture.api.assert_any_call('/pinning/unpin/' + cid, method='DELETE')

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_cleanup_preserves_existing_and_foreign_content(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        existing, owned, foreign = 'Qm' + 'a' * 44, 'Qm' + 'b' * 44, 'Qm' + 'c' * 44
        from contextlib import nullcontext
        fixture.opener = Mock()
        fixture.opener.open.return_value = nullcontext(SimpleNamespace(headers={}, status=200, read=Mock(return_value=b'{')))
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 200])
        fixture.pinned = Mock(side_effect=[{existing}] + [{existing, owned, foreign}] * 5 + [{existing, foreign}])
        fixture.contains_marker = Mock(side_effect=lambda cid: 'NFT' if cid == owned else False)
        with fixture:
            pass
        fixture.api.assert_any_call('/pinning/unpin/' + owned, method='DELETE')
        self.assertEqual(2, fixture.api.call_count)
        self.assertEqual({'ownedUnpinned': 1, 'ownedRemaining': 0, 'unverifiedCandidates': 0, 'bothMetadataTypes': False}, fixture.proof())

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_pending_removal_must_disappear_without_repeating_delete(self, sleep):
        for removed in (True, False):
            with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
                fixture = OwnedStarnetPinata('oasis_startup_123_1')
            owned = 'Qm' + 'b' * 44
            fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 202])
            fixture.pinned = Mock(side_effect=[set()] + [{owned}] * 6 + ([set()] if removed else [{owned}] * 4))
            fixture.contains_marker = Mock(return_value='NFT')
            if removed:
                with fixture:
                    pass
            else:
                with self.assertRaises(RuntimeError), fixture:
                    pass
            self.assertEqual(2, fixture.api.call_count)
            self.assertEqual(0 if removed else 1, fixture.remaining)

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_delayed_inventory_and_gateway(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        first, second, foreign = ('Qm' + letter * 44 for letter in 'abc')
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 200, 202])
        fixture.pinned = Mock(side_effect=[set(), {foreign}, {foreign, first}, OSError(),
                                          {foreign, first, second}, {foreign}])
        fixture.contains_marker = Mock(side_effect=[False, OSError(), 'NFT', 'GeoNFT'])
        with fixture:
            pass
        self.assertEqual(4, fixture.contains_marker.call_count)
        self.assertEqual(3, fixture.api.call_count)
        for cid in (first, second):
            fixture.api.assert_any_call('/pinning/unpin/' + cid, method='DELETE')
        self.assertTrue(fixture.proof()['bothMetadataTypes'])
        self.assertEqual(0, fixture.remaining)

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_retries_incomplete_gateway_json_before_classifying_a_pin(self, sleep):
        import json
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        cid = 'Qm' + 'a' * 44
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 202])
        fixture.pinned = Mock(side_effect=[set()] + [{cid}] * 5 + [set()])
        valid = json.dumps({'title': 'Track 11 private NFT ' + str(fixture.title_ids['NFT']),
                            'description': 'Owned STARNET mint verification ' + fixture.marker}).encode()
        fixture.opener.open = Mock(side_effect=[pinata_reply(valid[:-1]), pinata_reply(valid)])
        with fixture:
            pass
        self.assertEqual(2, fixture.opener.open.call_count)
        fixture.api.assert_called_with('/pinning/unpin/' + cid, method='DELETE')
        self.assertEqual(1, fixture.unpinned)
        self.assertEqual(0, fixture.remaining)
        self.assertFalse(fixture.proof()['bothMetadataTypes'])

    def test_pinata_browser_invalid_json_never_authorizes_cleanup(self):
        import json
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        cid = 'Qm' + 'a' * 44
        owned = json.dumps({'title': 'Track 11 private NFT ' + fixture.title_ids['NFT'],
                            'description': 'Owned STARNET mint verification ' + fixture.marker})
        for body in [owned.encode('utf-16'), owned.encode('utf-32'),
                     *(('{"score":' + value + ',' + owned[1:]).encode() for value in ['NaN', 'Infinity', '-Infinity'])]:
            with self.subTest(prefix=body[:10]):
                fixture.opener.open = Mock(return_value=pinata_reply(body))
                with self.assertRaisesRegex(RuntimeError, 'complete metadata'):
                    fixture.contains_marker(cid)
        fixture.opener.open = Mock(return_value=pinata_reply(owned.encode('utf-8-sig')))
        self.assertEqual('NFT', fixture.contains_marker(cid))

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_ambiguous_title_is_never_deleted(self, sleep):
        import json
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        cid = 'Qm' + 'a' * 44
        fixture.api = Mock(return_value={'message': 'authenticated'})
        fixture.pinned = Mock(side_effect=[set()] + [{cid}] * 6)
        owned = json.dumps({'title': 'Track 11 private NFT ' + fixture.title_ids['NFT'],
                            'description': 'Owned STARNET mint verification ' + fixture.marker})
        ambiguous = ('{"title":"another upload",' + owned[1:]).encode()
        fixture.opener.open = Mock(side_effect=[pinata_reply(ambiguous), pinata_reply(owned.encode())])
        with self.assertRaisesRegex(RuntimeError, 'pending=1, matched=0'), fixture:
            pass
        fixture.opener.open.assert_called_once()
        fixture.api.assert_called_once_with('/data/testAuthentication')
        self.assertEqual(1, fixture.proof()['unverifiedCandidates'])

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_requires_both_verified_metadata_types(self, sleep):
        import json
        from uuid import uuid4
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        first, second = 'Qm' + 'a' * 44, 'Qm' + 'b' * 44
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 202, 200])
        quoted, wrong_title, wrong_description = ('Qm' + letter * 44 for letter in 'cde')
        foreign = {quoted, wrong_title, wrong_description}
        fixture.pinned = Mock(side_effect=[set(), {first, second} | foreign, OSError(), foreign])
        def metadata(request, timeout):
            kind = 'GeoNFT' if request.full_url.endswith(second) else 'NFT'
            data = {'title': f'Track 11 private {kind} {fixture.title_ids[kind]}',
                    'description': 'Owned STARNET mint verification ' + fixture.marker}
            if request.full_url.endswith(quoted):
                data = {'comments': [fixture.marker]}
            elif request.full_url.endswith(wrong_title):
                data['title'] = f'Track 11 private NFT {uuid4()}'
            elif request.full_url.endswith(wrong_description):
                data['description'] += ' quoted'
            return pinata_reply(json.dumps(data).encode())
        fixture.opener.open = Mock(side_effect=metadata)
        with fixture:
            pass
        self.assertTrue(fixture.proof()['bothMetadataTypes'])
        self.assertEqual(2, fixture.unpinned)
        self.assertEqual(3, fixture.api.call_count)
        for cid in (first, second):
            fixture.api.assert_any_call('/pinning/unpin/' + cid, method='DELETE')
        self.assertEqual(0, fixture.remaining)

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_duplicate_metadata_fails_after_cleaning_every_owned_pin(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        cids = {'Qm' + letter * 44 for letter in 'abc'}
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 200, 200, 202])
        fixture.pinned = Mock(side_effect=[set(), cids, set()])
        fixture.contains_marker = Mock(side_effect=['NFT', 'GeoNFT', 'NFT'])
        with self.assertRaisesRegex(RuntimeError, 'multiple owned pins'), fixture:
            pass
        for cid in cids:
            fixture.api.assert_any_call('/pinning/unpin/' + cid, method='DELETE')
        self.assertEqual(3, fixture.unpinned)
        self.assertEqual(0, fixture.remaining)

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_cleanup_after_public_denial_still_requires_both_markers(self, sleep):
        from urllib.error import HTTPError
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token',
                                     'OASIS_STARNET_PINATA_TEST_GATEWAY': ''}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        first, second, foreign = ('Qm' + letter * 44 for letter in 'abc')
        inventory = {first, second, foreign}
        fixture.pinned = Mock(side_effect=[set(), inventory, inventory, {foreign}])
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, {'data': {'rows': [{'domain': 'fixture'}]}},
                                        202, 200])

        def gateway(request, timeout):
            self.assertFalse(request.has_header('Authorization'))
            if request.host == 'gateway.pinata.cloud':
                raise HTTPError('public', 403, 'Forbidden', {}, None)
            self.assertEqual(request.host, 'fixture.mypinata.cloud')
            cid = request.full_url.rsplit('/', 1)[-1]
            kind = 'GeoNFT' if cid == second else 'NFT'
            return pinata_reply(json.dumps({
                'title': f'Track 11 private {kind} ' + fixture.title_ids[kind],
                'description': 'Owned STARNET mint verification ' + ('foreign' if cid == foreign else fixture.marker),
            }).encode())

        fixture.opener.open = Mock(side_effect=gateway)
        with fixture:
            pass
        self.assertEqual(fixture.api.call_args_list[1].args, ('/v3/ipfs/gateways',))
        deletes = [call.args[0] for call in fixture.api.call_args_list if call.kwargs.get('method') == 'DELETE']
        self.assertCountEqual(deletes, ['/pinning/unpin/' + first, '/pinning/unpin/' + second])
        self.assertEqual(fixture.proof(), {'ownedUnpinned': 2, 'ownedRemaining': 0, 'unverifiedCandidates': 0,
                                           'bothMetadataTypes': True})

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_gateway_recovers_during_removal_readback(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        first, second = ('Qm' + letter * 44 for letter in 'ab')
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 200, 202])
        fixture.pinned = Mock(side_effect=[set()] + [{first, second}] * 5 + [{second}, set()])
        remaining = [OSError()] * 5 + ['GeoNFT']

        def verify(cid):
            if cid == first:
                return 'NFT'
            result = remaining.pop(0)
            if isinstance(result, OSError):
                raise result
            return result

        fixture.contains_marker = Mock(side_effect=verify)
        with fixture:
            pass
        self.assertTrue(fixture.proof()['bothMetadataTypes'])
        self.assertEqual(3, fixture.api.call_count)
        self.assertEqual(8, fixture.pinned.call_count)
        for cid in (first, second):
            fixture.api.assert_any_call('/pinning/unpin/' + cid, method='DELETE')

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_late_duplicate_cannot_pass_cleanup(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        first, second, late, foreign = ('Qm' + letter * 44 for letter in 'abcd')
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 200, 200, 202])
        fixture.pinned = Mock(side_effect=[set(), {first, second}, {late, foreign}, {late, foreign}, {foreign}])
        fixture.contains_marker = Mock(side_effect={first: 'NFT', second: 'GeoNFT', late: 'NFT', foreign: False}.get)
        with self.assertRaisesRegex(RuntimeError, 'multiple owned pins'), fixture:
            pass
        self.assertEqual(4, fixture.contains_marker.call_count)
        self.assertEqual(4, fixture.api.call_count)
        for cid in (first, second, late):
            fixture.api.assert_any_call('/pinning/unpin/' + cid, method='DELETE')
        self.assertEqual(0, fixture.remaining)

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_unverified_late_pin_is_not_deleted_or_counted_as_clean(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        first, second, unknown = ('Qm' + letter * 44 for letter in 'abc')
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 200, 202])
        fixture.pinned = Mock(side_effect=[set(), {first, second}, {unknown}] + [set()] * 4)
        fixture.contains_marker = Mock(side_effect=['NFT', 'GeoNFT', OSError()])
        with self.assertRaisesRegex(RuntimeError, 'pending=1, matched=2'), fixture:
            pass
        self.assertEqual(3, fixture.contains_marker.call_count)
        self.assertEqual(3, fixture.api.call_count)
        self.assertEqual(1, fixture.proof()['unverifiedCandidates'])

    @patch('owned_starnet_pinata.time.sleep')
    def test_pinata_unavailable_final_inventory_cannot_confirm_cleanup(self, sleep):
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'OASIS_STARNET_PINATA_TEST_JWT': 'fake.test.token'}):
            fixture = OwnedStarnetPinata('oasis_startup_123_1')
        first, second = 'Qm' + 'a' * 44, 'Qm' + 'b' * 44
        fixture.api = Mock(side_effect=[{'message': 'authenticated'}, 200, 200])
        fixture.pinned = Mock(side_effect=[set(), {first, second}] + [OSError()] * 5)
        fixture.contains_marker = Mock(side_effect=['NFT', 'GeoNFT'])
        with self.assertRaisesRegex(RuntimeError, 'cleanup'), fixture:
            pass
        self.assertEqual(3, fixture.api.call_count)
        self.assertIsNone(fixture.remaining)

    def test_solana_verifies_dumped_program_on_loopback_and_removes_readback(self):
        with TemporaryDirectory() as directory:
            work = Path(directory)
            output = work / 'metaplex-readback.so'
            expected = sha256(b'program').hexdigest()

            def dump(*args, timeout):
                self.assertEqual(args, ('exec', 'owned', '/owned/solana-release/bin/solana', 'program', 'dump',
                                       '--url', f'http://127.0.0.1:{RPC_PORT}', METAPLEX, '/owned/' + output.name))
                output.write_bytes(b'program')

            verify_metaplex_binary(dump, 'owned', work, expected)
            self.assertFalse(output.exists())
            with self.assertRaisesRegex(RuntimeError, 'exact downloaded'):
                verify_metaplex_binary(dump, 'owned', work, sha256(b'other').hexdigest())
            self.assertFalse(output.exists())
            output.write_bytes(b'preexisting')
            with self.assertRaisesRegex(RuntimeError, 'existing'):
                verify_metaplex_binary(dump, 'owned', work, expected)
            self.assertEqual(output.read_bytes(), b'preexisting')

    def test_solana_uses_container_compatible_validator_and_cli(self):
        setup = (Path(__file__).parent / 'Fixtures/StarnetMint/prepare-solana.sh').read_text()
        self.assertIn('/v3.0.14/solana-release-x86_64-unknown-linux-gnu.tar.bz2', setup)
        version = setup.split('/releases/download/v', 1)[1].split('/', 1)[0]
        self.assertIn(f"--version | grep -F 'solana-test-validator {version} (src:f516a892;'", setup)
        self.assertIn('65614325423316a48f57f1ceeaa91ca78f4516e165e305b38c01873cf8c6b8b4', setup)
        self.assertIn('sha256sum --check', setup)
        import inspect
        launch = inspect.getsource(provision_solana)
        for option in ('--privileged', '--security-opt', '--rpc-pubsub-worker-threads',
                       '--rpc-pubsub-notification-threads'):
            self.assertNotIn(option, launch)

    def test_solana_key_encoding_keeps_leading_zero_bytes(self):
        self.assertEqual('112', base58_encode(bytes([0, 0, 1])))
        self.assertEqual('1Ldp', base58_encode(bytes([0, 1, 2, 3])))


if __name__ == '__main__':
    unittest.main()
