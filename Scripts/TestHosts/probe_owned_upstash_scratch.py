"""Check the actual Upstash scratch service against the native write protocol."""
import argparse
import base64
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import time
import xml.etree.ElementTree as ET
from urllib.error import HTTPError, URLError
from urllib.request import HTTPRedirectHandler, Request, build_opener
from uuid import uuid4


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


opener = build_opener(NoRedirect())


def post(url, headers, payload, purpose):
    try:
        request = Request(url, data=payload, method='POST', headers=headers)
        with opener.open(request, timeout=15) as response:
            if response.status != 200:
                raise RuntimeError(f'{purpose} returned HTTP {response.status}.')
            body = response.read(64 * 1024 + 1)
            if len(body) > 64 * 1024:
                raise RuntimeError(f'{purpose} returned an oversized response.')
            return response.headers, body
    except HTTPError as error:
        raise RuntimeError(f'{purpose} returned HTTP {error.code}.') from None
    except (URLError, TimeoutError) as error:
        raise RuntimeError(f'{purpose} failed with {type(error).__name__}.') from None


def provision():
    database = str(uuid4())
    _, data = post('https://upstash.com/start-redis',
                   {'Idempotency-Key': database, 'User-Agent': 'Sandy-GPT/codex'},
                   b'', 'Upstash scratch provisioning')
    try:
        text = data.decode('utf-8')
    except UnicodeDecodeError:
        raise RuntimeError('Upstash scratch response was not UTF-8.') from None
    def field(name):
        matches = re.findall(rf'^\*\*{name}:\*\* (\S+)[ \t]*$', text, re.MULTILINE)
        if len(matches) != 1:
            raise RuntimeError(f'Upstash scratch response must contain one {name}.')
        return matches[0].strip(chr(96))

    if field('Database ID') != database:
        raise RuntimeError('Upstash scratch did not acknowledge the generated database ID.')
    endpoint, token = field('Endpoint'), field('Token')
    if (not re.fullmatch(r'https://[a-z0-9-]+\.upstash\.io/?', endpoint)
            or not re.fullmatch(r'[A-Za-z0-9._~+/=-]{24,1024}', token)):
        raise RuntimeError('Upstash scratch origin or token shape was unexpected.')
    return endpoint.rstrip('/'), token


def command(endpoint, token, fields, *, sync=None):
    verb = fields[0]
    request_headers = {'Authorization': 'Bearer ' + token, 'Content-Type': 'application/json'}
    if sync:
        request_headers['upstash-sync-token'] = sync
    headers, body = post(endpoint, request_headers, json.dumps(fields).encode(), 'Upstash scratch ' + verb)
    try:
        reply = json.loads(body)
    except (ValueError, UnicodeDecodeError):
        raise RuntimeError(f'Upstash scratch {verb} returned invalid JSON.') from None
    if not isinstance(reply, dict) or reply.get('error') or 'result' not in reply:
        raise RuntimeError(f'Upstash scratch {verb} returned a native command error.')
    tokens = headers.get_all('upstash-sync-token', [])
    sync = tokens[0] if len(tokens) == 1 and tokens[0].strip() else None
    return reply['result'], sync


def verify_atomic_replica(endpoint, token):
    # Match the shipping encrypted key layout without touching another installation's keys.
    keys = ['oasis/private/v1/' + uuid4().hex + uuid4().hex for _ in range(3)]
    script = """
local actual = redis.call('MGET', unpack(KEYS))
if actual[1] ~= ARGV[1] or actual[2] or actual[3] then return 0 end
redis.call('MSET', KEYS[1], ARGV[2], KEYS[2], ARGV[3], KEYS[3], ARGV[4])
return 1
"""
    previous = 'owned-record-previous'
    committed = ['owned-record-advanced', 'owned-replica-head', 'owned-operation-receipt']
    sync = None
    try:
        stored, sync = command(endpoint, token, ['SET', keys[0], previous, 'EX', '180', 'NX'])
        if stored != 'OK' or not sync:
            raise RuntimeError('The prior revision requires an acknowledged native causal write.')
        rejected, rejected_sync = command(endpoint, token, ['EVAL', script, len(keys), *keys, 'divergent', *committed], sync=sync)
        sync = rejected_sync or sync
        rows, _ = command(endpoint, token, ['MGET', *keys], sync=sync)
        if rejected != 0 or rows != [previous, None, None]:
            raise RuntimeError('The rejected atomic write changed a private replica key.')
        applied, next_sync = command(endpoint, token, ['EVAL', script, len(keys), *keys, previous, *committed], sync=sync)
        sync = next_sync or sync
        rows, _ = command(endpoint, token, ['MGET', *keys], sync=sync)
        if applied != 1 or not next_sync or rows != committed:
            raise RuntimeError('The native atomic write did not publish the exact record, head, and receipt.')
        replay, replay_sync = command(endpoint, token, ['EVAL', script, len(keys), *keys, previous, *committed], sync=sync)
        sync = replay_sync or sync
        rows, _ = command(endpoint, token, ['MGET', *keys], sync=sync)
        if replay != 0 or rows != committed:
            raise RuntimeError('A replay changed the original committed receipt.')
    finally:
        deleted, delete_sync = command(endpoint, token, ['DEL', *keys], sync=sync)
        rows, _ = command(endpoint, token, ['MGET', *keys], sync=delete_sync or sync)
        if type(deleted) is not int or not 0 <= deleted <= len(keys) or rows != [None] * len(keys):
            raise RuntimeError('The three owned Upstash fixture keys did not disappear after cleanup.')


