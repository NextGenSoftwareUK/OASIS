"""Provision a disposable Sui network and publish the shipping Move package."""

import ipaddress
import json
import os
from pathlib import Path
import re
import shutil
import time
from urllib.error import URLError
from urllib.request import ProxyHandler, Request, build_opener

from owned_starnet_mint import NODE_IMAGE, RPC_PORT
from owned_web5_startup import OwnedApiBridge


def ready_chain(opener, rpc_url, faucet_url):
    request = Request(rpc_url, data=b'{"jsonrpc":"2.0","id":1,"method":"sui_getCheckpoint","params":["0"]}',
                      headers={'Content-Type': 'application/json'})
    try:
        with opener.open(request, timeout=3) as response:
            payload = json.load(response)
        # The gRPC SDK records the full genesis digest, not the short JSON-RPC identifier.
        checkpoint = payload.get('result') if isinstance(payload, dict) and 'error' not in payload else None
        if not isinstance(checkpoint, dict) or checkpoint.get('sequenceNumber') != '0':
            return None
        chain_id = checkpoint.get('digest')
        if not isinstance(chain_id, str) or not re.fullmatch(r'[1-9A-HJ-NP-Za-km-z]{32,44}', chain_id):
            return None
        # RPC becomes available before the native faucet. Probe without
        # requesting funds or writing the irreversible deployment receipt.
        with opener.open(faucet_url + '/', timeout=3) as response:
            return chain_id if response.status == 200 else None
    except (URLError, OSError, ValueError):
        return None


def provision_sui(docker, network, marker, created, directory, root, processes):
    if os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'oasis_startup_\d+_\d+', marker):
        raise RuntimeError('The Sui fixture requires its CI-owned environment.')
    network_state = json.loads(docker('network', 'inspect', network).stdout)[0]
    if not network_state['Internal'] or network_state['Labels'].get('oasis.startup.owner') != marker:
        raise RuntimeError('The Sui fixture requires its owned internal network.')
    work = Path(directory) / 'starnet-sui'
    work.mkdir(mode=0o700)
    for name in ('prepare-sui.sh', 'start-sui.cjs'):
        shutil.copyfile(root / 'Scripts/TestHosts/Fixtures/StarnetMint' / name, work / name)
    source = root / 'Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.SuiOASIS'
    shutil.copytree(source / 'contracts', work / 'contracts', ignore=shutil.ignore_patterns('build', 'deps', 'Move.lock'))
    shutil.copytree(source / 'SdkBridge', work / 'SdkBridge', ignore=shutil.ignore_patterns('node_modules'))
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=lumen-gpt']
    mount = ['--mount', f'type=bind,src={work},dst=/owned', '--workdir', '/owned', '--user', f'{os.getuid()}:{os.getgid()}']
    installer = marker + '_starnet_sui_prepare'
    docker('create', '--name', installer, *labels, '--network', 'bridge', *mount,
           '--env', 'OASIS_STARNET_SUI_PREPARE=true', '--env', 'HOME=/owned', '--env', 'npm_config_cache=/owned/npm-cache',
           NODE_IMAGE, 'bash', '/owned/prepare-sui.sh')
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=420)
    validator = marker + '_starnet_sui_validator'
    docker('create', '--name', validator, *labels, '--network', network, *mount,
           '--env', 'HOME=/owned', '--env', 'SUI_CONFIG_DIR=/owned/network', '--env', 'TMPDIR=/owned/network',
           '--env', 'OASIS_STARNET_MINT_CONTAINER=true', '--env', 'OASIS_SUI_TEST_DEPLOYMENT=/owned/deployment.json',
           NODE_IMAGE, 'node', '/owned/start-sui.cjs')
    created.append(('container', validator))
    docker('start', validator)
    state = json.loads(docker('inspect', validator).stdout)[0]
    if state['Config']['Labels'].get('oasis.startup.owner') != marker or set(state['NetworkSettings']['Networks']) != {network}:
        raise RuntimeError('The native Sui validator is outside its owned network.')
    address = ipaddress.ip_address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    if address.version != 4 or not address.is_private:
        raise RuntimeError('The Sui validator has no private IPv4 address.')
    bridge = processes.enter_context(OwnedApiBridge(str(address), RPC_PORT))
    faucet = processes.enter_context(OwnedApiBridge(str(address), 8080))
    opener = build_opener(ProxyHandler({}))
    deadline = time.monotonic() + 180
    chain_id = ''
    while not chain_id:
        if time.monotonic() >= deadline or docker('inspect', '--format', '{{.State.Running}}', validator).stdout.strip() != 'true':
            raise RuntimeError('The Sui validator and local faucet did not become ready.')
        chain_id = ready_chain(opener, bridge.url, faucet.url)
        if not chain_id:
            time.sleep(0.5)
    docker('exec', validator, 'node', '/owned/SdkBridge/prepare-test-fixture.mjs', timeout=180)
    fixture = json.loads((work / 'deployment.json').read_text())
    recipient = json.loads((work / 'deployment.json.token-wallet.json').read_text())
    expected_addresses = (fixture.get('address', ''), fixture.get('packageAddress', ''), fixture.get('storageObjectId', ''),
                          fixture.get('currencyObjectId', ''), recipient.get('wallet', {}).get('address', ''))
    if (fixture.get('state') != 'ready' or fixture.get('chainId') != chain_id or recipient.get('chainId') != chain_id
            or any(not re.fullmatch(r'0x[0-9a-f]{64}', value) for value in expected_addresses)
            or not fixture.get('privateKey', '').startswith('suiprivkey1')):
        raise RuntimeError('The Sui package or disposable actor identities could not be verified.')
    return {
        'endpoint': f'http://{address}:{RPC_PORT}', 'bridge': bridge.url, 'faucet': faucet.url,
        'chain_id': chain_id, 'owner': fixture['address'], 'private_key': fixture['privateKey'],
        'package': fixture['packageAddress'], 'storage': fixture['storageObjectId'], 'currency': fixture['currencyObjectId'],
        'recipient': recipient['wallet']['address'], 'sdk_bridge_path': work / 'SdkBridge',
    }
