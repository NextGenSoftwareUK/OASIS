"""Own a pinned local Hiero consensus and mirror fixture on a fresh CI runner."""

import ipaddress
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

# Public, official genesis test key also used by the repository's local-Hiero qualification.
LOCAL_GENESIS_KEY = '302e020100300506032b65700422042091132178e72057a1d7528025956fe39b0b847f200ab59b2fdd367017f3087137'


def configure_mint_provider(settings, hedera):
    # Boot requires an explicit protocol even with both escrow contracts disabled.
    settings.update(ConnectionMode='Local', LocalAddress=hedera['mirror'],
        RpcEndpoint=hedera['mirror'], ConnectionString=hedera['mirror'], Network='local', ChainId='298',
        ConsensusNodes={hedera['consensus']: '0.0.3'}, StorageContractId=hedera['storageContractId'], StorageOperatorAccountId='0.0.2',
        StorageSigningKeyType='der', StorageSigningKeyEnvironmentVariable='OASIS_STARNET_HEDERA_STORAGE_SIGNING_KEY',
        StorageEncryptionKeyEnvironmentVariable='OASIS_STARNET_HEDERA_STORAGE_ENCRYPTION_KEY', StorageGasLimit=4_000_000,
        StorageMaxFeeTinybars=10_000_000_000, StorageQueryPreparation=None, BridgePoolAccountId='', RawTransferAccountId='',
        NftEscrowContractId='', TokenEscrowContractId='', TokenEscrowProtocol='id-bound-v1')


