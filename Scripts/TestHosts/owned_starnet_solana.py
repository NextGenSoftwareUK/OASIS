"""Prepare an isolated Agave validator with the real Metaplex NFT program."""

from hashlib import sha256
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

METAPLEX = 'metaqbxxUerdq28cj1RbAWkYQm3ybzjb6a8bt518x1s'
BASE58 = '123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz'


def base58_encode(data):
    value = int.from_bytes(data, 'big')
    encoded = ''
    while value:
        value, digit = divmod(value, 58)
        encoded = BASE58[digit] + encoded
    zeros = len(data) - len(data.lstrip(b'\x00'))
    return BASE58[0] * zeros + encoded


def verify_metaplex_binary(docker, validator, work, expected_hash):
    # Agave 4.3 deploys --bpf-program through the upgradeable loader. The
    # executable account contains a ProgramData address, not the ELF bytes.
    # Use the same pinned CLI as preparation, now on the isolated validator.
    target = work / 'metaplex-readback.so'
    if target.exists() or target.is_symlink():
        raise RuntimeError('Unexpected existing Solana program readback.')
    try:
        docker('exec', validator, '/owned/solana-release/bin/solana', 'program', 'dump',
               '--url', f'http://127.0.0.1:{RPC_PORT}', METAPLEX, '/owned/' + target.name, timeout=60)
        if target.is_symlink() or not target.is_file() or sha256(target.read_bytes()).hexdigest() != expected_hash:
            raise RuntimeError('The private validator did not load the exact downloaded Metaplex program.')
    finally:
        target.unlink(missing_ok=True)


def provision_solana(docker, network, marker, created, directory, root, processes):
    if os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'oasis_startup_\d+_\d+', marker):
        raise RuntimeError('The Solana fixture requires its CI-owned environment.')
    state = json.loads(docker('network', 'inspect', network).stdout)[0]
    if not state['Internal'] or state['Labels'].get('oasis.startup.owner') != marker:
        raise RuntimeError('The Solana fixture requires its owned internal network.')
    work = Path(directory) / 'starnet-solana'
    work.mkdir(mode=0o700)
    shutil.copyfile(root / 'Scripts/TestHosts/Fixtures/StarnetMint/prepare-solana.sh', work / 'prepare-solana.sh')
    labels = ['--label', 'oasis.startup.owner=' + marker, '--label', 'owner=lumen-gpt']
    mount = ['--mount', f'type=bind,src={work},dst=/owned', '--workdir', '/owned', '--user', f'{os.getuid()}:{os.getgid()}']
    installer = marker + '_starnet_solana_prepare'
    docker('create', '--name', installer, *labels, '--network', 'bridge', *mount,
           '--env', 'OASIS_STARNET_SOLANA_PREPARE=true', '--env', 'HOME=/owned',
           NODE_IMAGE, 'bash', '/owned/prepare-solana.sh')
    created.append(('container', installer))
    docker('start', '-a', installer, timeout=300)
    owner = (work / 'owner-address.txt').read_text().strip()
    recipient = (work / 'recipient-address.txt').read_text().strip()
    owner_bytes = bytes(json.loads((work / 'owner.json').read_text()))
    recipient_bytes = bytes(json.loads((work / 'recipient.json').read_text()))
    if len(owner_bytes) != 64 or len(recipient_bytes) != 64 or owner == recipient:
        raise RuntimeError('The owned Solana keys have an unexpected format.')
    if base58_encode(owner_bytes[32:]) != owner or base58_encode(recipient_bytes[32:]) != recipient:
        raise RuntimeError('The native test account identities do not match their keypairs.')
    program_hash = (work / 'metadata-program.sha256').read_text().split()[0]
    if not re.fullmatch(r'[0-9a-f]{64}', program_hash) or sha256((work / 'mpl_token_metadata.so').read_bytes()).hexdigest() != program_hash:
        raise RuntimeError('The Metaplex program did not have a verified file identity.')
    validator = marker + '_starnet_solana_validator'
    # Agave 4.3 advertises this address in ContactInfo, which rejects 0.0.0.0.
    # Its RPC listener separately binds all interfaces inside the isolated network.
    docker('create', '--name', validator, *labels, '--network', network, *mount,
           '--env', 'HOME=/owned', '--env', 'RUST_BACKTRACE=1', NODE_IMAGE, '/owned/solana-release/bin/solana-test-validator',
           '--ledger', '/owned/ledger', '--mint', owner, '--bind-address', '127.0.0.1',
           '--rpc-port', str(RPC_PORT), '--faucet-port', str(RPC_PORT + 2), '--dynamic-port-range', '8090-8118',
           '--rpc-pubsub-worker-threads', '1', '--rpc-pubsub-notification-threads', '1',
           '--bpf-program', METAPLEX, '/owned/mpl_token_metadata.so', '--log')
    created.append(('container', validator))
    docker('start', validator)
    state = json.loads(docker('inspect', validator).stdout)[0]
    if state['Config']['Labels'].get('oasis.startup.owner') != marker or set(state['NetworkSettings']['Networks']) != {network}:
        raise RuntimeError('The native Solana validator is outside the owned network.')
    address = ipaddress.ip_address(state['NetworkSettings']['Networks'][network]['IPAddress'])
    if address.version != 4 or not address.is_private:
        raise RuntimeError('The Solana validator has no private IPv4 address.')
    bridge = processes.enter_context(OwnedApiBridge(str(address), RPC_PORT))
    opener = build_opener(ProxyHandler({}))

    def rpc(method, params):
        request = Request(bridge.url, data=json.dumps({'jsonrpc': '2.0', 'id': 1, 'method': method, 'params': params}).encode(),
                          headers={'Content-Type': 'application/json'})
        with opener.open(request, timeout=3) as response:
            reply = json.load(response)
        if 'result' not in reply or reply.get('error'):
            raise RuntimeError('The owned native Solana RPC failed: ' + method)
        return reply['result']

    stage = 'rpc'
    deadline = time.monotonic() + 180
    while True:
        if time.monotonic() >= deadline or docker('inspect', '--format', '{{.State.Running}}', validator).stdout.strip() != 'true':
            raise validator_failure(docker, validator, stage)
        try:
            if rpc('getSlot', [{'commitment': 'finalized'}]) > 0:
                break
            stage = 'finality'
        except (URLError, OSError, RuntimeError):
            pass
        time.sleep(0.5)
    genesis = rpc('getGenesisHash', [])
    program = rpc('getAccountInfo', [METAPLEX, {'encoding': 'base64', 'commitment': 'finalized'}])['value']
    if not re.fullmatch(r'[1-9A-HJ-NP-Za-km-z]{32,44}', genesis) or not program or program.get('executable') is not True:
        raise RuntimeError('The private validator did not expose the actual Metaplex program.')
    verify_metaplex_binary(docker, validator, work, program_hash)
    if rpc('getBalance', [owner, {'commitment': 'finalized'}])['value'] <= 0:
        raise RuntimeError('The owned Solana mint signer is unfunded.')
    # Nothing from the externally connected preparation is needed by the running validator except the verified binary.
    (work / 'owner.json').unlink()
    (work / 'recipient.json').unlink()
    return {
        'endpoint': f'http://{address}:{RPC_PORT}', 'bridge': bridge.url, 'genesis': genesis,
        'owner': owner, 'private_key': base58_encode(owner_bytes), 'recipient': recipient,
        'metadata_program_hash': program_hash,
    }
