"""Provision native TVM consensus and a fresh owned NFT collection."""

import ipaddress
import json
import os
from pathlib import Path
import re
import shutil
import time
from urllib.error import URLError
from urllib.request import ProxyHandler, Request, build_opener

from owned_starnet_mint import NODE_IMAGE, RPC_PORT, validator_failure
from owned_web5_startup import OwnedApiBridge

TRE_IMAGE = 'tronbox/tre@sha256:cbf2973095933e3ae3237767082e29add2f9b647d7a4aebdfb7a953c6e5656ba'
GENESIS = '0000000000000000c93baa76a4a508f798a96f59156d9eb17ecede8ec845df2f'


def confirmed_height(opener, url):
    # Both RPCs can serve genesis before the private producer starts.
    request = Request(url + '/walletsolidity/getnowblock', data=b'{}', headers={'Content-Type': 'application/json'})
    with opener.open(request, timeout=3) as response:
        block = json.load(response)
    header = block.get('block_header') if isinstance(block, dict) else None
    raw = header.get('raw_data') if isinstance(header, dict) else None
    height = raw.get('number') if isinstance(raw, dict) else None
    identity = block.get('blockID') if isinstance(block, dict) else None
    if (type(height) is int and height > 0 and isinstance(identity, str)
            and re.fullmatch(r'[a-fA-F0-9]{64}', identity) and int(identity[:16], 16) == height):
        return height
    return None


def verify_funding_blocks(initial, blocks, confirmed):
    if (not isinstance(blocks, list) or len(blocks) != 2
            or any(type(n) is not int for n in [initial, *blocks, confirmed])
            or not 0 < initial < blocks[0] < blocks[1] <= confirmed):
        raise RuntimeError('The private TRON chain did not confirm both fresh funding blocks.')


def configure_web4_tron_transport(env, tron):
    # Grpc.Core honours https_proxy even for insecure loopback channels.
    # The Stripe relay accepts only Stripe. Keep HTTPS policy unchanged.
    if (tron['full_grpc'], tron['solidity_grpc']) != ('http://127.0.0.1:50051', 'http://127.0.0.1:50052'):
        raise RuntimeError('TRON requires its two owned loopback relays.')
    env['no_grpc_proxy'] = '127.0.0.1'


def start_web4_tron_relays(docker, api, address):
    script = (Path(__file__).parent / 'Fixtures/StarnetMint/mint-loopback.cjs').read_text()
    docker('exec', '-d', api, 'node', '-e', script, 'owned-mint-relay', 'tron', address)


def verify_web4_tron(docker, api):
    script = (Path(__file__).parent / 'Fixtures/StarnetMint/verify-tron-web4.cjs').read_text()
    result = docker('exec', api, 'node', '-e', script, 'owned-tron-transport', GENESIS, check=False, timeout=20)
    if result.returncode:
        return {21: 'full-node-http2', 22: 'solidity-node-http2',
                23: 'full-node-genesis', 24: 'solidity-node-genesis'}.get(result.returncode, 'transport-process')
    return None


