"""Owned native Reservoir v7 fixture for the WEB4 browser qualification."""
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import subprocess
import time

from owned_docker_resources import missing_resource

PIN = '9fd3f81164353f44b3c0d824fbdbe278effa75df'
PLUGIN_NAME = 'rabbitmq_delayed_message_exchange-3.13.0.ez'
PLUGIN_URL = ('https://github.com/rabbitmq/rabbitmq-delayed-message-exchange/releases/'
              'download/v3.13.0/' + PLUGIN_NAME)
PLUGIN_SHA256 = '3479180df03fa830fd59ccf638a60eee8f0e8261524a8616685522d7b8d9a9ee'
SOURCE_DIGESTS = {
    'packages/indexer/src/api/endpoints/tokens/get-tokens/v7.ts': '4f89021926de43d26302cf4e973a9fa9c329ca8aefa36c1044db2a61e81fd4a8',
    'packages/indexer/src/api/endpoints/admin/post-sync-events.ts': '6a842b5a28295baeccf249f8f4286205cb8059f018dd011a7f0ac307b302ce3c',
    'DockerfileBase': 'c8eeba40781d12a70084fdc82ffada36541333b024f475f88e54503de5b106da',
}
NODE_IMAGE = 'node@sha256:23d8c295bddde37ad2ca6bfc81fb236aec83ee2a919411aeb520fcde195f98fe'


