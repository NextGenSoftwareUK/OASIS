"""Start a private Ethereum test chain for the owned STARNET runner."""

import ipaddress
import json
import os
from pathlib import Path
import re
import shutil
import time
from urllib.request import ProxyHandler, Request, build_opener

from owned_web5_startup import OwnedApiBridge


NODE_IMAGE = 'node:22-bookworm@sha256:01b8b70140312dbece7b4b0a802eee55558165fbc2086ca3fd4dce66a5401c38'
RPC_PORT = 8081
TEST_CHAIN_ID = 1337


def start_owned_starnet_mint(docker, network, marker, created, directory, root, processes, environment):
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
            raise RuntimeError('The private STARNET mint chain did not become ready.')
        time.sleep(0.25)

    settings = json.loads(ready.read_text())
    if (settings.get('chainId') != TEST_CHAIN_ID
            or not re.fullmatch(r'0x[0-9a-fA-F]{64}', settings.get('genesisHash', ''))
            or not re.fullmatch(r'0x[0-9a-fA-F]{64}', settings.get('signingKey', ''))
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
    hyperdrive['EnabledProviders'].append('EthereumOASIS')
    hyperdrive['LoadBalancingProviders'].append('EthereumOASIS')
    provider = oasis['StorageProviders']['EthereumOASIS']
    provider.update(ConnectionMode='Local', LocalAddress=f'http://{address}:{RPC_PORT}',
                    ConnectionString=f'http://{address}:{RPC_PORT}', ChainId=TEST_CHAIN_ID,
                    ContractAddress=settings['contractAddress'], ChainPrivateKey=settings['signingKey'])
    environment['OASIS_DNA_JSON'] = json.dumps(dna, separators=(',', ':'))
    return {
        'OASIS_STARTUP_STARNET_MINT_RPC': bridge.url,
        'OASIS_STARTUP_STARNET_MINT_GENESIS': settings['genesisHash'],
        'OASIS_STARTUP_STARNET_MINT_CONTRACT': settings['contractAddress'],
        'OASIS_STARTUP_STARNET_MINT_OWNER': settings['ownerAddress'],
        'OASIS_STARTUP_STARNET_MINT_ERC1155': settings['erc1155ContractAddress'],
        'OASIS_STARTUP_STARNET_MINT_RECIPIENT': settings['destinationAddress'],
    }
