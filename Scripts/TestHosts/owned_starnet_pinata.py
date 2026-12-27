"""Own only synthetic Pinata pins made by one dedicated protected test-account run."""

import json
import os
import re
import secrets
import time
from http.client import HTTPException
from uuid import uuid4
from urllib.error import HTTPError, URLError
from urllib.parse import quote
from urllib.request import HTTPRedirectHandler, ProxyHandler, Request, build_opener

API = 'https://api.pinata.cloud'
GATEWAY = 'https://gateway.pinata.cloud'
CID = re.compile(r'[A-Za-z0-9]{40,128}')


def complete_body(response, limit):
    # A proxy response is not a Pinata inventory or an ownership receipt.
    if gateway_header_hint(response.headers):
        raise RuntimeError('Pinata readback was blocked by an intermediary.')
    # A byte range can itself parse as JSON. It cannot establish ownership or absence.
    if response.status != 200 or response.headers.get('Content-Range') is not None:
        raise RuntimeError('Pinata returned a partial response.')
    payload = response.read(limit + 1)
    length = response.headers.get('Content-Length')
    if len(payload) > limit or (length is not None and length.strip() != str(len(payload))):
        raise RuntimeError('Pinata did not return a complete bounded response.')
    return payload


def gateway_header_hint(headers):
    # Treat upstream text as untrusted. Only fixed hints can enter diagnostics.
    if headers.get('cf-mitigated', '').strip().lower() == 'challenge':
        return 'edge-challenge'
    if headers.get('x-mitmproxy-blocked-reason'):
        return 'proxy-denial'


def gateway_denial_hint(error):
    hint = gateway_header_hint(error.headers or {})
    if hint:
        return hint
    try:
        body = error.read(4096)
        # Recognize machine-readable error codes and human messages alike.
        # Do not persist provider text, URLs, headers or account identifiers.
        body = re.sub(rb'([a-z])([A-Z])', rb'\1 \2', body).lower()
        body = re.sub(rb'[_\s-]+', b' ', body)
    except (HTTPException, OSError, ValueError):
        return None
    for category, phrases in (
        ('gateway-key', (b'gateway key', b'gateway token', b'x pinata gateway token', b'gateway access token')),
        ('quota', (b'bandwidth limit', b'rate limit', b'quota exceeded', b'usage limit', b'bandwidth exceeded', b'exceeded your bandwidth')),
        ('content-policy', (b'blocked cid', b'content has been blocked', b'cid is blocked', b'cid blocked', b'content blocked')),
        ('origin-policy', (b'origin not allowed', b'ip address not allowed', b'invalid origin', b'referer not allowed', b'referrer not allowed', b'domain not allowed')),
        ('gateway-disabled', (b'gateway is disabled', b'gateway is paused', b'gateway disabled', b'gateway paused')),
        ('edge-challenge', (b'cf chl ', b'challenge platform')),
        ('edge-response', (b'error 1020', b'cloudflare ray id')),
        ('gateway-restricted', (b'gateway is restricted', b'restricted gateway', b'not pinned to your account', b'gateway restricted', b'not pinned to this gateway')),
        ('account-disabled', (b'account has been suspended', b'account is disabled')),
    ):
        if any(phrase in body for phrase in phrases):
            return category
    return None


def gateway_target(origin):
    if not re.fullmatch(r'https://(?:gateway\.pinata\.cloud|[a-z0-9][a-z0-9-]{0,61}[a-z0-9]\.mypinata\.cloud)', origin):
        raise RuntimeError('Expected a credential-free Pinata test gateway origin.')
    return origin.removeprefix('https://') + ':443'


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *_):
        raise RuntimeError('Pinata fixture may not follow redirects.')


class AmbiguousMetadata(RuntimeError):
    """Conflicting fields cannot prove ownership, even if a retry looks valid."""


def unique_fields(pairs):
    # A second rows array can hide existing pins or make removal look complete.
    fields = dict(pairs)
    if len(fields) != len(pairs):
        raise AmbiguousMetadata('Pinata returned ambiguous JSON fields.')
    return fields


def pinata_json(payload):
    # Use the same UTF-8 and JSON grammar as the browser verification.
    # Python otherwise accepts UTF-16/32 and nonstandard NaN/Infinity tokens.
    def invalid_number(_):
        raise ValueError('Non-JSON number')

    return json.loads(payload.decode('utf-8-sig'), object_pairs_hook=unique_fields,
                      parse_constant=invalid_number)


