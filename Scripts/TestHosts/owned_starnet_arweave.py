"""Provision an owned ArLocal runtime and the exact production Arweave SDK bridge."""

from base64 import b64encode
import ipaddress
import json
import os
from pathlib import Path
import re
import shutil
import time
from urllib.parse import quote
from urllib.request import ProxyHandler, build_opener

from owned_starnet_mint import NODE_IMAGE, RPC_PORT, NativeStartupError
from owned_web5_startup import OwnedApiBridge


def provision_arweave(docker, network, marker, created, directory, root, processes):
    if os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'oasis_startup_\d+_\d+', marker):
        raise RuntimeError('The Arweave fixture requires its CI-owned environment.')
    state = json.loads(docker('network', 'inspect', network).stdout)[0]
    if not state['Internal'] or state['Labels'].get('oasis.startup.owner') != marker:
        raise RuntimeError('The Arweave fixture requires its owned internal network.')
    work = Path(directory) / 'starnet-arweave'
    work.mkdir(mode=0o700)
    # Reuse the repository's verified ArLocal listener repair, entirely under
    # this fixture's disposable mount. Stock 1.1.66 listens on all interfaces.
    runtime = work / 'LocalState/COSMIC/ArweaveRuntime'
    runtime.mkdir(parents=True)
    repair = Path('Scripts/TestHosts/Prepare-CosmicArweaveRuntime.cjs')
    (work / repair).parent.mkdir(parents=True)
    shutil.copyfile(root / repair, work / repair)
    for filename in ('package.json', 'package-lock.json'):
        shutil.copyfile(root / 'Scripts/TestHosts/arweave-local' / filename, runtime / filename)
    bridge_path = work / 'sdk-bridge'
    shutil.copytree(root / 'Providers/Storage/NextGenSoftware.OASIS.API.Providers.ArweaveOASIS/SdkBridge', bridge_path,
                    ignore=shutil.ignore_patterns('node_modules'))
    shutil.copyfile(root / 'Scripts/TestHosts/Fixtures/StarnetMint/start-arweave.cjs', work / 'start-arweave.cjs')
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=lumen-gpt']
    mount = ['--mount', f'type=bind,src={work},dst=/owned', '--workdir', '/owned', '--user', f'{os.getuid()}:{os.getgid()}']
    installer = marker + '_starnet_arweave_npm'
    docker('create', '--name', installer, *labels, '--network', 'bridge', *mount,
           '--env', 'npm_config_cache=/owned/npm-cache', NODE_IMAGE, 'sh', '-ec',
           'npm ci --prefix /owned/LocalState/COSMIC/ArweaveRuntime --no-audit --no-fund && '
           'node /owned/Scripts/TestHosts/Prepare-CosmicArweaveRuntime.cjs && '
           'npm ci --prefix /owned/sdk-bridge --no-audit --no-fund')
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=300)
    node = marker + '_starnet_arweave'
    docker('create', '--name', node, *labels, '--network', network, *mount,
           '--env', 'OASIS_STARNET_MINT_CONTAINER=true', NODE_IMAGE, 'node', '/owned/start-arweave.cjs')
    created.append(('container', node))
    docker('start', node)
    ready = work / 'arweave-fixture.json'
    deadline = time.monotonic() + 120
    while not ready.exists():
        if time.monotonic() >= deadline or docker('inspect', '--format', '{{.State.Running}}', node).stdout.strip() != 'true':
            logs = docker('logs', '--tail', '10', node, check=False)
            raise NativeStartupError(logs.stdout + '\n' + logs.stderr)
        time.sleep(0.25)
    settings = json.loads(ready.read_text())
    ready.unlink()
    owner = settings.get('address', '')
    wallet = settings.get('wallet', {})
    if not re.fullmatch(r'[A-Za-z0-9_-]{43}', owner) or wallet.get('kty') != 'RSA' or not wallet.get('d'):
        raise RuntimeError('The native test wallet identity is invalid.')
    state = json.loads(docker('inspect', node).stdout)[0]
    if state['Config']['Labels'].get('oasis.startup.owner') != marker or set(state['NetworkSettings']['Networks']) != {network}:
        raise RuntimeError('The Arweave node is outside its owned network.')
    address = ipaddress.ip_address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    if address.version != 4 or not address.is_private:
        raise RuntimeError('The Arweave node has no private IPv4 address.')
    bridge = processes.enter_context(OwnedApiBridge(str(address), RPC_PORT))
    opener = build_opener(ProxyHandler({}))
    with opener.open(bridge.url + '/info', timeout=10) as response:
        info = json.load(response)
    if not isinstance(info.get('height'), int) or info['height'] < 1:
        raise RuntimeError('The native test node did not mine the funded wallet.')
    with opener.open(bridge.url + '/wallet/' + owner + '/balance', timeout=10) as response:
        if int(response.read()) <= 0:
            raise RuntimeError('The fixture did not prove its private funding.')
    endpoint = f'http://{address}:{RPC_PORT}'
    wallet_b64 = quote(b64encode(json.dumps(wallet, separators=(',', ':')).encode()).decode('ascii'), safe='')
    return {
        'connection': 'walletjson=' + wallet_b64 + '&gateway=' + endpoint,
        'endpoint': endpoint, 'bridge': bridge.url, 'owner': owner,
        'sdk_bridge_path': bridge_path,
    }


def arweave_provider_config(fixture):
    # Local mode substitutes the bare LocalAddress for the complete wallet
    # connection at registration. This fixture manages its own isolated node.
    endpoint = fixture['endpoint']
    match = re.fullmatch(r'http://([0-9.]+):' + str(RPC_PORT), endpoint)
    if not match or not any(ipaddress.IPv4Address(match[1]) in ipaddress.ip_network(net)
                            for net in ('10.0.0.0/8', '172.16.0.0/12', '192.168.0.0/16')):
        raise RuntimeError('Expected a private Arweave fixture endpoint.')
    connection = fixture['connection']
    if not re.fullmatch(r'walletjson=[A-Za-z0-9%]+&gateway=' + re.escape(endpoint), connection):
        raise RuntimeError('Expected one wallet and the inspected Arweave endpoint.')
    return dict(ConnectionMode='External', LocalAddress='', ConnectionString=connection)
