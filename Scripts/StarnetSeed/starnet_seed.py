#!/usr/bin/env python3
"""Seed STARNET with OASIS's own base content through the WEB5 STAR API.

Puts the runtimes (OASIS, STAR, Edge), the OGames (ODOOM, OQuake, Our World and every
other game in OASIS Omniverse/OGames), shared libraries, cross-game keys and cross-game
quests into STARNET after a database wipe or on a fresh environment.

Everything goes through the normal WEB5 routes (POST /api/<kind>/create, then
POST /api/<kind>/{id}/publish), so the STAR managers store holons as usual. Nothing
writes to a database directly.

Idempotent: entries are matched by name (case-insensitive) against what the avatar
can already see. An existing published entry is skipped, an existing unpublished one
is published, and only missing entries are created. A second run changes nothing.

Credentials come from STARNET_SEED_USERNAME / STARNET_SEED_PASSWORD or hidden input.
The script never prints them or the token.

Usage:
  python3 Scripts/StarnetSeed/starnet_seed.py --env dev
  python3 Scripts/StarnetSeed/starnet_seed.py --base-url http://127.0.0.1:5001 --dry-run
Production needs --env live --i-have-davids-approval.
"""
import argparse
import getpass
import json
import os
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

ENVIRONMENTS = {
    'dev': 'https://dev.api.starnet.oasisomniverse.one',
    'staging': 'https://staging.api.starnet.oasisomniverse.one',
    'live': 'https://api.starnet.oasisomniverse.one',
}
DEFAULT_SEED = Path(__file__).resolve().parent / 'seed' / 'starnet-seed.json'
# A cold Railway service can take a while to wake; keep the client timeout above that.
TIMEOUT_SECONDS = 180


class SeedError(Exception):
    pass


def load_seed(path):
    data = json.loads(Path(path).read_text(encoding='utf-8'))
    if data.get('schemaVersion') != 1:
        raise SeedError('Unsupported seed schemaVersion.')
    seen = set()
    for kind in data['kinds']:
        if not kind.get('kind') or not isinstance(kind.get('items'), list):
            raise SeedError('Every kind needs a kind name and an items list.')
        names = set()
        for item in kind['items']:
            name = (item.get('name') or '').strip()
            if not name or not (item.get('description') or '').strip():
                raise SeedError(f"Every {kind['kind']} item needs a name and a description.")
            if name.lower() in names:
                raise SeedError(f"Duplicate {kind['kind']} name: {name}")
            names.add(name.lower())
        if kind['kind'] in seen:
            raise SeedError(f"Duplicate kind: {kind['kind']}")
        seen.add(kind['kind'])
    return data


def find_token(value):
    """Return the first jwtToken anywhere in a WEB4/WEB5 authenticate response."""
    if isinstance(value, dict):
        for key, inner in value.items():
            if key.lower() == 'jwttoken' and isinstance(inner, str) and inner:
                return inner
            found = find_token(inner)
            if found:
                return found
    elif isinstance(value, list):
        for inner in value:
            found = find_token(inner)
            if found:
                return found
    return None


def result_list(payload):
    result = payload.get('result') if isinstance(payload, dict) else None
    return result if isinstance(result, list) else []


def is_published(entry):
    dna = entry.get('starnetdna') or entry.get('STARNETDNA') or entry.get('starNETDNA') or {}
    if isinstance(dna, dict):
        for key in ('publishedOnSTARNET', 'PublishedOnSTARNET', 'publishedOnStarnet'):
            if dna.get(key):
                return True
    for key in ('publishedOnSTARNET', 'isPublished', 'published'):
        if entry.get(key):
            return True
    return False


class StarClient:
    def __init__(self, base_url, log=print):
        self.base_url = base_url.rstrip('/')
        self.token = None
        self.log = log

    def request(self, method, path, body=None):
        data = None if body is None else json.dumps(body).encode('utf-8')
        headers = {'Accept': 'application/json'}
        if data is not None:
            headers['Content-Type'] = 'application/json'
        if self.token:
            headers['Authorization'] = 'Bearer ' + self.token
        req = urllib.request.Request(self.base_url + path, data=data, method=method, headers=headers)
        started = time.monotonic()
        try:
            with urllib.request.urlopen(req, timeout=TIMEOUT_SECONDS) as response:
                text = response.read().decode('utf-8', 'replace')
        except urllib.error.HTTPError as error:
            text = error.read().decode('utf-8', 'replace')
            raise SeedError(f'{method} {path} returned HTTP {error.code}: {text[:400]}') from None
        except urllib.error.URLError as error:
            raise SeedError(f'{method} {path} failed after {time.monotonic() - started:.0f} s: {error.reason}') from None
        payload = json.loads(text) if text.strip() else {}
        if isinstance(payload, dict) and payload.get('isError'):
            raise SeedError(f"{method} {path} failed: {payload.get('message')}")
        return payload

    def authenticate(self, username, password):
        self.log('Signing in (the first call can take about 30 s while a sleeping service wakes)...')
        payload = self.request('POST', '/api/avatar/authenticate', {'username': username, 'password': password})
        self.token = find_token(payload)
        if not self.token:
            raise SeedError('Sign-in returned no token. Check the avatar name, password and that it is verified.')