class OwnedStarnetPinata:
    def __init__(self, run_marker):
        self.credential = os.environ.get('OASIS_STARNET_PINATA_TEST_JWT', '')
        if (os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'oasis_startup_\d+_\d+', run_marker)
                or not re.fullmatch(r'[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+', self.credential)):
            raise RuntimeError('A protected dedicated Pinata test-account JWT is required.')
        self.configured_gateway = os.environ.get('OASIS_STARNET_PINATA_TEST_GATEWAY')
        self.account_gateway_id = None
        self.gateway = self.configured_gateway or GATEWAY
        # Pinata's dashboard gives the domain without the scheme. Validate the
        # resulting origin before passing it to either WEB4 or the proxy.
        if '://' not in self.gateway:
            self.gateway = 'https://' + self.gateway
        gateway_target(self.gateway)
        self.marker = 'starnet-' + run_marker + '-' + secrets.token_hex(12)
        self.title_ids = {kind: str(uuid4()) for kind in ('NFT', 'GeoNFT')}
        self.opener = build_opener(ProxyHandler({}), NoRedirect())
        self.baseline = set()
        self.unpinned = 0
        self.removed_types = set()
        self.remaining = None
        self.unverified = 0

    def browser_environment(self):
        # Pass the validated origin even if the dashboard supplied only a domain.
        return {
            'OASIS_STARNET_PINATA_TEST_GATEWAY': self.gateway,
            'OASIS_STARTUP_STARNET_PINATA_TITLE_MARKER': self.marker,
            **{'OASIS_STARTUP_STARNET_PINATA_' + kind.upper() + '_ID': title_id
               for kind, title_id in self.title_ids.items()},
        }

    @property
    def connection(self):
        return API + '?jwt=' + quote(self.credential, safe='') + '&gateway=' + quote(self.gateway, safe='')

    def api(self, path, method='GET'):
        request = Request(API + path, method=method, headers={'Authorization': 'Bearer ' + self.credential, 'Accept': 'application/json'})
        with self.opener.open(request, timeout=15) as response:
            if method == 'DELETE':
                return response.status
            try:
                return pinata_json(complete_body(response, 16 * 1024 * 1024))
            except (ValueError, RecursionError):
                raise RuntimeError('Pinata did not return a valid API response.') from None

    def pinned(self):
        result = set()
        for page in range(10):
            reply = self.api('/data/pinList?status=pinned&pageLimit=1000&includeCount=false&pageOffset=' + str(page * 1000))
            rows = reply.get('rows') if isinstance(reply, dict) else None
            if not isinstance(rows, list):
                raise RuntimeError('Pinata did not return the expected account pin inventory.')
            for row in rows:
                cid = row.get('ipfs_pin_hash') if isinstance(row, dict) else None
                if not isinstance(cid, str) or not CID.fullmatch(cid) or cid in result:
                    raise RuntimeError('Pinata did not return an unambiguous native CID inventory.')
                result.add(cid)
            if len(rows) < 1000:
                return result
        raise RuntimeError('The protected test-account pin inventory exceeds its bounded scan.')

    def contains_marker(self, cid):
        if not CID.fullmatch(cid):
            raise RuntimeError('Invalid native Pinata content identifier.')
        with self.opener.open(Request(self.gateway + '/ipfs/' + cid, headers={'Accept': 'application/json'}), timeout=15) as response:
            payload = complete_body(response, 2 * 1024 * 1024)

        try:
            value = pinata_json(payload)
        except (ValueError, RecursionError):
            # A truncated response cannot establish that a candidate is foreign.
            raise RuntimeError('Pinata gateway did not return complete metadata.') from None
        if not isinstance(value, dict) or value.get('description') != 'Owned STARNET mint verification ' + self.marker:
            return False
        for kind, title_id in self.title_ids.items():
            if value.get('title') == f'Track 11 private {kind} {title_id}':
                return kind
        return False

    def __enter__(self):
        # Only fixed stage names and HTTP status codes may enter CI diagnostics.
        self.preflight = {'stage': 'authentication', 'gateway': 'public' if self.gateway == GATEWAY else 'dedicated'}
        authentication = self.api('/data/testAuthentication')
        if not isinstance(authentication, dict) or not isinstance(authentication.get('message'), str):
            raise RuntimeError('The protected Pinata test account did not authenticate.')
        self.preflight['stage'] = 'inventory'
        self.baseline = self.pinned()
        self.preflight['stage'] = 'gateway' if self.baseline else 'empty-inventory'
        # Confirm that the runner can read this test account before creating additional pins.
        if not self.baseline:
            return self
        return self.check_gateway()

    def check_gateway(self):
        # Some gateways allow HEAD but reject the GET used for verification and cleanup.
        # Read one byte only. The baseline pin may be unrelated to this run.
        # A stale CID can fail even when another pin on the same account is readable.
        # Limit discovery to two inventory entries and stop on any explicit access denial.
        denied = False
        for cid in sorted(self.baseline)[:2]:
            reason = self.probe_pin(cid)
            denied = denied or reason == 'HTTP 403'
            if reason is None:
                self.preflight['stage'] = 'readable'
                return self
            if (reason not in ('HTTP 403', 'HTTP 404') or
                    self.preflight['gateway'] + 'DenialHint' in self.preflight):
                break
        # Keep the denial signal even if the other baseline CID was stale.
        if denied and reason == 'HTTP 404':
            reason = 'HTTP 403'
        if reason == 'HTTP 403' and self.gateway == GATEWAY and not self.configured_gateway:
            self.preflight['stage'] = 'gateway-discovery'
            if self.select_account_gateway():
                self.preflight.update(stage='gateway', gateway='dedicated')
                return self.check_gateway()
        if reason == 'HTTP 403' and self.account_gateway_id:
            self.describe_gateway_policies()
        self.preflight['failure'] = reason
        mode = self.preflight['gateway']
        raise RuntimeError(f'Pinata test gateway cannot read account pins ({mode}, {reason}). No new pins created.')

    def probe_pin(self, cid):
        request = Request(self.gateway + '/ipfs/' + cid, headers={'Accept': 'application/json'})
        for delay in (0, 1, 2):
            if delay:
                time.sleep(delay)
            try:
                with self.opener.open(request, timeout=15) as response:
                    # An intermediary can return a challenge page with HTTP 200.
                    hint = gateway_header_hint(response.headers)
                    if hint:
                        self.preflight[self.preflight['gateway'] + 'DenialHint'] = hint
                        return 'invalid response'
                    # A partial gateway response cannot support the later ownership check.
                    if response.status == 200 and response.headers.get('Content-Range') is None and response.read(1):
                        return None
                    reason = 'incomplete response'
                    break
            except HTTPError as error:
                if error.code == 403:
                    hint = gateway_denial_hint(error)
                    if hint:
                        self.preflight[self.preflight['gateway'] + 'DenialHint'] = hint
                error.close()
                reason = f'HTTP {error.code}'
                if error.code not in (408, 429, 500, 502, 503, 504):
                    break
            except (URLError, HTTPException, OSError):
                reason = 'connection failed'
        return reason if re.fullmatch(r'HTTP [1-5][0-9]{2}|connection failed|incomplete response', reason) else 'invalid response'

    def select_account_gateway(self):
        # Never replace an explicit gateway, guess between domains or forward the JWT.
        if self.gateway != GATEWAY or self.configured_gateway:
            return False
        reply = self.api('/v3/ipfs/gateways')
        data = reply.get('data') if isinstance(reply, dict) else None
        rows = data.get('rows') if isinstance(data, dict) else None
        if not isinstance(rows, list) or len(rows) != 1 or not isinstance(rows[0], dict):
            return False
        domain = rows[0].get('domain')
        restriction = rows[0].get('restrict')
        if not isinstance(domain, str) or not re.fullmatch(r'[a-z0-9][a-z0-9-]{0,61}[a-z0-9]', domain):
            return False
        origin = f'https://{domain}.mypinata.cloud'
        gateway_target(origin)
        if isinstance(restriction, bool):
            self.preflight['accountGatewayRestrict'] = restriction
        gateway_id = rows[0].get('id')
        if isinstance(gateway_id, str) and re.fullmatch(r'[a-fA-F0-9]{8}(?:-[a-fA-F0-9]{4}){3}-[a-fA-F0-9]{12}', gateway_id):
            self.account_gateway_id = gateway_id
        self.gateway = origin
        return True

    def describe_gateway_policies(self):
        # The details response can contain credentials. Record only policy types,
        # never the values, and never change the gateway or authenticate to it.
        try:
            reply = self.api('/v3/gateways/' + self.account_gateway_id)
        except (HTTPException, OSError, RuntimeError, ValueError):
            return  # An optional diagnostic must not mask the original denial.
        data = reply.get('data') if isinstance(reply, dict) else None
        if (not isinstance(data, dict) or data.get('id') != self.account_gateway_id or
                self.gateway != f"https://{data.get('domain')}.mypinata.cloud"):
            return
        settings = data.get('settings')
        policies = settings.get('restriction_policies') if isinstance(settings, dict) else None
        if not isinstance(policies, dict):
            return
        kinds = {'accessTokens': 'key', 'allowedHosts': 'host', 'allowedIPAddresses': 'ip'}
        active = [label for field, label in kinds.items()
                  if isinstance(policies.get(field), list) and policies[field]]
        if active or all(policies.get(field) == [] for field in kinds):
            self.preflight['accountGatewayPolicies'] = active

    def __exit__(self, *_):
        # Diff the account inventory and check the synthetic run marker in the content before unpinning.
        # A concurrent or pre-existing pin must never be deleted.
        # Pin inventory and gateway content can become visible independently.
        # Retry discovery as well as reads. Never repeat a successful classification.
        checked, pending, owned = set(), set(), {}
        inventory_ok = False
        failures = {}
        ambiguous = set()
        discovery_attempted = False

        def classify(candidates):
            nonlocal discovery_attempted
            for cid in candidates.copy():
                try:
                    kind = self.contains_marker(cid)
                except AmbiguousMetadata:
                    candidates.remove(cid)
                    checked.add(cid)
                    ambiguous.add(cid)
                    continue
                except (HTTPException, HTTPError, URLError, OSError, RuntimeError) as error:
                    reason = f'HTTP {error.code}' if isinstance(error, HTTPError) else type(error).__name__
                    failures[reason] = failures.get(reason, 0) + 1
                    if isinstance(error, HTTPError):
                        error.close()
                        # A public GET can fail after preflight, including on the first
                        # upload to an empty account. Retry the same marker check on
                        # the account gateway during cleanup only, never another mint.
                        if error.code == 403 and not discovery_attempted:
                            discovery_attempted = True
                            try:
                                self.select_account_gateway()
                            except (HTTPException, HTTPError, URLError, OSError, RuntimeError, ValueError):
                                failures['gateway discovery'] = 1
                    continue
                candidates.remove(cid)
                checked.add(cid)
                if kind:
                    owned[cid] = kind

        def remove(cids):
            for cid in cids:
                try:
                    if self.api('/pinning/unpin/' + cid, method='DELETE') in (200, 202, 204):
                        self.unpinned += 1
                        self.removed_types.add(owned[cid])
                except (HTTPException, HTTPError, URLError, OSError, RuntimeError):
                    continue

        for delay in (0, 1, 2, 4, 8):
            if delay:
                time.sleep(delay)
            try:
                pending.update(self.pinned() - self.baseline - checked)
                inventory_ok = True
            except (HTTPException, HTTPError, URLError, OSError, RuntimeError, ValueError):
                inventory_ok = False
            classify(pending)
            if inventory_ok and not pending and {'NFT', 'GeoNFT'} <= set(owned.values()):
                break
        remove(owned)
        # A 202 only accepts the removal. A duplicate upload may first appear
        # during readback. Require the same title and marker for late arrivals,
        # never retry a DELETE, and always re-read after another removal.
        # Keep retrying earlier unreadable pins while they are still in inventory.
        for delay in (0, 1, 2, 4, 8):
            if delay:
                time.sleep(delay)
            try:
                snapshot = self.pinned()
            except (HTTPException, HTTPError, URLError, OSError, RuntimeError, ValueError):
                self.remaining = None
                continue
            pending.update(snapshot - self.baseline - checked)
            previous = set(owned)
            classify(pending & snapshot)
            pending.difference_update(checked)
            remove(owned.keys() - previous)
            # Missing baseline entries can indicate an incomplete inventory.
            # Retry the read, never the DELETE, before claiming cleanup.
            if not self.baseline.issubset(snapshot):
                self.remaining = None
                continue
            self.remaining = len(owned.keys() & snapshot)
            if not self.remaining and not pending:
                break
        self.unverified = len(pending | ambiguous)
        if not inventory_ok or self.remaining != 0 or self.unverified or self.unpinned != len(owned):
            raise RuntimeError('The owned Pinata cleanup could not verify every candidate and removal. '
                               f'Inventory={inventory_ok}, pending={self.unverified}, matched={len(owned)}, '
                               f'unpinned={self.unpinned}, remaining={self.remaining}, gateway failures={failures}')
        if len(owned) != len(set(owned.values())):
            raise RuntimeError('Pinata returned multiple owned pins for one mint action. All owned pins removed.')

    def proof(self):
        return {'ownedUnpinned': self.unpinned, 'ownedRemaining': self.remaining, 'unverifiedCandidates': self.unverified,
                'bothMetadataTypes': self.removed_types == {'NFT', 'GeoNFT'}}