class OwnedStarnetHedera:
    def __init__(self, docker, marker, root):
        if os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'oasis_startup_\d+_\d+', marker):
            raise RuntimeError('Hedera local consensus requires its owned CI runner.')
        self.docker = docker
        self.marker = marker
        self.root = root
        self.temp_root = Path(os.environ['RUNNER_TEMP']).resolve(strict=True)
        self.work = None
        self.started = False
        self.owned_ids = set()
        self.settings = None
        self.cleaned = False

    def __enter__(self):
        if self.docker('ps', '-aq').stdout.strip() or self.docker('network', 'ls', '--filter', 'name=hedera-', '--format', '{{.ID}}').stdout.strip():
            raise RuntimeError('The Hedera profile must start before any other test container exists.')
        self.work = Path(tempfile.mkdtemp(prefix='oasis-hedera.', dir=self.temp_root))
        try:
            fixture = self.root / 'Scripts/TestHosts/Fixtures/StarnetMint'
            for name in ('package.json', 'package-lock.json'):
                shutil.copyfile(fixture / 'hedera-runtime' / name, self.work / name)
            for name in ('prepare-hedera.mjs', 'verify-hedera-web4.cjs'):
                shutil.copyfile(fixture / name, self.work / name)
            shutil.copyfile(self.root / 'Providers/Shared/Contracts/OASISKeyValueStore.sol', self.work / 'OASISKeyValueStore.sol')
            shutil.copytree(self.root / 'Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.HashgraphOASIS/SdkBridge',
                            self.work / 'SdkBridge', ignore=shutil.ignore_patterns('node_modules'))
            # The CLI copies its shipped network templates with their original
            # permissions. Non-root node containers need to read these files.
            self.run(['npm', 'ci', '--ignore-scripts', '--no-audit', '--no-fund'], timeout=240, public_config=True)
            self.run(['npm', 'ci', '--prefix', 'SdkBridge', '--ignore-scripts', '--no-audit', '--no-fund'], timeout=240)
            self.run(['node', '--test', '--test-name-pattern=the CLI distinguishes invalid mint input',
                      'SdkBridge/bridge.test.mjs'], timeout=90)
            self.started = True
            # The upstream CLI generates network configuration for its own non-root containers.
            self.run(['node', str(self.work / 'node_modules/@hashgraph/hedera-local/build/index.js'),
                      'start', '--workdir=' + str(self.work), '--host=127.0.0.1', '--accounts=1'], timeout=900, public_config=True)
            self.owned_ids = set(self.docker('ps', '-aq', '--no-trunc').stdout.split())
            for name in ('network-node', 'mirror-node-api-proxy'):
                self.owned_container(name)
            self.run(['node', str(self.work / 'prepare-hedera.mjs')], timeout=360)
            receipt = self.work / 'hedera-fixture.json'
            self.settings = json.loads(receipt.read_text())
            receipt.unlink()
            if (any(not re.fullmatch(r'0\.0\.[1-9][0-9]*', self.settings.get(key, ''))
                    for key in ('owner', 'recipient', 'collection', 'storageContractId'))
                    or not re.fullmatch(r'[0-9a-fA-F]{64,200}', self.settings.get('ownerPrivateKey', ''))
                    or not re.fullmatch(r'[0-9a-fA-F]{64,200}', self.settings.get('ownerPublicKey', ''))):
                raise RuntimeError('The native Hedera fixture did not verify its funded ledger identities.')
            return self
        except BaseException:
            if self.started:
                self.owned_ids = set(self.docker('ps', '-aq', '--no-trunc').stdout.split())
            self.__exit__(None, None, None)
            raise

    def run(self, args, timeout, public_config=False):
        environment = dict(os.environ, npm_config_cache=str(self.work / 'npm-cache'),
                           FIRING_UP_RETRY_ATTEMPTS='1200', OASIS_STARNET_HEDERA_OWNED='true')
        if args[0] == 'npm':
            environment.pop('OASIS_HEDERA_LOCAL_SIGNING_KEY', None)
            environment['npm_config_umask'] = '0022' if public_config else '0077'
        else:
            environment['OASIS_HEDERA_LOCAL_SIGNING_KEY'] = LOCAL_GENESIS_KEY
        options = {'umask': 0o022} if public_config else {'umask': 0o077}
        outcome = subprocess.run(args, cwd=self.work, env=environment, capture_output=True, text=True, timeout=timeout, **options)
        if outcome.returncode:
            # Never include CLI output, commands or generated ledger keys in CI.
            phase = ('dependency install' if args[0] == 'npm' else
                     'node startup' if 'start' in args else
                     'node shutdown' if 'stop' in args else 'ledger preparation')
            output = (outcome.stdout + '\n' + outcome.stderr).lower()
            reasons = {
                'permissions': ('permission denied', 'eacces'),
                'disk capacity': ('no space left', 'enospc'),
                'port conflict': ('ports are in use', 'address already in use'),
                'image pull': ('pull access denied', 'failed to pull', 'manifest unknown'),
                'memory': ('out of memory', 'oomkilled'),
                'service readiness': ('unhealthy', 'timed out', 'timeout', 'econnrefused'),
            }
            reason = next((label for label, terms in reasons.items() if any(t in output for t in terms)), 'unclassified')
            raise RuntimeError(f'Owned Hedera {phase} failed (exit {outcome.returncode}, {reason}).')

    def owned_container(self, name):
        state = json.loads(self.docker('inspect', name).stdout)[0]
        # hedera-local 2.40.2 runs Compose from build/state/../.. inside its own package.
        package = self.work / 'node_modules/@hashgraph/hedera-local'
        expected = str(package.absolute())
        labels = state['Config']['Labels']
        if (state['Id'] not in self.owned_ids or package.resolve() != package.absolute()
                or labels.get('com.docker.compose.project.working_dir') != expected):
            raise RuntimeError('The native Hedera service is outside its owned local compose project.')
        return state

    def start_web4_relays(self, api):
        # Use only the two addresses returned by the ownership-checked attachment.
        script = (Path(__file__).parent / 'Fixtures/StarnetMint/mint-loopback.cjs').read_text()
        self.docker('exec', '-d', api, 'node', '-e', script, 'owned-mint-relay', 'hedera', *self.relay_hosts)

    def verify_web4(self, api, settings):
        script = (Path(__file__).parent / 'Fixtures/StarnetMint/verify-hedera-web4.cjs').read_text()
        result = self.docker('exec', api, 'node', '-e', script + '\nvoid verify();', settings['consensus'],
                             settings['storageContractId'], settings['collection'], check=False, timeout=95)
        if result.returncode:
            stage = {10: 'local configuration', 11: 'SDK load', 12: 'storage owner',
                     13: 'storage enumeration', 14: 'local mirror readback',
                     15: 'local mint signer', 16: 'local token query', 17: 'collection supply authority'}.get(result.returncode, 'container process')
            raise RuntimeError('Owned Hedera WEB4 read-only check failed at ' + stage + '.')

    def attach(self, network):
        state = json.loads(self.docker('network', 'inspect', network).stdout)[0]
        if not state['Internal'] or state['Labels'].get('oasis.startup.owner') != self.marker:
            raise RuntimeError('The Hedera profile requires the isolated OASIS test network.')
        endpoints = []
        for name in ('network-node', 'mirror-node-api-proxy'):
            self.owned_container(name)
            self.docker('network', 'connect', network, name)
            attached = self.owned_container(name)
            address = ipaddress.ip_address(attached['NetworkSettings']['Networks'][network]['IPAddress'])
            if address.version != 4 or not address.is_private:
                raise RuntimeError('The local Hedera service has no private IPv4 address.')
            endpoints.append(str(address))
        self.relay_hosts = tuple(endpoints)
        return {**self.settings, 'consensus': '127.0.0.1:50211', 'mirror': 'http://127.0.0.1:5551',
                'browserMirror': 'http://127.0.0.1:5551', 'sdk': self.work / 'SdkBridge'}

    def __exit__(self, *_):
        if self.work is None:
            return
        cleanup_error = None
        try:
            if self.started:
                try:
                    self.run(['node', str(self.work / 'node_modules/@hashgraph/hedera-local/build/index.js'),
                              'stop', '--workdir=' + str(self.work)], timeout=240, public_config=True)
                except Exception as error:
                    cleanup_error = error
                remaining = set(self.docker('ps', '-aq', '--no-trunc').stdout.split())
                if remaining & self.owned_ids or self.docker('network', 'ls', '--filter', 'name=hedera-', '--format', '{{.ID}}').stdout.strip():
                    cleanup_error = RuntimeError('Owned Hedera resources remain.')
        finally:
            target = self.work.resolve()
            if target.parent != self.temp_root or not target.name.startswith('oasis-hedera.'):
                raise RuntimeError('Refusing cleanup outside the owned Hedera fixture directory.')
            subprocess.run(['sudo', 'rm', '-rf', '--', str(target)], check=True, timeout=60)
            self.work = None
        if cleanup_error:
            raise cleanup_error
        self.cleaned = True
