"""Start a private Ethereum test chain for the owned STARNET runner."""

from base64 import b64encode
import ipaddress
import json
import os
from pathlib import Path
import re
import shutil
import secrets
import subprocess
import time
from urllib.error import URLError
from urllib.request import ProxyHandler, Request, build_opener

from owned_web5_startup import OwnedApiBridge


NODE_IMAGE = 'node:22-bookworm@sha256:01b8b70140312dbece7b4b0a802eee55558165fbc2086ca3fd4dce66a5401c38'
RPC_PORT = 8081
TEST_CHAIN_ID = 1337


def public_relay_receipt(proof):
    """Allow only aggregate counters from a stopped, owned test relay into CI logs."""
    if proof.get('proxyStopped') is not True:
        raise RuntimeError('STARNET test relay did not stop.')
    counters = {key: proof.get(key) for key in ('connections', 'ciphertextBytes')}
    if any(type(value) is not int or value < 0 for value in counters.values()):
        raise RuntimeError('Invalid STARNET relay counters.')
    return dict(counters, proxyStopped=True)


class NativeStartupError(RuntimeError):
    def __init__(self, output):
        super().__init__('Native validator startup failed.')
        self.reason = _startup_reason(output.lower())


def native_failure_code(error, fixture):
    """Return only a fixture line and an allowlisted cause. Container errors can contain credentials."""
    line = 0
    frame = error.__traceback__
    while frame:
        if frame.tb_frame.f_code.co_filename == fixture.__code__.co_filename:
            line = frame.tb_lineno
        frame = frame.tb_next
    if isinstance(error, NativeStartupError):
        reason = error.reason
    elif isinstance(error, (TimeoutError, subprocess.TimeoutExpired)):
        reason = 'timeout'
    elif isinstance(error, FileNotFoundError):
        reason = 'missing-file'
    elif isinstance(error, PermissionError):
        reason = 'permission'
    else:
        reason = _startup_reason(str(error).lower())
    return f'line {line}, {reason}'


def validator_failure(docker, name, stage):
    # Inspect only the owned validator. Never emit raw provider logs or environment.
    state = json.loads(docker('inspect', '--format', '{{json .State}}', name).stdout)
    if state.get('OOMKilled'):
        return NativeStartupError('out of memory')
    logs = docker('logs', '--tail', '200', name, check=False)
    output = logs.stderr + '\n' + logs.stdout
    # Agave prints its final startup failure on stdout. Prefer that line over
    # unrelated warnings in the log tail, retaining only fixed categories.
    terminal = next((line for line in reversed(output.splitlines())
                     if line.startswith('Error: failed to start validator:')), None)
    # Agave probes io_uring and falls back when the kernel blocks it.
    # Keep a real failure (including EPERM) on any other line.
    lines = [line for line in output.splitlines() if 'io_uring NOT supported:' not in line]
    panic = next((i for i in reversed(range(len(lines))) if 'panicked at ' in lines[i]), None)
    detail = lines if panic is None else lines[panic:panic + 2]
    failure = NativeStartupError(terminal or '\n'.join(detail))
    if failure.reason != 'startup':
        return failure
    # The v4.3 test-validator installs a panic hook that exits with code 1.
    # Keep only a known subsystem. Never copy thread names, paths or panic text.
    if panic is not None and not terminal:
        source = lines[panic].split('panicked at ', 1)[1]
        components = ('test-validator', 'ledger', 'accounts-db', 'runtime', 'core',
                      'net-utils', 'gossip', 'rpc', 'streamer', 'votor', 'validator')
        location = re.search(
            r'(?:^|/)(?:solana-)?accounts-db(?:-[0-9.]+)?/src/(?:[a-z_]+/)*([a-z_]+)\.rs:([1-9][0-9]{0,4}):[0-9]+:',
            source)
        if location and location[1] in _ACCOUNT_MODULES:
            return NativeStartupError('starnet_agave_module=' + location[1] + '-' + location[2])
        for frame in lines[panic + 1:panic + 36]:
            module = re.search(r'\bsolana_accounts_db::([a-z_]+)::', frame)
            if module and module[1] in _ACCOUNT_MODULES:
                return NativeStartupError('starnet_agave_module=' + module[1])
        for component in components:
            crate = r'(?:solana-|agave-)?' + re.escape(component) + r'(?:-[0-9.]+)?'
            if re.search(r'(?:^|/)' + crate + r'/src/', source) and not re.search(r'(?:^|/)library/', source):
                return NativeStartupError('starnet_validator_stage=panic-' + component)
        # A standard-library unwrap can hide the calling Agave subsystem.
        for frame in lines[panic + 1:panic + 36]:
            match = re.search(r'\b(?:agave|solana)_([a-z_]+)::', frame)
            if match and match[1].replace('_', '-') in components:
                return NativeStartupError('starnet_validator_stage=panic-' + match[1].replace('_', '-'))
        return NativeStartupError('starnet_validator_stage=panic')
    if terminal:
        return NativeStartupError('starnet_validator_stage=init')
    if not state.get('Running'):
        # Only report an actual process status, never arbitrary state text.
        code = state.get('ExitCode')
        stage = f'exit-{code}' if type(code) is int and 0 <= code <= 255 else 'exited'
    return NativeStartupError('starnet_validator_stage=' + stage)


