"""Cloud-only combined WEB4/OpenVINO startup with fresh isolated accounting data."""
import argparse
import base64, bz2, ipaddress, json, os, re, secrets, subprocess, tempfile, time
from pathlib import Path
from contextlib import ExitStack, closing
from concurrent.futures import ThreadPoolExecutor
from http.client import HTTPConnection, HTTPException, HTTPSConnection
from base64 import b64encode
from hashlib import file_digest, sha256
from uuid import UUID, uuid4
import socket
from owned_web5_startup import OwnedApiBridge, OwnedProcessDeadline, OwnedWeb5Process, run_owned_browser
from owned_docker_resources import missing_resource


def starnet_stripe_sandbox():
    key = os.environ.get('OASIS_STARNET_STRIPE_TEST_SECRET', '')
    price_json = os.environ.get('OASIS_STARNET_STRIPE_PRICE_IDS', '')
    if not key and not price_json:
        return None
    if os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'(?:sk|rk)_test_[A-Za-z0-9]+', key):
        raise RuntimeError('STARNET Stripe access requires a protected Sandbox key in the owned CI job.')
    def unique_prices(pairs):
        prices = dict(pairs)
        if len(prices) != len(pairs):
            raise RuntimeError('Stripe Sandbox plan keys must be unique.')
        return prices

    try:
        prices = json.loads(price_json, object_pairs_hook=unique_prices)
    except (ValueError, TypeError):
        raise RuntimeError('STARNET Stripe Sandbox requires the protected recurring price IDs.') from None
    if not isinstance(prices, dict):
        raise RuntimeError('STARNET Stripe Sandbox requires a plan map.')
    # The development DNA names these fields PriceBronze, PriceSilver, etc.
    normalized = {re.sub(r'^(?:stripe_price_|price)', '', plan.strip().lower()): price.strip() if isinstance(price, str) else price
                  for plan, price in prices.items()}
    paid = {'bronze', 'silver', 'gold'}
    if len(normalized) != len(prices) or set(normalized) not in (paid, paid | {'enterprise'}):
        raise RuntimeError('Stripe Sandbox needs unique Bronze, Silver and Gold keys plus optional Enterprise.')
    for plan, price in normalized.items():
        if not isinstance(price, str) or not re.fullmatch(r'price_[A-Za-z0-9]+', price):
            raise RuntimeError(f'Stripe Sandbox {plan} requires a price ID starting with price_.')
    if len(set(normalized.values())) != len(normalized):
        raise RuntimeError('Stripe Sandbox plans require distinct price IDs.')
    # Enterprise is contact sales only. Never expose its price to checkout.
    return key, {plan: normalized[plan] for plan in paid}


def prepare_starnet_billing():
    """Keep unrelated browser diagnostics available when the Sandbox cannot start."""
    plans_only = os.environ.get('OASIS_STARTUP_STARNET_PLANS') == 'true'
    if not plans_only and os.environ.get('OASIS_STARTUP_STARNET_MAIN_NATIVE') != 'true':
        return {}
    try:
        if not starnet_stripe_sandbox():
            raise RuntimeError('Missing protected Stripe Sandbox configuration.')
    except RuntimeError:
        if plans_only:
            raise
        # Do not pass an invalid key or map to any child. The full run must
        # still fail after the independent smoke and browser reports are saved.
        os.environ.pop('OASIS_STARNET_STRIPE_TEST_SECRET', None)
        os.environ.pop('OASIS_STARNET_STRIPE_PRICE_IDS', None)
        print('STARNET fixture failed: Stripe Sandbox configuration rejected.')
        return {'Stripe': 'sandbox-configuration-rejected'}
    return {}


def configuration(root, mongo, marker, profile='full', *, starnet=False):
    if profile not in ('full', 'tron-api', 'maplibre', 'cql-api'):
        raise ValueError('Explicit known startup profile required.')
    dna = json.loads((root / 'OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json').read_text(encoding='utf-8-sig'))
    oasis = dna['OASIS']; storage = oasis['StorageProviders']
    oasis['HyperDriveMode'] = 'OASISHyperDrive2'
    for key in list(storage):
        if key.startswith('Auto') and isinstance(storage[key], bool): storage[key] = False
        if key.startswith('Auto') and isinstance(storage[key], str): storage[key] = 'MongoDBOASIS'
    storage['OASISProviderBootType'] = 'Warm'
    if starnet:
        # NFTManager appends /data/load-file/{id}. Resolve that URL on this
        # job's private network, never against the public WEB4 host.
        oasis['OASISAPIURL'] = 'http://starnet-web4:8080/api'
        # The same dev DNA database name on a disposable, labelled Mongo engine.
        storage['MongoDBOASIS']['ConnectionString'] = mongo
        # Independent browser sessions, API verification and receipt reads share
        # one runner IP. Keep a finite limit scoped to this disposable host.
        oasis['Security']['RateLimiting']['RequestsPerWindow'] = 300
        oasis['UseTestDataWhenLiveDataNotAvailable'] = False
        # The standard UI pass has no Stripe credentials. Paid tests require
        # their own sandbox-only runner configuration.
        stripe = (oasis.get('SubscriptionConfig') or {}).get('Stripe')
        if stripe is not None:
            stripe.update(SecretKey='', WebhookSecret='')
    else:
        storage['MongoDBOASIS'] = {'ConnectionString': mongo, 'DBName': marker + '_avatars'}
    hd = oasis['OASISHyperDriveConfig']
    for key in ['OfflineSyncEnabled','EnableHostedSync','EnableSyncHistoryCompaction','AutoFailoverEnabled','AutoReplicationEnabled','AutoLoadBalancingEnabled']: hd[key] = False
    for key in ['EnabledProviders','AutoFailoverProviders','AutoReplicationProviders','LoadBalancingProviders']: hd[key] = ['MongoDBOASIS']
    hd['ProviderConfigs'] = {}
    oasis['ONET']['EnableHyperDriveSyncHost'] = False
    oasis['ONET']['EnableMDNS'] = False
    oasis['ONET']['AutoRegisterOnBootstrap'] = False
    oasis['ONET']['BootstrapServers'] = []
    oasis['Security']['SecretKey'] = secrets.token_hex(64)
    oasis['Security']['RequireApiKey'] = False
    oasis['OfflineSessionGrants']['Enabled'] = False
    oasis['Sandbox']['Enabled'] = True
    oasis['Logging']['LogToFile'] = False
    oasis['Email']['DisableAllEmails'] = True
    policy = {'requiresProviderMeasurement':True,'meterCategory':'cql.package-startup','reservedUnits':1,'fixedCostUsd':0,
              'estimatedCostUsd':0,'maximumNativeFeeCostUsd':0,'maximumProviderAttempts':1,
              'pricingCatalogueVersion':'package-startup-v1'}
    uses_model_server = profile == 'full' and not starnet
    query_only = ['IntelOpenVINOOASIS'] if uses_model_server else []
    admission = {'nativeProviders':[], 'ordinaryProviders':['MongoDBOASIS'],
        'queryOnlyProviders':query_only, 'storageTariffs':[],
        'queryTariffs':[{'provider':p,'costUsd':0,'catalogueVersion':'package-startup-v1'} for p in ['MongoDBOASIS'] + query_only],
        'routes':[{'method':'POST','path':'/api/data/query-cql','policy':policy}]}
    env = {'OASIS_DNA_JSON':json.dumps(dna,separators=(',',':')),
        'PORT':'8080','ASPNETCORE_URLS':'http://+:8080'}
    if starnet:
        env.update(SUBSCRIPTION_USAGE_ENABLED='false', OASIS_ENVIRONMENT='development',
                   OASIS_ALLOW_PROGRAMMATIC_VERIFICATION='true', STRIPE_SECRET_KEY='', STRIPE_WEBHOOK_SECRET='')
        # Accounting and outbox operations must use the same existing DNA database.
        database_name = storage['MongoDBOASIS']['DBName']
        if not isinstance(database_name, str) or not database_name.strip():
            raise RuntimeError('The owned STARNET dev DNA must supply its database name.')
        env.update(SUBSCRIPTION_MONGODB_DATABASE=database_name,
                   SUBSCRIPTION_OUTBOX_DATABASE=database_name,
                   SUBSCRIPTION_LEDGER_INITIAL_STATE='empty-new-installation')
        stripe_sandbox = starnet_stripe_sandbox()
        if stripe_sandbox:
            stripe_key, stripe_prices = stripe_sandbox
            env['STRIPE_SECRET_KEY'] = stripe_key
            env.update({'STRIPE_PRICE_' + plan.upper(): price for plan, price in stripe_prices.items()})
    else:
        env.update(
            PREPARED_STORAGE_ADMISSION_JSON=json.dumps(admission,separators=(',',':')),
            SUBSCRIPTION_USAGE_ENABLED='true', SUBSCRIPTION_MONGODB_CONNECTION_STRING=mongo,
            SUBSCRIPTION_MONGODB_DATABASE=marker+'_accounting',
            SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING=mongo, SUBSCRIPTION_OUTBOX_DATABASE=marker+'_outbox',
            SUBSCRIPTION_LEDGER_INITIAL_STATE='empty-new-installation')
    if uses_model_server:
        env.update(OASIS_SANDBOX_OPENVINO='true', CQL_OPENVINO_MODEL_QUERY_SOURCE_OWNER='a5808c3e-7031-47e7-92de-48a659568f1b')
    else:
        env['OASIS_SANDBOX_OPENVINO'] = 'false'
    return env




def validate_sandbox_routing(proof, providers, require_balance):
    assert proof['storedCopies'] == providers
    assert proof['failoverSources'] == providers
    assert proof['visitorFaultsIsolated'] is True
    fields = {'storedCopies', 'failoverSources', 'visitorFaultsIsolated'}
    if require_balance:
        assert sorted(proof['balancedReads']) == sorted(providers)
        fields.add('balancedReads')
    assert set(proof) == fields


def configure_sandbox_browser(environment, marker, neo_password, *, routing_storage=None):
    """Configure only the runner-owned sandbox stores and the exercised API routes."""
    sandbox_dna = json.loads(environment['OASIS_DNA_JSON'])
    stores = ['MongoDBOASIS', 'SQLLiteDBOASIS', 'Neo4jOASIS']
    if routing_storage:
        stores.extend(routing_storage)
    oasis = sandbox_dna['OASIS']
    oasis['Sandbox']['Providers'] = ','.join(stores)
    # Both browser contexts and their discovery requests share one owned runner address.
    oasis['Security']['RateLimiting']['RequestsPerWindow'] = 300
    storage = oasis['StorageProviders']
    storage['SQLLiteDBOASIS'] = {'ConnectionString': 'Data Source=/tmp/' + marker + '_sandbox.sqlite;Pooling=False'}
    storage['Neo4jOASIS'] = {'ConnectionString': 'bolt://neo4j:7687', 'Username': 'neo4j',
                             'Password': neo_password}
    if routing_storage:
        storage.update(routing_storage)
        if 'SQLServerDBOASIS' in routing_storage:
            oasis.setdefault('Cql', {})['SharedReads'] = False
    hyperdrive = oasis['OASISHyperDriveConfig']
    for key in ('EnabledProviders', 'AutoFailoverProviders', 'AutoReplicationProviders', 'LoadBalancingProviders'):
        hyperdrive[key] = stores
    environment['OASIS_DNA_JSON'] = json.dumps(sandbox_dna, separators=(',', ':'))
    sandbox_admission = json.loads(environment['PREPARED_STORAGE_ADMISSION_JSON'])
    sandbox_admission['ordinaryProviders'] = stores
    query = sandbox_admission['routes'][0]['policy']
    query['meterCategory'] = 'api.request'
    catalogue = query['pricingCatalogueVersion']
    sandbox_admission['queryTariffs'] = [
        {'provider': provider, 'costUsd': 0, 'catalogueVersion': catalogue} for provider in stores
    ] + [tariff for tariff in sandbox_admission['queryTariffs']
         if tariff['provider'] in sandbox_admission['queryOnlyProviders']]
    sandbox_admission['storageTariffs'] = [
        {'provider': provider, 'operation': operation, 'costUsd': 0, 'catalogueVersion': catalogue}
        for provider in stores
        for operation in ('LoadHolon', 'SaveHolon', 'SaveHolons')
    ]
    sandbox_admission['routes'] += [
        {'method': 'POST', 'path': '/api/data/save-holon',
         'policy': dict(query, maximumProviderAttempts=16)},
        {'method': 'POST', 'path': '/api/data/query-cql/federation',
         'policy': dict(query, maximumProviderAttempts=len(stores))},
    ]
    environment['PREPARED_STORAGE_ADMISSION_JSON'] = json.dumps(sandbox_admission, separators=(',', ':'))


def mastodon_public_status_ids():
    """Select three current public statuses from the reviewed Mastodon account."""
    def read(path):
        with closing(HTTPSConnection('mastodon.social', timeout=15)) as client:
            client.request('GET', path, headers={'Accept': 'application/json', 'User-Agent': 'OASIS-CQL-Sandbox-CI'})
            with client.getresponse() as response:
                if response.status != 200 or not response.headers.get('Content-Type', '').startswith('application/json'):
                    raise RuntimeError('Mastodon catalogue read returned HTTP ' + str(response.status))
                maximum = 256 * 1024
                body = response.read(maximum + 1)
                if len(body) > maximum:
                    raise RuntimeError('Mastodon catalogue response exceeded its byte budget.')
                return json.loads(body)

    account = read('/api/v1/accounts/lookup?acct=Mastodon')
    identity = account['id']
    if not re.fullmatch(r'[0-9]{1,128}', identity) or account['acct'].casefold() != 'mastodon':
        raise RuntimeError('Unexpected Mastodon catalogue account.')
    statuses = read('/api/v1/accounts/' + identity + '/statuses?limit=15&exclude_replies=true&exclude_reblogs=true')
    if not isinstance(statuses, list) or len(statuses) > 15:
        raise RuntimeError('Mastodon did not return a bounded catalogue window.')
    eligible = [
        row for row in statuses
        if row['visibility'] == 'public' and row['account']['id'] == identity and row['reblog'] is None
        and len(row['content'].encode('utf-16-le')) <= 2048
        and type(row['replies_count']) is int and row['replies_count'] >= 0
    ]
    ids = [row['id'] for row in eligible[:3]]
    if len(set(ids)) != 3 or not all(re.fullmatch(r'[0-9]{1,128}', value) for value in ids):
        raise RuntimeError('Mastodon did not return three distinct status identities.')
    return ids


def configure_public_browser(environment, selected_providers, *, mastodon_ids=(), nostr_seed=None, nats_seed=None, dapr_plan=None, waku_seed=None, gun_ids=None, orbit_seed=None, dynamo_ids=None, pgvector_seed=None, arcade_seed=None, milvus_seed=None, minio_seed=None, lance_seed=None, marqo_ids=None, postgres_seed=None, turso_seed=None, druid_ids=None, pinot_ids=None, scuttlebutt_seed=None, redis_family_seeds=None, pocketbase_seed=None, meilisearch_seed=None, typesense_seed=None, qdrant_seed=None, solr_seed=None, chroma_seed=None, surrealdb_seed=None, elasticsearch_seed=None, couchdb_seed=None, timescale_seed=None, couchbase_seed=None, arangodb_seed=None, opensearch_seed=None, wide_column_seeds=None, duckdb_seed=None, sqlserver_seed=None, cockroach_seed=None, clickhouse_seed=None, influx_seed=None, weaviate_seed=None, ravendb_seed=None, memcached_seed=None, oracle_seed=None, solid_seed=None, ipfs_seed=None, temporal_seed=None, gomap_seed=None, appwrite_seed=None, holo_seed=None, supabase_seed=None, d1_seed=None, convex_seed=None, vitess_seed=None, tron_seed=None, tableland_seed=None, deno_seed=None, pinecone_seed=None, workers_kv_seed=None, fastly_seed=None, netlify_seed=None, fauna_seed=None, nile_seed=None, fly_seed=None, onion_seed=None, web3core_seed=None, polybase_seed=None, ceramic_seed=None, neon_seed=None, basechain_seed=None, reservoir_seed=None):
    """Enroll the selected reviewed read-only catalogues for the owned browser."""
    admission = json.loads(environment['PREPARED_STORAGE_ADMISSION_JSON'])
    accounts = ['eosio', 'eosio.token', 'eosio.msig']
    hedera_accounts = ['0.0.2', '0.0.3', '0.0.98']
    telos_addresses = [f'0x{value:040x}' for value in (1, 2, 3)]
    algorand_accounts = [
        'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAY5HFKQ',
        'AAAAAAAAAATLOVN6WSNYBWSCZGEO4PS5BKS7KGB4PPJXA6WCTIII35HJZE',
        'AAAAAAAAACV43GFSJHXLCG7ZLTNYZJJLUDOQT35CK4ZB74U3CGSAMNCUBA',
    ]
    bitcoin_blocks = [
        '000000000019d6689c085ae165831e934ff763ae46a2a6c172b3f1b60a8ce26f',
        '00000000839a8e6886ab5951d76f411475428afc90947ee320161bbf18eb6048',
        '000000006a625f06636b8bb6ac7b960a8d03705d1ace08b1a19da3fdcc99ddbd',
    ]
    arweave_blocks = [
        '5H-hJycMS_PnPOpobXu2CNobRlgqmw4yEMQSc5LeBfS7We63l8HjS-Ek3QaxK8ug',
        '1CsR1sm252CmX61pxrXMFOqbh1qTBKcIJH4xTxtxMFqjU8EBIiko2tVik8Z4LUKz',
        '8yrEN8WMkC0RLNX-2ee0aApnf8gsAi2DJ9zvxqHNLB5f0rWnHye0-aZyYxAxKHA7',
    ]
    zcash_blocks = [
        {'height': 1, 'hash': '0007bc227e1c57a4a70e237cad00e7b7ce565155ab49166bc57397a26d339283'},
        {'height': 2, 'hash': '0002a26c902619fc964443264feb16f1e3e2d71322fc53dcb81cc5d797e273ed'},
        {'height': 3, 'hash': '0006f6c4e5bb8e97d65ac9f3fc4bcd8770a6350f9eed0943d84ce9ca65eac67f'},
    ]
    radix_resources = [
        'resource_rdx1tknxxxxxxxxxradxrdxxxxxxxxx009923554798xxxxxxxxxradxrd',
        'resource_rdx1nfxxxxxxxxxxsecpsgxxxxxxxxx004638826440xxxxxxxxxsecpsg',
        'resource_rdx1nfxxxxxxxxxxed25sgxxxxxxxxx002236757237xxxxxxxxxed25sg',
    ]
    xrpl_ledgers = [
        '3AA1A57F3E24012170CD2922194620B795D9CBA8698E79A4EEFA10A26A8F6592',
        'EDDBA0BAB31F6EEC15E0C3913B2CB0207D11F7F8020DC77C76CFED364AF3520C',
        '9F7C6331BE65A669963F42357757C6E0C47B7B2A52E67793E86AA87A877BC87A',
    ]
    aptos_accounts = [f'0x{value:064x}' for value in (1, 3, 4)]
    cardano_blocks = [
        'fb9087c9f1408a7bbd7b022fd294ab565fec8dd3a8ef091567482722a1fa4e30',
        '60188a8dcb6db0d80628815be2cf626c4d17cb3e826cebfca84adaff93ad492a',
        'c6646214a1f377aa461a0163c213fc6b86a559a2d6ebd647d54c4eb00aaab015',
    ]
    starknet_blocks = [
        '0x2a70fb03fe363a2d6be843343a1d81ce6abeda1e9bd5cc6ad8fa9f45e30fdeb',
        '0x4e1f77f39545afe866ac151ac908bd1a347a2a8a7d58bef1276db4f06fdf2f6',
        '0x3dc0a914e03f075189841f7e41ffcac0ec2c6d6b06c22def89149a51de39a74',
    ]
    elrond_accounts = [
        'erd1qqqqqqqqqqqqqqqpqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqplllst77y4l',
        'erd1rf4hv70arudgzus0ymnnsnc4pml0jkywg2xjvzslg0mz4nn2tg7q7k0t6p',
        'erd18mv2z6r2ksn4rfmm52tmhkc6x5tz6achmynvxftq4ay927029qqqmqpzfw',
    ]
    stacks_principal = 'SP000000000000000000002Q6VF78'
    stacks_principals = [stacks_principal, stacks_principal + '.pox-4', stacks_principal + '.pox-5']
    celestia_headers = {
        '15521793': 'C5858141B5FCF467EB2AA6C3E457B884A0D9533A59386B08B7590E3C69D9EA44',
        '15521794': '8DE5AE221DC66F0749067BBA865AA34A2AF14623A2A65599507CE065354C94C1',
        '15521795': '849D3A19D8DDD54A6241D559DDBB9223223346C0119E1AE61BB1BBC0259F41B4',
    }
    akash_owners = [
        'akash10cl5rm0cqnpj45knzakpa4cnvn5amzwp4lhcal',
        'akash1ccktptfkvdc67msasmesuy5m7gpc76z75kukpz',
        'akash1f6gmtjpx4r8qda9nxjwq26fp5mcjyqmaq5m6j7',
    ]
    filecoin_addresses = [f'0x{value:040x}' for value in (1, 2, 3)]
    cosmos_keys = ['cosmosvaloper1qphf0ferqcch0jca9hlqfm3x0eds3dpkcvpafp',
                   'cosmosvaloper1qr6sk28w4r6kqsg0737wzgu05505t4glezetwn',
                   'cosmosvaloper1q9p73lx07tjqc34vs8jrsu5pg3q4ha534uqv4w']
    polkadot_keys = ['0x72c606b7188cead0ec845a42ec33eb28417dc3d8c46d4c234ef48883d2a3c4ee',
                     '0xedc6be196a342694de69b7835fcf585ca875313faa2591021c8d8bdd08e30788',
                     '0xe23b02b4ea9cf23aae2d6f22248f7cd7c3af345f08feb6ce5e3a135d0cd4e08b']
    near_keys = ['near', 'wrap.near', 'aurora']
    solana_addresses = ['SysvarC1ock11111111111111111111111111111111',
                        'SysvarRent111111111111111111111111111111111',
                        'SysvarEpochSchedu1e111111111111111111111111']
    evm_balance_addresses = [f'0x{value:040x}' for value in (1, 2, 3)]
    bluesky_actors = ['did:plc:z72i7hdynmk6r22z27h6tvur', 'did:plc:ewvi7nxzyoun6zhxrhs64oiz',
                      'did:plc:oky5czdrnfjpqslsw2a5iclo']
    matrix_aliases = ['#matrix-docs:matrix.org', '#matrix-test:matrix.org', '#matrix-ops:matrix.org']
    ens_names = ['nick.eth', 'vitalik.eth', 'ur.integration-tests.eth']
    ens_offchain_names = ['brantly.eth', 'nick.eth', 'vitalik.eth']
    chainlink_feeds = [
        {'address': '0x5f4ec3df9cbd43714fe2740f5e3616155c5b8419', 'name': 'ETH / USD', 'decimals': 8},
        {'address': '0xf4030086522a5beea4988f8ca5b36dbc97bee88c', 'name': 'BTC / USD', 'decimals': 8},
        {'address': '0x2c1d072e956affc0d435cb7ac38ef18d24d9127c', 'name': 'LINK / USD', 'decimals': 8},
    ]
    blockscout_addresses = ['0xc02aaa39b223fe8d0a0e5c4f27ead9083c756cc2',
                            '0x6b175474e89094c44da98b954eedeac495271d0f',
                            '0xa0b86991c6218b36c1d19d4a2e9eb0ce3606eb48']
    threefold_node_ids = ['1', '2', '3']
    nostr_event_ids = [
        '919bebed5ec73504f67cc516a58bf5ae6285d63323f086becd0c3ac6f5f80602',
        '27a99026c487b5d756157901ca41b2d093d3a2d63a27112fe5a874c4c9f123e3',
        '0708143a224525037e712987c963567fecd6027b6d496cb1c16dc47ff5b8ec13',
    ]
    chainflip_swap_ids = ['500000', '500001', '500002']
    ritual_heights = [1, 2, 3]
    genesis_header_heights = [1, 2, 3]
    axelar_heights = [37269326, 37269327, 37269328]
    eigenlayer_operators = ['0x39beca54f450fcc4b31729a85b3e9655ec0081d6',
                            '0xdbed88d83176316fc46797b43adee927dc2ff2f5',
                            '0xdfcb21ac9b99de986d99f4ce5fce2a6542efe3a1']
    fhenix_chain_ids = ['1', '11155111', '84532']
    synapse_transaction_ids = [
        '0x03f210c1ca20f922b87e395880ea5af94e84278f4892273643afdf0644491b1d',
        '0x27a82e125fe92741873d9157309939e815072e087c9d7b04227d031120c7ef62',
        '0xb89537a3864b1c7e1e151328ba62e40df938ccb4a9181ecc91cf3052e4ae6a4a',
    ]
    connext_events = [
        {'transferId': '0x7c0c4ca4f09d21feac9ab324a5bb35ffb6f23723319568a109e1073cadee42ce',
         'transactionHash': '0xa752ce7e2af748be17a6f69230a920f043d0d1e91b7af0b4d6a2c6940127fcbb',
         'blockHash': '0x0f8957904d6f8b4e9a7b73322c2052fd21bc3cc29ee980b9067c86f321cb58ca',
         'blockNumber': 23276094, 'logIndex': 106},
        {'transferId': '0x1b22bd0c1c12485069ce19c7bc3f6298e86aeb6460006e3e38887783bf267f66',
         'transactionHash': '0x271782eebbb0ad943a6af3431011268498a647acdb5c481c7abe19ddefb9f501',
         'blockHash': '0x2e2d08d26f630009df53f0ad0d9db500b9256a799065b9df058f654c97bf8c2b',
         'blockNumber': 23274467, 'logIndex': 558},
        {'transferId': '0x0cce04c1f5dc197942f34807e4285c1f7a4f91c22d81d1855e2d13e28bc51144',
         'transactionHash': '0xa9eda28762f127e9f22ff12aed793c02c94e7cd6c7e3d9f937ce71965dcb3cd3',
         'blockHash': '0x1ca527f718e5a1f2e5f3692acb8c855efa37a660e4eb6fbdcbd0d1be1b235c7a',
         'blockNumber': 23263842, 'logIndex': 551},
    ]
    debridge_order_ids = [
        '0xd6b1d87ca8b986ec97162410a9704a50ae41293b6a0e5ac705ed9abdc73e79e5',
        '0x80860315f7918bac54a7d0b9ed5e8424b08750bc57326195f29e35d537195caa',
        '0x358c82eed67290bfb13fb08f80d117fb48bcd0b0d09c107c98200bd9a8b31471',
    ]
    stargate_message_ids = [

        '0xb1ba27d39f439904712169c56f68427b6b7349558c7306774c3fbe3895a83a76',
        '0x898442432d832b8d7fb9bb660cdc6a003f8a469875a112ed870ff754d7222fa9',
        '0x04a2ae37b3ee03e332c39085761396098ec8a1f0c96925d2d0ed1eae88ac5e40',
    ]
    hyperlane_ids = [
        '0x576afd006c7fadada3e2a8eb2548c0da8f876767ee509f72d75a6d0bb692d1cd',
        '0xfefe0b635977c6f182dc834a1e4bbde8fdefe6b3e55ff5cbc0e9453d28a26685',
        '0x76d17181a6930155b7d270a096c15a14b3721bd6d7fe933c752f3fab4e9f4412',
    ]
    questdb_symbols = ['BTC-USDT', 'ETH-USDT', 'SOL-USDT']
    wormhole_messages = {
        '1/19671a08a9cef6f3a04314ed478fc332a4966f41ad3e6fea76933dede9c6cdfe/1019980': 'e04e351599167cc0ac3eea8646b17d2394f2aa6336da7e2bcedfbb7c3de55e26',
        '1/19671a08a9cef6f3a04314ed478fc332a4966f41ad3e6fea76933dede9c6cdfe/1019979': '115f47d4b584e9dc0bc5a6773e8d4eca45c4e62ce8ad162e2eb6a83dfcd4aeb3',
        '1/19671a08a9cef6f3a04314ed478fc332a4966f41ad3e6fea76933dede9c6cdfe/1019978': '2ed0eb62f20495fa2a9405d992958339ceae5c462dc2e1665b2e9488c1413bca',
    }
    bittensor_blocks = [
        '0x0f4110f124542196f0a7a9dcfc5722b513c3db75d46c5bc04d0276db1719b243',
        '0x99782fe217285c58836d3acde394f0bdcb7ec06bc69feb8b5ad2a79f61b15fb8',
        '0x69741b39d4c8dbd69e460516ae4d6e3b81b33fc1b689ba1569da40a755042175',
    ]
    eclipse_addresses = [
        '11111111111111111111111111111111',
        'SysvarC1ock11111111111111111111111111111111',
        'SysvarRent111111111111111111111111111111111',
    ]
    stellar_ledgers = [
        {'sequence': 65247993, 'hash': 'c8deae88416e676c30358bef81cfbb7aa78546a7713d3c252653591e3c3340ce'},
        {'sequence': 65247992, 'hash': '4cc75f196c333bcc325fc90d1a42ea39209513e7ad1696c1866573d90a74d768'},
        {'sequence': 65247991, 'hash': 'd898b8941c4cb2d0c03d5cf5fac6fb18b52888102fdb3283c26b779a039054d9'},
    ]
    blocks = [
        {'seqno': 102765318, 'fileHash': 'fm6uQx6+r+QPcjvxtYiKq2RYdJ14If7BcskBcBGpFAY=',
         'rootHash': 'Y9wDd3pZpST/McLYMsPERk6s7WO6+p19kJ36oNcBOc8='},
        {'seqno': 102765319, 'fileHash': '8rGzd/bbQwbuEk76O1OyobR3vZoBnR6GWVbx4AZkLRc=',
         'rootHash': 'gzkgCwmATjDXVh41RK0tjESsu0V+EG0ApXxQe6zsOP4='},
        {'seqno': 102765320, 'fileHash': 'Y2mAEz86fWZD6YToEZrMbPnTg9aB0ZTRqX+RFwJVjKk=',
         'rootHash': 'Xhj82aH+7pa4qHMEe2NCR2/O0gzJy/nAL/VrYi0cLTU='},
    ]
    catalogues = [
        ('EOSIOOASIS', 'CQL_EOSIO_PUBLIC_SOURCE_JSON', 'EOSIOAccountName', accounts, 30000,
         {'apiUrl': 'https://vaulta.greymass.com/', 'accounts': accounts,
          'chainId': 'aca376f206b8fc25a6ed44dbdc66547c36c6c33e3a119ffbeaef943642f0e906'}),
        ('TONOASIS', 'CQL_TON_PUBLIC_SOURCE_JSON', 'TonBlockRootHash', [block['rootHash'] for block in blocks], 30000,
         {'restUrl': 'https://toncenter.com/api/v2/', 'globalId': -239, 'blocks': blocks}),
        ('HashgraphOASIS', 'CQL_HEDERA_PUBLIC_SOURCE_JSON', 'HederaAccountId', hedera_accounts, 20000,
         {'mirrorUrl': 'https://mainnet.mirrornode.hedera.com/api/v1/', 'network': 'mainnet',
          'consistency': 'LatestIndexed', 'accounts': hedera_accounts}),
        ('TelosOASIS', 'CQL_TELOS_PUBLIC_SOURCE_JSON', 'TelosAccountAddress', telos_addresses, 30000,
         {'rpcUrl': 'https://rpc.telos.net/', 'chainId': '0x28', 'addresses': telos_addresses}),
        ('StellarOASIS', 'CQL_STELLAR_PUBLIC_SOURCE_JSON', 'StellarLedgerSequence',
         [str(row['sequence']) for row in stellar_ledgers], 30000,
         {'horizonUrl': 'https://horizon.stellar.org/', 'ledgers': stellar_ledgers,
          'networkPassphrase': 'Public Global Stellar Network ; September 2015'}),
        ('AlgorandOASIS', 'CQL_ALGORAND_PUBLIC_SOURCE_JSON', 'AlgorandAddress', algorand_accounts, 30000,
         {'algodUrl': 'https://mainnet-api.algonode.cloud/', 'indexerUrl': 'https://mainnet-idx.algonode.cloud/',
          'genesisId': 'mainnet-v1.0', 'genesisHash': 'wGHE2Pwdvd7S12BL5FaOP20EGYesN73ktiC1qzkkit8=',
          'consistency': 'Current', 'accounts': algorand_accounts}),
        ('BitcoinOASIS', 'CQL_BITCOIN_PUBLIC_SOURCE_JSON', 'BitcoinBlockHash', bitcoin_blocks, 30000,
         {'rpcUrl': 'https://blockstream.info/api/', 'genesisHash': bitcoin_blocks[0], 'blockHashes': bitcoin_blocks}),
        ('ArweaveOASIS', 'CQL_ARWEAVE_PUBLIC_SOURCE_JSON', 'ArweaveBlockHash', arweave_blocks, 30000,
         {'restUrl': 'https://arweave.net/', 'network': 'arweave.N.1', 'blockHashes': arweave_blocks}),
        ('ZcashOASIS', 'CQL_ZCASH_PUBLIC_SOURCE_JSON', 'ZcashBlockHash', [row['hash'] for row in zcash_blocks], 30000,
         {'apiUrl': 'https://api.zecblock.com/',
          'genesisHash': '00040fe8ec8471911baa1db1266ea15dd06b4a8a5c453883c000b031973dce08', 'blocks': zcash_blocks}),
        ('RadixOASIS', 'CQL_RADIX_PUBLIC_SOURCE_JSON', 'RadixResourceAddress', radix_resources, 30000,
         {'gatewayUrl': 'https://mainnet.radixdlt.com/', 'networkId': 1,
          'consistency': 'PerQueryLedgerState', 'resources': radix_resources}),
        ('ActivityPubOASIS', None, 'MastodonStatusId', list(mastodon_ids), 30000, None),
        ('XRPLOASIS', 'CQL_XRPL_PUBLIC_SOURCE_JSON', 'XRPLLedgerHash', xrpl_ledgers, 30000,
         {'rpcUrl': 'https://s2.ripple.com:51234/', 'networkId': 0, 'ledgerHashes': xrpl_ledgers}),
        ('AptosOASIS', 'CQL_APTOS_PUBLIC_SOURCE_JSON', 'AptosAccountAddress', aptos_accounts, 30000,
         {'restUrl': 'https://api.mainnet.aptoslabs.com/v1/', 'chainId': 1,
          'consistency': 'PerQueryLedgerVersion', 'accounts': aptos_accounts}),
        ('CardanoOASIS', 'CQL_CARDANO_PUBLIC_SOURCE_JSON', 'CardanoBlockHash', cardano_blocks, 30000,
         {'restUrl': 'https://api.koios.rest/api/v1/', 'networkMagic': '764824073', 'blockHashes': cardano_blocks}),
        ('StarknetOASIS', 'CQL_STARKNET_PUBLIC_SOURCE_JSON', 'StarknetBlockHash', starknet_blocks, 30000,
         {'rpcUrl': 'https://starknet-rpc.publicnode.com/',
          'genesisHash': '0x47c3637b57c2b079b93c61539950c17e868a28f46cdef28f88521067f21e943',
          'blockHashes': starknet_blocks}),
        ('ElrondOASIS', 'CQL_ELROND_PUBLIC_SOURCE_JSON', 'ElrondAccountAddress', elrond_accounts, 30000,
         {'apiUrl': 'https://api.multiversx.com/', 'chainId': '1', 'consistency': 'LatestIndexed',
          'addresses': elrond_accounts}),
        ('BlockStackOASIS', 'CQL_STACKS_PUBLIC_SOURCE_JSON', 'StacksPrincipal', stacks_principals, 30000,
         {'apiUrl': 'https://api.hiro.so/', 'principals': stacks_principals}),
        ('CelestiaOASIS', 'CQL_CELESTIA_PUBLIC_SOURCE_JSON', 'CelestiaHeight', list(celestia_headers), 30000,
         {'rpcUrl': 'https://public-endpoint.celestia-mainnet.quiknode.pro/', 'chainId': 'celestia',
          'headers': celestia_headers}),
        ('AkashOASIS', 'CQL_AKASH_PUBLIC_SOURCE_JSON', 'AkashProviderAddress', akash_owners, 30000,
         {'apiUrl': 'https://console-api.akash.network/', 'providerOwners': akash_owners}),
        ('FilecoinOASIS', 'CQL_FILECOIN_PUBLIC_SOURCE_JSON', 'FilecoinAccountAddress', filecoin_addresses, 30000,
         {'rpcUrl': 'https://api.node.glif.io/rpc/v1', 'chainId': '0x13a', 'addresses': filecoin_addresses}),
        ('BittensorOASIS', 'CQL_BITTENSOR_PUBLIC_SOURCE_JSON', 'BittensorBlockHash', bittensor_blocks, 30000,
         {'rpcUrl': 'https://bittensor-finney.api.onfinality.io/public',
          'genesisHash': '0x2f0555cc76fc2840a25a6ea3b9637146806f1f44b090c175ffde2a7e5ab36c03',
          'blockHashes': bittensor_blocks}),
        ('EclipseOASIS', 'CQL_ECLIPSE_PUBLIC_SOURCE_JSON', 'EclipseAccountAddress', eclipse_addresses, 30000,
         {'rpcUrl': 'https://mainnetbeta-rpc.eclipse.xyz/',
          'genesisHash': 'EAQLJCV2mh23BsK2P9oYpV5CHVLDNHTxYss3URrNmg3s', 'addresses': eclipse_addresses}),
        ('TenderlyOASIS', 'CQL_TENDERLY_SANDBOX_PUBLIC_SOURCE_JSON', 'TenderlyPolygonAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://tenderly.rpc.polygon.community/', 'chainId': '0x89', 'addresses': evm_balance_addresses}),
        ('LensOASIS', 'CQL_LENS_PUBLIC_SOURCE_JSON', 'LensAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://rpc.lens.xyz/', 'chainId': '0xe8', 'addresses': evm_balance_addresses}),
        ('ZkSyncSSOOASIS', 'CQL_ZKSYNC_SSO_PUBLIC_SOURCE_JSON', 'ZkSyncSsoContractAddress', ["0x7230ae6d4a2c367ff8493a76c15f8832c62f9fe9","0x006ecc2d79242f1986b7cb5f636d6e3f499f1026","0x64fa4b6fcf655024e6d540e0dfca4142107d4fbc"], 30000,
         {'rpcUrl': 'https://sepolia.era.zksync.dev/', 'chainId': '0x12c', 'addresses': ["0x7230ae6d4a2c367ff8493a76c15f8832c62f9fe9","0x006ecc2d79242f1986b7cb5f636d6e3f499f1026","0x64fa4b6fcf655024e6d540e0dfca4142107d4fbc"]}),
        ('LensV2OASIS', 'CQL_LENS_V2_PUBLIC_SOURCE_JSON', 'LensV2ContractAddress', ["0xdb46d1dc155634fbc732f92e853b10b288ad5a1d","0xe7e7ead361f3aacd73a61a9bd6c10ca17f38e945","0xd4f2f33680fccb36748fa9831851643781608844"], 30000,
         {'rpcUrl': 'https://tenderly.rpc.polygon.community/', 'chainId': '0x89', 'addresses': ["0xdb46d1dc155634fbc732f92e853b10b288ad5a1d","0xe7e7ead361f3aacd73a61a9bd6c10ca17f38e945","0xd4f2f33680fccb36748fa9831851643781608844"]}),
        ('LitProtocolOASIS', 'CQL_LIT_CHIPOTLE_PUBLIC_SOURCE_JSON', 'LitChipotleContractAddress', ["0x3f91deaf16ff7c823ee65081d6bafa1ceea05ffc","0xaaaaa9120fe271f653cfdb6bf400db93d2dea7aa","0xa2d54cd1d1df1735718a857ac49caf9ecab0093b"], 30000,
         {'rpcUrl': 'https://mainnet.base.org/', 'chainId': '0x2105', 'addresses': ["0x3f91deaf16ff7c823ee65081d6bafa1ceea05ffc","0xaaaaa9120fe271f653cfdb6bf400db93d2dea7aa","0xa2d54cd1d1df1735718a857ac49caf9ecab0093b"]}),
        ('QuickNodeOASIS', 'CQL_QUICKNODE_PUBLIC_SOURCE_JSON', 'QuickNodeAccountAddress',
         ["0x0000000000000000000000000000000000000001","0x0000000000000000000000000000000000000002","0x0000000000000000000000000000000000000003"], 30000,
         {'rpcUrl': 'https://docs-demo.quiknode.pro/', 'chainId': '0x1', 'addresses': ["0x0000000000000000000000000000000000000001","0x0000000000000000000000000000000000000002","0x0000000000000000000000000000000000000003"]}),
        ('GelatoNetworkOASIS', 'CQL_GELATO_RELAY_PUBLIC_SOURCE_JSON', 'GelatoRelayContractAddress',
         ["0xabcc9b596420a9e9172fd5938620e265a0f9df92","0xb539068872230f20456cf38ec52ef2f91af4ae49","0x8598806401a63ddf52473f1b3c55bc9e33e2d73b"], 30000,
         {'rpcUrl': 'https://mainnet.base.org/', 'chainId': '0x2105', 'addresses': ["0xabcc9b596420a9e9172fd5938620e265a0f9df92","0xb539068872230f20456cf38ec52ef2f91af4ae49","0x8598806401a63ddf52473f1b3c55bc9e33e2d73b"]}),
        ('GitcoinPassportOASIS', 'CQL_GITCOIN_PASSPORT_PUBLIC_SOURCE_JSON', 'GitcoinPassportContractAddress', ["0xaa24a127d10c68c8f9ac06199aa606953cd82ee7","0x90e2c4472df225e8d31f44725b75ffaa244d5d33","0x45fa2e93d79fc44d44b697a94330031b8ccbf68e"], 30000,
         {'rpcUrl': 'https://mainnet.base.org/', 'chainId': '0x2105', 'addresses': ["0xaa24a127d10c68c8f9ac06199aa606953cd82ee7","0x90e2c4472df225e8d31f44725b75ffaa244d5d33","0x45fa2e93d79fc44d44b697a94330031b8ccbf68e"]}),
        ('RoninOASIS', 'CQL_RONIN_PUBLIC_SOURCE_JSON', 'RoninAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://api.roninchain.com/rpc/', 'chainId': '0x7e4', 'addresses': evm_balance_addresses}),
        ('ImmutableZkEVMOASIS', 'CQL_IMMUTABLE_ZKEVM_PUBLIC_SOURCE_JSON', 'ImmutableZkEVMAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://rpc.immutable.com/', 'chainId': '0x343b', 'addresses': evm_balance_addresses}),
        ('CosmosBlockChainOASIS', 'CQL_COSMOS_PUBLIC_SOURCE_JSON', 'CosmosValidatorAddress', cosmos_keys, 30000,
         {'restUrl': 'https://cosmoshub.api.kjnodes.com/', 'chainId': 'cosmoshub-4', 'addresses': cosmos_keys}),
        ('PolkadotOASIS', 'CQL_POLKADOT_PUBLIC_SOURCE_JSON', 'PolkadotBlockHash', polkadot_keys, 30000,
         {'rpcUrl': 'https://rpc.polkadot.io/', 'genesisHash': '0x91b171bb158e2d3848fa23a9f1c25182fb8e20313b2c1eb49219da7a70ce90c3', 'blockHashes': polkadot_keys}),
        ('NEAROASIS', 'CQL_NEAR_PUBLIC_SOURCE_JSON', 'NearAccountId', near_keys, 30000,
         {'rpcUrl': 'https://rpc.mainnet.fastnear.com/', 'networkId': 'mainnet', 'accounts': near_keys}),
        ('SolanaOASIS', 'CQL_SOLANA_SANDBOX_PUBLIC_SOURCE_JSON', 'SolanaAccountAddress', solana_addresses, 30000,
         {'rpcUrl': 'https://api.mainnet-beta.solana.com', 'genesisHash': '5eykt4UsFv8P8NJdTREpY1vzqKqZKvdpKuc147dw2N9d',
          'addresses': solana_addresses}),
        ('ScrollOASIS', 'CQL_SCROLL_PUBLIC_SOURCE_JSON', 'ScrollAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://scroll-rpc.publicnode.com/', 'chainId': '0x82750', 'addresses': evm_balance_addresses}),
        ('FantomOASIS', 'CQL_FANTOM_PUBLIC_SOURCE_JSON', 'FantomAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://rpcapi.fantom.network/', 'chainId': '0xfa', 'addresses': evm_balance_addresses}),
        ('MonadOASIS', 'CQL_MONAD_PUBLIC_SOURCE_JSON', 'MonadAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://rpc3.monad.xyz/', 'chainId': '0x8f', 'addresses': evm_balance_addresses}),
        ('RootstockOASIS', 'CQL_ROOTSTOCK_PUBLIC_SOURCE_JSON', 'RootstockAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://public-node.rsk.co/', 'chainId': '0x1e', 'addresses': evm_balance_addresses}),
        ('BNBChainOASIS', 'CQL_BNB_PUBLIC_SOURCE_JSON', 'BNBChainAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://bsc-dataseed.bnbchain.org/', 'chainId': '0x38', 'addresses': evm_balance_addresses}),
        ('OptimismOASIS', 'CQL_OPTIMISM_PUBLIC_SOURCE_JSON', 'OptimismAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://optimism-rpc.publicnode.com/', 'chainId': '0xa', 'addresses': evm_balance_addresses}),
        ('LineaOASIS', 'CQL_LINEA_PUBLIC_SOURCE_JSON', 'LineaAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://linea-rpc.publicnode.com/', 'chainId': '0xe708', 'addresses': evm_balance_addresses}),
        ('EthereumOASIS', 'CQL_ETHEREUM_SANDBOX_PUBLIC_SOURCE_JSON', 'EthereumAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://eth.drpc.org/', 'chainId': '0x1', 'addresses': evm_balance_addresses}),
        ('BaseOASIS', 'CQL_BASE_PUBLIC_SOURCE_JSON', 'BaseAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://mainnet.base.org/', 'chainId': '0x2105', 'addresses': evm_balance_addresses}),
        ('AvalancheOASIS', 'CQL_AVALANCHE_PUBLIC_SOURCE_JSON', 'AvalancheAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://api.avax.network/ext/bc/C/rpc', 'chainId': '0xa86a', 'addresses': evm_balance_addresses}),
        ('AbstractOASIS', 'CQL_ABSTRACT_PUBLIC_SOURCE_JSON', 'AbstractAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://api.mainnet.abs.xyz/', 'chainId': '0xab5', 'addresses': evm_balance_addresses}),
        ('ZkSyncOASIS', 'CQL_ZKSYNC_PUBLIC_SOURCE_JSON', 'ZkSyncAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://mainnet.era.zksync.io/', 'chainId': '0x144', 'addresses': evm_balance_addresses}),
        ('SeiOASIS', 'CQL_SEI_PUBLIC_SOURCE_JSON', 'SeiAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://evm-rpc.sei-apis.com/', 'chainId': '0x531', 'addresses': evm_balance_addresses}),
        ('BerachainOASIS', 'CQL_BERACHAIN_PUBLIC_SOURCE_JSON', 'BerachainAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://rpc.berachain.com/', 'chainId': '0x138de', 'addresses': evm_balance_addresses}),
        ('StoryProtocolOASIS', 'CQL_STORY_PUBLIC_SOURCE_JSON', 'StoryAccountAddress', evm_balance_addresses, 30000,
         {'rpcUrl': 'https://mainnet.storyrpc.io/', 'chainId': '0x5ea', 'addresses': evm_balance_addresses}),
        ('BlueSkyOASIS', 'CQL_BLUESKY_PUBLIC_SOURCE_JSON', 'BlueSkyActorDid', bluesky_actors, 30000,
         {'apiUrl': 'https://public.api.bsky.app/', 'actors': bluesky_actors}),
        ('MatrixOASIS', 'CQL_MATRIX_PUBLIC_SOURCE_JSON', 'MatrixRoomAlias', matrix_aliases, 30000,
         {'apiUrl': 'https://matrix.org/', 'aliases': matrix_aliases}),
        ('ENSOASIS', 'CQL_ENS_PUBLIC_SOURCE_JSON', 'EnsName', ens_names, 30000,
         {'rpcUrl': 'https://ethereum-rpc.publicnode.com/', 'names': ens_names}),
        ('ChainLinkOASIS', 'CQL_CHAINLINK_PUBLIC_SOURCE_JSON', 'ChainLinkFeedAddress',
         [feed['address'] for feed in chainlink_feeds], 30000,
         {'rpcUrl': 'https://eth.drpc.org/', 'chainId': '0x1', 'feeds': chainlink_feeds}),
        ('BlockscoutOASIS', 'CQL_BLOCKSCOUT_PUBLIC_SOURCE_JSON', 'BlockscoutAddress', blockscout_addresses, 30000,
         {'apiUrl': 'https://eth.blockscout.com/api/v2/', 'addresses': blockscout_addresses}),
        ('ThreeFoldOASIS', 'CQL_THREEFOLD_PUBLIC_SOURCE_JSON', 'ThreeFoldNodeId', threefold_node_ids, 30000,
         {'apiUrl': 'https://gridproxy.grid.tf/', 'nodeIds': threefold_node_ids}),
        ('NostrOASIS', 'CQL_NOSTR_PUBLIC_SOURCE_JSON', 'NostrEventId', (nostr_seed['ids'] if nostr_seed else nostr_event_ids), 30000,
         {'relayUrl': nostr_seed['url'] if nostr_seed else 'wss://relay.damus.io/',
          'eventIds': nostr_seed['ids'] if nostr_seed else nostr_event_ids}),
        ('ChainflipOASIS', 'CQL_CHAINFLIP_PUBLIC_SOURCE_JSON', 'ChainflipSwapId', chainflip_swap_ids, 30000,
         {'apiUrl': 'https://chainflip-swap.chainflip.io/', 'swapIds': chainflip_swap_ids}),
        ('RitualOASIS', 'CQL_RITUAL_PUBLIC_SOURCE_JSON', 'RitualBlockHeight',
         [str(height) for height in ritual_heights], 30000, {'heights': ritual_heights}),
        ('HyperlaneOASIS', 'CQL_HYPERLANE_PUBLIC_SOURCE_JSON', 'HyperlaneMessageId', hyperlane_ids, 30000,
         {'apiUrl': 'https://explorer4.hasura.app/v1/graphql', 'messageIds': hyperlane_ids}),
        ('QuestDBOASIS', 'CQL_QUESTDB_SYMBOL_SOURCE_JSON', 'QuestDbSymbol', questdb_symbols, 30000,
         {'endpoint': 'https://demo.questdb.io/api/v1/sql/execute', 'dataset': 'questdb-demo-trades',
          'symbols': questdb_symbols}),
        ('WormholeOASIS', 'CQL_WORMHOLE_PUBLIC_SOURCE_JSON', 'WormholeOperationId', list(wormhole_messages), 30000,
         {'apiUrl': 'https://api.wormholescan.io/', 'messages': wormhole_messages}),
        ('MidenOASIS', 'CQL_MIDEN_PUBLIC_SOURCE_JSON', 'MidenBlockHeight',
         [str(height) for height in genesis_header_heights], 30000, {'heights': genesis_header_heights}),
        ('EspressoSystemsOASIS', 'CQL_ESPRESSO_PUBLIC_SOURCE_JSON', 'EspressoBlockHeight',
         [str(height) for height in genesis_header_heights], 30000, {'heights': genesis_header_heights}),
        ('AxelarOASIS', 'CQL_AXELAR_PUBLIC_SOURCE_JSON', 'AxelarBlockHeight',
         [str(height) for height in axelar_heights], 30000, {'heights': axelar_heights}),
        ('EigenLayerOASIS', 'CQL_EIGENLAYER_PUBLIC_SOURCE_JSON', 'EigenLayerOperatorAddress',
         eigenlayer_operators, 30000, {'addresses': eigenlayer_operators}),
        ('FhenixOASIS', 'CQL_FHENIX_PUBLIC_SOURCE_JSON', 'FhenixChainId',
         fhenix_chain_ids, 30000, {'chainIds': fhenix_chain_ids}),
        ('LayerZeroV2OASIS', 'CQL_LAYERZERO_V2_PUBLIC_SOURCE_JSON', 'LayerZeroMessageId',
         stargate_message_ids, 30000, {'messageIds': stargate_message_ids}),
        ('StargateOASIS', 'CQL_STARGATE_PUBLIC_SOURCE_JSON', 'StargateMessageId',
         stargate_message_ids, 30000, {'messageIds': stargate_message_ids}),
        ('deBridgeOASIS', 'CQL_DEBRIDGE_PUBLIC_SOURCE_JSON', 'DeBridgeOrderId',
         debridge_order_ids, 30000, {'messageIds': debridge_order_ids}),
        ('ConnextOASIS', 'CQL_CONNEXT_PUBLIC_SOURCE_JSON', 'ConnextTransferId',
         [event['transferId'] for event in connext_events], 30000, {'events': connext_events}),
        ('SynapseOASIS', 'CQL_SYNAPSE_PUBLIC_SOURCE_JSON', 'SynapseTransactionId',
         synapse_transaction_ids, 30000, {'messageIds': synapse_transaction_ids}),
        ('ENSOffchainOASIS', 'CQL_ENSOFFCHAIN_PUBLIC_SOURCE_JSON', 'ENSOffchainName',
         ens_offchain_names, 30000, {'origin': 'https://api.web3.bio/', 'names': ens_offchain_names}),
    ]
    requested = set(selected_providers)
    mixed_native = os.environ.get('OASIS_SANDBOX_BROWSER_NATIVE_GUID_FEDERATION') == 'true'
    if mixed_native and requested not in ({'LocalFileOASIS', 'ReservoirOASIS'}, {'ElasticsearchOASIS', 'PostgreSQLOASIS'}):
        raise RuntimeError('The exact native GUID federation needs an approved pair')
    shared_native_id = str(uuid4()) if mixed_native and 'LocalFileOASIS' in requested else None
    if 'HolonymOASIS' in requested:
        # Stable HolonymAttestationQuerySource.LogicalId values for the three reviewed public attestations.
        ids = ['273e1902-e327-87f7-8b20-d9df9ab70322', 'ab332d6f-860f-889b-b9da-5cb77786495e',
               'e0cade44-cae9-8a49-a564-8dc9220158c4']
        catalogues.append(('HolonymOASIS', None, None, ids, 30000, {}))
        environment['CQL_HOLONYM_ATTESTATION_QUERY_SOURCE_OWNER'] = '76bc3a66-0d97-4ad3-96d6-55e69d9621ad'
    if 'SelfProtocolOASIS' in requested:
        # Stable SelfProtocolRegistryQuerySource.LogicalId values for public registry IDs 1, 3 and 4.
        ids = ['25540603-bc98-8293-ab51-2d6de4756494', '3121071b-5d83-8792-9750-b2492064b054',
               '3d5fea88-b71b-8713-899b-74ade0e7a7b3']
        catalogues.append(('SelfProtocolOASIS', None, None, ids, 30000, {}))
        environment['CQL_SELF_PROTOCOL_REGISTRY_QUERY_SOURCE_OWNER'] = '76bc3a66-0d97-4ad3-96d6-55e69d9621ac'
    if 'SubqueryOASIS' in requested:
        # Stable SubqueryDictionaryBlockQuerySource.LogicalId values for the three reviewed transfer heights.
        ids = ['a054932f-ff0a-801f-a0f2-d5844570bf05', 'cae02357-3d93-8c80-9930-823c8da22e57',
               '3e42c490-796b-832c-bb4e-97a8cd47eb86']
        catalogues.append(('SubqueryOASIS', None, None, ids, 30000, {}))
        environment['CQL_SUBQUERY_DICTIONARY_QUERY_SOURCE_OWNER'] = '76bc3a66-0d97-4ad3-96d6-55e69d9621ab'
    if 'DecentralandOASIS' in requested:
        # Stable DecentralandSceneQuerySource.LogicalId values for parcels 0,0; -53,71; and -100,-50.
        ids = ['63b26876-9d73-8a7a-ab55-d7ec56afa91b', '40287638-5346-8ae5-96dc-e03ad20a472d',
               '57d24a31-780a-8414-96ed-59565c270815']
        catalogues.append(('DecentralandOASIS', None, None, ids, 30000, {}))
        environment['CQL_DECENTRALAND_SCENE_QUERY_SOURCE_OWNER'] = '76bc3a66-0d97-4ad3-96d6-55e69d9621aa'
    if 'SEEDSOASIS' in requested:
        # Stable logical IDs for the reviewed Telos settings.
        ids = ('756b679d-699d-8cfb-b4dd-5d50e9422f2d',
               '183b4b03-56f3-8805-96e4-9d5fb87e5e1b',
               'f0f2a18d-c29c-856c-a6a7-2459fc5f8175')
        catalogues.append(('SEEDSOASIS', None, None, ids, 30000, {}))
        environment['CQL_SEEDS_SETTINGS_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-000000000003'
    if 'PolygonIDOASIS' in requested:
        # Stable logical IDs for the commit-pinned iden3 schemas.
        ids = ('9527585e-cba0-8dc0-9343-bfb2ea5a79a1',
               '95286e84-91bd-8cd0-839b-edb4b6636a43',
               '9b845161-781d-857e-8e94-2e13c34c6f9f')
        catalogues.append(('PolygonIDOASIS', None, None, ids, 30000, {}))
        environment['CQL_POLYGON_ID_SCHEMA_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-000000000004'
    if 'LayerZeroOASIS' in requested:
        # Stable LayerZeroV1EndpointQuerySource.LogicalId values for Ethereum, Polygon and Arbitrum.
        ids = ('3ed13cad-022d-8c08-a771-4464f346769f',
               '47f43cf6-8466-8ff0-b992-1312d5f74177',
               '94ec766b-9965-8600-b3e5-5c943fabe462')
        catalogues.append(('LayerZeroOASIS', None, None, ids, 30000, {}))
        environment['CQL_LAYERZERO_V1_ENDPOINT_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-000000000005'
    if 'WorldIDOASIS' in requested:
        # Stable WorldIdProtocolQuerySource.LogicalId values for three reviewed public components.
        ids = ('18189137-ea90-822b-a009-47095df0a245',
               'ad66322d-7cd7-8aae-8691-74e5a51b00e9',
               'c2fd7dee-bb68-8026-a333-f369b09ff2cb')
        catalogues.append(('WorldIDOASIS', None, None, ids, 30000, {}))
        environment['CQL_WORLD_ID_PROTOCOL_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-000000000006'
    if 'ReclaimProtocolOASIS' in requested:
        # Stable ReclaimVerifierQuerySource.LogicalId values for Base, Arbitrum and Polygon.
        ids = ('2e888504-ffa7-88d8-b1ef-f1e0d21e0f8a',
               'e729201a-1e28-8256-9a9c-ff9413acdfb9',
               '1ed93a17-ea22-8be0-8e1f-a4b5b3ba672d')
        catalogues.append(('ReclaimProtocolOASIS', None, None, ids, 30000, {}))
        environment['CQL_RECLAIM_VERIFIER_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-000000000007'
    if 'LivepeerOASIS' in requested:
        # Stable LivepeerOrchestratorQuerySource.LogicalId values for three reviewed orchestrators.
        ids = ('7c0d6411-c9a2-8db9-a70e-e642ad52562c',
               '9632e5da-beee-84ce-8da0-de842541725c',
               'f5a03ab6-73db-8c44-b53e-f9d997aeb235')
        catalogues.append(('LivepeerOASIS', None, None, ids, 30000, {}))
        environment['CQL_LIVEPEER_ORCHESTRATOR_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-000000000008'
    if 'PushProtocolOASIS' in requested:
        ids = ('38fce5ce-cfc5-896f-949e-50d032303890',
               '3fc8ae23-4845-8008-9cec-ddc74e41bef0',
               '07acd680-8ec7-8247-ad59-b4afd0e539b0')
        catalogues.append(('PushProtocolOASIS', None, None, ids, 30000, {}))
        environment['CQL_PUSH_PUBLIC_CHANNEL_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-000000000009'
    if 'DiscordOASIS' in requested:
        ids = ('0f049769-e041-82c3-ab6f-9eba46884b11',
               '8a4d7e68-fdff-87b8-a0ff-ff53e8540086',
               '083f2161-6029-8c4d-bae8-e0df04340ee7')
        catalogues.append(('DiscordOASIS', None, None, ids, 30000, {}))
        environment['CQL_DISCORD_PUBLIC_GUILD_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-00000000000a'
    if 'TheGraphOASIS' in requested:
        # Stable logical IDs for the reviewed Arbitrum, Ethereum and Gnosis deployments.
        ids = ('90364f9e-95c4-8e84-9c06-6825b319db17',
               '51601245-70d1-842b-9497-d5968e7b138e',
               '8875c00c-2dfc-852f-add0-379e2bb5aa37')
        catalogues.append(('TheGraphOASIS', None, None, ids, 30000, {}))
        environment['CQL_THE_GRAPH_STUDIO_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-00000000000b'
    if 'TheSandboxOASIS' in requested:
        # Stable SandboxContractQuerySource.LogicalId values for land, sand and asset.
        ids = ('4fc4c4cf-2360-8925-bc0c-9d6c74006bf6',
               '23ff131e-0e84-8014-bd95-8ac17f7fc96b',
               '54f077a5-c291-8340-8a10-f0c4bb821ab4')
        catalogues.append(('TheSandboxOASIS', None, None, ids, 30000, {}))
        environment['CQL_SANDBOX_CONTRACT_QUERY_SOURCE_OWNER'] = 'b05b1234-1000-4000-8000-000000000002'
    if 'CivicOASIS' in requested:
        # Stable CivicNetworkQuerySource.LogicalId values for public network IDs 1, 4 and 10.
        ids = ['2cbb22a0-2ba4-8874-a8e8-4fac1ba0f164', 'c9cad23a-1549-880d-b10a-19f5c4d1a69f',
               'da11ba5e-68a1-80e6-a0bb-182fe9b73dfe']
        catalogues.append(('CivicOASIS', None, None, ids, 30000, {}))
        environment['CQL_CIVIC_NETWORK_QUERY_SOURCE_OWNER'] = '76bc3a66-0d97-4ad3-96d6-55e69d9621a9'
    if 'MapLibreOASIS' in requested:
        # Stable MapLibreStyleQuerySource.LogicalId values for the world, bright and terrain styles.
        ids = ['a147ac56-0516-87f1-9760-dfedcc8d5be3', '74ee0af6-b6a4-85e1-ba0d-00ac1ae2d27f',
               '2fd0989a-4193-8788-9c5b-a593ab06e3ad']
        catalogues.append(('MapLibreOASIS', None, None, ids, 30000, {}))
        environment['CQL_MAPLIBRE_STYLE_QUERY_SOURCE_OWNER'] = '76bc3a66-0d97-4ad3-96d6-55e69d9621a8'
    if 'OracleObjectStorageOASIS' in requested:
        owner = '76bc3a66-0d97-4ad3-96d6-55e69d9621a7'
        keys = ['bds-livelabs/env.sh', 'bds-livelabs/download-all-hdfs-data.sh', 'bds-livelabs/download-all-objstore.sh']
        # Stable OracleObjectStoragePublicMetadataQuerySource.LogicalId values for the reviewed metadata targets.
        ids = ['56c93dcd-e6bb-8ae8-bddb-e590d7872239', 'e05df55b-39b7-8cb7-a46e-765dd2e1edec',
               '0fa77a4c-c601-8676-9427-707d04cfe6e1']
        catalogues.append(('OracleObjectStorageOASIS', None, None, ids, 30000, {}))
        environment['CQL_ORACLE_OBJECT_STORAGE_QUERY_SOURCE_JSON'] = json.dumps(
            {'owner': owner, 'keys': keys, 'probe': keys[0]}, separators=(',', ':'))
    if 'DaprOASIS' in requested:
        if dapr_plan is None:
            raise ValueError('Dapr requires its fresh native provisioning plan.')
        dapr_ids = [dapr_plan['prefix'] + suffix for suffix in ('e', '1', '2')]
        catalogues.append(('DaprOASIS', None, None, dapr_ids, 30000, {}))
        environment.update(OASIS_SANDBOX_DAPR='true', CQL_DAPR_QUERY_STORE='cosmic-teaching',
                           CQL_DAPR_QUERY_GRPC_ENDPOINT='http://127.0.0.1:54862/',
                           CQL_DAPR_QUERY_PROBE_ID=dapr_ids[0],
                           CQL_DAPR_QUERY_SIDECAR_TOKEN=dapr_plan['sidecarToken'])
    if 'ProofOfHumanityOASIS' in requested:
        owner = '76bc3a66-0d97-4ad3-96d6-55e69d9621a6'
        addresses = [f'0x{value:040x}' for value in (1, 2, 3)]
        # Stable ProofOfHumanityRegistryQuerySource.LogicalId values for these public addresses.
        ids = ['bbc9321d-9063-8416-883a-6fcc9b8494af', '7e6ab24d-49a1-89b7-bae4-5243f05f0085',
               'cd9bbf9b-451e-83f0-a54a-607dc5556532']
        catalogues.append(('ProofOfHumanityOASIS', None, None, ids, 30000, {}))
        environment['CQL_PROOF_OF_HUMANITY_QUERY_SOURCE_JSON'] = json.dumps(
            {'owner': owner, 'addresses': addresses, 'probe': addresses[0]}, separators=(',', ':'))
    if 'CloudinaryOASIS' in requested:
        owner = '76bc3a66-0d97-4ad3-96d6-55e69d9621a5'
        assets = ['sample.jpg', 'dog.jpg', 'kitten.jpg']
        # Stable CloudinaryPublicImageQuerySource.LogicalId values for this exact fixture owner and catalogue.
        ids = ['6c914858-5ac8-81df-9967-4cd364e860f6', 'b1893078-675c-8c5f-825d-821f28ed949b',
               'ae32f6ce-4f2e-80fc-a96f-0e7b275050da']
        catalogues.append(('CloudinaryOASIS', None, None, ids, 30000, {}))
        environment['CQL_CLOUDINARY_QUERY_SOURCE_JSON'] = json.dumps(
            {'owner': owner, 'assets': assets, 'probe': assets[0]}, separators=(',', ':'))
    for provider, configuration_key, keys in (
        ('PolygonOASIS', 'CQL_POLYGON_HEADER_CATALOGUE_OWNER',
         ('218da804-89fd-863e-9df4-cb8ff525994d', 'f0ef5de7-4e3e-8854-980d-0b14ee15c802', '742ff7d1-1248-8daf-b087-39f0fb187bd5')),
        ('ArbitrumOASIS', 'CQL_ARBITRUM_HEADER_CATALOGUE_OWNER',
         ('5b2c001e-bf19-8ef7-8988-2b12937ac5a5', '3ab8f4bd-54d7-8e99-a4b8-82e1047c06a1', '5054d28a-0749-84b5-9d92-61cfa0dcecb5')),
    ):
        if provider in requested:
            catalogues.append((provider, None, None, keys, 30000, {}))
            environment[configuration_key] = 'b05b1234-1000-4000-8000-000000000194'
    if 'AppwriteOASIS' in requested:
        if appwrite_seed is None or len(appwrite_seed['ids']) != 3:
            raise RuntimeError('Owned Appwrite document catalogue is required.')
        catalogues.append(('AppwriteOASIS', None, None, appwrite_seed['ids'], 30000, {}))
        environment['CQL_APPWRITE_LOCAL_DOCUMENT_READER'] = appwrite_seed['key']
        environment['CQL_APPWRITE_LOCAL_PROBE'] = appwrite_seed['ids'][0]
    if 'AztecOASIS' in requested:
        environment['CQL_AZTEC_FINALIZED_CATALOGUE_OWNER'] = str(uuid4())
        aztec_ids = ['2292b1f1-0069-b433-619b-128600dd787a', '0ab9ffd9-0816-a399-0323-24f690486a59', '187eb252-7ed9-f8af-3c59-5724adc9bafc']
        catalogues.append(('AztecOASIS', None, None, aztec_ids, 30000, {}))

    if 'FarcasterOASIS' in requested:
        environment['CQL_FARCASTER_CAST_CATALOGUE_OWNER'] = str(uuid4())
        farcaster_ids = ['950781f5-e58c-3b78-b991-967923770646', 'bae283c3-b38b-9651-3e17-dd728b2e5407', '07c60594-cf75-9934-ae6e-13d66227aafa']
        catalogues.append(('FarcasterOASIS', None, None, farcaster_ids, 30000, {}))

    if 'BasechainOASIS' in requested:
        if basechain_seed is None or len(basechain_seed['records']) != 3:
            raise RuntimeError('Loom Basechain requires the exact owned native headers.')
        catalogues.append(('BasechainOASIS', None, None,
                           [row['id'] for row in basechain_seed['records']], 30000, {}))
        environment.update(CQL_LOOM_BASECHAIN_OWNED_HEADERS=json.dumps([
                               {'Id': row['id'], 'Height': row['height'], 'Hash': row['hash'], 'Parent': row['parent']}
                               for row in basechain_seed['records']]),
                           CQL_LOOM_BASECHAIN_OWNED_OWNER=basechain_seed['owner'],
                           SSL_CERT_FILE='/run/oasis-loom-basechain-ca.pem')

    if 'NeonOASIS' in requested:
        if neon_seed is None or len(neon_seed['ids']) != 3:
            raise RuntimeError('Neon requires the exact native timeline catalogue.')
        catalogues.append(('NeonOASIS', None, None, neon_seed['ids'], 30000, {}))
        environment.update(CQL_NEON_OWNED_READER=neon_seed['reader'],
                           CQL_NEON_OWNED_TIMELINE=neon_seed['timeline'])

    if 'CeramicOASIS' in requested:
        if ceramic_seed is None or len(ceramic_seed['ids']) != 3:
            raise RuntimeError('Ceramic requires the exact native signed stream catalogue.')
        catalogues.append(('CeramicOASIS', None, None, ceramic_seed['ids'], 30000, {}))
        environment.update(CQL_CERAMIC_OWNED_READ_TOKEN=ceramic_seed['reader'],
                           CQL_CERAMIC_OWNED_IDS=','.join(ceramic_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-ceramic-ca.pem')

    if 'FlyIOOASIS' in requested:
        if fly_seed is None or len(fly_seed['ids']) != 3:
            raise RuntimeError('Fly.io requires the exact first-party Postgres Flex catalogue.')
        catalogues.append(('FlyIOOASIS', None, None, fly_seed['ids'], 30000, {}))
        environment['CQL_FLY_POSTGRES_OWNED_READ_PASSWORD'] = fly_seed['password']

    for provider, prefix in (('AlgoliaOASIS', 'CQL_ALGOLIA_DEMO'), ('GoldskyOASIS', 'CQL_GOLDSKY_TAIKO')):
        if provider in requested:
            ids = [str(uuid4()) for _ in range(3)]
            catalogues.append((provider, None, None, ids, 30000, {}))
            environment.update({prefix + '_OWNER': str(uuid4()), prefix + '_IDS': ','.join(ids)})

    if 'AzureStorageOASIS' in requested:
        azure_blob_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('AzureStorageOASIS', None, None, azure_blob_ids, 30000, {}))
        environment.update(CQL_AZURE_BLOB_PUBLIC_OBJECT_OWNER=str(uuid4()),
                           CQL_AZURE_BLOB_PUBLIC_OBJECT_IDS=','.join(azure_blob_ids))

    if 'GoogleCloudOASIS' in requested:
        gcs_object_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('GoogleCloudOASIS', None, None, gcs_object_ids, 30000, {}))
        environment.update(CQL_GCS_PUBLIC_OBJECT_OWNER=str(uuid4()),
                           CQL_GCS_PUBLIC_OBJECT_IDS=','.join(gcs_object_ids))

    if 'TigrisOASIS' in requested:
        tigris_object_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('TigrisOASIS', None, None, tigris_object_ids, 30000, {}))
        environment.update(CQL_TIGRIS_PUBLIC_OBJECT_OWNER=str(uuid4()),
                           CQL_TIGRIS_PUBLIC_OBJECT_IDS=','.join(tigris_object_ids))

    if 'LoomOASIS' in requested:
        loom_video_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('LoomOASIS', None, None, loom_video_ids, 30000, {}))
        environment.update(CQL_LOOM_PUBLIC_VIDEO_OWNER=str(uuid4()),
                           CQL_LOOM_PUBLIC_VIDEO_IDS=','.join(loom_video_ids))

    if 'AlchemyOASIS' in requested:
        alchemy_token_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('AlchemyOASIS', None, None, alchemy_token_ids, 30000, {}))
        environment.update(CQL_ALCHEMY_NFT_OWNER=str(uuid4()),
                           CQL_ALCHEMY_NFT_IDS=','.join(alchemy_token_ids))

    if 'LocalFileOASIS' in requested:
        owner = str(uuid4())
        records = []
        for index in range(3):
            record_id = shared_native_id if index == 0 and shared_native_id else str(uuid4())
            payload = json.dumps({
                'Id': record_id, 'CreatedByAvatarId': owner, 'IsPublic': True,
                'Name': f'LocalFile teaching row {index + 1}',
            }, separators=(',', ':')).encode('utf-8')
            records.append({'id': record_id, 'sha256': sha256(payload).hexdigest(),
                            'contentBase64': b64encode(payload).decode('ascii')})
        source_records = [{'id': row['id'], 'sha256': row['sha256']} for row in records]
        environment['CQL_LOCALFILE_PUBLIC_SOURCE_JSON'] = json.dumps({
            'schema': 1, 'directory': '/data/COSMIC/Track9LocalFile',
            'sourceOwner': owner, 'records': source_records,
        }, separators=(',', ':'))
        environment['CQL_LOCALFILE_PUBLIC_BOOTSTRAP_JSON'] = json.dumps({
            'schema': 1, 'records': records,
        }, separators=(',', ':'))
        catalogues.append(('LocalFileOASIS', None, None, [row['id'] for row in records], 30000, {}))

    if 'SuiOASIS' in requested:
        object_ids = [f'0x{value:064x}' for value in (5, 6, 7)]
        catalogues.append(('SuiOASIS', 'CQL_SUI_PUBLIC_SOURCE_JSON', 'SuiObjectId', object_ids, 30000, {
            'graphqlUrl': 'https://graphql.mainnet.sui.io/graphql',
            'genesisDigest': '4btiuiMPvEENsttpZC7CZ53DruC3MAgfznDbASZ7DR6S',
            'consistency': 'PerQueryCheckpoint',
            'objects': object_ids,
        }))

    if 'SuiZkLoginOASIS' in requested:
        zklogin_issuer_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('SuiZkLoginOASIS', None, None, zklogin_issuer_ids, 30000, {}))
        environment.update(CQL_SUI_ZKLOGIN_OWNER=str(uuid4()),
                           CQL_SUI_ZKLOGIN_IDS=','.join(zklogin_issuer_ids))

    if 'TelegramOASIS' in requested:
        telegram_post_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('TelegramOASIS', None, None, telegram_post_ids, 30000, {}))
        environment.update(CQL_TELEGRAM_POST_OWNER=str(uuid4()),
                           CQL_TELEGRAM_POST_IDS=','.join(telegram_post_ids))

    if 'zkPassOASIS' in requested:
        zkpass_attestation_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('zkPassOASIS', None, None, zkpass_attestation_ids, 30000, {}))
        environment.update(CQL_ZKPASS_ATTESTATION_OWNER=str(uuid4()),
                           CQL_ZKPASS_ATTESTATION_IDS=','.join(zkpass_attestation_ids))

    if 'ChainlinkFunctionsOASIS' in requested:
        functions_ids = [str(uuid4()) for _ in range(3)]
        catalogues.append(('ChainlinkFunctionsOASIS', None, None, functions_ids, 30000, {}))
        environment.update(CQL_CHAINLINK_FUNCTIONS_OWNER=str(uuid4()),
                           CQL_CHAINLINK_FUNCTIONS_IDS=','.join(functions_ids))

    if 'ReservoirOASIS' in requested:
        if reservoir_seed is None:
            raise RuntimeError('The proven owned Reservoir catalogue is required.')
        reservoir_ids = [shared_native_id or str(uuid4()), str(uuid4()), str(uuid4())]
        catalogues.append(('ReservoirOASIS', None, None, reservoir_ids, 30000, {}))
        environment.update(CQL_RESERVOIR_OWNED_OWNER=str(uuid4()),
                           CQL_RESERVOIR_OWNED_CONTRACT=reservoir_seed['contract'],
                           CQL_RESERVOIR_OWNED_READER=reservoir_seed['reader'],
                           CQL_RESERVOIR_OWNED_IDS=','.join(reservoir_ids),
                           SSL_CERT_FILE='/run/oasis-reservoir-ca.pem')

    if 'Web3CoreOASIS' in requested:
        if web3core_seed is None or len(web3core_seed['ids']) != 3:
            raise RuntimeError('Web3Core requires the exact deployed storage contract catalogue.')
        catalogues.append(('Web3CoreOASIS', None, None, web3core_seed['ids'], 30000, {}))
        environment.update(CQL_WEB3CORE_OWNED_CONTRACT=web3core_seed['address'],
                           CQL_WEB3CORE_OWNED_BYTECODE_SHA256=web3core_seed['digest'],
                           CQL_WEB3CORE_OWNED_IDS=','.join(web3core_seed['ids']))

    if 'OnionOASIS' in requested:
        if onion_seed is None or len(onion_seed['ids']) != 3:
            raise RuntimeError('Onion requires the exact native Tor catalogue.')
        catalogues.append(('OnionOASIS', None, None, onion_seed['ids'], 30000, {}))
        environment.update(CQL_ONION_OWNED_ORIGIN=onion_seed['origin'],
                           CQL_ONION_OWNED_READ_TOKEN=onion_seed['token'],
                           CQL_ONION_OWNED_RECORD_KEY=onion_seed['key'],
                           CQL_ONION_OWNED_IDS=','.join(onion_seed['ids']))

    if 'NileOASIS' in requested:
        if nile_seed is None or len(nile_seed['ids']) != 3:
            raise RuntimeError('Nile requires the exact official local engine catalogue.')
        catalogues.append(('NileOASIS', None, None, nile_seed['ids'], 30000, {}))
        environment['CQL_NILE_OWNED_READ_PASSWORD'] = nile_seed['password']

    if 'FaunaOASIS' in requested:
        if fauna_seed is None or len(fauna_seed['ids']) != 3:
            raise RuntimeError('Fauna requires the exact native FQL catalogue.')
        catalogues.append(('FaunaOASIS', None, None, fauna_seed['ids'], 30000, {}))
        environment.update(CQL_FAUNA_OWNED_READ_TOKEN=fauna_seed['reader'],
                           CQL_FAUNA_OWNED_IDS=','.join(fauna_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-fauna-ca.pem')

    if 'PolybaseOASIS' in requested:
        if polybase_seed is None or len(polybase_seed['ids']) != 3:
            raise RuntimeError('Polybase requires the exact official node catalogue.')
        catalogues.append(('PolybaseOASIS', None, None, polybase_seed['ids'], 30000, {}))
        environment.update(CQL_POLYBASE_OWNED_READ_TOKEN=polybase_seed['reader'],
                           CQL_POLYBASE_OWNED_IDS=','.join(polybase_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-polybase-ca.pem')

    if 'NetlifyBlobsOASIS' in requested:
        if netlify_seed is None or len(netlify_seed['ids']) != 3:
            raise RuntimeError('Netlify Blobs requires the exact native filesystem catalogue.')
        catalogues.append(('NetlifyBlobsOASIS', None, None, netlify_seed['ids'], 30000, {}))
        environment.update(CQL_NETLIFY_BLOBS_OWNED_READ_TOKEN=netlify_seed['reader'],
                           CQL_NETLIFY_BLOBS_OWNED_IDS=','.join(netlify_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-netlify-ca.pem')

    if 'FastlyOASIS' in requested:
        if fastly_seed is None or len(fastly_seed['ids']) != 3:
            raise RuntimeError('Fastly requires the exact native Viceroy KV catalogue.')
        catalogues.append(('FastlyOASIS', None, None, fastly_seed['ids'], 30000, {}))
        environment.update(CQL_FASTLY_OWNED_READ_TOKEN=fastly_seed['reader'],
                           CQL_FASTLY_OWNED_IDS=','.join(fastly_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-fastly-ca.pem')

    if 'CloudflareOASIS' in requested:
        if workers_kv_seed is None or len(workers_kv_seed['ids']) != 3:
            raise RuntimeError('Cloudflare Workers KV requires the exact owned namespace catalogue.')
        catalogues.append(('CloudflareOASIS', None, None, workers_kv_seed['ids'], 30000, {}))
        environment.update(CQL_WORKERS_KV_OWNED_READ_TOKEN=workers_kv_seed['reader'],
                           CQL_WORKERS_KV_OWNED_IDS=','.join(workers_kv_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-workers-kv-ca.pem')

    if 'PineconeOASIS' in requested:
        if pinecone_seed is None or len(pinecone_seed['ids']) != 3:
            raise RuntimeError('Pinecone requires the exact native index catalogue.')
        catalogues.append(('PineconeOASIS', None, None, pinecone_seed['ids'], 30000, {}))
        environment.update(CQL_PINECONE_OWNED_READ_TOKEN=pinecone_seed['reader'],
                           CQL_PINECONE_OWNED_IDS=','.join(pinecone_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-pinecone-ca.pem')

    if 'DenoDeployOASIS' in requested:
        if deno_seed is None or len(deno_seed['ids']) != 3:
            raise RuntimeError('Deno KV requires the exact owned native catalogue.')
        catalogues.append(('DenoDeployOASIS', None, None, deno_seed['ids'], 30000, {}))
        environment.update(CQL_DENO_OWNED_READ_TOKEN=deno_seed['reader'],
                           CQL_DENO_OWNED_IDS=','.join(deno_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-denokv-ca.pem')

    if 'TablelandOASIS' in requested:
        if tableland_seed is None or len(tableland_seed['ids']) != 3:
            raise RuntimeError('Tableland requires the exact native validator catalogue.')
        catalogues.append(('TablelandOASIS', None, None, tableland_seed['ids'], 30000, {}))
        environment.update(CQL_TABLELAND_OWNED_TABLE=tableland_seed['table'],
                           CQL_TABLELAND_OWNED_IDS=','.join(tableland_seed['ids']),
                           SSL_CERT_FILE='/run/oasis-tableland-ca.pem')

    if 'TRONOASIS' in requested:
        if tron_seed is None or len(tron_seed['heights']) != 3:
            raise RuntimeError('Owned TRON requires three exact solidified native headers.')
        catalogues.append(('TRONOASIS', None, 'TronBlockHeight', tron_seed['heights'], 30000, {}))
        environment['CQL_TRON_OWNED_HEADER_SOURCE_JSON'] = json.dumps({
            'schema': 1, 'rpcUrl': 'https://tron-owned:8443/walletsolidity/getblock',
            'genesisHash': tron_seed['genesis'], 'consistency': 'SolidityNodeSolidified',
            'blockHeights': tron_seed['heights'], 'sourceOwner': tron_seed['owner']})
        environment['SSL_CERT_FILE'] = '/run/oasis-tron-ca.pem'

    if 'PlanetScaleOASIS' in requested:
        if vitess_seed is None or len(vitess_seed['ids']) != 3:
            raise RuntimeError('PlanetScale requires the exact owned Vitess catalogue.')
        catalogues.append(('PlanetScaleOASIS', None, None, vitess_seed['ids'], 30000, {}))
        environment['CQL_PLANETSCALE_QUERY_CONNECTION_STRING'] = (
            'Server=vitess-owned;Port=15306;Database=oasis;User ID=oasis_reader;Password=' +
            vitess_seed['reader'] + ';SslMode=VerifyFull;SSL CA=/run/oasis-vitess-ca.pem;'
            'Pooling=false;Pipelining=false;ConnectionTimeout=10;')
        environment['CQL_PLANETSCALE_QUERY_PROBE_ID'] = vitess_seed['ids'][0]

    if 'ConvexOASIS' in requested:
        if convex_seed is None or len(convex_seed['ids']) != 3:
            raise RuntimeError('Owned Convex requires the exact native action catalogue.')
        catalogues.append(('ConvexOASIS', None, None, convex_seed['ids'], 30000, {}))
        environment.update(CQL_CONVEX_OWNED_DATA_PLANE='true',
                           CQL_CONVEX_QUERY_SITE='https://convex-owned:8443/',
                           CQL_CONVEX_QUERY_READER_TOKEN=convex_seed['reader'],
                           CQL_CONVEX_QUERY_PROBE_ID=convex_seed['ids'][0],
                           SSL_CERT_FILE='/run/oasis-convex-ca.pem')

    if 'CloudflareD1OASIS' in requested:
        if d1_seed is None or len(d1_seed['symbols']) != 3:
            raise RuntimeError('Owned D1 Worker catalogue is required.')
        environment['CQL_D1_SANDBOX_CATALOGUE_OWNER'] = d1_seed['owner']
        environment['SSL_CERT_FILE'] = '/run/oasis-d1-ca.pem'
        catalogues.append(('CloudflareD1OASIS', None, 'D1Symbol', d1_seed['symbols'], 30000, {}))
    if 'AWSS3OASIS' in requested:
        environment['CQL_AWS_S3_SANDBOX_CATALOGUE_OWNER'] = '1ed62053-0441-4666-810f-13a003dc6a71'
        noaa_keys = [
            'ABI-L2-CMIPF/2023/001/00/OR_ABI-L2-CMIPF-M6C01_G16_s20230010000206_e20230010009514_c20230010009594.nc',
            'ABI-L2-CMIPF/2023/001/00/OR_ABI-L2-CMIPF-M6C01_G16_s20230010010206_e20230010019514_c20230010019594.nc',
            'ABI-L2-CMIPF/2023/001/00/OR_ABI-L2-CMIPF-M6C01_G16_s20230010020206_e20230010029514_c20230010030008.nc',
        ]
        catalogues.append(('AWSS3OASIS', None, 'S3ObjectKey', noaa_keys, 30000, {}))
    if 'PinataOASIS' in requested:
        environment['CQL_PINATA_PUBLIC_BLOCK_QUERY_SOURCE_OWNER'] = 'ab798e60-bc72-4428-ad80-e06303a53f2a'
        # PinataPublicBlockQuerySource.LogicalId for the reviewed root and its two blocks.
        pinata_ids = ['2b679dcb-9d4a-8343-a0db-fccd2bc75c6e', 'c36a0728-50ff-8483-881d-b99a34111a36', '33340bfc-4869-8705-846f-62297e8c2258']
        catalogues.append(('PinataOASIS', None, None, pinata_ids, 30000, {}))
    if 'SafeOASIS' in requested:
        environment['CQL_SAFE_SANDBOX_CATALOGUE_OWNER'] = '271c19b8-7c3d-4ee6-bf03-851171c2b126'
        # SafeIndexingQuerySource.LogicalId for base, arb1 and oeth, in that order.
        safe_ids = ['7eaceab9-4720-8db5-9606-89b61bdc8822', '637b39be-5f56-8889-8a34-3a8a5d2caa2a', 'f6f59b60-d424-8897-91b2-27c238479e29']
        catalogues.append(('SafeOASIS', None, None, safe_ids, 30000, {}))
    if 'SupabaseOASIS' in requested:
        if supabase_seed is None or len(supabase_seed['ids']) != 3:
            raise RuntimeError('Owned Supabase catalogue is required.')
        catalogues.append(('SupabaseOASIS', None, None, supabase_seed['ids'], 30000, {}))
        environment.update(CQL_SUPABASE_OWNED_DATA_PLANE='true',
                           CQL_SUPABASE_QUERY_ORIGIN='https://supabase-owned:8443/',
                           CQL_SUPABASE_QUERY_GATEWAY_KEY=supabase_seed['gateway'],
                           CQL_SUPABASE_QUERY_READER_TOKEN=supabase_seed['reader'],
                           CQL_SUPABASE_QUERY_PROBE_ID=supabase_seed['ids'][0])
        environment['SSL_CERT_FILE'] = '/run/oasis-supabase-ca.pem'
    if 'HoloOASIS' in requested:
        if holo_seed is None or len(holo_seed['ids']) != 3:
            raise RuntimeError('Owned Holochain catalogue is required.')
        catalogues.append(('HoloOASIS', None, None, holo_seed['ids'], 30000, {}))
        for name, value in holo_seed['configuration'].items():
            environment['CQL_HOLOOASIS_QUERY__' + name] = value
        environment['SSL_CERT_FILE'] = '/run/oasis-holo-ca.pem'
    if 'GOMapOASIS' in requested:
        if gomap_seed is None or len(gomap_seed['ids']) != 3:
            raise RuntimeError('Owned GOMap route catalogue is required.')
        catalogues.append(('GOMapOASIS', None, None, gomap_seed['ids'], 30000, {}))
        environment['CQL_GOMAP_LOCAL_SOURCE_OWNER'] = gomap_seed['owner']
        environment['SSL_CERT_FILE'] = '/run/oasis-gomap-ca.pem'
    if 'TemporalOASIS' in requested:
        if temporal_seed is None or len(temporal_seed['runs']) != 3:
            raise RuntimeError('Owned Temporal workflow catalogue is required.')
        catalogues.append(('TemporalOASIS', None, None, list(temporal_seed['runs']), 30000, {}))
        environment['CQL_TEMPORAL_LOCAL_OWNER'] = temporal_seed['owner']
        environment['CQL_TEMPORAL_LOCAL_RUNS'] = json.dumps(temporal_seed['runs'], separators=(',', ':'))
    if 'IPFSOASIS' in requested:
        if ipfs_seed is None or len(ipfs_seed['cids']) != 3:
            raise RuntimeError('Owned IPFS catalogue is required.')
        catalogues.append(('IPFSOASIS', None, 'IPFSRecordCid', ipfs_seed['cids'], 30000, {}))
        sandbox_dna = json.loads(environment['OASIS_DNA_JSON'])
        sandbox_dna['OASIS']['StorageProviders']['IPFSOASIS'] = {
            'ConnectionString': 'http://127.0.0.1:5001',
            'LookUpIPFSAddress': ipfs_seed['catalogue'], 'EnableCqlCidKeySets': True,
            'CatalogueRootPointerPath': '/data/COSMIC/SandboxIPFS/catalogue-root',
        }
        environment['OASIS_DNA_JSON'] = json.dumps(sandbox_dna, separators=(',', ':'))
        environment['OASIS_SANDBOX_IPFS'] = 'true'
        environment['OASIS_IPFS_STORAGE_ENCRYPTION_KEY'] = ipfs_seed['key']
        environment['OASIS_SANDBOX_IPFS_BOOTSTRAP_JSON'] = ipfs_seed['bundle']
    if 'SOLIDOASIS' in requested:
        if solid_seed is None or len(solid_seed['ids']) != 3:
            raise RuntimeError('Owned SOLID catalogue is required.')
        catalogues.append(('SOLIDOASIS', None, 'SolidRecordId', solid_seed['ids'], 30000, {}))
        sandbox_dna = json.loads(environment['OASIS_DNA_JSON'])
        sandbox_dna['OASIS']['StorageProviders']['SOLIDOASIS'] = {
            'PodRoot': 'http://localhost:13000/', 'AuthenticationMode': 'Anonymous',
            'EnableCqlRecordKeySets': True, 'StorageKeyEnvironmentVariable': 'OASIS_SOLID_STORAGE_KEY',
            'NativeImportContainers': '',
        }
        environment['OASIS_DNA_JSON'] = json.dumps(sandbox_dna, separators=(',', ':'))
        environment['OASIS_SANDBOX_SOLID'] = 'true'
        environment['OASIS_SOLID_STORAGE_KEY'] = solid_seed['key']
        environment['OASIS_SANDBOX_SOLID_BOOTSTRAP_JSON'] = solid_seed['bundle']
    for provider, scope, key, native_ids, source in (
        ('FlowOASIS', 'flow-mainnet-sealed-headers', 'CQL_FLOW_PUBLIC_SOURCE_JSON', ["d2c8b6372967bb6fd4e365b1ac86d16f7ff09563d3266d716775a5b79f92a681","99461afdd053f4972b575f02a0669c0493994fbbff5115834812f993775500b8","a9de9944c05497da5289b14c20adb17e0bca116d2ca94b30da10af23240ac21a"],
         {"origin":"https://rest-mainnet.onflow.org/","blocks":[{"id":"d2c8b6372967bb6fd4e365b1ac86d16f7ff09563d3266d716775a5b79f92a681","height":"173423667"},{"id":"99461afdd053f4972b575f02a0669c0493994fbbff5115834812f993775500b8","height":"173423668"},{"id":"a9de9944c05497da5289b14c20adb17e0bca116d2ca94b30da10af23240ac21a","height":"173423669"}]}),
        ('EASOASIS', 'eas-ethereum-attestation-metadata', 'CQL_EAS_PUBLIC_SOURCE_JSON', ["0x2e16187d005d69c97acc8d3df80f4a1283b7d4b9c8f63527d0b4a5715ab68ae2","0x1185986e1c044870f6d92afe1339567d246bc1337be1f7654c5a76e6aba57a00","0xc22ce5f00528b36af5cccd5b127eef1f1453a343bc4d54a51149963a2076c4f9"],
         {"origin":"https://easscan.org/graphql","uids":["0x2e16187d005d69c97acc8d3df80f4a1283b7d4b9c8f63527d0b4a5715ab68ae2","0x1185986e1c044870f6d92afe1339567d246bc1337be1f7654c5a76e6aba57a00","0xc22ce5f00528b36af5cccd5b127eef1f1453a343bc4d54a51149963a2076c4f9"]}),
        ('SignProtocolOASIS', 'sign-base-attestation-metadata', 'CQL_SIGN_PUBLIC_SOURCE_JSON', ["onchain_evm_8453_0x1","onchain_evm_8453_0x2","onchain_evm_8453_0x3"],
         {"origin":"https://mainnet-rpc.sign.global/api/","uids":["onchain_evm_8453_0x1","onchain_evm_8453_0x2","onchain_evm_8453_0x3"]}),
    ):
        if provider in requested:
            owner = str(uuid4())
            ids = []
            for native_id in native_ids:
                material = f'oasis-native-import\n{owner}\n{provider}\n{scope}\n{native_id}'
                digest = bytearray(sha256(material.encode()).digest()[:16])
                digest[7] = (digest[7] & 0x0F) | 0x80
                digest[8] = (digest[8] & 0x3F) | 0x80
                ids.append(str(UUID(bytes_le=bytes(digest))))
            catalogues.append((provider, None, None, ids, 30000, {}))
            environment[key] = json.dumps(dict(source, schema=1, sourceOwner=owner), separators=(',', ':'))
    if 'OracleDBOASIS' in requested:
        if oracle_seed is None or len(oracle_seed['ids']) != 3:
            raise RuntimeError('Owned Oracle Database catalogue is required.')
        catalogues.append(('OracleDBOASIS', None, None, oracle_seed['ids'], 30000, {}))
        environment['CQL_ORACLE_LOCAL_READER_PASSWORD'] = oracle_seed['password']
        environment['CQL_ORACLE_LOCAL_PROBE_ID'] = oracle_seed['ids'][0]
    if 'MemcachedOASIS' in requested:
        if memcached_seed is None or len(memcached_seed['ids']) != 3:
            raise RuntimeError('Owned Memcached catalogue is required.')
        catalogues.append(('MemcachedOASIS', None, None, memcached_seed['ids'], 30000, {}))
        environment['CQL_MEMCACHED_LOCAL_PROBE_ID'] = memcached_seed['ids'][0]
    if 'RavenDBOASIS' in requested:
        if ravendb_seed is None or len(ravendb_seed['ids']) != 3:
            raise RuntimeError('Owned RavenDB catalogue is required.')
        catalogues.append(('RavenDBOASIS', None, None, ravendb_seed['ids'], 30000, {}))
        environment['CQL_RAVENDB_LOCAL_PROBE_ID'] = ravendb_seed['ids'][0]
        environment['SSL_CERT_FILE'] = '/run/oasis-ravendb-ca.pem'
    if 'WeaviateOASIS' in requested:
        if weaviate_seed is None or len(weaviate_seed['ids']) != 3:
            raise RuntimeError('Owned Weaviate catalogue is required.')
        catalogues.append(('WeaviateOASIS', None, None, weaviate_seed['ids'], 30000, {}))
        environment['CQL_WEAVIATE_LOCAL_READER_KEY'] = weaviate_seed['key']
        environment['CQL_WEAVIATE_LOCAL_PROBE_ID'] = weaviate_seed['ids'][0]
    if 'InfluxDBOASIS' in requested:
        if influx_seed is None or len(influx_seed['ids']) != 3:
            raise RuntimeError('Owned InfluxDB catalogue is required.')
        catalogues.append(('InfluxDBOASIS', None, None, influx_seed['ids'], 30000, {}))
        environment['CQL_INFLUXDB_LOCAL_READER_TOKEN'] = influx_seed['token']
        environment['CQL_INFLUXDB_LOCAL_PROBE_ID'] = influx_seed['ids'][0]
    if 'ClickHouseOASIS' in requested:
        if clickhouse_seed is None or len(clickhouse_seed['ids']) != 3:
            raise RuntimeError('Owned ClickHouse catalogue is required.')
        catalogues.append(('ClickHouseOASIS', None, None, clickhouse_seed['ids'], 30000, {}))
        environment['CQL_CLICKHOUSE_LOCAL_READER_PASSWORD'] = clickhouse_seed['password']
        environment['CQL_CLICKHOUSE_LOCAL_PROBE_ID'] = clickhouse_seed['ids'][0]
    if 'CockroachDBOASIS' in requested:
        if cockroach_seed is None or len(cockroach_seed['ids']) != 3:
            raise RuntimeError('Owned CockroachDB catalogue is required.')
        catalogues.append(('CockroachDBOASIS', None, None, cockroach_seed['ids'], 30000, {}))
        environment['CQL_COCKROACHDB_LOCAL_READER_PASSWORD'] = cockroach_seed['password']
        environment['CQL_COCKROACHDB_LOCAL_PROBE_ID'] = cockroach_seed['ids'][0]
    if 'SQLServerDBOASIS' in requested:
        if sqlserver_seed is None or len(sqlserver_seed['ids']) != 3:
            raise ValueError('An exact owned SQL Server catalogue is required.')
        catalogues.append(('SQLServerDBOASIS', None, None, sqlserver_seed['ids'], 30000, {}))
        environment['CQL_SQLSERVER_LOCAL_READER_PASSWORD'] = sqlserver_seed['password']
        environment['CQL_SQLSERVER_LOCAL_PROBE_ID'] = sqlserver_seed['ids'][0]
    if 'DuckDBOASIS' in requested:
        if duckdb_seed is None or len(duckdb_seed['ids']) != 3:
            raise ValueError('An exact owned DuckDB catalogue is required.')
        catalogues.append(('DuckDBOASIS', None, None, duckdb_seed['ids'], 30000, {}))
        environment['OASIS_SANDBOX_DUCKDB'] = 'true'
        environment['OASIS_SANDBOX_DUCKDB_BOOTSTRAP_JSON'] = duckdb_seed['bundle']
        environment['CQL_DUCKDB_QUERY_CONNECTION_STRING'] = 'Data Source=/data/COSMIC/SandboxDuckDB/source.duckdb;access_mode=READ_ONLY'
    for provider, seed in (wide_column_seeds or {}).items():
        if len(seed['ids']) != 3:
            raise ValueError('An exact owned wide-column catalogue is required.')
        stem = 'CQL_' + provider.removesuffix('OASIS').upper() + '_LOCAL_'
        catalogues.append((provider, None, None, seed['ids'], 30000, {}))
        environment[stem + 'READER_PASSWORD'] = seed['password']
        environment[stem + 'PROBE_ID'] = seed['ids'][0]
    if 'OpenSearchOASIS' in requested:
        if opensearch_seed is None or len(opensearch_seed['ids']) != 3:
            raise ValueError('An exact owned OpenSearch catalogue is required.')
        catalogues.append(('OpenSearchOASIS', None, None, opensearch_seed['ids'], 30000, {}))
        environment['CQL_OPENSEARCH_LOCAL_READER_PASSWORD'] = opensearch_seed['password']
        environment['CQL_OPENSEARCH_LOCAL_PROBE_ID'] = opensearch_seed['ids'][0]
        environment['CQL_OPENSEARCH_LOCAL_CERT_SHA256'] = opensearch_seed['certificateSha256']
    if 'ArangoDBOASIS' in requested:
        if arangodb_seed is None or len(arangodb_seed['ids']) != 3:
            raise ValueError('An exact owned ArangoDB catalogue is required.')
        catalogues.append(('ArangoDBOASIS', None, None, arangodb_seed['ids'], 30000, {}))
        environment['CQL_ARANGODB_LOCAL_READER_PASSWORD'] = arangodb_seed['password']
        environment['CQL_ARANGODB_LOCAL_PROBE_ID'] = arangodb_seed['ids'][0]
    if 'CouchbaseOASIS' in requested:
        if couchbase_seed is None or len(couchbase_seed['ids']) != 3:
            raise ValueError('An exact owned Couchbase catalogue is required.')
        catalogues.append(('CouchbaseOASIS', None, None, couchbase_seed['ids'], 30000, {}))
        environment['CQL_COUCHBASE_LOCAL_READER_PASSWORD'] = couchbase_seed['password']
        environment['CQL_COUCHBASE_LOCAL_PROBE_ID'] = couchbase_seed['ids'][0]
    if 'TimescaleDBOASIS' in requested:
        if timescale_seed is None or len(timescale_seed['ids']) != 3:
            raise ValueError('An exact owned TimescaleDB catalogue is required.')
        catalogues.append(('TimescaleDBOASIS', None, None, timescale_seed['ids'], 30000, {}))
        environment['CQL_TIMESCALE_LOCAL_READER_PASSWORD'] = timescale_seed['password']
    if 'CouchDBOASIS' in requested:
        if couchdb_seed is None or len(couchdb_seed['ids']) != 3:
            raise ValueError('An exact owned CouchDB catalogue is required.')
        catalogues.append(('CouchDBOASIS', None, None, couchdb_seed['ids'], 30000, {}))
        environment['CQL_COUCHDB_LOCAL_READER_PASSWORD'] = couchdb_seed['password']
        environment['CQL_COUCHDB_LOCAL_PROBE_ID'] = couchdb_seed['ids'][0]
    if 'ElasticsearchOASIS' in requested:
        if elasticsearch_seed is None or len(elasticsearch_seed['ids']) != 3:
            raise ValueError('An exact owned Elasticsearch catalogue is required.')
        catalogues.append(('ElasticsearchOASIS', None, None, elasticsearch_seed['ids'], 30000, {}))
        environment['CQL_ELASTICSEARCH_LOCAL_READER_PASSWORD'] = elasticsearch_seed['password']
        environment['CQL_ELASTICSEARCH_LOCAL_PROBE_ID'] = elasticsearch_seed['ids'][0]
    if 'SurrealDBOASIS' in requested:
        if surrealdb_seed is None or len(surrealdb_seed['ids']) != 3:
            raise ValueError('An exact owned SurrealDB catalogue is required.')
        catalogues.append(('SurrealDBOASIS', None, None, surrealdb_seed['ids'], 30000, {}))
        environment['CQL_SURREALDB_LOCAL_READER_PASSWORD'] = surrealdb_seed['password']
        environment['CQL_SURREALDB_LOCAL_PROBE_ID'] = surrealdb_seed['ids'][0]
    if 'ChromaOASIS' in requested:
        if chroma_seed is None or len(chroma_seed['ids']) != 3:
            raise ValueError('An exact owned Chroma catalogue is required.')
        catalogues.append(('ChromaOASIS', None, None, chroma_seed['ids'], 30000, {}))
        environment['CQL_CHROMA_LOCAL_READER_KEY'] = chroma_seed['key']
        environment['CQL_CHROMA_LOCAL_PROBE_ID'] = chroma_seed['ids'][0]
        environment['CQL_CHROMA_LOCAL_COLLECTION_ID'] = chroma_seed['collection']
    if 'SolrOASIS' in requested:
        if solr_seed is None or len(solr_seed['ids']) != 3:
            raise ValueError('An exact owned Solr catalogue is required.')
        catalogues.append(('SolrOASIS', None, None, solr_seed['ids'], 30000, {}))
        environment['CQL_SOLR_LOCAL_READER_PASSWORD'] = solr_seed['password']
        environment['CQL_SOLR_LOCAL_PROBE_ID'] = solr_seed['ids'][0]
    if 'QdrantOASIS' in requested:
        if qdrant_seed is None or len(qdrant_seed['ids']) != 3:
            raise ValueError('An exact owned Qdrant catalogue is required.')
        catalogues.append(('QdrantOASIS', None, None, qdrant_seed['ids'], 30000, {}))
        environment['CQL_QDRANT_LOCAL_READER_TOKEN'] = qdrant_seed['key']
        environment['CQL_QDRANT_LOCAL_PROBE_ID'] = qdrant_seed['ids'][0]
    if 'TypesenseOASIS' in requested:
        if typesense_seed is None or len(typesense_seed['ids']) != 3:
            raise ValueError('An exact owned Typesense catalogue is required.')
        catalogues.append(('TypesenseOASIS', None, None, typesense_seed['ids'], 30000, {}))
        environment['CQL_TYPESENSE_LOCAL_READER_KEY'] = typesense_seed['key']
        environment['CQL_TYPESENSE_LOCAL_PROBE_ID'] = typesense_seed['ids'][0]
    if 'MeilisearchOASIS' in requested:
        if meilisearch_seed is None or len(meilisearch_seed['ids']) != 3:
            raise ValueError('An exact owned Meilisearch catalogue is required.')
        catalogues.append(('MeilisearchOASIS', None, None, meilisearch_seed['ids'], 30000, {}))
        environment['CQL_MEILISEARCH_LOCAL_READER_KEY'] = meilisearch_seed['key']
        environment['CQL_MEILISEARCH_LOCAL_PROBE_ID'] = meilisearch_seed['ids'][0]
    if 'PocketBaseOASIS' in requested:
        if pocketbase_seed is None or len(pocketbase_seed['ids']) != 3:
            raise ValueError('An exact owned PocketBase catalogue is required.')
        catalogues.append(('PocketBaseOASIS', None, None, pocketbase_seed['ids'], 30000, {}))
        environment['CQL_POCKETBASE_LOCAL_READER_TOKEN'] = pocketbase_seed['token']
        environment['CQL_POCKETBASE_LOCAL_PROBE_ID'] = pocketbase_seed['ids'][0]
    for provider, seed in (redis_family_seeds or {}).items():
        stem = 'CQL_' + provider.removesuffix('OASIS').upper() + '_LOCAL_'
        catalogues.append((provider, None, None, seed['ids'], 30000, {}))
        environment[stem + 'READER_PASSWORD'] = seed['password']
        environment[stem + 'PROBE_ID'] = seed['ids'][0]
        environment[stem + 'STORAGE_KEY'] = seed['key']
    if 'ScuttlebuttOASIS' in requested:
        if scuttlebutt_seed is None or len(scuttlebutt_seed['ids']) != 3:
            raise ValueError('Scuttlebutt browser qualification requires three encrypted native feed records.')
        catalogues.append(('ScuttlebuttOASIS', None, None, scuttlebutt_seed['ids'], 30000, {}))
        environment['CQL_SCUTTLEBUTT_LOCAL_READER_TOKEN'] = scuttlebutt_seed['reader']
        environment['CQL_SCUTTLEBUTT_LOCAL_CATALOGUE'] = ','.join(scuttlebutt_seed['ids'])
        environment['CQL_SCUTTLEBUTT_LOCAL_STORAGE_KEY'] = scuttlebutt_seed['key']
    if 'PinotOASIS' in requested:
        if pinot_ids is None or len(pinot_ids) != 3:
            raise ValueError('Pinot browser qualification requires three verified native segment rows.')
        catalogues.append(('PinotOASIS', None, None, pinot_ids, 30000, {}))
        environment['CQL_PINOT_LOCAL_CATALOGUE'] = ','.join(pinot_ids)
    if 'DruidOASIS' in requested:
        if druid_ids is None or len(druid_ids) != 3:
            raise ValueError('Druid browser qualification requires three verified native datasource rows.')
        catalogues.append(('DruidOASIS', None, None, druid_ids, 30000, {}))
        environment['CQL_DRUID_LOCAL_CATALOGUE'] = ','.join(druid_ids)
    if 'TursoOASIS' in requested:
        if turso_seed is None or len(turso_seed['ids']) != 3:
            raise ValueError('Turso browser qualification requires three verified native libSQL rows.')
        catalogues.append(('TursoOASIS', None, None, turso_seed['ids'], 30000, {}))
        environment['CQL_TURSO_LOCAL_READER_TOKEN'] = turso_seed['reader']
        environment['CQL_TURSO_LOCAL_CATALOGUE'] = ','.join(turso_seed['ids'])
    if 'PostgreSQLOASIS' in requested:
        if postgres_seed is None or len(postgres_seed['ids']) != 3:
            raise ValueError('PostgreSQL browser qualification requires three verified native rows.')
        catalogues.append(('PostgreSQLOASIS', None, None, postgres_seed['ids'], 30000, {}))
        environment['CQL_POSTGRESQL_LOCAL_READER_PASSWORD'] = postgres_seed['password']
    if 'MarqoOASIS' in requested:
        if marqo_ids is None or len(marqo_ids) != 3:
            raise ValueError('Marqo browser qualification requires three verified native index documents.')
        catalogues.append(('MarqoOASIS', None, None, marqo_ids, 30000, {}))
        environment['CQL_MARQO_LOCAL_CATALOGUE'] = ','.join(marqo_ids)
    if 'LanceDBOASIS' in requested:
        if lance_seed is None or len(lance_seed['ids']) != 3:
            raise ValueError('LanceDB browser qualification requires three verified rows from the embedded SDK.')
        catalogues.append(('LanceDBOASIS', None, None, lance_seed['ids'], 30000, {}))
        environment['CQL_LANCEDB_LOCAL_QUERY_SOURCE'] = 'true'
    if 'MinIOOASIS' in requested:
        if minio_seed is None or len(minio_seed['ids']) != 3:
            raise ValueError('MinIO browser qualification requires three verified native encrypted objects.')
        catalogues.append(('MinIOOASIS', None, None, minio_seed['ids'], 30000, {}))
        environment['CQL_MINIO_LOCAL_READER_PASSWORD'] = minio_seed['password']
        environment['CQL_MINIO_LOCAL_STORAGE_KEY'] = minio_seed['key']
        environment['CQL_MINIO_LOCAL_PROBE_ID'] = minio_seed['ids'][0]
    if 'MilvusOASIS' in requested:
        if milvus_seed is None or len(milvus_seed['ids']) != 3:
            raise ValueError('Milvus browser qualification requires three verified native rows.')
        catalogues.append(('MilvusOASIS', None, None, milvus_seed['ids'], 30000, {}))
        environment['CQL_MILVUS_LOCAL_READER_PASSWORD'] = milvus_seed['password']
    if 'ArcadeDBOASIS' in requested:
        if arcade_seed is None or len(arcade_seed['ids']) != 3:
            raise ValueError('ArcadeDB browser qualification requires three verified native records.')
        catalogues.append(('ArcadeDBOASIS', None, None, arcade_seed['ids'], 30000, {}))
        environment['CQL_ARCADEDB_LOCAL_READER_PASSWORD'] = arcade_seed['password']
    if 'PgVectorOASIS' in requested:
        if pgvector_seed is None or len(pgvector_seed['ids']) != 3:
            raise ValueError('PgVector browser qualification requires three verified native rows.')
        catalogues.append(('PgVectorOASIS', None, None, pgvector_seed['ids'], 30000, {}))
        environment['CQL_PGVECTOR_LOCAL_READER_PASSWORD'] = pgvector_seed['password']
    if 'DynamoDBOASIS' in requested:
        if dynamo_ids is None or len(dynamo_ids) != 3:
            raise ValueError('DynamoDB browser qualification requires three verified native items.')
        catalogues.append(('DynamoDBOASIS', None, None, dynamo_ids, 30000, {}))
        environment['CQL_DYNAMODB_LOCAL_QUERY_SOURCE'] = 'true'
    if 'PouchDBOASIS' in requested:
        actor = str(uuid4())
        ids = [str(uuid4()) for _ in range(3)]
        records = []
        for index, record_id in enumerate(ids, start=1):
            row = {'Id': record_id, 'CreatedByAvatarId': actor, 'Name': f'Native PouchDB teaching record {index}',
                   'Description': 'Owned sandbox browser qualification', 'IsPublic': True,
                   'MetaData': {'DemoSource': 'PouchDB browser qualification'}, 'Children': []}
            raw = json.dumps(row, separators=(',', ':')).encode('ascii')
            records.append({'id': record_id, 'sha256': sha256(raw).hexdigest(),
                            'jsonBase64': b64encode(raw).decode('ascii')})
        bundle = json.dumps({'schema': 1, 'actor': actor, 'database': 'oasis_holons', 'records': records},
                            separators=(',', ':'))
        catalogues.append(('PouchDBOASIS', None, None, ids, 30000, {}))
        environment.update(OASIS_SANDBOX_POUCHDB='true', OASIS_SANDBOX_POUCHDB_BOOTSTRAP_JSON=bundle,
                           CQL_POUCHDB_QUERY_SOURCE_DIGEST=sha256(bundle.encode('ascii')).hexdigest())
    if 'OrbitDBOASIS' in requested:
        if orbit_seed is None or len(orbit_seed['ids']) != 3:
            raise ValueError('OrbitDB browser qualification requires three verified indexed records.')
        ids = orbit_seed['ids']
        catalogues.append(('OrbitDBOASIS', None, None, ids, 30000, {}))
        environment.update(OASIS_SANDBOX_ORBITDB='true',
                           OASIS_SANDBOX_ORBITDB_ADDRESS=orbit_seed['address'],
                           CQL_ORBITDB_QUERY_SIDECAR='http://127.0.0.1:54869/',
                           CQL_ORBITDB_QUERY_READER_TOKEN=secrets.token_hex(32),
                           CQL_ORBITDB_QUERY_PROBE_ID=ids[0])
    if 'GUNOASIS' in requested:
        if gun_ids is None or len(gun_ids) != 3:
            raise ValueError('GUN browser qualification requires three verified native Radisk records.')
        catalogues.append(('GUNOASIS', None, None, gun_ids, 30000, {}))
        environment.update(OASIS_SANDBOX_GUN='true',
                           CQL_GUN_QUERY_SIDECAR='http://127.0.0.1:54870/',
                           CQL_GUN_QUERY_READER_TOKEN=secrets.token_hex(32),
                           CQL_GUN_QUERY_PROBE_ID=gun_ids[0])
    if 'IntelOpenVINOOASIS' in requested:
        if environment.get('OASIS_SANDBOX_OPENVINO') != 'true':
            raise ValueError('OpenVINO browser qualification requires the packaged model server.')
        # Stable OpenVinoVersionQuerySource.LogicalId values for model versions 1, 2 and 3.
        ids = ('76dc34ff-dbbc-8541-9fd4-6708c14086a9',
               '9a25a55f-5a66-85d0-9700-891eacd87dd6',
               'acd7cd30-fffe-844a-a048-a20e67e1afed')
        catalogues.append(('IntelOpenVINOOASIS', None, None, ids, 30000, {}))
    if 'WakuOASIS' in requested:
        if waku_seed is None:
            raise ValueError('The Waku browser requires a qualified native Store archive.')
        archive, receipt = waku_seed
        hashes = receipt.get('messageHashes', [])
        if (set(receipt) != {'archive', 'sha256', 'bytes', 'messageHashes'}
                or receipt['archive'] != 'store-qualified.sqlite3'
                or receipt['bytes'] != len(archive) or not 16 <= len(archive) <= 65536
                or receipt['sha256'] != sha256(archive).hexdigest()
                or not archive.startswith(b'SQLite format 3\0')
                or not isinstance(hashes, list) or len(hashes) != 3
                or not all(isinstance(value, str) and re.fullmatch(r'0x[a-f0-9]{64}', value) for value in hashes)
                or len(set(hashes)) != 3):
            raise ValueError('The Waku archive does not match its qualified receipt.')
        owner = 'b05b1234-1000-4000-8000-000000000001'
        ids = []
        for value in hashes:
            identity = f'oasis-native-import\n{owner}\nWakuOASIS\nwaku-store-v3/oasis-cql/1/store-fixture/proto\n{value}'
            digest = bytearray(sha256(identity.encode('ascii')).digest()[:16])
            digest[7] = (digest[7] & 0x0f) | 0x80
            digest[8] = (digest[8] & 0x3f) | 0x80
            ids.append(str(UUID(bytes_le=bytes(digest))))
        catalogues.append(('WakuOASIS', None, None, ids, 30000, {}))
        environment.update(
            OASIS_SANDBOX_WAKU='true',
            CQL_WAKU_STORE_QUERY_SOURCE_JSON=json.dumps(
                {'sourceOwner': owner, 'messageHashes': hashes}, separators=(',', ':')),
            OASIS_SANDBOX_WAKU_BOOTSTRAP_JSON=json.dumps(
                {'schema': 1, 'archiveBase64': b64encode(archive).decode('ascii'), 'receipt': receipt},
                separators=(',', ':')))
    if 'NATSJetStreamOASIS' in requested:
        if nats_seed is None:
            raise ValueError('The real JetStream browser requires its owned native seed.')
        descriptor, bootstrap = nats_seed
        nats_ids = json.loads(descriptor)['ids']
        if len(nats_ids) != 3 or len(set(nats_ids)) != 3 or not all(
            re.fullmatch(r'[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}', key) for key in nats_ids
        ):
            raise ValueError('The owned NATS seed requires three canonical record GUIDs.')
        catalogues.append(('NATSJetStreamOASIS', None, None, nats_ids, 30000, {}))
        environment.update(OASIS_SANDBOX_NATS='true',
                           CQL_NATS_PUBLIC_SOURCE_USERNAME='cql_reader',
                           CQL_NATS_PUBLIC_SOURCE_PASSWORD=secrets.token_urlsafe(32),
                           CQL_NATS_PUBLIC_SOURCE_JSON=descriptor,
                           OASIS_SANDBOX_NATS_BOOTSTRAP_JSON=bootstrap)
    if not requested or len(requested) != len(selected_providers) or not requested <= {row[0] for row in catalogues}:
        raise ValueError('Select distinct supported browser catalogue providers.')
    dna = json.loads(environment['OASIS_DNA_JSON'])
    # The native clients connect to the private gateway of this internal runner network.
    # The runner-owned proxy still restricts TLS to the selected public catalogue hosts.
    dna['OASIS']['NativeImport']['AllowPrivateAddresses'] = True
    if 'ActivityPubOASIS' in requested:
        if len(mastodon_ids) != 3 or len(set(mastodon_ids)) != 3 or not all(
            re.fullmatch(r'[0-9]{1,128}', value) for value in mastodon_ids
        ):
            raise ValueError('ActivityPub requires three distinct reviewed public status IDs.')
        dna['OASIS']['StorageProviders']['ActivityPubOASIS'] = {
            'BaseUrl': 'https://mastodon.social/', 'EnableCqlStatusKeySets': True,
        }
    environment['OASIS_DNA_JSON'] = json.dumps(dna, separators=(',', ':'))
    browser_profiles = []
    for provider, config_key, metadata_key, keys, duration, source in catalogues:
        if provider not in requested:
            continue
        if provider not in admission['queryOnlyProviders']:
            admission['queryOnlyProviders'].append(provider)
            admission['queryTariffs'].append(dict(admission['queryTariffs'][0], provider=provider))
        if provider == 'DynamoDBOASIS':
            tariff = next(row for row in admission['queryTariffs'] if row['provider'] == provider)
            # Value runner-only measurements at the published us-east-1 Standard on-demand read rate.
            tariff['nativeReadCapacityPrice'] = {'resourceScope': 'us-east-1/table/OasisHolons',
                                                 'usdPerUnit': 0.000000125}
            for route in admission['routes']:
                route['policy']['estimatedCostUsd'] = 0.00005
        examples = []
        for count, suffix in ((3, 'records'), (2, 'subset')):
            selector = ({'field': 'Id', 'scalar': 'Guid'} if metadata_key is None
                        else {'metadataPath': [metadata_key], 'scalar': 'String'})
            selection = {'orderBy': 'None', 'take': 25, 'includeMetadata': True,
                         'filters': [dict(selector, operator='In', value=keys[:count])]}
            examples.extend([
                {'id': 'public-' + suffix, 'label': f'{provider} native records ({count})',
                 'request': dict(selection, provider=provider, maximumDurationMilliseconds=duration)},
                {'id': 'mongo-public-' + suffix, 'label': f'{provider} and private Mongo snapshots ({count})',
                 'operation': 'Federation',
                 'request': {'scope': 'Named', 'providers': ['MongoDBOASIS', provider], 'source': selection,
                             'identityMode': 'PreserveCopies', 'maximumProviderAttempts': 2,
                             'maximumDurationMilliseconds': duration, 'take': 25}},
            ])
        if config_key is not None:
            environment[config_key] = json.dumps(dict(source, schema=1, sourceOwner=str(uuid4())), separators=(',', ':'))
        environment['CQL_HOSTED_QUERY_EXAMPLES__' + provider] = json.dumps(examples, separators=(',', ':'))
        browser_profiles.append({'provider': provider, 'metadataKey': metadata_key, 'keys': keys})
    by_id = {profile['provider']: profile['keys'] for profile in browser_profiles if profile['metadataKey'] is None}
    if by_id:
        grants = json.loads(environment.get('CQL_PUBLIC_READ_CATALOGUES_JSON', '{}'))
        environment['CQL_PUBLIC_READ_CATALOGUES_JSON'] = json.dumps(grants | by_id, separators=(',', ':'))
    environment['PREPARED_STORAGE_ADMISSION_JSON'] = json.dumps(admission, separators=(',', ':'))
    return browser_profiles


def seed_owned_analytical_provider(seed, provider, docker, network, marker, created, directory, out):
    try:
        return seed(docker, network, marker, created, directory)
    except (OSError, HTTPException, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        details = {'provider': provider, 'errorType': type(error).__name__}
        traceback = error.__traceback__
        while traceback is not None:
            details['sourceLine'] = traceback.tb_lineno
            traceback = traceback.tb_next
        if isinstance(error, subprocess.CalledProcessError):
            details['nativeExitCode'] = error.returncode
        name = marker + '_' + provider
        if ('container', name) in created:
            state = json.loads(docker('inspect', name).stdout)[0]
            if state['Config']['Labels']['oasis.startup.owner'] != marker:
                raise RuntimeError('Owned native engine label changed.') from error
            details['running'] = state['State']['Running']
            details['oomKilled'] = state['State']['OOMKilled']
            details['engineExitCode'] = state['State']['ExitCode']
            logs = docker('logs', '--tail', '80', name, check=False)
            lines = (logs.stdout + '\n' + logs.stderr).splitlines()
            if provider == 'druid' and state['State']['Running']:
                log_files = ('for f in /tmp/druid-owned/apache-druid-39.0.0/log/*.log '
                             '/tmp/druid-owned/apache-druid-39.0.0/var/sv/*.log; do '
                             'if test -f "$f"; then basename "$f"; '
                             'grep -iEm 15 "Caused by:|no implementation|no binding|cannot|could not|'
                             'configuration error|Error:|Exception:|missing|refused|denied|unknown host" "$f" '
                             '| grep -vE "^[[:space:]]+(at |\\.\\.\\.)" || true; fi; done')
                service_logs = docker('exec', name, '/bin/bash', '-c', log_files, check=False, timeout=15)
                lines.extend(service_logs.stdout.splitlines())
            safe = [line for line in lines if re.search(r'(?i)error|exception|failed|killed|not found', line)
                    and not re.search(r'(?i)secret|password|token|key|connectionstring|[{}]', line)]
            details['engineErrors'] = [line[:400] for line in list(dict.fromkeys(safe))[-60:]]
        (out / (provider + '-engine-failure.json')).write_text(json.dumps(details, indent=2))
        raise


def seed_owned_pinot(docker, network, marker, created, directory):
    name = marker + '_pinot'
    image = 'docker.io/apachepinot/pinot@sha256:922d95a946546b377e9e7a8c208e138bdc91c904d2d6397a89a64a6593c03915'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'pinot',
           '--memory', '5g', '--cpus', '2',
           '-e', 'JAVA_OPTS=-Xms256m -Xmx768m -XX:ActiveProcessorCount=2',
           '--entrypoint', '/bin/bash', image, '-c',
           'for i in {1..40}; do if test -f /tmp/oasis-pinot-start; then '
           'exec /opt/pinot/bin/pinot-admin.sh QuickStart -type EMPTY; fi; sleep 1; done; exit 19',
           timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback
    # Pinot 1.5 computes its advertised IP by connecting a UDP socket to a fixed probe address.
    # Supply an on-link lookup inside only the owned namespace. The bridge still has no default route.
    pid = state['State']['Pid']
    assert type(pid) is int and pid > 1
    namespace = ['sudo', '-n', 'nsenter', '--target', str(pid), '--net', '--', 'ip', '-4', 'route']
    no_default = subprocess.run(namespace + ['show', 'default'], check=True,
                                capture_output=True, text=True, timeout=10).stdout
    assert not no_default.strip()
    subprocess.run(namespace + ['add', '8.8.8.8/32', 'dev', 'eth0', 'scope', 'link', 'src', str(address)],
                   check=True, capture_output=True, timeout=10)
    route = subprocess.run(namespace + ['get', '8.8.8.8'], check=True,
                           capture_output=True, text=True, timeout=10).stdout
    assert f'src {address}' in route and ' via ' not in route
    docker('exec', name, 'touch', '/tmp/oasis-pinot-start')

    def request(port, path, body=None):
        with closing(HTTPConnection(str(address), port, timeout=10)) as connection:
            connection.request('GET' if body is None else 'POST', path,
                               None if body is None else json.dumps(body), {'Content-Type': 'application/json'})
            with connection.getresponse() as response:
                raw = response.read(262145)
                if len(raw) > 262144 or response.status // 100 != 2:
                    raise RuntimeError(f'Owned Pinot operation failed with HTTP {response.status}.')
                return json.loads(raw) if body is not None else True

    def wait_for(label, ready, seconds):
        deadline = time.monotonic() + seconds
        while True:
            try:
                if ready():
                    return
            except (OSError, HTTPException, ValueError, RuntimeError):
                if docker('inspect', '--format', '{{.State.Running}}', name).stdout.strip() != 'true':
                    raise RuntimeError('The owned Pinot engine exited before readiness.')
                if time.monotonic() >= deadline:
                    raise
            if time.monotonic() >= deadline:
                raise RuntimeError(f'Owned Pinot did not reach {label}.')
            time.sleep(2)

    wait_for('controller and broker readiness', lambda: request(9000, '/health') and request(8000, '/health'), 240)
    table = 'oasis_sandbox'
    request(9000, '/schemas', {
        'schemaName': table,
        'dimensionFieldSpecs': [{'name': field, 'dataType': 'STRING', 'maxLength': length}
                                for field, length in [('k', 4096), ('v', 2097152), ('d', 1), ('s', 32)]],
        'dateTimeFieldSpecs': [{'name': 'ts', 'dataType': 'LONG', 'format': '1:MILLISECONDS:EPOCH',
                                'granularity': '1:MILLISECONDS'}],
    })
    request(9000, '/tables', {
        'tableName': table, 'tableType': 'OFFLINE',
        'segmentsConfig': {'schemaName': table, 'timeColumnName': 'ts', 'replication': '1'},
        'tableIndexConfig': {'noDictionaryColumns': ['v']}, 'tenants': {}, 'metadata': {},
    })
    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    expected = []
    for ordinal, identity in enumerate(ids, start=1):
        key = 'oasis/holon/' + identity.replace('-', '')
        doc = json.dumps({'id': identity, 'createdByAvatarId': actor, 'isPublic': True,
                          'name': f'Owned Pinot record {ordinal}'})
        expected.append([key, doc])
        row = Path(directory) / f'pinot-row-{ordinal}.json'
        row.write_text(json.dumps({'k': key, 'v': doc, 'd': '0', 's': uuid4().hex,
                                   'ts': time.time_ns() // 1_000_000}), encoding='utf-8')
        subprocess.run(['curl', '--noproxy', '*', '--fail', '--silent', '--show-error', '--max-time', '45',
                        '--form', 'file=@' + str(row),
                        f'http://{address}:9000/ingestFromFile?tableNameWithType={table}_OFFLINE'
                        '&batchConfigMapStr=%7B%22inputFormat%22%3A%22json%22%7D'],
                       check=True, capture_output=True, timeout=50)

    def served_exact_rows():
        reply = request(8000, '/query/sql', {'sql': f"SELECT k, v FROM {table} WHERE d = '0' LIMIT 4"})
        return not reply.get('exceptions') and sorted(reply['resultTable']['rows']) == sorted(expected)

    wait_for('three exact broker rows', served_exact_rows, 110)
    return ids


def seed_owned_druid(docker, network, marker, created, directory):
    name = marker + '_druid'
    archive = Path(directory) / 'apache-druid.tar.gz'
    subprocess.run(['curl', '--fail', '--silent', '--show-error', '--location', '--proto', '=https',
                    '--max-time', '180', '-o', str(archive),
                    'https://downloads.apache.org/druid/39.0.0/apache-druid-39.0.0-bin.tar.gz'],
                   capture_output=True, check=True, timeout=185)
    with archive.open('rb') as distribution:
        digest = file_digest(distribution, 'sha512').hexdigest()
    if digest != ('5daf253da1fa1a5a1d6ccb43d352a02dce33d2bf1e014f9f738b65e3419a9c4b29'
                  '2c26c6983c107a51cd6e1c386d0f80e363b244ab2b3515d237fc9b25e64269'):
        raise RuntimeError('The native Apache Druid distribution did not match its source digest.')

    tools = Path(directory) / 'druid-launcher'
    tools.mkdir(mode=0o700)
    image = name + '-launcher:owned'
    (tools / 'Dockerfile').write_text("""FROM eclipse-temurin:25-jdk-jammy@sha256:43d6f1775a0660b561c1c42edfdf8538a89672a040961acb3730c3ccc53c53de AS jdk
FROM docker.io/library/python@sha256:d1f53c761efb83cc3c238a8ee02e85384c7482f2b282fcbc817e5a38e3d55cd7
COPY --from=jdk /opt/java/openjdk /opt/java/openjdk
ENV JAVA_HOME=/opt/java/openjdk
ENV PATH=/opt/java/openjdk/bin:$PATH
RUN useradd --create-home --uid 10001 --user-group oasis-druid && java -version && python3 --version && perl -e 'use strict; use warnings'
ENV HOME=/home/oasis-druid
""", encoding='utf-8')
    docker('build', '--no-cache', '--force-rm', '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '-t', image, str(tools), timeout=240)
    created.append(('image', image))
    launch = """
set -euo pipefail
mkdir /tmp/druid-owned
tar -xzf /opt/owned-druid.tar.gz -C /tmp/druid-owned
cd /tmp/druid-owned/apache-druid-39.0.0
for setting in druid.coordinator.period=PT2S druid.manager.segments.pollDuration=PT2S druid.coordinator.startDelay=PT2S; do
  echo "$setting" >> conf/druid/single-server/nano-quickstart/coordinator-overlord/runtime.properties
done
exec bin/start-nano-quickstart
"""
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'druid',
           '--memory', '5g', '--cpus', '2', '--user', 'oasis-druid:oasis-druid',
           '--mount', f'type=bind,src={archive},dst=/opt/owned-druid.tar.gz,readonly',
           '--entrypoint', '/bin/bash', image, '-c', launch, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(path, payload=None):
        with closing(HTTPConnection(str(address), 8888, timeout=12)) as connection:
            connection.request('GET' if payload is None else 'POST', path,
                               None if payload is None else json.dumps(payload), {'Content-Type': 'application/json'})
            with connection.getresponse() as response:
                raw = response.read(524289)
                if len(raw) > 524288 or response.status // 100 != 2:
                    raise RuntimeError(f'Owned Druid operation failed with HTTP {response.status}.')
                return json.loads(raw)

    def wait_for(label, check, seconds):
        end = time.monotonic() + seconds
        while True:
            try:
                if check():
                    return
            except (OSError, HTTPException, RuntimeError, ValueError):
                if docker('inspect', '--format', '{{.State.Running}}', name).stdout.strip() != 'true':
                    raise RuntimeError('The owned Druid engine exited before readiness.')
                if time.monotonic() >= end:
                    raise
            if time.monotonic() >= end:
                raise RuntimeError(f'Owned Druid did not reach {label}.')
            time.sleep(2)

    sql_path = '/druid/v2/sql'
    wait_for('broker and ingestion worker readiness',
             lambda: request(sql_path, {'query': 'SELECT 1'}) and request('/druid/indexer/v1/workers'), 240)
    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    rows = []
    for ordinal, identity in enumerate(ids, start=1):
        record = {'id': identity, 'createdByAvatarId': actor, 'isPublic': True,
                  'name': f'Owned Druid record {ordinal}'}
        rows.append({'ts': time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime()), 'k': 'oasis/holon/' + identity.replace('-', ''),
                     'v': json.dumps(record), 'd': '0', 's': uuid4().hex})
    task = request('/druid/indexer/v1/task', {'type': 'index_parallel', 'spec': {
        'dataSchema': {'dataSource': 'oasis_sandbox', 'timestampSpec': {'column': 'ts', 'format': 'iso'},
                       'dimensionsSpec': {'dimensions': ['k', 'v', 'd', 's']},
                       'granularitySpec': {'segmentGranularity': 'day', 'queryGranularity': 'none', 'rollup': False}},
        'ioConfig': {'type': 'index_parallel', 'inputSource': {'type': 'inline', 'data': '\n'.join(map(json.dumps, rows))},
                     'inputFormat': {'type': 'json'}, 'appendToExisting': True},
        'tuningConfig': {'type': 'index_parallel', 'maxNumConcurrentSubTasks': 1},
    }})['task']
    if not re.fullmatch(r'[A-Za-z0-9_:.+-]{1,256}', task):
        raise RuntimeError('Unexpected owned Druid task identity.')
    def loaded():
        status = request(f'/druid/indexer/v1/task/{task}/status')['status']['status']
        if status == 'FAILED':
            raise ValueError('Owned Druid rejected native ingestion.')
        return status == 'SUCCESS'
    end = time.monotonic() + 200
    while not loaded():
        if time.monotonic() >= end:
            raise RuntimeError('The owned Druid ingestion task did not finish.')
        time.sleep(2)
    expected = sorted((row['k'], row['v']) for row in rows)
    wait_for('three exact broker rows',
             lambda: sorted((row['k'], row['v']) for row in request(
                 sql_path, {'query': 'SELECT k, v FROM "oasis_sandbox" WHERE d = \'0\''})) == expected, 110)
    return ids


def seed_owned_turso(docker, network, marker, created, directory):
    def encoded(value):
        return b64encode(value, altchars=b'-_').rstrip(b'=')

    secret = Path(directory) / 'turso-auth.pem'
    fd = os.open(secret, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    with os.fdopen(fd, 'wb') as private:
        subprocess.run(['openssl', 'genpkey', '-algorithm', 'ED25519'],
                       stdout=private, stderr=subprocess.PIPE, timeout=5, check=True)
    public = subprocess.check_output(['openssl', 'pkey', '-in', str(secret), '-pubout', '-outform', 'DER'], timeout=5)
    assert public[:12].hex() == '302a300506032b6570032100' and len(public) == 44
    message_file = Path(directory) / 'turso-message.bin'
    def token(access):
        header = encoded(b'{"alg":"EdDSA","typ":"JWT"}')
        claims = encoded(json.dumps({'a': access, 'id': 'default', 'exp': int(time.time()) + 1500}).encode())
        message = header + b'.' + claims
        message_file.write_bytes(message)
        signature = subprocess.check_output(['openssl', 'pkeyutl', '-sign', '-rawin', '-inkey', str(secret),
                                             '-in', str(message_file)], timeout=5)
        return (message + b'.' + encoded(signature)).decode('ascii')
    writer = token('rw')
    reader = token('ro')
    secret.unlink()
    message_file.unlink()

    name = marker + '_turso'
    image = 'ghcr.io/tursodatabase/libsql-server@sha256:1bc51611928ccc51229bdc40ca0defcb915907f8f9f6a664b43529de0ca45fab'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'turso', '--memory', '768m',
           '-e', 'SQLD_NODE=standalone', '-e', 'SQLD_AUTH_JWT_KEY=' + encoded(public[12:]).decode('ascii'),
           image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def pipeline(sql, args, credential):
        payload = json.dumps({'requests': [{'type': 'execute', 'stmt': {'sql': sql, 'args': args}}, {'type': 'close'}]})
        with closing(HTTPConnection(str(address), 8080, timeout=10)) as connection:
            connection.request('POST', '/v2/pipeline', payload,
                               {'Authorization': 'Bearer ' + credential, 'Content-Type': 'application/json'})
            with connection.getresponse() as response:
                raw = response.read(262145)
                if len(raw) > 262144:
                    raise RuntimeError('The owned Turso response exceeded the fixture budget.')
                if response.status != 200:
                    return response.status, None
                results = json.loads(raw)['results']
                if len(results) != 2 or results[1].get('response', {}).get('type') != 'close':
                    raise RuntimeError('The owned Turso pipeline was not closed.')
                return response.status, results[0]

    def sql(statement, args=(), credential=writer):
        status, result = pipeline(statement, args, credential)
        if status != 200 or result.get('type') != 'ok':
            raise RuntimeError(f'Owned Turso SQL failed with HTTP {status}.')
        return result['response']['result']['rows']

    deadline = time.monotonic() + 60
    while True:
        try:
            sql('SELECT 1')
            break
        except (OSError, HTTPException, RuntimeError, ValueError):
            if time.monotonic() >= deadline:
                raise
            time.sleep(1)
    sql('CREATE TABLE oasis_holons (id TEXT PRIMARY KEY, parent_holon_id TEXT, holon_type INTEGER DEFAULT 0, '
        'is_deleted INTEGER DEFAULT 0, data_json TEXT)')
    ids = [str(uuid4()) for _ in range(3)]
    actor = str(uuid4())
    for ordinal, identity in enumerate(ids, start=1):
        doc = json.dumps({'id': identity, 'createdByAvatarId': actor, 'isPublic': True,
                          'name': f'Owned Turso record {ordinal}'})
        sql('INSERT INTO oasis_holons(id,data_json) VALUES (?,?)',
            [{'type': 'text', 'value': value} for value in (identity, doc)])
    assert [row[0]['value'] for row in sql('SELECT id FROM oasis_holons ORDER BY id', credential=reader)] == sorted(ids)
    denied_status, denied = pipeline('DELETE FROM oasis_holons WHERE id = ?',
                                    [{'type': 'text', 'value': ids[0]}], reader)
    assert denied_status in (401, 403) or (denied_status == 200 and denied.get('type') == 'error')
    assert [row[0]['value'] for row in sql('SELECT id FROM oasis_holons ORDER BY id', credential=reader)] == sorted(ids)
    return {'ids': ids, 'reader': reader}


def seed_owned_marqo(docker, network, marker, created):
    name = marker + '_marqo'
    image = 'docker.io/marqoai/marqo@sha256:4f27a71cb8f1a0447c123735ff848cf117ffb53291b109f94fdfba5b3c2b8c2d'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'marqo',
           '--cpus', '2', '--memory', '5g', image, timeout=240)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def marqo(path, body=None):
        with closing(HTTPConnection(str(address), 8882, timeout=20)) as connection:
            connection.request('GET' if body is None else 'POST', path,
                               None if body is None else json.dumps(body), {'Content-Type': 'application/json'})
            with connection.getresponse() as response:
                raw = response.read(262145)
                if len(raw) > 262144 or response.status // 100 != 2:
                    raise RuntimeError(f'Owned Marqo operation failed with HTTP {response.status}.')
                return json.loads(raw)

    deadline = time.monotonic() + 260
    while True:
        try:
            marqo('/indexes')
            break
        except (OSError, HTTPException, RuntimeError, ValueError):
            if time.monotonic() >= deadline:
                raise
            time.sleep(2)
    index = '/indexes/oasis-sandbox'
    marqo(index, {'type': 'unstructured', 'model': 'no_model',
                  'modelProperties': {'type': 'no_model', 'dimensions': 2}})
    owner = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    documents = []
    for ordinal, identity in enumerate(ids, start=1):
        key = 'oasis/holon/' + identity.replace('-', '')
        record = {'id': identity, 'createdByAvatarId': owner, 'isPublic': True,
                  'name': f'Owned Marqo record {ordinal}', 'metadata': {'DemoSource': 'Owned Marqo'}}
        documents.append({'_id': sha256(key.encode('utf-8')).hexdigest(), 'k': key,
                          'v': json.dumps(record), 'p': ['oasis/', 'oasis/holon/'], 't': 'oasis'})
    result = marqo(index + '/documents', {'documents': documents, 'tensorFields': []})
    assert result['errors'] is False and len(result['items']) == len(documents)
    assert all(item['status'] // 100 == 2 for item in result['items'])
    for expected in documents:
        fetched = marqo(index + '/documents/' + expected['_id'])
        assert (fetched['k'], fetched['v']) == (expected['k'], expected['v'])
    return ids


def seed_owned_lancedb(docker, marker, created, directory, image):
    dataset = Path(directory) / 'lance-sandbox'
    dataset.mkdir()
    seed = r"""
const assert = require('node:assert/strict');
const { randomUUID } = require('node:crypto');
const load = require('node:module').createRequire('/app/LanceDbSdkBridge/package.json');
const lance = load('@lancedb/lancedb');
const arrow = load('apache-arrow');

async function seed() {
    const owner = randomUUID();
    const ids = Array.from({ length: 3 }, () => randomUUID());
    const model = new arrow.Schema([
        new arrow.Field('key', new arrow.Utf8(), false),
        new arrow.Field('value', new arrow.Utf8(), false),
    ]);
    const db = await lance.connect('/run/oasis-lance', { readConsistencyInterval: 0 });
    try {
        assert.deepEqual(await db.tableNames(), []);
        const table = await db.createEmptyTable('oasis_records_v2', model, { mode: 'create' });
        try {
            const records = ids.map((id, index) => ({
                key: 'oasis/holon/' + id.replaceAll('-', ''),
                value: JSON.stringify({
                    '$type': 'NextGenSoftware.OASIS.API.Core.Holons.Holon, NextGenSoftware.OASIS.API.Core',
                    id, createdByAvatarId: owner, isPublic: true, name: 'Owned LanceDB record ' + (index + 1)
                }),
            }));
            await table.add(records);
            const rows = await table.query().select(['key', 'value']).limit(4).toArray();
            assert.equal(rows.length, 3);
            for (const record of records) {
                const native = rows.find(row => row.key === record.key);
                assert.equal(native?.value, record.value);
            }
            return ids;
        } finally { table.close(); }
    } finally { db.close(); }
}

seed().then(ids => console.log(JSON.stringify(ids))).catch(error => {
    console.error(error.message);
    process.exitCode = 1;
});
"""
    name = marker + '_lance_seed'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', 'none',
           '--user', f'{os.getuid()}:{os.getgid()}',
           '--mount', f'type=bind,src={dataset},dst=/run/oasis-lance', '--entrypoint', 'node',
           image, '-e', seed)
    created.append(('container', name))
    ids = json.loads(docker('start', '-a', name, timeout=65).stdout)
    assert len(ids) == len(set(ids)) == 3 and all(str(UUID(key_id)) == key_id for key_id in ids)
    probe = marker + '_lance_read_probe'
    # Match the application image's bridge, runtime user and read-only mount before browser startup.
    probe_script = r"""
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const ids = process.argv.slice(1);
const inputs = [
  { id: 1, operation: 'init', args: { directory: '/run/oasis-lance', table: 'oasis_records_v2', readOnly: true } },
  { id: 2, operation: 'verify', args: {} },
  ...ids.map((id, index) => ({ id: index + 3, operation: 'get', args: { key: 'oasis/holon/' + id.replaceAll('-', '') } })),
  { id: ids.length + 3, operation: 'put', args: {} },
];
const prefix = '@@OASIS-LANCE@@';
const result = spawnSync('node', ['/app/LanceDbSdkBridge/worker.mjs'], {
    input: inputs.map(input => JSON.stringify(input)).join('\n') + '\n',
    timeout: 20000, encoding: 'utf8', maxBuffer: 256 * 1024,
});
assert.equal(result.status, 0, 'The packaged read-only LanceDB worker did not exit cleanly.');
const frames = result.stdout.split('\n').filter(line => line.startsWith(prefix))
    .map(line => JSON.parse(line.slice(prefix.length)));
assert.equal(frames.length, inputs.length, 'The packaged LanceDB worker omitted a reply.');
for (const [index, frame] of frames.entries()) {
    assert.equal(frame.id, inputs[index].id);
    if (index === frames.length - 1) {
        assert.equal(frame.ok, false, 'The read-only LanceDB worker admitted a write.');
    } else {
        assert.equal(frame.ok, true, 'LanceDB ' + inputs[index].operation + ' failed: ' + frame.errorType);
        if (index > 1) assert.equal(JSON.parse(frame.result).id, ids[index - 2]);
    }
}
console.log('LanceDB packaged read-only point reads verified.');
"""
    readonly_mount = f'type=bind,src={dataset},dst=/run/oasis-lance,readonly'
    docker('create', '--name', probe, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', 'none', '--mount', readonly_mount,
           '--entrypoint', 'node', image, '-e', probe_script, *ids)
    created.append(('container', probe))
    verified = docker('start', '-a', probe, check=False, timeout=35)
    if verified.returncode:
        raise RuntimeError('The owned LanceDB read-only bridge failed: ' + verified.stderr[-1800:])
    assert 'LanceDB packaged read-only point reads verified.' in verified.stdout
    work = Path(directory) / 'lance-managed'
    work.mkdir(mode=0o700)
    project = work / 'LanceSdkProbe.csproj'
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
    </Project>""", encoding='utf-8')
    (work / 'Program.cs').write_text("""
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

const string providerName = "NextGenSoftware.OASIS.API.Providers.LanceDBOASIS";
try
{
    var assembly = Assembly.Load(providerName);
    var providerType = assembly.GetType(providerName + ".LanceDBOASIS", throwOnError: true);
    using var provider = (IDisposable)providerType.GetMethod("ForOwnedSandboxQueries").Invoke(null, null);
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    var task = (Task)provider.GetType().GetMethod("ActivateQuerySourceAsync").Invoke(provider,
        new object[] { deadline.Token });
    await task;
    var result = task.GetType().GetProperty("Result").GetValue(task);
    var type = result.GetType();
    if ((bool)type.GetProperty("IsError").GetValue(result) || !(bool)type.GetProperty("Result").GetValue(result))
    {
        var error = type.GetProperty("Exception").GetValue(result) as Exception;
        const string prefix = "Official LanceDB SDK ";
        Console.Error.WriteLine("LanceDB activation " + (error?.GetType().Name ?? "missing"));
        if (error?.Message is string message && message.StartsWith(prefix, StringComparison.Ordinal) &&
            message.Length <= 150 && message.All(character => char.IsAsciiLetterOrDigit(character) ||
                character == ' ' || character == '_' || character == '(' || character == ')' || character == '.'))
            Console.Error.WriteLine(message);
        return 1;
    }
}
catch (Exception error)
{
    Console.Error.WriteLine("LanceDB activation harness failed: " + error.GetType().Name);
    var files = Directory.EnumerateFiles("/app", "*Lance*", SearchOption.AllDirectories);
    Console.Error.WriteLine("LanceDB runtime filenames: " + string.Join(", ", files.Select(Path.GetFileName).Take(18)));
    return 2;
}
Console.WriteLine("Packaged .NET LanceDB query activation verified.");
return 0;
""", encoding='utf-8')
    built = work / 'bin'
    build = subprocess.run(['dotnet', 'build', str(project), '--output', str(built), '--nologo', '-v:q',
                            '-p:BaseIntermediateOutputPath=' + str(work / 'obj') + '/'],
                           capture_output=True, text=True, timeout=120)
    if build.returncode:
        raise RuntimeError('The owned LanceDB activation harness did not compile: ' + build.stdout[-2500:])
    managed = marker + '_lance_managed_probe'
    api_name = 'NextGenSoftware.OASIS.API.ONODE.WebAPI'
    docker('create', '--name', managed, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', 'none', '--mount', readonly_mount, '--entrypoint', 'dotnet', image,
           'exec', '--runtimeconfig', '/app/' + api_name + '.runtimeconfig.json',
           '--depsfile', '/app/' + api_name + '.deps.json', '/app/LanceSdkProbe.dll')
    created.append(('container', managed))
    docker('cp', str(built / 'LanceSdkProbe.dll'), managed + ':/app/LanceSdkProbe.dll')
    result = docker('start', '-a', managed, check=False, timeout=35)
    if result.returncode:
        raise RuntimeError('The packaged .NET LanceDB activation failed: ' + result.stderr[-1400:])
    assert 'Packaged .NET LanceDB query activation verified.' in result.stdout
    return {'ids': ids, 'mount': readonly_mount, 'managedProbe': built / 'LanceSdkProbe.dll'}


def build_owned_api_seed(docker, marker, created, work, api_image, project, references, reference_option):
    assemblies = work / 'refs'
    assemblies.mkdir()
    export = marker + '_' + work.name + '_refs'
    docker('create', '--name', export, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', 'none', api_image)
    created.append(('container', export))
    for assembly in ('NextGenSoftware.OASIS.Contracts', *references):
        docker('cp', f'{export}:/app/{assembly}.dll', str(assemblies))
    built = work / 'bin'
    build = subprocess.run(['dotnet', 'build', str(project), '--output', str(built),
                            '--nologo', '-v:q', f'-p:{reference_option}={assemblies}',
                            '-p:BaseIntermediateOutputPath=' + str(work / 'obj') + '/'],
                           capture_output=True, text=True, timeout=120)
    if build.returncode:
        raise RuntimeError(f'The owned {work.name} seed harness did not compile: ' + build.stdout[-3500:])
    return built


def seed_owned_appwrite(docker, network, marker, created):
    from http.cookies import SimpleCookie

    app = 'docker.io/appwrite/appwrite@sha256:c0ce0531cdfee7942088ac5ce8a46f7c9d8d5996623f61f8c9984ab9e56ffbcd'
    mariadb = 'docker.io/library/mariadb@sha256:96be0d3dfbeb07bc420e5fb8a6dc05c492676f1f89980a497a55e6fbbba3f1c4'
    redis = 'docker.io/library/redis@sha256:c8bb255c3559b3e458766db810aa7b3c7af1235b204cfdb304e79ff388fe1a5a'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt', '--network', network]
    database_password = secrets.token_hex(24)
    console_password = secrets.token_hex(24)

    def service(suffix, alias, options, image, args=()):
        name = marker + '_appwrite_' + suffix
        docker('create', '--name', name, *labels, '--network-alias', alias, *options, image, *args, timeout=180)
        created.append(('container', name))
        docker('start', name)
        state = json.loads(docker('inspect', name).stdout)[0]
        assert state['Config']['Labels']['oasis.startup.owner'] == marker
        assert set(state['NetworkSettings']['Networks']) == {network}
        assert not state['HostConfig']['PortBindings']
        return name, state['NetworkSettings']['Networks'][network]['IPAddress']

    db, _ = service('mariadb', 'appwrite-mariadb', ['--memory', '800m',
                    '-e', 'MYSQL_ROOT_PASSWORD=' + secrets.token_hex(24), '-e', 'MYSQL_DATABASE=appwrite',
                    '-e', 'MYSQL_USER=appwrite', '-e', 'MYSQL_PASSWORD=' + database_password],
                    mariadb, ('mysqld', '--innodb-flush-method=fsync'))
    service('redis', 'appwrite-redis', ['--memory', '160m'], redis)
    deadline = time.monotonic() + 70
    while docker('exec', db, 'mariadb', '-uappwrite', '-p' + database_password, '-e', 'SELECT 1', 'appwrite',
                 check=False, timeout=5).returncode:
        if time.monotonic() >= deadline:
            raise RuntimeError('Owned Appwrite MariaDB did not reach its authenticated startup.')
        time.sleep(1)
    settings = {
        '_APP_ENV': 'production', '_APP_LOCALE': 'en', '_APP_OPENSSL_KEY_V1': secrets.token_hex(32),
        '_APP_DOMAIN': 'localhost', '_APP_DOMAIN_TARGET': 'localhost', '_APP_DOMAIN_FUNCTIONS': 'functions.localhost',
        '_APP_DOMAIN_SITES': 'sites.localhost', '_APP_OPTIONS_FORCE_HTTPS': 'disabled',
        '_APP_OPTIONS_ROUTER_PROTECTION': 'disabled', '_APP_OPTIONS_ABUSE': 'disabled',
        '_APP_CONSOLE_WHITELIST_ROOT': 'enabled', '_APP_USAGE_STATS': 'disabled',
        '_APP_REDIS_HOST': 'appwrite-redis', '_APP_REDIS_PORT': '6379', '_APP_DB_HOST': 'appwrite-mariadb',
        '_APP_DB_PORT': '3306', '_APP_DB_SCHEMA': 'appwrite', '_APP_DB_USER': 'appwrite',
        '_APP_DB_PASS': database_password, '_APP_EXECUTOR_SECRET': secrets.token_hex(32),
    }
    options = [item for key, value in settings.items() for item in ('-e', f'{key}={value}')]
    _, api_address = service('http', 'appwrite', ['--memory', '1150m', *options], app)
    address = ipaddress.IPv4Address(api_address)
    assert address.is_private and not address.is_loopback
    service('worker', 'appwrite-worker', ['--memory', '700m', *options, '--entrypoint', 'worker-databases'], app)
    cookies = SimpleCookie()

    def request(method, route, body=None, *, project='console', key=None, permit=(200, 201, 202, 204)):
        headers = {'Host': 'localhost', 'X-Appwrite-Project': project, 'Content-Type': 'application/json'}
        if key is not None:
            headers['X-Appwrite-Key'] = key
        elif project == 'console' and cookies:
            headers['Cookie'] = '; '.join(f'{item.key}={item.coded_value}' for item in cookies.values())
        with closing(HTTPConnection(str(address), 80, timeout=12)) as connection:
            connection.request(method, '/v1' + route, body=None if body is None else json.dumps(body), headers=headers)
            with connection.getresponse() as response:
                raw = response.read(131073)
                if len(raw) > 131072 or response.status not in permit:
                    raise RuntimeError(f'Owned Appwrite {method} returned HTTP {response.status}.')
                if project == 'console':
                    for header, value in response.getheaders():
                        if header.casefold() == 'set-cookie':
                            cookies.load(value)
                return json.loads(raw) if raw and response.status // 100 == 2 else None

    deadline = time.monotonic() + 145
    while True:
        try:
            request('GET', '/health/version')
            break
        except (OSError, HTTPException, RuntimeError):
            if time.monotonic() >= deadline:
                raise
            time.sleep(1)
    console = {'email': 'fixture@oasis.invalid', 'password': console_password}
    deadline = time.monotonic() + 100
    while True:
        try:
            request('POST', '/account', {**console, 'userId': 'unique()', 'name': 'Owned fixture'})
            break
        except RuntimeError:
            if time.monotonic() >= deadline:
                raise
            time.sleep(1)
    request('POST', '/account/sessions/email', console)
    if not cookies:
        raise RuntimeError('Owned Appwrite console created no native session cookie.')
    request('POST', '/teams', {'teamId': 'oasisfixture', 'name': 'Owned fixture'})
    for project in ('oasisfixture', 'outsidefixture'):
        request('POST', '/projects', {'projectId': project, 'name': project, 'teamId': 'oasisfixture', 'region': 'default'})
    keys = '/projects/oasisfixture/keys'
    writer = request('POST', keys, {'name': 'Owned source writer',
                     'scopes': ['databases.write', 'collections.write', 'collections.read', 'attributes.write', 'attributes.read',
                                'documents.read', 'documents.write']})['secret']
    reader = request('POST', keys, {'name': 'Owned browser read-only source', 'scopes': ['documents.read']})['secret']

    def seed(method, route, body=None):
        return request(method, route, body, project='oasisfixture', key=writer)

    seed('POST', '/databases', {'databaseId': 'oasis', 'name': 'oasis'})
    base = '/databases/oasis/collections'
    seed('POST', base, {'collectionId': 'catalogue', 'name': 'catalogue', 'documentSecurity': False})
    documents = base + '/catalogue'
    for attr, size in [('key', 255), ('value', 65535)]:
        seed('POST', documents + '/attributes/string', {'key': attr, 'size': size, 'required': True})
    deadline = time.monotonic() + 100
    while True:
        attributes = seed('GET', documents + '/attributes')['attributes']
        if {row['key'] for row in attributes if row['status'] == 'available'} == {'key', 'value'}:
            break
        if time.monotonic() >= deadline:
            raise RuntimeError('Owned Appwrite database worker did not create the native catalogue attributes.')
        time.sleep(1)
    actor = str(uuid4())
    ids = [uuid4() for _ in range(3)]
    rows = documents + '/documents'
    for index, record_id in enumerate(ids, start=1):
        key = 'oasis/holon/' + record_id.hex
        document_id = 'k' + sha256(key.encode()).hexdigest()[:35]
        value = json.dumps({'Id': str(record_id), 'Name': f'Owned Appwrite record {index}', 'CreatedByAvatarId': actor,
                            'IsPublic': True, 'IsDeleted': False}, separators=(',', ':'))
        seed('POST', rows, {'documentId': document_id, 'data': {'key': key, 'value': value}, 'permissions': []})
        route = rows + '/' + document_id
        observed = request('GET', route, project='oasisfixture', key=reader)
        if observed['$id'] != document_id or observed['key'] != key or observed['value'] != value:
            raise RuntimeError('Appwrite native read-only credentials recovered different document bytes.')
    request('PATCH', route, {'data': {'value': 'mutation denied'}}, project='oasisfixture', key=reader, permit=(401, 403))
    request('GET', route, project='outsidefixture', key=reader, permit=(401, 403))
    return {'ids': [str(record_id) for record_id in ids], 'key': reader}


def seed_owned_supabase(docker, network, marker, created, directory):
    import base64
    import hashlib
    import hmac
    import shutil
    import tarfile
    import urllib.request

    work = Path(directory) / 'supabase'
    work.mkdir(mode=0o700)
    release = 'https://github.com/PostgREST/postgrest/releases/download/v16.5/postgrest-v16.5-linux-static-x86-64.tar.xz'
    archive = work / 'postgrest.tar.xz'
    with urllib.request.urlopen(release, timeout=90) as response:
        with archive.open('wb') as output:
            shutil.copyfileobj(response, output)
    with archive.open('rb') as stream:
        if hashlib.file_digest(stream, 'sha256').hexdigest() != (
                '5099e7ada38f9f6846cd87c14c5f158b7c165f1e9959665ad412e61f4dceba95'):
            raise RuntimeError('The owned PostgREST archive differs from the reviewed native release.')
    binary = work / 'postgrest'
    with tarfile.open(archive, 'r:xz') as bundle:
        item = next((item for item in bundle if item.isfile() and Path(item.name).name == 'postgrest'), None)
        if item is None:
            raise RuntimeError('The reviewed PostgREST archive did not contain its engine.')
        with bundle.extractfile(item) as input_file, binary.open('wb') as output:
            shutil.copyfileobj(input_file, output)
    binary.chmod(0o755)

    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt', '--network', network]
    image = 'docker.io/library/postgres@sha256:ce81150802644ddfac1db4da9e63be6f2a3818aa6ee98a7a28838aeea65dc37a'
    database = marker + '_supabase_pg'
    owner_password, login_password = secrets.token_hex(32), secrets.token_hex(32)
    docker('create', '--name', database, *labels, '--network-alias', 'supabase-postgres',
           '--memory', '640m', '--cpus', '1', '-e', 'POSTGRES_PASSWORD=' + owner_password,
           '-e', 'POSTGRES_DB=oasis', image, timeout=180)
    created.append(('container', database))
    docker('start', database)
    max_ready = time.monotonic() + 55
    while docker('exec', database, 'pg_isready', '-h', '127.0.0.1', '-d', 'oasis', '-U', 'postgres',
                 check=False, timeout=5).returncode:
        if time.monotonic() >= max_ready:
            raise RuntimeError('The owned Supabase PostgreSQL engine did not become ready.')
        time.sleep(1)

    owner, subject = str(uuid4()), str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    unrelated = str(uuid4())
    ddl = [
        'CREATE ROLE anon NOLOGIN;',
        'CREATE ROLE authenticated NOLOGIN;',
        f"CREATE ROLE fixture_login LOGIN NOINHERIT PASSWORD '{login_password}';",
        'GRANT anon, authenticated TO fixture_login;',
        'CREATE TABLE public.oasis_holons (id uuid PRIMARY KEY, parent_holon_id uuid, holon_type integer NOT NULL, '
        'is_deleted boolean NOT NULL, data_json text NOT NULL, reader_subject uuid NOT NULL);',
        'ALTER TABLE public.oasis_holons ENABLE ROW LEVEL SECURITY;',
        'CREATE POLICY fixture_reader ON public.oasis_holons FOR SELECT TO authenticated USING '
        "((current_setting('request.jwt.claims', true)::jsonb ->> 'sub')::uuid = reader_subject AND NOT is_deleted);",
        'GRANT USAGE ON SCHEMA public TO anon, authenticated;',
        'GRANT SELECT ON public.oasis_holons TO authenticated;',
    ]
    for index, key in enumerate([*ids, unrelated], start=1):
        doc = json.dumps({'id': key, 'createdByAvatarId': owner, 'name': f'Owned Supabase record {index}',
                          'isPublic': True, 'isDeleted': False}, separators=(',', ':'))
        reader_subject = subject if key != unrelated else owner
        ddl.append(f"INSERT INTO public.oasis_holons VALUES ('{key}', NULL, 0, false, '{doc}', '{reader_subject}');")
    seeded = subprocess.run(['docker', 'exec', '-i', database, 'psql', '-X', '-v', 'ON_ERROR_STOP=1',
                             '-U', 'postgres', '-d', 'oasis'], input='\n'.join(ddl),
                            text=True, capture_output=True, timeout=35)
    if seeded.returncode:
        raise RuntimeError('The owned Supabase PostgreSQL schema or row policies failed to initialize.')

    jwt_secret = secrets.token_hex(40)
    encode = lambda b: base64.urlsafe_b64encode(b).decode('ascii').rstrip('=')

    def jwt(role):
        claims = {'role': role, 'sub': subject, 'exp': int(time.time()) + 1200}
        body = encode(b'{"alg":"HS256","typ":"JWT"}') + '.' + encode(json.dumps(claims).encode('utf-8'))
        sig = hmac.new(jwt_secret.encode('ascii'), body.encode('ascii'), hashlib.sha256).digest()
        return body + '.' + encode(sig)

    anon, reader = jwt('anon'), jwt('authenticated')
    rest = marker + '_supabase_rest'
    docker('create', '--name', rest, *labels, '--network-alias', 'supabase-rest',
           '--memory', '512m', '--cpus', '1', '--mount', f'type=bind,src={binary},dst=/engine,readonly',
           '-e', 'PGRST_DB_URI=postgresql://fixture_login:' + login_password + '@supabase-postgres:5432/oasis',
           '-e', 'PGRST_DB_SCHEMAS=public', '-e', 'PGRST_DB_ANON_ROLE=anon',
           '-e', 'PGRST_JWT_SECRET=' + jwt_secret, '-e', 'PGRST_SERVER_PORT=3000',
           '--entrypoint', '/engine', image, timeout=180)
    created.append(('container', rest))
    docker('start', rest)

    host = 'supabase-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    config.write_text(
        'server {\n  listen 8443 ssl;\n  server_name supabase-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location = /rest/v1/oasis_holons {\n'
        '    proxy_pass http://supabase-rest:3000/oasis_holons;\n'
        '  }\n}\n'
    )
    gateway = marker + '_supabase_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', gateway, *labels, '--network-alias', host, '--memory', '128m', '--cpus', '1',
           '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly',
           nginx, timeout=180)
    created.append(('container', gateway))
    docker('start', gateway)
    inspection = json.loads(docker('inspect', gateway).stdout)[0]
    assert set(inspection['NetworkSettings']['Networks']) == {network}
    assert not inspection['HostConfig']['PortBindings']
    address = inspection['NetworkSettings']['Networks'][network]['IPAddress']

    def request(selected, *, token=reader, method='GET'):
        route = '/rest/v1/oasis_holons?id=in.(' + ','.join(selected) + ')&is_deleted=eq.false'
        result = subprocess.run(['curl', '--silent', '--show-error', '--noproxy', '*', '--max-time', '8',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca),
                                 '--header', 'Authorization: Bearer ' + token, '--header', 'apikey: ' + anon,
                                 '--header', 'Content-Type: application/json', '--request', method,
                                 '--write-out', '\n%{http_code}', f'https://{host}:8443' + route,
                                 *(['--data-binary', '{"is_deleted":true}'] if method == 'PATCH' else [])],
                                text=True, capture_output=True, timeout=10)
        if result.returncode:
            return None, None
        body, _, status = result.stdout.rpartition('\n')
        return int(status), json.loads(body) if body.startswith(('[', '{')) else None

    max_ready = time.monotonic() + 55
    while True:
        status, rows = request([*ids, unrelated])
        if status == 200:
            break
        if time.monotonic() >= max_ready:
            raise RuntimeError(f'The owned Supabase data plane did not become ready (HTTP {status}).')
        time.sleep(1)
    if sorted(row['id'] for row in rows) != sorted(ids):
        raise RuntimeError('The real PostgREST row policy did not restrict the native data plane to three exact records.')
    denied_write, _ = request(ids, method='PATCH')
    denied_anon, _ = request(ids, token=anon)
    denied_bad_signature, _ = request(ids, token=reader + 'x')
    if denied_write not in (401, 403) or denied_anon not in (401, 403) or denied_bad_signature != 401:
        raise RuntimeError('The real PostgREST endpoint did not deny mutation, anonymous or invalid credentials.')
    return {'ids': ids, 'gateway': anon, 'reader': reader, 'ca': ca}


def seed_owned_basechain(docker, network, marker, created, directory):
    import urllib.error
    import urllib.request

    work = Path(directory) / 'loom-basechain'
    work.mkdir(mode=0o700)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    chain = marker + '_loom_engine'
    image = 'docker.io/loomnetwork/loom@sha256:b4de6fc757b318d9d3aaad38c19842693a59c653e9df8df632aa4784abf0bbd5'
    docker('create', '--name', chain, *labels, '--network', network, '--network-alias', 'loom-basechain',
           '--memory', '768m', '--cpus', '2', image, 'loom', 'run', timeout=180)
    created.append(('container', chain))
    docker('start', chain)
    state = json.loads(docker('inspect', chain).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('The native Loom Basechain must stay on the isolated network.')
    native = state['NetworkSettings']['Networks'][network]['IPAddress']
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def direct(method, parameters):
        request = urllib.request.Request(f'http://{native}:46658/eth',
            data=json.dumps({'jsonrpc': '2.0', 'id': 1, 'method': method, 'params': parameters}).encode(),
            headers={'Content-Type': 'application/json'})
        with opener.open(request, timeout=8) as result:
            body = result.read(262145)
            if len(body) > 262144:
                raise RuntimeError('Native Loom response exceeded the bounded read.')
            reply = json.loads(body)
            if reply.get('id') != 1 or reply.get('jsonrpc') != '2.0' or 'error' in reply:
                raise RuntimeError('Native Loom RPC did not return the requested result.')
            return reply['result']

    deadline = time.monotonic() + 85
    while True:
        try:
            if int(direct('eth_blockNumber', []), 16) >= 4:
                break
        except (OSError, TimeoutError):
            pass
        if time.monotonic() >= deadline:
            logs = docker('logs', '--tail', '15', chain, check=False)
            raise RuntimeError('The owned native Loom chain did not produce three blocks.\n' +
                               (logs.stderr + logs.stdout)[-2400:])
        time.sleep(1)
    expected = []
    # Begin after the first block so every selected block has an ordinary native parent hash.
    for height in range(2, 5):
        row = direct('eth_getBlockByNumber', [hex(height), False])
        if int(row['number'], 16) != height or re.fullmatch(r'0x[0-9a-f]{64}', row['hash']) is None:
            raise RuntimeError('The native Loom block identity differs from the exact requested key.')
        if expected and row['parentHash'] != expected[-1]['hash']:
            raise RuntimeError('The native Loom block chain did not preserve its parent link.')
        expected.append({'id': str(uuid4()), 'height': height, 'hash': row['hash'], 'parent': row['parentHash']})

    host = 'loom-basechain-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    paths = []
    for identity in expected:
        height = identity['height']
        payload = json.dumps({'jsonrpc': '2.0', 'id': height, 'method': 'eth_getBlockByNumber',
                              'params': [hex(height), False]}, separators=(',', ':'))
        paths.append(f'  location = /headers/{height} {{\n'
                     '    if ($request_method != GET) { return 405; }\n'
                     '    proxy_method POST;\n'
                     '    proxy_set_header Content-Type application/json;\n'
                     f"    proxy_set_body '{payload}';\n"
                     '    proxy_pass http://loom-basechain:46658/eth;\n  }\n')
    config.write_text('server {\n  listen 8443 ssl;\n  server_name loom-basechain-owned;\n'
                      '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
                      + ''.join(paths) + '  location / { return 404; }\n}\n')
    proxy = marker + '_loom_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', proxy))
    docker('start', proxy)
    state = json.loads(docker('inspect', proxy).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('Loom Basechain HTTPS gateway must remain isolated.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(height, method='GET'):
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '8', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                                 '--write-out', '\n%{http_code}', f'https://{host}:8443/headers/{height}'],
                                text=True, capture_output=True, timeout=12)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    deadline = time.monotonic() + 22
    while request(expected[0]['height'])[0] != 200:
        if time.monotonic() >= deadline:
            raise RuntimeError('The owned Loom Basechain header gateway did not become ready.')
        time.sleep(1)
    for identity in expected:
        status, body = request(identity['height'])
        envelope = json.loads(body) if status == 200 else {}
        result = envelope.get('result', {})
        if envelope.get('id') != identity['height'] or result.get('hash') != identity['hash']:
            raise RuntimeError('The Loom Basechain reader did not reach the pinned native header.')
    if request(1)[0] != 404 or request(5)[0] != 404 or request(expected[0]['height'], method='POST')[0] != 405:
        raise RuntimeError('The owned Loom Basechain gateway admitted an outside read or arbitrary RPC method.')
    return {'records': expected, 'owner': str(uuid4()), 'ca': ca}


def seed_owned_neon(docker, network, marker, created, directory):
    import shutil
    import urllib.request

    work = Path(directory) / 'neon'
    work.mkdir(mode=0o700)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    storage = 'ghcr.io/neondatabase/neon@sha256:ead56a7b33925ca4df9f1ee0d29f55fa25e165a3fee6a4f19055050c68e8cad0'
    compute = 'ghcr.io/neondatabase/compute-node-v16@sha256:203a5ae32992a109b26053067378b417a0f6f6d795e38c7af133cd01daa9e68d'

    def start(suffix, alias, image, options, *command):
        name = marker + '_neon_' + suffix
        docker('create', '--name', name, *labels, '--network', network, '--network-alias', alias,
               *options, image, *command, timeout=180)
        created.append(('container', name))
        docker('start', name)
        state = json.loads(docker('inspect', name).stdout)[0]
        if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
            raise RuntimeError('The Neon data plane cannot leave its owned network.')
        return name, state['NetworkSettings']['Networks'][network]['IPAddress']

    start('broker', 'neon-broker', storage, ['--memory', '220m'],
          '/usr/local/bin/storage_broker', '--listen-addr=0.0.0.0:50051')
    start('safekeeper', 'neon-safekeeper', storage, ['--memory', '450m'],
          '/usr/local/bin/safekeeper', '--listen-pg=neon-safekeeper:5454', '--listen-http=0.0.0.0:7676',
          '--id=1', '--broker-endpoint=http://neon-broker:50051', '-D', '/data')
    config = work / 'pageserver.toml'
    config.write_text("broker_endpoint = 'http://neon-broker:50051'\npg_distrib_dir = '/usr/local/'\n"
                      "listen_pg_addr = '0.0.0.0:6400'\nlisten_http_addr = '0.0.0.0:9898'\n"
                      "control_plane_api = 'http://127.0.0.1:6666'\ncontrol_plane_emergency_mode = true\n"
                      "remote_storage = { local_path = '/data/oasis-backup' }\n")
    pages, address = start('pageserver', 'neon-pageserver', storage,
        ['--memory', '1450m', '--mount', f'type=bind,src={config},dst=/data/.neon/pageserver.toml,readonly'],
        '/usr/local/bin/pageserver', '-D', '/data/.neon')
    no_proxy = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def page_request(method, suffix, payload=None):
        url = f'http://{address}:9898' + suffix
        body = None if payload is None else json.dumps(payload).encode()
        request = urllib.request.Request(url, method=method, data=body, headers={'Content-Type': 'application/json'})
        with no_proxy.open(request, timeout=30) as response:
            contents = response.read(65536)
            return json.loads(contents) if contents else None

    deadline = time.monotonic() + 45
    while True:
        try:
            page_request('GET', '/v1/status')
            break
        except (OSError, TimeoutError):
            if time.monotonic() >= deadline:
                logs = docker('logs', '--tail', '12', pages, check=False)
                raise RuntimeError('Owned Neon pageserver did not become ready.\n' + (logs.stderr + logs.stdout)[-2400:]) from None
            time.sleep(1)

    tenant, timeline = uuid4().hex, uuid4().hex
    page_request('PUT', f'/v1/tenant/{tenant}/location_config',
                 {'mode': 'AttachedSingle', 'generation': 1, 'tenant_conf': {}})
    created_timeline = page_request('POST', f'/v1/tenant/{tenant}/timeline/',
                                     {'new_timeline_id': timeline, 'pg_version': 16})
    if created_timeline['timeline_id'] != timeline:
        raise RuntimeError('Neon did not create the exact owned native timeline.')

    host = 'neon-owned'
    tls, ca = owned_fixture_tls(work, host)
    hba = tls / 'pg_hba.conf'
    hba.write_text('local all cloud_admin trust\nhost all cloud_admin 127.0.0.1/32 trust\n'
                   'hostssl all oasis_reader 0.0.0.0/0 scram-sha-256\n')
    settings = {
        'port': ('55433', 'integer'), 'listen_addresses': ('0.0.0.0', 'string'),
        'fsync': ('on', 'bool'), 'wal_level': ('logical', 'enum'), 'wal_log_hints': ('on', 'bool'),
        'shared_buffers': ('16MB', 'string'), 'max_connections': ('20', 'integer'),
        'max_wal_senders': ('10', 'integer'), 'max_replication_slots': ('10', 'integer'),
        'synchronous_standby_names': ('walproposer', 'string'), 'shared_preload_libraries': ('neon', 'string'),
        'neon.safekeepers': ('neon-safekeeper:5454', 'string'), 'neon.timeline_id': (timeline, 'string'),
        'neon.tenant_id': (tenant, 'string'), 'neon.pageserver_connstring': ('host=neon-pageserver port=6400', 'string'),
        'ssl': ('on', 'bool'), 'ssl_cert_file': ('/owned/server.pem', 'string'),
        'ssl_key_file': ('/owned/server.key', 'string'), 'hba_file': ('/owned/pg_hba.conf', 'string'),
        'password_encryption': ('scram-sha-256', 'enum'),
    }
    spec = tls / 'compute.json'
    spec.write_text(json.dumps({'compute_ctl_config': {'jwks': {'keys': []}, 'tls': None}, 'spec': {
        'format_version': 1.0, 'operation_uuid': str(uuid4()), 'suspend_timeout_seconds': -1,
        'cluster': {'cluster_id': 'oasis-sandbox', 'name': 'oasis-sandbox', 'state': 'restarted',
                    'roles': [{'name': 'cloud_admin', 'encrypted_password': None, 'options': None}],
                    'databases': [], 'settings': [
                        {'name': name, 'value': value, 'vartype': kind} for name, (value, kind) in settings.items()]},
        'delta_operations': [],
    }}))
    shutil.copy2(ca, tls / 'ca.pem')
    tls.chmod(0o755)
    key_copy = marker + '_neon_fixture_key'
    docker('create', '--name', key_copy, *labels, '--network', 'none', '--user', 'root',
           '--mount', f'type=bind,src={tls},dst=/owned', '--entrypoint', '/bin/sh', compute,
           '-ec', 'chown postgres /owned/server.key && chmod 600 /owned/server.key', timeout=180)
    created.append(('container', key_copy))
    docker('start', '-a', key_copy, timeout=30)
    pg, _ = start('compute', host, compute,
        ['--memory', '1400m', '--mount', f'type=bind,src={tls},dst=/owned,readonly'],
        '--pgdata', '/var/db/postgres/compute', '-C', 'postgresql://cloud_admin@127.0.0.1:55433/postgres',
        '-b', '/usr/local/bin/postgres', '--compute-id', 'oasis-sandbox', '--config', '/owned/compute.json',
        '--dev')

    def sql(query, *, read=False, password=''):
        options = ['--env', 'PGCONNECT_TIMEOUT=4']
        hostname, user = '127.0.0.1', 'cloud_admin'
        if read:
            hostname, user = host, 'oasis_reader'
            options += ['--env', 'PGPASSWORD=' + password, '--env', 'PGSSLMODE=verify-full',
                        '--env', 'PGSSLROOTCERT=/owned/ca.pem']
        return docker('exec', *options, pg, '/usr/local/bin/psql', '-qAt', '-v', 'ON_ERROR_STOP=1',
                      '-v', 'VERBOSITY=verbose', '-h', hostname, '-p', '55433', '-U', user, '-d', 'postgres',
                      '-c', query, check=False, timeout=20)

    deadline = time.monotonic() + 90
    while True:
        ready = sql("SELECT current_setting('neon.timeline_id');")
        if ready.returncode == 0:
            if ready.stdout.strip() != timeline:
                raise RuntimeError('Native Neon compute attached to the wrong timeline.')
            break
        if time.monotonic() >= deadline:
            logs = docker('logs', '--tail', '14', pg, check=False)
            raise RuntimeError('The Neon compute did not attach to its native timeline.\n' +
                               (logs.stderr + logs.stdout)[-2800:])
        time.sleep(2)

    reader, owner = secrets.token_hex(32), str(uuid4())
    print('::add-mask::' + reader, flush=True)
    ids = [str(uuid4()) for _ in range(3)]
    statements = [
        'CREATE TABLE public.oasis_holons (id uuid PRIMARY KEY, parent_holon_id uuid, holon_type int NOT NULL DEFAULT 0, '
        'is_deleted boolean NOT NULL DEFAULT false, created_date timestamptz NOT NULL DEFAULT now(), '
        'modified_date timestamptz NOT NULL DEFAULT now(), data_json text NOT NULL);',
        'CREATE TABLE public.outside_holons (id uuid PRIMARY KEY);',
        "CREATE ROLE oasis_reader LOGIN PASSWORD '" + reader + "';",
        'REVOKE CREATE ON SCHEMA public FROM PUBLIC;',
        'GRANT USAGE ON SCHEMA public TO oasis_reader;',
        'GRANT SELECT ON public.oasis_holons TO oasis_reader;',
        f"INSERT INTO public.outside_holons VALUES ('{ids[0]}');",
    ]
    for index, identifier in enumerate(ids):
        record = json.dumps({'Id': identifier, 'CreatedByAvatarId': owner,
                             'Name': f'Neon teaching holon {index}', 'IsPublic': True,
                             'IsDeleted': False, 'MetaData': {'DemoSource': 'Owned Neon'}})
        statements.append(f"INSERT INTO public.oasis_holons (id,data_json) VALUES ('{identifier}','{record}');")
    seeded = sql(' '.join(statements))
    if seeded.returncode:
        raise RuntimeError('Native Neon catalogue provisioning failed: ' + seeded.stderr.replace(reader, '[redacted]')[:500])
    select = "SELECT id FROM public.oasis_holons WHERE data_json::jsonb->>'IsPublic'='true' ORDER BY id;"
    observed = sql(select, read=True, password=reader)
    if observed.returncode or observed.stdout.splitlines() != sorted(ids):
        raise RuntimeError('Neon verify-full reader did not get the exact native table.')
    activation = sql(
        f"SELECT current_setting('neon.timeline_id', true) = '{timeline}' "
        "AND has_table_privilege(current_user, 'public.oasis_holons', 'SELECT') "
        "AND NOT has_table_privilege(current_user, 'public.oasis_holons', 'INSERT,UPDATE,DELETE,TRUNCATE');",
        read=True, password=reader)
    if activation.returncode or activation.stdout.strip() != 't':
        raise RuntimeError('The Neon reader cannot independently attest the expected timeline and read-only grant.')
    for text in ('SELECT id FROM public.outside_holons;', f"DELETE FROM public.oasis_holons WHERE id='{ids[0]}';"):
        denied = sql(text, read=True, password=reader)
        if denied.returncode == 0 or '42501' not in denied.stderr:
            raise RuntimeError('Native Neon did not reject the restricted reader operation.')
    after = sql(select, read=True, password=reader)
    if after.returncode or after.stdout.splitlines() != sorted(ids):
        raise RuntimeError('Native Neon table changed after a rejected write.')
    return {'ids': ids, 'reader': reader, 'timeline': timeline, 'ca': ca}


def seed_owned_ceramic(docker, network, marker, created, directory, source):
    from hashlib import file_digest
    import shutil
    import tarfile
    import urllib.request
    from urllib.parse import urlencode

    work = Path(directory) / 'ceramic'
    work.mkdir(mode=0o700)
    companion = source / 'Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.CeramicOASIS/StorageService'
    for file in ('package.json', 'package-lock.json', 'storage-service.mjs'):
        shutil.copy2(companion / file, work / file)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    records = [str(uuid4()) for _ in range(4)]
    owner = str(uuid4())
    data = [{'id': identifier, 'name': f'Ceramic teaching holon {index}',
             'holonType': 0, 'createdByAvatarId': owner, 'isPublic': index != 3}
            for index, identifier in enumerate(records)]
    (work / 'records.json').write_text(json.dumps(data))
    writer, reader = (secrets.token_hex(32) for _ in range(2))
    for token in (writer, reader):
        print('::add-mask::' + token, flush=True)
    env_file = work / 'ceramic.env'
    env_file.write_text('OASIS_CERAMIC_STORAGE_TOKEN=' + writer + '\n')
    env_file.chmod(0o600)

    engine = marker + '_ceramic_native'
    package = work / 'ceramic-one.tar.gz'
    release = ('https://github.com/ceramicnetwork/rust-ceramic/releases/download/v0.58.0/'
               'ceramic-one_x86_64-unknown-linux-gnu-ubuntu-24.04.bin.tar.gz')
    with urllib.request.urlopen(release, timeout=80) as reply, package.open('wb') as output:
        shutil.copyfileobj(reply, output)
    with package.open('rb') as packed:
        if file_digest(packed, 'sha256').hexdigest() != '6c9c4b1bc9b27301d1141fd4b1a68e57b5bd7325dd830732b39463457a1d6a24':
            raise RuntimeError('The Ceramic One binary archive differs from the reviewed upstream release.')
    binary = work / 'ceramic-one'
    with tarfile.open(package, 'r:gz') as packed:
        matches = [entry for entry in packed.getmembers() if entry.isfile() and Path(entry.name).name == 'ceramic-one']
        if len(matches) != 1:
            raise RuntimeError('The upstream Ceramic One archive lacked one reviewed binary.')
        with packed.extractfile(matches[0]) as entry, binary.open('wb') as output:
            shutil.copyfileobj(entry, output)
    binary.chmod(0o755)
    package.unlink()
    image = 'docker.io/library/ubuntu@sha256:168a88cc61bdd95c8f871e3903d4e0a525e340c2b28a70dadd6d1503ecc7c391'
    docker('create', '--name', engine, *labels, '--network', network, '--network-alias', 'ceramic-native',
           '--memory', '960m', '--cpus', '2', '--mount', f'type=bind,src={binary},dst=/owned/ceramic-one,readonly',
           '--entrypoint', '/owned/ceramic-one', image, 'daemon', '--network', 'in-memory',
           '--bind-address', '0.0.0.0:5101', '--store-dir', '/data', '--p2p-key-dir', '/data', timeout=180)
    created.append(('container', engine))
    docker('start', engine)

    node = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    runner = ['--user', f'{os.getuid()}:{os.getgid()}', '--workdir', '/fixture',
              '--mount', f'type=bind,src={work},dst=/fixture', '-e', 'HOME=/tmp']
    install = marker + '_ceramic_install'
    docker('create', '--name', install, *labels, *runner, '--network', 'bridge', node,
           'npm', 'ci', '--no-audit', '--no-fund', '--ignore-scripts', timeout=180)
    created.append(('container', install))
    docker('start', '-a', install, timeout=130)
    service = marker + '_ceramic_service'
    host = 'ceramic-owned'
    docker('create', '--name', service, *labels, *runner, '--network', network, '--network-alias', host,
           '--env-file', str(env_file), '--memory', '620m', '--cpus', '2', node, 'node',
           '/fixture/storage-service.mjs', '/fixture/state', '8931', 'http://ceramic-native:5101', timeout=180)
    created.append(('container', service))
    docker('start', service)
    env_file.unlink()

    def service_check(code, timeout=12):
        return docker('exec', service, 'node', '--input-type=module', '-e',
            "const auth={Authorization:'Bearer '+process.env.OASIS_CERAMIC_STORAGE_TOKEN};"
            "const endpoint='http://127.0.0.1:8931';" + code, check=False, timeout=timeout)

    def ready():
        deadline = time.monotonic() + 115
        while service_check("if(!(await fetch(endpoint+'/health',{headers:auth})).ok)process.exit(1);").returncode:
            if time.monotonic() >= deadline:
                logs = docker('logs', '--tail', '14', service, check=False)
                message = (logs.stdout + logs.stderr).replace(writer, '[redacted]')
                raise RuntimeError('The signed Ceramic stream did not reach native readiness.\n' + message[-2400:])
            time.sleep(2)

    ready()
    seeded = service_check(
        "const {readFileSync}=await import('node:fs');"
        "const rows=JSON.parse(readFileSync('/fixture/records.json'));"
        "for(const row of rows){"
        "const url=new URL('/kv',endpoint);url.searchParams.set('key','oasis-teaching/'+row.id);"
        "const r=await fetch(url,{method:'PUT',headers:auth,body:JSON.stringify(row)});"
        "if(!r.ok)throw new Error('Ceramic signed event failed: HTTP '+r.status);}", timeout=95)
    if seeded.returncode:
        raise RuntimeError('Failed to submit the exact Ceramic signed event catalogue. ' + seeded.stderr[-450:])
    state_path = work / 'state' / 'state.json'
    state_before = json.loads(state_path.read_text())
    if not state_before['document'].startswith('k') or not state_before['tip'].startswith('b'):
        raise RuntimeError('Ceramic did not produce a native stream and signed event tip.')
    docker('restart', '--time', '15', service, timeout=30)
    ready()
    state_after = json.loads(state_path.read_text())
    if (state_before['document'], state_before['tip']) != (state_after['document'], state_after['tip']):
        raise RuntimeError('Reopening Ceramic changed the persisted stream identity or tip.')

    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'

    def selection(identifier):
        return urlencode({'key': 'oasis-teaching/' + identifier})

    allowed = ''.join('  "' + selection(identifier) + '" 1;\n' for identifier in records[:3])
    config.write_text('map_hash_bucket_size 256;\nmap $args $oasis_ceramic_read {\n  default 0;\n' + allowed + '}\n'
        'server {\n  listen 8443 ssl;\n  server_name ceramic-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location = /kv {\n'
        '    if ($request_method != GET) { return 405; }\n'
        '    if ($http_authorization != "Bearer ' + reader + '") { return 401; }\n'
        '    if ($oasis_ceramic_read = 0) { return 403; }\n'
        '    proxy_set_header Authorization "Bearer ' + writer + '";\n'
        '    proxy_pass http://127.0.0.1:8931;\n'
        '  }\n  location / { return 404; }\n}\n')
    proxy = marker + '_ceramic_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', 'container:' + service,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', proxy))
    docker('start', proxy)
    state = json.loads(docker('inspect', service).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('The Ceramic storage service must stay on the isolated network.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(identifier, token=reader, method='GET'):
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '8', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                                 '--header', 'Authorization: Bearer ' + token, '--write-out', '\n%{http_code}',
                                 f'https://{host}:8443/kv?' + selection(identifier)],
                                text=True, capture_output=True, timeout=12)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    deadline = time.monotonic() + 25
    while True:
        status, _ = request(records[0])
        if status == 200:
            break
        if time.monotonic() >= deadline:
            detail = docker('logs', '--tail', '12', proxy, check=False)
            text = (detail.stdout + detail.stderr).replace(reader, '[redacted]').replace(writer, '[redacted]')
            raise RuntimeError(f'The owned Ceramic reader could not read the reopened stream (HTTP {status}). ' + text[-1150:])
        time.sleep(1)
    for row in data[:3]:
        status, body = request(row['id'])
        if status != 200 or json.loads(body) != row:
            raise RuntimeError('Ceramic did not recover the exact teaching record from native stream state.')
    if (request(records[0], 'invalid')[0] != 401 or request(records[0], method='DELETE')[0] != 405 or
            request(records[3])[0] != 403):
        raise RuntimeError('The owned Ceramic reader admitted a write or an outside-catalogue record.')
    return {'ids': records[:3], 'reader': reader, 'ca': ca}


def seed_owned_postgres_variant(sql, reader, password, provider):
    ids = [str(uuid4()) for _ in range(6)]
    owner = str(uuid4())
    rows = []
    for index, identifier in enumerate(ids[:5]):
        row = {'Id': identifier, 'CreatedByAvatarId': owner, 'Name': f'Owned {provider} record {index}',
               'IsPublic': index < 3 or index == 4, 'IsDeleted': index == 4, 'MetaData': {'DemoSource': f'Owned {provider}'}}
        rows.append(f"('{identifier}', {'true' if index == 4 else 'false'}, '{json.dumps(row)}')")
    change = ("CREATE TABLE public.oasis_holons (id uuid PRIMARY KEY, parent_holon_id uuid, "
              "holon_type int NOT NULL DEFAULT 0, is_deleted boolean NOT NULL DEFAULT false, "
              "created_date timestamptz NOT NULL DEFAULT now(), modified_date timestamptz NOT NULL DEFAULT now(), "
              "data_json text NOT NULL); CREATE TABLE public.oasis_owner_only (value text NOT NULL); "
              "INSERT INTO public.oasis_owner_only VALUES ('private'); "
              "INSERT INTO public.oasis_holons (id,is_deleted,data_json) VALUES " + ','.join(rows) + "; "
              f"CREATE ROLE oasis_reader LOGIN PASSWORD '{password}'; "
              "REVOKE CREATE ON SCHEMA public FROM PUBLIC; GRANT USAGE ON SCHEMA public TO oasis_reader; "
              "GRANT SELECT ON public.oasis_holons TO oasis_reader;")
    for index, statement in enumerate(change.split('; '), start=1):
        provisioned = sql(statement)
        if provisioned.returncode:
            codes = re.findall(r'(?m)^ERROR:[ ]+([0-9A-Z]{5}):', provisioned.stderr)
            raise RuntimeError(f'{provider} native sandbox provisioning statement {index} failed (SQLSTATE {codes}).')
    actual = reader("SELECT id FROM public.oasis_holons WHERE NOT is_deleted AND "
                    "data_json::jsonb->>'IsPublic' = 'true' ORDER BY id;")
    if actual.returncode or actual.stdout.splitlines() != sorted(ids[:3]):
        states = re.findall(r'(?m)^(?:ERROR|FATAL):[ ]+([0-9A-Z]{5}):', actual.stderr)
        raise RuntimeError(f'The {provider} read-only PostgreSQL session did not return the exact public catalogue '
                           f'(exit {actual.returncode}, SQLSTATE {states}, rows {len(actual.stdout.splitlines())}).')
    for forbidden in ('DELETE FROM public.oasis_holons;', 'SELECT value FROM public.oasis_owner_only;'):
        denied = reader(forbidden)
        if not denied.returncode or '42501' not in denied.stderr:
            raise RuntimeError(f'The independent {provider} session did not enforce read-only and table isolation.')
    verified = sql('SELECT count(*) FROM public.oasis_holons;')
    if verified.returncode or verified.stdout.strip() != '5':
        raise RuntimeError(f'The {provider} owner could not independently verify unchanged native records.')
    return {'ids': ids[:3], 'password': password}


def seed_owned_polybase(docker, network, marker, created, directory, source):
    import shutil
    import urllib.error
    import urllib.request
    from urllib.parse import quote

    work = Path(directory) / 'polybase'
    work.mkdir(mode=0o700)
    shutil.copyfile(source / 'Scripts/TestHosts/Fixtures/PolybaseSandbox/Dockerfile', work / 'Dockerfile')
    tag = marker.lower().replace('_', '-') + '-polybase'
    builder = tag + '-builder'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    docker('buildx', 'create', '--name', builder, '--driver', 'docker-container')
    try:
        docker('buildx', 'build', '--builder', builder, '--load', '--tag', tag, *labels, str(work), timeout=1500)
        created.append(('image', tag))
    finally:
        docker('buildx', 'rm', builder, timeout=75)
    engine = marker + '_polybase_node'
    docker('create', '--name', engine, *labels, '--network', network, '--network-alias', 'polybase-node',
           tag, '--rpc-laddr=0.0.0.0:18084', '--root-dir=/tmp/oasis-fixture')
    created.append(('container', engine))
    docker('start', engine)
    observed = json.loads(docker('inspect', engine).stdout)[0]
    native_ip = observed['NetworkSettings']['Networks'][network]['IPAddress']
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def native(route, args=None, expected=200):
        headers = {'Content-Type': 'application/json'} if args is not None else {}
        data = json.dumps({'args': args}).encode() if args is not None else None
        request = urllib.request.Request(f'http://{native_ip}:18084' + route, data=data, headers=headers)
        try:
            with opener.open(request, timeout=8) as response:
                if response.status != expected and not (args is not None and response.status == 201):
                    raise RuntimeError(f'Unexpected native Polybase status {response.status}.')
                return json.load(response)
        except urllib.error.HTTPError as error:
            if error.code != expected:
                raise RuntimeError(f'Unexpected native Polybase status {error.code}.') from None
            return None

    expiry = time.monotonic() + 60
    while True:
        try:
            with opener.open(f'http://{native_ip}:18084/v0/health', timeout=5) as reply:
                if reply.status == 200:
                    break
        except (urllib.error.URLError, ConnectionError, TimeoutError):
            pass
        if time.monotonic() > expiry:
            raise RuntimeError('The official Polybase node did not expose its native v0 service.')
        time.sleep(.5)
    collection = 'oasis-sandbox/OASISHolons'
    route = '/v0/collections/' + quote(collection, safe='') + '/records'
    schema = """@public
collection OASISHolons {
    id: string;
    payload: string;
    constructor (id: string, payload: string) {
        this.id = id;
        this.payload = payload;
    }
}
"""
    native('/v0/collections/Collection/records', [collection, schema])
    ids = [str(uuid4()) for _ in range(5)]
    owner = str(uuid4())
    rows = {}
    for index, identifier in enumerate(ids[:4]):
        payload = {'id': identifier, 'name': f'Owned Polybase record {index}', 'createdByAvatarId': owner,
                   'isPublic': index < 3, 'holonType': 0}
        serialized = json.dumps(payload, separators=(',', ':'))
        native(route, [identifier, serialized])
        readback = native(route + '/' + identifier)
        if readback['data']['id'] != identifier or json.loads(readback['data']['payload']) != payload:
            raise RuntimeError('The Polybase node did not return the exact native record.')
        rows[identifier] = readback['data']
    native(route + '/' + ids[4], expected=404)

    host = 'polybase-owned'
    tls, ca = owned_fixture_tls(work, host)
    reader = secrets.token_hex(32)
    allowed = ''.join(f'  "{route}/{identifier}" 1;\n' for identifier in ids[:3])
    config = tls / 'owned.conf'
    config.write_text('map_hash_bucket_size 256;\nmap $request_uri $oasis_polybase_read {\n  default 0;\n' + allowed + '}\n'
        'server {\n  listen 8443 ssl;\n  server_name polybase-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location / {\n'
        '    if ($request_method != GET) { return 405; }\n'
        '    if ($http_authorization != "Bearer ' + reader + '") { return 401; }\n'
        '    if ($oasis_polybase_read = 0) { return 403; }\n'
        '    proxy_set_header Authorization "";\n'
        '    proxy_pass http://polybase-node:18084;\n'
        '  }\n}\n')
    proxy = marker + '_polybase_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', network, '--network-alias', host,
           '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx)
    created.append(('container', proxy))
    docker('start', proxy)
    state = json.loads(docker('inspect', proxy).stdout)[0]
    proxy_ip = state['NetworkSettings']['Networks'][network]['IPAddress']

    def restricted(identifier, token=reader, method='GET'):
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '8', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{proxy_ip}', '--cacert', str(ca), '--request', method,
                                 '--header', 'Authorization: Bearer ' + token, '--write-out', '\n%{http_code}',
                                 f'https://{host}:8443' + route + '/' + identifier], capture_output=True, text=True)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    expiry = time.monotonic() + 25
    while restricted(ids[0])[0] is None:
        if time.monotonic() > expiry:
            raise RuntimeError('The owned Polybase TLS reader did not start.')
        time.sleep(.2)
    for identifier in ids[:3]:
        status, encoded = restricted(identifier)
        if status != 200 or json.loads(encoded)['data'] != rows[identifier]:
            raise RuntimeError('The restricted Polybase gateway did not serve the exact native record.')
    if (restricted(ids[3])[0] != 403 or restricted(ids[4])[0] != 403 or
            restricted(ids[0], 'invalid')[0] != 401 or restricted(ids[0], method='POST')[0] != 405):
        raise RuntimeError('The Polybase local TLS gateway did not enforce the reader scope.')
    return {'ids': ids[:3], 'reader': reader, 'ca': ca}


def seed_owned_web3core(docker, network, marker, created, directory, source):
    import shutil
    import urllib.error
    import urllib.request

    work = Path(directory) / 'web3core'
    work.mkdir(mode=0o700)
    runtime = source / 'Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS'
    for file in ('package.json', 'package-lock.json', 'hardhat.config.cjs'):
        shutil.copyfile(runtime / file, work / file)
    shutil.copytree(runtime / 'Contracts', work / 'Contracts')
    shutil.copyfile(source / 'Scripts/TestHosts/Fixtures/Web3CoreSandbox/run.cjs', work / 'run.cjs')
    fixture_ids = [str(uuid4()) for _ in range(4)]
    owner = str(uuid4())
    records = [{'id': identifier, 'name': f'Owned Web3Core record {index}', 'createdByAvatarId': owner,
                'isPublic': index < 3, 'holonType': 0} for index, identifier in enumerate(fixture_ids)]
    (work / 'records.json').write_text(json.dumps({'records': records}))
    image = 'node:22-bookworm@sha256:01b8b70140312dbece7b4b0a802eee55558165fbc2086ca3fd4dce66a5401c38'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    mount = ['--mount', f'type=bind,src={work},dst=/owned', '--workdir', '/owned',
             '--user', f'{os.getuid()}:{os.getgid()}']
    npm = marker + '_web3core_npm'
    docker('create', '--name', npm, *labels, '--network', 'bridge', *mount, '--env', 'npm_config_cache=/owned/npm-cache',
           image, 'npm', 'ci', '--no-audit', '--no-fund')
    created.append(('container', npm))
    docker('start', '-a', npm, timeout=210)
    chain = marker + '_web3core_chain'
    docker('create', '--name', chain, *labels, '--network', network, '--network-alias', 'web3core-owned', *mount,
           '--env', 'HOME=/owned', '--env', 'XDG_CONFIG_HOME=/owned/config', image, 'node', '/owned/run.cjs')
    created.append(('container', chain))
    docker('start', chain)
    ready = work / 'ready.json'
    expiry = time.monotonic() + 60
    while not ready.exists():
        if time.monotonic() >= expiry or docker('inspect', '--format', '{{.State.Running}}', chain).stdout.strip() != 'true':
            logs = docker('logs', '--tail', '8', chain, check=False)
            detail = [line for line in (logs.stdout + '\n' + logs.stderr).splitlines()
                      if not re.search(r'(?i)private.?key|token|secret|password|0x[0-9a-f]{64}', line)]
            raise RuntimeError('The native Web3Core fixture did not become ready. ' + ' '.join(detail)[-500:])
        time.sleep(.25)
    info = json.loads(ready.read_text())
    address, digest, calls = info['address'], info['hash'], info['selectors']
    if not re.fullmatch(r'0x[0-9a-f]{40}', address) or not re.fullmatch(r'[0-9a-f]{64}', digest) or len(calls) != 3:
        raise RuntimeError('The owned native Web3Core fixture receipt is incomplete.')
    state = json.loads(docker('inspect', chain).stdout)[0]
    host_ip = state['NetworkSettings']['Networks'][network]['IPAddress']
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def query(method, parameters, *, expected=200):
        request = urllib.request.Request(f'http://{host_ip}:8545/',
            data=json.dumps({'jsonrpc': '2.0', 'id': 1, 'method': method, 'params': parameters}).encode(),
            headers={'Content-Type': 'application/json'})
        try:
            with opener.open(request, timeout=8) as reply:
                if expected != reply.status:
                    raise RuntimeError('The owned read-only Web3Core gateway accepted a forbidden route.')
                return json.load(reply)['result']
        except urllib.error.HTTPError as error:
            if error.code != expected:
                raise RuntimeError(f'The owned Web3Core gateway returned unexpected HTTP {error.code}.') from None
            return None

    if query('eth_chainId', []) != '0x539':
        raise RuntimeError('The exact owned Web3Core chain was not selected.')
    for call in calls:
        result = query('eth_call', [{'to': address, 'data': call}, 'latest'])
        if not isinstance(result, str) or len(result) <= 130:
            raise RuntimeError('The owned Web3Core contract did not return a native ABI record.')
    private_call = calls[0][:10] + fixture_ids[3].replace('-', '').rjust(64, '0')
    query('eth_call', [{'to': address, 'data': private_call}, 'latest'], expected=403)
    query('eth_sendRawTransaction', ['0x'], expected=403)
    return {'ids': fixture_ids[:3], 'address': address, 'digest': digest}


def seed_owned_onion(docker, network, marker, created, directory, source):
    import base64
    import hashlib
    import hmac
    import shutil
    from urllib.parse import quote

    work = Path(directory) / 'onion'
    work.mkdir(mode=0o700)
    checkout = source / 'Providers/Other/NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS/StorageService'
    for file in ('package.json', 'package-lock.json', 'storage-service.mjs'):
        shutil.copyfile(checkout / file, work / file)
    fixture = source / 'Providers/Other/TestProjects/NextGenSoftware.OASIS.API.Providers.OnionOASIS.IntegrationTests/Fixture'
    tor_script = (fixture / 'start-loopback-tor-network.sh').read_text()
    if tor_script.count('echo "SocksPort 127.0.0.1:$socks_port"') != 1:
        raise RuntimeError('The private Tor fixture no longer has the expected SOCKS listener.')
    (work / 'start-tor.sh').write_text(tor_script.replace('echo "SocksPort 127.0.0.1:$socks_port"',
                                                       'echo "SocksPort 0.0.0.0:$socks_port"'))
    shutil.copyfile(source / 'Scripts/TestHosts/Fixtures/OnionSandbox/seed-and-serve.mjs', work / 'seed-and-serve.mjs')
    (work / 'Dockerfile').write_text("""FROM node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b
RUN apt-get update && apt-get install -y --no-install-recommends tor curl && rm -rf /var/lib/apt/lists/*
WORKDIR /opt/onion
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund && npm cache clean --force
COPY storage-service.mjs start-tor.sh seed-and-serve.mjs ./
""")
    image = marker.lower().replace('_', '-') + '-onion-fixture'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    docker('build', '--tag', image, *labels, str(work), timeout=420)
    created.append(('image', image))
    ids = [str(uuid4()) for _ in range(4)]
    key = secrets.token_bytes(32)
    index = hmac.digest(key, b'OASIS private storage index v1', hashlib.sha256)
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)
    (work / 'records.json').write_text(json.dumps({'ids': ids, 'owner': str(uuid4())}))
    launch = """set -e
node /opt/onion/storage-service.mjs /owned/data 9081 &
node /opt/onion/seed-and-serve.mjs &
bash /opt/onion/start-tor.sh /owned 19050 teaching=9080
wait -n
"""
    runtime = marker + '_onion'
    docker('create', '--name', runtime, *labels, '--network', network, '--network-alias', 'onion-owned',
           '--user', f'{os.getuid()}:{os.getgid()}', '--env', 'HOME=/owned',
           '--mount', f'type=bind,src={work},dst=/owned', '--env', f'OASIS_ORBITDB_STORAGE_TOKEN={writer}',
           '--env', f'OASIS_ONION_READER={reader}', '--env', f'OASIS_ONION_KEY={base64.b64encode(key).decode()}',
           '--entrypoint', '/bin/bash', image, '-c', launch)
    created.append(('container', runtime))
    docker('start', runtime)
    ready = work / 'tor' / 'teaching.onion'
    expiry = time.monotonic() + 340
    while not ready.exists():
        if time.monotonic() >= expiry or docker('inspect', '--format', '{{.State.Running}}', runtime).stdout.strip() != 'true':
            raise RuntimeError('The isolated native Tor network did not serve its onion catalogue.')
        time.sleep(2)
    endpoint = 'http://' + ready.read_text().strip()
    if not re.fullmatch(r'http://[a-z2-7]{56}\.onion', endpoint):
        raise RuntimeError('The isolated Tor fixture returned an invalid v3 onion origin.')

    def probe(identifier, token=reader, method='GET'):
        hashed = hmac.digest(index, ('oasis-teaching/' + identifier).encode(), hashlib.sha256).hex()
        encoded = quote('oasis/private/v1/' + hashed, safe='')
        result = docker('exec', runtime, 'curl', '--silent', '--show-error', '--max-time', '25',
                        '--socks5-hostname', '127.0.0.1:19050', '--request', method,
                        '--header', 'Authorization: Bearer ' + token, '--write-out', '\n%{http_code}',
                        endpoint + '/kv?key=' + encoded, timeout=30)
        body, _, status = result.stdout.rpartition('\n')
        return int(status), body

    for identifier in ids[:3]:
        status, body = probe(identifier)
        if status != 200 or not body.startswith('oasis-aes256gcm-gzip-v2:') or identifier in body:
            raise RuntimeError('The verified native Tor route did not return the exact encrypted teaching record.')
    if (probe(ids[3])[0] != 403 or probe(ids[0], 'invalid')[0] != 401
            or probe(ids[0], method='DELETE')[0] != 405):
        raise RuntimeError('The onion gateway did not enforce the reader restrictions.')
    return {'ids': ids[:3], 'origin': endpoint, 'token': reader, 'key': base64.b64encode(key).decode()}


def seed_owned_fly_postgres(docker, network, marker, created, directory):
    host = 'fly-postgres-owned'
    work = Path(directory) / 'fly-postgres'
    work.mkdir()
    tls, ca = owned_fixture_tls(work, host)
    info = json.loads(docker('network', 'inspect', network).stdout)[0]
    subnet = ipaddress.IPv4Network(info['IPAM']['Config'][0]['Subnet'])
    start = work / 'init-postgres.sh'
    start.write_text(f"""#!/bin/bash
set -euo pipefail
test -x /usr/lib/postgresql/17/bin/repmgr || command -v repmgr >/dev/null
install -d -m 0700 -o postgres -g postgres /var/lib/oasis-fly
install -m 0600 -o postgres -g postgres /owned/tls/server.key /var/lib/oasis-fly/server.key
install -m 0644 -o postgres -g postgres /owned/tls/server.pem /var/lib/oasis-fly/server.crt
runuser -u postgres -- initdb -D /var/lib/oasis-fly/data --auth-local=peer --auth-host=scram-sha-256
printf '%s\n' 'hostssl oasis_fly oasis_reader {subnet} scram-sha-256' >> /var/lib/oasis-fly/data/pg_hba.conf
exec runuser -u postgres -- postgres -D /var/lib/oasis-fly/data -c listen_addresses=0.0.0.0 \\
    -c ssl=on -c ssl_cert_file=/var/lib/oasis-fly/server.crt -c ssl_key_file=/var/lib/oasis-fly/server.key
""")
    name = marker + '_fly_postgres'
    image = 'docker.io/flyio/postgres-flex@sha256:864a803e5717c2968424d44c658707870528dba6a41fe92a3cf8585899a68931'
    docker('create', '--name', name, '--label', 'owner=sandy-gpt', '--label', 'oasis.startup.owner=' + marker,
           '--network', network, '--network-alias', host, '--memory', '3g', '--cpus', '2',
           '--mount', f'type=bind,src={work},dst=/owned,readonly',
           '--entrypoint', '/bin/bash', image, '/owned/init-postgres.sh')
    created.append(('container', name))
    docker('start', name)
    package = json.loads(docker('inspect', name).stdout)[0]['Config']['Labels']
    if package.get('fly.pg-manager') != 'repmgr' or package.get('fly.pg-version') != '17.7':
        raise RuntimeError('The native engine did not match Fly.io Postgres Flex 17.7.')
    expiry = time.monotonic() + 60
    while docker('exec', name, 'pg_isready', '-h', '127.0.0.1', '-U', 'postgres',
                 check=False, timeout=5).returncode:
        if time.monotonic() >= expiry:
            raise RuntimeError('The official Fly.io Postgres package did not start.')
        time.sleep(1)
    docker('exec', '-u', 'postgres', name, 'createdb', 'oasis_fly')
    password = secrets.token_hex(32)

    def admin(statement):
        return docker('exec', '-u', 'postgres', name, 'psql', '-d', 'oasis_fly', '-qAt', '-v', 'ON_ERROR_STOP=1',
                      '-v', 'VERBOSITY=verbose', '-c', statement, check=False, timeout=12)

    def reader(statement):
        return docker('exec', '-e', f'PGPASSWORD={password}', '-e', 'PGSSLMODE=verify-full',
            '-e', 'PGSSLROOTCERT=/owned/fixture-ca.pem', name, 'psql', '-h', host, '-U', 'oasis_reader',
            '-d', 'oasis_fly', '-qAt', '-v', 'ON_ERROR_STOP=1', '-v', 'VERBOSITY=verbose',
            '-c', statement, check=False, timeout=12)

    result = seed_owned_postgres_variant(admin, reader, password, 'Fly.io Postgres')
    verified_tls = reader('SELECT ssl FROM pg_stat_ssl WHERE pid=pg_backend_pid();')
    if verified_tls.returncode or verified_tls.stdout.strip() != 't':
        raise RuntimeError('The Fly.io reader did not establish verified TLS.')
    return {**result, 'ca': ca}


def seed_owned_nile(docker, network, marker, created):
    name = marker + '_nile_native'
    image = 'ghcr.io/niledatabase/testingcontainer@sha256:83735c90f37032128f7377cdf2e6b1e39c29bd1ef7636dc9ef98a8768a735f01'
    admin = '00000000-0000-0000-0000-000000000000'
    password = secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'owner=sandy-gpt', '--label', 'oasis.startup.owner=' + marker,
           '--network', network, '--network-alias', 'nile-owned', '--memory', '3g', '--cpus', '2', image)
    created.append(('container', name))
    docker('start', name)

    def sql(statement, user=admin, secret='password'):
        return docker('exec', '-e', f'PGPASSWORD={secret}', '-e', 'PGCONNECT_TIMEOUT=3', name,
            'psql', '-h', '127.0.0.1', '-U', user, '-d', 'test', '-qAt', '-v', 'ON_ERROR_STOP=1',
            '-v', 'VERBOSITY=verbose', '-c', statement, check=False, timeout=12)

    timeout = time.monotonic() + 90
    while sql("SELECT to_regclass('tenants') IS NOT NULL").stdout.strip() != 't':
        if time.monotonic() >= timeout:
            raise RuntimeError('The official local Nile engine did not expose its native tenant relation.')
        time.sleep(1)
    reader = lambda query: sql(query, 'oasis_reader', password)
    return seed_owned_postgres_variant(sql, reader, password, 'Nile')


def seed_owned_fauna(docker, network, marker, created, directory):
    import urllib.error
    import urllib.request

    work = Path(directory) / 'fauna'
    work.mkdir()
    image = 'docker.io/fauna/faunadb@sha256:9de237ee088382be20fe9a740f447ddae4632fb5c5b031035d923b14b11a31c3'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    engine = marker + '_fauna_engine'
    docker('create', '--name', engine, *labels, '--network', network, '--network-alias', 'fauna-engine',
           '--memory', '6g', image)
    created.append(('container', engine))
    docker('start', engine)
    state = json.loads(docker('inspect', engine).stdout)[0]
    address = state['NetworkSettings']['Networks'][network]['IPAddress']
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def query(secret, expression):
        request = urllib.request.Request(f'http://{address}:8443/query/1',
            data=json.dumps({'query': expression}).encode(),
            headers={'Authorization': 'Bearer ' + secret, 'Content-Type': 'application/json', 'X-Format': 'simple'})
        try:
            with opener.open(request, timeout=8) as reply:
                return reply.status, json.load(reply).get('data')
        except urllib.error.HTTPError as error:
            try:
                cause = json.load(error).get('error', {}).get('code')
            except (ValueError, AttributeError):
                cause = None
            return error.code, cause

    expiry = time.monotonic() + 90
    while True:
        try:
            if query('secret', '1 + 1') == (200, 2):
                break
        except (urllib.error.URLError, TimeoutError, ConnectionError):
            pass
        if time.monotonic() >= expiry:
            raise RuntimeError('The official local Fauna FQL v10 engine did not become ready.')
        time.sleep(1)

    database = json.dumps(marker + '_teaching')
    if query('secret', 'Database.create({name:' + database + '})')[0] != 200:
        raise RuntimeError('Fauna could not create the isolated teaching database.')
    status, admin = query('secret', 'Key.create({role:"admin",database:' + database + '}).secret')
    if status != 200 or not isinstance(admin, str):
        raise RuntimeError('Fauna did not provision the owned database key.')
    for collection in ('oasis_holons', 'owner_private'):
        if query(admin, 'Collection.create({name:' + json.dumps(collection) + '})')[0] != 200:
            raise RuntimeError('Fauna did not create the native teaching and private collections.')
    role = ('Role.create({name:"oasis_reader",privileges:[{resource:"oasis_holons",'
            'actions:{read:"(doc) => doc.is_public == true"}}]})')
    if query(admin, role)[0] != 200:
        raise RuntimeError('Fauna did not provision the public-document read predicate.')
    status, reader = query(admin, 'Key.create({role:"oasis_reader"}).secret')
    if status != 200 or not isinstance(reader, str) or reader == admin:
        raise RuntimeError('Fauna did not issue a separate read-only role key.')

    ids = [str(uuid4()) for _ in range(6)]
    owner = str(uuid4())
    records = [{'id': identifier, 'name': f'Fauna teaching holon {index}', 'holonType': 0,
                'createdByAvatarId': owner, 'isPublic': index != 3}
               for index, identifier in enumerate(ids[:5])]
    payloads = [json.dumps(record, separators=(',', ':')) for record in records]
    for index, payload in enumerate(payloads):
        fields = {'id_field': ids[index], 'data_json': payload, 'is_public': index != 3, 'is_deleted': index == 4}
        if query(admin, 'oasis_holons.create(' + json.dumps(fields) + ')')[0] != 200:
            raise RuntimeError('Fauna did not save the exact teaching data natively.')
    if query(admin, 'owner_private.create({name:"outside"})')[0] != 200:
        raise RuntimeError('Fauna did not seed the separate private collection.')

    def lookup(identifier):
        return ('oasis_holons.where(.id_field == ' + json.dumps(identifier) +
                ' && .is_deleted == false).first()?.data_json')

    if any(query(reader, lookup(identifier)) != (200, payload)
           for identifier, payload in zip(ids[:3], payloads[:3])):
        raise RuntimeError('The Fauna role could not read each exact teaching payload.')
    for identifier in ids[3:]:
        status, data = query(reader, lookup(identifier))
        if (status, data) not in ((200, None), (403, 'permission_denied'), (403, None)):
            raise RuntimeError('The Fauna role exposed a private, deleted or absent identity.')
    write = query(reader, 'oasis_holons.create({id_field:"forbidden"})')
    outside = query(reader, 'owner_private.all().first()')
    if (write not in ((403, None), (403, 'permission_denied'), (400, 'permission_denied')) or
            outside not in ((403, None), (403, 'permission_denied'), (400, 'permission_denied'), (200, None)) or
            query(admin, lookup(ids[3])) != (200, payloads[3]) or
            query(admin, 'owner_private.all().first()?.name') != (200, 'outside')):
        raise RuntimeError(f'Fauna did not enforce native read and write scope (write HTTP {write[0]}, outside HTTP {outside[0]}).')

    host = 'fauna-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    config.write_text('server {\n  listen 8443 ssl;\n  server_name fauna-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location = /query/1 {\n'
        '    if ($request_method != POST) { return 405; }\n'
        '    client_max_body_size 8k;\n'
        '    proxy_pass http://fauna-engine:8443;\n'
        '  }\n  location / { return 404; }\n}\n')
    proxy = marker + '_fauna_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', network, '--network-alias', host,
           '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx)
    created.append(('container', proxy))
    docker('start', proxy)
    return {'ids': ids[:3], 'reader': reader, 'ca': ca}


def seed_owned_netlify_blobs(docker, network, marker, created, directory, source):
    work = Path(directory) / 'netlify-blobs'
    work.mkdir()
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    runner = ['--mount', f'type=bind,src={work},dst=/owned', '--workdir', '/owned',
              '--user', f'{os.getuid()}:{os.getgid()}']
    image = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    (work / 'package.json').write_text(json.dumps({'private': True, 'type': 'module',
        'dependencies': {'@netlify/blobs': '11.1.12'}}))
    wrapper = (source / 'Scripts/TestHosts/netlify_native_server.mjs').read_text()
    wrapper = wrapper.replace('new BlobsServer({ directory:', 'new BlobsServer({ port: 7687, directory:')
    (work / 'server.mjs').write_text(wrapper)
    installer = marker + '_netlify_install'
    docker('create', '--name', installer, *labels, *runner, '--network', 'bridge',
           '--env', 'npm_config_cache=/owned/npm-cache', image, 'npm', 'install', '--ignore-scripts', '--no-audit', '--no-fund')
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=180)
    locked = json.loads((work / 'package-lock.json').read_text())['packages']['node_modules/@netlify/blobs']
    if (locked.get('version'), locked.get('integrity')) != ('11.1.12',
            'sha512-ZWz93bFnawIlMgFE4+nid/NnNTB6/dYCgh6MIWZYjVU4+Em8UdLr30q5qpTWCeWNvueUGYk0gevGNhM1QSAvFQ=='):
        raise RuntimeError('The official Netlify Blobs runtime did not match its reviewed package pin.')
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)
    ids = [str(uuid4()) for _ in range(5)]
    owner = str(uuid4())
    records = [{'id': identifier, 'name': f'Netlify Blobs teaching holon {index}',
                'holonType': 0, 'createdByAvatarId': owner, 'isPublic': index < 3}
               for index, identifier in enumerate(ids[:4])]
    prefix = '/oasis-sandbox/site%3Aoasis/oasis-teaching/'
    (work / 'records.json').write_text(json.dumps(records))
    (work / 'seed.mjs').write_text("""import {readFile} from 'node:fs/promises';
const records = JSON.parse(await readFile('/owned/records.json'));
const prefix = 'http://127.0.0.1:7687/oasis-sandbox/site%3Aoasis/oasis-teaching/';
const headers = {authorization: 'Bearer ' + process.env.OASIS_NETLIFY_NATIVE_TOKEN,
                 'content-type': 'application/octet-stream'};
for (const record of records) {
  const encoded = JSON.stringify(record);
  const written = await fetch(prefix + record.id, {method:'PUT', headers, body:encoded});
  if (!written.ok) throw Error('Netlify native PUT returned ' + written.status);
  const read = await fetch(prefix + record.id, {headers});
  if (!read.ok || await read.text() !== encoded) throw Error('Netlify did not return the exact native bytes');
}
""")
    runtime = marker + '_netlify_runtime'
    host = 'netlify-owned'
    docker('create', '--name', runtime, *labels, *runner, '--network', network, '--network-alias', host,
           '--env', 'OASIS_NETLIFY_OWNED=/owned', '--env', f'OASIS_NETLIFY_NATIVE_TOKEN={writer}',
           image, 'node', '/owned/server.mjs')
    created.append(('container', runtime))
    docker('start', runtime)
    expiry = time.monotonic() + 30
    while not (work / 'server-ready.json').exists():
        if time.monotonic() > expiry:
            raise RuntimeError('The official Netlify Blobs server did not start.')
        time.sleep(.2)
    docker('exec', runtime, 'node', '/owned/seed.mjs')
    tls, ca = owned_fixture_tls(work, host)
    allowed = ''.join(f'  "{prefix}{identifier}" 1;\n' for identifier in ids[:3])
    config = tls / 'owned.conf'
    config.write_text('map_hash_bucket_size 256;\nmap $request_uri $oasis_netlify_read {\n  default 0;\n' + allowed + '}\n'
        'server {\n  listen 8443 ssl;\n  server_name netlify-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location / {\n'
        '    if ($request_method != GET) { return 405; }\n'
        '    if ($http_authorization != "Bearer ' + reader + '") { return 401; }\n'
        '    if ($oasis_netlify_read = 0) { return 403; }\n'
        '    proxy_set_header Authorization "Bearer ' + writer + '";\n'
        '    proxy_pass http://127.0.0.1:7687;\n'
        '  }\n}\n')
    proxy = marker + '_netlify_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', f'container:{runtime}',
           '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx)
    created.append(('container', proxy))
    docker('start', proxy)
    state = json.loads(docker('inspect', runtime).stdout)[0]
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(identifier, token=reader, method='GET'):
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '8', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                                 '--header', 'Authorization: Bearer ' + token, '--write-out', '\n%{http_code}',
                                 f'https://{host}:8443' + prefix + identifier], capture_output=True, text=True)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    expiry = time.monotonic() + 30
    while request(ids[0])[0] is None:
        if time.monotonic() > expiry:
            diagnostics = docker('logs', '--tail', '12', proxy, check=False)
            log = (diagnostics.stdout + diagnostics.stderr).replace(reader, '[redacted]').replace(writer, '[redacted]')
            raise RuntimeError('The dedicated Netlify TLS reader did not start. ' + log[-1000:])
        time.sleep(.2)
    for record in records[:3]:
        status, body = request(record['id'])
        if status != 200 or json.loads(body) != record:
            raise RuntimeError('The restricted Netlify reader did not recover the exact native teaching bytes.')
    if (request(ids[0], 'invalid')[0] != 401 or request(ids[0], method='DELETE')[0] != 405
            or request(ids[3])[0] != 403 or request(ids[4])[0] != 403):
        raise RuntimeError('The Netlify reader did not enforce its exact public scope.')
    return {'ids': ids[:3], 'reader': reader, 'ca': ca}


def seed_owned_fastly(docker, network, marker, created, directory, source):
    from hashlib import file_digest
    import shutil
    import tarfile
    import urllib.error
    import urllib.request
    from urllib.parse import urlencode

    work = Path(directory) / 'fastly'
    work.mkdir(mode=0o700)
    compute = source / 'Providers/Storage/NextGenSoftware.OASIS.API.Providers.FastlyOASIS/ComputeService'
    program = work / 'compute'
    program.mkdir()
    for file in ('package.json', 'package-lock.json', 'fastly.toml'):
        shutil.copy2(compute / file, program / file)
    shutil.copytree(compute / 'src', program / 'src')
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    node = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    compile_guest = marker + '_fastly_compile'
    docker('create', '--name', compile_guest, *labels, '--network', 'bridge',
           '--user', f'{os.getuid()}:{os.getgid()}', '--workdir', '/compute', '-e', 'HOME=/tmp',
           '--mount', f'type=bind,src={program},dst=/compute',
           node, 'sh', '-ec', 'npm ci --no-audit --no-fund && npm run build', timeout=180)
    created.append(('container', compile_guest))
    docker('start', '-a', compile_guest, timeout=220)

    native = work / 'runtime'
    native.mkdir()
    release = 'https://github.com/fastly/Viceroy/releases/download/v0.22.0/viceroy_v0.22.0_linux-amd64.tar.gz'
    archive = work / 'viceroy.tar.gz'
    with urllib.request.urlopen(release, timeout=70) as reply, archive.open('wb') as output:
        shutil.copyfileobj(reply, output)
    with archive.open('rb') as packed:
        if file_digest(packed, 'sha256').hexdigest() != '03f66f27275e8adc0c1857c4f571bd6f5ae997e38cc43760b19c6840a92b298d':
            raise RuntimeError('Fastly Viceroy did not match its reviewed release digest.')
    binary = native / 'viceroy'
    with tarfile.open(archive, 'r:gz') as packed:
        matches = [entry for entry in packed.getmembers() if entry.isfile() and Path(entry.name).name == 'viceroy']
        if len(matches) != 1:
            raise RuntimeError('Fastly release did not contain exactly one Viceroy executable.')
        with packed.extractfile(matches[0]) as entry, binary.open('wb') as output:
            shutil.copyfileobj(entry, output)
    binary.chmod(0o755)
    archive.unlink()
    guest = program / 'bin' / 'main.wasm'
    if not guest.is_file():
        raise RuntimeError('The shipping Fastly Compute guest build produced no Wasm.')
    shutil.copy2(guest, native / 'main.wasm')
    writer, reader = (secrets.token_hex(32) for _ in range(2))
    for token in (writer, reader):
        print('::add-mask::' + token, flush=True)
    secret = native / 'service-token'
    secret.write_text(writer)
    secret.chmod(0o600)
    (native / 'fastly.toml').write_text('manifest_version = 3\nname = "oasis-kv-compute-service"\nlanguage = "javascript"\n'
        '[local_server.kv_stores]\noasis_kv = []\n'
        '[[local_server.secret_stores.oasis_secrets]]\nkey = "service_token"\nfile = "/owned/service-token"\n')
    runtime = marker + '_fastly_viceroy'
    base = 'docker.io/library/ubuntu@sha256:168a88cc61bdd95c8f871e3903d4e0a525e340c2b28a70dadd6d1503ecc7c391'
    docker('create', '--name', runtime, *labels, '--network', network, '--network-alias', 'fastly-viceroy',
           '--memory', '768m', '--cpus', '2', '--mount', f'type=bind,src={native},dst=/owned,readonly',
           '--mount', 'type=bind,src=/etc/ssl/certs/ca-certificates.crt,dst=/etc/ssl/certs/ca-certificates.crt,readonly',
           '--env', 'SSL_CERT_FILE=/etc/ssl/certs/ca-certificates.crt',
           '--entrypoint', '/owned/viceroy', base, 'serve', '-C', '/owned/fastly.toml', '--addr', '0.0.0.0:7681',
           '/owned/main.wasm', timeout=180)
    created.append(('container', runtime))
    docker('start', runtime)
    state = json.loads(docker('inspect', runtime).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('Viceroy must remain on the owned network.')
    native_ip = state['NetworkSettings']['Networks'][network]['IPAddress']
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def native_request(route, method='GET', data=None):
        request = urllib.request.Request(f'http://{native_ip}:7681' + route, method=method, data=data,
                  headers={'Authorization': 'Bearer ' + writer, 'Content-Type': 'text/plain'})
        with opener.open(request, timeout=8) as reply:
            return reply.status, reply.read(65536)

    deadline = time.monotonic() + 45
    while True:
        try:
            status, body = native_request('/health')
            if status == 200 and json.loads(body) == {'kvStore': 'oasis_kv'}:
                break
            raise RuntimeError('The shipped Fastly service did not identify its native KV store.')
        except (OSError, TimeoutError):
            if time.monotonic() >= deadline:
                detail = docker('logs', '--tail', '18', runtime, check=False)
                message = (detail.stdout + detail.stderr).replace(writer, '[redacted]')
                raise RuntimeError('Viceroy and the shipped Compute guest did not start.\n' + message[-2600:]) from None
            time.sleep(1)

    def selection(identifier):
        return urlencode({'key': 'oasis-teaching/' + identifier})

    ids = [str(uuid4()) for _ in range(4)]
    owner = str(uuid4())
    records = [{'id': identifier, 'name': f'Fastly teaching holon {index}', 'holonType': 0,
                'createdByAvatarId': owner, 'isPublic': index != 3}
               for index, identifier in enumerate(ids)]
    for record in records:
        route = '/kv?' + selection(record['id'])
        if native_request(route, 'PUT', json.dumps(record).encode())[0] != 204:
            raise RuntimeError('Viceroy did not acknowledge a native KV write.')
        status, body = native_request(route)
        if status != 200 or json.loads(body) != record:
            raise RuntimeError('Viceroy did not recover the exact seeded native document.')

    host = 'fastly-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    allowed = ''.join('  "' + selection(identifier) + '" 1;\n' for identifier in ids[:3])
    config.write_text('map_hash_bucket_size 256;\nmap $args $oasis_fastly_read {\n  default 0;\n' + allowed + '}\n'
        'server {\n  listen 8443 ssl;\n  server_name fastly-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location = /kv {\n'
        '    if ($request_method != GET) { return 405; }\n'
        '    if ($http_authorization != "Bearer ' + reader + '") { return 401; }\n'
        '    if ($oasis_fastly_read = 0) { return 403; }\n'
        '    proxy_set_header Authorization "Bearer ' + writer + '";\n'
        '    proxy_pass http://fastly-viceroy:7681;\n'
        '  }\n  location / { return 404; }\n}\n')
    proxy = marker + '_fastly_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', proxy))
    docker('start', proxy)
    state = json.loads(docker('inspect', proxy).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('Fastly teaching gateway must remain isolated.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(identifier, token=reader, method='GET'):
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '8', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                                 '--header', 'Authorization: Bearer ' + token, '--write-out', '\n%{http_code}',
                                 f'https://{host}:8443/kv?' + selection(identifier)],
                                text=True, capture_output=True, timeout=12)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    deadline = time.monotonic() + 25
    while request(ids[0])[0] != 200:
        if time.monotonic() >= deadline:
            log = docker('logs', '--tail', '12', proxy, check=False)
            excerpt = (log.stdout + log.stderr).replace(reader, '[redacted]').replace(writer, '[redacted]')
            raise RuntimeError('The isolated Fastly teaching reader could not read Viceroy. ' + excerpt[-1100:])
        time.sleep(1)
    for record in records[:3]:
        status, body = request(record['id'])
        if status != 200 or json.loads(body) != record:
            raise RuntimeError('Fastly reader did not recover the exact public teaching record.')
    if (request(ids[0], 'invalid')[0] != 401 or request(ids[0], method='DELETE')[0] != 405 or
            request(ids[3])[0] != 403):
        raise RuntimeError('Fastly reader admitted a write or an outside-catalogue record.')
    return {'ids': ids[:3], 'reader': reader, 'ca': ca}


def seed_owned_workers_kv(docker, network, marker, created, directory, source):
    import shutil

    work = Path(directory) / 'workers-kv'
    work.mkdir(mode=0o700)
    fixture = source / 'Scripts/TestHosts/Fixtures/WorkersKvSandbox'
    for file in ('worker.mjs', 'start.mjs'):
        shutil.copy2(fixture / file, work / file)
    version = '4.20260730.0'
    integrity = 'sha512-1Z9SB9r/o//80UA02Re3QhtcecSHAyAjf5EcKBfQVlQrCg7Miy79hl2PvtkwFLIaJ5rcrOPdDcRr577okwZPsg=='
    (work / 'package.json').write_text(json.dumps({'private': True, 'type': 'module',
                                                  'dependencies': {'miniflare': version}}))
    ids = [str(uuid4()) for _ in range(5)]
    owner = str(uuid4())
    records = [{'id': identifier, 'name': f'Cloudflare KV teaching holon {index}', 'holonType': 0,
                'createdByAvatarId': owner, 'isPublic': index != 3, 'isDeleted': index == 4}
               for index, identifier in enumerate(ids)]
    (work / 'records.json').write_text(json.dumps(records))
    reader = secrets.token_hex(32)
    print('::add-mask::' + reader, flush=True)
    env_file = work / 'worker.env'
    env_file.write_text('CF_TEACHING_READER=' + reader + '\n')
    env_file.chmod(0o600)
    image = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    runner = ['--user', f'{os.getuid()}:{os.getgid()}', '--workdir', '/fixture',
              '--mount', f'type=bind,src={work},dst=/fixture', '-e', 'HOME=/tmp']
    install = marker + '_workers_kv_sdk'
    docker('create', '--name', install, *labels, *runner, '--network', 'bridge',
           image, 'npm', 'install', '--omit=dev', '--ignore-scripts', '--no-audit', '--no-fund',
           '--registry', 'https://registry.npmjs.org', timeout=180)
    created.append(('container', install))
    docker('start', '-a', install, timeout=120)
    package = json.loads((work / 'package-lock.json').read_text())['packages']['node_modules/miniflare']
    if (package['version'], package['integrity']) != (version, integrity):
        raise RuntimeError('Owned Workers KV runtime differs from the reviewed native dependency.')
    runtime = marker + '_workers_kv_engine'
    docker('create', '--name', runtime, *labels, *runner, '--network', network, '--network-alias', 'workers-kv-engine',
           '--env-file', str(env_file), '--memory', '768m', '--cpus', '2',
           image, 'node', '/fixture/start.mjs', timeout=180)
    created.append(('container', runtime))
    docker('start', runtime)
    env_file.unlink()

    host = 'workers-kv-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    config.write_text('server {\n  listen 8443 ssl;\n  server_name workers-kv-owned;\n'
                      '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
                      '  location /catalogue/ { proxy_pass http://workers-kv-engine:8787; }\n'
                      '  location / { return 404; }\n}\n')
    proxy = marker + '_workers_kv_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', proxy))
    docker('start', proxy)
    for name in (runtime, proxy):
        state = json.loads(docker('inspect', name).stdout)[0]
        if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
            raise RuntimeError('Owned Workers KV and its gateway must remain isolated.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(identifier, token=reader, method='GET'):
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '9', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                                 '--header', 'Authorization: Bearer ' + token, '--write-out', '\n%{http_code}',
                                 f'https://{host}:8443/catalogue/' + identifier],
                                text=True, capture_output=True, timeout=12)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    deadline = time.monotonic() + 45
    while True:
        status, body = request(ids[0])
        if status == 200:
            break
        if time.monotonic() >= deadline:
            raise RuntimeError(f'Native workerd Workers KV reader was unavailable (HTTP {status}).')
        time.sleep(1)
    for index, identifier in enumerate(ids[:3]):
        status, body = request(identifier)
        if status != 200 or json.loads(body) != records[index]:
            raise RuntimeError('Native Workers KV did not return the exact public seed record.')
    if (request(ids[0], 'invalid')[0] != 401 or request(ids[0], method='DELETE')[0] != 405 or
            any(request(identifier)[0] != 403 for identifier in ids[3:])):
        raise RuntimeError('Owned Workers KV reader exposed private records or a write route.')
    return {'ids': ids[:3], 'reader': reader, 'ca': ca}


def seed_owned_pinecone(docker, network, marker, created, directory):
    import urllib.error
    import urllib.request
    from urllib.parse import urlencode

    work = Path(directory) / 'pinecone'
    work.mkdir(mode=0o700)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    native = marker + '_pinecone_index'
    image = 'ghcr.io/pinecone-io/pinecone-index@sha256:d60708292452e1e1d0740da86f653706a73b3682f302e1f0c18908f59e7ec7e0'
    docker('create', '--name', native, *labels, '--network', network, '--network-alias', 'pinecone-index',
           '--memory', '768m', '--cpus', '2', '-e', 'PORT=5081', '-e', 'INDEX_TYPE=serverless',
           '-e', 'VECTOR_TYPE=dense', '-e', 'DIMENSION=1', '-e', 'METRIC=cosine', image, timeout=180)
    created.append(('container', native))
    docker('start', native)
    state = json.loads(docker('inspect', native).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('Pinecone Local must stay on the isolated network.')
    native_address = state['NetworkSettings']['Networks'][network]['IPAddress']
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def native_post(route, document):
        request = urllib.request.Request(f'http://{native_address}:5081' + route, data=json.dumps(document).encode(),
            headers={'Api-Key': 'pclocal', 'X-Pinecone-API-Version': '2026-07', 'Content-Type': 'application/json'})
        with opener.open(request, timeout=10) as response:
            return json.load(response)

    deadline = time.monotonic() + 35
    while True:
        try:
            if native_post('/describe_index_stats', {}).get('dimension') != 1:
                raise RuntimeError('The Pinecone Local fixture must be a one-dimensional native index.')
            break
        except (OSError, TimeoutError):
            if time.monotonic() >= deadline:
                raise RuntimeError('Pinecone Local native index did not become ready.') from None
            time.sleep(1)

    ids = [str(uuid4()) for _ in range(4)]
    owner = str(uuid4())
    documents = [{'id': identifier, 'name': f'Pinecone teaching holon {index}', 'holonType': 0,
                  'createdByAvatarId': owner, 'isPublic': index != 3}
                 for index, identifier in enumerate(ids)]
    for document in documents:
        vector = {'id': 'oasis-teaching/' + document['id'], 'values': [1], 'metadata': {'v': json.dumps(document)}}
        if native_post('/vectors/upsert', {'namespace': 'oasis', 'vectors': [vector]}) != {'upsertedCount': 1}:
            raise RuntimeError('Pinecone Local did not acknowledge the exact seed vector.')

    host = 'pinecone-owned'
    reader = secrets.token_hex(32)
    print('::add-mask::' + reader, flush=True)
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    selectors = ''.join('  "namespace=oasis&ids=oasis-teaching%2F' + identifier + '" 1;\n' for identifier in ids[:3])
    config.write_text('map_hash_bucket_size 256;\nmap $args $oasis_exact_vector {\n  default 0;\n' + selectors + '}\n'
        'server {\n  listen 8443 ssl;\n  server_name pinecone-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location = /vectors/fetch {\n'
        '    if ($request_method != GET) { return 405; }\n'
        '    if ($http_api_key != "' + reader + '") { return 401; }\n'
        '    if ($oasis_exact_vector = 0) { return 403; }\n'
        '    proxy_set_header Api-Key pclocal;\n'
        f'    proxy_pass http://{native_address}:5081;\n'
        '  }\n  location / { return 404; }\n}\n')
    proxy = marker + '_pinecone_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', proxy))
    docker('start', proxy)
    state = json.loads(docker('inspect', proxy).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('The Pinecone Local teaching gateway must remain isolated.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(identifier, token=reader, method='GET', route='/vectors/fetch'):
        params = urlencode({'namespace': 'oasis', 'ids': 'oasis-teaching/' + identifier})
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '8', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                                 '--header', 'Api-Key: ' + token, '--header', 'X-Pinecone-API-Version: 2026-07',
                                 '--write-out', '\n%{http_code}', f'https://{host}:8443{route}?' + params],
                                text=True, capture_output=True, timeout=12)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    deadline = time.monotonic() + 25
    while True:
        status, body = request(ids[0])
        if status == 200 and json.loads(body).get('vectors'):
            break
        if time.monotonic() >= deadline:
            detail = docker('logs', '--tail', '12', proxy, check=False)
            text = (detail.stdout + detail.stderr).replace(reader, '[redacted]')
            raise RuntimeError(f'The native Pinecone fixture failed to materialize the seed (HTTP {status}). ' + text[-1100:])
        time.sleep(1)
    for doc in documents[:3]:
        key = 'oasis-teaching/' + doc['id']
        status, body = request(doc['id'])
        result = json.loads(body) if status == 200 else {}
        vectors = result.get('vectors', {})
        if list(vectors) != [key] or vectors[key]['values'] != [1] or json.loads(vectors[key]['metadata']['v']) != doc:
            raise RuntimeError('Pinecone Local returned an unexpected native vector.')
    if (request(ids[0], 'invalid')[0] != 401 or request(ids[3])[0] != 403 or
            request(ids[0], method='POST', route='/vectors/delete')[0] != 404):
        raise RuntimeError('The exact Pinecone Local reader exposed a write or outside-catalogue route.')
    return {'ids': ids[:3], 'reader': reader, 'ca': ca}


def seed_owned_denokv(docker, network, marker, created, directory, source):
    import urllib.error
    import urllib.request

    work = Path(directory) / 'denokv'
    work.mkdir(mode=0o700)
    ids = [str(uuid4()) for _ in range(3)]
    owner = str(uuid4())
    records = [{'id': identifier, 'name': f'Deno KV teaching holon {index}', 'holonType': 0,
                'createdByAvatarId': owner, 'isPublic': True} for index, identifier in enumerate(ids)]
    data = work / 'records.json'
    data.write_text(json.dumps(records))
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    volume = marker + '_denokv_data'
    docker('volume', 'create', *labels, volume)
    created.append(('volume', volume))
    engine = 'ghcr.io/denoland/denokv@sha256:894e40628364db441978f5c9d0b4c8d7516d02002676b9feaa2114ac41d0d26b'
    runtime = 'docker.io/denoland/deno@sha256:438618d8c0678c3154fc77ad6edad61f38cbc42803a181e7908d3e2c9e645022'
    script = source / 'Scripts/TestHosts/Fixtures/DenoKvSandbox/catalogue.mjs'
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    writer, reader = (secrets.token_hex(32) for _ in range(2))
    for token in (writer, reader):
        print('::add-mask::' + token, flush=True)

    def start(mode, token, read_only=False):
        name = marker + '_denokv_' + mode
        env = work / (mode + '.env')
        env.write_text('DENO_KV_ACCESS_TOKEN=' + token + '\nDENO_KV_SQLITE_PATH=/data/denokv.sqlite\n')
        env.chmod(0o600)
        options = ['--read-only'] if read_only else []
        docker('create', '--name', name, *labels, '--network', network,
               '--network-alias', 'denokv-' + mode, '--env-file', str(env), '--memory', '500m',
               '--mount', f'type=volume,src={volume},dst=/data', engine, 'serve', *options, timeout=180)
        created.append(('container', name))
        docker('start', name)
        state = json.loads(docker('inspect', name).stdout)[0]
        if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
            raise RuntimeError('Native Deno KV must stay on the isolated network.')
        address = state['NetworkSettings']['Networks'][network]['IPAddress']
        request = urllib.request.Request(f'http://{address}:4512/',
                  data=b'{"supportedVersions":[3]}', headers={'Authorization': 'Bearer ' + token,
                                                            'Content-Type': 'application/json'})
        deadline = time.monotonic() + 35
        while True:
            try:
                with opener.open(request, timeout=3) as response:
                    metadata = json.load(response)
                    if (metadata['version'] != 3 or metadata['token'] != token or
                            not any(item['url'] == '/v2' and item['consistency'] == 'strong'
                                    for item in metadata['endpoints'])):
                        raise RuntimeError('Deno KV did not negotiate the native strong-snapshot route.')
                break
            except (OSError, TimeoutError):
                if time.monotonic() >= deadline:
                    raise RuntimeError('Owned Deno KV metadata service did not become ready.') from None
                time.sleep(1)
        return name, env

    def exercise(engine_name, env, action):
        name = marker + '_denokv_proof_' + action
        docker('create', '--name', name, *labels, '--network', 'container:' + engine_name,
               '--env-file', str(env), '--memory', '300m', '--mount', f'type=bind,src={script},dst=/fixture/catalogue.mjs,readonly',
               '--mount', f'type=bind,src={data},dst=/fixture/records.json,readonly',
               runtime, 'run', '--unstable-kv', '--allow-env=DENO_KV_ACCESS_TOKEN', '--allow-net=127.0.0.1:4512',
               '--allow-read=/fixture/records.json', '/fixture/catalogue.mjs', action, timeout=180)
        created.append(('container', name))
        result = docker('start', '-a', name, timeout=80)
        if 'Native Deno KV catalogue ' + action + ' passed.' not in result.stdout:
            raise RuntimeError('Native Deno KV CLI did not verify the exact catalogue.')

    writer_name, writer_env = start('writer', writer)
    exercise(writer_name, writer_env, 'seed')
    docker('stop', '--time', '25', writer_name, timeout=35)
    writer_env.unlink()
    reader_name, reader_env = start('reader', reader, read_only=True)
    exercise(reader_name, reader_env, 'readonly')
    reader_env.unlink()

    host = 'denokv-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    config.write_text(
        'server {\n  listen 8443 ssl;\n  server_name denokv-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  client_max_body_size 16k;\n'
        '  location = / { limit_except POST { deny all; } proxy_pass http://denokv-reader:4512; }\n'
        '  location = /v2/snapshot_read { limit_except POST { deny all; } proxy_pass http://denokv-reader:4512; }\n'
        '  location / { return 404; }\n}\n')
    gateway = marker + '_denokv_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', gateway, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', gateway))
    docker('start', gateway)
    state = json.loads(docker('inspect', gateway).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('Deno KV HTTPS gateway must remain isolated.')
    return {'ids': ids, 'reader': reader, 'ca': ca}


def seed_owned_tableland(docker, network, marker, created, directory, source):
    import shutil
    from urllib.parse import urlencode

    work = Path(directory) / 'tableland'
    work.mkdir(mode=0o700)
    fixture = source / 'Scripts/TestHosts/Fixtures/TablelandSandbox'
    for file in ('package.json', 'package-lock.json', 'seed.mjs'):
        shutil.copy2(fixture / file, work / file)
    owner = str(uuid4())
    ids = [str(uuid4()) for _ in range(5)]
    documents = [
        {'holon': {'id': identifier, 'name': f'Tableland teaching holon {index}', 'holonType': 0,
                   'createdByAvatarId': owner, 'isPublic': index != 3}, 'deleted': index == 4}
        for index, identifier in enumerate(ids)]
    (work / 'records.json').write_text(json.dumps(documents))
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    image = 'docker.io/library/node@sha256:8f693eaa7e0a8e71560c9a82b55fd54c2ae920a2ba5d2cde28bac7d1c01c9ba5'
    home = work / 'home'
    home.mkdir(mode=0o700)
    runner = ['--user', f'{os.getuid()}:{os.getgid()}', '--workdir', '/fixture',
              '--mount', f'type=bind,src={work},dst=/fixture', '-e', 'HOME=/fixture/home']
    installer = marker + '_tableland_install'
    docker('create', '--name', installer, *labels, *runner, '--network', 'bridge', image, 'sh', '-ec',
           'npm ci --no-audit --no-fund && cd node_modules/@tableland/local/registry && '
           './node_modules/.bin/hardhat compile', timeout=180)
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=270)
    native = marker + '_tableland_runtime'
    docker('create', '--name', native, *labels, *runner, '--network', network, '--network-alias', 'tableland-native',
           '--memory', '1650m', '--cpus', '2', image, 'node', 'node_modules/.bin/local-tableland', '--silent', timeout=180)
    created.append(('container', native))
    docker('start', native)

    native_probe = (
        "const rpc=await fetch('http://127.0.0.1:8545',{method:'POST',headers:{'Content-Type':'application/json'},"
        "body:JSON.stringify({jsonrpc:'2.0',id:1,method:'eth_chainId',params:[]})});"
        "const health=await fetch('http://127.0.0.1:8080/api/v1/health');"
        "if((await rpc.json()).result!=='0x7a69'||!health.ok)process.exit(1);"
    )
    deadline = time.monotonic() + 175
    while docker('exec', native, 'node', '--input-type=module', '-e', native_probe,
                 check=False, timeout=12).returncode != 0:
        if time.monotonic() >= deadline:
            detail = docker('logs', '--tail', '18', native, check=False)
            raise RuntimeError('Owned Tableland registry and validator were unavailable.\n' +
                               (detail.stdout + detail.stderr)[-2500:])
        time.sleep(2)
    docker('exec', native, 'node', '/fixture/seed.mjs', timeout=130)
    table = json.loads((work / 'catalogue.json').read_text())['table']

    host = 'tableland-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    config.write_text(
        'server {\n  listen 8443 ssl;\n  server_name tableland-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location = /api/v1/query { limit_except GET { deny all; } proxy_pass http://tableland-native:8080; }\n'
        '  location / { return 404; }\n}\n')
    proxy = marker + '_tableland_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', proxy))
    docker('start', proxy)
    for name in (native, proxy):
        state = json.loads(docker('inspect', name).stdout)[0]
        if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
            raise RuntimeError('Owned Tableland must stay on the isolated network.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(statement, method='GET'):
        url = f'https://{host}:8443/api/v1/query?' + urlencode({'format': 'objects', 'statement': statement})
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '9', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                                 '--write-out', '\n%{http_code}', url],
                                text=True, capture_output=True, timeout=12)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    def exact(identifier):
        return f"SELECT id, data_json FROM {table} WHERE id = '{identifier}' AND is_public = 1 AND is_deleted = 0 LIMIT 2"

    deadline = time.monotonic() + 20
    while True:
        status, body = request(exact(ids[0]))
        if status == 200:
            break
        if time.monotonic() >= deadline:
            raise RuntimeError(f'Native Tableland HTTPS fixture was unavailable (HTTP {status}).')
        time.sleep(1)
    for index, identifier in enumerate(ids[:3]):
        status, body = request(exact(identifier))
        rows = json.loads(body) if status == 200 else []
        if (len(rows) != 1 or rows[0]['id'] != identifier or
                (json.loads(rows[0]['data_json']) if isinstance(rows[0]['data_json'], str) else rows[0]['data_json'])
                != documents[index]['holon']):
            raise RuntimeError('Native Tableland returned a wrong or missing exact teaching row.')
    for identifier in ids[3:]:
        status, body = request(exact(identifier))
        if status != 200 or json.loads(body) != []:
            raise RuntimeError('Native teaching selection included a private or deleted row.')
    denied = request(f"DELETE FROM {table} WHERE id = '{ids[0]}'")
    if denied[0] not in (400, 403, 405, 422) or request(exact(ids[0]), 'POST')[0] != 403:
        raise RuntimeError('Tableland HTTP reader did not reject writes.')
    status, body = request(exact(ids[0]))
    if status != 200 or [row['id'] for row in json.loads(body)] != [ids[0]]:
        raise RuntimeError('Tableland catalogue changed after the rejected write.')
    return {'ids': ids[:3], 'table': table, 'ca': ca}


def seed_owned_tron(docker, network, marker, created, directory):
    work = Path(directory) / 'java-tron'
    work.mkdir(mode=0o700)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    node = marker + '_tron_engine'
    java_tron = 'docker.io/tronbox/tre@sha256:cbf2973095933e3ae3237767082e29add2f9b647d7a4aebdfb7a953c6e5656ba'
    docker('create', '--name', node, *labels, '--network', network, '--network-alias', 'tron-engine',
           '--memory', '2g', '--cpus', '2', '-e', 'accounts=2', '-e', 'NO_COLOR=1',
           '-e', 'useDefaultPrivateKey=true', java_tron, timeout=180)
    created.append(('container', node))
    docker('start', node)
    host = 'tron-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    config.write_text(
        'server {\n  listen 8443 ssl;\n  server_name tron-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  client_max_body_size 1k;\n'
        '  location = /walletsolidity/getblock { limit_except POST { deny all; } proxy_pass http://tron-engine:9090; }\n'
        '  location = /walletsolidity/getblockbylimitnext { limit_except POST { deny all; } proxy_pass http://tron-engine:9090; }\n'
        '  location = /walletsolidity/getnowblock { limit_except POST { deny all; } proxy_pass http://tron-engine:9090; }\n'
        '  location / { return 404; }\n}\n')
    gateway = marker + '_tron_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', gateway, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', gateway))
    docker('start', gateway)
    for name in (node, gateway):
        state = json.loads(docker('inspect', name).stdout)[0]
        if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
            raise RuntimeError('Owned Java-Tron and HTTPS gateway must stay on the isolated network.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(route, payload, method='POST'):
        arguments = ['curl', '--silent', '--show-error', '--max-time', '9', '--noproxy', '*',
                     '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                     '--header', 'Content-Type: application/json', '--data-binary', json.dumps(payload),
                     '--write-out', '\n%{http_code}', f'https://{host}:8443/' + route]
        result = subprocess.run(arguments, text=True, capture_output=True, timeout=12)
        body, _, status = result.stdout.rpartition('\n')
        if result.returncode != 0:
            return None, {}
        return int(status), json.loads(body) if body.startswith('{') else {}

    # TRE defaults to mining on transactions. Create real blocks through its private test control
    # route and keep that route unavailable through the sandbox’s read-only TLS gateway.
    node_info = json.loads(docker('inspect', node).stdout)[0]
    node_address = node_info['NetworkSettings']['Networks'][network]['IPAddress']
    ready = time.monotonic() + 70
    while request('walletsolidity/getnowblock', {})[0] != 200:
        if time.monotonic() >= ready:
            raise RuntimeError('The owned Java-Tron Solidity node did not become ready.')
        time.sleep(1)
    mined = subprocess.run(['curl', '--silent', '--show-error', '--fail', '--noproxy', '*', '--max-time', '35',
                            '--header', 'Content-Type: application/json', '--data-binary', json.dumps({
                                'jsonrpc': '2.0', 'id': 1, 'method': 'tre_mine', 'params': [{'blocks': 8}]}),
                            f'http://{node_address}:9090/tre'], capture_output=True, text=True, timeout=40)
    reply = json.loads(mined.stdout) if mined.returncode == 0 else {}
    if reply.get('id') != 1 or 'error' in reply or 'result' not in reply:
        error_code = reply.get('error', {}).get('code')
        raise RuntimeError(f'TRE did not produce the owned native blocks (exit {mined.returncode}, RPC {error_code}).')

    route = 'walletsolidity/getblock'
    genesis = '0000000000000000c93baa76a4a508f798a96f59156d9eb17ecede8ec845df2f'
    heights = ['1', '3', '5']
    deadline = time.monotonic() + 115
    while True:
        status, head = request(route, {'id_or_num': heights[-1], 'detail': False})
        if status == 200 and head.get('block_header', {}).get('raw_data', {}).get('number') == 5:
            break
        if time.monotonic() >= deadline:
            current_status, current = request('walletsolidity/getnowblock', {})
            head_height = current.get('block_header', {}).get('raw_data', {}).get('number', 0)
            kind = ','.join(sorted(head.keys()))
            raise RuntimeError(f'Native Java-Tron solidified height 5 unavailable: response {status} {kind}, latest {current_status} height {head_height}.')
        time.sleep(2)
    genesis_result = request(route, {'id_or_num': '0', 'detail': False})
    if genesis_result[0] != 200 or genesis_result[1].get('blockID') != genesis:
        raise RuntimeError('Native Java-Tron fixture has a different genesis.')
    for height in heights:
        status, header = request(route, {'id_or_num': height, 'detail': False})
        if (status != 200 or int(header.get('blockID', '0')[:16], 16) != int(height) or
                header['block_header']['raw_data'].get('number') != int(height) or 'transactions' in header):
            raise RuntimeError('Native Java-Tron returned a different or non-header-only record.')
    if (request('wallet/broadcasttransaction', {})[0] != 404 or
            request('tre', {})[0] != 404 or request(route, {}, 'GET')[0] != 403):
        raise RuntimeError('Owned Java-Tron gateway exposed a non-reader route.')
    return {'heights': heights, 'genesis': genesis, 'owner': str(uuid4()), 'ca': ca}


def seed_owned_vitess(docker, network, marker, created, directory, api_image, source):
    work = Path(directory) / 'vitess'
    work.mkdir(mode=0o700)
    host = 'vitess-owned'
    tls, ca = owned_fixture_tls(work, host)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    owner = str(uuid4())
    ids = [str(uuid4()) for _ in range(4)]
    reader, admin = (secrets.token_hex(24) for _ in range(2))
    for password in (reader, admin):
        print('::add-mask::' + password, flush=True)
    (tls / 'users.json').write_text(json.dumps({
        'oasis_reader': [{'UserData': 'oasis_reader', 'Password': reader}],
        'oasis_admin': [{'UserData': 'oasis_admin', 'Password': admin}],
    }))
    (tls / 'acl.json').write_text(json.dumps({'table_groups': [
        {'name': 'public_catalogue', 'table_names_or_prefixes': ['oasis_holons'],
         'readers': ['oasis_reader', 'oasis_admin'], 'writers': ['oasis_admin'], 'admins': ['oasis_admin']},
        {'name': 'other_catalogue', 'table_names_or_prefixes': ['outside_holons'],
         'readers': ['oasis_admin'], 'writers': ['oasis_admin'], 'admins': ['oasis_admin']},
    ]}))
    (tls / 'vschema.json').write_text(json.dumps(
        {'sharded': False, 'tables': {'oasis_holons': {}, 'outside_holons': {}}}))
    seed = ['CREATE TABLE oasis_holons (id CHAR(36) PRIMARY KEY, is_deleted BOOLEAN NOT NULL, data_json LONGTEXT NOT NULL);',
            'CREATE TABLE outside_holons (id CHAR(36) PRIMARY KEY);']
    for index, identifier in enumerate(ids):
        document = json.dumps({'id': identifier, 'name': f'Vitess teaching holon {index}', 'holonType': 0,
                               'createdByAvatarId': owner, 'isPublic': True})
        seed.append(f"INSERT INTO oasis_holons VALUES ('{identifier}', {int(index == 3)}, '{document}');")
    seed.append(f"INSERT INTO outside_holons VALUES ('{ids[0]}');")
    (tls / 'seed.sql').write_text('\n'.join(seed) + '\n')
    (tls / 'ca.pem').write_bytes(ca.read_bytes())
    for username, password in [('oasis_admin', admin), ('oasis_reader', reader), ('oasis_bad', secrets.token_hex(24))]:
        (tls / (username + '.cnf')).write_text('[client]\nuser=' + username + '\npassword=' + password + '\n')
    # The host work directory remains private while the mounted files are readable by Vitess.
    tls.chmod(0o755)
    for file in tls.iterdir():
        file.chmod(0o644)
    bootstrap = source / 'Scripts/TestHosts/Fixtures/VitessSandbox/start.sh'
    topo = marker + '_vitess_topo'
    etcd_image = 'registry.k8s.io/etcd@sha256:d58c035df557080a27387d687092e3fc2b64c6d0e3162dc51453a115f847d121'
    docker('create', '--name', topo, *labels, '--network', network, '--network-alias', 'vitess-topo',
           '--memory', '250m', '--cpus', '1', '--entrypoint', '/usr/local/bin/etcd', etcd_image,
           '--listen-client-urls=http://0.0.0.0:2379', '--advertise-client-urls=http://vitess-topo:2379',
           '--data-dir=/tmp/oasis-topology', timeout=180)
    created.append(('container', topo))
    docker('start', topo)
    db = marker + '_vitess_engine'
    volume = marker + '_vitess_data'
    docker('volume', 'create', *labels, volume)
    created.append(('volume', volume))
    image = 'docker.io/vitess/lite@sha256:53c31c34d7a67e8460af92f77cb360068fee28ef436f4883dfd9a03b657f8976'
    docker('create', '--name', db, *labels, '--network', network, '--network-alias', host,
           '--memory', '2300m', '--cpus', '2', '--mount', f'type=volume,src={volume},dst=/vt/vtdataroot',
           '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={bootstrap},dst=/fixture/start.sh,readonly',
           '--entrypoint', '/bin/bash', image, '/fixture/start.sh', timeout=180)
    created.append(('container', db))
    docker('start', db)
    state = json.loads(docker('inspect', db).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('Vitess data plane must run only on the owned network.')

    def sql(query, user='oasis_reader'):
        return docker('exec', db, 'mysql', '--defaults-extra-file=/owned/' + user + '.cnf',
                      '--protocol=TCP', '--host=' + host, '--port=15306',
                      '--ssl-mode=VERIFY_IDENTITY', '--ssl-ca=/owned/ca.pem', '--connect-timeout=3',
                      '--batch', '--skip-column-names', '--database=oasis', '--execute=' + query,
                      check=False, timeout=12)

    exact_read = 'SELECT id FROM oasis_holons WHERE is_deleted=0 ORDER BY id;'
    deadline = time.monotonic() + 135
    while True:
        result = sql(exact_read)
        if result.returncode == 0:
            if result.stdout.splitlines() != sorted(ids[:3]):
                raise RuntimeError('Vitess returned a different native catalogue.')
            break
        status = docker('inspect', '--format={{.State.Status}}', db, check=False).stdout.strip()
        if status == 'exited' or time.monotonic() >= deadline:
            logs = docker('logs', '--tail', '24', db, check=False)
            details = (logs.stdout + logs.stderr + result.stderr)[-3500:]
            for password in (reader, admin):
                details = details.replace(password, '[redacted]')
            raise RuntimeError(f'Owned VTGate did not admit a verified native read (state {status}).\n{details}')
        time.sleep(1)
    if 'Vitess' not in sql('SELECT VERSION();').stdout:
        raise RuntimeError('The PlanetScale fixture did not resolve to native VTGate.')
    point = sql(f"SELECT id, data_json FROM oasis_holons WHERE id = '{ids[0]}' AND is_deleted = 0 LIMIT 2;")
    if point.returncode or len(point.stdout.splitlines()) != 1:
        raise RuntimeError('The VTGate reader could not execute the exact activation point projection.')
    key, document = point.stdout.strip().split('\t', 1)
    payload = json.loads(document)
    if key != ids[0] or payload['id'] != key or not payload['isPublic']:
        raise RuntimeError('The VTGate activation point differs from the canonical stored Holon.')
    scope = sql('SELECT id FROM outside_holons;', user='oasis_admin')
    if scope.returncode or scope.stdout.strip() != ids[0]:
        raise RuntimeError('Vitess owner could not verify the outside-scope row.')
    for boundary, candidate in (
            ('outside table', sql('SELECT id FROM outside_holons;')),
            ('write', sql(f"DELETE FROM oasis_holons WHERE id='{ids[0]}';"))):
        detail = candidate.stderr.strip()
        if candidate.returncode == 0 or not re.search(
                r'(?i)table acl|permission[ _-]*denied|command denied', detail):
            detail = detail.replace(reader, '[redacted]').replace(admin, '[redacted]')
            raise RuntimeError(f'Vitess did not prove native {boundary} denial (exit {candidate.returncode}): {detail[:500]}')
    invalid = sql(exact_read, user='oasis_bad')
    if invalid.returncode == 0 or 'access denied' not in invalid.stderr.lower():
        raise RuntimeError('VTGate did not reject the unprovisioned login.')
    after = sql(exact_read, user='oasis_admin')
    if after.returncode or after.stdout.splitlines() != sorted(ids[:3]):
        raise RuntimeError('Vitess catalogue changed after the rejected mutation.')
    project = source / 'Scripts/TestHosts/Fixtures/VitessSandbox/PlanetScaleProbe.csproj'
    output = build_owned_api_seed(docker, marker, created, work, api_image, project, (
        'NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.Common', 'NextGenSoftware.Utilities',
        'NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS', 'MySqlConnector',
    ), 'OasisReferences')
    env_file = work / 'probe.env'
    env_file.write_text('OASIS_VITESS_READER=' + reader + '\nOASIS_VITESS_PROBE=' + ids[0] + '\n')
    env_file.chmod(0o600)
    probe = marker + '_vitess_api_probe'
    api_runtime = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
    docker('create', '--name', probe, *labels, '--network', network, '--env-file', str(env_file),
           '--mount', f'type=bind,src={ca},dst=/run/oasis-vitess-ca.pem,readonly',
           '--entrypoint', 'dotnet', api_image, 'exec', '--runtimeconfig', api_runtime + '.runtimeconfig.json',
           '--depsfile', api_runtime + '.deps.json', '/app/PlanetScaleProbe.dll')
    created.append(('container', probe))
    env_file.unlink()
    docker('cp', str(output / 'PlanetScaleProbe.dll'), probe + ':/app/PlanetScaleProbe.dll')
    result = docker('start', '-a', probe, check=False, timeout=45)
    if result.returncode or 'Packaged PlanetScale native activation passed.' not in result.stdout:
        raise RuntimeError('The packaged PlanetScale native probe failed. ' + result.stderr[-1400:])
    return {'ids': ids[:3], 'reader': reader, 'ca': ca}


def seed_owned_convex(docker, network, marker, created, directory, source):
    import shutil
    import urllib.request

    work = Path(directory) / 'convex'
    work.mkdir(mode=0o700)
    companion = source / 'Scripts/TestHosts/Fixtures/ConvexSandbox'
    for name in ('package.json', 'package-lock.json', 'convex/http.ts', 'convex/schema.ts', 'convex/oasis/holons.ts'):
        target = work / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(companion / name, target)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    engine = marker + '_convex_engine'
    backend = 'ghcr.io/convex/convex-backend@sha256:2b4141b902e6557e4f238f0dd40d2cd5ab77f5094995d4d0339570a186549bf4'
    docker('create', '--name', engine, *labels, '--network', network, '--network-alias', 'convex-engine',
           '--memory', '1500m', '--cpus', '2', backend, timeout=180)
    created.append(('container', engine))
    docker('start', engine)
    state = json.loads(docker('inspect', engine).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('Owned Convex must only use the isolated network.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    for _ in range(90):
        try:
            with opener.open(f'http://{address}:3210/version', timeout=3) as response:
                if response.status == 200:
                    break
        except (OSError, TimeoutError):
            pass
        time.sleep(1)
    else:
        raise RuntimeError('Owned Convex backend did not become ready.')
    admin_key = docker('exec', engine, './generate_admin_key.sh').stdout.strip().splitlines()[-1]
    if '|' not in admin_key or len(admin_key) < 35:
        raise RuntimeError('Owned Convex did not generate a native deployment key.')
    reader = secrets.token_hex(32)
    print('::add-mask::' + admin_key, flush=True)
    print('::add-mask::' + reader, flush=True)
    cli_env = work / 'cli.env'
    cli_env.write_text('CONVEX_SELF_HOSTED_URL=http://convex-engine:3210\n'
                       'CONVEX_SELF_HOSTED_ADMIN_KEY=' + admin_key + '\nDO_NOT_TRACK=1\n')
    cli_env.chmod(0o600)
    node = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    runner = ['--user', f'{os.getuid()}:{os.getgid()}', '--workdir', '/fixture',
              '--mount', f'type=bind,src={work},dst=/fixture', '-e', 'HOME=/tmp']
    installer = marker + '_convex_install'
    docker('create', '--name', installer, *labels, *runner, '--network', 'bridge',
           node, 'npm', 'ci', '--no-audit', '--no-fund', timeout=180)
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=120)

    ids = [str(uuid4()) for _ in range(6)]
    owner = str(uuid4())
    documents = [{'id': identifier, 'name': 'Convex teaching holon ' + str(index),
                  'description': 'Owned Convex catalogue record', 'holonType': 0,
                  'createdByAvatarId': owner, 'isPublic': index != 3}
                 for index, identifier in enumerate(ids[:5])]
    (work / 'records.json').write_text(json.dumps([
        {'id': item['id'], 'parentHolonId': '00000000-0000-0000-0000-000000000000',
         'holonType': 0, 'isDeleted': index == 4, 'dataJson': json.dumps(item)}
        for index, item in enumerate(documents)]))
    commands = (
        './node_modules/.bin/convex dev --once --typecheck try --tail-logs disable',
        './node_modules/.bin/convex env set OASIS_CQL_READER_TOKEN --force < reader.token',
        './node_modules/.bin/convex import --table oasis_holons --yes records.json',
    )
    token_file = work / 'reader.token'
    token_file.write_text(reader)
    token_file.chmod(0o600)
    cli = marker + '_convex_cli'
    docker('create', '--name', cli, *labels, *runner, '--network', network, '--env-file', str(cli_env),
           node, 'sh', '-ec', '\n'.join(commands), timeout=180)
    created.append(('container', cli))
    try:
        docker('start', '-a', cli, timeout=150)
    finally:
        cli_env.unlink()
        token_file.unlink()

    host = 'convex-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    config.write_text('server {\n  listen 8443 ssl;\n  server_name convex-owned;\n'
                      '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
                      '  location = /oasis/cql/holon { proxy_pass http://convex-engine:3211; }\n'
                      '  location / { return 404; }\n}\n')
    gateway = marker + '_convex_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', gateway, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', gateway))
    docker('start', gateway)
    state = json.loads(docker('inspect', gateway).stdout)[0]
    if set(state['NetworkSettings']['Networks']) != {network} or state['HostConfig']['PortBindings']:
        raise RuntimeError('Owned Convex HTTPS gateway must only use the isolated network.')
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(identifier, token=reader, method='GET'):
        args = ['curl', '--silent', '--show-error', '--max-time', '8', '--noproxy', '*',
                '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                '--write-out', '\n%{http_code}', f'https://{host}:8443/oasis/cql/holon?id=' + identifier]
        if token:
            args += ['--header', 'Authorization: Bearer ' + token]
        result = subprocess.run(args, text=True, capture_output=True, timeout=10)
        body, _, status = result.stdout.rpartition('\n')
        return (int(status), body) if result.returncode == 0 else (None, '')

    for _ in range(15):
        status, body = request(ids[0])
        if status == 200:
            break
        time.sleep(1)
    else:
        raise RuntimeError(f'Native Convex HTTP action was unavailable (HTTP {status}).')
    for index, identifier in enumerate(ids[:3]):
        status, body = request(identifier)
        if status != 200 or json.loads(body) != documents[index]:
            raise RuntimeError('Native Convex public record did not match the exact catalogue.')
    for identifier, token, method, allowed in (
            (ids[0], None, 'GET', {401}), (ids[0], 'invalid', 'GET', {401}),
            (ids[3], reader, 'GET', {403}), (ids[0], reader, 'POST', {404, 405}),
            (ids[0] + '&id=' + ids[1], reader, 'GET', {400})):
        if request(identifier, token, method)[0] not in allowed:
            raise RuntimeError('Native Convex did not enforce its exact public reader scope.')
    if any(request(identifier) != (200, 'null') for identifier in ids[4:]):
        raise RuntimeError('Native Convex exposed an absent or tombstoned record.')
    return {'ids': ids[:3], 'reader': reader, 'ca': ca}


def seed_owned_d1(docker, network, marker, created, directory, source):
    import shutil

    work = Path(directory) / 'd1'
    work.mkdir(mode=0o700)
    fixture = source / 'Scripts/TestHosts/Fixtures/D1SandboxWorker'
    for name in ('worker.mjs', 'schema.sql', 'start.mjs'):
        shutil.copy2(fixture / name, work / name)
    version = '4.20260730.0'
    integrity = 'sha512-1Z9SB9r/o//80UA02Re3QhtcecSHAyAjf5EcKBfQVlQrCg7Miy79hl2PvtkwFLIaJ5rcrOPdDcRr577okwZPsg=='
    (work / 'package.json').write_text(json.dumps({'private': True, 'type': 'module',
                                                  'dependencies': {'miniflare': version}}))
    image = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    runner = ['--user', f'{os.getuid()}:{os.getgid()}', '--workdir', '/fixture',
              '--mount', f'type=bind,src={work},dst=/fixture', '-e', 'HOME=/tmp']
    install = marker + '_d1_sdk'
    docker('create', '--name', install, *labels, *runner, '--network', 'bridge',
           image, 'npm', 'install', '--omit=dev', '--ignore-scripts', '--no-audit', '--no-fund',
           '--registry', 'https://registry.npmjs.org', timeout=180)
    created.append(('container', install))
    docker('start', '-a', install, timeout=120)
    package = json.loads((work / 'package-lock.json').read_text())['packages']['node_modules/miniflare']
    if (package['version'], package['integrity']) != (version, integrity):
        raise RuntimeError('Owned D1 runtime does not match the reviewed native dependency.')

    runtime = marker + '_d1_engine'
    docker('create', '--name', runtime, *labels, *runner, '--network', network, '--network-alias', 'd1-engine',
           '--memory', '768m', '--cpus', '2', image, 'node', '/fixture/start.mjs', timeout=180)
    created.append(('container', runtime))
    docker('start', runtime)

    host = 'd1-owned'
    tls, ca = owned_fixture_tls(work, host)
    config = tls / 'owned.conf'
    config.write_text(
        'server {\n  listen 8443 ssl;\n  server_name d1-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location = /symbols { proxy_pass http://d1-engine:8787; }\n}\n'
    )
    proxy = marker + '_d1_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', network, '--network-alias', host,
           '--memory', '128m', '--cpus', '1', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', proxy))
    docker('start', proxy)
    state = json.loads(docker('inspect', proxy).stdout)[0]
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']
    address = state['NetworkSettings']['Networks'][network]['IPAddress']

    def request(symbols, method='GET'):
        query = '&'.join('symbol=' + name for name in symbols)
        result = subprocess.run(['curl', '--silent', '--show-error', '--max-time', '6', '--noproxy', '*',
                                 '--resolve', f'{host}:8443:{address}', '--cacert', str(ca), '--request', method,
                                 '--write-out', '\n%{http_code}', f'https://{host}:8443/symbols?' + query],
                                text=True, capture_output=True, timeout=10)
        if result.returncode:
            return None, None
        body, _, status = result.stdout.rpartition('\n')
        return int(status), json.loads(body) if body.startswith('{') else None

    exact = ['BTC-USDT', 'ETH-USDT', 'SOL-USDT']
    deadline = time.monotonic() + 45
    while True:
        status, data = request(exact)
        if status == 200:
            if data != {'symbols': exact}:
                raise RuntimeError('The D1 Worker returned a different native symbol catalogue.')
            break
        if time.monotonic() >= deadline:
            raise RuntimeError(f'Owned workerd did not admit the real D1 catalogue (HTTP {status}).')
        time.sleep(1)
    if request(['PRIVATE-OTHER'])[0] != 400 or request(exact, method='POST')[0] != 405:
        raise RuntimeError('The D1 Worker did not reject out-of-catalogue selection and writes.')
    return {'symbols': exact, 'owner': str(uuid4()), 'ca': ca}


def owned_fixture_tls(work, host):
    tls = work / 'tls'
    tls.mkdir(mode=0o700)
    ca = work / 'fixture-ca.pem'

    def openssl(*args):
        result = subprocess.run(['openssl', *map(str, args)], capture_output=True, timeout=35)
        if result.returncode:
            raise RuntimeError(f'Owned {host} TLS provisioning failed.')

    openssl('req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-days', '1', '-subj', '/CN=Owned CI fixture CA',
            '-addext', 'basicConstraints=critical,CA:TRUE', '-addext', 'keyUsage=critical,keyCertSign,cRLSign',
            '-keyout', work / 'ca.key', '-out', ca)
    openssl('req', '-new', '-newkey', 'rsa:3072', '-nodes', '-subj', '/CN=' + host,
            '-keyout', tls / 'server.key', '-out', work / 'server.csr')
    extensions = work / 'extensions.cnf'
    extensions.write_text(f'subjectAltName=DNS:{host}\nbasicConstraints=critical,CA:FALSE\n'
                          'keyUsage=digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\n')
    openssl('x509', '-req', '-in', work / 'server.csr', '-CA', ca, '-CAkey', work / 'ca.key', '-CAcreateserial',
            '-days', '1', '-sha256', '-extfile', extensions, '-out', tls / 'server.pem')
    return tls, ca


def seed_owned_holo(docker, network, marker, created, directory, api_image, source):
    import hashlib
    import shutil
    import urllib.request

    work = Path(directory) / 'holo'
    work.mkdir(mode=0o700)
    binaries = work / 'runtime'
    binaries.mkdir(mode=0o755)
    release = 'https://github.com/holochain/holochain/releases/download/holochain-0.7.1/'
    assets = {
        'hc': '56eb7de100a77a1883fd606a30b33bc2c17bd5b3bd32935304d4f6e34cbff718',
        'holochain': '0c14700874349c8417c4bfebfe845e7ab036757442e4388e50dd622bb3c89974',
    }
    for name, digest in assets.items():
        target = binaries / name
        with urllib.request.urlopen(release + name + '-x86_64-unknown-linux-gnu', timeout=90) as response:
            with target.open('wb') as output:
                shutil.copyfileobj(response, output)
        with target.open('rb') as stream:
            if hashlib.file_digest(stream, 'sha256').hexdigest() != digest:
                raise RuntimeError(f'Owned Holochain asset {name} has an unexpected SHA-256.')
        target.chmod(0o755)

    happ = source / ('Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS/'
                     'OASIS_hAPP/oasis.happ')
    with happ.open('rb') as stream:
        if hashlib.file_digest(stream, 'sha256').hexdigest() != (
                'ce6d1c1665f5fb489f18f672608c2dbc11840ec6497d9cf406df630c378f0b60'):
            raise RuntimeError('The owned Holochain fixture requires the reviewed OASIS hApp.')

    project = source / 'Scripts/TestHosts/Fixtures/HoloSandboxSeed/HoloSandboxSeed.csproj'
    built = build_owned_api_seed(docker, marker, created, work, api_image, project, (
        'NextGenSoftware.Holochain.HoloNET.Client', 'NextGenSoftware.OASIS.API.Core',
        'NextGenSoftware.OASIS.API.DNA', 'NextGenSoftware.OASIS.API.Providers.HoloOASIS',
        'NextGenSoftware.OASIS.Common', 'NextGenSoftware.Utilities',
        'NextGenSoftware.Logging', 'NextGenSoftware.WebSocket',
    ), 'OasisReferences')
    state = work / 'state'
    state.mkdir(mode=0o700)
    password = state / 'passphrase'
    password.write_text(secrets.token_hex(32) + '\n')
    password.chmod(0o600)

    conductor = marker + '_holo_engine'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    command = (
        'set -eu; cd /fixture; '
        '/runtime/hc sandbox --piped create --in-process-lair --root /fixture '
        '--directories conductor network mem < /fixture/passphrase; '
        'exec /runtime/hc sandbox --piped --holochain-path /runtime/holochain '
        '-f=65464 run 0 < /fixture/passphrase'
    )
    docker('create', '--name', conductor, *labels, '--init', '--network', network,
           '--network-alias', 'holo', '--memory', '2600m', '--cpus', '2',
           '--user', f'{os.getuid()}:{os.getgid()}', '-e', 'HOME=/fixture',
           '--mount', f'type=bind,src={binaries},dst=/runtime,readonly',
           '--mount', f'type=bind,src={state},dst=/fixture',
           '--mount', f'type=bind,src={happ},dst=/app/OASIS_hAPP/oasis.happ,readonly',
           '--entrypoint', '/bin/bash', api_image, '-c', command, timeout=180)
    created.append(('container', conductor))
    for filename in ('HoloSandboxSeed.dll', 'HoloSandboxSeed.runtimeconfig.json', 'HoloSandboxSeed.deps.json'):
        docker('cp', str(built / filename), f'{conductor}:/app/{filename}')
    docker('start', conductor)
    inspection = json.loads(docker('inspect', conductor).stdout)[0]
    assert set(inspection['NetworkSettings']['Networks']) == {network}
    assert not inspection['HostConfig']['PortBindings']
    deadline = time.monotonic() + 80
    while True:
        ready = docker('exec', conductor, 'bash', '-c', ': </dev/tcp/127.0.0.1/65464', check=False, timeout=5)
        if not ready.returncode:
            break
        current = json.loads(docker('inspect', conductor).stdout)[0]['State']
        if not current['Running'] or time.monotonic() >= deadline:
            startup = docker('logs', '--tail', '25', conductor, check=False, timeout=10)
            raise RuntimeError(f'Owned Holochain conductor failed to bind: {(startup.stdout + startup.stderr)[-1700:]}')
        time.sleep(1)

    runtime = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
    seeded = docker('exec', conductor, 'dotnet', 'exec', '--runtimeconfig',
                    runtime + '.runtimeconfig.json', '--depsfile', runtime + '.deps.json', '/app/HoloSandboxSeed.dll',
                    'ws://127.0.0.1:65464', '/fixture/reader.json', check=False, timeout=150)
    if seeded.returncode:
        raise RuntimeError(f'Owned Holochain canonical seeder failed (exit {seeded.returncode}).')
    receipt_path = state / 'reader.json'
    receipt = json.loads(receipt_path.read_text())
    receipt_path.unlink()
    port = receipt['appPort']
    if not isinstance(port, int) or not 1024 <= port <= 65535 or port in (8443, 65464):
        raise RuntimeError('Owned Holochain did not expose a distinct native app listener.')

    tls, ca = owned_fixture_tls(work, 'holo')
    config = tls / 'owned.conf'
    config.write_text(
        'server {\n  listen 8443 ssl;\n  server_name holo;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location = / {\n'
        f'    proxy_pass http://127.0.0.1:{port};\n'
        '    proxy_http_version 1.1;\n    proxy_set_header Upgrade $http_upgrade;\n'
        '    proxy_set_header Connection "upgrade";\n  }\n}\n'
    )
    proxy = marker + '_holo_tls'
    image = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', proxy, *labels, '--network', 'container:' + conductor,
           '--memory', '128m', '--cpus', '1', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly',
           image, timeout=180)
    created.append(('container', proxy))
    docker('start', proxy)
    receipt['configuration']['Endpoint'] = 'wss://holo:8443/'
    return {'ids': receipt['ids'], 'configuration': receipt['configuration'], 'ca': ca}


def seed_owned_nostr(docker, network, marker, created, directory, api_image, source):
    work = Path(directory) / 'nostr'
    work.mkdir(mode=0o700)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt', '--network', network]
    relay_image = 'docker.io/scsibug/nostr-rs-relay@sha256:03f54bfbffff80a50db62c9287913bd25a2dec08033b56d2122bc2550363d5c5'
    relay = marker + '_nostr'
    docker('create', '--name', relay, *labels, '--network-alias', 'nostr-engine',
           '--memory', '256m', '--cpus', '1', relay_image, timeout=180)
    created.append(('container', relay))
    docker('start', relay)

    hostname = 'nostr-owned'
    tls, ca = owned_fixture_tls(work, hostname)
    config = tls / 'owned.conf'
    config.write_text(
        "map $http_upgrade $nostr_connection { default upgrade; '' close; }\n"
        'server {\n  listen 8443 ssl;\n  server_name nostr-owned;\n'
        '  ssl_certificate /owned/server.pem;\n  ssl_certificate_key /owned/server.key;\n'
        '  location / {\n    proxy_http_version 1.1;\n    proxy_set_header Upgrade $http_upgrade;\n'
        '    proxy_set_header Connection $nostr_connection;\n    proxy_pass http://nostr-engine:8080;\n  }\n}\n'
    )
    gateway = marker + '_nostr_https'
    nginx = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    docker('create', '--name', gateway, *labels, '--network-alias', hostname,
           '--memory', '128m', '--cpus', '1', '--mount', f'type=bind,src={tls},dst=/owned,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/nginx/conf.d/default.conf,readonly', nginx, timeout=180)
    created.append(('container', gateway))
    docker('start', gateway)
    for name in (relay, gateway):
        state = json.loads(docker('inspect', name).stdout)[0]
        assert set(state['NetworkSettings']['Networks']) == {network}
        assert not state['HostConfig']['PortBindings']
    address = state['NetworkSettings']['Networks'][network]['IPAddress']
    deadline = time.monotonic() + 45
    while True:
        ready = subprocess.run(['curl', '-fsS', '--noproxy', '*', '--max-time', '5',
                                '--resolve', f'{hostname}:8443:{address}', '--cacert', str(ca),
                                '--header', 'Accept: application/nostr+json', f'https://{hostname}:8443/'],
                               capture_output=True, text=True, timeout=7)
        if not ready.returncode and json.loads(ready.stdout).get('supported_nips'):
            break
        if time.monotonic() >= deadline:
            raise RuntimeError('The isolated TLS Nostr relay did not become ready.')
        time.sleep(1)

    project = source / 'Scripts/TestHosts/Fixtures/NostrSandboxSeed/NostrSandboxSeed.csproj'
    output = build_owned_api_seed(docker, marker, created, work, api_image, project, (
        'NextGenSoftware.OASIS.API.Providers.NostrOASIS', 'NextGenSoftware.OASIS.API.Core',
        'NextGenSoftware.OASIS.Common', 'NextGenSoftware.Utilities',
        'NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage',
    ), 'NostrSeedReferences')
    publisher = marker + '_nostr_publisher'
    api = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
    url = f'wss://{hostname}:8443/'
    docker('create', '--name', publisher, *labels, '--entrypoint', 'dotnet',
           '--mount', f'type=bind,src={ca},dst=/run/oasis-nostr-ca.pem,readonly',
           '--env', 'SSL_CERT_FILE=/run/oasis-nostr-ca.pem', api_image,
           'exec', '--runtimeconfig', api + '.runtimeconfig.json', '--depsfile', api + '.deps.json',
           '/app/NostrSandboxSeed.dll', url)
    created.append(('container', publisher))
    docker('cp', str(output / 'NostrSandboxSeed.dll'), publisher + ':/app/NostrSandboxSeed.dll')
    ids = json.loads(docker('start', '-a', publisher, timeout=80).stdout)
    assert len(ids) == len(set(ids)) == 3 and all(re.fullmatch(r'[a-f0-9]{64}', event) for event in ids)
    return {'ids': ids, 'url': url, 'ca': ca}


def seed_owned_gomap(docker, network, marker, created, directory, api_image, source):
    engine = 'docker.io/osrm/osrm-backend@sha256:bdfa60e64ae1376bff6ff5605991be50600132a27469a4a9e77c23afd3a6d555'
    proxy = 'docker.io/library/nginx@sha256:65645c7bb6a0661892a8b03b89d0743208a18dd2f3f17a54ef4b76fb8e2f2a10'
    work = Path(directory) / 'gomap'
    work.mkdir(mode=0o700)
    graph = work / 'graph'
    graph.mkdir(mode=0o755)
    coordinates = [(52.517037, 13.388860), (52.529407, 13.397634), (52.523219, 13.428555)]
    nodes = [f'<node id="{i}" lat="{lat}" lon="{lon}" version="1"/>'
             for i, (lat, lon) in enumerate(coordinates, start=1)]
    street = ('<way id="100" version="1"><nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="1"/>'
              '<tag k="highway" v="primary"/><tag k="name" v="Owned route fixture"/></way>')
    (graph / 'routes.osm').write_text('<osm version="0.6">' + ''.join(nodes) + street + '</osm>')
    owner_labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    for suffix, command in [('extract', ['osrm-extract', '-p', '/opt/car.lua', '/graph/routes.osm']),
                            ('contract', ['osrm-contract', '/graph/routes.osrm'])]:
        tool = marker + '_osrm_' + suffix
        docker('create', '--name', tool, *owner_labels, '--network', 'none', '--memory', '800m', '--cpus', '2',
               '--user', f'{os.getuid()}:{os.getgid()}', '--mount', f'type=bind,src={graph},dst=/graph',
               engine, *command, timeout=180)
        created.append(('container', tool))
        docker('start', '-a', tool, timeout=60)
    router = marker + '_osrm'
    docker('create', '--name', router, *owner_labels, '--network', network, '--network-alias', 'gomap-engine',
           '--memory', '512m', '--cpus', '1', '--mount', f'type=bind,src={graph},dst=/graph,readonly',
           engine, 'osrm-routed', '--algorithm', 'ch', '/graph/routes.osrm', timeout=180)
    created.append(('container', router))
    docker('start', router)

    def ssl(*args):
        r = subprocess.run(['openssl', *map(str, args)], capture_output=True, timeout=35)
        if r.returncode:
            raise RuntimeError('Owned GOMap TLS provisioning failed.')

    certificate = work / 'gomap-ca.pem'
    private = work / 'ca.key'
    tls = work / 'tls'
    tls.mkdir(mode=0o700)
    ssl('req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-days', '1', '-subj', '/CN=Owned GOMap CA',
        '-addext', 'basicConstraints=critical,CA:TRUE', '-addext', 'keyUsage=critical,keyCertSign,cRLSign',
        '-keyout', private, '-out', certificate)
    ssl('req', '-new', '-newkey', 'rsa:3072', '-nodes', '-subj', '/CN=gomap', '-keyout', tls / 'server.key',
        '-out', work / 'server.csr')
    extensions = work / 'extensions.conf'
    extensions.write_text('subjectAltName=DNS:gomap\nextendedKeyUsage=serverAuth\nbasicConstraints=critical,CA:FALSE\n')
    ssl('x509', '-req', '-in', work / 'server.csr', '-CA', certificate, '-CAkey', private, '-CAcreateserial',
        '-days', '1', '-sha256', '-extfile', extensions, '-out', tls / 'server.crt')
    certificate.chmod(0o444)
    nginx = work / 'nginx.conf'
    nginx.write_text('''server {
    listen 8443 ssl;
    server_name gomap;
    ssl_certificate /run/gomap/server.crt;
    ssl_certificate_key /run/gomap/server.key;
    location /route/v1/driving/ {
        limit_except GET { deny all; }
        proxy_pass http://gomap-engine:5000;
    }
    location / { return 404; }
}
''')
    gateway = marker + '_gomap'
    docker('create', '--name', gateway, *owner_labels, '--network', network, '--network-alias', 'gomap',
           '--memory', '160m', '--cpus', '1', '--mount', f'type=bind,src={tls},dst=/run/gomap,readonly',
           '--mount', f'type=bind,src={nginx},dst=/etc/nginx/conf.d/default.conf,readonly', proxy, timeout=180)
    created.append(('container', gateway))
    docker('start', gateway)
    addresses = []
    for name in (router, gateway):
        state = json.loads(docker('inspect', name).stdout)[0]
        assert state['Config']['Labels']['oasis.startup.owner'] == marker
        assert set(state['NetworkSettings']['Networks']) == {network} and not state['HostConfig']['PortBindings']
        address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
        assert address.is_private and not address.is_loopback
        addresses.append(address)
    tls_probe = ['curl', '--silent', '--show-error', '--max-time', '5', '--noproxy', '*',
                 '--proto', '=https', '--resolve', f'gomap:8443:{addresses[1]}', '--cacert', str(certificate)]
    for i, (lat, lon) in enumerate(coordinates):
        next_lat, next_lon = coordinates[(i + 1) % len(coordinates)]
        route = f'https://gomap:8443/route/v1/driving/{lon},{lat};{next_lon},{next_lat}'
        deadline = time.monotonic() + 45
        while True:
            result = subprocess.run([*tls_probe, '--fail', route], capture_output=True, timeout=8)
            if not result.returncode:
                break
            if time.monotonic() >= deadline:
                raise RuntimeError('The owned OSRM TLS route did not become ready.')
            time.sleep(1)
        response = json.loads(result.stdout)
        assert response['code'] == 'Ok' and response['routes'][0]['distance'] > 0
        denied = subprocess.run([*tls_probe, '--request', 'POST', '--output', '/dev/null',
                                 '--write-out', '%{http_code}', route], capture_output=True, timeout=8)
        assert denied.returncode == 0 and denied.stdout == b'403'

    owner = str(uuid4())
    fixture = source / 'Scripts/TestHosts/Fixtures/GoMapSandboxSeed/GoMapSandboxSeed.csproj'
    output = build_owned_api_seed(docker, marker, created, work, api_image, fixture, (
        'NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.Common', 'NextGenSoftware.Utilities',
        'NextGenSoftware.OASIS.API.Providers.GOMapOASIS', 'NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage',
    ), 'GoMapSeedReferences')
    cid = marker + '_gomap_keys'
    api = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
    docker('create', '--name', cid, *owner_labels, '--network', 'none', '--entrypoint', 'dotnet', api_image,
           'exec', '--runtimeconfig', api + '.runtimeconfig.json', '--depsfile', api + '.deps.json',
           '/app/GoMapSandboxSeed.dll', owner)
    created.append(('container', cid))
    docker('cp', str(output / 'GoMapSandboxSeed.dll'), cid + ':/app/GoMapSandboxSeed.dll')
    result = docker('start', '-a', cid, timeout=35)
    ids = json.loads(result.stdout)
    assert len(ids) == len(set(ids)) == 3 and all(str(UUID(value)) == value for value in ids)
    return {'ids': ids, 'owner': owner, 'ca': certificate}


def seed_owned_temporal(docker, network, marker, created, directory, api_image, source):
    image = 'docker.io/temporalio/temporal@sha256:b228dadf9cdb6c7c02a1394b89dd76f827aac9760e458fce42f0899a10141225'
    name = marker + '_temporal'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'temporal',
           '--memory', '1024m', '--cpus', '2', image, 'server', 'start-dev', '--ip', '0.0.0.0',
           '--headless', '--db-filename', '/tmp/oasis-temporal.sqlite', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']

    def temporal(*args, check=True):
        return docker('exec', name, 'temporal', *args, '--address', '127.0.0.1:7233', check=check, timeout=15)

    deadline = time.monotonic() + 80
    while temporal('operator', 'cluster', 'health', check=False).returncode:
        if time.monotonic() >= deadline:
            raise RuntimeError('The owned real Temporal service did not become healthy.')
        time.sleep(1)
    runs = {}
    for _ in range(3):
        workflow = str(uuid4())
        temporal('workflow', 'start', '--workflow-id', workflow, '--type', 'OasisSandboxFixture',
                 '--task-queue', 'oasis-sandbox', '--execution-timeout', '10m')
        description = json.loads(temporal('workflow', 'describe', '--workflow-id', workflow, '--output', 'json').stdout)
        state = description['workflowExecutionInfo']
        execution = state['execution']
        if (execution['workflowId'] != workflow or state['type']['name'] != 'OasisSandboxFixture'
                or str(UUID(execution['runId'])) != execution['runId']):
            raise RuntimeError('The owned Temporal server did not acknowledge the exact workflow execution.')
        runs[workflow] = execution['runId']
    assert len(set(runs.values())) == 3
    work = Path(directory) / 'temporal_probe'
    work.mkdir(mode=0o700)
    project = source / 'Scripts/TestHosts/Fixtures/TemporalSandboxProbe/TemporalSandboxProbe.csproj'
    built = build_owned_api_seed(docker, marker, created, work, api_image, project, (
        'Temporalio', 'NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.API.Providers.TemporalOASIS',
        'NextGenSoftware.OASIS.Common',
    ), 'OasisReferences')
    return {'runs': runs, 'owner': str(uuid4()), 'probe': built / 'TemporalSandboxProbe.dll'}


def seed_owned_ipfs(docker, marker, created, directory, api_image, source):
    work = Path(directory) / 'ipfs'
    work.mkdir(mode=0o700)
    fixture = source / 'Scripts/TestHosts/Fixtures/IpfsSandboxSeed'
    built = build_owned_api_seed(docker, marker, created, work, api_image, fixture / 'IpfsSandboxSeed.csproj', (
        'NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.API.DNA', 'NextGenSoftware.OASIS.Common',
        'NextGenSoftware.Utilities', 'NextGenSoftware.OASIS.API.Providers.IPFSOASIS',
    ), 'IpfsSeedReferences')
    key = b64encode(secrets.token_bytes(32)).decode('ascii')
    seed_env = work / 'seed.env'
    with os.fdopen(os.open(seed_env, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as config:
        config.write('OASIS_IPFS_SEED_SCOPE=owned-runner\nOASIS_IPFS_STORAGE_ENCRYPTION_KEY=' + key + '\n')
    name = marker + '_ipfs_seed'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', 'none', '--env-file', str(seed_env),
           '--entrypoint', 'node', api_image, '/app/seed-kubo.cjs')
    created.append(('container', name))
    docker('cp', str(built / 'IpfsSandboxSeed.dll'), name + ':/app/IpfsSandboxSeed.dll')
    docker('cp', str(fixture / 'seed-kubo.cjs'), name + ':/app/seed-kubo.cjs')
    try:
        run = docker('start', '-a', name, check=False, timeout=125)
    finally:
        seed_env.unlink()
    if run.returncode or len(run.stdout) > 120000:
        raise RuntimeError(f'The native Kubo fixture did not produce canonical CAR blocks ({run.returncode}).')
    bundle = json.loads(run.stdout)
    cids = [row['cid'] for row in bundle['blocks']]
    assert len(cids) == len(set(cids)) == 4 and cids[0] == bundle['catalogueCid']
    return {'cids': cids[1:], 'catalogue': cids[0], 'key': key,
            'bundle': json.dumps(bundle, separators=(',', ':'))}


def seed_owned_solid(docker, marker, created, directory, api_image, source):
    work = Path(directory) / 'solid'
    work.mkdir(mode=0o700)
    project = source / 'Scripts/TestHosts/Fixtures/SolidSandboxSeed/SolidSandboxSeed.csproj'
    built = build_owned_api_seed(docker, marker, created, work, api_image, project, (
        'NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.Common',
        'NextGenSoftware.Utilities', 'NextGenSoftware.OASIS.API.Providers.SOLIDOASIS',
        'NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage',
    ), 'SolidSeedReferences')
    key = b64encode(secrets.token_bytes(32)).decode('ascii')
    seed_env = work / 'seed.env'
    with os.fdopen(os.open(seed_env, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as config:
        config.write('OASIS_SOLID_SEED_SCOPE=owned-runner\nOASIS_SOLID_STORAGE_KEY=' + key + '\n')
    name = marker + '_solid_seed'
    api = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', 'none', '--env-file', str(seed_env),
           '--entrypoint', 'dotnet', api_image,
           'exec', '--runtimeconfig', api + '.runtimeconfig.json', '--depsfile', api + '.deps.json',
           '/app/SolidSandboxSeed.dll')
    created.append(('container', name))
    docker('cp', str(built / 'SolidSandboxSeed.dll'), name + ':/app/SolidSandboxSeed.dll')
    try:
        run = docker('start', '-a', name, check=False, timeout=45)
    finally:
        seed_env.unlink()
    bundles = [line.removeprefix('OASIS_SOLID_SEED=') for line in run.stdout.splitlines()
               if line.startswith('OASIS_SOLID_SEED=')]
    if run.returncode or len(bundles) != 1 or len(bundles[0]) > 32768:
        raise RuntimeError('The packaged SOLID codec did not produce the canonical source bundle.')
    seed = json.loads(bundles[0])
    ids = [row['id'] for row in seed['records']]
    assert len(ids) == len(set(ids)) == 3 and all(str(UUID(key_id)) == key_id for key_id in ids)
    return {'ids': ids, 'key': key, 'bundle': bundles[0]}


def seed_owned_oracle(docker, network, marker, created, *, routing_writer=False):
    image = 'docker.io/gvenzl/oracle-free@sha256:d86d09794ae138a8951e97d7ee010778dcd43088e8d0f83a51002abab8c6d7fd'
    name = marker + '_oracle'
    admin_password = 'Aa9' + secrets.token_hex(12)
    owner_password = 'Aa9' + secrets.token_hex(12)
    reader_password = 'Aa9' + secrets.token_hex(12)
    routing_password = 'Aa9' + secrets.token_hex(12)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'oracle', '--memory', '3g', '--cpus', '2',
           '-e', 'ORACLE_PASSWORD=' + admin_password, image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']

    def sql(statement, *, reader=False, writer=False):
        user, password = ('OASIS_READER', reader_password) if reader else ('SYSTEM', admin_password)
        if writer:
            user, password = 'OASIS_ROUTING', routing_password
        script = ('WHENEVER SQLERROR EXIT SQL.SQLCODE\nWHENEVER OSERROR EXIT FAILURE\n'
                  f'CONNECT {user}/"{password}"@//127.0.0.1:1521/FREEPDB1\n'
                  'SET HEADING OFF FEEDBACK OFF ECHO OFF VERIFY OFF PAGESIZE 0 LINESIZE 200\n'
                  + statement + '\nEXIT SUCCESS\n')
        return subprocess.run(['docker', 'exec', '-i', name, 'sqlplus', '-L', '-S', '/nolog'],
                              input=script, text=True, capture_output=True, timeout=40)

    deadline = time.monotonic() + 190
    while True:
        ready = docker('exec', name, 'healthcheck.sh', check=False, timeout=10)
        if not ready.returncode and not sql('SELECT 1 FROM DUAL;').returncode:
            break
        if time.monotonic() >= deadline:
            raise RuntimeError('Owned Oracle Database was not ready.')
        time.sleep(2)
    if routing_writer:
        made = sql(f'CREATE USER OASIS_ROUTING IDENTIFIED BY "{routing_password}" QUOTA 128M ON USERS;\n'
                   'GRANT CREATE SESSION, CREATE TABLE TO OASIS_ROUTING;')
        if made.returncode:
            raise RuntimeError('Owned Oracle routing schema provisioning failed.')
        check = sql("SELECT SYS_CONTEXT('USERENV','CURRENT_USER') FROM DUAL;", writer=True)
        if check.returncode or check.stdout.strip() != 'OASIS_ROUTING':
            raise RuntimeError('Owned Oracle writer did not connect to its allocated schema.')
        return ('User Id=OASIS_ROUTING;Password=' + routing_password
                + ';Data Source=//oracle:1521/FREEPDB1;Pooling=False;Connection Timeout=10')

    steps = [
        f'CREATE USER OASIS_CATALOGUE IDENTIFIED BY "{owner_password}" QUOTA 8M ON USERS;',
        f'CREATE USER OASIS_READER IDENTIFIED BY "{reader_password}";',
        'GRANT CREATE SESSION TO OASIS_READER;',
        'CREATE TABLE OASIS_CATALOGUE.OASIS_HOLONS (ID RAW(16) PRIMARY KEY, PARENT_HOLON_ID RAW(16), '
        'HOLON_TYPE NUMBER(10) DEFAULT 0 NOT NULL, IS_DELETED NUMBER(1) DEFAULT 0 NOT NULL, '
        'CREATED_DATE TIMESTAMP DEFAULT SYSTIMESTAMP NOT NULL, MODIFIED_DATE TIMESTAMP DEFAULT SYSTIMESTAMP NOT NULL, '
        'DATA_JSON CLOB NOT NULL);',
        'CREATE TABLE OASIS_CATALOGUE.OUTSIDE_CATALOGUE (ID RAW(16) PRIMARY KEY);',
    ]
    ids = [uuid4() for _ in range(3)]
    avatar = str(uuid4())
    for index, record_id in enumerate(ids, start=1):
        row = {'Id': str(record_id), 'CreatedByAvatarId': avatar, 'Name': f'Owned Oracle Database record {index}',
               'IsPublic': True, 'IsDeleted': False, 'MetaData': {'DemoSource': 'Owned Oracle Database'}}
        document = json.dumps(row, separators=(',', ':')).replace("'", "''")
        steps.append(f"INSERT INTO OASIS_CATALOGUE.OASIS_HOLONS (ID, DATA_JSON) "
                     f"VALUES (HEXTORAW('{record_id.bytes_le.hex()}'), '{document}');")
    steps.extend(['COMMIT;', 'GRANT READ ON OASIS_CATALOGUE.OASIS_HOLONS TO OASIS_READER;',
                  'CREATE SYNONYM OASIS_READER.OASIS_HOLONS FOR OASIS_CATALOGUE.OASIS_HOLONS;'])
    setup = sql('\n'.join(steps))
    if setup.returncode:
        codes = sorted(set(re.findall(r'ORA-[0-9]{5}', setup.stdout + setup.stderr)))
        raise RuntimeError(f'Owned Oracle Database fixture setup failed with codes {codes}.')
    result = sql("SELECT RAWTOHEX(ID) FROM OASIS_HOLONS WHERE IS_DELETED=0 "
                 "AND JSON_VALUE(DATA_JSON, '$.IsPublic')='true';", reader=True)
    if result.returncode or sorted(result.stdout.split()) != sorted(record_id.bytes_le.hex().upper() for record_id in ids):
        raise RuntimeError('Owned Oracle Database reader could not recover the exact native catalogue.')
    for statement, expected_codes in [
        ('UPDATE OASIS_CATALOGUE.OASIS_HOLONS SET IS_DELETED=1;', {'ORA-01031', 'ORA-00942', 'ORA-41900'}),
        ('SELECT ID FROM OASIS_CATALOGUE.OUTSIDE_CATALOGUE;', {'ORA-00942'}),
    ]:
        denied = sql(statement, reader=True)
        codes = set(re.findall(r'ORA-[0-9]{5}', denied.stdout + denied.stderr))
        if denied.returncode == 0 or not codes.intersection(expected_codes):
            raise RuntimeError(f'Owned Oracle Database reader needs native permission-denied evidence '
                               f'(exit {denied.returncode}; codes {sorted(codes)}).')
    return {'ids': [str(record_id) for record_id in ids], 'password': reader_password}


def seed_owned_memcached(docker, network, marker, created):
    image = 'docker.io/library/memcached@sha256:462fa779babc9b64a235a69dd843cb79fb3591f229ee1f3ff6cb2ca058d8a759'
    name = marker + '_memcached'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'memcached',
           '--memory', '192m', '--cpus', '1', image, 'memcached', '-m', '32', '-U', '0',
           '-B', 'binary', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(opcode, key='', value=b'', extras=b''):
        import struct

        key = key.encode()
        body = extras + key + value
        opaque = secrets.randbits(32)
        frame = struct.pack('!BBHBBHIIQ', 0x80, opcode, len(key), len(extras), 0, 0, len(body), opaque, 0)
        with socket.create_connection((str(address), 11211), timeout=5) as connection:
            connection.sendall(frame + body)
            with connection.makefile('rb') as response:
                magic, received, key_size, extras_size, _, status, size, ack, cas = struct.unpack(
                    '!BBHBBHIIQ', response.read(24))
                if magic != 0x81 or received != opcode or ack != opaque or size > 65536:
                    raise RuntimeError('Owned Memcached native frame did not match its request.')
                payload = response.read(size)
                if len(payload) != size or size < key_size + extras_size or status != 0:
                    raise RuntimeError(f'Owned Memcached native operation failed with status {status}.')
                return cas, payload[extras_size + key_size:]

    deadline = time.monotonic() + 45
    while True:
        try:
            _, version = request(0x0B)
            if version.decode() != '1.6.39':
                raise ValueError('Unexpected Memcached native server version.')
            break
        except OSError:
            if time.monotonic() >= deadline:
                raise
            time.sleep(1)
    import struct

    avatar = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    snapshot = {}
    # Enyim's UTF-8 string type flag and zero TTL match the existing provider writes.
    set_flags = struct.pack('!II', 0x112, 0)
    for index, record_id in enumerate(ids, start=1):
        row = {'id': record_id, 'createdByAvatarId': avatar, 'name': f'Owned Memcached record {index}',
               'isPublic': True, 'isDeleted': False, 'metaData': {'DemoSource': 'Owned Memcached'}}
        content = json.dumps(row, separators=(',', ':')).encode()
        key = 'holon:' + record_id
        request(0x01, key, content, set_flags)
        cas, observed = request(0x00, key)
        if cas == 0 or observed != content:
            raise RuntimeError('The native Memcached state did not acknowledge the exact record and CAS.')
        snapshot[key] = (cas, sha256(content).hexdigest())
    return {'ids': ids, 'snapshot': snapshot, 'request': request}


def seed_owned_ravendb(docker, network, marker, created, directory):
    image = 'docker.io/ravendb/ravendb@sha256:92bd726e9d0031f48c8203c9be660c9f9b361ff11b6b352a17ca4a861e366471'
    name = marker + '_ravendb'
    work = Path(directory) / 'ravendb'
    work.mkdir(mode=0o700)
    volume = marker + '_ravendb_data'
    docker('volume', 'create', '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt', volume)
    created.append(('volume', volume))

    def ssl(*args):
        result = subprocess.run(['openssl', *map(str, args)], capture_output=True, timeout=35)
        if result.returncode:
            raise RuntimeError('Owned RavenDB certificate setup failed.')
        return result.stdout

    ca_pem = work / 'ca.pem'
    ca_key = work / 'ca.key'
    ssl('req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-days', '1', '-subj', '/CN=Owned RavenDB CI CA',
        '-addext', 'basicConstraints=critical,CA:TRUE', '-addext', 'keyUsage=critical,keyCertSign,cRLSign',
        '-keyout', ca_key, '-out', ca_pem)
    for role, usage in [('ravendb', 'serverAuth,clientAuth'), ('oasis_reader', 'clientAuth')]:
        stem = work / role
        config = stem.with_suffix('.conf')
        config.write_text('basicConstraints=critical,CA:FALSE\nkeyUsage=digitalSignature,keyEncipherment\n'
                          f'extendedKeyUsage={usage}\n' +
                          ('subjectAltName=DNS:ravendb\n' if role == 'ravendb' else ''))
        ssl('req', '-new', '-newkey', 'rsa:3072', '-nodes', '-subj', '/CN=' + role,
            '-keyout', stem.with_suffix('.key'), '-out', stem.with_suffix('.csr'))
        ssl('x509', '-req', '-in', stem.with_suffix('.csr'), '-CA', ca_pem, '-CAkey', ca_key, '-CAcreateserial',
            '-days', '1', '-sha256', '-extfile', config, '-out', stem.with_suffix('.pem'))
        ssl('pkcs12', '-export', '-out', stem.with_suffix('.pfx'), '-inkey', stem.with_suffix('.key'),
            '-in', stem.with_suffix('.pem'), '-certfile', ca_pem, '-passout', 'pass:')
    config = work / 'settings.json'
    config.write_text(json.dumps({
        'ServerUrl': 'https://0.0.0.0:8080', 'PublicServerUrl': 'https://ravendb:8080',
        'ServerUrl.Tcp': 'tcp://0.0.0.0:38888', 'Setup.Mode': 'None',
        'Security.Certificate.Path': '/run/server.pfx', 'DataDir': '/var/lib/ravendb/data',
        'Logs.Path': '/var/lib/ravendb/data/logs', 'AuditLogs.Path': '/var/lib/ravendb/data/audit',
        'License.Eula.Accepted': True,
    }))
    docker('create', '--name', name, '--hostname', 'ravendb', '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'ravendb',
           '--memory', '1600m', '--cpus', '2', '--user', 'root',
           '--workdir', '/var/lib/ravendb/data', '-e', 'HOME=/var/lib/ravendb/data',
           '--mount', f'type=bind,src={work / "ravendb.pfx"},dst=/run/server.pfx,readonly',
           '--mount', f'type=bind,src={config},dst=/etc/ravendb/settings.json,readonly',
           '--mount', f'type=volume,src={volume},dst=/var/lib/ravendb/data',
           '--entrypoint', '/usr/lib/ravendb/server/Raven.Server', image,
           '--config-path', '/etc/ravendb/settings.json', '--non-interactive', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, body=None, *, reader=False, statuses=(200,)):
        credential = work / ('oasis_reader' if reader else 'ravendb')
        args = ['curl', '--silent', '--show-error', '--max-time', '10', '--noproxy', '*', '--proto', '=https',
                '--resolve', f'ravendb:8080:{address}', '--cacert', str(ca_pem),
                '--cert', str(credential.with_suffix('.pem')), '--key', str(credential.with_suffix('.key')),
                '--request', method, '--write-out', '\n%{http_code}', 'https://ravendb:8080' + route]
        if body is not None:
            args.extend(['--header', 'Content-Type: application/json', '--data-binary', '@-'])
        result = subprocess.run(args, input=json.dumps(body) if body is not None else None,
                                text=True, capture_output=True, timeout=15)
        if result.returncode:
            raise OSError(f'Owned RavenDB verified TLS request failed (curl exit {result.returncode}): '
                          f'{result.stderr.strip()[:220]}')
        raw, _, status = result.stdout.rpartition('\n')
        if len(raw) > 262144 or int(status) not in statuses:
            raise RuntimeError(f'Owned RavenDB operation {method} failed with HTTP {status}.')
        return json.loads(raw) if raw and int(status) // 100 == 2 else None

    deadline = time.monotonic() + 90
    while True:
        try:
            request('GET', '/build/version')
            break
        except (OSError, RuntimeError) as failure:
            if time.monotonic() >= deadline:
                state = json.loads(docker('inspect', name).stdout)[0]['State']
                logs = docker('logs', '--tail', '30', name, check=False, timeout=10)
                categories = re.findall(r'\b\w+(?:Exception|Error)\b|permission denied|unknown option',
                                        logs.stdout + logs.stderr, re.IGNORECASE)
                raise RuntimeError(f'Owned RavenDB was unavailable (engine {state["Status"]}; '
                                   f'exit {state["ExitCode"]}; categories {categories[:10]}): {failure}') from None
            time.sleep(1)
    for database in ('oasis', 'outside'):
        request('PUT', f'/admin/databases?name={database}&replicationFactor=1&raft-request-id={uuid4()}',
                {'DatabaseName': database, 'Settings': {}}, statuses=(200, 201))
    reader_der = ssl('x509', '-in', work / 'oasis_reader.pem', '-outform', 'DER')
    request('PUT', f'/admin/certificates?raft-request-id={uuid4()}',
            {'Name': 'owned-sandbox-reader', 'Certificate': b64encode(reader_der).decode(),
             'SecurityClearance': 'ValidUser', 'Permissions': {'oasis': 'Read'}}, statuses=(200, 201, 204))
    avatar = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    for index, record_id in enumerate(ids, start=1):
        key = 'OasisHolons/' + record_id
        label = f'Owned RavenDB record {index}'
        row = {'Id': record_id, 'CreatedByAvatarId': avatar, 'Name': label, 'IsPublic': True, 'IsDeleted': False,
               'MetaData': {'DemoSource': 'Owned RavenDB'}}
        doc = {'Id': key, 'ParentHolonId': str(UUID(int=0)), 'HolonType': 0, 'IsDeleted': False,
               'CqlName': label, 'CqlDescription': '', 'CqlContentVersion': 1, 'DataJson': json.dumps(row),
               '@metadata': {'@collection': 'HolonDocs'}}
        route = '/databases/oasis/docs?id=' + key
        request('PUT', route, doc, statuses=(200, 201))
        observed = request('GET', route, reader=True)['Results']
        if len(observed) != 1 or json.loads(observed[0]['DataJson']) != row:
            raise RuntimeError('RavenDB read-only certificate did not recover the native record.')
    request('DELETE', '/databases/oasis/docs?id=OasisHolons/' + ids[0], reader=True, statuses=(401, 403))
    request('GET', '/databases/outside/stats', reader=True, statuses=(401, 403))
    reader_pfx = work / 'oasis_reader.pfx'
    # Only the restricted client credential enters the isolated WebAPI container.
    reader_pfx.chmod(0o444)
    ca_pem.chmod(0o444)
    return {'ids': ids, 'reader': reader_pfx, 'ca': ca_pem}


def seed_owned_weaviate(docker, network, marker, created):
    image = 'docker.io/semitechnologies/weaviate@sha256:7f435fea6cb3d1b7b053079dbd7e2e69535e3962f74c6f46d3f930478c3de42d'
    name = marker + '_weaviate'
    admin_key = secrets.token_hex(32)
    reader_key = secrets.token_hex(32)
    docker('create', '--name', name, '--hostname', 'weaviate', '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'weaviate',
           '--memory', '1600m', '--cpus', '2', '-e', 'AUTHENTICATION_ANONYMOUS_ACCESS_ENABLED=false',
           '-e', 'AUTHENTICATION_APIKEY_ENABLED=true', '-e', 'AUTHENTICATION_APIKEY_ALLOWED_KEYS=' + admin_key + ',' + reader_key,
           '-e', 'AUTHENTICATION_APIKEY_USERS=oasis_admin,oasis_reader', '-e', 'AUTHORIZATION_RBAC_ENABLED=true',
           '-e', 'AUTHORIZATION_RBAC_ROOT_USERS=oasis_admin', '-e', 'DISABLE_GRAPHQL=true',
           '-e', 'DISABLE_TELEMETRY=true', '-e', 'API_BASED_MODULES_DISABLED=true', '-e', 'DEFAULT_VECTORIZER_MODULE=none',
           '-e', 'PERSISTENCE_DATA_PATH=/var/lib/weaviate', '-e', 'CLUSTER_HOSTNAME=weaviate',
           '-e', 'RAFT_JOIN=weaviate', '-e', 'RAFT_BOOTSTRAP_EXPECT=1',
           '-e', 'GOMAXPROCS=2', '-e', 'GOMEMLIMIT=1GiB', image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, path, body=None, *, key=admin_key, statuses=(200,)):
        headers = {'Authorization': 'Bearer ' + key, 'Content-Type': 'application/json'}
        with closing(HTTPConnection(str(address), 8080, timeout=8)) as connection:
            connection.request(method, path, body=None if body is None else json.dumps(body), headers=headers)
            with connection.getresponse() as response:
                data = response.read(131073)
                if len(data) > 131072 or response.status not in statuses:
                    raise RuntimeError(f'Owned Weaviate operation {method} failed with HTTP {response.status}.')
                return json.loads(data) if data and response.status // 100 == 2 else None

    deadline = time.monotonic() + 100
    while True:
        try:
            if request('GET', '/v1/meta')['version'] != '1.39.8':
                raise ValueError('Unexpected Weaviate native engine version.')
            request('GET', '/v1/schema')
            break
        except (OSError, HTTPException, RuntimeError):
            if time.monotonic() >= deadline:
                raise
            time.sleep(1)
    name = 'OasisHolon'
    created_status = (200, 201)
    properties = [{'name': column, 'dataType': [datatype]} for column, datatype in
                  [('parentHolonId', 'text'), ('holonType', 'int'), ('isDeleted', 'boolean'), ('dataJson', 'text')]]
    request('POST', '/v1/schema', {'class': name, 'vectorizer': 'none', 'properties': properties},
            statuses=created_status)
    request('POST', '/v1/schema', {'class': 'OutsideCatalogue', 'vectorizer': 'none',
                                  'properties': [{'name': 'label', 'dataType': ['text']}]}, statuses=created_status)
    ids = [str(uuid4()) for _ in range(3)]
    avatar = str(uuid4())
    outside_id = str(uuid4())
    request('POST', '/v1/objects', {'class': 'OutsideCatalogue', 'id': outside_id,
                                   'properties': {'label': 'Outside the reader scope'}}, statuses=created_status)
    for index, record_id in enumerate(ids, start=1):
        row = {'Id': record_id, 'CreatedByAvatarId': avatar, 'Name': f'Owned Weaviate record {index}',
               'IsPublic': True, 'IsDeleted': False, 'MetaData': {'DemoSource': 'Owned Weaviate'}}
        request('POST', '/v1/objects', {'class': name, 'id': record_id,
                                       'properties': {'parentHolonId': str(UUID(int=0)), 'holonType': 0,
                                                      'isDeleted': False, 'dataJson': json.dumps(row)}},
                statuses=created_status)
    role = 'OasisCatalogueReader'
    request('POST', '/v1/authz/roles', {'name': role, 'permissions': [
        {'action': 'read_collections', 'collections': {'collection': name}},
        {'action': 'read_data', 'data': {'collection': name, 'tenant': '*', 'object': '*'}},
    ]}, statuses=created_status)
    request('POST', '/v1/authz/users/oasis_reader/assign', {'roles': [role], 'userType': 'db'}, statuses=(200, 204))
    for record_id in ids:
        row = request('GET', f'/v1/objects/{name}/{record_id}', key=reader_key)
        if row['id'] != record_id or row['properties']['isDeleted']:
            raise RuntimeError('Weaviate reader did not recover the native catalogue.')
    request('DELETE', f'/v1/objects/{name}/{ids[0]}', key=reader_key, statuses=(403,))
    request('GET', f'/v1/objects/OutsideCatalogue/{outside_id}', key=reader_key, statuses=(403,))
    return {'ids': ids, 'key': reader_key}


def seed_owned_influxdb(docker, network, marker, created):
    image = 'docker.io/library/influxdb@sha256:b8d940ca9376f85118260f5b6bd236b8a00b1749c3350c5578d4cde8e27f31f2'
    name = marker + '_influxdb'
    operator_token = secrets.token_hex(48)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'influxdb',
           '--memory', '1100m', '--cpus', '2', '-e', 'DOCKER_INFLUXDB_INIT_MODE=setup',
           '-e', 'DOCKER_INFLUXDB_INIT_USERNAME=oasis_admin',
           '-e', 'DOCKER_INFLUXDB_INIT_PASSWORD=' + secrets.token_hex(32),
           '-e', 'DOCKER_INFLUXDB_INIT_ORG=oasis', '-e', 'DOCKER_INFLUXDB_INIT_BUCKET=public_catalogue',
           '-e', 'DOCKER_INFLUXDB_INIT_ADMIN_TOKEN=' + operator_token, image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']

    def influx(*args, token=operator_token, feed=None):
        return subprocess.run(['docker', 'exec', '-i', '-e', 'INFLUX_TOKEN=' + token, name, 'influx',
                               *args, '--host', 'http://influxdb:8086', '--org', 'oasis'],
                              input=feed, text=True, capture_output=True, timeout=20)

    deadline = time.monotonic() + 75
    while True:
        buckets = influx('bucket', 'list', '--name', 'public_catalogue', '--json')
        if not buckets.returncode:
            bucket_id = next(bucket['id'] for bucket in json.loads(buckets.stdout)
                             if bucket['name'] == 'public_catalogue')
            break
        if time.monotonic() >= deadline:
            raise RuntimeError('Owned InfluxDB engine was not ready.')
        time.sleep(1)
    outside = influx('bucket', 'create', '--name', 'outside_catalogue')
    if outside.returncode:
        raise RuntimeError('Owned InfluxDB could not create the out-of-scope bucket.')
    ids = [str(uuid4()) for _ in range(3)]
    avatar = str(uuid4())
    points = []
    for index, record_id in enumerate(ids, start=1):
        row = {'Id': record_id, 'CreatedByAvatarId': avatar, 'Name': f'Owned InfluxDB record {index}',
               'IsPublic': True, 'IsDeleted': False, 'MetaData': {'DemoSource': 'Owned InfluxDB'}}
        document = json.dumps(json.dumps(row, separators=(',', ':')))
        points.append(f'oasis_holons,id={record_id},parent_holon_id={UUID(int=0)},holon_type=Holon '
                      f'is_deleted=false,data_json={document} {time.time_ns()}')
    seeded = influx('write', '--bucket', 'public_catalogue', '--precision', 'ns', '--file', '/dev/stdin',
                    feed='\n'.join(points) + '\n')
    created_reader = influx('auth', 'create', '--description', 'owned browser bucket reader',
                            '--read-bucket', bucket_id, '--json')
    if seeded.returncode or created_reader.returncode:
        raise RuntimeError('Owned InfluxDB could not seed native records and provision the bucket reader.')
    reader = json.loads(created_reader.stdout)['token']
    select = 'from(bucket: "{bucket}") |> range(start: -1h) |> filter(fn: (r) => r._field == "data_json")'
    def query(bucket):
        return influx('query', '--raw', '--file', '/dev/stdin',
                      token=reader, feed=select.replace('{bucket}', bucket))

    rows = query('public_catalogue')
    found = sum(record_id in rows.stdout for record_id in ids)
    if rows.returncode or found != len(ids):
        detail = re.findall(r'unauthorized|forbidden|not authorized|unknown flag|invalid|error',
                            rows.stderr, re.IGNORECASE)
        raise RuntimeError(f'Owned InfluxDB reader recovered {found}/{len(ids)} native rows '
                           f'(exit {rows.returncode}; categories {detail[:8]}).')
    mutations = influx('write', '--bucket', 'public_catalogue', '--file', '/dev/stdin',
                       token=reader, feed='mutation value=1\n')
    scope = query('outside_catalogue')
    if not all(result.returncode and re.search(r'unauthorized|forbidden|not authorized|could not find bucket',
                                               result.stderr, re.IGNORECASE)
               for result in (mutations, scope)):
        raise RuntimeError('Owned InfluxDB reader needs native permission-denied evidence.')
    return {'ids': ids, 'token': reader}


def seed_owned_clickhouse(docker, network, marker, created):
    image = 'docker.io/clickhouse/clickhouse-server@sha256:b627d7a9bc0e0c1bac26cdbe9d2fc6316faa29c5d8a174f28f5abd57d0fa6ba2'
    name = marker + '_clickhouse'
    admin_password = secrets.token_hex(32)
    reader_password = secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'clickhouse',
           '--memory', '1536m', '--cpus', '2', '--ulimit', 'nofile=262144:262144',
           '-e', 'CLICKHOUSE_USER=oasis_admin', '-e', 'CLICKHOUSE_PASSWORD=' + admin_password,
           '-e', 'CLICKHOUSE_DEFAULT_ACCESS_MANAGEMENT=1', image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']

    def sql(statement, *, reader=False):
        user = 'oasis_reader' if reader else 'oasis_admin'
        password = reader_password if reader else admin_password
        return subprocess.run(['docker', 'exec', '-i', name, 'clickhouse-client', '--host', '127.0.0.1',
                               '--user', user, '--password', password, '--multiquery', '--format', 'TSVRaw'],
                              input=statement, text=True, capture_output=True, timeout=20)

    deadline = time.monotonic() + 75
    while sql('SELECT 1;').returncode:
        if time.monotonic() >= deadline:
            raise RuntimeError('Owned ClickHouse engine was not ready.')
        time.sleep(1)
    ids = [str(uuid4()) for _ in range(3)]
    owner = str(uuid4())
    steps = [
        'CREATE DATABASE oasis;',
        'CREATE TABLE oasis.holons (id UUID, parent_holon_id UUID, holon_type String, '
        'is_deleted UInt8, data_json String, _version UInt64 DEFAULT toUnixTimestamp64Milli(now64())) '
        'ENGINE = ReplacingMergeTree(_version) ORDER BY id;',
        'CREATE TABLE oasis.outside_catalogue (id UUID) ENGINE = MergeTree ORDER BY id;',
        "CREATE USER oasis_reader IDENTIFIED WITH sha256_password BY '" + reader_password + "' SETTINGS readonly = 2;",
        'GRANT SELECT ON oasis.holons TO oasis_reader;',
    ]
    for index, record_id in enumerate(ids, start=1):
        row = {'Id': record_id, 'CreatedByAvatarId': owner, 'Name': f'Owned ClickHouse record {index}',
               'IsPublic': True, 'IsDeleted': False, 'MetaData': {'DemoSource': 'Owned ClickHouse'}}
        data = json.dumps(row, separators=(',', ':'))
        steps.append(f"INSERT INTO oasis.holons (id, is_deleted, data_json) VALUES ('{record_id}', 0, '{data}');")
    if sql('\n'.join(steps)).returncode:
        raise RuntimeError('Owned ClickHouse catalogue or reader setup failed.')
    read = sql("SELECT toString(id) FROM oasis.holons FINAL WHERE JSONExtractBool(data_json,'IsPublic') ORDER BY id "
               "SETTINGS max_execution_time=15, max_result_rows=101, result_overflow_mode='throw';", reader=True)
    if read.returncode or sorted(read.stdout.splitlines()) != sorted(ids):
        raise RuntimeError('Owned ClickHouse reader could not recover the exact native catalogue.')
    for statement in [
        f"INSERT INTO oasis.holons (id, is_deleted, data_json) VALUES ('{ids[0]}', 0, '{{}}');",
        'SELECT id FROM oasis.outside_catalogue;',
    ]:
        denied = sql(statement, reader=True)
        if denied.returncode == 0 or not re.search(r'ACCESS_DENIED|READONLY', denied.stderr):
            raise RuntimeError('Owned ClickHouse reader needs native permission-denied evidence.')
    return {'ids': ids, 'password': reader_password}


def seed_owned_cockroach(docker, network, marker, created, directory):
    import shutil

    image = 'docker.io/cockroachdb/cockroach@sha256:736a42385c600673d034e0be6c4475d55975eaa6a7b5a57114b0dadbe2fac511'
    name = marker + '_cockroach'
    work = Path(directory) / 'cockroach'
    work.mkdir(mode=0o700)
    admin = work / 'admin'
    admin.mkdir(mode=0o700)
    server = work / 'server'
    server.mkdir(mode=0o755)
    user = f'{os.getuid()}:{os.getgid()}'
    owned = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt', '--user', user]
    admin_mount = f'type=bind,src={admin},dst=/certs'
    for command in [
        ['create-ca'],
        ['create-node', 'cockroach', 'localhost', '127.0.0.1'],
        ['create-client', 'root'],
    ]:
        docker('run', '--rm', *owned, '--network', 'none', '--mount', admin_mount, image,
               'cert', *command, '--certs-dir=/certs', '--ca-key=/certs/ca.key', timeout=180)
    for filename in ('ca.crt', 'node.crt', 'node.key'):
        shutil.move(admin / filename, server / filename)
    shutil.copy2(server / 'ca.crt', admin / 'ca.crt')
    data = work / 'data'
    data.mkdir(mode=0o700)
    reader_cert = work / 'reader-ca.crt'
    shutil.copy2(server / 'ca.crt', reader_cert)
    reader_cert.chmod(0o644)
    reader_mount = f'type=bind,src={reader_cert},dst=/reader-ca.crt,readonly'

    docker('create', '--name', name, *owned, '--hostname', 'cockroach', '--network', network,
           '--network-alias', 'cockroach',
           '--memory', '1536m', '--cpus', '2',
           '--mount', f'type=bind,src={server},dst=/certs,readonly',
           '--mount', f'type=bind,src={data},dst=/cockroach/cockroach-data',
           image, 'start', '--certs-dir=/certs', '--listen-addr=0.0.0.0:26257',
           '--store=path=/cockroach/cockroach-data', '--advertise-addr=cockroach:26257', '--join=cockroach:26257',
           '--http-addr=0.0.0.0:8080', '--cache=128MiB',
           '--max-sql-memory=128MiB', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    assert not state['HostConfig']['PortBindings']

    def sql(statement, *, reader=False):
        if reader:
            url = (f'postgresql://oasis_reader:{password}@cockroach:26257/oasis_cockroach'
                   '?sslmode=verify-full&sslrootcert=/reader-ca.crt')
            connect = ['--mount', reader_mount]
            options = ['--url', url]
        else:
            connect = ['--mount', admin_mount + ',readonly']
            options = ['--url', 'postgresql://root@cockroach:26257/defaultdb?sslmode=verify-full'
                       '&sslrootcert=/certs/ca.crt&sslcert=/certs/client.root.crt&sslkey=/certs/client.root.key']
        return subprocess.run(['docker', 'run', '--rm', '-i', *owned, '--network', network, *connect,
                               image, 'sql', '--format=csv', *options],
                              input=statement, text=True, capture_output=True, timeout=20)

    password = secrets.token_hex(32)
    deadline = time.monotonic() + 90
    while True:
        initialized = docker('run', '--rm', *owned, '--network', network, '--mount', admin_mount + ',readonly',
                             image, 'init', '--host=cockroach:26257', '--certs-dir=/certs',
                             check=False, timeout=15)
        if not initialized.returncode or 'already been initialized' in initialized.stderr:
            break
        state = json.loads(docker('inspect', name).stdout)[0]['State']
        if not state['Running'] or time.monotonic() >= deadline:
            logs = docker('logs', '--tail', '20', name, check=False, timeout=10)
            details = [line[:300] for line in (logs.stdout + logs.stderr).splitlines()
                       if re.search('fatal|error|permission|cannot', line, re.I)]
            raise RuntimeError(f'Owned CockroachDB cluster could not initialize: {details[-8:]}.')
        time.sleep(1)
    while (ready := sql('SELECT 1;')).returncode:
        state = json.loads(docker('inspect', name).stdout)[0]['State']
        if not state['Running'] or time.monotonic() >= deadline:
            logs = docker('logs', '--tail', '35', name, check=False, timeout=10)
            lines = (logs.stdout + '\n' + logs.stderr).splitlines()
            failures = [line[:300] for line in lines if re.search('fatal|error|permission|cannot', line, re.I)]
            raise RuntimeError(f'Owned CockroachDB TLS was not ready (engine exit {state["ExitCode"]}): {failures[-8:]}.')
        time.sleep(1)
    ids = [str(uuid4()) for _ in range(3)]
    avatar = str(uuid4())
    steps = [
        'CREATE DATABASE oasis_cockroach;',
        'USE oasis_cockroach;',
        'CREATE TABLE public.oasis_holons (id uuid PRIMARY KEY, parent_holon_id uuid, '
        'holon_type int NOT NULL DEFAULT 0, is_deleted bool NOT NULL DEFAULT false, '
        'created_date timestamptz NOT NULL DEFAULT now(), modified_date timestamptz NOT NULL DEFAULT now(), '
        'data_json text NOT NULL);',
        'CREATE TABLE public.outside_catalogue (id uuid PRIMARY KEY);',
        "CREATE USER oasis_reader WITH PASSWORD '" + password + "';",
        'GRANT CONNECT ON DATABASE oasis_cockroach TO oasis_reader;',
        'REVOKE CREATE ON SCHEMA public FROM public;',
        'GRANT USAGE ON SCHEMA public TO oasis_reader;',
        'GRANT SELECT ON TABLE public.oasis_holons TO oasis_reader;',
    ]
    for index, record_id in enumerate(ids, start=1):
        row = {'Id': record_id, 'CreatedByAvatarId': avatar, 'Name': f'Owned CockroachDB record {index}',
               'IsPublic': True, 'IsDeleted': False, 'MetaData': {'DemoSource': 'Owned CockroachDB'}}
        document = json.dumps(row, separators=(',', ':')).replace("'", "''")
        steps.append(f"INSERT INTO public.oasis_holons (id, data_json) VALUES ('{record_id}', '{document}');")
    if sql('\n'.join(steps)).returncode:
        raise RuntimeError('Owned CockroachDB source or reader setup failed.')
    selected = sql("SELECT id FROM public.oasis_holons WHERE data_json::jsonb->>'IsPublic' = 'true' ORDER BY id;",
                   reader=True)
    if selected.returncode or selected.stdout.splitlines() != ['id', *sorted(ids)]:
        raise RuntimeError('Owned CockroachDB reader could not recover its native catalogue over verified TLS.')
    for statement in [
        'UPDATE public.oasis_holons SET is_deleted = true;',
        'SELECT id FROM public.outside_catalogue;',
    ]:
        denied = sql(statement, reader=True)
        if denied.returncode == 0 or '42501' not in denied.stderr:
            raise RuntimeError('Owned CockroachDB reader needs native permission-denied evidence.')
    return {'ids': ids, 'password': password, 'certificate': reader_cert}


def seed_owned_sqlserver(docker, network, marker, created, *, routing_writer=False):
    image = 'mcr.microsoft.com/mssql/server@sha256:46e454273ee7f971f804cfc367b2f0aeaafd258f65b77d34ac6acca85fcb8bc9'
    name = marker + '_sqlserver'
    writer, reader = ('Owned1!Aa-' + secrets.token_hex(26) for _ in range(2))
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'sqlserver', '--memory', '2560m', '--cpus', '2',
           '-e', 'ACCEPT_EULA=Y', '-e', 'MSSQL_PID=Developer', '-e', 'MSSQL_SA_PASSWORD=' + writer,
           '-e', 'MSSQL_MEMORY_LIMIT_MB=1728', image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    addr = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert addr.is_private and not addr.is_loopback

    def execute(statement, user='sa', password=writer, database='master'):
        return docker('exec', '--env', 'SQLCMDPASSWORD=' + password, name, '/opt/mssql-tools18/bin/sqlcmd',
                      '-C', '-b', '-S', 'localhost', '-U', user, '-l', '4', '-d', database, '-h', '-1', '-W',
                      '-Q', 'SET NOCOUNT ON;\n' + statement, check=False, timeout=14)

    deadline = time.monotonic() + 70
    while execute('SELECT 1').returncode:
        if time.monotonic() >= deadline:
            raise RuntimeError('The owned SQL Server engine did not reach readiness.')
        time.sleep(1)

    if routing_writer:
        database = 'oasis_routing'
        if execute('CREATE DATABASE oasis_routing;').returncode:
            raise RuntimeError('The owned SQL Server routing database was not created.')
        password = 'Owned1!Aa-' + secrets.token_hex(26)
        if execute(f"CREATE LOGIN oasis_routing_writer WITH PASSWORD = '{password}';").returncode:
            raise RuntimeError('The owned SQL Server routing login was not created.')
        rights = ('CREATE USER oasis_routing_writer FOR LOGIN oasis_routing_writer; '
                  'ALTER ROLE db_owner ADD MEMBER oasis_routing_writer;')
        if execute(rights, database=database).returncode:
            raise RuntimeError('The owned SQL Server writer was not confined to its disposable database.')
        if execute('SELECT DB_NAME();', 'oasis_routing_writer', password, database).stdout.strip() != database:
            raise RuntimeError('The owned SQL Server routing writer did not connect to its database.')
        return 'Server=sqlserver,1433;Database=oasis_routing;User ID=oasis_routing_writer;Password=' + password + ';Encrypt=True;TrustServerCertificate=True'

    # The login is isolated to the fixture and has select permission only on the teaching table.
    if execute('CREATE DATABASE oasis_sandbox;').returncode:
        raise RuntimeError('The owned SQL Server database was not created.')
    login = f"CREATE LOGIN oasis_reader WITH PASSWORD = '{reader}';"
    if execute(login).returncode:
        raise RuntimeError('The owned SQL Server reader login was not created.')
    database = 'oasis_sandbox'
    commands = [
        'CREATE TABLE dbo.OASISHolons (Id UNIQUEIDENTIFIER PRIMARY KEY, DataJson NVARCHAR(MAX) NOT NULL, IsDeleted BIT NOT NULL);',
        'CREATE TABLE dbo.Other (Id UNIQUEIDENTIFIER PRIMARY KEY);',
        'CREATE USER oasis_reader FOR LOGIN oasis_reader;',
        'GRANT SELECT ON dbo.OASISHolons TO oasis_reader;',
    ]
    ids = [str(uuid4()) for _ in range(3)]
    actor = str(uuid4())
    for index, identity in enumerate(ids):
        row = {'id': identity, 'createdByAvatarId': actor, 'isPublic': True, 'isDeleted': False,
               'name': f'Owned SQL Server record {index + 1}'}
        document = json.dumps(row, separators=(',', ':')).replace("'", "''")
        commands.append(f"INSERT INTO dbo.OASISHolons VALUES ('{identity}', N'{document}', 0);")
    seeded = execute('\n'.join(commands), database=database)
    assert seeded.returncode == 0
    authorized = execute('SELECT LOWER(CONVERT(VARCHAR(36), Id)) FROM dbo.OASISHolons ORDER BY LOWER(CONVERT(VARCHAR(36), Id));',
                         'oasis_reader', reader, database)
    assert authorized.returncode == 0 and [v.strip() for v in authorized.stdout.splitlines() if v.strip()] == sorted(ids)
    denied = execute(f"INSERT INTO dbo.OASISHolons VALUES ('{uuid4()}', N'{{}}', 0);", 'oasis_reader', reader, database)
    outside = execute('SELECT Id FROM dbo.Other;', 'oasis_reader', reader, database)
    for result in (denied, outside):
        assert result.returncode != 0 and 'permission was denied' in (result.stdout + result.stderr).lower()
    return {'ids': ids, 'password': reader}


def seed_owned_duckdb(docker, marker, created, directory):
    from gzip import compress

    image = 'docker.io/duckdb/duckdb@sha256:4a13cfeb742e7372fd51c953a928aa64ca3a39f2f23b63e4e5f1d7af0079b5c4'
    work = Path(directory) / 'duckdb-source'
    work.mkdir(mode=0o700)
    ids = [str(uuid4()) for _ in range(3)]
    actor = str(uuid4())
    statements = ["CREATE TABLE oasis_holons (id VARCHAR PRIMARY KEY, doc VARCHAR NOT NULL);"]
    for index, identity in enumerate(ids):
        row = {'Id': identity, 'Name': f'Owned DuckDB record {index + 1}', 'CreatedByAvatarId': actor,
               'IsPublic': True, 'IsDeleted': False, 'MetaData': {'DemoSource': 'Owned DuckDB'}}
        document = json.dumps(row, separators=(',', ':')).replace("'", "''")
        statements.append(f"INSERT INTO oasis_holons VALUES ('{identity}', '{document}');")
    statements.append('CHECKPOINT;')

    def run(suffix, readonly, statement):
        name = marker + '_duckdb_' + suffix
        mode = ',readonly' if readonly else ''
        options = ['-bail', '-csv', '-noheader']
        if readonly:
            options.append('-readonly')
        docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
               '--network', 'none', '--user', f'{os.getuid()}:{os.getgid()}',
               '--mount', f'type=bind,src={work},dst=/source{mode}', '--entrypoint', '/duckdb', image,
               *options, '/source/source.duckdb', '-c', statement, timeout=120)
        created.append(('container', name))
        return docker('start', '-a', name, check=False, timeout=35)

    writer = run('writer', False, '\n'.join(statements))
    if writer.returncode:
        raise RuntimeError(f'The version-matched DuckDB writer failed ({writer.returncode}): {writer.stderr[-600:]}')
    source = work / 'source.duckdb'
    if not source.is_file() or (work / 'source.duckdb.wal').exists():
        raise RuntimeError('The native DuckDB writer did not leave exactly one checkpointed database.')
    data = source.read_bytes()
    assert 16 <= len(data) <= 8 * 1024 * 1024
    proof = run('reader', True, 'SELECT id FROM oasis_holons ORDER BY id;')
    if proof.returncode or proof.stdout.splitlines() != sorted(ids):
        raise RuntimeError(f'The read-only native DuckDB catalogue differed ({proof.returncode}, '
                           f'{len(proof.stdout.splitlines())} rows): {proof.stderr[-600:]}')
    denied = run('denied', True, 'CREATE TABLE refused (id INTEGER);')
    if not denied.returncode or 'read-only' not in (denied.stderr + denied.stdout).lower():
        raise RuntimeError(f'The native DuckDB reader did not reject mutation as read-only ({denied.returncode}): '
                           f'{denied.stderr[-600:]}')
    assert source.read_bytes() == data and not (work / 'source.duckdb.wal').exists()
    digest = sha256(data).hexdigest()
    bundle = json.dumps({'schema': 1, 'bytes': len(data), 'sha256': digest,
                         'archiveGzipBase64': b64encode(compress(data, mtime=0)).decode('ascii')}, separators=(',', ':'))
    assert len(bundle) <= 32768
    return {'ids': ids, 'bundle': bundle, 'sha256': digest}


def seed_owned_wide_column(docker, network, marker, created, provider):
    is_scylla = provider == 'ScyllaDBOASIS'
    alias = 'scylladb' if is_scylla else 'cassandra'
    name = marker + '_' + alias
    common = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
              '--network', network, '--network-alias', alias, '--memory', '1792m', '--cpus', '2']
    if is_scylla:
        image = 'docker.io/scylladb/scylla@sha256:2a3cf99b55d793a41e19b4d8afa4084744bc05517f4b4a211483c8d2abe4ef3a'
        docker('create', '--name', name, *common, image,
               '--smp', '1', '--memory', '1G', '--reserve-memory', '256M',
               '--developer-mode', '1', '--overprovisioned', '1',
               '--io-setup', '0', '--disable-version-check', '--authenticator', 'PasswordAuthenticator',
               '--authorizer', 'CassandraAuthorizer', '--maintenance-socket=workdir', timeout=180)
    else:
        image = 'docker.io/library/cassandra@sha256:bd831e795776ac75bf993529c4edd83424c29fb7ba578e44c4ffd65c57d0e2e0'
        setup = ("sed -i -e 's/^authenticator:.*/authenticator: PasswordAuthenticator/' "
                 "-e 's/^authorizer:.*/authorizer: CassandraAuthorizer/' /etc/cassandra/cassandra.yaml "
                 "&& exec docker-entrypoint.sh cassandra -f")
        docker('create', '--name', name, *common, '-e', 'MAX_HEAP_SIZE=768M', '-e', 'HEAP_NEWSIZE=128M',
               '--entrypoint', 'sh', image, '-c', setup, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    admin_user = 'oasis_writer' if is_scylla else 'cassandra'
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)

    def cql(statement, credentials=None, maintenance=False):
        target = ['/var/lib/scylla/cql.m'] if maintenance else [str(address), '9042']
        auth = ['-u', credentials[0], '-p', credentials[1]] if credentials is not None else []
        user = ['--user', 'scylla'] if maintenance else []
        return docker('exec', *user, name, 'cqlsh', *target, *auth, '-e', statement, check=False, timeout=20)

    deadline = time.monotonic() + 130
    initial = None if is_scylla else ('cassandra', 'cassandra')
    while True:
        ready = cql('SELECT host_id FROM system.local;', initial, maintenance=is_scylla)
        if not ready.returncode:
            break
        if docker('inspect', '--format', '{{.State.Running}}', name).stdout.strip() != 'true':
            raise RuntimeError('The owned CQL engine exited before readiness.')
        if time.monotonic() >= deadline:
            if is_scylla:
                socket_ready = docker('exec', name, 'test', '-S', '/var/lib/scylla/cql.m', check=False).returncode == 0
                native_log = docker('logs', '--tail', '40', name, check=False)
                lines = (native_log.stdout + '\n' + native_log.stderr + '\n' + ready.stderr).splitlines()
                safe = [line[:350] for line in lines
                        if re.search(r'(?i)error|failed|denied|unknown|unable|socket|exception', line)
                        and not re.search(r'(?i)password\s*=|secret|token=', line)]
                raise RuntimeError(f'Owned ScyllaDB readiness failed. Socket present: {socket_ready}. {safe[-12:]}')
            raise RuntimeError('The owned CQL engine did not reach authenticated readiness.')
        time.sleep(1)
    if is_scylla:
        provision = "CREATE ROLE oasis_writer WITH PASSWORD = '" + writer + "' AND LOGIN = true AND SUPERUSER = true;"
    else:
        provision = "ALTER ROLE cassandra WITH PASSWORD = '" + writer + "';"
    if cql(provision, initial, maintenance=is_scylla).returncode:
        raise RuntimeError('The owned CQL administrator credential was not provisioned.')

    admin = (admin_user, writer)
    deadline = time.monotonic() + 35
    while cql('SELECT host_id FROM system.local;', admin).returncode:
        if time.monotonic() >= deadline:
            raise RuntimeError('The fresh CQL administrator credential was not admitted.')
        time.sleep(1)
    replication = "{'class':'SimpleStrategy','replication_factor':1}"
    if is_scylla:
        topology = cql('SELECT JSON data_center FROM system.local;', admin)
        matches = re.findall(r'"data_center"[ ]*:[ ]*"([A-Za-z0-9_-]{1,40})"', topology.stdout)
        if topology.returncode or len(matches) != 1:
            raise RuntimeError('The owned ScyllaDB datacenter was not identified.')
        replication = "{'class':'NetworkTopologyStrategy','" + matches[0] + "':1}"
    schema = [
        ('keyspace', f'CREATE KEYSPACE oasis WITH replication = {replication};'),
        ('catalogue', 'CREATE TABLE oasis.oasis_holons (id uuid PRIMARY KEY, is_deleted boolean, data_json text);'),
        ('outside table', 'CREATE TABLE oasis.oasis_other (id uuid PRIMARY KEY);'),
        ('reader role', "CREATE ROLE oasis_reader WITH PASSWORD = '" + reader + "' AND LOGIN = true;"),
        ('reader grant', 'GRANT SELECT ON TABLE oasis.oasis_holons TO oasis_reader;'),
    ]
    for stage, statement in schema:
        change = cql(statement, admin)
        if change.returncode:
            categories = re.findall(r'[A-Za-z]+(?:Exception|Error)|InvalidRequest|Unauthorized',
                                    change.stderr + change.stdout, re.IGNORECASE)
            raise RuntimeError(f'The owned CQL {stage} failed (exit {change.returncode}; {categories[:8]}).')

    ids = [str(uuid4()) for _ in range(3)]
    actor = str(uuid4())
    for index, identity in enumerate(ids):
        row = json.dumps({'id': identity, 'createdByAvatarId': actor, 'isPublic': True, 'isDeleted': False,
                          'name': f'Owned {alias} record {index + 1}'})
        insertion = f"INSERT INTO oasis.oasis_holons (id, is_deleted, data_json) VALUES ({identity}, false, '{row}');"
        if cql(insertion, admin).returncode:
            raise RuntimeError('The owned CQL teaching record was not written.')
    owned = ('oasis_reader', reader)
    keys = ', '.join(ids)
    observed = cql(f'SELECT id FROM oasis.oasis_holons WHERE id IN ({keys});', owned)
    assert observed.returncode == 0 and all(key in observed.stdout for key in ids)
    outside = cql(f'SELECT id FROM oasis.oasis_other WHERE id = {ids[0]};', owned)
    denied = cql(f'INSERT INTO oasis.oasis_holons (id, is_deleted) VALUES ({uuid4()}, false);', owned)
    assert outside.returncode != 0 and re.search(r'(?i)unauthoriz|permission', outside.stderr)
    assert denied.returncode != 0 and re.search(r'(?i)unauthoriz|permission', denied.stderr)
    return {'ids': ids, 'password': reader}


def seed_owned_opensearch(docker, network, marker, created):
    import ssl

    image = 'docker.io/opensearchproject/opensearch@sha256:5c20af6b5cb472a74ba99f663bee3dd03afbeced14b3897b220a87fc75278445'
    name = marker + '_opensearch'
    admin, reader = 'Owned0@-' + secrets.token_hex(28), secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'opensearch', '--memory', '1400m',
           '-e', 'discovery.type=single-node', '-e', 'OPENSEARCH_INITIAL_ADMIN_PASSWORD=' + admin,
           '-e', 'OPENSEARCH_JAVA_OPTS=-Xms512m -Xmx512m', image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    deadline = time.monotonic() + 70
    while True:
        certificate = docker('exec', name, 'cat', '/usr/share/opensearch/config/esnode.pem', check=False)
        if certificate.returncode == 0:
            break
        if time.monotonic() >= deadline:
            raise RuntimeError('The owned OpenSearch node certificate did not become available.')
        time.sleep(0.5)
    expected_pin = sha256(ssl.PEM_cert_to_DER_cert(certificate.stdout.strip())).hexdigest()
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    context.check_hostname = False
    context.verify_mode = ssl.CERT_NONE

    def request(method, route, user, password, body=None, expected=(200,)):
        auth = 'Basic ' + b64encode((user + ':' + password).encode()).decode()
        headers = {'Authorization': auth, 'Content-Type': 'application/json'}
        with closing(HTTPSConnection(str(address), 9200, context=context, timeout=10)) as connection:
            connection.connect()
            assert sha256(connection.sock.getpeercert(binary_form=True)).hexdigest() == expected_pin
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(65537)
                if response.status not in expected or len(content) > 65536:
                    raise RuntimeError(f'Owned OpenSearch operation {method} returned HTTP {response.status}.')
                if response.status == 503:
                    return response.status, None
                return response.status, json.loads(content)

    deadline = time.monotonic() + 70
    while True:
        try:
            status, engine = request('GET', '/', 'admin', admin, expected=(200, 503))
            if status == 200:
                assert engine['version']['distribution'] == 'opensearch'
                break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
        if time.monotonic() >= deadline:
            raise RuntimeError('The owned OpenSearch node did not reach readiness.')
        time.sleep(0.5)
    for index in ('oasis_holons', 'oasis_other'):
        assert request('PUT', '/' + index, 'admin', admin, {'settings': {'number_of_replicas': 0}})[1]['acknowledged']
    security = '/_plugins/_security/api/'
    request('PUT', security + 'roles/oasis_reader', 'admin', admin, {
        'cluster_permissions': ['indices:data/read/mget'], 'index_permissions': [
            {'index_patterns': ['oasis_holons'], 'allowed_actions': ['read']}], 'tenant_permissions': []},
        expected=(200, 201))
    request('PUT', security + 'internalusers/oasisreader', 'admin', admin,
            {'password': reader}, expected=(200, 201))
    request('PUT', security + 'rolesmapping/oasis_reader', 'admin', admin,
            {'users': ['oasisreader']}, expected=(200, 201))
    ids = [str(uuid4()) for _ in range(3)]
    actor = str(uuid4())
    for index, identity in enumerate(ids):
        row = {'id': identity, 'createdByAvatarId': actor, 'isPublic': True, 'isDeleted': False,
               'name': f'Owned OpenSearch record {index + 1}'}
        assert request('PUT', '/oasis_holons/_doc/' + identity, 'admin', admin, row, (201,))[1]['result'] == 'created'
    request('PUT', '/oasis_holons/_doc/' + str(uuid4()), 'oasisreader', reader, {}, (403,))
    status, forbidden = request('POST', '/oasis_other/_mget', 'oasisreader', reader, {'ids': ids}, (200, 403))
    assert status == 403 or len(forbidden['docs']) == 3 and all(doc.get('error') for doc in forbidden['docs'])
    _, found = request('POST', '/oasis_holons/_mget', 'oasisreader', reader, {'ids': ids})
    assert sorted(doc['_id'] for doc in found['docs'] if doc['found'] and doc['_version'] > 0) == sorted(ids)
    return {'ids': ids, 'password': reader, 'certificateSha256': expected_pin}


def seed_owned_arangodb(docker, network, marker, created):
    image = 'docker.io/library/arangodb@sha256:ddaeda57726a6ff42186a3fea205a848585c92fd54814b892193925338f9e25c'
    name = marker + '_arangodb'
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'arangodb', '--memory', '1024m',
           '-e', 'ARANGO_ROOT_PASSWORD=' + writer, image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, user, secret, body=None, expected=(200,)):
        auth = 'Basic ' + b64encode((user + ':' + secret).encode()).decode()
        headers = {'Authorization': auth, 'Content-Type': 'application/json'}
        with closing(HTTPConnection(str(address), 8529, timeout=8)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(65537)
                if response.status not in expected or len(content) > 65536:
                    raise RuntimeError(f'Owned ArangoDB operation {method} returned HTTP {response.status}.')
                return json.loads(content)
    deadline = time.monotonic() + 40
    while True:
        try:
            assert request('GET', '/_api/version', 'root', writer)['server'] == 'arango'
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)
    sys_api = '/_db/_system/_api/'
    api = '/_db/oasis/_api/'
    assert request('POST', sys_api + 'database', 'root', writer, {'name': 'oasis'}, (201,))['result']
    for collection in ('holons', 'other'):
        result = request('POST', api + 'collection', 'root', writer, {'name': collection, 'type': 2}, (200, 201))
        assert result['name'] == collection
    request('POST', sys_api + 'user', 'root', writer, {'user': 'oasis_reader', 'passwd': reader}, (201,))
    grant = sys_api + 'user/oasis_reader/database/oasis'
    request('PUT', grant, 'root', writer, {'grant': 'ro'})
    request('PUT', grant + '/holons', 'root', writer, {'grant': 'ro'})
    request('PUT', grant + '/other', 'root', writer, {'grant': 'none'})
    route = api + 'document/holons'
    ids = [str(uuid4()) for _ in range(3)]
    actor = str(uuid4())
    for index, identity in enumerate(ids):
        doc = {'_key': identity, 'id': identity, 'createdByAvatarId': actor, 'isPublic': True,
               'isDeleted': False, 'name': f'Owned ArangoDB record {index + 1}'}
        assert request('POST', route, 'root', writer, doc, (201, 202))['_key'] == identity
        read = request('GET', route + '/' + identity, 'oasis_reader', reader)
        assert read['_key'] == read['id'] == identity and read['_rev'] and read['isPublic']
    withheld = str(uuid4())
    request('POST', api + 'document/other', 'root', writer, {'_key': withheld}, (201, 202))
    request('GET', api + 'document/other/' + withheld, 'oasis_reader', reader, expected=(403,))
    denied = str(uuid4())
    request('POST', route, 'oasis_reader', reader, {'_key': denied}, expected=(403,))
    request('GET', route + '/' + denied, 'root', writer, expected=(404,))
    return {'ids': ids, 'password': reader}


def seed_owned_couchbase(docker, network, marker, created):
    from urllib.parse import urlencode
    image = 'docker.io/couchbase/server@sha256:99d7bd27194ae768e3e95c280f68b4d31fccb0d8103121a40b32051de360752b'
    name = marker + '_couchbase'
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'couchbase', '--hostname', 'couchbase',
           '--memory', '3g', '--cpus', '2', image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(port, method, path, body=None, user=None, password=None, form=False, expected=(200,), include_status=False):
        headers = {'Content-Type': 'application/x-www-form-urlencoded' if form else 'application/json'}
        if user:
            headers['Authorization'] = 'Basic ' + b64encode((user + ':' + password).encode()).decode()
        with closing(HTTPConnection(str(address), port, timeout=23)) as connection:
            payload = (urlencode(body) if form else json.dumps(body)) if body is not None else None
            connection.request(method, path, payload, headers)
            with connection.getresponse() as response:
                raw = response.read(65537)
                if response.status not in expected or len(raw) > 65536:
                    raise RuntimeError(f'Owned Couchbase operation {method} returned HTTP {response.status}.')
                content = json.loads(raw) if raw.strip() else None
                return (response.status, content) if include_status else content

    deadline = time.monotonic() + 45
    while True:
        try:
            assert request(8091, 'GET', '/pools') is not None
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)

    docker('exec', name, 'couchbase-cli', 'cluster-init', '-c', 'couchbase', '--cluster-username', 'Administrator',
           '--cluster-password', writer, '--services', 'data,index,query', '--cluster-ramsize', '1024',
           '--cluster-index-ramsize', '256', '--index-storage-setting', 'default', timeout=90)
    docker('exec', name, 'couchbase-cli', 'bucket-create', '-c', 'couchbase', '-u', 'Administrator', '-p', writer,
           '--bucket', 'oasis', '--bucket-type', 'couchbase', '--bucket-ramsize', '512', '--wait', timeout=90)
    for collection in ('holons', 'other'):
        request(8091, 'POST', '/pools/default/buckets/oasis/scopes/_default/collections', {'name': collection},
                'Administrator', writer, form=True, expected=(200, 201, 202))
    request(8091, 'PUT', '/settings/rbac/users/local/oasis_reader', {
        'password': reader, 'roles': 'data_reader[oasis:_default:holons],query_select[oasis:_default:holons]'},
        'Administrator', writer, form=True)

    def sql(statement, args, user, password, expected=(200,), *, read_only=False, include_status=False):
        return request(8093, 'POST', '/query/service', dict(statement=statement, timeout='12s', readonly=read_only, **args),
                       user, password, expected=expected, include_status=include_status)

    deadline = time.monotonic() + 30
    while True:
        try:
            if sql('SELECT RAW 1', {}, 'Administrator', writer)['status'] == 'success':
                break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
        if time.monotonic() >= deadline:
            raise RuntimeError('The Couchbase query service did not become ready.')
        time.sleep(0.5)

    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    insert = 'INSERT INTO `oasis`.`_default`.`holons` (KEY, VALUE) VALUES ($key, $value);'
    for index, identity in enumerate(ids):
        source = {'id': identity, 'createdByAvatarId': actor, 'isPublic': True, 'isDeleted': False,
                  'name': f'Owned Couchbase record {index + 1}'}
        answer = sql(insert, {'$key': identity, '$value': {'id': identity, 'isDeleted': False, 'dataJson': json.dumps(source)}},
                     'Administrator', writer)
        assert answer['status'] == 'success' and answer['metrics']['mutationCount'] == 1
    outside_id = str(uuid4())
    outside_write = sql(insert.replace('`oasis`.`_default`.`holons`', '`oasis`.`_default`.`other`'),
                        {'$key': outside_id, '$value': {'sentinel': True}}, 'Administrator', writer)
    assert outside_write['status'] == 'success' and outside_write['metrics']['mutationCount'] == 1
    exact = ('SELECT META(h).id AS `Key`, h.id AS `Id`, h.isDeleted AS `IsDeleted`, h.dataJson AS `DataJson` '
             'FROM `oasis`.`_default`.`holons` AS h USE KEYS $keys')
    deadline = time.monotonic() + 55
    while True:
        try:
            found = sql(exact, {'$keys': ids}, 'oasis_reader', reader, read_only=True)
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise RuntimeError('The collection-scoped Couchbase SQL++ reader did not respond.') from None
    expected_rows = [(identifier, identifier) for identifier in sorted(ids)]
    if found['status'] != 'success' or sorted((row['Key'], row['Id']) for row in found['results']
                                             if not row['IsDeleted']) != expected_rows:
        raise RuntimeError('Native Couchbase did not return the exact three active reader documents.')
    for row in found['results']:
        doc = json.loads(row['DataJson'])
        if doc['id'] != row['Id'] or not doc['isPublic'] or doc['createdByAvatarId'] != actor:
            raise RuntimeError('Native Couchbase returned a different public teaching payload.')
    denied = sql(insert, {'$key': str(uuid4()), '$value': {'sentinel': True}}, 'oasis_reader', reader,
                 (200, 401, 403), include_status=True)
    outside = sql(exact.replace('oasis`.`_default`.`holons', 'oasis`.`_default`.`other'),
                  {'$keys': [outside_id]}, 'oasis_reader', reader, (200, 401, 403),
                  read_only=True, include_status=True)
    for status, payload in (denied, outside):
        if status in (401, 403):
            continue
        errors = (payload or {}).get('errors') or []
        if not any(re.search(r'(?i)authoriz|privilege|permission', item.get('msg', '')) for item in errors):
            raise RuntimeError('Native Couchbase did not confirm a scoped reader permission denial.')
    return {'ids': ids, 'password': reader}


def seed_owned_couchdb(docker, network, marker, created):
    image = 'docker.io/apache/couchdb@sha256:995b5d100fb331701c381dd81ce112c18bab60bb9f1503ee36b249a2bb535864'
    name = marker + '_couchdb'
    admin, reader = secrets.token_hex(32), secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'couchdb', '--memory', '640m',
           '-e', 'COUCHDB_USER=oasis_writer', '-e', 'COUCHDB_PASSWORD=' + admin, image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, user, password, body=None, expected=(200,)):
        auth = 'Basic ' + b64encode((user + ':' + password).encode()).decode()
        headers = {'Authorization': auth, 'Content-Type': 'application/json'}
        with closing(HTTPConnection(str(address), 5984, timeout=8)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(65537)
                if response.status not in expected or len(content) > 65536:
                    raise RuntimeError(f'Owned CouchDB operation {method} returned HTTP {response.status}.')
                return json.loads(content)

    deadline = time.monotonic() + 40
    while True:
        try:
            assert request('GET', '/', 'oasis_writer', admin)['version'] == '3.5.1'
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)
    for database in ('_users', 'oasis_holons', 'oasis_other'):
        request('PUT', '/' + database, 'oasis_writer', admin, expected=(201, 202, 412) if database == '_users' else (201, 202))
    request('PUT', '/_users/org.couchdb.user:oasis_reader', 'oasis_writer', admin,
            {'name': 'oasis_reader', 'password': reader, 'roles': [], 'type': 'user'}, expected=(201, 202))
    for database, member in [('oasis_holons', 'oasis_reader'), ('oasis_other', 'oasis_writer')]:
        request('PUT', '/' + database + '/_security', 'oasis_writer', admin,
                {'admins': {'names': ['oasis_writer'], 'roles': []}, 'members': {'names': [member], 'roles': []}})
    request('PUT', '/oasis_holons/_design/owned_permissions', 'oasis_writer', admin, {
        'validate_doc_update': 'function(next, previous, user) { if (user.name !== "oasis_writer") '
                               '{ throw({forbidden: "reader is read-only"}); } }'}, expected=(201, 202))
    ids = [str(uuid4()) for _ in range(3)]
    actor = str(uuid4())
    route = '/oasis_holons/'
    for index, identity in enumerate(ids):
        row = {'Id': identity, 'Name': f'Owned CouchDB record {index + 1}', 'CreatedByAvatarId': actor,
               'IsPublic': True, 'IsDeleted': False, 'MetaData': {'DemoSource': 'Owned CouchDB'}}
        assert request('PUT', route + identity, 'oasis_writer', admin, row, expected=(201, 202))['ok']
        native = request('GET', route + identity + '?conflicts=true', 'oasis_reader', reader)
        assert native['_id'] == native['Id'] == identity and native['IsPublic'] and native['_rev']
    missing = str(uuid4())
    request('PUT', route + missing, 'oasis_reader', reader, {'Id': missing}, expected=(403,))
    request('GET', route + missing, 'oasis_reader', reader, expected=(404,))
    request('GET', '/oasis_other', 'oasis_reader', reader, expected=(401, 403))
    return {'ids': ids, 'password': reader}


def seed_owned_elasticsearch(docker, network, marker, created, *, shared_id=None):
    image = 'docker.elastic.co/elasticsearch/elasticsearch@sha256:13b4a40bb095774f5fda635e45fd5677cc6a26565e42b24997b0c72b88e75984'
    name = marker + '_elasticsearch'
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'elasticsearch', '--memory', '1400m',
           '-e', 'discovery.type=single-node', '-e', 'xpack.security.enabled=true',
           '-e', 'xpack.security.autoconfiguration.enabled=false', '-e', 'xpack.security.http.ssl.enabled=false',
           '-e', 'ELASTIC_PASSWORD=' + writer, '-e', 'ES_JAVA_OPTS=-Xms512m -Xmx512m', image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, user, password, body=None, expected=(200,)):
        auth = 'Basic ' + b64encode((user + ':' + password).encode()).decode()
        headers = {'Authorization': auth, 'Content-Type': 'application/json'}
        with closing(HTTPConnection(str(address), 9200, timeout=14)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(65537)
                if response.status not in expected or len(content) > 65536:
                    raise RuntimeError(f'Owned Elasticsearch operation {method} returned HTTP {response.status}.')
                return json.loads(content)

    deadline = time.monotonic() + 65
    while True:
        try:
            assert request('GET', '/', 'elastic', writer)['version']['number'] == '9.5.5'
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)
    for index in ('oasis-holons', 'oasis-other'):
        assert request('PUT', '/' + index, 'elastic', writer, {'settings': {'number_of_replicas': 0}})['acknowledged']
    role = {'cluster': [], 'indices': [{'names': ['oasis-holons'], 'privileges': ['read']}]}
    assert request('PUT', '/_security/role/oasisreader', 'elastic', writer, role)['role']['created']
    assert request('PUT', '/_security/user/oasisreader', 'elastic', writer,
                   {'password': reader, 'roles': ['oasisreader']})['created']
    ids = [shared_id or str(uuid4()), str(uuid4()), str(uuid4())]
    actor = str(uuid4())
    for index, identity in enumerate(ids):
        row = {'Id': identity, 'Name': f'Owned Elasticsearch record {index + 1}',
               'CreatedByAvatarId': actor, 'IsPublic': True, 'IsDeleted': False}
        result = request('PUT', '/oasis-holons/_doc/' + identity, 'elastic', writer,
                         {'dataJson': json.dumps(row), 'isDeleted': False}, expected=(201,))
        assert result['result'] == 'created'
    marker_id = str(uuid4())
    request('PUT', '/oasis-holons/_doc/' + marker_id, 'oasisreader', reader,
            {'isDeleted': False}, expected=(403,))
    request('PUT', '/oasis-other/_doc/' + marker_id, 'elastic', writer,
            {'isDeleted': False}, expected=(201,))
    outside = request('POST', '/oasis-other/_mget', 'oasisreader', reader, {'ids': [marker_id]}, expected=(200, 403))
    refusals = outside.get('docs') or [outside]
    if len(refusals) != 1 or refusals[0].get('error', {}).get('type') != 'security_exception':
        raise RuntimeError('Owned Elasticsearch did not return a native security refusal for the outside record.')
    docs = request('POST', '/oasis-holons/_mget', 'oasisreader', reader, {'ids': ids})['docs']
    assert sorted(doc['_id'] for doc in docs if doc['found'] and doc['_version'] > 0) == sorted(ids)
    return {'ids': ids, 'password': reader}


def seed_owned_surrealdb(docker, network, marker, created, directory, api_image, source):
    image = 'docker.io/surrealdb/surrealdb@sha256:3db515b88e79737aa828c05fbf1515748004ba57495ff89a013851cc3f1ad4b9'
    name = marker + '_surrealdb'
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt', '--network', network]
    docker('create', '--name', name, *labels, '--network-alias', 'surrealdb', '--memory', '768m',
           image, 'start', '--user', 'root', '--pass', writer, 'memory', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(route, body=None, token=None, *, json_body=False):
        headers = {'Surreal-NS': 'oasis', 'Surreal-DB': 'sandbox', 'Accept': 'application/json'}
        if body is not None:
            headers['Content-Type'] = 'application/json' if json_body else 'text/plain'
        if token:
            headers['Authorization'] = token
        with closing(HTTPConnection(str(address), 8000, timeout=10)) as connection:
            connection.request('GET' if body is None else 'POST', route, body, headers)
            with connection.getresponse() as response:
                result = response.read(65537)
                if response.status != 200 or len(result) > 65536:
                    raise RuntimeError(f'Owned SurrealDB {route} returned HTTP {response.status}.')
                return json.loads(result) if route != '/health' else None

    deadline = time.monotonic() + 35
    while True:
        try:
            request('/health')
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)

    admin = 'Basic ' + b64encode(('root:' + writer).encode()).decode()
    setup = request('/sql', "DEFINE NAMESPACE oasis; USE NS oasis; DEFINE DATABASE sandbox; "
                    "USE NS oasis DB sandbox; DEFINE USER oasis_reader ON DATABASE PASSWORD '" +
                    reader + "' ROLES VIEWER;", admin)
    assert setup and all(row['status'] == 'OK' for row in setup)

    work = Path(directory) / 'surrealdb'
    work.mkdir(mode=0o700)
    project = source / 'Scripts/TestHosts/Fixtures/SurrealSandboxSeed/SurrealSandboxSeed.csproj'
    built = build_owned_api_seed(docker, marker, created, work, api_image, project,
                                 ('NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.Common',
                                  'NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS'), 'SurrealSeedReferences')
    seed_env = work / 'seed.env'
    with os.fdopen(os.open(seed_env, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as config:
        config.write(f'OASIS_SURREAL_SEED_SCOPE=owned-runner\nOASIS_SURREAL_SEED_PASSWORD={writer}\n')
    seeder = name + '_seed'
    api_name = 'NextGenSoftware.OASIS.API.ONODE.WebAPI'
    docker('create', '--name', seeder, *labels, '--env-file', str(seed_env), '--entrypoint', 'dotnet', api_image,
           'exec', '--runtimeconfig', '/app/' + api_name + '.runtimeconfig.json',
           '--depsfile', '/app/' + api_name + '.deps.json', '/app/SurrealSandboxSeed.dll')
    created.append(('container', seeder))
    seed_env.unlink()
    docker('cp', str(built / 'SurrealSandboxSeed.dll'), seeder + ':/app/SurrealSandboxSeed.dll')
    result = docker('start', '-a', seeder, timeout=45)
    prefix = 'OASIS_SURREAL_SEED='
    receipts = [line.removeprefix(prefix) for line in result.stdout.splitlines() if line.startswith(prefix)]
    assert len(receipts) == 1
    ids = json.loads(receipts[0])
    assert len(ids) == len(set(ids)) == 3 and all(str(UUID(value)) == value for value in ids)

    signin = request('/signin', json.dumps({'ns': 'oasis', 'db': 'sandbox', 'user': 'oasis_reader', 'pass': reader}),
                     json_body=True)
    token = 'Bearer ' + signin['token']
    query = 'SELECT id FROM oasis_holons;'
    before = request('/sql', query, token)[0]
    assert before['status'] == 'OK' and len(before['result']) == 3
    missing = str(uuid4())
    denied = request('/sql', 'CREATE ONLY type::record("oasis_holons", "' + missing + '") SET sentinel=true;', token)
    assert len(denied) == 1 and (denied[0]['status'] == 'ERR' or
                                 denied[0]['status'] == 'OK' and denied[0]['result'] in (None, []))
    owner_auth = 'Basic ' + b64encode(('root:' + writer).encode()).decode()
    owner_check = request('/sql', query, owner_auth)[0]
    assert owner_check['status'] == 'OK' and sorted(row['id'] for row in owner_check['result']) == sorted(
        row['id'] for row in before['result'])
    after = request('/sql', query, token)[0]
    assert after['status'] == 'OK' and sorted(row['id'] for row in after['result']) == sorted(
        row['id'] for row in before['result'])
    return {'ids': ids, 'password': reader}


def seed_owned_chroma(docker, network, marker, created, directory, source):
    image = 'docker.io/chromadb/chroma@sha256:abcce7c335e2dab9f11ef629296f7309b09cb19ae4b34da32ac7e34ff5773140'
    native_network = marker + '_chroma_native'
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt']
    docker('network', 'create', '--internal', *labels, native_network)
    created.append(('network', native_network))
    config = Path(directory) / 'chroma-config.yaml'
    config.write_text(json.dumps({'persist_path': '/data', 'max_payload_size_bytes': 4194304,
                                 'frontend': {'allow_reset': False}}), encoding='utf-8')
    name = marker + '_chroma'
    docker('create', '--name', name, *labels, '--network', native_network, '--network-alias', 'chroma-engine',
           '--memory', '768m', '--tmpfs', '/data:rw,size=128m,mode=1777',
           '--mount', f'type=bind,src={config},dst=/config.yaml,readonly', '-e', 'ANONYMIZED_TELEMETRY=false',
           '-e', 'CHROMA_ANONYMIZED_TELEMETRY=false', image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {native_network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][native_network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(address, method, route, body=None, key=None, expected=200):
        headers = {'Content-Type': 'application/json'}
        if key:
            headers['Authorization'] = 'Bearer ' + key
        with closing(HTTPConnection(str(address), 8000, timeout=10)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(65537)
                accepted = expected if isinstance(expected, tuple) else (expected,)
                if response.status not in accepted or len(content) > 65536:
                    raise RuntimeError(f'Owned Chroma operation {method} returned HTTP {response.status}.')
                return json.loads(content) if content else None

    def ready(address, method, route, expected):
        deadline = time.monotonic() + 40
        while True:
            try:
                request(address, method, route, expected=expected)
                return
            except (OSError, HTTPException):
                if time.monotonic() >= deadline:
                    raise
                time.sleep(0.4)

    ready(address, 'GET', '/api/v2/heartbeat', 200)
    collections = '/api/v2/tenants/default_tenant/databases/default_database/collections'
    collection = request(address, 'POST', collections, {'name': 'oasis_holons', 'get_or_create': False}, expected=(200, 201))['id']
    assert str(UUID(collection)) == collection
    route = collections + '/' + collection
    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    rows = [json.dumps({'Id': key, 'CreatedByAvatarId': actor, 'IsPublic': True, 'IsDeleted': False,
                       'Name': f'Owned Chroma record {index + 1}'}) for index, key in enumerate(ids)]
    request(address, 'POST', route + '/add', {'ids': ids, 'documents': rows, 'embeddings': [[1], [2], [3]]},
            expected=(200, 201))
    selection = {'ids': ids, 'include': ['documents'], 'limit': 4, 'offset': 0}
    assert sorted(request(address, 'POST', route + '/get', selection)['ids']) == sorted(ids)

    router = name + '_reader'
    key = secrets.token_hex(32)
    gate = source / 'Scripts/TestHosts/Fixtures/ChromaSandboxReadGate.mjs'
    node = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    docker('create', '--name', router, *labels, '--network', network, '--network-alias', 'chroma',
           '--memory', '128m', '-e', 'OASIS_CHROMA_GATE_KEY=' + key,
           '--mount', f'type=bind,src={gate},dst=/tmp/chroma-read-gate.mjs,readonly',
           node, 'node', '/tmp/chroma-read-gate.mjs', collection, *ids, timeout=150)
    created.append(('container', router))
    docker('network', 'connect', native_network, router)
    docker('start', router)
    state = json.loads(docker('inspect', router).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network, native_network}
    gateway = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert gateway.is_private and not gateway.is_loopback
    ready(gateway, 'GET', '/api/v2/heartbeat', 401)
    request(gateway, 'POST', route + '/add', {'ids': ids}, key, expected=403)
    request(gateway, 'POST', route + '/get', dict(selection, ids=[str(uuid4())], limit=2), key, expected=403)
    result = request(gateway, 'POST', route + '/get', selection, key)
    assert sorted(result['ids']) == sorted(ids)
    assert {key: json.loads(doc)['Id'] for key, doc in zip(result['ids'], result['documents'])} == {key: key for key in ids}
    return {'ids': ids, 'collection': collection, 'key': key}


def seed_owned_solr(docker, network, marker, created, directory):
    from urllib.parse import urlencode

    image = 'docker.io/library/solr@sha256:0586be344eeb1eb5682e0bd1260001e004219ed3bd788d6e0d3620502c057f1c'
    name = marker + '_solr'
    work = Path(directory) / 'solr'
    work.mkdir(mode=0o700)
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)

    def credential(password):
        salt = secrets.token_bytes(32)
        digest = sha256(sha256(salt + password.encode()).digest()).digest()
        return b64encode(digest).decode() + ' ' + b64encode(salt).decode()

    security = work / 'security.json'
    security.write_text(json.dumps({
        'authentication': {'class': 'solr.BasicAuthPlugin', 'blockUnknown': True,
            'credentials': {'oasiswriter': credential(writer), 'oasisreader': credential(reader)}},
        'authorization': {'class': 'solr.RuleBasedAuthorizationPlugin',
            'user-role': {'oasiswriter': 'writer', 'oasisreader': 'reader'},
            'permissions': [{'name': 'owned-real-time-get', 'collection': 'oasis_holons',
                'path': '/get', 'method': 'GET', 'role': ['reader', 'writer']},
                {'name': 'all', 'role': 'writer'}]}}), encoding='utf-8')
    config = work / 'solrconfig.xml'
    config.write_text('''<config>
        <luceneMatchVersion>LATEST</luceneMatchVersion>
        <directoryFactory name="DirectoryFactory" class="solr.NRTCachingDirectoryFactory"/>
        <schemaFactory class="ClassicIndexSchemaFactory"/>
        <updateHandler class="solr.DirectUpdateHandler2"><updateLog/></updateHandler>
        <requestHandler name="/get" class="solr.SearchHandler">
          <lst name="defaults"><str name="omitHeader">false</str></lst>
          <arr name="components"><str>get</str></arr>
        </requestHandler>
        <searchComponent name="get" class="solr.RealTimeGetComponent"/>
    </config>''', encoding='utf-8')
    schema = work / 'schema.xml'
    schema.write_text('''<schema name="oasis-owned-cql" version="1.7">
        <uniqueKey>id</uniqueKey>
        <fieldType name="string" class="solr.StrField"/>
        <fieldType name="plong" class="solr.LongPointField"/>
        <field name="id" type="string" indexed="true" stored="true" docValues="false" multiValued="false"/>
        <field name="data_json" type="string" indexed="false" stored="true" docValues="false" multiValued="false"/>
        <field name="_version_" type="plong" indexed="false" stored="false" docValues="true" multiValued="false"/>
    </schema>''', encoding='utf-8')
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'solr', '--hostname', 'solr',
           '--memory', '1280m', '-e', 'SOLR_HEAP=384m', '-e', 'SOLR_HOST=solr',
           '--mount', f'type=bind,src={security},dst=/run/oasis-solr-security.json,readonly',
           image, 'solr-foreground', '--cloud', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, username, password, body=None, expected=200):
        token = b64encode((username + ':' + password).encode()).decode()
        headers = {'Authorization': 'Basic ' + token, 'Content-Type': 'application/json'}
        with closing(HTTPConnection(str(address), 8983, timeout=20)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(65537)
                if response.status != expected or len(content) > 65536:
                    raise RuntimeError(f'Owned Solr operation {method} returned HTTP {response.status}.')
                return json.loads(content) if expected == 200 else None

    deadline = time.monotonic() + 60
    while True:
        try:
            assert request('GET', '/solr/admin/info/system?wt=json', 'oasiswriter', writer)['mode'] == 'solrcloud'
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)
    conf = '/tmp/oasis-solr-conf'
    docker('exec', name, 'cp', '-r', '/opt/solr/server/solr/configsets/_default/conf', conf)
    for file in (config, schema):
        docker('cp', str(file), name + ':' + conf + '/' + file.name)
    zk = '127.0.0.1:9983'
    docker('exec', name, 'solr', 'zk', 'upconfig', '-n', 'oasis-cql', '-d', conf, '-z', zk, timeout=45)
    docker('exec', name, 'solr', 'zk', 'cp', 'file:/run/oasis-solr-security.json',
           'zk:/security.json', '-z', zk, timeout=45)
    for collection in ('oasis_holons', 'oasis_other'):
        query = urlencode({'action': 'CREATE', 'name': collection, 'numShards': 1,
                           'replicationFactor': 1, 'collection.configName': 'oasis-cql', 'wt': 'json'})
        assert request('GET', '/solr/admin/collections?' + query, 'oasiswriter', writer)['responseHeader']['status'] == 0
    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    records = []
    for index, identity in enumerate(ids):
        row = {'id': identity, 'createdByAvatarId': actor, 'isPublic': True, 'isDeleted': False,
               'name': f'Owned Solr record {index + 1}', 'metaData': {'DemoSource': 'Owned Solr'}}
        records.append({'id': identity, 'data_json': json.dumps(row)})
    update = '/solr/oasis_holons/update?commit=true&wt=json'
    assert request('POST', update, 'oasiswriter', writer, records)['responseHeader']['status'] == 0
    request('POST', update, 'oasisreader', reader, records[:1], expected=403)
    request('GET', '/solr/oasis_other/get?' + urlencode({'id': ids[0]}), 'oasisreader', reader, expected=403)
    query = urlencode({'ids': ','.join(ids), 'fl': 'id,data_json,_version_', 'wt': 'json', 'omitHeader': 'false'})
    result = request('GET', '/solr/oasis_holons/get?' + query, 'oasisreader', reader)
    assert result['responseHeader']['status'] == 0 and result['response']['numFound'] == 3
    assert sorted(doc['id'] for doc in result['response']['docs'] if doc['_version_'] > 0) == sorted(ids)
    point = request('GET', '/solr/oasis_holons/get?' + urlencode({'id': ids[0], 'wt': 'json',
                    'omitHeader': 'false'}), 'oasisreader', reader)
    if point['responseHeader']['status'] != 0 or json.loads(point['doc']['data_json'])['id'] != ids[0]:
        raise RuntimeError('The Solr native activation point did not return the exact stored Holon.')
    return {'ids': ids, 'password': reader}


def seed_owned_qdrant(docker, network, marker, created):
    import hmac
    from base64 import urlsafe_b64encode

    image = 'docker.io/qdrant/qdrant@sha256:26509b92c44ded1ad344e18a005383c20bb3fbf9dbf4d337265a230b2aa89e79'
    name = marker + '_qdrant'
    admin = secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
           '--network', network, '--network-alias', 'qdrant', '--memory', '768m',
           '-e', 'QDRANT__SERVICE__API_KEY=' + admin, '-e', 'QDRANT__SERVICE__JWT_RBAC=true',
           '-e', 'QDRANT__TELEMETRY_DISABLED=true', image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, token, body=None, expected=200):
        headers = {'api-key': token, 'Content-Type': 'application/json'}
        with closing(HTTPConnection(str(address), 6333, timeout=5)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(32769)
                if response.status != expected or len(content) > 32768:
                    raise RuntimeError(f'Owned Qdrant operation {method} returned HTTP {response.status}.')
                return json.loads(content) if expected == 200 else None

    deadline = time.monotonic() + 35
    while True:
        try:
            assert request('GET', '/collections', admin)['status'] == 'ok'
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)

    def b64_json(value):
        return urlsafe_b64encode(json.dumps(value, separators=(',', ':')).encode()).rstrip(b'=')

    signed = b64_json({'alg': 'HS256', 'typ': 'JWT'}) + b'.' + b64_json({
        'access': [{'collection': 'oasis_holons', 'access': 'r'}], 'exp': int(time.time()) + 1800})
    key = (signed + b'.' + urlsafe_b64encode(hmac.digest(admin.encode(), signed, 'sha256')).rstrip(b'=')).decode()
    for collection in ('oasis_holons', 'oasis_other'):
        assert request('PUT', '/collections/' + collection, admin,
                       {'vectors': {'size': 4, 'distance': 'Cosine'}})['result']
    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    route = '/collections/oasis_holons/points'
    points = []
    for index, identity in enumerate(ids):
        row = {'Id': identity, 'CreatedByAvatarId': actor, 'IsPublic': True, 'IsDeleted': False,
               'Name': f'Owned Qdrant record {index + 1}', 'MetaData': {'DemoSource': 'Owned Qdrant'}}
        points.append({'id': identity, 'vector': [1, 0, 0, 0], 'payload': {
            'data_json': json.dumps(row), 'is_deleted': False}})
    inserted = request('PUT', route + '?wait=true', admin, {'points': points})
    assert inserted['result']['status'] == 'completed'
    request('PUT', route + '?wait=true', key, {'points': points[:1]}, expected=403)
    request('POST', '/collections/oasis_other/points', key, {'ids': ids, 'with_payload': True}, expected=403)
    result = request('POST', route, key, {'ids': ids, 'with_payload': True, 'with_vector': False})
    assert result['status'] == 'ok' and sorted(point['id'] for point in result['result']) == sorted(ids)
    return {'ids': ids, 'key': key}


def seed_owned_typesense(docker, network, marker, created):
    from urllib.parse import urlencode

    image = 'docker.io/typesense/typesense@sha256:610f2d34b1f93d00762869da2c67736775e5798d19a2c8b91b014b8a0cc1e110'
    name = marker + '_typesense'
    admin = secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'typesense',
           '--memory', '768m', '--tmpfs', '/data:rw,size=128m', image,
           '--data-dir=/data', '--api-key=' + admin, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, token, body=None, expected=(200,)):
        headers = {'X-TYPESENSE-API-KEY': token, 'Content-Type': 'application/json'}
        with closing(HTTPConnection(str(address), 8108, timeout=5)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(32769)
                if response.status not in expected or len(content) > 32768:
                    raise RuntimeError(f'Owned Typesense operation {method} returned HTTP {response.status}.')
                return json.loads(content) if content else None

    deadline = time.monotonic() + 55
    while True:
        try:
            if request('GET', '/health', admin, expected=(200, 503)).get('ok') is True:
                break
        except (OSError, HTTPException):
            pass
        if time.monotonic() >= deadline:
            raise RuntimeError('Owned Typesense did not report a healthy native engine.')
        time.sleep(0.5)

    for collection in ('oasis_holons', 'oasis_other'):
        request('POST', '/collections', admin, {'name': collection, 'fields': [{'name': '.*', 'type': 'auto'}]},
                expected=(201,))
    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    route = '/collections/oasis_holons/documents'
    for index, identity in enumerate(ids):
        request('POST', route, admin, {'id': identity, 'createdByAvatarId': actor, 'isPublic': True,
            'isDeleted': False, 'name': f'Owned Typesense record {index + 1}'}, expected=(201,))
    key = request('POST', '/keys', admin, {'description': 'Owned CQL reader',
        'actions': ['documents:get', 'documents:search'], 'collections': ['oasis_holons']}, expected=(201,))['value']
    assert re.fullmatch(r'[A-Za-z0-9_-]{16,128}', key)
    request('POST', route, key, {'id': str(uuid4())}, expected=(401, 403))
    request('GET', '/collections/oasis_other/documents/search?q=*', key, expected=(401, 403))
    filter_by = 'id:=[' + ','.join('`' + value + '`' for value in ids) + ']'
    query = urlencode({'q': '*', 'filter_by': filter_by, 'per_page': 4, 'page': 1, 'exhaustive_search': 'true'})
    matches = request('GET', route + '/search?' + query, key)
    assert matches['found'] == 3 and sorted(hit['document']['id'] for hit in matches['hits']) == sorted(ids)
    return {'ids': ids, 'key': key}


def seed_owned_meilisearch(docker, network, marker, created):
    image = 'docker.io/getmeili/meilisearch@sha256:3a2dda1ade2280eecb9b777fbe4e27dc82b458e4e335929884481b3850e7cd03'
    name = marker + '_meilisearch'
    master = secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'meilisearch',
           '--memory', '768m', '-e', 'MEILI_ENV=production', '-e', 'MEILI_NO_ANALYTICS=true',
           '-e', 'MEILI_MASTER_KEY=' + master, image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, token, body=None, expected=200):
        headers = {'Authorization': 'Bearer ' + token, 'Content-Type': 'application/json'}
        with closing(HTTPConnection(str(address), 7700, timeout=5)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(32769)
                if response.status != expected or len(content) > 32768:
                    raise RuntimeError(f'Owned Meilisearch operation {method} returned HTTP {response.status}.')
                return json.loads(content) if content else None

    deadline = time.monotonic() + 35
    while True:
        try:
            assert request('GET', '/health', master)['status'] == 'available'
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)

    def finish(task):
        deadline = time.monotonic() + 35
        while True:
            result = request('GET', '/tasks/' + str(task['taskUid']), master)
            if result['status'] == 'succeeded':
                return
            if result['status'] not in ('enqueued', 'processing') or time.monotonic() >= deadline:
                raise RuntimeError('The owned Meilisearch indexing task failed.')
            time.sleep(0.3)

    for name in ('oasis_holons', 'oasis_other'):
        finish(request('POST', '/indexes', master, {'uid': name, 'primaryKey': 'id'}, expected=202))
    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    records = [{'id': identity, 'createdByAvatarId': actor, 'isPublic': True, 'isDeleted': False,
                'name': f'Owned Meilisearch record {index + 1}', 'metaData': {'DemoSource': 'Owned Meilisearch'}}
               for index, identity in enumerate(ids)]
    route = '/indexes/oasis_holons/documents'
    finish(request('POST', route, master, records, expected=202))
    key = request('POST', '/keys', master, {
        'name': 'Owned CQL reader', 'actions': ['documents.get'],
        'indexes': ['oasis_holons'], 'expiresAt': None}, expected=201)['key']
    assert re.fullmatch(r'[0-9a-f]{64}', key)
    request('POST', route, key, [{'id': str(uuid4())}], expected=403)
    request('GET', '/indexes/oasis_other/documents', key, expected=403)
    found = request('POST', route + '/fetch', key, {'ids': ids, 'limit': 4, 'offset': 0})
    assert found['total'] == 3 and sorted(row['id'] for row in found['results']) == sorted(ids)
    return {'ids': ids, 'key': key}


def seed_owned_pocketbase(docker, network, marker, created, directory):
    from urllib.request import urlopen
    from zipfile import ZipFile

    runtime = 'https://github.com/pocketbase/pocketbase/releases/download/v0.40.6/pocketbase_0.40.6_linux_amd64.zip'
    expected = '0e1f609158ed945f809f8a02ae012aa0427129c66ebb63c1aee76f2c0309373f'
    image = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    work = Path(directory) / 'pocketbase'
    work.mkdir(mode=0o700)
    archive = work / 'runtime.zip'
    limit = 32 * 1024 * 1024
    with urlopen(runtime, timeout=35) as response:
        payload = response.read(limit + 1)
    if len(payload) > limit or sha256(payload).hexdigest() != expected:
        raise RuntimeError('The owned PocketBase runtime did not match its pinned digest.')
    archive.write_bytes(payload)
    binary = work / 'pocketbase'
    with ZipFile(archive) as package:
        binary.write_bytes(package.read('pocketbase'))
    archive.unlink()
    binary.chmod(0o555)
    data = work / 'data'
    data.mkdir(mode=0o700)

    common = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt',
              '--user', f'{os.getuid()}:{os.getgid()}', '--memory', '384m',
              '--mount', f'type=bind,src={binary},dst=/bin/pocketbase,readonly',
              '--mount', f'type=bind,src={data},dst=/data', '--entrypoint', '/bin/pocketbase']
    email, admin_secret = 'sandbox-admin@example.invalid', secrets.token_hex(32)
    initializer = marker + '_pocketbase_init'
    docker('create', '--name', initializer, *common, '--network', 'none',
           image, 'superuser', 'create', email, admin_secret, '--dir=/data')
    created.append(('container', initializer))
    docker('start', '-a', initializer, timeout=35)
    name = marker + '_pocketbase'
    docker('create', '--name', name, *common, '--network', network, '--network-alias', 'pocketbase',
           image, 'serve', '--http=0.0.0.0:8090', '--dir=/data')
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, body=None, token=None, expected=200):
        headers = {'Content-Type': 'application/json'}
        if token:
            headers['Authorization'] = token
        with closing(HTTPConnection(str(address), 8090, timeout=5)) as connection:
            connection.request(method, route, json.dumps(body) if body is not None else None, headers)
            with connection.getresponse() as response:
                content = response.read(65537)
                if response.status != expected or len(content) > 65536:
                    raise RuntimeError(f'Owned PocketBase operation {method} returned HTTP {response.status}.')
                return json.loads(content) if content else None

    deadline = time.monotonic() + 30
    while True:
        try:
            request('GET', '/api/health')
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.4)

    endpoint = '/api/collections/'
    writer = request('POST', endpoint + '_superusers/auth-with-password', {
        'identity': email, 'password': admin_secret})['token']
    request('POST', '/api/collections', {
        'name': 'oasis_readers', 'type': 'auth', 'authRule': '',
        'passwordAuth': {'enabled': True, 'identityFields': ['email']}}, writer)
    reader_email, reader_secret = 'sandbox-reader@example.invalid', secrets.token_hex(32)
    reader_id = request('POST', endpoint + 'oasis_readers/records', {
        'email': reader_email, 'password': reader_secret, 'passwordConfirm': reader_secret}, writer)['id']
    assert re.fullmatch('[a-z0-9]{15}', reader_id)
    rule = f"@request.auth.id = '{reader_id}' && demo_public = true"
    request('POST', '/api/collections', {
        'name': 'oasis_holons', 'type': 'base', 'listRule': rule, 'viewRule': rule,
        'createRule': None, 'updateRule': None, 'deleteRule': None,
        'fields': [{'name': 'oasis_id', 'type': 'text', 'required': True},
                   {'name': 'data_json', 'type': 'text', 'max': 32768},
                   {'name': 'is_deleted', 'type': 'bool'}, {'name': 'demo_public', 'type': 'bool'}],
        'indexes': ['CREATE UNIQUE INDEX idx_oasis_holons_id ON oasis_holons (oasis_id)']}, writer)
    actor = str(uuid4())
    ids = [str(uuid4()) for _ in range(4)]
    endpoint += 'oasis_holons/records'
    stored = {}
    for index, record_id in enumerate(ids):
        visible = index < 3
        row = {'id': record_id, 'name': f'Owned PocketBase record {index + 1}', 'createdByAvatarId': actor,
               'isPublic': visible, 'isDeleted': False, 'metaData': {'DemoSource': 'Owned PocketBase'}}
        stored[record_id] = request('POST', endpoint, {'oasis_id': record_id, 'data_json': json.dumps(row),
            'is_deleted': False, 'demo_public': visible}, writer)['id']
    token = request('POST', '/api/collections/oasis_readers/auth-with-password', {
        'identity': reader_email, 'password': reader_secret})['token']
    published = request('GET', endpoint+'?perPage=5&sort=oasis_id', token=token)
    assert published['totalItems'] == 3 and [row['oasis_id'] for row in published['items']] == sorted(ids[:3])
    assert request('GET', endpoint+'?perPage=5')['totalItems'] == 0
    request('GET', endpoint + '/' + stored[ids[3]], token=token, expected=404)
    request('POST', endpoint, {'oasis_id': str(uuid4()), 'data_json': '{}', 'demo_public': True}, token, 403)
    request('PATCH', endpoint + '/' + stored[ids[0]], {'demo_public': False}, token, 403)
    request('DELETE', endpoint + '/' + stored[ids[0]], token=token, expected=403)
    assert request('GET', endpoint, token=token)['totalItems'] == 3
    return {'ids': ids[:3], 'token': token}


def seed_owned_redis_family(docker, network, marker, created, directory, api_image, source, provider):
    engines = {
        'Garnet': ('ghcr.io/microsoft/garnet@sha256:87e22ffa38533c207c5210ed2c11c39ed34f5b84981837a752ac2b4ec813a674',
                   ['--lua', '--lua-transaction-mode', '--memory', '256m', '--index', '16m']),
        'Redis': ('docker.io/library/redis@sha256:6b645a37f49b0546582468706b32e71a8b7fbb5ba4583d0f9e27a8004716b738', ['redis-server', '--save', '', '--appendonly', 'no']),
        'ValKey': ('docker.io/valkey/valkey@sha256:a2e5c43e94e919e0b8c9771938202c08ed841a45991f11f142ccbf9db61b9b79', ['valkey-server', '--save', '', '--appendonly', 'no']),
        'KeyDB': ('docker.io/eqalpha/keydb@sha256:eceb1806730c7850395b8262300182c2e15a6e5dacbf0b72cbab110518caf43f',
                  ['keydb-server', '--protected-mode', 'no', '--save', '', '--appendonly', 'no']),
        'Dragonfly': ('ghcr.io/dragonflydb/dragonfly@sha256:94891bb22ce2fb0f7a5a3ff1bb3b2fbbc5830e2523293e47723d87fa3e5b1184',
                      ['dragonfly', '--logtostderr', '--dbfilename=', '--proactor_threads=1']),
    }
    image, server = engines[provider]
    alias = provider.lower()
    work = Path(directory) / alias
    work.mkdir(mode=0o700)
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)
    key = b64encode(secrets.token_bytes(32)).decode('ascii')
    acl = work / 'users.acl'
    # Garnet accepts allkeys only. The fresh instance holds the three teaching records,
    # and the named reader has no scan, administration, or mutation commands.
    reader_keys = '~*' if provider == 'Garnet' else '~oasis/private/v1/*'
    acl.write_text(f'user default on #{sha256(writer.encode()).hexdigest()} ~* +@all\n'
                   f'user oasisreader on #{sha256(reader.encode()).hexdigest()} '
                   f'{reader_keys} -@all +get +ping +echo +info +client\n', encoding='ascii')
    acl.chmod(0o444)
    name = marker + '_' + alias
    common = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt', '--network', network]
    acl_args = {'Garnet': ['--auth', 'ACL', '--acl-file', '/run/oasis/users.acl'],
                'Dragonfly': ['--aclfile=/run/oasis/users.acl']}
    docker('create', '--name', name, *common, '--network-alias', alias, '--memory', '512m',
           '--mount', f'type=bind,src={acl},dst=/run/oasis/users.acl,readonly',
           image, *server, *acl_args.get(provider, ['--aclfile', '/run/oasis/users.acl']))
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback
    deadline = time.monotonic() + 35
    while True:
        try:
            with socket.create_connection((str(address), 6379), timeout=1):
                break
        except OSError:
            state = json.loads(docker('inspect', name).stdout)[0]['State']
            if not state['Running'] or time.monotonic() >= deadline:
                logs = docker('logs', '--tail', '15', name, check=False, timeout=10)
                categories = re.findall(r'permission denied|unknown (?:flag|option)|unsupported|out of memory|'
                                        r'bind|cannot|acl|exception', logs.stdout + logs.stderr, re.IGNORECASE)
                raise RuntimeError(f'Owned {provider} did not bind port 6379 (exit {state["ExitCode"]}; '
                                   f'categories {categories[:10]}).') from None
            time.sleep(0.4)
    redis_or_valkey = provider in ('Redis', 'ValKey')
    executable = 'RedisValkeySandboxSeed' if redis_or_valkey else 'RedisFamilySandboxSeed'
    project = source / 'Scripts/TestHosts/Fixtures' / executable / (executable + '.csproj')
    references = ('NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.Common',
                  'NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage', 'StackExchange.Redis',
                  *('NextGenSoftware.OASIS.API.Providers.' + candidate + 'OASIS'
                    for candidate in (('Redis', 'ValKey') if redis_or_valkey else ('Redis', 'KeyDB', 'Dragonfly', 'Garnet'))))
    built = build_owned_api_seed(docker, marker, created, work, api_image, project, references,
                                 'RedisFamilySeedReferences')
    seed_env = work / 'seed.env'
    with os.fdopen(os.open(seed_env, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as config:
        config.write(f'OASIS_REDIS_FAMILY_PROVIDER={provider}\nOASIS_REDIS_FAMILY_SCOPE=owned-runner\n'
                     f'OASIS_REDIS_FAMILY_WRITER={writer}\nOASIS_REDIS_FAMILY_READER={reader}\n'
                     f'OASIS_REDIS_FAMILY_KEY={key}\n')
    seeder = name + '_seed'
    api_name = 'NextGenSoftware.OASIS.API.ONODE.WebAPI'
    docker('create', '--name', seeder, *common, '--env-file', str(seed_env), '--entrypoint', 'dotnet', api_image,
           'exec', '--runtimeconfig', '/app/' + api_name + '.runtimeconfig.json',
           '--depsfile', '/app/' + api_name + '.deps.json', '/app/' + executable + '.dll')
    created.append(('container', seeder))
    seed_env.unlink()
    docker('cp', str(built / (executable + '.dll')), seeder + ':/app/' + executable + '.dll')
    result = docker('start', '-a', seeder, timeout=45)
    prefix = 'OASIS_REDIS_FAMILY_SEED='
    results = [line.removeprefix(prefix) for line in result.stdout.splitlines() if line.startswith(prefix)]
    assert len(results) == 1
    ids = json.loads(results[0])
    assert len(set(ids)) == 3 and all(str(UUID(value)) == value for value in ids)
    return {'ids': ids, 'password': reader, 'key': key}


def seed_owned_scuttlebutt(docker, network, marker, created, directory, api_image, source):
    image = 'node:24.19.0-bookworm@sha256:4196d66a565c6f195728d9952f161f4adfe2ad753052a08b7ec7f1c5a6bda42b'
    work = Path(directory) / 'scuttlebutt'
    work.mkdir(mode=0o700)
    feed = work / 'feed'
    feed.mkdir(mode=0o700)
    service = work / 'service'
    service.mkdir()
    shipped = source / 'Providers/Network/NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS/StorageService'
    for file in ('package.json', 'package-lock.json', 'storage-service.cjs'):
        (service / file).write_bytes((shipped / file).read_bytes())
    user = f'{os.getuid()}:{os.getgid()}'
    installer = marker + '_scuttlebutt_dependencies'
    common = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=sandy-gpt', '--user', user]
    docker('create', '--name', installer, *common, '--network', 'bridge',
           '--mount', f'type=bind,src={service},dst=/service', '--workdir', '/service',
           '-e', 'HOME=/tmp', image, 'npm', 'ci', '--omit=dev', '--cache', '/tmp/npm-cache',
           '--registry', 'https://registry.npmjs.org', '--no-audit', '--no-fund', timeout=180)
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=180)
    writer, reader = secrets.token_hex(32), secrets.token_hex(32)
    key = b64encode(secrets.token_bytes(32)).decode('ascii')
    service_env = work / 'service.env'
    with os.fdopen(os.open(service_env, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as config:
        config.write(f'OASIS_SSB_STORAGE_TOKEN={writer}\nOASIS_SSB_OWNED_READER_TOKEN={reader}\n')
    name = marker + '_scuttlebutt'
    docker('create', '--name', name, *common, '--network', network, '--network-alias', 'scuttlebutt',
           '--env-file', str(service_env), '--memory', '768m',
           '--mount', f'type=bind,src={service},dst=/service,readonly',
           '--mount', f'type=bind,src={feed},dst=/feed',
           image, 'node', '/service/storage-service.cjs', '/feed', '18904')
    created.append(('container', name))
    docker('start', name)
    service_env.unlink()
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(method, route, token, body=None):
        with closing(HTTPConnection(str(address), 18904, timeout=5)) as connection:
            connection.request(method, route, body, {'Authorization': 'Bearer ' + token})
            with connection.getresponse() as response:
                value = response.read(16385)
                assert len(value) <= 16384
                return response.status, value

    def address_when_ready():
        deadline = time.monotonic() + 45
        while True:
            try:
                status, payload = request('GET', '/health', reader)
                if status == 200:
                    return json.loads(payload)['address']
            except (OSError, HTTPException, ValueError):
                if time.monotonic() >= deadline:
                    raise
            if time.monotonic() >= deadline:
                raise RuntimeError('The owned Scuttlebutt feed did not become ready.')
            time.sleep(1)

    feed_id = address_when_ready()
    assert re.fullmatch(r'@[A-Za-z0-9+/=]+\.ed25519', feed_id)
    assert request('PUT', '/kv?key=owned-reader-denial', reader, 'denied')[0] == 403
    assert request('GET', '/keys', reader)[0] == 403
    project = source / 'Scripts/TestHosts/Fixtures/ScuttlebuttSandboxSeed/ScuttlebuttSandboxSeed.csproj'
    built = build_owned_api_seed(docker, marker, created, work, api_image, project, (
        'NextGenSoftware.OASIS.API.Core', 'NextGenSoftware.OASIS.Common', 'NextGenSoftware.Utilities',
        'NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS',
        'NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage',
    ), 'ScuttlebuttSeedReferences')
    seed_env = work / 'seed.env'
    with os.fdopen(os.open(seed_env, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as config:
        config.write('OASIS_SCUTTLEBUTT_SEED_SCOPE=owned-runner\nOASIS_SCUTTLEBUTT_SEED_TOKEN=' +
                     writer + '\nCQL_SCUTTLEBUTT_LOCAL_STORAGE_KEY=' + key + '\n')
    seed = marker + '_scuttlebutt_seed'
    app = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
    docker('create', '--name', seed, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--env-file', str(seed_env),
           '--entrypoint', 'dotnet', api_image,
           'exec', '--runtimeconfig', app + '.runtimeconfig.json', '--depsfile', app + '.deps.json',
           '/app/ScuttlebuttSandboxSeed.dll')
    created.append(('container', seed))
    docker('cp', str(built / 'ScuttlebuttSandboxSeed.dll'), seed + ':/app/ScuttlebuttSandboxSeed.dll')
    result = docker('start', '-a', seed, timeout=65)
    seed_env.unlink()
    receipts = [line.removeprefix('OASIS_SCUTTLEBUTT_SEED=') for line in result.stdout.splitlines()
                if line.startswith('OASIS_SCUTTLEBUTT_SEED=')]
    if len(receipts) != 1:
        raise RuntimeError('The signed feed seed did not emit one native receipt.')
    ids = json.loads(receipts[0])
    assert len(ids) == len(set(ids)) == 3 and all(str(UUID(identity)) == identity for identity in ids)
    docker('restart', '--timeout', '15', name, timeout=35)
    resumed = json.loads(docker('inspect', name).stdout)[0]
    assert resumed['NetworkSettings']['Networks'][network]['IPAddress'] == str(address)
    assert address_when_ready() == feed_id
    return {'ids': ids, 'reader': reader, 'key': key}


def seed_owned_minio(docker, network, marker, created, directory, api_image, source):
    access = 'oasisfixture'
    password = secrets.token_hex(24)
    reader = 'oasisreader'
    reader_password = secrets.token_hex(24)
    key = b64encode(secrets.token_bytes(32)).decode('ascii')
    name = marker + '_minio'
    engine = 'ghcr.io/coollabsio/minio:RELEASE.2025-04-22T22-12-26Z'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'minio', '--memory', '768m',
           '-e', 'MINIO_ROOT_USER=' + access, '-e', 'MINIO_ROOT_PASSWORD=' + password,
           engine, 'server', '/data', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback
    deadline = time.monotonic() + 60
    while True:
        try:
            with closing(HTTPConnection(str(address), 9000, timeout=3)) as connection:
                connection.request('GET', '/minio/health/live')
                with connection.getresponse() as response:
                    if response.status == 200:
                        break
        except (OSError, HTTPException):
            pass
        if time.monotonic() >= deadline:
            raise RuntimeError('The owned MinIO engine did not become healthy.')
        time.sleep(1)

    work = Path(directory) / 'minio'
    work.mkdir(mode=0o700)
    project = source / 'Scripts/TestHosts/Fixtures/MinioSandboxSeed/MinioSandboxSeed.csproj'
    built = build_owned_api_seed(docker, marker, created, work, api_image, project, (
        'AWSSDK.Core', 'AWSSDK.S3', 'NextGenSoftware.OASIS.API.Core',
        'NextGenSoftware.OASIS.Common', 'NextGenSoftware.Utilities',
        'NextGenSoftware.OASIS.API.Providers.MinIOOASIS',
        'NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage',
        'NextGenSoftware.OASIS.Providers.Shared.S3',
    ), 'MinioSeedReferences')

    seed_env = work / 'seed.env'
    with os.fdopen(os.open(seed_env, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as config:
        config.write('OASIS_MINIO_SEED_SCOPE=owned-runner\nOASIS_MINIO_SEED_ACCESS=' + access +
                     '\nOASIS_MINIO_SEED_PASSWORD=' + password + '\nCQL_MINIO_LOCAL_STORAGE_KEY=' + key + '\n')
    seeder = marker + '_minio_seed'
    api_name = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
    docker('create', '--name', seeder, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--env-file', str(seed_env),
           '--entrypoint', 'dotnet', api_image,
           'exec', '--runtimeconfig', api_name + '.runtimeconfig.json', '--depsfile', api_name + '.deps.json',
           '/app/MinioSandboxSeed.dll')
    created.append(('container', seeder))
    docker('cp', str(built / 'MinioSandboxSeed.dll'), seeder + ':/app/MinioSandboxSeed.dll')
    result = docker('start', '-a', seeder, timeout=45)
    seed = [line.removeprefix('OASIS_MINIO_SEED=') for line in result.stdout.splitlines()
            if line.startswith('OASIS_MINIO_SEED=')]
    if len(seed) != 1:
        raise RuntimeError('The owned MinIO seed did not emit one native receipt.')
    ids = json.loads(seed[0])
    assert len(ids) == len(set(ids)) == 3 and all(str(UUID(key_id)) == key_id for key_id in ids)
    seed_env.unlink()

    policy = work / 'oasis-minio-query.json'
    policy.write_text(json.dumps({'Version': '2012-10-17', 'Statement': [
        {'Effect': 'Allow', 'Action': ['s3:GetObject'], 'Resource': 'arn:aws:s3:::oasis-sandbox/oasis/*'},
        {'Effect': 'Allow', 'Action': ['s3:ListBucket'], 'Resource': 'arn:aws:s3:::oasis-sandbox',
         'Condition': {'StringEquals': {'s3:prefix':
                      ['oasis-avatars/', 'oasis-avatar-details/', 'oasis-holons/', 'oasis-indexes/']}}},
    ]}), encoding='utf-8')
    docker('cp', str(policy), f'{name}:/tmp/oasis-minio-query.json')
    def admin(*args):
        return docker('exec', '-e', f'MC_HOST_owned=http://{access}:{password}@127.0.0.1:9000',
                      name, '/usr/bin/mc', 'admin', *args, timeout=20)
    admin('user', 'add', 'owned', reader, reader_password)
    admin('policy', 'create', 'owned', 'oasisquery', '/tmp/oasis-minio-query.json')
    admin('policy', 'attach', 'owned', 'oasisquery', '--user', reader)
    verified = docker('exec', '-e', f'MC_HOST_reader=http://{reader}:{reader_password}@127.0.0.1:9000',
                      name, '/usr/bin/mc', 'mb', 'reader/oasis-reader-denied', check=False, timeout=10)
    if verified.returncode == 0 or 'denied' not in verified.stderr.lower():
        raise RuntimeError('The owned MinIO reader did not deny bucket creation.')
    return {'ids': ids, 'password': reader_password, 'key': key}


def seed_owned_milvus(docker, network, marker, created, directory):
    name = marker + '_milvus'
    reader_password = 'Aa7!' + secrets.token_hex(12)
    config = Path(directory) / 'milvus-user.yaml'
    config.write_text(
        'etcd:\n  use: { embed: true }\n  data: { dir: /var/lib/milvus/etcd }\n'
        '  endpoints: 127.0.0.1:2379\ncommon:\n  storageType: local\n'
        '  security:\n    authorizationEnabled: true\n'
        'mq:\n  type: rocksmq\nrocksmq:\n  path: /var/lib/milvus/rdb_data\n'
        'localStorage:\n  path: /var/lib/milvus/data\n'
        'proxy:\n  port: 19532\n  http: { port: 19530, enabled: true }\n'
        'rootCoord:\n  dmlChannelNum: 4\n', encoding='utf-8')
    etcd = Path(directory) / 'milvus-etcd.yaml'
    etcd.write_text('listen-client-urls: http://127.0.0.1:2379\n'
                    'advertise-client-urls: http://127.0.0.1:2379\n'
                    'quota-backend-bytes: 134217728\n', encoding='utf-8')
    image = 'docker.io/milvusdb/milvus@sha256:e6066d0afc4eeab69b7c9269e49be2b9ae54c740a21c05f230c4e5743c646ee3'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'milvus',
           '--cpus', '2', '--memory', '4g', '-e', 'ETCD_USE_EMBED=true',
           '-e', 'ETCD_DATA_DIR=/var/lib/milvus/etcd', '-e', 'ETCD_CONFIG_PATH=/etc/oasis-etcd.yaml',
           '-e', 'COMMON_STORAGETYPE=local', '-e', 'DEPLOY_MODE=STANDALONE',
           '-e', 'GOMAXPROCS=2', '-e', 'OMP_NUM_THREADS=2',
           '-v', f'{config}:/milvus/configs/user.yaml:ro', '-v', f'{etcd}:/etc/oasis-etcd.yaml:ro',
           image, 'milvus', 'run', 'standalone', timeout=240)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(operation, body, token='root:Milvus'):
        headers = {'Content-Type': 'application/json', 'Request-Timeout': '10'}
        if token is not None:
            headers['Authorization'] = 'Bearer ' + token
        with closing(HTTPConnection(str(address), 19530, timeout=15)) as connection:
            connection.request('POST', '/v2/vectordb/' + operation, json.dumps(body), headers)
            with connection.getresponse() as response:
                raw = response.read(262145)
                if len(raw) > 262144:
                    raise RuntimeError('Owned Milvus response exceeded the fixture budget.')
                return response.status, json.loads(raw) if response.status == 200 else {}

    def post(operation, body, token='root:Milvus'):
        status, result = request(operation, body, token)
        if status != 200 or result.get('code') != 0:
            raise RuntimeError(f'Owned Milvus {operation} failed (HTTP {status}, code {result.get("code")}).')
        return result.get('data')

    def wait_until(label, probe, timeout):
        deadline = time.monotonic() + timeout
        while True:
            try:
                if probe():
                    return
            except (OSError, HTTPException, ValueError, RuntimeError):
                if time.monotonic() >= deadline:
                    raise
            if time.monotonic() >= deadline:
                raise RuntimeError('Owned Milvus did not reach ' + label + '.')
            time.sleep(2)

    wait_until('empty catalogue', lambda: post('collections/list', {}) == [], 120)
    source = {'collectionName': 'oasis_holons'}
    fields = [
        {'fieldName': 'id', 'dataType': 'VarChar', 'isPrimary': True,
         'elementTypeParams': {'max_length': '64'}},
        {'fieldName': 'doc', 'dataType': 'VarChar', 'elementTypeParams': {'max_length': '65535'}},
        {'fieldName': 'vector', 'dataType': 'FloatVector', 'elementTypeParams': {'dim': '2'}},
    ]
    post('collections/create', {
        **source, 'params': {'consistencyLevel': 'Strong'},
        'schema': {'autoId': False, 'enableDynamicField': False, 'fields': fields},
        'indexParams': [{'fieldName': 'vector', 'indexName': 'vector_idx', 'metricType': 'L2',
                         'params': {'index_type': 'FLAT'}}],
    })
    wait_until('loaded collection',
               lambda: post('collections/describe', source)['load'] == 'LoadStateLoaded', 60)
    owner = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    records = []
    for index, key in enumerate(ids, start=1):
        row = {'Id': key, 'CreatedByAvatarId': owner, 'Name': f'Owned Milvus record {index}',
               'IsPublic': True, 'MetaData': {'DemoSource': 'Owned Milvus'}}
        records.append({'id': key, 'doc': json.dumps(row, separators=(',', ':')), 'vector': [float(index), 1.0]})
    assert post('entities/insert', {**source, 'data': records})['insertCount'] == len(ids)
    role = {'roleName': 'oasis_query'}
    user = {'userName': 'oasis_reader'}
    post('roles/create', role)
    post('users/create', {**user, 'password': reader_password})
    post('roles/grant_privilege_v2', {**role, **source, 'dbName': 'default', 'privilege': 'Query'})
    post('users/grant_role', {**user, **role})
    query = {**source, 'filter': 'id in ' + json.dumps(ids), 'outputFields': ['id'],
             'limit': 4, 'consistencyLevel': 'Strong'}
    token = user['userName'] + ':' + reader_password
    wait_until('three queryable rows', lambda: sorted(row['id'] for row in post('entities/query', query, token))
               == sorted(ids), 60)
    anonymous_status, anonymous = request('entities/query', query, None)
    assert anonymous_status in (401, 403) or (anonymous_status == 200 and anonymous.get('code') not in (None, 0))
    denied_key = str(uuid4())
    write_status, write = request('entities/insert', {
        **source, 'data': [{'id': denied_key, 'doc': '{}', 'vector': [0.0, 1.0]}],
    }, token)
    assert write_status in (401, 403) or (write_status == 200 and write.get('code') not in (None, 0))
    return {'ids': ids, 'password': reader_password}


def seed_owned_arcade(docker, network, marker, created, directory, image):
    name = marker + '_arcade'
    native_network = marker + '_arcade_native'
    docker('network', 'create', '--internal', '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', native_network)
    created.append(('network', native_network))
    root_password = secrets.token_hex(32)
    reader_password = secrets.token_hex(32)
    groups = Path(directory) / 'arcadedb-groups.json'
    groups.write_text(json.dumps({'version': 1, 'databases': {'*': {'groups': {
        'admin': {'resultSetLimit': -1, 'readTimeout': -1,
                  'access': ['updateSecurity', 'updateSchema', 'updateDatabaseSettings'],
                  'types': {'*': {'access': ['createRecord', 'readRecord', 'updateRecord', 'deleteRecord']}}},
        'oasis_query': {'resultSetLimit': 100, 'readTimeout': 15000, 'access': [],
                        'types': {'Holon': {'access': ['readRecord']}}},
        '*': {'resultSetLimit': 0, 'access': [], 'types': {'*': {'access': []}}},
    }}}}), encoding='utf-8')
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', native_network, '--network-alias', 'arcade-engine',
           '--memory', '1200m', '-e', 'JAVA_OPTS=-Darcadedb.server.rootPassword=' + root_password,
           '--mount', f'type=bind,src={groups},dst=/home/arcadedb/config/server-groups.json,readonly',
           'arcadedata/arcadedb:25.10.1', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {native_network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][native_network]['IPAddress'])
    assert address.is_private and not address.is_loopback

    def request(path, body=None, reader=False):
        account, password = ('oasis_reader', reader_password) if reader else ('root', root_password)
        authorization = b64encode((account + ':' + password).encode('ascii')).decode('ascii')
        with closing(HTTPConnection(str(address), 2480, timeout=5)) as connection:
            connection.request('GET' if body is None else 'POST', path,
                               body=None if body is None else json.dumps(body),
                               headers={'Authorization': 'Basic ' + authorization, 'Content-Type': 'application/json'})
            with connection.getresponse() as response:
                content = response.read(65537)
                if not 200 <= response.status < 300 or len(content) > 65536:
                    raise RuntimeError('Owned ArcadeDB native operation failed with HTTP ' + str(response.status))
        return json.loads(content) if content else {}

    deadline = time.monotonic() + 75
    while True:
        try:
            request('/api/v1/server')
            break
        except (OSError, HTTPException, RuntimeError):
            if time.monotonic() >= deadline:
                raise RuntimeError('Owned ArcadeDB was not ready.') from None
            time.sleep(1)
    request('/api/v1/server', {'command': 'create database oasis'})
    def sql(statement, params=None):
        return request('/api/v1/command/oasis', {'language': 'sql', 'command': statement,
                                                 'params': params or {}})

    sql('CREATE DOCUMENT TYPE Holon')
    sql('CREATE PROPERTY Holon.oasisId STRING')
    sql('CREATE PROPERTY Holon.doc STRING')
    sql('CREATE PROPERTY Holon.cqlVersion INTEGER')
    sql('CREATE PROPERTY Holon.cqlDeleted BOOLEAN')
    owner = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    for index, record_id in enumerate(ids, start=1):
        row = {'id': record_id, 'createdByAvatarId': owner, 'name': f'Owned ArcadeDB record {index}',
               'isPublic': True, 'metadata': {'DemoSource': 'Owned ArcadeDB'}}
        sql('INSERT INTO Holon SET oasisId = :id, doc = :doc, cqlVersion = 1, cqlDeleted = false',
            {'id': record_id, 'doc': json.dumps(row, separators=(',', ':'))})
    user = {'name': 'oasis_reader', 'password': reader_password, 'databases': {'oasis': ['oasis_query']}}
    request('/api/v1/server', {'command': 'create user ' + json.dumps(user)})
    proof = request('/api/v1/query/oasis', {'language': 'sql', 'command': 'SELECT oasisId FROM Holon ORDER BY oasisId'},
                    reader=True)
    assert [row['oasisId'] for row in proof['result']] == sorted(ids)
    proxy_script = r"""
const http = require('node:http');
const { timingSafeEqual } = require('node:crypto');
const expected = Buffer.from('Basic ' + Buffer.from('oasis_reader:' + process.env.ARCADE_READER_PASSWORD).toString('base64'));
const queryPrefixes = [
  'SELECT oasisId FROM Holon LIMIT 1',
  'SELECT count(*) AS pending FROM Holon WHERE ',
  'SELECT oasisId, doc FROM Holon WHERE ',
  'SELECT oasisId FROM Holon ORDER BY oasisId'
];
const server = http.createServer(async (request, response) => {
  const reply = (status, code) => {
    response.writeHead(status, { 'Content-Type': 'application/json' });
    response.end(JSON.stringify({ code }));
  };
  const authorization = Buffer.from(request.headers.authorization ?? '');
  if (authorization.length !== expected.length || !timingSafeEqual(authorization, expected))
    return reply(401, 'OWNED_ARCADE_READER_AUTH_REQUIRED');
  if (request.method !== 'POST' || request.url !== '/api/v1/query/oasis')
    return reply(403, 'OWNED_ARCADE_READER_QUERY_ONLY');

  let size = 0;
  const parts = [];
  try {
    for await (const chunk of request) {
      size += chunk.length;
      if (size > 65536) return reply(413, 'OWNED_ARCADE_QUERY_TOO_LARGE');
      parts.push(chunk);
    }
    const query = JSON.parse(Buffer.concat(parts).toString('utf8'));
    if (query?.language !== 'sql' || typeof query.command !== 'string' || query.command.includes(';') ||
        !queryPrefixes.some(prefix => query.command.startsWith(prefix)))
      return reply(403, 'OWNED_ARCADE_READER_QUERY_ONLY');

    const body = JSON.stringify(query);
    const upstream = http.request({
      hostname: 'arcade-engine', port: 2480, method: 'POST', path: '/api/v1/query/oasis',
      headers: { Authorization: expected.toString(), 'Content-Type': 'application/json',
                 'Content-Length': Buffer.byteLength(body) },
      timeout: 20000
    }, native => {
      response.writeHead(native.statusCode, { 'Content-Type': 'application/json' });
      native.on('error', () => response.destroy());
      native.pipe(response);
    });
    upstream.on('timeout', () => upstream.destroy());
    upstream.on('error', () => {
      if (response.headersSent) response.destroy();
      else reply(502, 'OWNED_ARCADE_NATIVE_UNAVAILABLE');
    });
    upstream.end(body);
  } catch {
    if (!response.headersSent) reply(400, 'OWNED_ARCADE_QUERY_INVALID');
  }
});
server.listen(2480, '0.0.0.0');
process.once('SIGTERM', () => server.close());
"""
    router = marker + '_arcade_reader'
    keyfile = Path(directory) / 'arcadedb-reader.env'
    with os.fdopen(os.open(keyfile, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as token_file:
        token_file.write('ARCADE_READER_PASSWORD=' + reader_password + '\n')
    docker('create', '--name', router, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'arcadedb', '--memory', '128m',
           '--env-file', str(keyfile), '--entrypoint', 'node', image, '-e', proxy_script)
    created.append(('container', router))
    docker('network', 'connect', native_network, router)
    docker('start', router)
    keyfile.unlink()
    proxy = json.loads(docker('inspect', router).stdout)[0]
    assert proxy['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(proxy['NetworkSettings']['Networks']) == {network, native_network}
    proxy_address = ipaddress.IPv4Address(proxy['NetworkSettings']['Networks'][network]['IPAddress'])
    assert proxy_address.is_private and not proxy_address.is_loopback
    auth = 'Basic ' + b64encode(('oasis_reader:' + reader_password).encode('ascii')).decode('ascii')

    def through_reader(route, command):
        data = json.dumps({'language': 'sql', 'command': command})
        with closing(HTTPConnection(str(proxy_address), 2480, timeout=6)) as connection:
            connection.request('POST', route, data, {'Authorization': auth, 'Content-Type': 'application/json'})
            with connection.getresponse() as response:
                return response.status, json.loads(response.read(65536))

    deadline = time.monotonic() + 20
    while True:
        try:
            code, routed = through_reader('/api/v1/query/oasis', 'SELECT oasisId FROM Holon ORDER BY oasisId')
            break
        except (OSError, HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(1)
    assert code == 200 and [row['oasisId'] for row in routed['result']] == sorted(ids)
    denied, error = through_reader('/api/v1/command/oasis', 'UPDATE Holon SET doc = null')
    assert denied == 403 and error['code'] == 'OWNED_ARCADE_READER_QUERY_ONLY'
    denied, error = through_reader('/api/v1/query/oasis', 'UPDATE Holon SET doc = null')
    assert denied == 403 and error['code'] == 'OWNED_ARCADE_READER_QUERY_ONLY'
    current = sql('SELECT doc FROM Holon WHERE oasisId = :id', {'id': ids[0]})['result']
    assert len(current) == 1 and json.loads(current[0]['doc'])['id'] == ids[0]
    return {'ids': ids, 'password': reader_password}


def seed_owned_postgres(docker, network, marker, created, *, vector, timescale=False, shared_id=None):
    assert not (vector and timescale)
    provider = 'timescale' if timescale else 'pgvector' if vector else 'postgres'
    image = 'pgvector/pgvector:pg17' if vector else 'postgres:17'
    tune = []
    if timescale:
        image = 'docker.io/timescale/timescaledb@sha256:9192a05d435e360c861cfdb0f4b9f5ae11d33609713163465e46a64fcc577d49'
        tune = ['-e', 'TS_TUNE_MEMORY=512MB', '-e', 'TS_TUNE_NUM_CPUS=2']
    name = marker + '_' + provider
    database = 'oasis_' + provider
    password = secrets.token_hex(32)
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', provider,
           '--memory', '768m', '-e', 'POSTGRES_DB=' + database,
           '-e', 'POSTGRES_PASSWORD=' + secrets.token_hex(32), *tune, image, timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    deadline = time.monotonic() + 60
    while docker('exec', name, 'pg_isready', '-h', '127.0.0.1', '-U', 'postgres', '-d', database,
                 check=False, timeout=5).returncode:
        if time.monotonic() >= deadline:
            raise RuntimeError(f'Owned {provider} engine was not ready.')
        time.sleep(1)
    owner = str(uuid4())
    ids = [shared_id or str(uuid4()), str(uuid4()), str(uuid4())]
    if vector:
        document_column = 'doc'
        statements = [
            'CREATE EXTENSION vector;',
            'CREATE TABLE oasis_holons (id uuid PRIMARY KEY, doc jsonb NOT NULL, username text, email text, '
            'parent_holon_id text, embedding vector(1536), updated_at timestamptz NOT NULL DEFAULT now());',
        ]
    else:
        document_column = 'data_json'
        statements = [
            'CREATE TABLE oasis_holons (id uuid PRIMARY KEY, parent_holon_id uuid, holon_type int NOT NULL DEFAULT 0, '
            'is_deleted boolean NOT NULL DEFAULT false, created_date timestamptz NOT NULL DEFAULT now(), '
            'modified_date timestamptz NOT NULL DEFAULT now(), data_json text NOT NULL);',
        ]
    if timescale:
        statements = [
            'CREATE EXTENSION IF NOT EXISTS timescaledb;',
            'CREATE TABLE oasis_holons (id uuid NOT NULL, parent_holon_id uuid, holon_type int NOT NULL DEFAULT 0, '
            'is_deleted boolean NOT NULL DEFAULT false, created_date timestamptz NOT NULL DEFAULT now(), '
            'modified_date timestamptz NOT NULL DEFAULT now(), data_json text NOT NULL, PRIMARY KEY (id, created_date));',
            "DO $$ BEGIN PERFORM create_hypertable('oasis_holons', 'created_date'); END; $$;",
        ]
    statements.extend([
        "CREATE ROLE oasis_reader LOGIN PASSWORD '" + password + "';",
        'REVOKE CREATE ON SCHEMA public FROM PUBLIC;',
        'GRANT USAGE ON SCHEMA public TO oasis_reader;',
        'GRANT SELECT ON oasis_holons TO oasis_reader;',
    ])
    for index, record_id in enumerate(ids, start=1):
        row = {'id': record_id, 'createdByAvatarId': owner, 'name': f'Owned {provider} record {index}',
               'isPublic': True, 'metadata': {'DemoSource': f'Owned {provider}'}}
        if not vector:
            row = {'Id': record_id, 'CreatedByAvatarId': owner, 'Name': f'Owned {provider} record {index}',
                   'IsPublic': True, 'IsDeleted': False, 'MetaData': {'DemoSource': f'Owned {provider}'}}
        doc = json.dumps(row, separators=(',', ':')).replace("'", "''")
        statements.append(f"INSERT INTO oasis_holons(id, {document_column}) VALUES ('{record_id}', '{doc}');")
    public_key = 'isPublic' if vector else 'IsPublic'
    statements.extend([
        'SET ROLE oasis_reader;',
        "SELECT has_table_privilege(current_user, 'public.oasis_holons', 'INSERT,UPDATE,DELETE,TRUNCATE');",
        f"SELECT id FROM oasis_holons WHERE {document_column}::jsonb->>'{public_key}' = 'true' ORDER BY id;",
    ])
    result = subprocess.run(['docker', 'exec', '-i', name, 'psql', '-qAt', '-v', 'ON_ERROR_STOP=1',
                             '-v', 'VERBOSITY=verbose', '-U', 'postgres', '-d', database], input='\n'.join(statements), text=True,
                            capture_output=True, timeout=35)
    if result.returncode or result.stdout.splitlines() != ['f', *sorted(ids)]:
        codes = re.findall(r'(?m)^ERROR:[ ]+([0-9A-Z]{5}):', result.stderr)
        rows = result.stdout.splitlines()
        raise RuntimeError(f'Owned {provider} read-only role did not verify: exit {result.returncode}, '
                           f'SQLSTATE {codes}, read-only marker {rows[:1] == ["f"]}, '
                           f'exact identities {sum(row in ids for row in rows)}/{len(ids)}.')
    return {'ids': ids, 'password': password}


def verify_owned_dynamo_pricing(docker, mongo, marker):
    from decimal import Decimal

    database = json.dumps(marker + '_outbox')
    script = """
const operations = db.getSiblingDB(DATABASE).subscription_usage_outbox_v1;
const rows = operations.find({"ResourceObservations.Provider": "DynamoDBOASIS"},
    {State:1, ObservedOutcome:1, ResourceObservations:1, ProviderAttempts:1, Receipts:1}).limit(100).toArray();
const priced = [];
for (const row of rows) {
    if (row.State !== "settled" || row.ObservedOutcome !== "succeeded") throw Error("Unsettled DynamoDB attempt");
    for (const attempt of row.ProviderAttempts.filter(value => value.Provider === "DynamoDBOASIS")) {
        const batches = row.ResourceObservations.filter(value => value.ClientRequestId === attempt.ClientRequestId
            && value.ProviderRequestId === attempt.ProviderRequestId && value.Provider === attempt.Provider);
        const receipts = row.Receipts.filter(value => value.ClientRequestId === attempt.ClientRequestId
            && value.ProviderRequestId === attempt.ProviderRequestId && value.Provider === attempt.Provider);
        if (batches.length < 1 || receipts.length !== 1 ||
            attempt.ResourceCaptureCount !== batches.length ||
            receipts[0].CostSource !== "DynamoDB-configured-read-capacity-tariff") throw Error("Unbound DynamoDB receipt");
        const original = batches.flatMap(value => value.Observations);
        const identities = values => values.map(value => EJSON.stringify(value)).sort().join("|");
        if (identities(original) !== identities(receipts[0].NativeResourceUsage)) throw Error("Changed DynamoDB evidence");
        const totals = {};
        for (const value of original) {
            if (value.View !== "Total") continue;
            if (!value.NativeRequestId || value.ResourceScope !== "us-east-1/table/OasisHolons")
                throw Error("Unexpected DynamoDB capacity scope");
            totals[value.NativeRequestId] ??= {};
            totals[value.NativeRequestId][value.Unit] = value.Quantity.toString();
        }
        priced.push({cost: receipts[0].ActualCostUsd.toString(), totals: Object.values(totals)});
    }
}
print(JSON.stringify(priced));
""".replace('DATABASE', database)
    measurements = json.loads(docker('exec', mongo, 'mongosh', '--quiet', '--eval', script, timeout=10).stdout)
    rate = Decimal('0.000000125')
    assert 4 <= len(measurements) < 100
    total_units = Decimal(0)
    total_cost = Decimal(0)
    for receipt in measurements:
        assert receipt['totals']
        units = sum(Decimal(group.get('read-capacity-units') or group['capacity-units']) for group in receipt['totals'])
        cost = Decimal(receipt['cost'])
        assert units > 0 and cost == units * rate
        total_units += units
        total_cost += cost
    return {'settledAttempts': len(measurements), 'readCapacityUnits': str(total_units),
            'usdPerUnit': str(rate), 'actualCostUsd': str(total_cost)}


def seed_owned_dynamodb(docker, network, marker, created, *, routing_writer=False):
    name = marker + '_dynamo'
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=sandy-gpt', '--network', network, '--network-alias', 'dynamodb',
           '--memory', '768m', 'amazon/dynamodb-local:2.5.4',
           '-jar', 'DynamoDBLocal.jar', '-inMemory', '-sharedDb', timeout=180)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    assert state['Config']['Labels']['oasis.startup.owner'] == marker
    assert set(state['NetworkSettings']['Networks']) == {network}
    address = ipaddress.IPv4Address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    assert address.is_private and not address.is_loopback
    credentials = dict(os.environ, AWS_ACCESS_KEY_ID='sandbox', AWS_SECRET_ACCESS_KEY='sandboxLocal1',
                       AWS_SESSION_TOKEN='', AWS_EC2_METADATA_DISABLED='true', AWS_PAGER='')
    command = ['aws', '--endpoint-url', f'http://{address}:8000', '--region', 'us-east-1',
               '--no-cli-pager', '--output', 'json', '--cli-connect-timeout', '2', '--cli-read-timeout', '3', 'dynamodb']

    def request(operation, *args, ready=False):
        result = subprocess.run(command + [operation, *args], env=credentials,
                                capture_output=True, text=True, timeout=10)
        if not ready and result.returncode:
            raise RuntimeError('Owned DynamoDB native operation failed: ' + operation)
        return result

    deadline = time.monotonic() + 45
    while request('list-tables', ready=True).returncode:
        if time.monotonic() >= deadline:
            raise RuntimeError('Owned DynamoDB Local was not ready.')
        time.sleep(1)
    if routing_writer:
        return {'ServiceUrl': 'http://dynamodb:8000', 'Region': 'us-east-1',
                'AccessKey': credentials['AWS_ACCESS_KEY_ID'], 'SecretKey': credentials['AWS_SECRET_ACCESS_KEY']}
    table = json.loads(request('create-table', '--table-name', 'OasisHolons', '--billing-mode', 'PAY_PER_REQUEST',
                              '--key-schema', 'AttributeName=id,KeyType=HASH',
                              '--attribute-definitions', 'AttributeName=id,AttributeType=S').stdout)
    assert table['TableDescription']['TableName'] == 'OasisHolons'
    request('wait', 'table-exists', '--table-name', 'OasisHolons')
    owner = str(uuid4())
    ids = [str(uuid4()) for _ in range(3)]
    for index, record_id in enumerate(ids, start=1):
        row = {'Id': record_id, 'CreatedByAvatarId': owner, 'Name': f'Owned DynamoDB record {index}',
               'IsPublic': True, 'MetaData': {'DemoSource': 'Owned DynamoDB Local'}}
        key = {'id': {'S': record_id}}
        item = dict(key, data_json={'S': json.dumps(row, separators=(',', ':'))})
        request('put-item', '--table-name', 'OasisHolons', '--item', json.dumps(item),
                '--condition-expression', 'attribute_not_exists(id)')
        stored = json.loads(request('get-item', '--table-name', 'OasisHolons',
                                    '--key', json.dumps(key), '--consistent-read').stdout)
        assert stored['Item'] == item
    batch = json.loads(request('batch-get-item', '--return-consumed-capacity', 'INDEXES',
                               '--request-items', json.dumps({'OasisHolons': {
                                   'ConsistentRead': True, 'Keys': [{'id': {'S': identity}} for identity in ids],
                               }})).stdout)
    assert not batch.get('UnprocessedKeys')
    assert sorted(row['id']['S'] for row in batch['Responses']['OasisHolons']) == sorted(ids)
    capacity, = batch['ConsumedCapacity']
    assert capacity['TableName'] == 'OasisHolons' and capacity['CapacityUnits'] > 0
    return ids


def read_urbit_browser_source():
    value = os.environ.get('OASIS_SANDBOX_URBIT_BROWSER_SOURCE')
    if value is None:
        return None
    if len(value) > 4096:
        raise ValueError('Bounded owned Urbit source description required.')
    source = json.loads(value)
    assert set(source) == {'host', 'port', 'token', 'certificate', 'network'}
    marker = 'urbit-contacts-' + os.environ['GITHUB_RUN_ID'] + '-' + os.environ['GITHUB_RUN_ATTEMPT']
    assert source['network'] == marker + '-http'
    host = ipaddress.IPv4Address(source['host'])
    assert host.is_private and not host.is_loopback and not host.is_unspecified
    assert type(source['port']) is int and 1024 <= source['port'] <= 65535
    assert isinstance(source['token'], str) and len(source['token']) <= 256
    assert re.fullmatch(r'0v[0-9a-v]+(?:\.[0-9a-v]+)*', source['token'])
    certificate = Path(source['certificate']).resolve(strict=True)
    assert certificate.is_relative_to(Path(os.environ['RUNNER_TEMP']).resolve(strict=True))
    assert certificate.is_file() and certificate.stat().st_size <= 8192
    source['certificate'] = certificate
    return source


def configure_urbit_owner(environment, owner, source):
    cids = ['0v1', '0v2', '0v3']
    connection = str(uuid4())
    dna = json.loads(environment['OASIS_DNA_JSON'])
    dna['OASIS']['NativeImport']['AllowPrivateAddresses'] = True
    admission = json.loads(environment['PREPARED_STORAGE_ADMISSION_JSON'])
    admission['queryOnlyProviders'].append('UrbitOASIS')
    admission['queryTariffs'].append(dict(admission['queryTariffs'][0], provider='UrbitOASIS'))
    environment.update(OASIS_DNA_JSON=json.dumps(dna, separators=(',', ':')),
                       PREPARED_STORAGE_ADMISSION_JSON=json.dumps(admission, separators=(',', ':')),
                       CQL_URBIT_QUERY_ORIGIN=f"https://{source['host']}:{source['port']}/",
                       CQL_URBIT_QUERY_SHIP='~zod', CQL_URBIT_QUERY_SESSION_TOKEN=source['token'],
                       CQL_URBIT_QUERY_OWNER=owner, CQL_URBIT_QUERY_CONNECTION_ID=connection,
                       CQL_URBIT_QUERY_PAGE_IDS=json.dumps(cids, separators=(',', ':')),
                       SSL_CERT_FILE='/run/owned-urbit-ca.pem')
    ids = []
    for cid in cids:
        identity = f'oasis-native-import\n{owner}\nUrbitOASIS\ncontacts/v1/book\n{cid}\n{connection}'
        digest = bytearray(sha256(identity.encode('ascii')).digest()[:16])
        digest[7] = (digest[7] & 0x0f) | 0x80
        digest[8] = (digest[8] & 0x3f) | 0x80
        ids.append(str(UUID(bytes_le=bytes(digest))))
    return ids


def image_health_ready(state):
    test = state.get('Config', {}).get('Healthcheck', {}).get('Test', [])
    if not test or test[0] not in ('CMD', 'CMD-SHELL'):
        raise RuntimeError('Full image must declare an executable Docker healthcheck.')
    observed = state['State']
    if not observed['Running']:
        raise RuntimeError('Full image exited before Docker health readiness.')
    health = observed.get('Health', {})
    status = health.get('Status')
    if status == 'starting':
        return False
    if status != 'healthy' or not health.get('Log') or health['Log'][-1]['ExitCode'] != 0:
        raise RuntimeError('Full image Docker healthcheck failed or has no successful execution.')
    return True


def startup_failure_summary(state, output):
    # Keep only runtime type and method identifiers. Exception messages,
    # environment values, and source paths can contain protected fixture data.
    exception_types = re.findall(
        r'(?m)^\s*(?:Unhandled exception\.\s+|--->\s+)((?:System|Microsoft|MongoDB|NextGenSoftware)\.[\w.]*Exception):',
        output,
    )
    frames = re.findall(r'(?m)^\s+at (NextGenSoftware\.[\w.+<>]+)\(', output)
    return {
        'exitCode': state['ExitCode'],
        'outOfMemory': state['OOMKilled'],
        'exceptionTypes': list(dict.fromkeys(exception_types))[:8],
        'applicationFrames': list(dict.fromkeys(frames))[:12],
    }


def starnet_web5_dna(fixture_environment):
    """Budget the aggregate request stream from one isolated runner address."""
    dna = json.loads(fixture_environment['OASIS_DNA_JSON'])
    # All browser projects, anonymous requests and SDK readbacks share one IP.
    # Keep the limiter active without imposing a single visitor's quota on the suite.
    dna['OASIS']['Security']['RateLimiting']['RequestsPerWindow'] = 1200
    return dna


def run_starnet_checks(command, environment, runner=run_owned_browser):
    results = {}
    dedicated = any(environment.get(name) == 'true' for name in ('OASIS_STARTUP_STARNET_PUSH', 'OASIS_STARTUP_STARNET_EMAIL', 'OASIS_STARTUP_STARNET_HEDERA', 'OASIS_STARTUP_STARNET_PINATA'))
    if environment.get('OASIS_STARTUP_STARNET_PLANS') == 'true':
        if dedicated or environment.get('OASIS_STARTUP_STARNET_MINT_SANDBOX') == 'true':
            raise RuntimeError('The dedicated Plans job cannot be combined with other provider jobs.')
        phases = (('browser', 1200),)
    else:
        phases = (('browser', 600),) if dedicated else (('smoke', 900), ('browser', 3600))
    for phase, timeout in phases:
        print(f'STARNET {phase}: starting against owned shipping services.', flush=True)
        started = time.monotonic()
        try:
            result = runner(command + [phase], environment, timeout=timeout)
            status = 'passed' if result.returncode == 0 else 'failed'
        except OwnedProcessDeadline:
            status = 'timed-out'
        results[phase] = {'status': status, 'elapsedMs': round((time.monotonic() - started) * 1000)}
        print(f'STARNET {phase}: {status}.', flush=True)
    return results


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--digest',required=True);p.add_argument('--profile',choices=['full','tron-api','maplibre','cql-api'],default='full');o=p.parse_args()
    assert os.environ.get('GITHUB_ACTIONS')=='true' and re.fullmatch('sha256:[a-f0-9]{64}',o.digest)
    root=Path(__file__).resolve().parents[2];out=root/'TestResults/Web4CombinedStartup';out.mkdir(parents=True,exist_ok=False)
    package=json.loads((root/'TestResults/Web4FullPackage/acknowledged.json').read_text())
    assert package['profile'] == o.profile, 'Package/startup profiles differ.'
    assert package['checks']['modelHashes'] is (o.profile == 'full'), 'Package/startup profiles differ.'
    if o.profile == 'tron-api':
        assert package['checks']['assemblies'] == 3 and package['checks']['tronReaderPackaged'] is True
    image='ghcr.io/nextgensoftwareuk/oasis-web4@'+o.digest;assert package['image']==image
    marker='oasis_startup_'+os.environ['GITHUB_RUN_ID']+'_'+os.environ['GITHUB_RUN_ATTEMPT']
    assert re.fullmatch('oasis_startup_[0-9]+_[0-9]+',marker)
    network=marker+'_net';mongo=marker+'_mongo';api=marker+'_api';created=[]
    processes=ExitStack();web5_process=None;catalogue_proxy=None;starnet_push_proxy=None;starnet_email_proxy=None;starnet_stripe_proxy=None;starnet_stripe_webhook=None;stripe_webhook_setup="not configured"
    fixture_workspace = None
    starnet_package_store = None
    web5_app=os.environ.get('OASIS_STARTUP_WEB5_APP', '')
    starnet_root = os.environ.get('OASIS_STARTUP_STARNET_ROOT', '')
    hedera_qualification = os.environ.get('OASIS_STARTUP_STARNET_HEDERA') == 'true'
    pinata_qualification = os.environ.get('OASIS_STARTUP_STARNET_PINATA') == 'true'
    starnet_pinata_session = None
    starnet_pinata_proxy = None
    if pinata_qualification and (not starnet_root or hedera_qualification or os.environ.get('OASIS_STARTUP_STARNET_PUSH') == 'true' or os.environ.get('OASIS_STARTUP_STARNET_EMAIL') == 'true'):
        raise RuntimeError('Native Pinata requires its own protected STARNET qualification profile.')
    starnet_hedera = None
    if hedera_qualification and (not starnet_root or os.environ.get('OASIS_STARTUP_STARNET_PUSH') == 'true' or os.environ.get('OASIS_STARTUP_STARNET_EMAIL') == 'true'):
        raise RuntimeError('Native Hedera requires its own STARNET qualification profile.')
    sandbox_site = os.environ.get('OASIS_SANDBOX_SITE_ROOT', '')
    if starnet_root:
        candidate = Path(starnet_root)
        expected = Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True) / 'starnet-source'
        if candidate.is_symlink() or candidate.resolve(strict=True) != expected:
            raise ValueError('The exact owned STARNET checkout is required.')
        if (o.profile not in ('full', 'cql-api') or not web5_app or sandbox_site or
                os.environ.get('OASIS_STARTUP_PORTAL_ROOT') or
                os.environ.get('OASIS_STARTUP_AUTHENTICATION') == 'true'):
            raise ValueError('Use only the owned WEB4 and WEB5 services for STARNET.')
    core_stores = os.environ.get('OASIS_SANDBOX_BROWSER_CORE_STORES') == 'true'
    selection = '' if core_stores else os.environ.get('OASIS_SANDBOX_BROWSER_PUBLIC_PROVIDERS', '')
    public_providers = tuple(selection.split(',')) if selection else ()
    search_guid_pair = (os.environ.get('OASIS_SANDBOX_BROWSER_NATIVE_GUID_FEDERATION') == 'true'
                        and set(public_providers) == {'ElasticsearchOASIS', 'PostgreSQLOASIS'})
    shared_search_id = str(uuid4()) if search_guid_pair else None
    urbit_source = read_urbit_browser_source()
    assert urbit_source is None or (sandbox_site and not public_providers and o.profile == 'cql-api')
    local_providers = {
        'NATSJetStreamOASIS', 'DaprOASIS', 'WakuOASIS', 'IntelOpenVINOOASIS',
        'GUNOASIS', 'OrbitDBOASIS', 'PouchDBOASIS', 'DynamoDBOASIS',
        'PgVectorOASIS', 'ArcadeDBOASIS', 'MilvusOASIS', 'MinIOOASIS',
        'LanceDBOASIS', 'MarqoOASIS', 'PostgreSQLOASIS', 'TursoOASIS',
        'DruidOASIS', 'PinotOASIS', 'ScuttlebuttOASIS', 'KeyDBOASIS', 'DragonflyOASIS', 'GarnetOASIS', 'PocketBaseOASIS', 'MeilisearchOASIS', 'TypesenseOASIS', 'QdrantOASIS', 'SolrOASIS', 'ChromaOASIS', 'SurrealDBOASIS', 'ElasticsearchOASIS', 'CouchDBOASIS', 'TimescaleDBOASIS', 'CouchbaseOASIS', 'ArangoDBOASIS', 'OpenSearchOASIS', 'CassandraOASIS', 'ScyllaDBOASIS', 'DuckDBOASIS', 'SQLServerDBOASIS', 'CockroachDBOASIS', 'ClickHouseOASIS', 'InfluxDBOASIS', 'WeaviateOASIS', 'RavenDBOASIS', 'MemcachedOASIS', 'OracleDBOASIS', 'SOLIDOASIS', 'IPFSOASIS', 'TemporalOASIS', 'GOMapOASIS', 'AppwriteOASIS', 'RedisOASIS', 'ValKeyOASIS', 'HoloOASIS', 'SupabaseOASIS', 'CloudflareD1OASIS', 'ConvexOASIS', 'PlanetScaleOASIS', 'TRONOASIS', 'TablelandOASIS', 'DenoDeployOASIS', 'PineconeOASIS', 'CloudflareOASIS', 'FastlyOASIS', 'CeramicOASIS', 'NeonOASIS', 'BasechainOASIS',
        'NetlifyBlobsOASIS', 'FaunaOASIS', 'NileOASIS', 'FlyIOOASIS', 'OnionOASIS', 'Web3CoreOASIS', 'PolybaseOASIS', 'LocalFileOASIS', 'ReservoirOASIS',
    }
    owned_nostr = os.environ.get('OASIS_SANDBOX_OWNED_NOSTR') == 'true'
    if owned_nostr and set(public_providers) != {'NostrOASIS'}:
        raise RuntimeError('The owned relay needs exactly its own browser candidate.')
    if owned_nostr:
        local_providers = (*local_providers, 'NostrOASIS')
    external_providers = tuple(provider for provider in public_providers if provider not in local_providers)
    nats_seed = None
    dapr_plan = None
    if 'DaprOASIS' in public_providers:
        dapr_plan = {'schema': 1, 'prefix': str(uuid4())[:-1],
                     'readerPassword': secrets.token_hex(32), 'sidecarToken': secrets.token_hex(32)}
    if 'NATSJetStreamOASIS' in public_providers:
        seed_dir = Path(os.environ['OASIS_SANDBOX_NATS_SEED_DIRECTORY']).resolve(strict=True)
        if not seed_dir.is_relative_to(Path(os.environ['RUNNER_TEMP']).resolve(strict=True)):
            raise ValueError('The owned NATS seed must be under the runner temporary directory.')
        nats_seed = tuple((seed_dir / name).read_text(encoding='ascii')
                          for name in ('descriptor.json', 'bootstrap.json'))
    waku_seed = None
    if 'WakuOASIS' in public_providers:
        seed_dir = Path(os.environ['OASIS_SANDBOX_WAKU_SEED_DIRECTORY']).resolve(strict=True)
        if not seed_dir.is_relative_to(Path(os.environ['RUNNER_TEMP']).resolve(strict=True)):
            raise ValueError('The owned Waku seed must be under the runner temporary directory.')
        with (seed_dir / 'store-qualified.sqlite3').open('rb') as archive:
            archive_bytes = archive.read(65537)
        with (seed_dir / 'archive-qualified.json').open(encoding='ascii') as receipt:
            waku_seed = archive_bytes, json.loads(receipt.read(4096))
    browser_profiles = []
    if public_providers:
        assert sandbox_site, 'Public sources require the owned sandbox browser.'
    if sandbox_site:
        browser_profile = 'full' if public_providers == ('IntelOpenVINOOASIS',) else 'cql-api'
        assert o.profile == browser_profile and not web5_app and not os.environ.get('OASIS_STARTUP_PORTAL_ROOT'), 'Select only the isolated CQL sandbox browser.'
    popup_group=os.environ.get('OASIS_STARTUP_POPUP_GROUP', '') or 'none'
    places_graphql_billing = popup_group == 'map-places-graphql-billing'
    places_graphql = places_graphql_billing or popup_group == 'map-places-graphql'
    places_mcp = popup_group == 'map-places-mcp'
    admin_catalogue = popup_group == 'admin-catalogue-editor'
    # CI-only WEB6 image from source 9b652398927b0b49447c4cd610606c64255e82b3 (run 46273132328).
    web6_digest = 'sha256:6d411aaef213d6cea6e21c26f1a2c145977c5d5852ba4c97b3bc89f5d80d382d' if places_mcp else None
    if admin_catalogue:
        # Isolated WEB6 catalogue writer from CI run 47489540642.
        web6_digest = 'sha256:8dbc6ec430cd1a344b67d9d541f24c848024b98a4d44f09f0fbda53ba4a5a431'
    isolated_catalogue = places_graphql or places_mcp or popup_group == 'map-places-isolated'
    if isolated_catalogue:
        popup_group = 'map-places'
    if popup_group not in ('none', 'activity-populated', 'web5-celestial', 'web5-games-renewal', 'web5-games-controls', 'signup', 'eggs-quests', 'web5-competition', 'eggs-populated', 'provider-health', 'wallet-dashboard', 'web5-records', 'wallet-create', 'clan-leave', 'clan-membership', 'map-purpose', 'map-visit', 'map-search', 'map-renderer', 'map-geo', 'map-places', 'onet', 'web5-diff', 'web5-errors', 'provider-migration', 'web5-depth', 'nft', 'data', 'data-crud', 'data-edit', 'data-search', 'data-export', 'app-owner-startup', 'app-owner-policy', 'checkout-journal', 'checkout-unavailable', 'subscription-orders', 'subscription-order-labels', 'subscription-usage-opt-out', 'subscription-statement-links', 'subscription-mcp', 'startup-timing', 'admin-renewal', 'admin-catalogue-editor', 'admin-plan-grant', 'admin-app-account', 'security-history', 'files-write', 'map-route', 'messaging', 'messaging-read', 'messaging-realtime', 'chat', 'chat-directory', 'chat-renewal', 'directory-message', 'clan', 'portal-breadth', 'chat-hyperdrive', 'hyperdrive-refresh', 'data-messaging', 'nft-messaging-data', 'social-activity', 'account-recovery'):
        raise ValueError('Unknown owned popup group.')
    popup_breadth=os.environ.get('OASIS_STARTUP_POPUP_BREADTH') == 'true'
    if popup_breadth and popup_group != 'none':
        raise ValueError('Select one new popup journey, not both.')
    def docker(*args,check=True,timeout=60):
        r=subprocess.run(['docker',*args],capture_output=True,text=True,timeout=timeout)
        if check and r.returncode: raise RuntimeError('Owned startup operation failed: '+r.stderr[-1500:])
        return r
    def absent(kind,name):
        r=docker(kind,'inspect',name,check=False)
        if missing_resource(kind,name,r.returncode,r.stderr): return True
        if r.returncode != 0: raise RuntimeError('Cannot prove owned '+kind+' absence: '+r.stderr[-1000:])
        return False
    for kind,name in [('network',network),('container',mongo),('container',api)]: assert absent(kind,name)
    try:
        if hedera_qualification:
            from owned_starnet_hedera import OwnedStarnetHedera
            starnet_hedera = processes.enter_context(OwnedStarnetHedera(docker, marker, root))
        docker('network','create','--internal','--label','oasis.startup.owner='+marker,network);created.append(('network',network))
        if sandbox_site:
            neo = marker + '_neo'
            neo_password = secrets.token_hex(24)
            assert absent('container', neo)
            docker('create', '--name', neo, '--label', 'oasis.startup.owner=' + marker,
                   '--network', network, '--network-alias', 'neo4j', '--memory', '1200m',
                   '-e', 'NEO4J_AUTH=neo4j/' + neo_password,
                   '-e', 'NEO4J_server_memory_heap_initial__size=256m',
                   '-e', 'NEO4J_server_memory_heap_max__size=512m',
                   '-e', 'NEO4J_server_memory_pagecache_size=128m',
                   'neo4j:5.26.0-community@sha256:5a015e53de1895e7eee1574ae0325cf8c4b89587222778108c594bdd45a474b5',
                   timeout=180)
            created.append(('container', neo))
            docker('start', neo)
            neo_deadline = time.monotonic() + 90
            while True:
                ready = docker('exec', neo, 'cypher-shell', '-u', 'neo4j', '-p', neo_password,
                               'RETURN 1', check=False, timeout=10)
                if ready.returncode == 0:
                    break
                if docker('inspect', '--format', '{{.State.Running}}', neo).stdout.strip() != 'true':
                    raise RuntimeError('Owned Neo4j exited before startup.')
                if time.monotonic() >= neo_deadline:
                    raise RuntimeError('Owned Neo4j readiness deadline.')
                time.sleep(2)
        if isolated_catalogue:
            overpass = marker + '_overpass'
            assert absent('container', overpass)
            extract_dir = Path(processes.enter_context(tempfile.TemporaryDirectory(
                prefix='oasis-overpass-', dir=os.environ['RUNNER_TEMP'])))
            fixture = Path(os.environ['RUNNER_TEMP'])/'oasis-liechtenstein-peak.osm'
            (extract_dir/'region.osm.bz2').write_bytes(bz2.compress(fixture.read_bytes()))
            fixture.unlink()
            docker('create','--name',overpass,'--label','oasis.startup.owner='+marker,
                '--network',network,'--network-alias','overpass','--memory','2g','--cpus','2','--health-interval','3s',
                '--health-cmd',"curl --fail --silent --max-time 5 --get --data-urlencode 'data=[out:json][timeout:4];node(26863444);out;' http://127.0.0.1/api/interpreter | jq -e '.elements[0].id == 26863444'",
                '--mount',f'type=bind,source={extract_dir},target=/input,readonly',
                '-e','OVERPASS_MODE=init','-e','OVERPASS_STOP_AFTER_INIT=false','-e','OVERPASS_USE_AREAS=false',
                '-e','OVERPASS_PLANET_URL=file:///input/region.osm.bz2',
                'wiktorn/overpass-api@sha256:ae79749727001d5e17d0789382e67f8c03a33b92a8b5598f191414ee58c0848e',timeout=180)
            created.append(('container',overpass))
            docker('start',overpass)
            deadline=time.monotonic()+90
            while True:
                if docker('inspect','--format','{{.State.Running}}',overpass).stdout.strip() != 'true':
                    raise RuntimeError('Owned Overpass exited before readiness.')
                socket = '/db/db/osm3s_osm_base'
                if docker('exec',overpass,'test','-S',socket,check=False).returncode == 0:
                    docker('exec',overpass,'chgrp','nginx','/db',socket)
                    docker('exec',overpass,'chmod','710','/db')
                    docker('exec',overpass,'chmod','660',socket)
                if docker('inspect','--format','{{.State.Health.Status}}',overpass).stdout.strip() == 'healthy':
                    break
                if time.monotonic()>deadline:
                    raise RuntimeError('Owned Overpass readiness deadline.')
                time.sleep(2)
        elif popup_group == 'map-places' or external_providers:
            from owned_overpass_proxy import OwnedOverpassProxy
            selected_network=json.loads(docker('network','inspect',network).stdout)[0]
            assert selected_network['Internal'] is True and selected_network['Labels']['oasis.startup.owner']==marker
            catalogue_proxy=processes.enter_context(OwnedOverpassProxy(
                selected_network['IPAM']['Config'][0]['Gateway'],
                public_providers=external_providers))
        docker('create','--name',mongo,'--label','oasis.startup.owner='+marker,'--network',network,
            '--network-alias','mongo','--memory','1g','mongo:8.0.15','--replSet','rs0','--bind_ip_all',timeout=180);created.append(('container',mongo));docker('start',mongo)
        deadline=time.monotonic()+60
        while True:
            r=docker('exec',mongo,'mongosh','--quiet','--eval','db.adminCommand({ping:1}).ok',check=False,timeout=10)
            if r.returncode==0: break
            if not re.search(r'ECONNREFUSED|connection refused',r.stdout+r.stderr,re.I):
                raise RuntimeError('Mongo ping failed outside the startup connection-refusal contract.')
            if time.monotonic()>deadline: raise RuntimeError('Owned Mongo readiness deadline.')
            time.sleep(1)
        docker('exec',mongo,'mongosh','--quiet','--eval','rs.initiate({_id:"rs0",members:[{_id:0,host:"mongo:27017"}]})')
        deadline=time.monotonic()+60
        while True:
            r=docker('exec',mongo,'mongosh','--quiet','--eval','if(!db.hello().isWritablePrimary)quit(2)',check=False,timeout=10)
            if r.returncode==0: break
            if r.returncode!=2: raise RuntimeError('Mongo primary check failed outside the not-yet-primary contract.')
            if time.monotonic()>deadline: raise RuntimeError('Owned primary readiness deadline.')
            time.sleep(1)
        # The bind-mounted data must survive browser verification and API shutdown.
        fixture_workspace = tempfile.TemporaryDirectory(
            prefix='oasis-startup-', dir=os.environ['RUNNER_TEMP'], delete=False)
        with fixture_workspace as tmp:
            mongo_uri='mongodb://mongo:27017/?replicaSet=rs0'
            if web5_app:
                selected_mongo=json.loads(docker('inspect', mongo).stdout)[0]
                assert selected_mongo['Config']['Labels']['oasis.startup.owner']==marker
                selected_ip=selected_mongo['NetworkSettings']['Networks'][network]['IPAddress']
                assert ipaddress.ip_address(selected_ip).version==4 and ipaddress.ip_address(selected_ip).is_private
                mongo_uri='mongodb://'+selected_ip+':27017/?replicaSet=rs0&directConnection=true'
            data_mount = []
            gun_ids = None
            orbit_seed = None
            teaching = tuple(provider for provider in public_providers if provider in ('GUNOASIS', 'OrbitDBOASIS'))
            if teaching:
                volume = marker + '_native_catalogue'
                docker('volume', 'create', '--label', 'oasis.startup.owner=' + marker,
                       '--label', 'owner=sandy-gpt', volume)
                created.append(('volume', volume))
                data_mount = ['--mount', 'type=volume,src=' + volume + ',dst=/data/COSMIC']
                specs = {
                    'GUNOASIS': ('gun', 'SandboxGUN', 'probe-teaching.mjs', 'PASS: native GUN Radisk HTTP reads'),
                    'OrbitDBOASIS': ('orbitdb', 'SandboxOrbitDB', 'probe-indexed.mjs', 'PASS: real indexed OrbitDB HTTP reads'),
                }
                for provider in teaching:
                    runtime, directory, probe, expected = specs[provider]
                    native_scripts = root / 'Providers/Other' / ('NextGenSoftware.OASIS.API.Providers.' + provider) / 'CqlTeachingCompanion'
                    runtime_path = '/opt/teaching/' + runtime
                    mounts = []
                    for script in ('verify-teaching.mjs', probe):
                        mounts.extend(['--mount', 'type=bind,src=' + str((native_scripts / script).resolve(strict=True))
                                       + ',dst=' + runtime_path + '/' + script + ',readonly'])
                    seed = (
                        "const {execFileSync}=require('node:child_process');"
                        "const {readFileSync}=require('node:fs');"
                        "const [script,dir,expected]=process.argv.slice(1);"
                        "const proof=execFileSync(process.execPath,[script,dir],{encoding:'utf8',timeout:90000});"
                        "if(!proof.includes(expected))process.exit(1);"
                        "console.log(readFileSync(dir+'/fixture.json','utf8'));"
                    )
                    provisioner = marker + '_' + runtime + '_provision'
                    assert absent('container', provisioner)
                    proof = json.loads(docker(
                        'run', '--rm', '--name', provisioner, '--label', 'oasis.startup.owner=' + marker,
                        '--label', 'owner=sandy-gpt', '--network', 'none', *data_mount, *mounts, '--entrypoint', 'node',
                        image, '-e', seed, runtime_path + '/verify-teaching.mjs', '/data/COSMIC/' + directory,
                        expected, timeout=110).stdout)
                    assert absent('container', provisioner)
                    ids = proof['ids']
                    assert len(ids) == 6 and len(set(ids + [proof['actor']])) == 7
                    assert all(re.fullmatch(r'[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}', key)
                               for key in ids + [proof['actor']])
                    if provider == 'GUNOASIS':
                        gun_ids = ids[:3]
                    else:
                        assert re.fullmatch(r'/orbitdb/z[1-9A-HJ-NP-Za-km-z]{40,80}', proof['address'])
                        orbit_seed = {'ids': ids[:3], 'address': proof['address']}
            dynamo_ids = seed_owned_dynamodb(docker, network, marker, created) if 'DynamoDBOASIS' in public_providers else None
            pgvector_seed = seed_owned_postgres(docker, network, marker, created, vector=True) if 'PgVectorOASIS' in public_providers else None
            arcade_seed = seed_owned_arcade(docker, network, marker, created, tmp, image) if 'ArcadeDBOASIS' in public_providers else None
            milvus_seed = seed_owned_milvus(docker, network, marker, created, tmp) if 'MilvusOASIS' in public_providers else None
            minio_seed = seed_owned_minio(docker, network, marker, created, tmp, image, root) if 'MinIOOASIS' in public_providers else None
            lance_seed = seed_owned_lancedb(docker, marker, created, tmp, image) if 'LanceDBOASIS' in public_providers else None
            marqo_ids = seed_owned_marqo(docker, network, marker, created) if 'MarqoOASIS' in public_providers else None
            postgres_seed = seed_owned_postgres(docker, network, marker, created, vector=False, shared_id=shared_search_id) if 'PostgreSQLOASIS' in public_providers else None
            turso_seed = seed_owned_turso(docker, network, marker, created, tmp) if 'TursoOASIS' in public_providers else None
            druid_ids = seed_owned_analytical_provider(seed_owned_druid, 'druid', docker, network, marker, created, tmp, out) if 'DruidOASIS' in public_providers else None
            pinot_ids = seed_owned_analytical_provider(seed_owned_pinot, 'pinot', docker, network, marker, created, tmp, out) if 'PinotOASIS' in public_providers else None
            scuttlebutt_seed = seed_owned_scuttlebutt(docker, network, marker, created, tmp, image, root) if 'ScuttlebuttOASIS' in public_providers else None
            appwrite_seed = seed_owned_appwrite(docker, network, marker, created) if 'AppwriteOASIS' in public_providers else None
            basechain_seed = seed_owned_basechain(docker, network, marker, created, tmp) if 'BasechainOASIS' in public_providers else None
            basechain_mount = [] if basechain_seed is None else [
                '--mount', f"type=bind,src={basechain_seed['ca']},dst=/run/oasis-loom-basechain-ca.pem,readonly"]
            neon_seed = seed_owned_neon(docker, network, marker, created, tmp) if 'NeonOASIS' in public_providers else None
            neon_mount = [] if neon_seed is None else [
                '--mount', f"type=bind,src={neon_seed['ca']},dst=/run/oasis-neon-ca.pem,readonly"]
            ceramic_seed = seed_owned_ceramic(docker, network, marker, created, tmp, root) if 'CeramicOASIS' in public_providers else None
            ceramic_mount = [] if ceramic_seed is None else [
                '--mount', f"type=bind,src={ceramic_seed['ca']},dst=/run/oasis-ceramic-ca.pem,readonly"]
            fastly_seed = seed_owned_fastly(docker, network, marker, created, tmp, root) if 'FastlyOASIS' in public_providers else None
            netlify_seed = seed_owned_netlify_blobs(docker, network, marker, created, tmp, root) if 'NetlifyBlobsOASIS' in public_providers else None
            fauna_seed = seed_owned_fauna(docker, network, marker, created, tmp) if 'FaunaOASIS' in public_providers else None
            nile_seed = seed_owned_nile(docker, network, marker, created) if 'NileOASIS' in public_providers else None
            fly_seed = seed_owned_fly_postgres(docker, network, marker, created, tmp) if 'FlyIOOASIS' in public_providers else None
            onion_seed = seed_owned_onion(docker, network, marker, created, tmp, root) if 'OnionOASIS' in public_providers else None
            reservoir_seed = None
            if 'ReservoirOASIS' in public_providers:
                from owned_reservoir_startup import seed_owned_reservoir
                reservoir_seed = seed_owned_reservoir(docker, network, marker, created, tmp, root, processes)
            web3core_seed = seed_owned_web3core(docker, network, marker, created, tmp, root) if 'Web3CoreOASIS' in public_providers else None
            polybase_seed = seed_owned_polybase(docker, network, marker, created, tmp, root) if 'PolybaseOASIS' in public_providers else None
            fastly_mount = [] if fastly_seed is None else [
                '--mount', f"type=bind,src={fastly_seed['ca']},dst=/run/oasis-fastly-ca.pem,readonly"]
            netlify_mount = [] if netlify_seed is None else [
                '--mount', f"type=bind,src={netlify_seed['ca']},dst=/run/oasis-netlify-ca.pem,readonly"]
            reservoir_mount = [] if reservoir_seed is None else [
                '--mount', f"type=bind,src={reservoir_seed['ca']},dst=/run/oasis-reservoir-ca.pem,readonly"]
            polybase_mount = [] if polybase_seed is None else [
                '--mount', f"type=bind,src={polybase_seed['ca']},dst=/run/oasis-polybase-ca.pem,readonly"]
            fauna_mount = [] if fauna_seed is None else [
                '--mount', f"type=bind,src={fauna_seed['ca']},dst=/run/oasis-fauna-ca.pem,readonly"]
            fly_mount = [] if fly_seed is None else [
                '--mount', f"type=bind,src={fly_seed['ca']},dst=/run/oasis-fly-postgres-ca.pem,readonly"]
            workers_kv_seed = seed_owned_workers_kv(docker, network, marker, created, tmp, root) if 'CloudflareOASIS' in public_providers else None
            workers_kv_mount = [] if workers_kv_seed is None else [
                '--mount', f"type=bind,src={workers_kv_seed['ca']},dst=/run/oasis-workers-kv-ca.pem,readonly"]
            pinecone_seed = seed_owned_pinecone(docker, network, marker, created, tmp) if 'PineconeOASIS' in public_providers else None
            pinecone_mount = [] if pinecone_seed is None else [
                '--mount', f"type=bind,src={pinecone_seed['ca']},dst=/run/oasis-pinecone-ca.pem,readonly"]
            deno_seed = seed_owned_denokv(docker, network, marker, created, tmp, root) if 'DenoDeployOASIS' in public_providers else None
            deno_mount = [] if deno_seed is None else [
                '--mount', f"type=bind,src={deno_seed['ca']},dst=/run/oasis-denokv-ca.pem,readonly"]
            tableland_seed = seed_owned_tableland(docker, network, marker, created, tmp, root) if 'TablelandOASIS' in public_providers else None
            tableland_mount = [] if tableland_seed is None else [
                '--mount', f"type=bind,src={tableland_seed['ca']},dst=/run/oasis-tableland-ca.pem,readonly"]
            tron_seed = seed_owned_tron(docker, network, marker, created, tmp) if 'TRONOASIS' in public_providers else None
            tron_mount = [] if tron_seed is None else [
                '--mount', f"type=bind,src={tron_seed['ca']},dst=/run/oasis-tron-ca.pem,readonly"]
            vitess_seed = seed_owned_vitess(docker, network, marker, created, tmp, image, root) if 'PlanetScaleOASIS' in public_providers else None
            vitess_mount = [] if vitess_seed is None else [
                '--mount', f"type=bind,src={vitess_seed['ca']},dst=/run/oasis-vitess-ca.pem,readonly"]
            convex_seed = seed_owned_convex(docker, network, marker, created, tmp, root) if 'ConvexOASIS' in public_providers else None
            convex_mount = [] if convex_seed is None else [
                '--mount', f"type=bind,src={convex_seed['ca']},dst=/run/oasis-convex-ca.pem,readonly"]
            d1_seed = seed_owned_d1(docker, network, marker, created, tmp, root) if 'CloudflareD1OASIS' in public_providers else None
            d1_mount = [] if d1_seed is None else [
                '--mount', f"type=bind,src={d1_seed['ca']},dst=/run/oasis-d1-ca.pem,readonly"]
            supabase_seed = seed_owned_supabase(docker, network, marker, created, tmp) if 'SupabaseOASIS' in public_providers else None
            supabase_mount = [] if supabase_seed is None else [
                '--mount', f"type=bind,src={supabase_seed['ca']},dst=/run/oasis-supabase-ca.pem,readonly"]
            holo_seed = seed_owned_holo(docker, network, marker, created, tmp, image, root) if 'HoloOASIS' in public_providers else None
            holo_mount = [] if holo_seed is None else [
                '--mount', f"type=bind,src={holo_seed['ca']},dst=/run/oasis-holo-ca.pem,readonly"]
            nostr_seed = seed_owned_nostr(docker, network, marker, created, tmp, image, root) if owned_nostr else None
            nostr_mount = [] if nostr_seed is None else [
                '--mount', f"type=bind,src={nostr_seed['ca']},dst=/run/oasis-nostr-ca.pem,readonly"]
            gomap_seed = seed_owned_gomap(docker, network, marker, created, tmp, image, root) if 'GOMapOASIS' in public_providers else None
            temporal_seed = seed_owned_temporal(docker, network, marker, created, tmp, image, root) if 'TemporalOASIS' in public_providers else None
            ipfs_seed = seed_owned_ipfs(docker, marker, created, tmp, image, root) if 'IPFSOASIS' in public_providers else None
            solid_seed = seed_owned_solid(docker, marker, created, tmp, image, root) if 'SOLIDOASIS' in public_providers else None
            oracle_seed = seed_owned_oracle(docker, network, marker, created) if 'OracleDBOASIS' in public_providers else None
            memcached_seed = seed_owned_memcached(docker, network, marker, created) if 'MemcachedOASIS' in public_providers else None
            ravendb_seed = seed_owned_ravendb(docker, network, marker, created, tmp) if 'RavenDBOASIS' in public_providers else None
            weaviate_seed = seed_owned_weaviate(docker, network, marker, created) if 'WeaviateOASIS' in public_providers else None
            influx_seed = seed_owned_influxdb(docker, network, marker, created) if 'InfluxDBOASIS' in public_providers else None
            clickhouse_seed = seed_owned_clickhouse(docker, network, marker, created) if 'ClickHouseOASIS' in public_providers else None
            cockroach_seed = seed_owned_cockroach(docker, network, marker, created, tmp) if 'CockroachDBOASIS' in public_providers else None
            gomap_mount = [] if gomap_seed is None else [
                '--mount', f"type=bind,src={gomap_seed['ca']},dst=/run/oasis-gomap-ca.pem,readonly"]
            ravendb_mounts = []
            if ravendb_seed is not None:
                ravendb_mounts = [
                    '--mount', f"type=bind,src={ravendb_seed['reader']},dst=/run/oasis-ravendb-reader.pfx,readonly",
                    '--mount', f"type=bind,src={ravendb_seed['ca']},dst=/run/oasis-ravendb-ca.pem,readonly",
                ]
            cockroach_mount = []
            if cockroach_seed is not None:
                cockroach_mount = ['--mount', f"type=bind,src={cockroach_seed['certificate']},dst=/run/oasis-cockroach-ca.crt,readonly"]
            lance_mount = ['--mount', lance_seed['mount']] if lance_seed is not None else []
            sqlserver_seed = seed_owned_sqlserver(docker, network, marker, created) if 'SQLServerDBOASIS' in public_providers else None
            duckdb_seed = seed_owned_duckdb(docker, marker, created, tmp) if 'DuckDBOASIS' in public_providers else None
            wide_column_seeds = {
                provider: seed_owned_wide_column(docker, network, marker, created, provider)
                for provider in ('CassandraOASIS', 'ScyllaDBOASIS') if provider in public_providers
            }
            opensearch_seed = seed_owned_opensearch(docker, network, marker, created) if 'OpenSearchOASIS' in public_providers else None
            arangodb_seed = seed_owned_arangodb(docker, network, marker, created) if 'ArangoDBOASIS' in public_providers else None
            couchbase_seed = seed_owned_couchbase(docker, network, marker, created) if 'CouchbaseOASIS' in public_providers else None
            timescale_seed = seed_owned_postgres(docker, network, marker, created, vector=False, timescale=True) if 'TimescaleDBOASIS' in public_providers else None
            couchdb_seed = seed_owned_couchdb(docker, network, marker, created) if 'CouchDBOASIS' in public_providers else None
            elasticsearch_seed = seed_owned_elasticsearch(docker, network, marker, created, shared_id=shared_search_id) if 'ElasticsearchOASIS' in public_providers else None
            surrealdb_seed = seed_owned_surrealdb(docker, network, marker, created, tmp, image, root) if 'SurrealDBOASIS' in public_providers else None
            chroma_seed = seed_owned_chroma(docker, network, marker, created, tmp, root) if 'ChromaOASIS' in public_providers else None
            solr_seed = seed_owned_solr(docker, network, marker, created, tmp) if 'SolrOASIS' in public_providers else None
            qdrant_seed = seed_owned_qdrant(docker, network, marker, created) if 'QdrantOASIS' in public_providers else None
            typesense_seed = seed_owned_typesense(docker, network, marker, created) if 'TypesenseOASIS' in public_providers else None
            meilisearch_seed = seed_owned_meilisearch(docker, network, marker, created) if 'MeilisearchOASIS' in public_providers else None
            pocketbase_seed = seed_owned_pocketbase(docker, network, marker, created, tmp) if 'PocketBaseOASIS' in public_providers else None
            redis_family_seeds = {
                provider: seed_owned_redis_family(docker, network, marker, created, tmp, image, root, provider.removesuffix('OASIS'))
                for provider in ('KeyDBOASIS', 'DragonflyOASIS', 'GarnetOASIS', 'RedisOASIS', 'ValKeyOASIS') if provider in public_providers
            }
            starnet_fixture_failures = prepare_starnet_billing() if starnet_root else {}
            fixture_env=configuration(root,mongo_uri,marker,o.profile,starnet=bool(starnet_root))
            ask_browser = os.environ.get("OASIS_SANDBOX_BROWSER_ASK") == "true"
            if ask_browser:
                if not sandbox_site or os.environ.get("OASIS_SANDBOX_BROWSER_BALANCING") != "true":
                    raise RuntimeError("Owned Ask requires a pinned browser candidate")
                from owned_sandbox_ask import start_model
                model_address = start_model(docker, marker, network, created)
                fixture_env["OASIS_WEB6_BASE_URL"] = "http://127.0.0.1:8081"
                fixture_env["SUBSCRIPTION_SERVICE_KEY_WEB6"] = secrets.token_hex(32)
            if sandbox_site:
                routed_store = os.environ.get('OASIS_SANDBOX_BROWSER_ROUTING_STORE') or 'none'
                routing_storage = None
                if routed_store != 'none':
                    if public_providers or not core_stores:
                        raise RuntimeError('An additional routing store requires the separate core-store scenario')
                    if routed_store == 'SQLServerDBOASIS':
                        connection = seed_owned_sqlserver(docker, network, marker, created, routing_writer=True)
                    elif routed_store == 'OracleDBOASIS':
                        connection = seed_owned_oracle(docker, network, marker, created, routing_writer=True)
                    elif routed_store == 'DynamoDBOASIS':
                        routing_storage = {routed_store: seed_owned_dynamodb(
                            docker, network, marker, created, routing_writer=True)}
                    else:
                        raise RuntimeError('Unknown additional routing store: ' + routed_store)
                    if routing_storage is None:
                        routing_storage = {routed_store: {'ConnectionString': connection}}
                configure_sandbox_browser(fixture_env, marker, neo_password, routing_storage=routing_storage)
                if public_providers:
                    mastodon_ids = mastodon_public_status_ids() if 'ActivityPubOASIS' in public_providers else ()
                    if nostr_seed is not None:
                        fixture_env['SSL_CERT_FILE'] = '/run/oasis-nostr-ca.pem'
                    browser_profiles = configure_public_browser(fixture_env, public_providers, mastodon_ids=mastodon_ids, nostr_seed=nostr_seed,
                                                               nats_seed=nats_seed, dapr_plan=dapr_plan, waku_seed=waku_seed, gun_ids=gun_ids, orbit_seed=orbit_seed, dynamo_ids=dynamo_ids, pgvector_seed=pgvector_seed, arcade_seed=arcade_seed, milvus_seed=milvus_seed, minio_seed=minio_seed, lance_seed=lance_seed, marqo_ids=marqo_ids, postgres_seed=postgres_seed, turso_seed=turso_seed, druid_ids=druid_ids, pinot_ids=pinot_ids, scuttlebutt_seed=scuttlebutt_seed, redis_family_seeds=redis_family_seeds, pocketbase_seed=pocketbase_seed, meilisearch_seed=meilisearch_seed, typesense_seed=typesense_seed, qdrant_seed=qdrant_seed, solr_seed=solr_seed, chroma_seed=chroma_seed, surrealdb_seed=surrealdb_seed, elasticsearch_seed=elasticsearch_seed, couchdb_seed=couchdb_seed, timescale_seed=timescale_seed, couchbase_seed=couchbase_seed, arangodb_seed=arangodb_seed, opensearch_seed=opensearch_seed, wide_column_seeds=wide_column_seeds, duckdb_seed=duckdb_seed, sqlserver_seed=sqlserver_seed, cockroach_seed=cockroach_seed, clickhouse_seed=clickhouse_seed, influx_seed=influx_seed, weaviate_seed=weaviate_seed, ravendb_seed=ravendb_seed, memcached_seed=memcached_seed, oracle_seed=oracle_seed, solid_seed=solid_seed, ipfs_seed=ipfs_seed, temporal_seed=temporal_seed, gomap_seed=gomap_seed, appwrite_seed=appwrite_seed, holo_seed=holo_seed, supabase_seed=supabase_seed, d1_seed=d1_seed, convex_seed=convex_seed, vitess_seed=vitess_seed, tron_seed=tron_seed, tableland_seed=tableland_seed, deno_seed=deno_seed, pinecone_seed=pinecone_seed, workers_kv_seed=workers_kv_seed, fastly_seed=fastly_seed, netlify_seed=netlify_seed, fauna_seed=fauna_seed, nile_seed=nile_seed, fly_seed=fly_seed, onion_seed=onion_seed, web3core_seed=web3core_seed, polybase_seed=polybase_seed, ceramic_seed=ceramic_seed, neon_seed=neon_seed, basechain_seed=basechain_seed, reservoir_seed=reservoir_seed)
            if popup_breadth or popup_group != 'none':
                # This explicit new-image scenario needs collection authority under passive boot.
                admission=json.loads(fixture_env['PREPARED_STORAGE_ADMISSION_JSON'])
                admission['authoritativeProvider']='MongoDBOASIS'
                if popup_group in ('data-crud', 'data-edit', 'data-search', 'data-export', 'files-write', 'map-route', 'web5-celestial', 'web5-depth', 'web5-diff', 'web5-records', 'web5-games-controls', 'map-search', 'map-renderer', 'map-geo', 'map-places'):
                    # Same free ordinary-operation tariff kinds as the admitted dev write profile.
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs']=[{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadHolon','SaveHolon','SaveHolons','LoadHolonByProviderKey','DeleteHolon','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                    write_policy=dict(admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=512)
                    admission['routes'] += [{'method':method,'path':path,'policy':dict(write_policy)}
                        for method,path in ((('POST','/api/data/save-holon'),('POST','/api/map/search'),('POST','/graphql'),('POST','/oasis.web4.MapService/SearchMapLocations')) if popup_group == 'map-search' else ((('POST','/api/data/save-holon'),) if popup_group in ('map-renderer','data-export') else ((('POST','/api/geoHotSpots'),('POST','/api/quests')) if popup_group == 'map-geo' else ((('POST','/api/places/observe'),) if popup_group == 'map-places' else
                            ((('POST','/api/map/routes'),) if popup_group == 'map-route' else
                            ((('POST','/api/files/upload-file'),) if popup_group == 'files-write' else
                             (('POST','/api/data/save-holon'),('DELETE','/api/data/delete-holon'))))))))]
                if popup_group == 'data-search':
                    admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('Search','LoadAllHolons','LoadHolonsForParent','LoadHolonsByMetaData','LoadHolonsByMetaDataPairs')]
                    admission['routes'].append({'method':'POST','path':'/api/search','policy':dict(write_policy)})
                    search_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                    search_dna['OASIS']['UseTestDataWhenLiveDataNotAvailable']=True
                    fixture_env['OASIS_DNA_JSON']=json.dumps(search_dna,separators=(',',':'))
                if popup_group in ('map-renderer','map-search'):
                    admission['storageTariffs'].append({'provider':'MongoDBOASIS','operation':'LoadAvatar','costUsd':0,'catalogueVersion':catalogue})
                if popup_group == 'map-search':
                    admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadAllHolons','LoadHolonsForParent','LoadHolonsForParentByProviderKey')]
                if popup_group == 'web5-depth':
                    admission['routes'].append({'method':'POST','path':'/api/oapps','policy':dict(write_policy)})
                if popup_group == 'activity-populated':
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs']=[{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue} for operation in ('LoadAvatar','LoadHolon','SaveHolon','SaveHolons','LoadHolonByProviderKey','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                if popup_group == 'web5-celestial':
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)} for path in ('/api/celestialspaces','/api/celestialbodies')]
                if popup_group == 'web5-records':
                    import hashlib
                    value=hashlib.sha256((marker+'_records_oapp').encode()).hexdigest()[:32]
                    identity='-'.join((value[:8],value[8:12],value[12:16],value[16:20],value[20:]))
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)}
                        for path in ('/api/holons','/api/oapps','/api/oapps/'+identity+'/publish')]
                if popup_group == 'web5-diff':
                    import hashlib
                    digest=hashlib.sha256((marker+'_diff').encode()).hexdigest()[:32]
                    diff_id='-'.join((digest[:8],digest[8:12],digest[12:16],digest[16:20],digest[20:]))
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)}
                        for path in ('/api/holons','/api/holons/'+diff_id+'/publish')]
                if popup_group in ('map-visit','map-purpose'):
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs']=[{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadAvatar','LoadHolon','LoadAllHolons','LoadHolonsForParent','LoadHolonsForParentByProviderKey','SaveHolon','SaveHolons','LoadHolonByProviderKey','DeleteHolon','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                    write_policy=dict(admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=512)
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)} for path in ('/api/data/save-holon','/api/map/visit/6bf56398-6aa1-4f22-b01b-42cf941b8d38')]
                if popup_group == 'web5-competition':
                    import hashlib
                    value=hashlib.sha256((marker+'_competition_tournament').encode()).hexdigest()[:32]
                    tournament_id='-'.join((value[:8],value[8:12],value[12:16],value[16:20],value[20:]))
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs']=[{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadAvatar','LoadHolon','SaveHolon','SaveHolons','LoadHolonByProviderKey','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                    policy=dict(admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=512)
                    admission['routes'] += [{'method':method,'path':path,'policy':dict(policy)} for method,path in
                        (('POST','/api/eggs/discover'),('PUT','/api/competition/tournaments'),('POST','/api/competition/tournaments/'+tournament_id+'/join'))]
                fixture_env['PREPARED_STORAGE_ADMISSION_JSON']=json.dumps(admission,separators=(',', ':'))
            if web6_digest:
                fixture_env['SUBSCRIPTION_SERVICE_KEY_WEB6']=secrets.token_hex(32)
            if web5_app:
                fixture_env['SUBSCRIPTION_SERVICE_KEY_WEB5']=secrets.token_hex(32)
            if popup_group in ('app-owner-policy', 'security-history'):
                policy_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                policy_dna['OASIS']['VersionPurge']={'Enabled':False,'PurgeAfterDays':47}
                policy_dna['OASIS']['HolonSeal']={'Enabled':False}
                fixture_env['OASIS_DNA_JSON']=json.dumps(policy_dna,separators=(',',':'))
            if popup_group == 'eggs-populated':
                eggs_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                eggs_dna['OASIS']['UseTestDataWhenLiveDataNotAvailable']=True
                fixture_env['OASIS_DNA_JSON']=json.dumps(eggs_dna,separators=(',',':'))
            if popup_group == 'provider-migration':
                # Only this disposable fixture admits the two already-qualified real stores.
                migration_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                migration_storage=migration_dna['OASIS']['StorageProviders']
                for key in list(migration_storage):
                    if key.startswith('Auto') and isinstance(migration_storage[key],str):
                        migration_storage[key]='MongoDBOASIS,SQLLiteDBOASIS'
                migration_storage['SQLLiteDBOASIS']={'ConnectionString':'Data Source=/tmp/'+marker+'_migration.sqlite'}
                migration_hd=migration_dna['OASIS']['OASISHyperDriveConfig']
                for key in ['EnabledProviders','AutoFailoverProviders','AutoReplicationProviders','LoadBalancingProviders']:
                    migration_hd[key]=['MongoDBOASIS','SQLLiteDBOASIS']
                fixture_env['OASIS_DNA_JSON']=json.dumps(migration_dna,separators=(',',':'))
                migration_admission=json.loads(fixture_env['PREPARED_STORAGE_ADMISSION_JSON'])
                migration_admission['ordinaryProviders']=['MongoDBOASIS','SQLLiteDBOASIS']
                catalogue=migration_admission['routes'][0]['policy']['pricingCatalogueVersion']
                migration_admission['storageTariffs']=[{'provider':provider,'operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                    for provider in ('MongoDBOASIS','SQLLiteDBOASIS')
                    for operation in ('LoadHolon','SaveHolon','SaveHolons','LoadHolonByProviderKey','DeleteHolon','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                policy=dict(migration_admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=512)
                migration_admission['routes'] += [{'method':'POST','path':path,'policy':dict(policy)}
                    for path in ('/api/data/save-holon','/api/data/load-holon','/api/data/copy-holon')]
                fixture_env['PREPARED_STORAGE_ADMISSION_JSON']=json.dumps(migration_admission,separators=(',',':'))
            if isolated_catalogue:
                fixture_env.update(Worldscape__OverpassEndpoint='http://overpass/api/interpreter', GEOAPIFY_API_KEY='')
            if catalogue_proxy:
                fixture_env.update(HTTPS_PROXY=catalogue_proxy.url,https_proxy=catalogue_proxy.url,
                    HTTP_PROXY='',http_proxy='',NO_PROXY='localhost,127.0.0.1,::1,mongo,'+api,no_proxy='localhost,127.0.0.1,::1,mongo,'+api,
                    GEOAPIFY_API_KEY='')
            if popup_group == 'map-places':
                admission=json.loads(fixture_env['PREPARED_STORAGE_ADMISSION_JSON'])
                if places_graphql:
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)} for path in
                        ('/graphql', *('/oasis.web4.PlacesService/'+rpc for rpc in ('Presence','Visits','Observe')))]
                catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                    for operation in ('LoadAvatar','LoadAvatarDetail','SaveAvatarDetail')]
                fixture_env['PREPARED_STORAGE_ADMISSION_JSON']=json.dumps(admission,separators=(',',':'))
            if popup_group == 'map-search' or places_graphql:
                fixture_env['ASPNETCORE_Kestrel__Endpoints__MapProbeGrpc__Url']='http://0.0.0.0:5002'
                fixture_env['ASPNETCORE_Kestrel__Endpoints__MapProbeGrpc__Protocols']='Http2'
            if popup_group in ('wallet-create','wallet-dashboard'):
                # Ephemeral, unfunded Ed25519 node identity; no external chain/network operation.
                signer=marker+'_wallet_signer'
                created.append(('container',signer))
                generated=json.loads(docker('run','--rm','--name',signer,'--label','oasis.startup.owner='+marker,
                    '--network','none','--entrypoint','node',image,'-e',"const {generateKeyPairSync}=require('node:crypto');\nconst {privateKey,publicKey}=generateKeyPairSync('ed25519');\nconst secret=privateKey.export({format:'jwk'}),pub=publicKey.export({format:'jwk'});\nfunction base58(bytes){\n const alphabet='123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz';\n let n=BigInt('0x'+bytes.toString('hex')),out='';\n while(n){out=alphabet[Number(n%58n)]+out;n/=58n;}\n for(const b of bytes){if(b!==0)break;out='1'+out;}return out;\n}\nconst seed=Buffer.from(secret.d,'base64url'),key=Buffer.from(pub.x,'base64url');\nif(seed.length!==32||key.length!==32)throw Error('Unexpected Ed25519 key format');\nconsole.log(JSON.stringify({privateKey:base58(Buffer.concat([seed,key])),publicKey:base58(key)}));").stdout)
                assert set(generated)=={'privateKey','publicKey'}
                assert all(re.fullmatch(r'[1-9A-HJ-NP-Za-km-z]{32,88}',v) for v in generated.values())
                wallet_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                wallet_dna['OASIS']['StorageProviders']['SolanaOASIS']={
                    'ConnectionString':'http://127.0.0.1:1','PrivateKey':generated['privateKey'],'PublicKey':generated['publicKey']}
                if popup_group == 'wallet-dashboard':
                    wallet_dna['OASIS']['UseTestDataWhenLiveDataNotAvailable']=True
                encryption=wallet_dna['OASIS']['Security']['OASISProviderPrivateKeys']
                encryption['Rijndael256Key']=secrets.token_hex(16)
                fixture_env['OASIS_DNA_JSON']=json.dumps(wallet_dna,separators=(',',':'))
                del generated,wallet_dna
            web4_fixture_env = dict(fixture_env)
            starnet_mint_env = {}
            starnet_arweave_sdk = None
            starnet_sui_sdk = None
            starnet_hedera_sdk = None
            starnet_tron_host = None
            if starnet_root and starnet_stripe_sandbox():
                if os.environ.get('OASIS_STARTUP_STARNET_PUSH') == 'true':
                    raise RuntimeError('Stripe Sandbox and Chromium push use separate owned qualifications.')
                from owned_overpass_proxy import OwnedOverpassProxy
                stripe_network = json.loads(docker('network', 'inspect', network).stdout)[0]
                if not stripe_network['Internal'] or stripe_network['Labels'].get('oasis.startup.owner') != marker:
                    raise RuntimeError('The Stripe Sandbox relay requires an owned private network.')
                starnet_stripe_proxy = processes.enter_context(OwnedOverpassProxy(
                    stripe_network['IPAM']['Config'][0]['Gateway'], stripe_sandbox=True))
                web4_fixture_env.update(HTTPS_PROXY=starnet_stripe_proxy.url, https_proxy=starnet_stripe_proxy.url)
                from owned_starnet_stripe import OwnedStripeWebhook
                try:
                    starnet_stripe_webhook = processes.enter_context(
                        OwnedStripeWebhook(tmp, web4_fixture_env['STRIPE_SECRET_KEY'], marker))
                    web4_fixture_env['STRIPE_WEBHOOK_SECRET'] = starnet_stripe_webhook.signing_secret
                    stripe_webhook_setup = 'prepared'
                except (RuntimeError, OSError):
                    stripe_webhook_setup = 'setup failed'
            if os.environ.get('OASIS_STARTUP_STARNET_PUSH') == 'true':
                if not starnet_root or os.environ.get('OASIS_STARTUP_STARNET_PROJECT') != 'chromium-desktop':
                    raise RuntimeError('Real Chromium push requires the owned STARNET desktop job.')
                from owned_overpass_proxy import OwnedOverpassProxy
                network_config = json.loads(docker('network', 'inspect', network).stdout)[0]
                if not network_config['Internal'] or network_config['Labels'].get('oasis.startup.owner') != marker:
                    raise RuntimeError('The push relay requires an owned private network.')
                starnet_push_proxy = processes.enter_context(OwnedOverpassProxy(
                    network_config['IPAM']['Config'][0]['Gateway'], chromium_push=True))
                keys = json.loads(subprocess.check_output(['node', '-e', """
const { generateKeyPairSync } = require('node:crypto');
const { privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
const { x, y, d } = privateKey.export({ format: 'jwk' });
console.log(JSON.stringify({
  VapidPublicKey: Buffer.concat([Buffer.from([4]), Buffer.from(x, 'base64url'), Buffer.from(y, 'base64url')]).toString('base64url'),
  VapidPrivateKey: d,
}));
"""], text=True, timeout=10))
                if (not re.fullmatch(r'[A-Za-z0-9_-]{87}', keys.get('VapidPublicKey', ''))
                        or not re.fullmatch(r'[A-Za-z0-9_-]{43}', keys.get('VapidPrivateKey', ''))):
                    raise RuntimeError('The browser push fixture returned invalid VAPID keys.')
                push_dna = json.loads(web4_fixture_env['OASIS_DNA_JSON'])
                push_dna['OASIS']['MessagingPush'] = dict(keys, Enabled=True,
                    VapidSubject='mailto:starnet-ci@example.invalid', AllowedEndpointHostSuffixes=['fcm.googleapis.com'])
                web4_fixture_env['OASIS_DNA_JSON'] = json.dumps(push_dna, separators=(',', ':'))
                web4_fixture_env.update(HTTPS_PROXY=starnet_push_proxy.url, https_proxy=starnet_push_proxy.url)
            if os.environ.get('OASIS_STARTUP_STARNET_EMAIL') == 'true':
                if (not starnet_root or os.environ.get('OASIS_STARTUP_STARNET_PROJECT') != 'chromium-desktop'
                        or starnet_push_proxy or starnet_stripe_proxy):
                    raise RuntimeError('Resend test delivery requires only the owned STARNET desktop signup job.')
                key = os.environ.get('OASIS_STARNET_RESEND_TEST_KEY', '')
                if not re.fullmatch(r're_[A-Za-z0-9_-]+', key):
                    raise RuntimeError('The protected Resend test account credential is required.')
                from owned_overpass_proxy import OwnedOverpassProxy
                email_network = json.loads(docker('network', 'inspect', network).stdout)[0]
                if not email_network['Internal'] or email_network['Labels'].get('oasis.startup.owner') != marker:
                    raise RuntimeError('The Resend relay requires an owned private network.')
                starnet_email_proxy = processes.enter_context(OwnedOverpassProxy(
                    email_network['IPAM']['Config'][0]['Gateway'], resend_test=True))
                email_dna = json.loads(web4_fixture_env['OASIS_DNA_JSON'])
                email_dna['OASIS']['Email'].update(DisableAllEmails=False, SendVerificationEmail=True,
                    EmailFrom='OASIS Test <onboarding@resend.dev>', ResendKey='')
                web4_fixture_env.update(OASIS_DNA_JSON=json.dumps(email_dna, separators=(',', ':')),
                    OASIS_RESEND_KEY=key, HTTPS_PROXY=starnet_email_proxy.url, https_proxy=starnet_email_proxy.url)
            if os.environ.get('OASIS_STARTUP_STARNET_MINT_SANDBOX') == 'true' and not hedera_qualification:
                if not starnet_root:
                    raise RuntimeError('The isolated mint chain requires the STARNET qualification profile.')
                # Each independent provider fixture fails its own tests without preventing unrelated screens from exercising WEB4.
                # A provider is enabled only after its private native listener and identity are verified.
                from owned_starnet_mint import native_failure_code, start_owned_starnet_mint
                try:
                    starnet_mint_env = start_owned_starnet_mint(
                        docker, network, marker, created, tmp, root, processes, web4_fixture_env, image, enable_ipfs=not pinata_qualification)
                except (RuntimeError, OSError, subprocess.TimeoutExpired) as error:
                    stage = re.search(r'not become ready at: (validate-owned-container|start-private-chain|compile-owned-contracts|deploy-erc721|deploy-erc1155|verify-contract-abi-and-publish-receipt|unconfirmed startup)$', str(error))
                    print('STARNET fixture failed: EVM mint chain (' + (stage.group(1) if stage else 'unconfirmed stage') + '); associated browser tests will fail.')
                if not pinata_qualification:
                    from owned_starnet_arweave import provision_arweave, arweave_provider_config
                    try:
                        arweave = provision_arweave(docker, network, marker, created, tmp, root, processes)
                    except (RuntimeError, OSError, subprocess.TimeoutExpired) as error:
                        starnet_fixture_failures['Arweave'] = native_failure_code(error, provision_arweave)
                        print('STARNET fixture failed: Arweave', starnet_fixture_failures['Arweave'])
                    else:
                        mint_dna = json.loads(web4_fixture_env['OASIS_DNA_JSON'])
                        mint_oasis = mint_dna['OASIS']
                        for key in ('EnabledProviders', 'LoadBalancingProviders'):
                            mint_oasis['OASISHyperDriveConfig'][key].append('ArweaveOASIS')
                        mint_oasis['StorageProviders']['ArweaveOASIS'].update(arweave_provider_config(arweave))
                        web4_fixture_env.update(OASIS_DNA_JSON=json.dumps(mint_dna, separators=(',', ':')),
                            OASIS_ARWEAVE_MINE_AFTER_POST='true', OASIS_ARWEAVE_SDK_BRIDGE='/app/StarnetArweaveSdkBridge/bridge.mjs')
                        starnet_arweave_sdk = arweave['sdk_bridge_path']
                        starnet_mint_env.update(OASIS_STARTUP_STARNET_ARWEAVE_RPC=arweave['bridge'],
                            OASIS_STARTUP_STARNET_ARWEAVE_ORIGIN=arweave['endpoint'], OASIS_STARTUP_STARNET_ARWEAVE_OWNER=arweave['owner'])
                    from owned_starnet_solana import provision_solana
                    try:
                        solana = provision_solana(docker, network, marker, created, tmp, root, processes)
                    except (RuntimeError, OSError, subprocess.TimeoutExpired) as error:
                        starnet_fixture_failures['Solana'] = native_failure_code(error, provision_solana)
                        print('STARNET fixture failed: Solana', starnet_fixture_failures['Solana'])
                    else:
                        mint_dna = json.loads(web4_fixture_env['OASIS_DNA_JSON'])
                        mint_oasis = mint_dna['OASIS']
                        for key in ('EnabledProviders', 'LoadBalancingProviders'):
                            mint_oasis['OASISHyperDriveConfig'][key].append('SolanaOASIS')
                        mint_oasis['StorageProviders']['SolanaOASIS'].update(ConnectionMode='Local',
                            LocalAddress=solana['endpoint'], ConnectionString=solana['endpoint'], WalletMnemonicWords='',
                            PrivateKey=solana['private_key'], PublicKey=solana['owner'], NativeImportPrograms='')
                        web4_fixture_env.update(OASIS_DNA_JSON=json.dumps(mint_dna, separators=(',', ':')),
                            OASIS_SOLANA_STORAGE_ENCRYPTION_KEY=base64.b64encode(secrets.token_bytes(32)).decode('ascii'))
                        starnet_mint_env.update(OASIS_STARTUP_STARNET_SOLANA_RPC=solana['bridge'],
                            OASIS_STARTUP_STARNET_SOLANA_GENESIS=solana['genesis'], OASIS_STARTUP_STARNET_SOLANA_OWNER=solana['owner'],
                            OASIS_STARTUP_STARNET_SOLANA_RECIPIENT=solana['recipient'])
                    from owned_starnet_sui import provision_sui
                    try:
                        sui = provision_sui(docker, network, marker, created, tmp, root, processes)
                    except (RuntimeError, OSError, subprocess.TimeoutExpired) as error:
                        starnet_fixture_failures['Sui'] = native_failure_code(error, provision_sui)
                        print('STARNET fixture failed: Sui', starnet_fixture_failures['Sui'])
                    else:
                        mint_dna = json.loads(web4_fixture_env['OASIS_DNA_JSON'])
                        mint_oasis = mint_dna['OASIS']
                        for key in ('EnabledProviders', 'LoadBalancingProviders'):
                            mint_oasis['OASISHyperDriveConfig'][key].append('SuiOASIS')
                        mint_oasis['StorageProviders']['SuiOASIS'].update(ConnectionMode='Local',
                            LocalAddress=sui['endpoint'], RpcEndpoint=sui['endpoint'], ConnectionString=sui['endpoint'],
                            Network='localnet', ChainId=sui['chain_id'], ContractAddress=sui['package'], PrivateKey=sui['private_key'],
                            StorageObjectId=sui['storage'], CurrencyObjectId=sui['currency'], IdBoundTokenEscrow=None,
                            StorageEncryptionKeyEnvironmentVariable='OASIS_SUI_STORAGE_ENCRYPTION_KEY', MaximumGasBudgetMist=None)
                        web4_fixture_env.update(OASIS_DNA_JSON=json.dumps(mint_dna, separators=(',', ':')),
                            OASIS_SUI_STORAGE_ENCRYPTION_KEY=base64.b64encode(secrets.token_bytes(32)).decode('ascii'),
                            OASIS_SUI_SDK_BRIDGE='/app/StarnetSuiSdkBridge/bridge.mjs')
                        starnet_sui_sdk = sui['sdk_bridge_path']
                        starnet_mint_env.update(OASIS_STARTUP_STARNET_SUI_RPC=sui['bridge'], OASIS_STARTUP_STARNET_SUI_FAUCET=sui['faucet'],
                            OASIS_STARTUP_STARNET_SUI_CHAIN=sui['chain_id'], OASIS_STARTUP_STARNET_SUI_PACKAGE=sui['package'],
                            OASIS_STARTUP_STARNET_SUI_RECIPIENT=sui['recipient'], OASIS_STARTUP_STARNET_SUI_SDK_BRIDGE=str(starnet_sui_sdk / 'bridge.mjs'))
                    from owned_starnet_tron import provision_tron, start_web4_tron_relays, verify_web4_tron
                    try:
                        tron = provision_tron(docker, network, marker, created, tmp, root, processes)
                    except (RuntimeError, OSError, subprocess.TimeoutExpired) as error:
                        starnet_fixture_failures['TRON'] = native_failure_code(error, provision_tron)
                        print('STARNET fixture failed: TRON', starnet_fixture_failures['TRON'])
                    else:
                        mint_dna = json.loads(web4_fixture_env['OASIS_DNA_JSON'])
                        mint_oasis = mint_dna['OASIS']
                        for key in ('EnabledProviders', 'LoadBalancingProviders'):
                            mint_oasis['OASISHyperDriveConfig'][key].append('TRONOASIS')
                        starnet_tron_host = tron['relay_host']
                        mint_oasis['StorageProviders']['TRONOASIS'].update(ConnectionMode='Local',
                            LocalAddress=tron['endpoint'], RpcEndpoint=tron['endpoint'], ConnectionString=tron['endpoint'],
                            Network='local', ChainId=tron['chain_id'], GenesisBlockId=tron['genesis'],
                            FullNodeGrpcEndpoint=tron['full_grpc'], SolidityNodeGrpcEndpoint=tron['solidity_grpc'],
                            ContractAddress=tron['contract'], StorageContractAddress=tron['storage'], StorageOwnerAddress=tron['owner'],
                            StorageSigningKeyEnvironmentVariable='OASIS_STARNET_TRON_MINT_KEY',
                            StorageEncryptionKeyEnvironmentVariable='OASIS_TRON_STORAGE_ENCRYPTION_KEY', SigningKeyEnvironmentVariable='OASIS_STARNET_TRON_MINT_KEY',
                            ApiKeyEnvironmentVariable='OASIS_STARNET_TRON_API_KEY', EscrowContractAddress='', BridgePoolWalletAddress='', IdBoundTokenEscrow=None)
                        web4_fixture_env.update(OASIS_DNA_JSON=json.dumps(mint_dna, separators=(',', ':')),
                            OASIS_STARNET_TRON_MINT_KEY=tron['private_key'], OASIS_STARNET_TRON_MINT_OWNER=tron['owner'],
                            OASIS_STARNET_TRON_MINT_PUBLIC_KEY=tron['public_key'],
                            OASIS_TRON_STORAGE_ENCRYPTION_KEY=base64.b64encode(secrets.token_bytes(32)).decode('ascii'))
                        starnet_mint_env.update(OASIS_STARTUP_STARNET_TRON_RPC=tron['bridge'], OASIS_STARTUP_STARNET_TRON_GENESIS=tron['genesis'],
                            OASIS_STARTUP_STARNET_TRON_OWNER=tron['owner'], OASIS_STARTUP_STARNET_TRON_RECIPIENT=tron['recipient'],
                            OASIS_STARTUP_STARNET_TRON_CONTRACT=tron['contract'], OASIS_STARTUP_STARNET_TRON_RUNTIME=str(tron['runtime']))
            if hedera_qualification:
                from owned_starnet_hedera import LOCAL_GENESIS_KEY
                hedera = starnet_hedera.attach(network)
                mint_dna = json.loads(web4_fixture_env['OASIS_DNA_JSON'])
                mint_oasis = mint_dna['OASIS']
                for key in ('EnabledProviders', 'LoadBalancingProviders'):
                    mint_oasis['OASISHyperDriveConfig'][key].append('HashgraphOASIS')
                mint_oasis['StorageProviders']['HashgraphOASIS'].update(ConnectionMode='Local', LocalAddress=hedera['mirror'],
                    RpcEndpoint=hedera['mirror'], ConnectionString=hedera['mirror'], Network='local', ChainId='298',
                    ConsensusNodes={hedera['consensus']: '0.0.3'}, StorageContractId=hedera['storageContractId'], StorageOperatorAccountId='0.0.2',
                    StorageSigningKeyType='der', StorageSigningKeyEnvironmentVariable='OASIS_STARNET_HEDERA_STORAGE_SIGNING_KEY',
                    StorageEncryptionKeyEnvironmentVariable='OASIS_STARNET_HEDERA_STORAGE_ENCRYPTION_KEY', StorageGasLimit=4_000_000,
                    StorageMaxFeeTinybars=10_000_000_000, StorageQueryPreparation=None, BridgePoolAccountId='', RawTransferAccountId='',
                    NftEscrowContractId='', TokenEscrowContractId='', TokenEscrowProtocol=None)
                starnet_hedera_sdk = hedera['sdk']
                web4_fixture_env.update(OASIS_DNA_JSON=json.dumps(mint_dna, separators=(',', ':')),
                    OASIS_STARNET_HEDERA_STORAGE_SIGNING_KEY=LOCAL_GENESIS_KEY,
                    OASIS_STARNET_HEDERA_STORAGE_ENCRYPTION_KEY=base64.b64encode(secrets.token_bytes(32)).decode('ascii'),
                    OASIS_HEDERA_SDK_BRIDGE='/app/StarnetHederaSdkBridge/bridge.mjs', OASIS_STARNET_HEDERA_MINT_KEY=hedera['ownerPrivateKey'],
                    OASIS_STARNET_HEDERA_MINT_PUBLIC_KEY=hedera['ownerPublicKey'], OASIS_STARNET_HEDERA_MINT_OWNER=hedera['owner'])
                starnet_mint_env.update(OASIS_STARTUP_STARNET_HEDERA_MIRROR=hedera['browserMirror'],
                    OASIS_STARTUP_STARNET_HEDERA_OWNER=hedera['owner'], OASIS_STARTUP_STARNET_HEDERA_RECIPIENT=hedera['recipient'],
                    OASIS_STARTUP_STARNET_HEDERA_COLLECTION=hedera['collection'])
            if pinata_qualification:
                from owned_starnet_pinata import OwnedStarnetPinata
                from owned_overpass_proxy import OwnedOverpassProxy
                pinata_network = json.loads(docker('network', 'inspect', network).stdout)[0]
                if not pinata_network['Internal'] or pinata_network['Labels'].get('oasis.startup.owner') != marker:
                    raise RuntimeError('The Pinata relay requires an owned private network.')
                pinata_fixture = OwnedStarnetPinata(marker)
                try:
                    starnet_pinata_session = processes.enter_context(pinata_fixture)
                finally:
                    (out/'starnet-pinata-preflight.json').write_text(json.dumps(pinata_fixture.preflight))
                starnet_pinata_proxy = processes.enter_context(OwnedOverpassProxy(pinata_network['IPAM']['Config'][0]['Gateway'], pinata_test=True,
                    pinata_gateway=starnet_pinata_session.gateway))
                mint_dna = json.loads(web4_fixture_env['OASIS_DNA_JSON'])
                mint_oasis = mint_dna['OASIS']
                for key in ('EnabledProviders', 'LoadBalancingProviders'):
                    mint_oasis['OASISHyperDriveConfig'][key].append('PinataOASIS')
                mint_oasis['StorageProviders']['PinataOASIS'].update(ConnectionMode='External', LocalAddress='', ConnectionString=starnet_pinata_session.connection)
                web4_fixture_env.update(OASIS_DNA_JSON=json.dumps(mint_dna, separators=(',', ':')),
                    HTTPS_PROXY=starnet_pinata_proxy.url, https_proxy=starnet_pinata_proxy.url)
                # Older browser suites generate their own title IDs. Withhold
                # their legacy marker so they stop before creating any pin.
                starnet_mint_env.update(starnet_pinata_session.browser_environment())
            envfile=Path(tmp)/'environment';envfile.write_text(''.join(k+'='+v+'\n' for k,v in web4_fixture_env.items()));envfile.chmod(0o600)
            portal_root = os.environ.get('OASIS_STARTUP_PORTAL_ROOT', '')
            if not data_mount and (ipfs_seed is not None or solid_seed is not None or duckdb_seed is not None or nats_seed is not None or dapr_plan is not None or waku_seed is not None
                                   or 'PouchDBOASIS' in public_providers or 'LocalFileOASIS' in public_providers):
                volume = marker + '_native_catalogue'
                docker('volume', 'create', '--label', 'oasis.startup.owner=' + marker,
                       '--label', 'owner=sandy-gpt', volume)
                created.append(('volume', volume))
                data_mount = ['--mount', 'type=volume,src=' + volume + ',dst=/data/COSMIC']
            if dapr_plan is not None:
                provisioner = marker + '_dapr_provision'
                planfile = Path(tmp) / 'dapr-plan-environment'
                planfile.write_text('OASIS_DAPR_CI_PLAN=' + json.dumps(dapr_plan, separators=(',', ':')) + '\n')
                planfile.chmod(0o600)
                script = (
                    "const {provision}=require('/app/provision-sandbox-dapr.cjs');"
                    "provision(JSON.parse(process.env.OASIS_DAPR_CI_PLAN))"
                    ".then(result=>console.log(JSON.stringify({ids:result.ids,records:result.records,recoveryVerified:result.recoveryVerified})))"
                    ".catch(async error=>{"
                    "const fs=require('node:fs/promises');const signs={};"
                    "for(const phase of ['provision-0','provision-1','recovery-0','recovery-1']){"
                    "const log=await fs.readFile('/data/COSMIC/SandboxDapr/'+phase+'.log','utf8').catch(()=>null);"
                    "if(log!==null)signs[phase]={address:/no (valid |non-loopback )?(local )?ip|outbound ip|address not available/i.test(log),"
                    "library:/error while loading shared libraries|DllNotFoundException/i.test(log),"
                    "port:/address already in use/i.test(log),fatal:/fatal|unhandled exception|panic:/i.test(log)};"
                    "}console.error(JSON.stringify({errorType:error.name,signs}));process.exitCode=1;});"
                )
                docker('create', '--name', provisioner, '--label', 'oasis.startup.owner=' + marker,
                       '--network', network, '--env-file', str(planfile), *data_mount,
                       '--entrypoint', 'node', image, '-e', script)
                created.append(('container', provisioner))
                result = json.loads(docker('start', '--attach', provisioner, timeout=180).stdout)
                assert result == {'ids': [dapr_plan['prefix'] + suffix for suffix in ('e', '1', '2')],
                                  'records': 4, 'recoveryVerified': True}
            docker('create','--name',api,'--label','oasis.startup.owner='+marker,'--network',network,
                *(['--network-alias', 'starnet-web4'] if starnet_root else []),
                '--memory','3g','--cpus','2','--env-file',str(envfile),*data_mount,*lance_mount,*cockroach_mount,*ravendb_mounts,*nostr_mount,*gomap_mount,*holo_mount,*supabase_mount,*d1_mount,*convex_mount,*vitess_mount,*tron_mount,*tableland_mount,*deno_mount,*pinecone_mount,*workers_kv_mount,*fastly_mount,*netlify_mount,*polybase_mount,*fauna_mount,*fly_mount,*ceramic_mount,*neon_mount,*basechain_mount,*reservoir_mount,image)
            created.append(('container', api))
            if lance_seed is not None:
                docker('cp', str(lance_seed['managedProbe']), api + ':/app/LanceSdkProbe.dll')
            if temporal_seed is not None:
                docker('cp', str(temporal_seed['probe']), api + ':/app/TemporalSandboxProbe.dll')
            if starnet_arweave_sdk is not None:
                docker('cp', str(starnet_arweave_sdk), api + ':/app/StarnetArweaveSdkBridge', timeout=120)
            if starnet_sui_sdk is not None:
                docker('cp', str(starnet_sui_sdk), api + ':/app/StarnetSuiSdkBridge', timeout=120)
            if starnet_hedera_sdk is not None:
                docker('cp', str(starnet_hedera_sdk), api + ':/app/StarnetHederaSdkBridge', timeout=120)
            docker('start', api)
            if starnet_hedera_sdk is not None:
                starnet_hedera.start_web4_relays(api)
            if starnet_tron_host is not None:
                start_web4_tron_relays(docker, api, starnet_tron_host)
            for proxy in filter(None, (catalogue_proxy, starnet_push_proxy, starnet_stripe_proxy, starnet_email_proxy, starnet_pinata_proxy)):
                selected_api=json.loads(docker('inspect',api).stdout)[0]
                assert selected_api['Config']['Labels']['oasis.startup.owner']==marker
                proxy.admit(selected_api['NetworkSettings']['Networks'][network]['IPAddress'])
        probe = r"""
(async()=>{
let r;try{r=await fetch('http://127.0.0.1:8080/api/health',{signal:AbortSignal.timeout(3000)});}
catch(e){if(e.cause?.code==='ECONNREFUSED')process.exit(2);throw e;}
if(r.status===503)process.exit(2);
if(!r.ok)throw Error('API health HTTP '+r.status);
const b=await r.json();if(b.status!=='healthy'||b.service!=='OASIS API ONODE WebAPI')throw Error('API health identity differs');
console.log(JSON.stringify(b));
})().catch(e=>{console.error(e);process.exit(1)});
"""
        def wait_for_api():
            deadline=time.monotonic()+180
            while True:
                state=json.loads(docker('inspect',api).stdout)[0]
                if not state['State']['Running']:
                    assert state['Config']['Labels']['oasis.startup.owner'] == marker
                    logs = docker('logs', '--tail', '240', api, check=False, timeout=15)
                    failure = startup_failure_summary(state['State'], logs.stdout + '\n' + logs.stderr)
                    (out / 'web4-startup-failure.json').write_text(json.dumps(failure, indent=2))
                    raise RuntimeError('Combined API process exited before readiness: ' + json.dumps(failure))
                r=docker('exec',api,'node','-e',probe,check=False,timeout=8)
                if r.returncode==0: break
                if r.returncode!=2:
                    (out/'failed-health-probe.json').write_text(json.dumps({'exitCode':r.returncode,'stdout':r.stdout[-2000:],'stderr':r.stderr[-2000:]}))
                    raise RuntimeError('API health failed outside connection-refusal/503 readiness contract; exit '+str(r.returncode)+': '+r.stderr[-1500:])
                if time.monotonic()>deadline: raise RuntimeError('Combined API readiness deadline.')
                time.sleep(2)
            if o.profile in ('full', 'maplibre'):
                while not image_health_ready(json.loads(docker('inspect',api).stdout)[0]):
                    if time.monotonic() > deadline:
                        raise RuntimeError('Full image Docker health readiness deadline.')
                    time.sleep(2)

        wait_for_api()
        if starnet_hedera_sdk is not None:
            starnet_hedera.verify_web4(api, hedera)
        if starnet_tron_host is not None:
            # Keep running the real browser suite. A transport failure is still
            # fatal to this qualification, just like a failed native startup.
            try:
                transport_failure = verify_web4_tron(docker, api)
            except (RuntimeError, OSError, subprocess.TimeoutExpired):
                transport_failure = 'transport-process'
            if transport_failure:
                starnet_fixture_failures['TRON'] = transport_failure
                print('STARNET fixture failed: TRON', transport_failure)
        if sandbox_site and temporal_seed is not None:
            runtime = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
            probe = docker('exec', api, 'dotnet', 'exec', '--runtimeconfig', runtime + '.runtimeconfig.json',
                           '--depsfile', runtime + '.deps.json', '/app/TemporalSandboxProbe.dll',
                           json.dumps(temporal_seed['runs']), temporal_seed['owner'], check=False, timeout=35)
            try:
                evidence = json.loads(probe.stdout.splitlines()[-1])
            except (IndexError, json.JSONDecodeError):
                evidence = {'active': False, 'jsonReceipt': False}
            evidence['exitCode'] = probe.returncode
            (out / 'temporal-native-probe.json').write_text(json.dumps(evidence, indent=2))
        if sandbox_site and lance_seed is not None:
            runtime = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI'
            activation = docker('exec', api, 'dotnet', 'exec',
                                '--runtimeconfig', runtime + '.runtimeconfig.json', '--depsfile', runtime + '.deps.json',
                                '/app/LanceSdkProbe.dll', check=False, timeout=35)
            details = {'sameContainer': True, 'exitCode': activation.returncode,
                       'verified': 'Packaged .NET LanceDB query activation verified.' in activation.stdout}
            diagnostics = [line[:300] for line in activation.stderr.splitlines()
                           if line.startswith(('LanceDB activation ', 'Official LanceDB SDK '))]
            if diagnostics:
                details['activation'] = diagnostics[-5:]
            native_script = r"""
const { createRequire } = require('node:module');
const load = createRequire('/app/LanceDbSdkBridge/package.json');
const { statSync, accessSync, constants } = require('node:fs');
const root = '/run/oasis-lance';
const limits = () => ({
  parallelism: require('node:os').availableParallelism(),
  datasetReadable: (() => {
    try { accessSync(root, constants.R_OK | constants.X_OK); return statSync(root).isDirectory(); }
    catch { return false; }
  })(),
});
(async () => {
  let phase = 'load';
  let db;
  let table;
  try {
    const lance = load('@lancedb/lancedb');
    phase = 'connect';
    db = await lance.connect(root, { readConsistencyInterval: 0 });
    phase = 'openTable';
    table = await db.openTable('oasis_records_v2');
    phase = 'schema';
    const fields = (await table.schema()).fields.map(field => field.name);
    if (fields.join(',') !== 'key,value') throw Error('wrong schema');
    phase = 'version';
    console.log(JSON.stringify({ok: true, version: await table.version(), ...limits()}));
  } catch (err) {
    const message = String(err?.message || '');
    const patterns = {
      permission: /permission denied|access denied|read.only file system/i,
      missing: /no such file|not found|does not exist/i,
      resource: /resource temporarily unavailable|out of memory|too many open files|failed to spawn/i,
      objectStore: /object.store|storage|filesystem|parquet/i,
      runtime: /tokio|rayon|runtime|panic/i,
    };
    const tags = Object.entries(patterns).filter(([, re]) => re.test(message)).map(([key]) => key);
    console.log(JSON.stringify({ok: false, phase, tags, ...limits()}));
    process.exitCode = 1;
  } finally {
    table?.close();
    db?.close();
  }
})();
"""
            native = docker('exec', api, 'node', '-e', native_script, check=False, timeout=35)
            try:
                details['officialSdk'] = json.loads(native.stdout)
            except json.JSONDecodeError:
                details['officialSdk'] = {'exitCode': native.returncode, 'jsonReceipt': False}
            (out / 'lancedb-api-container-probe.json').write_text(json.dumps(details, indent=2))
        if popup_group in ('provider-migration', 'onet', 'map-search', 'web5-competition', 'eggs-populated', 'eggs-quests', 'admin-renewal', 'admin-catalogue-editor', 'admin-plan-grant', 'admin-app-account'):
            from owned_migration_bootstrap import prepare
            prepare(root,api,marker, "eggs-collection-bootstrap.cs" if popup_group in ("eggs-populated", "eggs-quests") else "migration-wizard-bootstrap.cs")
        if sandbox_site:
            api_state = json.loads(docker('inspect', api).stdout)[0]
            assert api_state['Config']['Labels']['oasis.startup.owner'] == marker
            private_ip = api_state['NetworkSettings']['Networks'][network]['IPAddress']
            bridge = processes.enter_context(OwnedApiBridge(private_ip))
            browser_command = ['node', str(root / 'Scripts/TestHosts/Fixtures/sandbox-startup-browser.cjs')]
            browser_env = dict(os.environ, OASIS_STARTUP_API_URL=bridge.url,
                               OASIS_SANDBOX_BROWSER_PUBLIC_PROFILES=json.dumps(browser_profiles))
            browser_env.pop('OASIS_SANDBOX_URBIT_BROWSER_SOURCE', None)
            if ask_browser:
                from owned_sandbox_ask import start_web6
                start_web6(docker, processes, marker, api, mongo_uri, fixture_env, created)
                model_bridge = processes.enter_context(OwnedApiBridge(model_address, port=11434))
                browser_env['OASIS_SANDBOX_OLLAMA_WARM_URL'] = model_bridge.url
            if urbit_source is None:
                browser = run_owned_browser(browser_command, browser_env,
                                            timeout=150 + 70 * len(public_providers) + (300 if ask_browser else 0))
            else:
                owned_network = urbit_source['network']
                info = json.loads(docker('network', 'inspect', owned_network).stdout)[0]
                assert info['Internal'] is True
                assert info['Labels']['oasis.urbit.contacts.owner'] == owned_network.removesuffix('-http')
                assert any(item['Name'] == owned_network.removesuffix('-http')
                           and item['IPv4Address'].split('/', 1)[0] == urbit_source['host']
                           for item in info['Containers'].values())
                with tempfile.TemporaryDirectory(prefix='oasis-urbit-browser-', dir=os.environ['RUNNER_TEMP']) as state:
                    state = Path(state)
                    browser_env['OASIS_SANDBOX_URBIT_BROWSER_STATE'] = str(state)
                    with ThreadPoolExecutor(max_workers=1) as executor:
                        duration = 355 if os.environ.get('OASIS_SANDBOX_BROWSER_PRIVATE_ROUTING') == 'true' else 255
                        running = executor.submit(run_owned_browser, browser_command, browser_env, timeout=duration)
                        deadline = time.monotonic() + 45
                        owner_file = state / 'owner.json'
                        while not owner_file.is_file():
                            if running.done() or time.monotonic() >= deadline:
                                raise RuntimeError('The owned browser did not initialize the original Urbit owner.')
                            time.sleep(.25)
                        owner = json.loads(owner_file.read_text(encoding='ascii'))['ownerId']
                        assert re.fullmatch(r'[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}', owner)
                        private_ids = configure_urbit_owner(fixture_env, owner, urbit_source)
                        credentials = state / 'environment'
                        credentials.touch(mode=0o600, exist_ok=False)
                        credentials.write_text(''.join(k + '=' + v + '\n' for k, v in fixture_env.items()))
                        docker('stop', '--time', '20', api, timeout=30)
                        stopped = json.loads(docker('inspect', api).stdout)[0]
                        assert stopped['State']['ExitCode'] == 0 and stopped['Config']['Labels']['oasis.startup.owner'] == marker
                        docker('rm', '-v', api)
                        created.remove(('container', api))
                        cert_mount = 'type=bind,src=' + str(urbit_source['certificate']) + ',dst=/run/owned-urbit-ca.pem,readonly'
                        docker('create', '--name', api, '--label', 'oasis.startup.owner=' + marker, '--network', network,
                               '--memory', '3g', '--cpus', '2', '--env-file', str(credentials), '--mount', cert_mount, image)
                        created.append(('container', api))
                        docker('start', api)
                        docker('network', 'connect', owned_network, api)
                        restarted = json.loads(docker('inspect', api).stdout)[0]
                        assert restarted['Config']['Labels']['oasis.startup.owner'] == marker
                        assert set(restarted['NetworkSettings']['Networks']) == {network, owned_network}
                        destination = ipaddress.IPv4Address(restarted['NetworkSettings']['Networks'][network]['IPAddress'])
                        assert destination.is_private
                        bridge.destination = (str(destination), 8080)
                        wait_for_api()
                        ready = state / 'ready.tmp'
                        ready.write_text(json.dumps({'ownerId': owner, 'ids': private_ids}), encoding='ascii')
                        ready.replace(state / 'ready.json')
                        browser = running.result()
            if browser.returncode and not browser.stdout.strip():
                raise RuntimeError('Owned WEB4 sandbox browser failed: ' + browser.stderr[-3000:])
            proof = json.loads(browser.stdout)
            cohort = proof.pop('cohort')
            public_proof = proof.pop('publicSources')
            failed_public = proof.pop('failedPublicSources')
            failed_stages = proof.pop('failedPublicStages')
            failed_queries = proof.pop('failedPublicQueries')
            private_urbit = proof.pop('privateUrbit', None)
            core_storage = proof.pop('coreStorage', None)
            native_guid_federation = proof.pop('nativeGuidFederation', None)
            if os.environ.get('OASIS_SANDBOX_BROWSER_NATIVE_GUID_FEDERATION') == 'true':
                expected_native = {'providers': sorted(public_providers), 'typedCqlCopies': 2, 'sqlCopies': 2}
                if ask_browser:
                    warm_tokens = native_guid_federation['warmPromptTokens']
                    assert type(warm_tokens) is int and warm_tokens > 0
                    expected_native.update(askCopies=2, web6Digest=os.environ['OASIS_SANDBOX_ASK_WEB6_DIGEST'],
                                           warmPromptTokens=warm_tokens)
                assert native_guid_federation == expected_native
            else:
                assert native_guid_federation is None
            sqlite_readiness_retries = proof.pop('sqliteReadinessRetries')
            assert type(sqlite_readiness_retries) is int and 0 <= sqlite_readiness_retries <= 30 * (2 * len(browser_profiles) + 1)
            assert set(cohort) == {'ownerAvatarId', 'visitorAvatarId', 'recordId', 'version'}
            ids = [cohort[key] for key in ('ownerAvatarId', 'visitorAvatarId', 'recordId')]
            assert len(set(ids)) == 3 and all(
                re.fullmatch(r'[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}', value, re.IGNORECASE)
                for value in ids
            )
            assert type(cohort['version']) is int and cohort['version'] == 1
            assert proof == {'originalOwnerRenderedPrivateRow': True, 'pairedPhysicalCopies': 3,
                             'replicaProviders': ['Neo4jOASIS', 'SQLLiteDBOASIS'],
                             'foreignPrivateRows': 0, 'sandboxSessionsRevoked': 2}
            assert isinstance(failed_public, list) and len(failed_public) == len(set(failed_public))
            if core_stores:
                core_ids = core_storage['ids']
                assert len(core_ids) == len(set(core_ids)) == 3 and core_ids[0] == cohort['recordId']
                assert len(set(core_ids + ids)) == 5 and all(str(UUID(value)) == value for value in core_ids)
                providers = ['MongoDBOASIS', *proof['replicaProviders']]
                expected_core = {'ids': core_ids, 'providers': providers, 'native': [3, 2],
                                 'federation': [9, 6], 'replicas': proof['replicaProviders'],
                                 'exactReplicaRows': 3, 'foreignPrivateRows': 0}
                query_only = os.environ.get('OASIS_SANDBOX_BROWSER_QUERY_ONLY') == 'true'
                visible_routing = not query_only and os.environ.get('OASIS_SANDBOX_BROWSER_BALANCING') == 'true'
                if query_only or visible_routing:
                    expected_core['sqlFederation'] = {'providers': providers, 'exactCopies': 3, 'foreignRows': 0}
                if visible_routing:
                    routing_proof = core_storage['visibleRouting']
                    validate_sandbox_routing(routing_proof, providers + list(routing_storage or {}), True)
                    expected_core['visibleRouting'] = routing_proof
                if os.environ.get('OASIS_SANDBOX_BROWSER_ROUTING_STORE') == 'SQLServerDBOASIS':
                    expected_core['ordinarySqlServerFederation'] = {
                        'providers': providers + ['SQLServerDBOASIS'], 'sqlCopies': 4,
                        'typedCqlCopies': 4, 'foreignRows': 0}
                assert core_storage == expected_core
            else:
                assert core_storage is None
            assert bool(failed_public) == bool(browser.returncode)
            assert isinstance(failed_stages, dict) and set(failed_stages) == set(failed_public)
            prepared_routes = os.environ.get('OASIS_SANDBOX_BROWSER_PREPARED_ROUTING') == 'true'
            public_stages = ('native', 'preparation', 'pairing', 'repeat-preparation', 'replicas', 'privacy')
            native_sql = os.environ.get('OASIS_SANDBOX_BROWSER_NATIVE_SQL') == 'true'
            if native_sql:
                public_stages += ('native-sql',)
            if prepared_routes:
                public_stages += ('prepared-copy-routing',)
            assert all(stage in public_stages for stage in failed_stages.values())
            assert isinstance(failed_queries, dict) and set(failed_queries) <= set(failed_public)
            for failure in failed_queries.values():
                assert set(failure) == {'status', 'code'} and type(failure['status']) is int
                assert 100 <= failure['status'] <= 599
                assert failure['code'] is None or re.fullmatch(r'[A-Z0-9_]{3,80}', failure['code'])
            assert not set(public_proof).intersection(failed_public)
            assert set(public_proof).union(failed_public) == {profile['provider'] for profile in browser_profiles}
            profiles_by_provider = {profile['provider']: profile for profile in browser_profiles}
            for provider, provider_proof in public_proof.items():
                copies = provider_proof['copies']
                assert len(copies) == 2 and len(set(copies + ids)) == len(ids) + 2
                assert all(re.fullmatch(r'[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}', value, re.IGNORECASE)
                           for value in copies)
                expected_public = {'copies': copies, 'native': [3, 2], 'paired': [5, 4],
                                   'replicaProviders': proof['replicaProviders'], 'foreignPrivateRows': 0}
                if native_sql:
                    metadata_key = profiles_by_provider[provider]['metadataKey']
                    field = 'Id' if metadata_key is None else 'metadata.' + metadata_key
                    expected_public['nativeSql'] = {'source': provider, 'field': field, 'rows': 1}
                if prepared_routes:
                    routing_proof = provider_proof['visibleRouting']
                    validate_sandbox_routing(routing_proof, ['MongoDBOASIS', *proof['replicaProviders']], True)
                    expected_public['visibleRouting'] = routing_proof
                assert provider_proof == expected_public
                ids.extend(copies)
            if urbit_source is not None:
                expected_urbit = {'native': [3, 2], 'paired': [5, 4], 'copies': private_urbit['copies'],
                                  'replicaProviders': proof['replicaProviders'], 'foreignPrivateRows': 0,
                                  'foreignNativeDenied': True, 'ownerSessionReused': True}
                if os.environ.get('OASIS_SANDBOX_BROWSER_PRIVATE_ROUTING') == 'true':
                    route = private_urbit['visibleRouting']
                    validate_sandbox_routing(route, ['MongoDBOASIS', *proof['replicaProviders']], True)
                    expected_urbit.update(visibleRouting=route, foreignRoutingDenied=True)
                assert private_urbit == expected_urbit
                assert len(private_urbit['copies']) == 2 and len(set(private_urbit['copies'] + ids)) == len(ids) + 2
                assert all(re.fullmatch(r'[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}', key)
                           for key in private_urbit['copies'])
                proof['privateUrbit'] = private_urbit
            else:
                assert private_urbit is None
            if 'DuckDBOASIS' in public_proof:
                checked = docker('exec', api, 'node', '-e',
                    "const fs=require('node:fs'),c=require('node:crypto'),p='/data/COSMIC/SandboxDuckDB/source.duckdb';"
                    "if(fs.existsSync(p+'.wal'))process.exit(1);console.log(c.createHash('sha256').update(fs.readFileSync(p)).digest('hex'))")
                assert checked.stdout.strip() == duckdb_seed['sha256']
                proof['duckDbNativeSourceUnchanged'] = True
            if memcached_seed is not None:
                for key, expected in memcached_seed['snapshot'].items():
                    cas, content = memcached_seed['request'](0x00, key)
                    assert (cas, sha256(content).hexdigest()) == expected
                proof['memcachedNativeValuesAndCasUnchanged'] = True
            if 'DynamoDBOASIS' in public_proof:
                proof['dynamoPricing'] = verify_owned_dynamo_pricing(docker, mongo, marker)
            proof['sqliteReadinessRetries'] = sqlite_readiness_retries
            if core_storage is not None:
                proof['coreStorage'] = core_storage
            if native_guid_federation is not None:
                proof['nativeGuidFederation'] = native_guid_federation
            proof['publicSources'] = public_proof
            proof['failedPublicSources'] = failed_public
            proof['failedPublicStages'] = failed_stages
            proof['failedPublicQueries'] = failed_queries
            site_source = subprocess.check_output(['git', '-C', sandbox_site, 'rev-parse', 'HEAD'], text=True).strip()
            assert re.fullmatch(r'[a-f0-9]{40}', site_source)
            (out / 'sandbox-browser.json').write_text(json.dumps({
                'source': package['source'], 'image': image, 'website': site_source,
                'scope': 'owned runner only', 'cohort': cohort, 'checks': proof,
            }, indent=2))
            if browser.returncode:
                raise RuntimeError('Owned WEB4 sandbox public provider checks failed: ' + browser.stderr[-3000:])
        auth_checked = os.environ.get('OASIS_STARTUP_AUTHENTICATION') == 'true'
        portal_checked = False
        if starnet_root:
            api_state = json.loads(docker('inspect', api).stdout)[0]
            assert api_state['Config']['Labels']['oasis.startup.owner'] == marker
            from owned_migration_bootstrap import prepare
            if not starnet_email_proxy:
                prepare(root, api, marker, 'starnet-avatar-verification.cs')
            private_ip = api_state['NetworkSettings']['Networks'][network]['IPAddress']
            bridge = processes.enter_context(OwnedApiBridge(private_ip))
            web5_dna = starnet_web5_dna(fixture_env)
            web5_env = {key: value for key, value in fixture_env.items() if key != 'OASIS_DNA_JSON'}
            web5_env['WEB4_API_BASE_URL'] = bridge.url
            starnet_package_store = Path(processes.enter_context(tempfile.TemporaryDirectory(
                prefix='starnet-packages-', dir=os.environ['RUNNER_TEMP'])))
            web5_env['STARNET_PACKAGE_STORE'] = str(starnet_package_store)
            web5_env['STARNET_RUNTIME_RELEASE_UPLOAD_TO_CLOUD'] = 'false'
            web5_process = processes.enter_context(OwnedWeb5Process(web5_app, web5_dna, web5_env))
            browser_env = dict(os.environ, OASIS_STARTUP_API_URL=bridge.url,
                               OASIS_STARTUP_WEB5_URL=web5_process.url,
                               OASIS_STARNET_OWNED_MONGO_HOST=selected_ip,
                               OASIS_STARTUP_STARNET_LOCAL_PACKAGES='true')
            portal_source = None
            if starnet_email_proxy:
                portal_source = subprocess.check_output([
                    'git', '-C', os.environ['OASIS_STARNET_PORTAL_ROOT'], 'rev-parse', 'HEAD'
                ], text=True).strip()
                if portal_source != os.environ.get('STARNET_PORTAL_SOURCE'):
                    raise RuntimeError('The signup verification page does not match the selected OPORTAL revision.')
            browser_env.update(starnet_mint_env)
            browser_env.pop('OASIS_STARNET_PINATA_TEST_JWT', None)
            if starnet_stripe_webhook:
                try:
                    starnet_stripe_webhook.start(bridge.url, web4_fixture_env['SUBSCRIPTION_MONGODB_DATABASE'])
                    browser_env['OASIS_STARNET_STRIPE_WEBHOOK_READY'] = 'true'
                    browser_env['OASIS_STARNET_STRIPE_OWNER_IDS'] = str(starnet_stripe_webhook.owners_path)
                    stripe_webhook_setup = 'ready'
                except (RuntimeError, OSError):
                    stripe_webhook_setup = 'listener failed'
            checks = ['node', str(root / 'Scripts/TestHosts/Fixtures/starnet-checks.cjs'), starnet_root]
            results = run_starnet_checks(checks, browser_env)
            browser_passed = results['browser']['status'] == 'passed'
            push_proof = starnet_push_proxy.proof() if starnet_push_proxy else None
            email_proof = starnet_email_proxy.proof() if starnet_email_proxy else None
            if email_proof is not None and browser_passed:
                browser_passed = email_proof['connections'] > 0 and email_proof['ciphertextBytes'] > 0
            if push_proof is not None and browser_passed:
                browser_passed = push_proof['connections'] > 0 and push_proof['ciphertextBytes'] > 0
            stripe_webhook_proof = starnet_stripe_webhook.proof() if starnet_stripe_webhook else None
            if starnet_stripe_proxy and browser_passed:
                browser_passed = bool(stripe_webhook_proof and
                    stripe_webhook_proof['rejectedEvents'] == 0 and
                    stripe_webhook_proof['acceptedEvents'].get('checkout.session.completed', 0) > 0)
            smoke_passed = results['smoke']['status'] == 'passed' if 'smoke' in results else None
            starnet_source = subprocess.check_output(
                ['git', '-C', starnet_root, 'rev-parse', 'HEAD'], text=True).strip()
            (out / 'starnet-browser.json').write_text(json.dumps({
                'starnet': starnet_source, 'web4Image': image,
                'web5Source': subprocess.check_output(
                    ['git', '-C', str(root), 'rev-parse', 'HEAD'], text=True).strip(),
                'starSource': subprocess.check_output(
                    ['git', '-C', str(root / 'STAR ODK'), 'rev-parse', 'HEAD'], text=True).strip(),
                'apiCoreSource': subprocess.check_output(
                    ['git', '-C', str(root / 'OASIS Architecture/NextGenSoftware.OASIS.API.Core'), 'rev-parse', 'HEAD'], text=True).strip(),
                'onodeCoreSource': subprocess.check_output(
                    ['git', '-C', str(root / 'ONODE/NextGenSoftware.OASIS.API.ONODE.Core'), 'rev-parse', 'HEAD'], text=True).strip(),
                'isolated': True, 'billingEnabled': bool(starnet_stripe_proxy), 'mintSandbox': bool(starnet_mint_env),
                'nativeFixtureFailures': starnet_fixture_failures,
                'hederaMint': bool(hedera_qualification and browser_passed), 'pinataMint': bool(pinata_qualification and browser_passed), 'testProject': browser_env.get('OASIS_STARTUP_STARNET_PROJECT'),
                'chromiumPush': push_proof, 'resendTest': email_proof, 'portalSource': portal_source,
                'stripeWebhookSetup': stripe_webhook_setup, 'stripeWebhook': stripe_webhook_proof,
                'web5RequestsPerWindow': web5_dna['OASIS']['Security']['RateLimiting']['RequestsPerWindow'],
                'browserPassed': browser_passed, 'smokePassed': smoke_passed, 'phases': results
            }, indent=2))
            if not browser_passed or smoke_passed is False or starnet_fixture_failures:
                raise RuntimeError('STARNET qualification failed. See the dated smoke and browser reports.')
        elif portal_root:
            assert auth_checked, 'Portal Startup browser requires explicit auth qualification.'
            api_state = json.loads(docker('inspect', api).stdout)[0]
            assert api_state['Config']['Labels']['oasis.startup.owner'] == marker
            private_ip = api_state['NetworkSettings']['Networks'][network]['IPAddress']
            parsed_ip = ipaddress.ip_address(private_ip)
            assert parsed_ip.version == 4 and parsed_ip.is_private, 'Owned internal API IPv4 required.'
            bridge=processes.enter_context(OwnedApiBridge(private_ip))
            browser_env=dict(os.environ, OASIS_STARTUP_API_URL=bridge.url, OASIS_STARTUP_POPUP_GROUP=popup_group)
            if isolated_catalogue:
                browser_env['OASIS_STARTUP_ISOLATED_CATALOGUE']='true'
            if web6_digest:
                web6 = marker + '_web6'
                assert absent('container', web6)
                web6_image = 'ghcr.io/nextgensoftwareuk/oasis-web6-places-ci@' + web6_digest
                docker('pull', web6_image, timeout=180)
                web6_env = {
                    'OASIS_DNA_JSON': fixture_env['OASIS_DNA_JSON'], 'PORT': '8081',
                    'ASPNETCORE_ENVIRONMENT': 'Production', 'ASPNETCORE_FORWARDEDHEADERS_ENABLED': 'true',
                    'WEB4_API_BASE_URL': 'http://127.0.0.1:8080', 'SUBSCRIPTION_USAGE_ENABLED': 'true',
                    'SUBSCRIPTION_SERVICE_KEY_WEB6': fixture_env['SUBSCRIPTION_SERVICE_KEY_WEB6'],
                    'SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING': mongo_uri,
                    'SUBSCRIPTION_OUTBOX_DATABASE': marker+'_web6_outbox'
                }
                web6_temp = processes.enter_context(tempfile.TemporaryDirectory(prefix='oasis-web6-',dir=os.environ['RUNNER_TEMP']))
                web6_envfile = Path(web6_temp)/'web6-environment'
                web6_envfile.write_text(''.join(k+'='+v+'\n' for k,v in web6_env.items()))
                web6_envfile.chmod(0o600)
                docker('create', '--name', web6, '--label', 'oasis.startup.owner='+marker,
                    '--network', 'container:'+api, '--env-file', str(web6_envfile), web6_image, timeout=45)
                created.append(('container',web6))
                docker('start',web6)
                mcp_bridge = processes.enter_context(OwnedApiBridge(private_ip, port=8081))
                ready = 'fetch("http://127.0.0.1:8081/v1/health",{signal:AbortSignal.timeout(4000),headers:{"X-Forwarded-Proto":"https"}}).then(r=>process.exit(r.ok?0:1)).catch(()=>process.exit(1))'
                deadline = time.monotonic()+90
                while docker('exec',web6,'node','-e',ready,check=False,timeout=8).returncode != 0:
                    running = docker('inspect','--format','{{.State.Running}}',web6).stdout.strip()
                    if running != 'true' or time.monotonic()>deadline:
                        raise RuntimeError('Owned WEB6 MCP readiness failed.')
                    time.sleep(2)
                if places_mcp:
                    browser_env['OASIS_STARTUP_PLACES_MCP_URL'] = mcp_bridge.url + '/mcp'
                else:
                    browser_env['OASIS_STARTUP_WEB6_URL'] = mcp_bridge.url
            if places_graphql:
                browser_env['OASIS_STARTUP_PLACES_GRAPHQL']='true'
            if places_graphql_billing:
                browser_env['OASIS_STARTUP_PLACES_GRAPHQL_BILLING']='true'
            if popup_group == 'map-search' or places_graphql:
                browser_env['OASIS_STARTUP_MAP_GRPC_URL']='http://'+private_ip+':5002'
            if web5_app:
                mongo_state=json.loads(docker('inspect', mongo).stdout)[0]
                assert mongo_state['Config']['Labels']['oasis.startup.owner']==marker
                mongo_ip=mongo_state['NetworkSettings']['Networks'][network]['IPAddress']
                assert ipaddress.ip_address(mongo_ip).version==4 and ipaddress.ip_address(mongo_ip).is_private
                direct_mongo='mongodb://'+mongo_ip+':27017/?replicaSet=rs0&directConnection=true'
                web5_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                web5_dna['OASIS']['StorageProviders']['MongoDBOASIS']['ConnectionString']=direct_mongo
                web5_environment=dict(fixture_env, WEB4_API_BASE_URL=bridge.url,
                    SUBSCRIPTION_MONGODB_CONNECTION_STRING=direct_mongo,
                    SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING=direct_mongo,
                    SUBSCRIPTION_OUTBOX_DATABASE=marker+'_web5_outbox')
                web5_admission=json.loads(web5_environment['PREPARED_STORAGE_ADMISSION_JSON'])
                web5_admission['authoritativeProvider']='MongoDBOASIS'
                if popup_group in ('web5-celestial','web5-diff','web5-records','web5-games-controls','map-geo'):
                    catalogue=web5_admission['routes'][0]['policy']['pricingCatalogueVersion']
                    web5_admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadHolonsByMetaData','LoadHolonsByMetaDataPairs')]
                if popup_group in ('web5-celestial', 'web5-depth', 'web5-diff', 'web5-records', 'web5-games-controls', 'map-geo'):
                    web5_admission['storageTariffs'].append({'provider':'MongoDBOASIS','operation':'LoadAvatar','costUsd':0,'catalogueVersion':web5_admission['routes'][0]['policy']['pricingCatalogueVersion']})
                web5_environment['PREPARED_STORAGE_ADMISSION_JSON']=json.dumps(web5_admission,separators=(',', ':'))
                if popup_group == 'web5-errors':
                    web5_environment['OASIS__UseTestDataWhenLiveDataNotAvailable']='true'
                web5_environment.pop('OASIS_DNA_JSON', None)
                web5_process=processes.enter_context(OwnedWeb5Process(web5_app, web5_dna, web5_environment))
                browser_env['OASIS_STARTUP_WEB5_URL']=web5_process.url
            browser = run_owned_browser(['node', str(root / 'Scripts/TestHosts/Fixtures/portal-startup-browser.cjs')], browser_env)
            billing_proof = {
                'subscription-order-labels': 'Orders distinguished open and credited native invoices.',
                'subscription-usage-opt-out': 'saved overage opt-out persisted on isolated WEB4 while the pricing request failed.',
                'subscription-statement-links': 'Usage kept both real statements visible and exposed only the valid invoice link.',
            }.get(popup_group)
            if billing_proof and browser.returncode == 0:
                assert 'PORTAL_STARTUP_BROWSER_PROOF: ' + billing_proof in browser.stdout.splitlines()

            if admin_catalogue and browser.returncode == 0:
                assert 'OPORTAL_CATALOGUE_PUBLISH_AND_ACTIVATE: exact reason submitted and active version independently read back.' in browser.stdout.splitlines()
            if popup_group == 'web5-games-controls' and browser.returncode == 0:
                assert 'OPORTAL_OUR_WORLD_MENUS: both shipping menu links rendered the persisted WEB5 game.' in browser.stdout.splitlines()

            if popup_group == 'map-purpose' and browser.returncode == 0:
                purpose_proof=re.search(r'PORTAL_STARTUP_MAP_PURPOSE_CONTRACT:(\{[^\n]*\})',browser.stdout)
                assert purpose_proof, 'Actual SDK purpose acknowledgement required.'
                proof=json.loads(purpose_proof.group(1))
                assert set(proof)=={'actualSdk','jsonStringBody','savedAcknowledgement','persistedPurpose','identityMatched','visitWrites'}
                assert all(proof[key] is True for key in ('actualSdk','jsonStringBody','savedAcknowledgement','persistedPurpose','identityMatched')) and proof['visitWrites']==1
                (out/'map-purpose-contract.json').write_text(json.dumps({'source':package['source'],'image':image,'portal':subprocess.check_output(['git','-C',portal_root,'rev-parse','HEAD'],text=True).strip(),'done':1,'total':1,'checks':proof,'hosted':False},indent=2))
                print('PORTAL_STARTUP_MAP_PURPOSE_CONTRACT:'+json.dumps(proof,separators=(',',':')),flush=True)
            search_proof=re.search(r'PORTAL_STARTUP_MAP_SEARCH_CONTRACTS:(\{[^\n]*\})',browser.stdout)
            if popup_group == 'map-search' and browser.returncode == 0:
                assert search_proof, 'Real map search transport acknowledgements required.'
                proof=json.loads(search_proof.group(1))
                assert set(proof)=={'rest','grpc','graphql'}
                for name in ('rest','grpc','graphql'):
                    assert proof[name]['positiveCount']==1 and proof[name]['noMatchCount']==0 and proof[name]['identityMatched'] is True
                assert proof['grpc']['actualClient']=='Grpc.Net.Client' and proof['grpc']['actualSourceProto'] is True
                (out/'map-search-contracts.json').write_text(json.dumps({'source':package['source'],'image':image,'portal':subprocess.check_output(['git','-C',portal_root,'rev-parse','HEAD'],text=True).strip(),'done':3,'total':3,'transports':proof,'hosted':False,'mcp':False},indent=2))
                print('PORTAL_STARTUP_MAP_SEARCH_CONTRACTS:'+json.dumps(proof,separators=(',',':')),flush=True)
            popup_proof=re.search(r'PORTAL_STARTUP_POPUP_OUTCOMES:(\[[^\n]*\])', browser.stdout)
            if popup_proof:
                outcomes=json.loads(popup_proof.group(1))
                assert isinstance(outcomes,list) and 1 <= len(outcomes) <= 3
                for item in outcomes:
                    assert set(item) <= {'name','passed','stage','closePassed'}
                    assert item['name'] in ('ActivityPopulated','ProviderActivityPopulated','CelestialPopulated','GamesControls','Signup','EggQuests','CompetitionPopulated','EggsPopulated','ProviderHealth','WalletDashboard','HolonBrowserPopulated','RecordSearch','WalletCreate','ClanLeave','ClanMembership','MapVisit','MapRenderer','MapGeo','MapPlaces','ONET','HolonDiff','CatalogueErrors','Migration','OappMap','Launcher','NFT','Data','DataWrite','DataSearch','DataExport','FilesWrite','MapRoute','Messaging','MessagingRead','MessagingRealtime','Chat','AdminRenewal','AdminCatalogueEditor','AdminPlanGrant','AdminAppAccount','DirectoryMessage','Clan','HyperDrive','HyperDriveRefresh','SocialGraph','ActivityFeed','AccountRecovery') and isinstance(item['passed'],bool)
                    assert isinstance(item['closePassed'],bool)
                    assert re.fullmatch(r'[A-Za-z0-9 /-]{1,80}',item['stage'])
                portal_source=subprocess.check_output(['git','-C',portal_root,'rev-parse','HEAD'],text=True).strip()
                assert re.fullmatch(r'[a-f0-9]{40}',portal_source)
                (out/'portal-popup-outcomes.json').write_text(json.dumps({'source':package['source'],'image':image,'web5Source':subprocess.check_output(['git','rev-parse','HEAD'],cwd=root,text=True).strip() if web5_process else None,'portal':portal_source,'group':popup_group,'outcomes':outcomes},indent=2))
                print('PORTAL_STARTUP_POPUP_OUTCOMES:'+json.dumps(outcomes,separators=(',',':')),flush=True)
            if browser.returncode:
                failures=[]
                for match in re.finditer(r'PORTAL_STARTUP_POPUP_FAILURE:(\{[^\n]*\})',browser.stderr):
                    failure=json.loads(match.group(1))
                    assert set(failure)=={'name','stage','errorType','sourceLine'}
                    assert re.fullmatch(r'[A-Za-z]{1,40}',failure['name'])
                    assert re.fullmatch(r'[A-Za-z0-9 /-]{1,80}',failure['stage'])
                    assert failure['errorType'] in ('AssertionError','TimeoutError','TypeError','Error')
                    assert isinstance(failure['sourceLine'],int) and 0<=failure['sourceLine']<=20000
                    failures.append(failure)
                assert len(failures)<=3
                if failures:
                    (out/'portal-popup-failures.json').write_text(json.dumps(failures,indent=2))
                    print('PORTAL_STARTUP_POPUP_FAILURES:'+json.dumps(failures,separators=(',',':')),flush=True)
                native_egg=re.search(r'PORTAL_STARTUP_EGGS_NATIVE_FAILURE:(\{[^\n]*\})',browser.stderr)
                if native_egg:
                    detail=json.loads(native_egg.group(1))
                    assert set(detail)=={'phase'} and re.fullmatch(r'[A-Z_]{1,80}',detail['phase'])
                    print('PORTAL_STARTUP_EGGS_NATIVE_FAILURE:'+json.dumps(detail),flush=True)
                facts = re.search(r'PORTAL_STARTUP_HTTP_FACTS:(\[[^\n]*\])', browser.stderr)
                if facts:
                    selected = json.loads(facts.group(1))
                    assert isinstance(selected, list) and len(selected) <= 64
                    assert all(set(item) <= {'path','status','isError','errorCode','json','routingMessage','resultShape','resultCount','routeShape','routePage','oappShape','migrationShape','catalogueFailure','upstreamStatus'} for item in selected)
                    for item in selected:
                        if 'catalogueFailure' in item or 'upstreamStatus' in item:
                            assert item['path']=='/api/places/nearby'
                            assert item.get('catalogueFailure') in (None,'upstream-http','incomplete-query','timeout-or-cancellation','unclassified')
                            if 'upstreamStatus' in item:
                                assert type(item['upstreamStatus']) is int and 400 <= item['upstreamStatus'] <= 599
                    for item in selected:
                        if 'migrationShape' in item:
                            shape=item['migrationShape']
                            assert set(shape)=={'provider','rootPresent','childPresent','childCount'}
                            assert shape['provider'] in ('MongoDBOASIS','SQLLiteDBOASIS')
                            assert isinstance(shape['rootPresent'],bool) and isinstance(shape['childPresent'],bool)
                            assert isinstance(shape['childCount'],int) and shape['childCount']>=0
                        if 'oappShape' in item:
                            shape=item['oappShape']
                            assert set(shape)=={'loadChildren','rootPresent','childrenArray','childPresent','childCount'}
                            assert all(isinstance(shape[key],bool) for key in ('loadChildren','rootPresent','childrenArray','childPresent'))
                            assert isinstance(shape['childCount'],int) and shape['childCount']>=0
                        if 'routePage' in item:
                            assert set(item['routePage']) <= {'items','nextOffsetPresent','nextOffsetNull','nextOffsetInteger'}
                            assert all(isinstance(value,bool) for value in item['routePage'].values())
                        if 'routeShape' in item:
                            shape=item['routeShape']
                            assert set(shape) <= {'header','geometry','authority','revisions','headerIdMatches','headerPayload','geometryPayload','summaryPascal','summaryCamel','latitudePascal','latitudeCamel'}
                            for key,value in shape.items():
                                if key in ('headerPayload','geometryPayload'):
                                    assert value in ('undefined','string','object')
                                elif key == 'revisions':
                                    assert isinstance(value,int) and 0 <= value <= 2
                                else:
                                    assert isinstance(value,bool)
                    print('PORTAL_STARTUP_HTTP_FACTS:' + json.dumps(selected, separators=(',', ':')), flush=True)
                admission_failure=re.search(r'PORTAL_STARTUP_ADMISSION_FAILURE:(\{[^\n]*\})',browser.stderr)
                if admission_failure:
                    failure=json.loads(admission_failure.group(1))
                    assert set(failure)=={'stage','path','errorType','sourceLine'}
                    assert re.fullmatch(r'[A-Za-z0-9 /-]{1,80}',failure['stage'])
                    assert isinstance(failure['path'],str) and len(failure['path'])<=200 and failure['path'].startswith('/api/') and '?' not in failure['path']
                    assert failure['errorType'] in ('AssertionError','TypeError','Error') and isinstance(failure['sourceLine'],int)
                    print('PORTAL_STARTUP_ADMISSION_FAILURE:'+json.dumps(failure,separators=(',',':')),flush=True)
                renderer_failure=re.search(r'PORTAL_STARTUP_RENDERER_FAILURE:(\{[^\n]*\})',browser.stderr)
                if renderer_failure:
                    failure=json.loads(renderer_failure.group(1))
                    assert set(failure)=={'stage','errorType','sourceLine','message','rendererStatus','mapPresent','glContext','blockedAssetCount'}
                    assert re.fullmatch(r'[A-Za-z0-9 /-]{1,80}',failure['stage'])
                    assert failure['errorType'] in ('AssertionError','TimeoutError','TypeError','Error')
                    assert isinstance(failure['sourceLine'],int) and isinstance(failure['blockedAssetCount'],int)
                    assert isinstance(failure['mapPresent'],bool) and isinstance(failure['glContext'],bool)
                    for key in ('message','rendererStatus'):
                        assert isinstance(failure[key],str) and len(failure[key])<=320 and '\n' not in failure[key]
                    print('PORTAL_STARTUP_RENDERER_FAILURE:'+json.dumps(failure,separators=(',',':')),flush=True)
                clan_failure=re.search(r'PORTAL_STARTUP_CLAN_FAILURE:(\{[^\n]*\})',browser.stderr)
                if clan_failure:
                    failure=json.loads(clan_failure.group(1))
                    assert set(failure)<= {'errorType','sourceLine','status','nameLength','buttonDisabled','activeTab','unavailable','operation','formOwner','formValid','invalidFields','bound','hit'}
                    assert isinstance(failure.get('status',''),str) and len(failure.get('status',''))<=320
                    print('PORTAL_STARTUP_CLAN_FAILURE:'+json.dumps(failure,separators=(',',':')),flush=True)
                safe_stage = re.search(r'PORTAL_STARTUP_BROWSER_FAILURE stage=([^;\n]+)', browser.stderr)
                raise RuntimeError('Owned portal Startup browser failed at ' + (safe_stage.group(1) if safe_stage else 'unreported stage'))
            assert 'PORTAL_STARTUP_BROWSER_PROOF:' in browser.stdout
            if popup_group == 'startup-timing':
                match = re.search(r'PORTAL_STARTUP_TIMINGS:(\{[^\n]*\})', browser.stdout)
                assert match, 'Startup phase timings missing.'
                timings = json.loads(match.group(1))
                assert set(timings) == {'documentReadyMs','submitToAuthResponseMs','authResponseToDashboardMs','sameOriginScriptRequests'}
                assert all(type(value) is int and value >= 0 for value in timings.values())
                assert timings['sameOriginScriptRequests'] > 0
                (out/'portal-startup-timings.json').write_text(json.dumps(timings,indent=2))
                print('PORTAL_STARTUP_TIMINGS:'+json.dumps(timings,separators=(',',':')),flush=True)
            if places_graphql_billing:
                assert 'GraphQL catalogue POST and mixed storage settlement.' in browser.stdout
                ids = re.search(r'PORTAL_STARTUP_GRAPHQL_BILLING_IDS:(\[[^\n]+\])', browser.stdout)
                assert ids, 'GraphQL billing operation IDs missing.'
                operations = json.loads(ids.group(1))
                assert len(operations)==3 and len(set(operations))==3
                assert all(re.fullmatch(r'[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}',item) for item in operations)
                outbox = json.dumps(marker+'_outbox')
                operation_ids = json.dumps(operations)
                ledger_check = f"""
const records = db.getSiblingDB({outbox}).subscription_usage_outbox_v1;
const facts = {operation_ids}.map(id => {{
    const row = records.findOne({{_id:id}}, {{State:1, ObservedOutcome:1, Policy:1, ProviderAttempts:1}});
    return {{settled:row?.State==='settled' && row?.ObservedOutcome==='succeeded',
             measured:row?.Policy?.RequiresProviderMeasurement===true,
             attempts:row?.ProviderAttempts?.length ?? -1}};
}});
print(JSON.stringify(facts));
"""
                facts = json.loads(docker('exec',mongo,'mongosh','--quiet','--eval',ledger_check,timeout=10).stdout)
                assert all(row['settled'] for row in facts), 'GraphQL outbox did not confirm successful settlements.'
                assert [row['measured'] for row in facts]==[False,True,True], 'Unexpected GraphQL storage admission.'
                assert facts[0]['attempts']==0 and min(row['attempts'] for row in facts[1:])>0, 'Unexpected physical attempt evidence.'
                (out/'graphql-billing.json').write_text(json.dumps(dict(zip(('catalogue','observe','mixed'),facts)),indent=2))
            if places_mcp:
                assert 'shipping WEB6 MCP Places calls and independent WEB4 REST readback.' in browser.stdout
            scenario = 'WEB5 Games/OAPPs' if web5_process else (popup_group if popup_group != 'none' else ('Files/Wallet/Karma' if popup_breadth else 'dashboard/subscriptions/refresh'))
            print('PORTAL_STARTUP_BROWSER_PROOF: actual page sign-in/' + scenario + ' passed through isolated shipping Startup.', flush=True)
            portal_checked = True
        elif auth_checked:
            auth_script = root / 'Scripts/TestHosts/Fixtures/startup-authentication.cjs'
            docker('exec', api, 'node', '-e', auth_script.read_text(encoding='utf-8'), timeout=120)
            print('STARTUP_AUTH_PROOF: shipping registration/verification/password/session/subscription journey passed; owned Mongo only.', flush=True)
        processes.close()
        if catalogue_proxy:
            proof=catalogue_proxy.proof()
            assert 1<=proof['connections']<=proof['maximumConnections'] and 0<proof['ciphertextBytes']<=proof['maximumCiphertextBytes']
            assert proof['failures']==0 and proof['deniedConnections']==0 and proof['proxyStopped'] and proof['activeTunnels']==0
        if starnet_push_proxy:
            proof = starnet_push_proxy.proof()
            assert proof['proxyStopped'] and proof['activeTunnels'] == 0
        if starnet_email_proxy:
            proof = starnet_email_proxy.proof()
            assert proof['proxyStopped'] and proof['activeTunnels'] == 0
        if starnet_stripe_proxy:
            proof = starnet_stripe_proxy.proof()
            assert proof['proxyStopped'] and proof['activeTunnels'] == 0
            assert 0 < proof['connections'] <= proof['maximumConnections'] and 0 < proof['ciphertextBytes'] <= proof['maximumCiphertextBytes']
        if starnet_pinata_proxy:
            proof = starnet_pinata_proxy.proof()
            assert proof['proxyStopped'] and proof['activeTunnels'] == 0 and proof['connections'] > 0
            assert starnet_pinata_session.proof()['bothMetadataTypes'] and starnet_pinata_session.remaining == 0 and starnet_pinata_session.unverified == 0
        if web5_process and web5_process.graceful_exit!=0:
            raise RuntimeError('Owned WEB5 did not exit gracefully.')
        native="const x=require('/app/host-sandbox-openvino.cjs');x.verifyNative(require('/app/openvino-model-server-pins.json'),AbortSignal.timeout(10000)).then(()=>console.log('native-metadata-verified')).catch(e=>{console.error(e);process.exit(1)})"
        if o.profile == 'full' and not starnet_root:
            docker('exec',api,'node','-e',native,timeout=20)
        docker('stop','--time','20',api,timeout=30)
        state=json.loads(docker('inspect',api).stdout)[0];assert state['State']['ExitCode']==0 and not state['State']['OOMKilled']
        (out/'acknowledged.json').write_text(json.dumps({'source':package['source'],'image':image,'apiHealth':True,'dockerHealthVerified':o.profile in ('full', 'maplibre'),'nativeMetadata':o.profile == 'full' and not starnet_root,'gracefulExit':0,'authentication':auth_checked,'portalBrowser':portal_checked,'portalWeb5Browser':portal_checked and bool(web5_process),'portalPopupBreadth':portal_checked and (popup_breadth or popup_group != 'none'),'portalPopupGroup':('map-places-mcp' if places_mcp else None if starnet_root else popup_group),'web6ImageDigest':web6_digest if places_mcp else None,'web5GracefulExit':web5_process.graceful_exit if web5_process else None,'internalNetwork':True,'liveDeployment':False,'cqlAcceptance':False},indent=2))
    finally:
        shutdown_error=None
        try:
            processes.close()
        except Exception as cause:
            shutdown_error=type(cause).__name__
        if catalogue_proxy:
            (out/'catalogue-proxy.json').write_text(json.dumps(catalogue_proxy.proof(),indent=2))
        if starnet_push_proxy:
            (out/'starnet-push-relay.json').write_text(json.dumps(starnet_push_proxy.proof(), indent=2))
        if starnet_email_proxy:
            (out/'starnet-resend-relay.json').write_text(json.dumps(starnet_email_proxy.proof(), indent=2))
        if starnet_stripe_proxy:
            (out/'starnet-stripe-relay.json').write_text(json.dumps(starnet_stripe_proxy.proof(), indent=2))
        if starnet_stripe_webhook:
            stripe_final = starnet_stripe_webhook.proof()
            (out/'starnet-stripe-webhook.json').write_text(json.dumps(stripe_final, indent=2))
            if not stripe_final['stopped'] or stripe_final['rejectedEvents']:
                shutdown_error = shutdown_error or 'Stripe Sandbox listener did not close cleanly or WEB4 rejected an owned event'
        if starnet_pinata_session:
            pinata_proof = starnet_pinata_session.proof()
            (out/'starnet-pinata-cleanup.json').write_text(json.dumps(pinata_proof, indent=2))
            browser_receipt = out/'starnet-browser.json'
            if browser_receipt.exists():
                evidence = json.loads(browser_receipt.read_text())
                evidence['pinataCleanup'] = pinata_proof
                browser_receipt.write_text(json.dumps(evidence, indent=2))
        if starnet_pinata_proxy:
            (out/'starnet-pinata-relay.json').write_text(json.dumps(starnet_pinata_proxy.proof(), indent=2))
        if ('container',api) in created:
            observed=json.loads(docker('inspect',api).stdout)[0]
            assert observed['Config']['Labels']['oasis.startup.owner']==marker
            (out/'process-state.json').write_text(json.dumps(observed['State'],indent=2))
            logs=docker('logs','--tail','250',api,check=False)
            log=logs.stdout+'\n'+logs.stderr
            # Never retain configuration or generated signing material in diagnostic output.
            safe = [line for line in log.splitlines() if not re.search(r'(?i)secret|password|token|key|connectionstring|[{}]',line)]
            (out/'process.log').write_text('\n'.join(safe)[-32768:])
        for kind,name in reversed(created):
            state=json.loads(docker(kind,'inspect',name).stdout)[0]
            labels=state['Config']['Labels'] if kind in ('container', 'image') else state['Labels'];assert labels['oasis.startup.owner']==marker
            if kind=='container':
                if state['State']['Running']: docker('stop','--time','20',name,timeout=30)
                volumes=[mount['Name'] for mount in state.get('Mounts',[]) if mount['Type']=='volume']
                docker('rm','--volumes',name)
                for volume in volumes:
                    if ('volume', volume) not in created:
                        assert absent('volume',volume), 'Owned anonymous database volume remains.'
            else: docker(kind,'rm',name)
            assert absent(kind,name)
        if fixture_workspace is not None:
            fixture_workspace.cleanup()
        cleanup = {'ownedContainersAbsent':True,'ownedNetworkAbsent':True,'ephemeralDatabaseVolumesRemoved':True,'web5ProcessStopped':web5_process is None or web5_process.process.poll() is not None,'web5DnaAbsent':web5_process is None or not web5_process.dna_path.exists()}
        if starnet_package_store is not None:
            cleanup['starnetPackageStoreAbsent'] = not starnet_package_store.exists()
        if hedera_qualification:
            cleanup['hederaLocalNodeAbsent'] = bool(starnet_hedera and starnet_hedera.cleaned)
        (out/'cleanup.json').write_text(json.dumps(cleanup))
        if hedera_qualification or pinata_qualification or starnet_push_proxy or starnet_email_proxy:
            browser_receipt = out/'starnet-browser.json'
            if browser_receipt.exists():
                evidence = json.loads(browser_receipt.read_text())
                if hedera_qualification:
                    evidence['hederaCleanup'] = cleanup.get('hederaLocalNodeAbsent', False)
                    browser_receipt.write_text(json.dumps(evidence, indent=2))
                public_fields = ('starnet', 'web4Image', 'web5Source', 'starSource', 'onodeCoreSource', 'apiCoreSource', 'isolated',
                                 'browserPassed', 'testProject', 'portalSource', 'hederaMint', 'hederaCleanup', 'pinataMint', 'pinataCleanup')
                public = {key: evidence[key] for key in public_fields if key in evidence}
                for key, relay in (('chromiumPush', starnet_push_proxy), ('resendTest', starnet_email_proxy)):
                    if relay:
                        from owned_starnet_mint import public_relay_receipt
                        public[key] = public_relay_receipt(relay.proof())
                if not shutdown_error:
                    print('STARNET_NATIVE_QUALIFICATION ' + json.dumps(public), flush=True)
        if starnet_package_store is not None and not cleanup['starnetPackageStoreAbsent']:
            raise RuntimeError('The isolated STARNET package store was not removed.')
        if shutdown_error:
            raise RuntimeError('Owned process cleanup failed ('+shutdown_error+').')

if __name__=='__main__':main()
