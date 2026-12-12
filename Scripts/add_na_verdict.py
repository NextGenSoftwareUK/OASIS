#!/usr/bin/env python3
"""Add a cited N/A verdict to Scripts/provider_na_reasons.json without losing any existing entry.

Why this exists: on 2026-12-06 a hand-written script replaced a provider's whole verdict list and dropped
older entries. The audit only upgrades a method that is still a stub, and an entry without a `source`
marks it unverified, so (1) every provider's verdicts must be appended to, never replaced, and (2) cited
entries must come before uncited ones.

Usage:
  add_na_verdict.py add PROVIDER --audit audit.json --reason TEXT --source URL
      Methods = the provider's methods that the audit json shows as stub or unverified.
  add_na_verdict.py add PROVIDER --methods A,B,C --reason TEXT --source URL
  add_na_verdict.py check [--against GIT_REV]
      Fails if an entry present in GIT_REV (default HEAD) is missing now, or if an uncited entry
      comes before a cited one for the same provider.
"""
import argparse
import json
import os
import subprocess
import sys

PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'provider_na_reasons.json')
RESERVED = ('_ignore', '_demote', '_verified_real', '_fake_backend')


def load():
    with open(PATH, encoding='utf-8') as f:
        return json.load(f)


def key(entry):
    return json.dumps(entry, sort_keys=True)


def entries_of(data, provider):
    value = data.get(provider, [])
    if not isinstance(value, list):
        sys.exit(f'{provider} is not a list of verdicts')
    return value


def problems(data, base=None):
    out = []
    for provider, value in data.items():
        if provider in RESERVED or not isinstance(value, list):
            continue
        seen_uncited = False
        for entry in value:
            cited = bool(entry.get('source'))
            if cited and seen_uncited:
                out.append(f'{provider}: a cited entry comes after an uncited one (move cited entries first)')
                break
            if not cited:
                seen_uncited = True
    if base is not None:
        for provider, value in base.items():
            if provider in RESERVED or not isinstance(value, list):
                continue
            have = {key(e) for e in entries_of(data, provider)}
            for entry in value:
                if key(entry) not in have:
                    out.append(f'{provider}: entry lost: {entry.get("pattern", "")[:80]}')
    return out


def at_rev(rev):
    text = subprocess.check_output(['git', 'show', f'{rev}:Scripts/provider_na_reasons.json'],
                                   cwd=os.path.dirname(PATH) + '/..')
    return json.loads(text)


def cmd_add(args):
    if not args.source or not args.source.startswith('http'):
        sys.exit('--source must be the URL of the official page you read')
    if not args.reason or len(args.reason) < 40:
        sys.exit('--reason must explain what the backend cannot do')
    if args.audit:
        with open(args.audit, encoding='utf-8') as f:
            audit = json.load(f)
        matches = [k for k in audit if k.endswith('.' + args.provider) or k.endswith('/' + args.provider)]
        if len(matches) != 1:
            sys.exit(f'{args.provider}: expected one audit entry, found {len(matches)}')
        methods = sorted(m for m, s in audit[matches[0]].items() if s in ('stub', 'unverified'))
    else:
        methods = [m.strip() for m in args.methods.split(',') if m.strip()]
    if not methods:
        sys.exit('no methods to mark (nothing is stub or unverified)')
    data = load()
    before = {p: [key(e) for e in v] for p, v in data.items() if isinstance(v, list)}
    entry = {'reason': args.reason,
             'pattern': '^(' + '|'.join(methods) + ')$',
             'source': args.source}
    data[args.provider] = [entry] + entries_of(data, args.provider)
    after = {p: [key(e) for e in v] for p, v in data.items() if isinstance(v, list)}
    for p, old in before.items():
        if not set(old) <= set(after.get(p, [])):
            sys.exit(f'refusing to write: would drop an existing entry for {p}')
    with open(PATH, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(data, f, indent=2, ensure_ascii=False)
        f.write('\n')
    print(f'{args.provider}: added 1 entry covering {len(methods)} methods; now {len(data[args.provider])} entries')


def cmd_check(args):
    data = load()
    bad = problems(data, at_rev(args.against))
    for line in bad:
        print('FAIL', line)
    if bad:
        sys.exit(1)
    print('verdicts ok: nothing dropped, cited entries first')


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest='cmd', required=True)
    add = sub.add_parser('add')
    add.add_argument('provider')
    add.add_argument('--audit')
    add.add_argument('--methods')
    add.add_argument('--reason', required=True)
    add.add_argument('--source', required=True)
    chk = sub.add_parser('check')
    chk.add_argument('--against', default='HEAD')
    args = ap.parse_args()
    if args.cmd == 'add':
        if bool(args.audit) == bool(args.methods):
            sys.exit('give exactly one of --audit or --methods')
        cmd_add(args)
    else:
        cmd_check(args)


if __name__ == '__main__':
    main()