# Pinned Agave 825efd18. Allow source coordinates only for known modules.
_ACCOUNT_MODULES = {
    'accounts_db': 'accounts-db', 'accounts_index': 'accounts-index', 'accounts': 'accounts',
    'account_storage': 'account-storage', 'account_storage_reader': 'storage-reader',
    'accounts_index_storage': 'index-storage', 'accounts_cache': 'accounts-cache',
    'read_only_accounts_cache': 'read-cache', 'append_vec': 'append-vec',
    'accounts_file': 'accounts-file', 'bucket_map_holder': 'bucket-map', 'utils': 'utils',
    'accounts_hash': 'accounts-hash', 'accounts_scan': 'accounts-scan', 'pubkey_bins': 'pubkey-bins',
    'account_storage_entry': 'storage-entry', 'in_mem_accounts_index': 'in-memory-index',
}


def _startup_reason(message):
    location = re.fullmatch(r'starnet_agave_module=([a-z_]+)(?:-([1-9][0-9]{0,4}))?', message)
    if location and location[1] in _ACCOUNT_MODULES:
        return 'validator-' + _ACCOUNT_MODULES[location[1]] + ('-' + location[2] if location[2] else '')
    stage = re.fullmatch(r'starnet_validator_stage=(exited|exit-[0-9]{1,3}|rpc|finality|genesis|confirmed-block|stalled|init|panic(?:-(?:test-validator|ledger|accounts-db|runtime|core|net-utils|gossip|rpc|streamer|votor|validator))?)', message)
    if stage:
        return 'validator-' + stage.group(1)
    arweave = re.search(r'starnet_arweave_stage=(environment|dependencies|listener|network|wallet|funding|bridge|handoff)\s*$', message)
    if arweave:
        return 'arweave-' + arweave.group(1)
    stage = re.search(r'starnet_tron_stage=(genesis|accounts|funding(?:-receipt)?|compile|(?:nft|storage)-(?:deploy|receipt|authority)|save)\s*$', message)
    if stage:
        return 'tron-' + stage.group(1)
    for pattern, label in (
        ('operation not permitted', 'operation-denied'), ('os error 13', 'permission'),
        ('resource temporarily unavailable', 'resource-limit'), ('failed to set rlimit', 'resource-limit'),
        ('program file does not exist:', 'program-missing'), ('failed to parse --bind-address', 'bind-address'),
        ('invalid program_id', 'program-id'), ('failed to parse --dynamic-port-range', 'port-range'),
        ('failed to spawn thread', 'thread-limit'), ('failed to create thread', 'thread-limit'),
        ('elf error:', 'program-binary'), ('invalid port range', 'port-range'),
        ('failed to bind', 'socket-bind'), ('failed to open genesis', 'genesis-open'),
        ('failed to create ledger at', 'ledger-create'), ('blockstore error:', 'blockstore'),
        ('no space left', 'disk-full'), ('glibc_', 'runtime-library'),
        ('unspecifiedipaddr', 'invalid-advertised-address'),
        ('threadpoolbuilderror', 'validator-thread-pool'),
        ('index out of bounds', 'validator-index'),
        ('address already in use', 'port-conflict'), ('could not resolve host', 'dns'),
        ('curl:', 'download'), ('checksum did not match', 'checksum'),
        ('npm error', 'npm'), ('manifest unknown', 'image-missing'),
        ('toomanyrequests', 'registry-limit'), ('permission denied', 'permission'),
        ('out of memory', 'memory'), ('cannot allocate memory', 'memory'),
        ('compiled move modules are stale', 'stale-move-modules'),
        ('requestsuifromfaucet', 'sui-funding'),
        ('cannot find package', 'missing-dependency'),
        ('unknown argument', 'unsupported-argument'), ('unexpected argument', 'unsupported-argument'),
        ('too many open files', 'file-descriptors'),
    ):
        if pattern in message:
            return label
    return 'startup'