def create_body(kind, item):
    if kind.get('createMode') == 'quest':
        return {
            'name': item['name'],
            'description': item['description'],
            'gameSource': item.get('gameSource', ''),
            'objectiveCompletionOrder': item.get('objectiveCompletionOrder', 'AnyOrder'),
            'objectives': item.get('objectives', []),
        }
    body = {'name': item['name'], 'description': item['description'], 'sourceFolderPath': ''}
    if kind.get('holonSubType'):
        body['holonSubType'] = kind['holonSubType']
    return body


PUBLISH_BODY = {'sourcePath': '', 'launchTarget': '', 'publishPath': '', 'edit': False,
                'registerOnSTARNET': True, 'generateBinary': False, 'uploadToCloud': False}


def seed(client, data, dry_run=False, only=None, log=print):
    """Create and publish every missing entry. Returns a per-kind report."""
    report = []
    for kind in data['kinds']:
        name = kind['kind']
        if only and name not in only:
            continue
        log(f'Loading existing {name}...')
        existing = {}
        for entry in result_list(client.request('GET', f'/api/{name}')):
            key = (entry.get('name') or '').strip().lower()
            if key and key not in existing:
                existing[key] = entry
        for item in kind['items']:
            row = {'kind': name, 'name': item['name']}
            entry = existing.get(item['name'].lower())
            if entry and is_published(entry):
                row['action'] = 'skipped (already published)'
                row['id'] = entry.get('id')
            elif dry_run:
                row['action'] = 'would publish' if entry else 'would create and publish'
                row['id'] = entry.get('id') if entry else None
            else:
                if not entry:
                    log(f"Creating {name[:-1]} {item['name']}...")
                    created = client.request('POST', f'/api/{name}/create', create_body(kind, item))
                    entry = created.get('result') if isinstance(created, dict) else None
                    if not isinstance(entry, dict) or not entry.get('id'):
                        raise SeedError(f"Creating {item['name']} returned no id.")
                    row['action'] = 'created and published'
                else:
                    row['action'] = 'published (existed unpublished)'
                log(f"Publishing {item['name']}...")
                client.request('POST', f"/api/{name}/{entry['id']}/publish", PUBLISH_BODY)
                row['id'] = entry['id']
            report.append(row)
            log(f"  {row['kind']}: {row['name']} - {row['action']}")
    return report


def changed(report):
    return [row for row in report if not row['action'].startswith('skipped')]


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    target = parser.add_mutually_exclusive_group(required=True)
    target.add_argument('--env', choices=sorted(ENVIRONMENTS))
    target.add_argument('--base-url', help='WEB5 STAR API base URL, for example a disposable test host.')
    parser.add_argument('--seed', default=str(DEFAULT_SEED))
    parser.add_argument('--only', nargs='*', help='Seed only these kinds, for example games runtimes.')
    parser.add_argument('--dry-run', action='store_true', help='Report what would change; write nothing.')
    parser.add_argument('--expect-no-changes', action='store_true', help='Fail if anything was created or published.')
    parser.add_argument('--report', help='Write the JSON report to this file.')
    parser.add_argument('--i-have-davids-approval', action='store_true', help='Required for --env live.')
    args = parser.parse_args(argv)

    if args.env == 'live' and not args.i_have_davids_approval:
        parser.error('Seeding production needs David\'s own yes; pass --i-have-davids-approval once he has given it.')
    base_url = ENVIRONMENTS[args.env] if args.env else args.base_url
    data = load_seed(args.seed)
    username = os.environ.get('STARNET_SEED_USERNAME') or input('Avatar username: ')
    password = os.environ.get('STARNET_SEED_PASSWORD') or getpass.getpass('Avatar password: ')

    client = StarClient(base_url)
    try:
        client.authenticate(username, password)
        report = seed(client, data, dry_run=args.dry_run, only=set(args.only) if args.only else None)
    except SeedError as error:
        print(f'FAILED: {error}', file=sys.stderr)
        return 1
    diff = changed(report)
    print(f'Done: {len(report) - len(diff)}/{len(report)} already in STARNET, {len(diff)} changed.')
    if args.report:
        Path(args.report).write_text(json.dumps({'baseUrl': base_url, 'items': report}, indent=2), encoding='utf-8')
    if args.expect_no_changes and diff:
        print('FAILED: expected no changes on this run.', file=sys.stderr)
        return 2
    return 0


if __name__ == '__main__':
    sys.exit(main())
