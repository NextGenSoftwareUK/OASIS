"""Lock the actual cloud startup health probe's readiness/error boundary."""
import ast
import os
from pathlib import Path
import subprocess
import unittest


class StartupProbeTests(unittest.TestCase):
    def test_starnet_web5_request_budget_is_scoped_to_the_owned_dna_copy(self):
        import json
        import runpy

        file = Path(__file__).with_name('qualify_web4_combined_startup.py')
        startup = runpy.run_path(str(file))
        env = startup['configuration'](file.resolve().parents[2], 'mongodb://owned-mongo:27017',
                                       'oasis_startup_1_1', starnet=True)
        web4_rate = json.loads(env['OASIS_DNA_JSON'])['OASIS']['Security']['RateLimiting']
        web5_rate = startup['starnet_web5_dna'](env)['OASIS']['Security']['RateLimiting']
        self.assertEqual(web5_rate, {**web4_rate, 'RequestsPerWindow': 1200})
        self.assertTrue(web5_rate['Enabled'])
        original = file.resolve().parents[2] / 'OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json'
        defaults = json.loads(original.read_text(encoding='utf-8-sig'))['OASIS']['Security']['RateLimiting']
        self.assertEqual(web4_rate, {**defaults, 'RequestsPerWindow': 300})
        self.assertTrue(web4_rate['Enabled'])
        self.assertEqual(defaults['RequestsPerWindow'], 100)
        self.assertEqual(json.loads(env['OASIS_DNA_JSON'])['OASIS']['Security']['RateLimiting'], web4_rate)

    def test_starnet_reserves_extra_browser_time_only_for_full_visual_reviews(self):
        import runpy
        probe = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))
        for flags, expected in [
                ({'STARNET_FUNCTIONAL_ONLY': '0'}, [('smoke', 900), ('browser', 5400)]),
                ({'STARNET_FUNCTIONAL_ONLY': '1'}, [('smoke', 900), ('browser', 4800)]),
                ({'STARNET_FUNCTIONAL_ONLY': '0', 'OASIS_STARTUP_STARNET_PINATA': 'true'}, [('browser', 600)])]:
            calls = []

            def runner(command, environment, timeout):
                calls.append((command[-1], timeout))
                return subprocess.CompletedProcess(command, 0, '', '')

            probe['run_starnet_checks'](['owned-fixture'], flags, runner=runner)
            self.assertEqual(calls, expected)

    def test_starnet_qualifies_both_phases_when_smoke_times_out(self):
        import runpy
        from subprocess import CompletedProcess

        probe = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))
        calls = []

        def runner(command, _, timeout):
            calls.append((command[-1], timeout))
            if command[-1] == 'smoke':
                raise probe['OwnedProcessDeadline']('fixture exceeded its deadline')
            return CompletedProcess(command, 0, '', '')

        result = probe['run_starnet_checks'](['owned-fixture'], {}, runner=runner)
        self.assertEqual(calls, [('smoke', 900), ('browser', 4800)])
        self.assertEqual(result['smoke']['status'], 'timed-out')
        self.assertEqual(result['browser']['status'], 'passed')

    def test_resend_qualification_runs_only_the_browser_phase(self):
        import runpy
        from subprocess import CompletedProcess

        probe = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))
        calls = []
        def runner(command, environment, timeout):
            calls.append((command[-1], timeout))
            return CompletedProcess(command, 0, '', '')
        result = probe['run_starnet_checks'](['owned-fixture'], {'OASIS_STARTUP_STARNET_EMAIL': 'true'}, runner=runner)
        self.assertEqual(calls, [('browser', 600)])
        self.assertEqual(result['browser']['status'], 'passed')

    def test_starnet_plans_isolated_from_mint_and_signup(self):
        import runpy
        run_checks = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))['run_starnet_checks']
        calls = []
        def runner(command, environment, timeout):
            calls.append((command[-1], timeout))
            return subprocess.CompletedProcess(command, 0, '', '')
        plans = {'OASIS_STARTUP_STARNET_PLANS': 'true'}
        result = run_checks(['owned-fixture'], plans, runner=runner)
        self.assertEqual(calls, [('browser', 1200)])
        self.assertEqual(result['browser']['status'], 'passed')
        for other in ('EMAIL', 'PUSH', 'MINT_SANDBOX', 'PINATA', 'HEDERA'):
            with self.assertRaises(RuntimeError):
                run_checks(['owned-fixture'], {**plans, 'OASIS_STARTUP_STARNET_' + other: 'true'}, runner=runner)
        self.assertEqual(len(calls), 1)

    def test_starnet_starts_without_unconfigured_metered_storage_admission(self):
        import json
        import runpy
        file = Path(__file__).resolve().with_name('qualify_web4_combined_startup.py')
        configure = runpy.run_path(str(file))['configuration']
        root = file.parents[2]
        env = configure(root, 'mongodb://owned-mongo:27017', 'oasis_startup_1_1', starnet=True)
        self.assertEqual(env['SUBSCRIPTION_USAGE_ENABLED'], 'false')
        self.assertNotIn('PREPARED_STORAGE_ADMISSION_JSON', env)
        dna_path = root / 'OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json'
        default_storage = json.loads(dna_path.read_text(encoding='utf-8-sig'))['OASIS']['StorageProviders']
        configured_storage = json.loads(env['OASIS_DNA_JSON'])['OASIS']['StorageProviders']
        self.assertEqual(configured_storage['MongoDBOASIS']['DBName'], default_storage['MongoDBOASIS']['DBName'])
        self.assertEqual(env['SUBSCRIPTION_MONGODB_DATABASE'], configured_storage['MongoDBOASIS']['DBName'])
        self.assertEqual(env['SUBSCRIPTION_OUTBOX_DATABASE'], configured_storage['MongoDBOASIS']['DBName'])
        self.assertEqual(configured_storage['MongoDBOASIS']['ConnectionString'], 'mongodb://owned-mongo:27017')

    def test_web4_startup_diagnostic_retains_types_and_frames_without_log_payloads(self):
        import runpy
        probe = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))
        log = (
            'Unhandled exception. System.InvalidOperationException: protected message\n'
            ' ---> MongoDB.Driver.MongoConfigurationException: protected connection\n'
            '   at NextGenSoftware.OASIS.API.Web.Startup.Configure(String protectedArgument) in /protected/path\n'
            '   at System.Environment.FailFast(String protectedArgument)\n'
        )
        self.assertEqual(probe['startup_failure_summary']({'ExitCode': 134, 'OOMKilled': False}, log), {
            'exitCode': 134, 'outOfMemory': False,
            'exceptionTypes': ['System.InvalidOperationException', 'MongoDB.Driver.MongoConfigurationException'],
            'applicationFrames': ['NextGenSoftware.OASIS.API.Web.Startup.Configure'],
        })


    def test_sandbox_browser_configuration_admits_only_owned_stores(self):
        import json
        import runpy
        root = Path(__file__).resolve().parents[2]
        startup = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))
        marker = 'oasis_startup_1_1'
        mongo_uri = 'mongodb://mongo:27017/?replicaSet=rs0'
        env = startup['configuration'](root, mongo_uri, marker, 'cql-api')
        startup['configure_sandbox_browser'](env, marker, 'owned-ci-password')
        oasis = json.loads(env['OASIS_DNA_JSON'])['OASIS']
        providers = ['MongoDBOASIS', 'SQLLiteDBOASIS', 'Neo4jOASIS']
        self.assertEqual(providers, oasis['Sandbox']['Providers'].split(','))
        self.assertTrue(oasis['Security']['RateLimiting']['Enabled'])
        self.assertEqual(300, oasis['Security']['RateLimiting']['RequestsPerWindow'])
        self.assertEqual(0, oasis['Security']['RateLimiting']['QueueLimit'])
        self.assertEqual(providers, oasis['OASISHyperDriveConfig']['EnabledProviders'])
        self.assertEqual(providers, oasis['OASISHyperDriveConfig']['AutoReplicationProviders'])
        storage = oasis['StorageProviders']
        self.assertEqual(mongo_uri, storage['MongoDBOASIS']['ConnectionString'])
        self.assertEqual('bolt://neo4j:7687', storage['Neo4jOASIS']['ConnectionString'])
        self.assertEqual('Data Source=/tmp/' + marker + '_sandbox.sqlite;Pooling=False',
                         storage['SQLLiteDBOASIS']['ConnectionString'])
        admission = json.loads(env['PREPARED_STORAGE_ADMISSION_JSON'])
        self.assertEqual(providers, admission['ordinaryProviders'])
        self.assertEqual(providers, [row['provider'] for row in admission['queryTariffs']])
        self.assertCountEqual(
            [(provider, operation) for provider in providers
             for operation in ('LoadHolon', 'SaveHolon', 'SaveHolons')],
            [(row['provider'], row['operation']) for row in admission['storageTariffs']],
        )
        self.assertEqual({'/api/data/query-cql', '/api/data/query-cql/federation', '/api/data/save-holon'},
                         {route['path'] for route in admission['routes']})
        self.assertEqual({'api.request'}, {route['policy']['meterCategory'] for route in admission['routes']})
        self.assertFalse(oasis['NativeImport']['AllowPrivateAddresses'])
        for key in ('SUBSCRIPTION_MONGODB_CONNECTION_STRING', 'SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING'):
            self.assertEqual(mongo_uri, env[key])

        import base64
        source_providers = ['EOSIOOASIS', 'TONOASIS', 'HashgraphOASIS', 'TelosOASIS',
                            'StellarOASIS', 'AlgorandOASIS', 'BitcoinOASIS', 'ArweaveOASIS',
                            'ZcashOASIS', 'RadixOASIS', 'ActivityPubOASIS', 'XRPLOASIS', 'AptosOASIS',
                            'CardanoOASIS', 'StarknetOASIS', 'ElrondOASIS',
                            'BlockStackOASIS', 'CelestiaOASIS', 'AkashOASIS',
                            'FilecoinOASIS', 'BittensorOASIS', 'EclipseOASIS', 'AbstractOASIS', 'ZkSyncOASIS',
                            'SeiOASIS', 'BerachainOASIS', 'StoryProtocolOASIS',
                            'BlueSkyOASIS', 'MatrixOASIS', 'ENSOASIS',
                            'ChainLinkOASIS', 'BlockscoutOASIS', 'ThreeFoldOASIS',
                            'NostrOASIS', 'ChainflipOASIS', 'RitualOASIS',
                            'HyperlaneOASIS', 'QuestDBOASIS', 'WormholeOASIS',
                            'MidenOASIS', 'EspressoSystemsOASIS', 'AxelarOASIS',
                            'EigenLayerOASIS', 'FhenixOASIS', 'LayerZeroV2OASIS', 'StargateOASIS', 'deBridgeOASIS', 'ConnextOASIS', 'SynapseOASIS', 'ENSOffchainOASIS',
                            'HolonymOASIS', 'SelfProtocolOASIS', 'SubqueryOASIS', 'DecentralandOASIS', 'CivicOASIS',
                            'MapLibreOASIS', 'OracleObjectStorageOASIS',
                            'ProofOfHumanityOASIS', 'CloudinaryOASIS']
        selected = ['TelosOASIS', 'StellarOASIS']
        focused_env = env.copy()
        focused = startup['configure_public_browser'](focused_env, selected)
        self.assertEqual(selected, [profile['provider'] for profile in focused])
        self.assertNotIn('CQL_EOSIO_PUBLIC_SOURCE_JSON', focused_env)
        self.assertNotIn('CQL_TON_PUBLIC_SOURCE_JSON', focused_env)
        self.assertNotIn('CQL_ALGORAND_PUBLIC_SOURCE_JSON', focused_env)
        dapr_env = env.copy()
        dapr_plan = {'schema': 1, 'prefix': '12345678-1234-1234-1234-123456789ab',
                     'readerPassword': 'a' * 64, 'sidecarToken': 'b' * 64}
        dapr_profile, = startup['configure_public_browser'](dapr_env, ['DaprOASIS'], dapr_plan=dapr_plan)
        self.assertEqual([dapr_plan['prefix'] + tail for tail in 'e12'], dapr_profile['keys'])
        self.assertEqual({'DaprOASIS': dapr_profile['keys']}, json.loads(dapr_env['CQL_PUBLIC_READ_CATALOGUES_JSON']))
        self.assertEqual('http://127.0.0.1:54862/', dapr_env['CQL_DAPR_QUERY_GRPC_ENDPOINT'])
        self.assertEqual(dapr_profile['keys'][0], dapr_env['CQL_DAPR_QUERY_PROBE_ID'])
        nats_env = env.copy()
        nats_ids = ['12345678-1234-1234-1234-123456789ab' + tail for tail in '123']
        nats_seed = (json.dumps({'ids': nats_ids}), '{}')
        nats_profile, = startup['configure_public_browser'](nats_env, ['NATSJetStreamOASIS'], nats_seed=nats_seed)
        self.assertEqual(nats_ids, nats_profile['keys'])
        self.assertEqual({'NATSJetStreamOASIS': nats_ids}, json.loads(nats_env['CQL_PUBLIC_READ_CATALOGUES_JSON']))
        status_ids = ['101', '102', '103']
        profiles = startup['configure_public_browser'](env, source_providers, mastodon_ids=status_ids)
        profile_by_provider = {profile['provider']: profile for profile in profiles}
        self.assertTrue(json.loads(env['OASIS_DNA_JSON'])['OASIS']['NativeImport']['AllowPrivateAddresses'])
        admission = json.loads(env['PREPARED_STORAGE_ADMISSION_JSON'])
        self.assertEqual(providers, admission['ordinaryProviders'])
        self.assertEqual(source_providers, admission['queryOnlyProviders'])
        self.assertEqual(source_providers, [profile['provider'] for profile in profiles])
        self.assertEqual(providers + source_providers, [row['provider'] for row in admission['queryTariffs']])
        eosio = json.loads(env['CQL_EOSIO_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://vaulta.greymass.com/', eosio['apiUrl'])
        self.assertEqual(eosio['accounts'], profile_by_provider['EOSIOOASIS']['keys'])
        ton = json.loads(env['CQL_TON_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://toncenter.com/api/v2/', ton['restUrl'])
        self.assertEqual(-239, ton['globalId'])
        self.assertEqual([102765318, 102765319, 102765320], [block['seqno'] for block in ton['blocks']])
        self.assertEqual([block['rootHash'] for block in ton['blocks']], profile_by_provider['TONOASIS']['keys'])
        hedera = json.loads(env['CQL_HEDERA_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://mainnet.mirrornode.hedera.com/api/v1/', hedera['mirrorUrl'])
        self.assertEqual('LatestIndexed', hedera['consistency'])
        self.assertEqual(['0.0.2', '0.0.3', '0.0.98'], hedera['accounts'])
        self.assertEqual(hedera['accounts'], profile_by_provider['HashgraphOASIS']['keys'])
        telos = json.loads(env['CQL_TELOS_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://rpc.telos.net/', telos['rpcUrl'])
        self.assertEqual('0x28', telos['chainId'])
        self.assertEqual([f'0x{value:040x}' for value in (1, 2, 3)], telos['addresses'])
        self.assertEqual(telos['addresses'], profile_by_provider['TelosOASIS']['keys'])
        stellar = json.loads(env['CQL_STELLAR_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://horizon.stellar.org/', stellar['horizonUrl'])
        self.assertEqual([65247993, 65247992, 65247991], [row['sequence'] for row in stellar['ledgers']])
        self.assertEqual([str(row['sequence']) for row in stellar['ledgers']], profile_by_provider['StellarOASIS']['keys'])
        for row in stellar['ledgers']:
            self.assertRegex(row['hash'], r'^[0-9a-f]{64}$')
        algorand = json.loads(env['CQL_ALGORAND_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://mainnet-api.algonode.cloud/', algorand['algodUrl'])
        self.assertEqual('https://mainnet-idx.algonode.cloud/', algorand['indexerUrl'])
        self.assertEqual('mainnet-v1.0', algorand['genesisId'])
        self.assertEqual(algorand['accounts'], profile_by_provider['AlgorandOASIS']['keys'])
        for address in algorand['accounts']:
            self.assertRegex(address, r'^[A-Z2-7]{58}$')
        bitcoin = json.loads(env['CQL_BITCOIN_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://blockstream.info/api/', bitcoin['rpcUrl'])
        self.assertEqual(bitcoin['genesisHash'], bitcoin['blockHashes'][0])
        self.assertEqual(bitcoin['blockHashes'], profile_by_provider['BitcoinOASIS']['keys'])
        for block_hash in bitcoin['blockHashes']:
            self.assertRegex(block_hash, r'^[0-9a-f]{64}$')
        arweave = json.loads(env['CQL_ARWEAVE_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://arweave.net/', arweave['restUrl'])
        self.assertEqual('arweave.N.1', arweave['network'])
        self.assertEqual(arweave['blockHashes'], profile_by_provider['ArweaveOASIS']['keys'])
        for block_hash in arweave['blockHashes']:
            self.assertRegex(block_hash, r'^[A-Za-z0-9_-]{64}$')
        zcash = json.loads(env['CQL_ZCASH_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://api.zecblock.com/', zcash['apiUrl'])
        self.assertEqual([1, 2, 3], [row['height'] for row in zcash['blocks']])
        self.assertEqual([row['hash'] for row in zcash['blocks']], profile_by_provider['ZcashOASIS']['keys'])
        for row in zcash['blocks']:
            self.assertRegex(row['hash'], r'^[0-9a-f]{64}$')
        radix = json.loads(env['CQL_RADIX_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://mainnet.radixdlt.com/', radix['gatewayUrl'])
        self.assertEqual(1, radix['networkId'])
        self.assertEqual('PerQueryLedgerState', radix['consistency'])
        self.assertEqual(radix['resources'], profile_by_provider['RadixOASIS']['keys'])
        activity_settings = json.loads(env['OASIS_DNA_JSON'])['OASIS']['StorageProviders']['ActivityPubOASIS']
        self.assertEqual({'BaseUrl': 'https://mastodon.social/', 'EnableCqlStatusKeySets': True}, activity_settings)
        self.assertEqual(status_ids, profile_by_provider['ActivityPubOASIS']['keys'])
        self.assertEqual('MastodonStatusId', profile_by_provider['ActivityPubOASIS']['metadataKey'])
        xrpl = json.loads(env['CQL_XRPL_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://s2.ripple.com:51234/', xrpl['rpcUrl'])
        self.assertEqual(0, xrpl['networkId'])
        self.assertEqual(xrpl['ledgerHashes'], profile_by_provider['XRPLOASIS']['keys'])
        for ledger_hash in xrpl['ledgerHashes']:
            self.assertRegex(ledger_hash, r'^[0-9A-F]{64}$')
        aptos = json.loads(env['CQL_APTOS_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://api.mainnet.aptoslabs.com/v1/', aptos['restUrl'])
        self.assertEqual(1, aptos['chainId'])
        self.assertEqual('PerQueryLedgerVersion', aptos['consistency'])
        self.assertEqual(aptos['accounts'], profile_by_provider['AptosOASIS']['keys'])
        cardano = json.loads(env['CQL_CARDANO_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://api.koios.rest/api/v1/', cardano['restUrl'])
        self.assertEqual('764824073', cardano['networkMagic'])
        self.assertEqual(cardano['blockHashes'], profile_by_provider['CardanoOASIS']['keys'])
        for block_hash in cardano['blockHashes']:
            self.assertRegex(block_hash, r'^[0-9a-f]{64}$')
        starknet = json.loads(env['CQL_STARKNET_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://starknet-rpc.publicnode.com/', starknet['rpcUrl'])
        self.assertEqual(starknet['blockHashes'], profile_by_provider['StarknetOASIS']['keys'])
        for block_hash in [starknet['genesisHash'], *starknet['blockHashes']]:
            self.assertRegex(block_hash, r'^0x[0-9a-f]{1,64}$')
        elrond = json.loads(env['CQL_ELROND_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://api.multiversx.com/', elrond['apiUrl'])
        self.assertEqual('1', elrond['chainId'])
        self.assertEqual('LatestIndexed', elrond['consistency'])
        self.assertEqual(elrond['addresses'], profile_by_provider['ElrondOASIS']['keys'])
        for address in elrond['addresses']:
            self.assertRegex(address, r'^erd1[a-z0-9]{58}$')
        stacks = json.loads(env['CQL_STACKS_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://api.hiro.so/', stacks['apiUrl'])
        self.assertEqual(stacks['principals'], profile_by_provider['BlockStackOASIS']['keys'])
        self.assertEqual(['SP000000000000000000002Q6VF78',
                          'SP000000000000000000002Q6VF78.pox-4',
                          'SP000000000000000000002Q6VF78.pox-5'], stacks['principals'])
        celestia = json.loads(env['CQL_CELESTIA_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://public-endpoint.celestia-mainnet.quiknode.pro/', celestia['rpcUrl'])
        self.assertEqual('celestia', celestia['chainId'])
        self.assertEqual(['15521793', '15521794', '15521795'], profile_by_provider['CelestiaOASIS']['keys'])
        for header in celestia['headers'].values():
            self.assertRegex(header, r'^[0-9A-F]{64}$')
        akash = json.loads(env['CQL_AKASH_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://console-api.akash.network/', akash['apiUrl'])
        self.assertEqual(akash['providerOwners'], profile_by_provider['AkashOASIS']['keys'])
        for address in akash['providerOwners']:
            self.assertRegex(address, r'^akash1[a-z0-9]{38}$')
        filecoin = json.loads(env['CQL_FILECOIN_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://api.node.glif.io/rpc/v1', filecoin['rpcUrl'])
        self.assertEqual('0x13a', filecoin['chainId'])
        self.assertEqual([f'0x{value:040x}' for value in (1, 2, 3)], filecoin['addresses'])
        self.assertEqual(filecoin['addresses'], profile_by_provider['FilecoinOASIS']['keys'])
        bittensor = json.loads(env['CQL_BITTENSOR_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://bittensor-finney.api.onfinality.io/public', bittensor['rpcUrl'])
        self.assertEqual(bittensor['blockHashes'], profile_by_provider['BittensorOASIS']['keys'])
        for block_hash in [bittensor['genesisHash'], *bittensor['blockHashes']]:
            self.assertRegex(block_hash, r'^0x[0-9a-f]{64}$')
        eclipse = json.loads(env['CQL_ECLIPSE_PUBLIC_SOURCE_JSON'])
        self.assertEqual('https://mainnetbeta-rpc.eclipse.xyz/', eclipse['rpcUrl'])
        self.assertEqual('EAQLJCV2mh23BsK2P9oYpV5CHVLDNHTxYss3URrNmg3s', eclipse['genesisHash'])
        self.assertEqual(eclipse['addresses'], profile_by_provider['EclipseOASIS']['keys'])
        for name, env_key, base_url, chain_id in (
            ('Abstract', 'CQL_ABSTRACT_PUBLIC_SOURCE_JSON', 'https://api.mainnet.abs.xyz/', '0xab5'),
            ('ZkSync', 'CQL_ZKSYNC_PUBLIC_SOURCE_JSON', 'https://mainnet.era.zksync.io/', '0x144'),
            ('Sei', 'CQL_SEI_PUBLIC_SOURCE_JSON', 'https://evm-rpc.sei-apis.com/', '0x531'),
            ('Berachain', 'CQL_BERACHAIN_PUBLIC_SOURCE_JSON', 'https://rpc.berachain.com/', '0x138de'),
            ('StoryProtocol', 'CQL_STORY_PUBLIC_SOURCE_JSON', 'https://mainnet.storyrpc.io/', '0x5ea'),
        ):
            with self.subTest(provider=name):
                source = json.loads(env[env_key])
                self.assertEqual(base_url, source['rpcUrl'])
                self.assertEqual(chain_id, source['chainId'])
                self.assertEqual([f'0x{value:040x}' for value in (1, 2, 3)], source['addresses'])
                self.assertEqual(source['addresses'], profile_by_provider[name + 'OASIS']['keys'])
        for provider, config_key, url_key, base_url, keys_field in (
            ('BlueSkyOASIS', 'CQL_BLUESKY_PUBLIC_SOURCE_JSON', 'apiUrl', 'https://public.api.bsky.app/', 'actors'),
            ('MatrixOASIS', 'CQL_MATRIX_PUBLIC_SOURCE_JSON', 'apiUrl', 'https://matrix.org/', 'aliases'),
            ('ENSOASIS', 'CQL_ENS_PUBLIC_SOURCE_JSON', 'rpcUrl', 'https://ethereum-rpc.publicnode.com/', 'names'),
            ('ENSOffchainOASIS', 'CQL_ENSOFFCHAIN_PUBLIC_SOURCE_JSON', 'origin',
             'https://api.web3.bio/', 'names'),
            ('BlockscoutOASIS', 'CQL_BLOCKSCOUT_PUBLIC_SOURCE_JSON', 'apiUrl',
             'https://eth.blockscout.com/api/v2/', 'addresses'),
            ('ThreeFoldOASIS', 'CQL_THREEFOLD_PUBLIC_SOURCE_JSON', 'apiUrl', 'https://gridproxy.grid.tf/', 'nodeIds'),
            ('NostrOASIS', 'CQL_NOSTR_PUBLIC_SOURCE_JSON', 'relayUrl', 'wss://relay.damus.io/', 'eventIds'),
            ('ChainflipOASIS', 'CQL_CHAINFLIP_PUBLIC_SOURCE_JSON', 'apiUrl',
             'https://chainflip-swap.chainflip.io/', 'swapIds'),
        ):
            with self.subTest(provider=provider):
                source = json.loads(env[config_key])
                self.assertEqual(base_url, source[url_key])
                self.assertEqual(3, len(set(source[keys_field])))
                self.assertEqual(source[keys_field], profile_by_provider[provider]['keys'])
        chainlink = json.loads(env['CQL_CHAINLINK_PUBLIC_SOURCE_JSON'])
        self.assertEqual(['#matrix-docs:matrix.org', '#matrix-test:matrix.org', '#matrix-ops:matrix.org'],
                         profile_by_provider['MatrixOASIS']['keys'])
        self.assertEqual('https://eth.drpc.org/', chainlink['rpcUrl'])
        self.assertEqual('0x1', chainlink['chainId'])
        self.assertEqual([8, 8, 8], [feed['decimals'] for feed in chainlink['feeds']])
        self.assertEqual([feed['address'] for feed in chainlink['feeds']],
                         profile_by_provider['ChainLinkOASIS']['keys'])
        ritual = json.loads(env['CQL_RITUAL_PUBLIC_SOURCE_JSON'])
        self.assertEqual([1, 2, 3], ritual['heights'])
        self.assertEqual(['1', '2', '3'], profile_by_provider['RitualOASIS']['keys'])
        for provider, config_key, keys_field in (
            ('HyperlaneOASIS', 'CQL_HYPERLANE_PUBLIC_SOURCE_JSON', 'messageIds'),
            ('QuestDBOASIS', 'CQL_QUESTDB_SYMBOL_SOURCE_JSON', 'symbols'),
            ('WormholeOASIS', 'CQL_WORMHOLE_PUBLIC_SOURCE_JSON', 'messages'),
        ):
            with self.subTest(provider=provider):
                source = json.loads(env[config_key])
                self.assertEqual(3, len(source[keys_field]))
                self.assertEqual(list(source[keys_field]), profile_by_provider[provider]['keys'])
        for provider, config_key, heights in (
            ('MidenOASIS', 'CQL_MIDEN_PUBLIC_SOURCE_JSON', [1, 2, 3]),
            ('EspressoSystemsOASIS', 'CQL_ESPRESSO_PUBLIC_SOURCE_JSON', [1, 2, 3]),
            ('AxelarOASIS', 'CQL_AXELAR_PUBLIC_SOURCE_JSON', [37269326, 37269327, 37269328]),
        ):
            with self.subTest(provider=provider):
                source = json.loads(env[config_key])
                self.assertEqual(heights, source['heights'])
                self.assertEqual([str(height) for height in heights], profile_by_provider[provider]['keys'])
        eigenlayer = json.loads(env['CQL_EIGENLAYER_PUBLIC_SOURCE_JSON'])
        self.assertEqual(3, len(set(eigenlayer['addresses'])))
        self.assertEqual(eigenlayer['addresses'], profile_by_provider['EigenLayerOASIS']['keys'])
        fhenix = json.loads(env['CQL_FHENIX_PUBLIC_SOURCE_JSON'])
        self.assertEqual(['1', '11155111', '84532'], fhenix['chainIds'])
        self.assertEqual(fhenix['chainIds'], profile_by_provider['FhenixOASIS']['keys'])
        for provider, env_key in (
            ('LayerZeroV2OASIS', 'CQL_LAYERZERO_V2_PUBLIC_SOURCE_JSON'),
            ('StargateOASIS', 'CQL_STARGATE_PUBLIC_SOURCE_JSON'),
            ('deBridgeOASIS', 'CQL_DEBRIDGE_PUBLIC_SOURCE_JSON'),
            ('SynapseOASIS', 'CQL_SYNAPSE_PUBLIC_SOURCE_JSON'),
        ):
            source = json.loads(env[env_key])
            self.assertEqual(3, len(set(source['messageIds'])))
            self.assertEqual(source['messageIds'], profile_by_provider[provider]['keys'])
        connext = json.loads(env['CQL_CONNEXT_PUBLIC_SOURCE_JSON'])
        self.assertEqual([106, 558, 551], [event['logIndex'] for event in connext['events']])
        self.assertEqual([event['transferId'] for event in connext['events']],
                         profile_by_provider['ConnextOASIS']['keys'])
        cloudinary = json.loads(env['CQL_CLOUDINARY_QUERY_SOURCE_JSON'])
        self.assertEqual(['sample.jpg', 'dog.jpg', 'kitten.jpg'], cloudinary['assets'])
        self.assertEqual(cloudinary['assets'][0], cloudinary['probe'])
        cloudinary_profile = profile_by_provider['CloudinaryOASIS']
        self.assertIsNone(cloudinary_profile['metadataKey'])
        self.assertEqual(3, len(set(cloudinary_profile['keys'])))
        registry = json.loads(env['CQL_PROOF_OF_HUMANITY_QUERY_SOURCE_JSON'])
        self.assertEqual([f'0x{value:040x}' for value in (1, 2, 3)], registry['addresses'])
        self.assertEqual(registry['addresses'][0], registry['probe'])
        registry_profile = profile_by_provider['ProofOfHumanityOASIS']
        self.assertIsNone(registry_profile['metadataKey'])
        self.assertEqual(3, len(set(registry_profile['keys'])))
        oracle = json.loads(env['CQL_ORACLE_OBJECT_STORAGE_QUERY_SOURCE_JSON'])
        self.assertEqual('bds-livelabs/env.sh', oracle['probe'])
        self.assertEqual(3, len(set(oracle['keys'])))
        oracle_profile = profile_by_provider['OracleObjectStorageOASIS']
        self.assertIsNone(oracle_profile['metadataKey'])
        grants = json.loads(env['CQL_PUBLIC_READ_CATALOGUES_JSON'])
        for provider in ('HolonymOASIS', 'SelfProtocolOASIS', 'SubqueryOASIS', 'DecentralandOASIS', 'CivicOASIS', 'MapLibreOASIS', 'CloudinaryOASIS',
                         'ProofOfHumanityOASIS', 'OracleObjectStorageOASIS'):
            self.assertEqual(profile_by_provider[provider]['keys'], grants[provider])
        for block in ton['blocks']:
            for key in ('fileHash', 'rootHash'):
                self.assertEqual(32, len(base64.b64decode(block[key], validate=True)))
        for profile in profiles:
            provider = profile['provider']
            examples = json.loads(env['CQL_HOSTED_QUERY_EXAMPLES__' + provider])
            self.assertEqual(['public-records', 'mongo-public-records', 'public-subset', 'mongo-public-subset'],
                             [row['id'] for row in examples])
            for native, paired, count in ((examples[0], examples[1], 3), (examples[2], examples[3], 2)):
                self.assertEqual(provider, native['request']['provider'])
                self.assertEqual(['MongoDBOASIS', provider], paired['request']['providers'])
                selector = native['request']['filters'][0]
                if profile['metadataKey'] is None:
                    self.assertEqual(('Id', 'Guid'), (selector['field'], selector['scalar']))
                    self.assertNotIn('metadataPath', selector)
                else:
                    self.assertEqual([profile['metadataKey']], selector['metadataPath'])
                    self.assertEqual('String', selector['scalar'])
                self.assertEqual(profile['keys'][:count], native['request']['filters'][0]['value'])
                self.assertEqual(native['request']['filters'], paired['request']['source']['filters'])

    def test_actual_cql_api_package_requires_all_shipping_readers_and_mixed_grouping(self):
        import json
        tree = ast.parse(Path(__file__).with_name('qualify_web4_full_package.py').read_text(encoding='utf-8-sig'))
        probe = next(n.value.value for n in ast.walk(tree) if isinstance(n, ast.Assign)
                     and any(isinstance(t, ast.Name) and t.id == 'probe' for t in n.targets))
        harness = r'''
const vm=require('node:vm'),assert=require('node:assert/strict');
const o=JSON.parse(process.argv[1]),prefix='NextGenSoftware.OASIS.API.';
const api=prefix+'ONODE.WebAPI',core=prefix+'Core',providers=['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS'];
const files={
 ['/app/'+api+'.dll']:Buffer.from(o.apiMissingSymbol?'CqlMixedGroupingV1Request':'CqlMixedGroupingV1Request CompileMixedGrouping'),
 ['/app/'+core+'.dll']:Buffer.from(o.coreMissingSymbol?'PrepareGrouping':'CosmicMixedGroupingPlan PrepareGrouping')
};
const target={[api+'/2.0.0']:{dependencies:{}}},libraries={};
for(const provider of providers){
 const name=prefix+'Providers.'+provider,key=name+'/2.0.0',file=name+'.dll';
 files['/app/'+file]=Buffer.from('ExecuteCosmicQueryAsync');
 libraries[key]={type:'project'};target[key]={runtime:{[file]:{}}};
 target[api+'/2.0.0'].dependencies[name]='2.0.0';
 if(o.provider===provider){
  if(o.fault==='missingFile')delete files['/app/'+file];
  if(o.fault==='missingMethod')files['/app/'+file]=Buffer.from('ProviderWithoutCql');
  if(o.fault==='package')libraries[key].type='package';
  if(o.fault==='missingRuntime')delete target[key];
  if(o.fault==='missingAssembly')delete target[key].runtime[file];
  if(o.fault==='missingDirect')delete target[api+'/2.0.0'].dependencies[name];
  if(o.fault==='wrongVersion')target[api+'/2.0.0'].dependencies[name]='1.0.0';
  if(o.fault==='duplicateVersion')libraries[name+'/1.0.0']={type:'project'};
 }
}
if(o.transitive){
 const bridge=prefix+'ONODE.Core',boot='NextGenSoftware.OASIS.OASISBootLoader';
 const dependencies=target[api+'/2.0.0'].dependencies;
 target[boot+'/2.0.0']={dependencies};
 target[bridge+'/2.0.0']={dependencies:{[boot]:'2.0.0'}};
 target[api+'/2.0.0'].dependencies={[bridge]:'2.0.0'};
 if(o.badBridgeVersion)target[bridge+'/2.0.0'].dependencies[boot]='1.0.0';
 if(o.disconnectedCycle){
  target[api+'/2.0.0'].dependencies={};
  target[boot+'/2.0.0'].dependencies[bridge]='2.0.0';
 }
 if(o.reachableCycle)target[boot+'/2.0.0'].dependencies[bridge]='2.0.0';
}
if(o.duplicateApi)target[api+'/1.0.0']={dependencies:{}};
files['/app/'+api+'.deps.json']=JSON.stringify({runtimeTarget:{name:'test'},targets:{test:target},libraries});
const fs={
 statSync:p=>{assert(Object.hasOwn(files,p),'Unexpected/missing file: '+p);return {size:files[p].length};},
 readFileSync:p=>{assert(Object.hasOwn(files,p),'Unexpected/missing read: '+p);return files[p];}
};
let ack;
vm.runInNewContext(PROBE,{
 require:n=>n==='node:fs'?fs:require(n),Buffer,
 process:{argv:['node','{}','false','cql-api','false','false']},
 console:{log:s=>ack=JSON.parse(s)}
});
assert.equal(ack.assemblies,5);assert.equal(ack.apiQualified,false);
assert.equal(ack.modelHashes,false);assert.deepEqual(ack.modelVersions,[]);
assert.equal(ack.cqlRuntimeGraphVerified,true);
assert.equal(ack.tronReaderPackaged,false);
'''
        cases = [('complete', {}, 0),
                 ('transitive-shipping-chain', {'transitive': True}, 0),
                 ('transitive-wrong-version', {'transitive': True, 'badBridgeVersion': True}, 1),
                 ('disconnected-cycle', {'transitive': True, 'disconnectedCycle': True}, 1),
                 ('reachable-cycle', {'transitive': True, 'reachableCycle': True}, 0),
                 ('missing-api-contract', {'apiMissingSymbol': True}, 1),
                 ('missing-core-contract', {'coreMissingSymbol': True}, 1),
                 ('duplicate-api', {'duplicateApi': True}, 1)]
        for provider in ['MongoDBOASIS', 'SQLLiteDBOASIS', 'Neo4jOASIS']:
            for fault in ['missingFile', 'missingMethod', 'package', 'missingRuntime',
                          'missingAssembly', 'missingDirect', 'wrongVersion', 'duplicateVersion']:
                cases.append((provider + '-' + fault, {'provider': provider, 'fault': fault}, 1))
                cases.append((provider + '-transitive-' + fault,
                              {'provider': provider, 'fault': fault, 'transitive': True}, 1))
        for label, options, expected in cases:
            with self.subTest(label=label):
                result = subprocess.run([os.environ.get('NODE_BINARY', 'node'), '-e',
                    'const PROBE=' + json.dumps(probe) + ';\n' + harness, json.dumps(options)],
                    capture_output=True, text=True, timeout=8)
                self.assertEqual(expected, result.returncode, result.stderr)

    def test_tron_api_profile_enrolls_only_isolated_mongo_and_no_native_reader(self):
        import runpy
        import json
        root = Path(__file__).resolve().parents[2]
        create = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))['configuration']
        env = create(root, 'mongodb://mongo:27017/?replicaSet=rs0', 'oasis_startup_1_1', 'tron-api')
        admission = json.loads(env['PREPARED_STORAGE_ADMISSION_JSON'])
        self.assertEqual(['MongoDBOASIS'], admission['ordinaryProviders'])
        self.assertEqual([], admission['queryOnlyProviders'])
        self.assertEqual(['MongoDBOASIS'], [row['provider'] for row in admission['queryTariffs']])
        self.assertEqual('false', env['OASIS_SANDBOX_OPENVINO'])
        for key in ['CQL_OPENVINO_MODEL_QUERY_SOURCE_OWNER',
                    'CQL_TRON_PUBLIC_HEADER_QUERY_SOURCE_JSON', 'COSMIC_TRON_PUBLIC_READER_KEY']:
            self.assertNotIn(key, env)
        script = "const fs=require('node:fs');require(process.argv[1]).assertSandbox(fs.readFileSync(0,'utf8'));"
        result = subprocess.run([os.environ.get('NODE_BINARY', 'node'), '-e', script,
            str(root/'Docker/host-sandbox-ipfs.cjs')], input=env['OASIS_DNA_JSON'],
            text=True, capture_output=True, timeout=8)
        self.assertEqual(0, result.returncode, result.stderr)

    def test_unknown_startup_profile_is_rejected(self):
        import runpy
        create = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))['configuration']
        with self.assertRaises(ValueError):
            create(Path(__file__).resolve().parents[2], 'unused', 'unused', 'unknown')

    def test_actual_package_probe_requires_reader_metadata_and_full_model_checks(self):
        import json
        tree = ast.parse(Path(__file__).with_name('qualify_web4_full_package.py').read_text(encoding='utf-8-sig'))
        probe = next(n.value.value for n in ast.walk(tree) if isinstance(n, ast.Assign)
                     and any(isinstance(t, ast.Name) and t.id == 'probe' for t in n.targets))
        harness = r"""
const vm=require('node:vm'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const o=JSON.parse(process.argv[1]),helper=Buffer.from('controlled-helper'),model=Buffer.from('controlled-model');
const hash=b=>crypto.createHash('sha256').update(b).digest('hex');
const expected={'/app/host-sandbox-ipfs.cjs':hash(helper)};
let result,modelReads=0;
const fs={readFileSync:p=>{
 if(p==='/app/host-sandbox-ipfs.cjs')return helper;
 if(p==='/app/NextGenSoftware.OASIS.API.Providers.TRONOASIS.dll'){
   if(o.missingFile)throw Error('controlled missing reader assembly');
   return Buffer.from('TronPublicHeaderMetadataSource '+(o.missingMethod?'':'FromAuthenticatedJson'));
 }
 if(p==='/app/NextGenSoftware.OASIS.API.Providers.UrbitOASIS.dll'){
   if(o.missingUrbit)throw Error('controlled missing Urbit assembly');
   return Buffer.from('UrbitContactsV1Client ReadBookPageAsync '+(o.missingUrbitQuery?'':'UrbitContactBookQuerySource'));
 }
 if(p==='/app/NextGenSoftware.OASIS.API.Providers.InfuraOASIS.dll')return Buffer.from('InfuraPublicAccountMetadataSource CredentialHandler');
 if(p==='/app/NextGenSoftware.OASIS.API.ONODE.WebAPI.dll')return Buffer.from(
  (o.missingUrbitRegistration?'':'CqlUrbitReadSourceRegistration AddUrbitReadSource ')+
  (o.missingInfuraRegistration?'':'CqlInfuraReadSourceRegistration AddInfuraReadSource'));
 if(p==='/app/NextGenSoftware.OASIS.API.ONODE.WebAPI.deps.json'){
   const name='NextGenSoftware.OASIS.API.Providers.UrbitOASIS',key=name+'/2.0.0';
   const target={[key]:{runtime:{[name+'.dll']:{}}},'NextGenSoftware.OASIS.API.ONODE.WebAPI/2.0.0':{dependencies:{[name]:'2.0.0'}}};
   if(o.missingUrbitRuntime)delete target[key].runtime[name+'.dll'];
   if(o.missingUrbitDependency)delete target['NextGenSoftware.OASIS.API.ONODE.WebAPI/2.0.0'].dependencies[name];
   const infura='NextGenSoftware.OASIS.API.Providers.InfuraOASIS';
   target[infura+'/2.0.1']={runtime:{[infura+'.dll']:{}}};
   target['NextGenSoftware.OASIS.API.ONODE.WebAPI/2.0.0'].dependencies[infura]='2.0.1';
   return JSON.stringify({runtimeTarget:{name:'net10.0'},targets:{'net10.0':target},libraries:{[key]:{type:o.urbitNotProject?'package':'project'},[infura+'/2.0.1']:{type:'project'}}});
 }
 if(p.startsWith('/models/')){modelReads++;return model;}
 throw Error('Unexpected controlled file '+p);
},statSync:()=>({size:1}),realpathSync:()=>'/opt/ovms-rootfs/ovms'};
const pins={modelName:'controlled',versions:['1','2','3'],files:{'graph':{bytes:model.length,sha256:hash(model)}}};
vm.runInNewContext(PROBE,{Buffer,require:p=>{
 if(p==='node:fs')return fs;if(p==='node:crypto')return crypto;if(p==='node:assert/strict')return assert;
 if(p==='/app/openvino-model-server-pins.json')return pins;throw Error('Unexpected controlled module '+p);
},process:{argv:['node',JSON.stringify(expected),JSON.stringify(o.reader),o.profile,JSON.stringify(o.urbit===true),JSON.stringify(o.infura===true)]},console:{log:s=>result=JSON.parse(s)}});
assert.equal(modelReads,o.profile==='full'?3:0);
console.log(JSON.stringify(result));
""".replace('PROBE', json.dumps(probe))
        cases = [({'profile':'full','reader':False}, 0, 6),
                 ({'profile':'full','reader':True}, 0, 7),
                 ({'profile':'maplibre','reader':False}, 0, 3),
                 ({'profile':'tron-api','reader':True}, 0, 3),
                 ({'profile':'tron-api','reader':True,'missingMethod':True}, 1, None),
                 ({'profile':'tron-api','reader':True,'missingFile':True}, 1, None),
                 ({'profile':'tron-api','reader':False}, 1, None),
                 ({'profile':'full','reader':False,'urbit':True}, 0, 7),
                 ({'profile':'full','reader':True,'urbit':True}, 0, 8),
                 ({'profile':'tron-api','reader':True,'urbit':True}, 1, None)]
        cases += [({'profile':'full','reader':False,'infura':True}, 0, 7),
                  ({'profile':'full','reader':False,'infura':True,'missingInfuraRegistration':True}, 1, None),
                  ({'profile':'maplibre','reader':False,'infura':True}, 1, None)]
        cases += [({'profile':'full','reader':False,'urbit':True,key:True},1,None)
                  for key in ['missingUrbit','missingUrbitQuery','missingUrbitRegistration',
                              'missingUrbitRuntime','missingUrbitDependency','urbitNotProject']]
        for options, status, count in cases:
            with self.subTest(options=options):
                result = subprocess.run([os.environ.get('NODE_BINARY','node'), '-e', harness,
                    json.dumps(options)], text=True, capture_output=True, timeout=8)
                self.assertEqual(status, result.returncode, result.stderr)
                if status == 0:
                    proof = json.loads(result.stdout)
                    self.assertEqual(count, proof['assemblies'])
                    self.assertEqual(options.get('urbit',False), proof['urbitReaderPackaged'])
                    self.assertEqual(options.get('infura',False), proof['infuraReaderPackaged'])
                    self.assertEqual(options['profile']=='full', proof['modelHashes'])

    def test_shipped_health_command_uses_published_runtime_and_rejects_bad_http(self):
        import json
        import re
        dockerfile = Path(__file__).resolve().parents[2] / 'Docker/Dockerfile.web4'
        match = re.search(r'HEALTHCHECK[^\n]+\n\s*CMD (\[.*\])', dockerfile.read_text(encoding='utf-8-sig'))
        self.assertIsNotNone(match)
        command = json.loads(match.group(1))
        self.assertEqual(['node', '-e'], command[:2])
        self.assertEqual(3, len(command))
        for label, response, expected in [
            ('healthy', 'return {status:200}', 0),
            ('unavailable', 'return {status:503}', 1),
            ('redirect', 'return {status:302}', 1),
            ('connection-error', "throw Error('controlled connection failure')", 1),
        ]:
            with self.subTest(label=label):
                harness = "globalThis.fetch=async(u,o)=>{if(u!=='http://127.0.0.1:8080/api/health'||o.redirect!=='error'||!(o.signal instanceof AbortSignal))throw Error('wrong health contract');" + response + '};\n' + command[2]
                result = subprocess.run([os.environ.get('NODE_BINARY','node'),'-e',harness],
                    capture_output=True,text=True,timeout=5)
                self.assertEqual(expected,result.returncode,result.stderr)

    def test_full_startup_requires_actual_docker_health_success(self):
        import runpy
        ready = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))['image_health_ready']
        def state(status='healthy', code=0):
            return {'Config':{'Healthcheck':{'Test':['CMD','node','-e','probe']}},
                    'State':{'Running':True,'Health':{'Status':status,'Log':[{'ExitCode':code}]}}}
        self.assertTrue(ready(state()))
        self.assertFalse(ready(state('starting',1)))
        bad = [state('unhealthy',1),state('healthy',1),state('missing',0)]
        missing = state(); del missing['Config']['Healthcheck']; bad.append(missing)
        disabled = state(); disabled['Config']['Healthcheck']['Test']=['NONE']; bad.append(disabled)
        stopped = state(); stopped['State']['Running']=False; bad.append(stopped)
        empty = state(); empty['State']['Health']['Log']=[]; bad.append(empty)
        missing_curl = state('unhealthy',1)
        missing_curl['State']['Health']['Log'][-1]['Output']='/bin/sh: 1: curl: not found'
        bad.append(missing_curl)
        for observed in bad:
            with self.subTest(observed=observed):
                with self.assertRaises(RuntimeError): ready(observed)

    def test_generated_dna_satisfies_actual_native_supervisor_guard(self):
        import runpy
        root=Path(__file__).resolve().parents[2]
        create=runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))['configuration']
        env=create(root,'mongodb://mongo:27017/?replicaSet=rs0','oasis_startup_1_1')
        import json
        self.assertEqual('OASISHyperDrive2',json.loads(env['OASIS_DNA_JSON'])['OASIS']['HyperDriveMode'])
        admission=json.loads(env['PREPARED_STORAGE_ADMISSION_JSON'])
        policy=admission['routes'][0]['policy']
        self.assertTrue(policy['requiresProviderMeasurement'])
        self.assertEqual(0,policy['maximumNativeFeeCostUsd'])
        self.assertEqual(1,policy['maximumProviderAttempts'])
        self.assertGreater(policy['reservedUnits'],0)
        for tariff in admission['queryTariffs']:
            self.assertEqual(policy['pricingCatalogueVersion'],tariff['catalogueVersion'])
            self.assertLessEqual(tariff['costUsd']*policy['maximumProviderAttempts'],policy['estimatedCostUsd'])
        script="const fs=require('node:fs');require(process.argv[1]).assertSandbox(fs.readFileSync(0,'utf8'));"
        result=subprocess.run([os.environ.get('NODE_BINARY','node'),'-e',script,str(root/'Docker/host-sandbox-ipfs.cjs')],
                              input=env['OASIS_DNA_JSON'],text=True,capture_output=True,timeout=8)
        self.assertEqual(0,result.returncode,result.stderr)

    def test_typed_docker_absence_excludes_daemon_and_permission_failures(self):
        import runpy
        missing = runpy.run_path(str(Path(__file__).with_name('qualify_web4_combined_startup.py')))['missing_resource']
        for kind, message in [('network','Error response from daemon: network owned not found'),
                              ('container','Error: No such container: owned'),
                              ('volume','Error response from daemon: get owned: no such volume')]:
            with self.subTest(kind=kind):
                self.assertTrue(missing(kind,'owned',1,message))
                self.assertFalse(missing(kind,'other',1,message))
                self.assertFalse(missing(kind,'owned',125,message))
                self.assertFalse(missing(kind,'owned',1,'permission denied'))
                self.assertFalse(missing(kind,'owned',1,'Cannot connect to the Docker daemon'))

    def test_actual_probe_classifies_readiness_without_masking_errors(self):
        tree = ast.parse(Path(__file__).with_name('qualify_web4_combined_startup.py').read_text(encoding='utf-8-sig'))
        probes = [node.value.value for node in ast.walk(tree) if isinstance(node, ast.Assign)
                  and any(isinstance(target, ast.Name) and target.id == 'probe' for target in node.targets)
                  and isinstance(node.value, ast.Constant) and isinstance(node.value.value, str)
                  and '/health' in node.value.value and 'OASIS API ONODE WebAPI' in node.value.value]
        self.assertEqual(1, len(probes), 'Expected the single embedded API health probe')
        probe, = probes
        cases = [
            ('healthy', "return {ok:true,status:200,json:async()=>({status:'healthy',service:'OASIS API ONODE WebAPI'})}", 0),
            ('wrong-service', "return {ok:true,status:200,json:async()=>({status:'healthy',service:'other'})}", 1),
            ('forbidden', "return {ok:false,status:403}", 1),
            ('warming', "return {ok:false,status:503}", 2),
            ('connection-refused', "throw Object.assign(Error('connecting'),{cause:{code:'ECONNREFUSED'}})", 2),
            ('unexpected-network-error', "throw Object.assign(Error('network'),{cause:{code:'ENOTFOUND'}})", 1),
            ('invalid-json', "return {ok:true,status:200,json:async()=>{throw SyntaxError('invalid')}}", 1),
        ]
        for label, response, expected in cases:
            with self.subTest(label=label):
                script = 'globalThis.fetch=async()=>{' + response + '};\n' + probe
                result = subprocess.run([os.environ.get('NODE_BINARY', 'node'), '-e', script], capture_output=True, text=True, timeout=8)
                self.assertEqual(expected, result.returncode, result.stderr)


if __name__ == '__main__':
    unittest.main()