def seed_owned_reservoir(docker, network, marker, created, directory, source, processes):
    reference = Path(os.environ['OASIS_RESERVOIR_REFERENCE_ROOT']).resolve(strict=True)
    actual_ref = subprocess.run(['git', '-C', str(reference), 'rev-parse', 'HEAD'],
                                check=True, capture_output=True, text=True).stdout.strip()
    if actual_ref != PIN or any(hashlib.sha256((reference / path).read_bytes()).hexdigest() != expected
                                for path, expected in SOURCE_DIGESTS.items()):
        raise RuntimeError('Reservoir archive source mismatch.')
    work = Path(directory) / 'reservoir'
    shutil.copytree(reference, work, ignore=shutil.ignore_patterns('.git'))
    fixture = work / 'oasis-fixture'
    shutil.copytree(source / 'Scripts/TestHosts/Fixtures/ReservoirSandbox', fixture)
    with (work / '.dockerignore').open('a', encoding='utf-8') as rules:
        rules.write('\n.git\nnode_modules\n')

    plugin = fixture / PLUGIN_NAME
    subprocess.run(['curl', '--fail', '--silent', '--show-error', '--location', '--proto', '=https',
                    '--output', str(plugin), PLUGIN_URL], check=True, timeout=75)
    if hashlib.sha256(plugin.read_bytes()).hexdigest() != PLUGIN_SHA256:
        raise RuntimeError('Reservoir RabbitMQ plugin digest mismatch.')

    compose_file = fixture / 'compose.yml'
    compose_text = compose_file.read_text(encoding='utf-8')
    old_network = 'networks:\n  owned:\n    internal: true\n    labels: {owner: sandy-gpt}'
    if compose_text.count(old_network) != 1:
        raise RuntimeError('Expected the owned isolated Reservoir Compose network.')
    compose_file.write_text(compose_text.replace(old_network,
        'networks:\n  owned:\n    external: true\n    name: ' + network), encoding='utf-8')
    project = marker + '_reservoir'
    admin = secrets.token_hex(32)
    reader = secrets.token_hex(32)
    for value in (admin, reader):
        print('::add-mask::' + value, flush=True)
    environment = dict(os.environ, COMPOSE_PROJECT_NAME=project, FIXTURE_PASSWORD=admin)

    def compose(*args, timeout=120):
        return subprocess.run(['docker', 'compose', '-f', str(compose_file), '--project-directory', str(work), *args],
                              env=environment, cwd=work, capture_output=True, text=True, timeout=timeout)

    def cleanup():
        result = compose('down', '--volumes', '--remove-orphans', '--rmi', 'local')
        remaining = docker('ps', '-aq', '--filter', 'label=com.docker.compose.project=' + project).stdout.strip()
        resources = [('volume', project + '_db'),
                     ('image', project + '-engine'), ('image', project + '-rabbit')]
        for kind, name in resources:
            checked = docker(kind, 'inspect', name, check=False)
            if not missing_resource(kind, name, checked.returncode, checked.stderr):
                raise RuntimeError(f'The owned Reservoir {kind} was not removed.')
        if result.returncode or remaining:
            raise RuntimeError('The owned Reservoir containers were not fully removed.')

    def engine_failure(label, result):
        diagnostics = compose('logs', '--no-color', '--tail', '20', 'reservoir-postgres', 'redis', 'rabbit', 'indexer')
        summary = '\n'.join((result.stderr + diagnostics.stdout).splitlines()[-35:])
        for value in (admin, reader):
            summary = summary.replace(value, '[redacted]')
        summary = re.sub(r'(?:postgres(?:ql)?|redis|amqp|https?)://[^\s@]+@', '[redacted connection]@', summary)
        raise RuntimeError(f'Reservoir {label} failed with exit {result.returncode}.\n{summary}')

    processes.callback(cleanup)
    for label, operation, limit in (
        ('native image build', ('build', 'indexer', 'rabbit'), 1200),
        ('native engine start', ('up', '-d', 'reservoir-postgres', 'redis', 'rabbit', 'chain', 'indexer'), 240),
    ):
        result = compose(*operation, timeout=limit)
        if result.returncode:
            engine_failure(label, result)
    native = compose('run', '--rm', '--no-deps', 'proof', timeout=520)
    if native.returncode:
        engine_failure('native ingestion', native)
    receipts = [line.removeprefix('SANDY_RESERVOIR_NATIVE_PROOF ') for line in native.stdout.splitlines()
                if line.startswith('SANDY_RESERVOIR_NATIVE_PROOF ')]
    if len(receipts) != 1:
        raise RuntimeError('Exactly one native Reservoir ingestion receipt is required.')
    result = json.loads(receipts[0])
    contract = result.get('contract', '')
    if (not re.fullmatch(r'0x[0-9a-f]{40}', contract) or result.get('tokenIds') != ['91', '92', '93']
            or result.get('indexedTokenCount') != 3
            or any(result.get(field) is not True for field in
                   ('nativeErc721ReceiptsMatched', 'nonexistentAbsent', 'unauthorizedIngestionDenied'))):
        raise RuntimeError('The owned Reservoir index did not prove its exact native catalogue.')

    tls = work / 'teaching-tls'
    tls.mkdir(mode=0o700)
    key, certificate = tls / 'key.pem', tls / 'server.pem'
    subprocess.run(['openssl', 'req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '1',
                    '-subj', '/CN=reservoir-owned', '-addext', 'subjectAltName=DNS:reservoir-owned',
                    '-keyout', str(key), '-out', str(certificate)],
                   check=True, capture_output=True, timeout=45)
    env_path = work / 'read-only-gateway.env'
    env_path.write_text(f'RESERVOIR_TEACHING_READER={reader}\nRESERVOIR_TEACHING_CONTRACT={contract}\n',
                        encoding='ascii')
    env_path.chmod(0o600)
    gateway = marker + '_reservoir_reader'
    docker('create', '--name', gateway, '--label', 'owner=sandy-gpt', '--label', 'oasis.startup.owner=' + marker,
           '--network', network, '--network-alias', 'reservoir-owned', '--env-file', str(env_path),
           '--env', 'NODE_EXTRA_CA_CERTS=/run/teaching/server.pem',
           '--mount', f'type=bind,src={tls},dst=/run/teaching,readonly',
           '--mount', f'type=bind,src={fixture / "read-only-gateway.cjs"},dst=/run/read-only-gateway.cjs,readonly',
           '--entrypoint', 'node', NODE_IMAGE, '/run/read-only-gateway.cjs')
    created.append(('container', gateway))
    docker('start', gateway)
    guard = """
    (async () => {
      const host = 'https://reservoir-owned:8443';
      const headers = { authorization: 'Bearer ' + process.env.RESERVOIR_TEACHING_READER };
      const path = '/tokens/v7?tokens=' + encodeURIComponent(process.env.RESERVOIR_TEACHING_CONTRACT + ':');
      const allowed = await fetch(host + path + '91', { headers, signal: AbortSignal.timeout(10000) });
      const token = (await allowed.json()).tokens?.[0]?.token;
      const inactive = await fetch(host + path + '91', { signal: AbortSignal.timeout(10000) });
      const outside = await fetch(host + path + '999', { headers, signal: AbortSignal.timeout(10000) });
      const write = await fetch(host + '/admin/sync-events', { method: 'POST', headers, signal: AbortSignal.timeout(10000) });
      if (allowed.status !== 200 || token?.tokenId !== '91' ||
          token?.contract !== process.env.RESERVOIR_TEACHING_CONTRACT || inactive.status !== 401 ||
          outside.status !== 404 || write.status !== 404) process.exitCode = 1;
    })().catch(() => { process.exitCode = 1; });
    """
    deadline = time.monotonic() + 35
    while docker('exec', gateway, 'node', '-e', guard, check=False, timeout=22).returncode:
        if time.monotonic() >= deadline:
            raise RuntimeError('The native Reservoir TLS reader did not pass exact access controls.')
        time.sleep(1)
    return {'contract': contract, 'reader': reader, 'ca': certificate}
