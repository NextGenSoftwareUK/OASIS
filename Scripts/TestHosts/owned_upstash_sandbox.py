"""Native managed fixture used only by the explicitly selected Upstash browser job."""
from base64 import b64encode
import hmac
import re
import secrets
from urllib.parse import urlsplit
from uuid import UUID

from probe_owned_upstash_scratch import command, provision


class OwnedUpstashSandbox:
    def __init__(self):
        self.endpoint, self.token = provision()
        self.key = secrets.token_bytes(32)
        self.host = urlsplit(self.endpoint).hostname
        if self.call('PING')[0] != 'PONG' or self.call('DBSIZE')[0] != 0:
            raise RuntimeError('The owned Upstash scratch database did not start empty and reachable.')
        for secret in (self.endpoint, self.token, self.encryption_key):
            print('::add-mask::' + secret, flush=True)

    @property
    def encryption_key(self):
        return b64encode(self.key).decode('ascii')

    def call(self, *fields, sync=None):
        return command(self.endpoint, self.token, list(fields), sync=sync)

    def verify_native_record(self, record_id):
        parsed = UUID(record_id)
        if str(parsed) != record_id:
            raise RuntimeError('A canonical owner record ID is required for Upstash readback.')
        index_key = hmac.digest(self.key, b'OASIS private storage index v1', 'sha256')
        logical_key = ('oasis/upstash/holon/' + parsed.hex).encode('ascii')
        physical_key = 'oasis/private/v1/' + hmac.digest(index_key, logical_key, 'sha256').hex()
        rows, _ = self.call('MGET', physical_key)
        if (not isinstance(rows, list) or len(rows) != 1 or not isinstance(rows[0], str) or
                not rows[0].startswith('oasis-aes256gcm-gzip-v2:')):
            raise RuntimeError('The managed Upstash engine did not return the encrypted owner holon.')
        return {'recordId': record_id, 'nativeEncryptedRows': 1}

    def cleanup(self):
        keys = set()
        seen = set()
        cursor = '0'
        for _ in range(16):
            if cursor in seen:
                raise RuntimeError('The owned Upstash cleanup cursor repeated.')
            seen.add(cursor)
            page, _ = self.call('SCAN', cursor, 'MATCH', 'oasis/private/v1/*', 'COUNT', '64')
            if not isinstance(page, list) or len(page) != 2 or not isinstance(page[1], list):
                raise RuntimeError('The owned Upstash cleanup received an invalid SCAN page.')
            cursor = str(page[0])
            if not cursor.isascii() or not cursor.isdecimal():
                raise RuntimeError('The owned Upstash cleanup cursor was invalid.')
            for key in page[1]:
                if not isinstance(key, str) or not re.fullmatch(r'oasis/private/v1/[a-f0-9]{64}', key):
                    raise RuntimeError('The owned Upstash cleanup received an unexpected key.')
                keys.add(key)
            if len(keys) > 128:
                raise RuntimeError('The owned Upstash test key budget was exceeded.')
            if cursor == '0':
                break
        else:
            raise RuntimeError('The owned Upstash cleanup exceeded its page budget.')
        sync = None
        if keys:
            removed, sync = self.call('DEL', *sorted(keys))
            if removed != len(keys) or not sync:
                raise RuntimeError('The managed Upstash service did not acknowledge all owned key deletions.')
        if self.call('DBSIZE', sync=sync)[0] != 0:
            raise RuntimeError('The owned Upstash scratch database still contains data.')