def start_owned_starnet_mint(docker, network, marker, created, directory, root, processes, environment, api_image, enable_ipfs=True):
    if os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'oasis_startup_\d+_\d+', marker):
        raise RuntimeError('The STARNET mint fixture runs only in its owned GitHub Actions job.')
    network_state = json.loads(docker('network', 'inspect', network).stdout)[0]
    if not network_state['Internal'] or network_state['Labels'].get('oasis.startup.owner') != marker:
        raise RuntimeError('The STARNET mint fixture requires its private runner network.')

    work = Path(directory) / 'starnet-mint'
    work.mkdir(mode=0o700)
    runtime = root / 'Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS'
    for source in ('package.json', 'package-lock.json', 'hardhat.config.cjs'):
        shutil.copyfile(runtime / source, work / source)
    shutil.copytree(runtime / 'Contracts', work / 'Contracts')
    shutil.copyfile(root / 'Scripts/TestHosts/Fixtures/StarnetMint/start.cjs', work / 'start.cjs')

    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=lumen-gpt']
    mount = ['--mount', f'type=bind,src={work},dst=/owned', '--workdir', '/owned',
             '--user', f'{os.getuid()}:{os.getgid()}']
    installer = marker + '_starnet_mint_npm'
    docker('create', '--name', installer, *labels, '--network', 'bridge', *mount,
           '--env', 'npm_config_cache=/owned/npm-cache', NODE_IMAGE, 'npm', 'ci', '--no-audit', '--no-fund')
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=210)

    chain = marker + '_starnet_mint_chain'
    docker('create', '--name', chain, *labels, '--network', network, *mount,
           '--env', 'OASIS_STARNET_MINT_CONTAINER=true', '--env', f'LOCAL_CHAIN_ID={TEST_CHAIN_ID}',
           '--env', 'XDG_CONFIG_HOME=/owned/config', '--env', 'XDG_CACHE_HOME=/owned/cache',
           NODE_IMAGE, 'node', '/owned/start.cjs')
    created.append(('container', chain))
    docker('start', chain)
    ready = work / 'mint-fixture.json'
    deadline = time.monotonic() + 90
    while not ready.exists():
        if time.monotonic() >= deadline or docker('inspect', '--format', '{{.State.Running}}', chain).stdout.strip() != 'true':
            diagnostics = docker('logs', chain, check=False)
            stage = re.search(r'STARNET_MINT_FIXTURE_FAILURE:(validate-owned-container|start-private-chain|compile-owned-contracts|deploy-erc721|deploy-erc1155|verify-contract-abi-and-publish-receipt)',
                              diagnostics.stdout + diagnostics.stderr)
            raise RuntimeError('The owned STARNET mint chain did not become ready at: ' + (stage.group(1) if stage else 'unconfirmed startup'))
        time.sleep(0.25)

    settings = json.loads(ready.read_text())
    if (settings.get('chainId') != TEST_CHAIN_ID
            or not re.fullmatch(r'0x[0-9a-fA-F]{64}', settings.get('genesisHash', ''))
            or not re.fullmatch(r'0x[0-9a-fA-F]{64}', settings.get('signingKey', ''))
            or not re.fullmatch(r'0x[0-9a-fA-F]{8}', settings.get('metadataSelector', ''))
            or any(not re.fullmatch(r'0x[0-9a-fA-F]{40}', settings.get(name, ''))
                   for name in ('contractAddress', 'erc1155ContractAddress', 'ownerAddress', 'destinationAddress'))):
        raise RuntimeError('The private mint fixture returned an invalid configuration.')

    state = json.loads(docker('inspect', chain).stdout)[0]
    if state['Config']['Labels'].get('oasis.startup.owner') != marker or set(state['NetworkSettings']['Networks']) != {network}:
        raise RuntimeError('The NFT test chain is outside the owned network.')
    address = ipaddress.ip_address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    if address.version != 4 or not address.is_private:
        raise RuntimeError('The NFT test chain has no private IPv4 address.')
    bridge = processes.enter_context(OwnedApiBridge(str(address), RPC_PORT))
    opener = build_opener(ProxyHandler({}))

    def rpc(method, params):
        request = Request(bridge.url, data=json.dumps({
            'jsonrpc': '2.0', 'id': 1, 'method': method, 'params': params,
        }).encode(), headers={'Content-Type': 'application/json'})
        with opener.open(request, timeout=8) as response:
            return json.load(response)['result']

    if (rpc('eth_chainId', []) != hex(TEST_CHAIN_ID)
            or rpc('eth_getBlockByNumber', ['0x0', False])['hash'] != settings['genesisHash']
            or rpc('eth_getCode', [settings['contractAddress'], 'latest']) == '0x'
            or rpc('eth_getCode', [settings['erc1155ContractAddress'], 'latest']) == '0x'):
        raise RuntimeError('The isolated Ethereum contract and genesis could not be verified.')

    dna = json.loads(environment['OASIS_DNA_JSON'])
    oasis = dna['OASIS']
    hyperdrive = oasis['OASISHyperDriveConfig']
    if hyperdrive['AutoLoadBalancingEnabled'] or hyperdrive['EnabledProviders'] != ['MongoDBOASIS']:
        raise RuntimeError('The mint fixture requires the isolated Mongo-default routing policy.')
    # Warm startup registers providers from its routing lists. Automatic balancing
    # stays disabled so the Ethereum entry is only used by explicit NFT operations.
    # Exercise the actual six EVM provider adapters through the same disposable
    # unforked protocol network. Every RPC endpoint and signer is replaced.
    evm_providers = ('EthereumOASIS', 'PolygonOASIS', 'ArbitrumOASIS',
                     'BaseOASIS', 'AvalancheOASIS', 'BNBChainOASIS')
    endpoint = f'http://{address}:{RPC_PORT}'
    for name in evm_providers:
        hyperdrive['EnabledProviders'].append(name)
        hyperdrive['LoadBalancingProviders'].append(name)
        provider = oasis['StorageProviders'][name]
        chain_id = str(TEST_CHAIN_ID) if isinstance(provider['ChainId'], str) else TEST_CHAIN_ID
        provider.update(ConnectionMode='Local', LocalAddress=endpoint, ConnectionString=endpoint,
                        ChainId=chain_id, ContractAddress=settings['contractAddress'],
                        ChainPrivateKey=settings['signingKey'])
        if 'RpcEndpoint' in provider:
            provider['RpcEndpoint'] = endpoint
        if 'NetworkId' in provider:
            provider['NetworkId'] = str(TEST_CHAIN_ID)
    fixture = {
        'OASIS_STARTUP_STARNET_MINT_RPC': bridge.url,
        'OASIS_STARTUP_STARNET_MINT_GENESIS': settings['genesisHash'],
        'OASIS_STARTUP_STARNET_MINT_CONTRACT': settings['contractAddress'],
        'OASIS_STARTUP_STARNET_MINT_OWNER': settings['ownerAddress'],
        'OASIS_STARTUP_STARNET_MINT_ERC1155': settings['erc1155ContractAddress'],
        'OASIS_STARTUP_STARNET_MINT_METADATA_SELECTOR': settings['metadataSelector'],
        'OASIS_STARTUP_STARNET_MINT_RECIPIENT': settings['destinationAddress'],
    }
    if enable_ipfs:
        try:
            ipfs = start_owned_metadata_ipfs(docker, network, marker, created, processes, api_image)
        except (RuntimeError, OSError, subprocess.TimeoutExpired):
            print('STARNET fixture failed: IPFS; associated browser tests will fail.')
        else:
            hyperdrive['EnabledProviders'].append('IPFSOASIS')
            hyperdrive['LoadBalancingProviders'].append('IPFSOASIS')
            oasis['StorageProviders']['IPFSOASIS'].update(ConnectionMode='Local', LocalAddress=ipfs['endpoint'],
                ConnectionString=ipfs['endpoint'], LookUpIPFSAddress='',
                CatalogueRootPointerPath='/tmp/starnet-ipfs-catalogue-root', EnableCqlCidKeySets=False)
            environment['OASIS_IPFS_STORAGE_ENCRYPTION_KEY'] = b64encode(secrets.token_bytes(32)).decode('ascii')
            fixture.update(OASIS_STARTUP_STARNET_MINT_IPFS_RPC=ipfs['bridge'], OASIS_STARTUP_STARNET_MINT_IPFS_PEER=ipfs['peer'])
    environment['OASIS_DNA_JSON'] = json.dumps(dna, separators=(',', ':'))
    return fixture