def provision_tron(docker, network, marker, created, directory, root, processes):
    if os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'oasis_startup_\d+_\d+', marker):
        raise RuntimeError('The TRON fixture requires its CI-owned environment.')
    state = json.loads(docker('network', 'inspect', network).stdout)[0]
    if not state['Internal'] or state['Labels'].get('oasis.startup.owner') != marker:
        raise RuntimeError('The TRON fixture requires its owned internal network.')
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=lumen-gpt']
    node = marker + '_starnet_tron_tre'
    docker('create', '--name', node, *labels, '--network', network, '--memory', '2g', '--cpus', '2',
           '--log-opt', 'max-size=10m', '--env', 'useDefaultPrivateKey=true', '--env', 'accounts=2', '--env', 'NO_COLOR=1', TRE_IMAGE)
    created.append(('container', node))
    docker('start', node)

    def private_address(name):
        info = json.loads(docker('inspect', name).stdout)[0]
        if info['Config']['Labels'].get('oasis.startup.owner') != marker or set(info['NetworkSettings']['Networks']) != {network}:
            raise RuntimeError('The TRON fixture is outside the owned network.')
        address = ipaddress.ip_address(info['NetworkSettings']['Networks'][network]['IPAddress'])
        if address.version != 4 or not address.is_private:
            raise RuntimeError('The TRON fixture has no private IPv4 address.')
        return str(address)

    address = private_address(node)
    proxy = marker + '_starnet_tron_bridge'
    proxy_script = """const net=require('node:net');
net.createServer(remote=>{const local=net.createConnection({host:process.env.OWNED_TRON_ADDRESS,port:9090});
remote.on('error',()=>local.destroy()); local.on('error',()=>remote.destroy()); remote.pipe(local).pipe(remote);}).listen(8081,'0.0.0.0');"""
    docker('create', '--name', proxy, *labels, '--network', network, '--env', 'OWNED_TRON_ADDRESS=' + address,
           NODE_IMAGE, 'node', '-e', proxy_script)
    created.append(('container', proxy))
    docker('start', proxy)
    bridge = processes.enter_context(OwnedApiBridge(private_address(proxy), RPC_PORT))
    opener = build_opener(ProxyHandler({}))

    def actual_genesis(path):
        request = Request(bridge.url + path + '/getblockbynum', data=b'{"num":0}', headers={'Content-Type': 'application/json'})
        with opener.open(request, timeout=3) as response:
            return json.load(response).get('blockID')

    stage = 'genesis'
    first_height = None
    deadline = time.monotonic() + 120
    while True:
        if time.monotonic() >= deadline or docker('inspect', '--format', '{{.State.Running}}', node).stdout.strip() != 'true':
            raise validator_failure(docker, node, stage)
        try:
            full, solid = actual_genesis('/wallet'), actual_genesis('/walletsolidity')
            if full and solid:
                if full != GENESIS or solid != GENESIS:
                    raise RuntimeError('The TRON genesis differs from the pinned private network.')
                stage = 'confirmed-block'
                first_height = confirmed_height(opener, bridge.url)
                if first_height is not None:
                    break
        except (URLError, OSError, ValueError):
            pass
        time.sleep(0.5)
    work = Path(directory) / 'starnet-tron'
    shutil.copytree(root / 'Scripts/TestHosts/Fixtures/StarnetMint/tron-runtime', work, ignore=shutil.ignore_patterns('node_modules'))
    shutil.copyfile(root / 'Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.TRONOASIS.IntegrationTests/Contracts/LocalNFT.sol', work / 'LocalNFT.sol')
    shutil.copyfile(root / 'Providers/Shared/Contracts/OASISKeyValueStore.sol', work / 'OASISKeyValueStore.sol')
    mount = ['--mount', f'type=bind,src={work},dst=/owned', '--workdir', '/owned', '--user', f'{os.getuid()}:{os.getgid()}']
    installer = marker + '_starnet_tron_npm'
    docker('create', '--name', installer, *labels, '--network', 'bridge', *mount,
           '--env', 'npm_config_cache=/owned/npm-cache', NODE_IMAGE, 'npm', 'ci', '--ignore-scripts', '--no-audit', '--no-fund')
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=210)
    prepare = marker + '_starnet_tron_prepare'
    endpoint = f'http://{address}:9090'
    docker('create', '--name', prepare, *labels, '--network', network, *mount,
           '--env', 'OASIS_STARNET_MINT_CONTAINER=true', '--env', 'OASIS_STARNET_TRON_RPC=' + endpoint,
           NODE_IMAGE, 'node', '/owned/prepare.cjs')
    created.append(('container', prepare))
    docker('start', '-a', prepare, timeout=300)
    receipt_path = work / 'tron-fixture.json'
    settings = json.loads(receipt_path.read_text())
    receipt_path.unlink()
    # Require forward progress on the two actual test-wallet transactions.
    # Never accept a stale height or require empty blocks before funding.
    verify_funding_blocks(first_height, settings.get('fundingBlocks'), confirmed_height(opener, bridge.url))
    if (settings.get('genesis') != GENESIS or not re.fullmatch(r'[0-9a-fA-F]{64}', settings.get('privateKey', ''))
            or not re.fullmatch(r'(?:04)?[0-9a-fA-F]{128}', settings.get('publicKey', ''))
            or any(not re.fullmatch(r'T[1-9A-HJ-NP-Za-km-z]{33}', settings.get(key, '')) for key in ('owner', 'recipient', 'contract', 'storage'))):
        raise RuntimeError('The native TRE fixture did not verify its fresh collection and signer.')
    return {'endpoint': endpoint, 'bridge': bridge.url, 'genesis': GENESIS, 'chain_id': '0x' + GENESIS[-8:],
            'relay_host': address, 'full_grpc': 'http://127.0.0.1:50051', 'solidity_grpc': 'http://127.0.0.1:50052',
            'owner': settings['owner'], 'private_key': settings['privateKey'], 'public_key': settings['publicKey'], 'recipient': settings['recipient'],
            'contract': settings['contract'], 'storage': settings['storage'], 'runtime': work}