def main():
    endpoint, token = provision()
    key = 'oasis/ci/upstash/sandy-gpt/' + str(uuid4())
    absent_key = key + '/absent'
    marker = 'owned-sandbox-native-sync'
    if command(endpoint, token, ['PING'])[0] != 'PONG':
        raise RuntimeError('The owned Upstash scratch database did not respond to PING.')
    write_sync = None
    try:
        stored, write_sync = command(endpoint, token, ['SET', key, marker, 'EX', '180', 'NX'])
        if stored != 'OK' or not write_sync:
            raise RuntimeError('The native Upstash write did not return the causal sync token required by OASIS.')
        rows, _ = command(endpoint, token, ['MGET', key, absent_key], sync=write_sync)
        if rows != [marker, None]:
            raise RuntimeError('The owned Upstash native MGET did not preserve value and absent position.')
    finally:
        deleted, delete_sync = command(endpoint, token, ['DEL', key], sync=write_sync)
        if deleted not in (0, 1):
            raise RuntimeError('Upstash returned an invalid deletion count for the owned key.')
        absent, _ = command(endpoint, token, ['MGET', key, absent_key], sync=delete_sync or write_sync)
        if absent != [None, None]:
            raise RuntimeError('The owned Upstash test key did not disappear after cleanup.')
    verify_atomic_replica(endpoint, token)
    print(json.dumps({'managedScratchProvisioned': True, 'nativeSyncTokenPresent': True,
                      'nativeAtomicRecordHeadAndReceipt': True,
                      'nativeMgetExactPositions': True, 'ownedKeyRemoved': True}))


def owned_keys(endpoint, token):
    cursor, keys = '0', set()
    for _ in range(15):
        page, _ = command(endpoint, token, ['SCAN', cursor, 'COUNT', '100'])
        if not isinstance(page, list) or len(page) != 2 or not isinstance(page[1], list):
            raise RuntimeError('The disposable Upstash scan returned an invalid page.')
        cursor = str(page[0])
        for key in page[1]:
            if not isinstance(key, str) or not re.fullmatch(r'oasis/private/v1/[0-9a-f]{64}', key):
                raise RuntimeError('The disposable Upstash database returned an unexpected key.')
            keys.add(key)
        if len(keys) > 16:
            raise RuntimeError('The disposable Upstash replica fixture exceeded its key budget.')
        if cursor == '0':
            return sorted(keys)
    raise RuntimeError('The disposable Upstash scan did not finish within its page budget.')


def qualify_replica(fixture):
    endpoint, token = provision()
    if command(endpoint, token, ['DBSIZE'])[0] != 0:
        raise RuntimeError('The newly issued Upstash database was not empty.')
    storage_key = base64.b64encode(secrets.token_bytes(32)).decode('ascii')
    environment = dict(os.environ, OASIS_OWNED_UPSTASH_ENDPOINT=endpoint,
                       OASIS_OWNED_UPSTASH_TOKEN=token, OASIS_UPSTASH_STORAGE_KEY=storage_key)
    passed = False
    try:
        test_project = ('Providers/Cloud/TestProjects/'
                        'NextGenSoftware.OASIS.API.Providers.UpstashOASIS.IntegrationTests')
        result = subprocess.run(['dotnet', 'test', test_project, '--no-build', '--artifacts-path',
                                 str(fixture / 'build'), '--results-directory', str(fixture / 'results'),
                                 '--filter', 'FullyQualifiedName~UpstashBoundReplicaNativeTests',
                                 '-p:RunRequiresSetting=true', '--logger', 'trx;LogFileName=replica.trx'],
                                env=environment, text=True, capture_output=True, timeout=240)
        for value in (endpoint, token, storage_key):
            result.stdout = result.stdout.replace(value, '[redacted]')
            result.stderr = result.stderr.replace(value, '[redacted]')
        if result.returncode:
            print(result.stdout[-4000:] + result.stderr[-1000:])
            raise RuntimeError('The real managed Upstash bound replica test failed.')
        counters = ET.parse(fixture / 'results' / 'replica.trx').find('.//{*}Counters')
        if counters is None or counters.get('total') != '1' or counters.get('passed') != '1':
            raise RuntimeError('Exactly one real managed Upstash replica test must pass.')
        passed = True
    finally:
        keys = []
        for _ in range(8):
            keys = owned_keys(endpoint, token)
            if len(keys) >= 5:
                break
            time.sleep(0.5)
        remaining, sync = (0, None)
        if keys:
            remaining, sync = command(endpoint, token, ['DEL', *keys])
            if remaining != len(keys):
                raise RuntimeError('Not all scanned Upstash fixture keys were deleted.')
        if command(endpoint, token, ['DBSIZE'], sync=sync)[0] != 0:
            raise RuntimeError('The disposable Upstash replica fixture retained keys after cleanup.')
        if passed and len(keys) != 5:
            raise RuntimeError('The fixture must retain only the identity, head and three receipts after hard delete.')
    print(json.dumps({'managedBoundReplicaPassed': True, 'ownedFixtureKeysRemoved': len(keys)}))


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--replica-test', type=Path)
    arguments = parser.parse_args()
    if arguments.replica_test:
        qualify_replica(arguments.replica_test)
    else:
        main()
