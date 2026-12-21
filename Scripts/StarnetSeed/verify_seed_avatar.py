#!/usr/bin/env python3
"""Verify the STARNET seed avatar as a Wizard, without any email.

Signs in as your Wizard avatar (username and password asked with hidden input, never
printed or stored), finds the seed avatar by username and calls WEB4's Wizard-only
POST /api/avatar/{avatarId}/verify.

Usage: python3 Scripts/StarnetSeed/verify_seed_avatar.py --env dev [--seed-username starnet-seed]
"""
import argparse
import getpass
import json
import sys
import urllib.error
import urllib.request

WEB4 = {'dev': 'https://dev.api.web4.oasisomniverse.one', 'staging': 'https://staging.api.web4.oasisomniverse.one'}


def call(method, url, body=None, token=None):
    headers = {'Accept': 'application/json'}
    data = None
    if body is not None:
        data = json.dumps(body).encode()
        headers['Content-Type'] = 'application/json'
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(url, data=data, method=method, headers=headers)
    try:
        with urllib.request.urlopen(request, timeout=180) as response:
            return json.loads(response.read() or b'{}')
    except urllib.error.HTTPError as error:
        text = error.read().decode('utf-8', 'replace')
        try:
            return json.loads(text)
        except ValueError:
            return {'isError': True, 'message': f'HTTP {error.code}: {text[:300]}'}


def inner(payload):
    """WEB4 wraps OASISResult in an HTTP envelope; return the OASISResult."""
    result = payload.get('result') if isinstance(payload, dict) else None
    return result if isinstance(result, dict) and 'isError' in result else payload


def find(value, key):
    if isinstance(value, dict):
        for k, v in value.items():
            if k.lower() == key.lower() and v:
                return v
            found = find(v, key)
            if found:
                return found
    elif isinstance(value, list):
        for v in value:
            found = find(v, key)
            if found:
                return found
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--env', choices=sorted(WEB4), required=True)
    parser.add_argument('--seed-username', default='starnet-seed')
    args = parser.parse_args()
    base = WEB4[args.env]

    username = input('Your Wizard avatar username: ')
    password = getpass.getpass('Your Wizard avatar password (hidden): ')
    print('Signing in (the first call can take about 30 s while a sleeping service wakes)...')
    auth = inner(call('POST', base + '/api/avatar/authenticate', {'username': username, 'password': password}))
    token = find(auth, 'jwtToken')
    if auth.get('isError') or not token:
        print('FAILED to sign in:', auth.get('message'), file=sys.stderr)
        return 1

    print(f'Finding {args.seed_username}...')
    detail = inner(call('GET', f'{base}/api/avatar/get-avatar-detail-by-username/{args.seed_username}', token=token))
    avatar_id = find(detail.get('result'), 'id') if isinstance(detail.get('result'), dict) else None
    if detail.get('isError') or not avatar_id:
        print('FAILED to find the seed avatar:', detail.get('message'), file=sys.stderr)
        return 1

    print(f'Verifying {args.seed_username}...')
    verified = inner(call('POST', f'{base}/api/avatar/{avatar_id}/verify', token=token))
    if verified.get('isError'):
        print('FAILED to verify:', verified.get('message'), file=sys.stderr)
        return 1
    print(f'Done: {args.seed_username} is verified on {args.env}.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