def start_owned_metadata_ipfs(docker, network, marker, created, processes, api_image):
    """Start the exact packaged Kubo binary in its own disposable offline service."""
    name = marker + '_starnet_mint_ipfs'
    command = """set -eu
/usr/local/bin/ipfs init --profile=server >/dev/null
/usr/local/bin/ipfs config Addresses.API /ip4/0.0.0.0/tcp/8081
/usr/local/bin/ipfs config Addresses.Gateway --json '""'
/usr/local/bin/ipfs config Addresses.Swarm --json '[]'
/usr/local/bin/ipfs config Bootstrap --json '[]'
exec /usr/local/bin/ipfs daemon --offline --migrate=false"""
    docker('create', '--name', name, '--label', 'oasis.startup.owner=' + marker,
           '--label', 'owner=lumen-gpt', '--network', network, '--env', 'IPFS_PATH=/tmp/starnet-kubo',
           '--entrypoint', '/bin/sh', api_image, '-c', command)
    created.append(('container', name))
    docker('start', name)
    state = json.loads(docker('inspect', name).stdout)[0]
    if state['Config']['Labels'].get('oasis.startup.owner') != marker or set(state['NetworkSettings']['Networks']) != {network}:
        raise RuntimeError('The NFT metadata node is outside the owned network.')
    address = ipaddress.ip_address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    if address.version != 4 or not address.is_private:
        raise RuntimeError('Owned IPFS node has no private IPv4 address.')
    bridge = processes.enter_context(OwnedApiBridge(str(address), RPC_PORT))
    opener = build_opener(ProxyHandler({}))

    def native_json(path):
        request = Request(bridge.url + path, data=b'', method='POST')
        with opener.open(request, timeout=2) as response:
            return json.load(response)

    deadline = time.monotonic() + 30
    version = None
    while version is None:
        if time.monotonic() >= deadline:
            raise RuntimeError('The owned offline NFT metadata node did not come up.')
        try:
            version = native_json('/api/v0/version')
        except (URLError, OSError):
            time.sleep(0.25)
    if version.get('Version') != '0.43.1':
        raise RuntimeError('The packaged native IPFS version differs.')
    peer = native_json('/api/v0/id').get('ID')
    if not isinstance(peer, str) or not re.fullmatch(r'[A-Za-z0-9]{40,128}', peer):
        raise RuntimeError('The owned IPFS node identity is invalid.')
    return {'endpoint': f'http://{address}:{RPC_PORT}', 'bridge': bridge.url, 'peer': peer}
