"""Write HYPERDRIVE_READINESS.md from HYPERDRIVE_READINESS_FACTS.jsonl and PROVIDER_MATRIX.md roles.

Usage: python -I Scripts/Providers/update_hyperdrive_readiness.py
Facts hold one JSON object per provider. A cell is only trusted as checked when its row has "checked": true.
"""
import json
import re
from pathlib import Path

DOCS = Path(__file__).resolve().parents[2] / 'Docs' / 'WIP' / 'HyperDrive-Providers'

# Current state, from Warp's read of the code on Development (28 December 2026).
COPY = {'MongoDBOASIS', 'SQLLiteDBOASIS', 'Neo4jOASIS', 'AWSOASIS', 'GoogleCloudOASIS', 'SupabaseOASIS',
        'OracleDBOASIS', 'SQLServerDBOASIS', 'IPFSOASIS'}
SAVES = {'MongoDBOASIS', 'SQLLiteDBOASIS', 'Neo4jOASIS'}
READS, VOTES = 2, 0

# Networks where everything written is public, whatever the kind of store: never private data.
PUBLIC = {'BlueSkyOASIS'}

# Not an IOASISStorageProvider: only the HyperDrive sync journal of the Edge Runtime, so it cannot be copied to or take saves.
SYNC_STORE_ONLY = {'EdgeSQLiteOASIS'}

NOTES = [
    'BlueSkyOASIS: a public network, so it can never take private data; last in the rollout.',
    'MinIOOASIS: must still work, but the upstream project is archived ([repository](https://github.com/minio/minio)).',
    'Rollout order for group A once the adapter interface lands: PostgreSQL, PgVector, TimescaleDB, ValKey, Neo4j2, '
    'ArcadeDB, Qdrant, LocalFile, MinIO. Neo4j is done with the first three native providers.',
    'A provider that is safe only with a named setting (see "Survives a crash") must check that setting before it '
    'claims it can take saves.',
    'EdgeSQLiteOASIS: moved out of group A on 28 December 2026. It implements the sync-state store '
    '(IHyperDriveSyncStateStore), not the storage provider interface, so it is left out of the storing total.',
    'StoryProtocolOASIS: kept; the planned move is to Sui ([announcement](https://www.sui.io/blog/data-network-joins-sui-walrus), '
    '[data on Sui](https://docs.datafdn.org/data-on-sui.md)).',
    'XataOASIS: not working: old service closed ([client](https://github.com/xataio/client-ts)).',
    'ReadyPlayerMeOASIS: site not reachable on 28 December 2026.',
]

GROUPS = [
    ('A', 'Atomic write, crash safe, free, real engine in CI: write the adapter and pass the suite'),
    ('B', 'Atomic write, needs an account or has a free limit: adapter plus David\'s list'),
    ('C', 'Atomic write, paid only'),
    ('D', 'Atomic write, but cost, CI route or crash safety not yet confirmed'),
    ('E', 'Public chain or content network: private data only encrypted and only with David\'s yes'),
    ('F', 'Only partly atomic: needs a design check against the interface'),
    ('G', 'Cannot safely take saves (no atomic write, or confirmed writes can be lost): refillable copies only'),
    ('H', 'Atomic write not yet established: read the official pages'),
    ('I', 'Reported unable to hold records: not applicable only once the linked page is checked'),
    ('J', 'Not applicable: not a data store, with an official page'),
    ('K', 'Classed Non-storage today, but the service can hold records (some only partly): needs a decision'),
    ('L', 'Classed Non-storage, no official page opened yet: stays in the total'),
    ('M', 'Not a storage provider: sync journal only, left out of the storing total'),
]


def word(value):
    return str(value or '').strip().lower()


def group(role, fact):
    if fact.get('provider') in SYNC_STORE_ONLY:
        return 'M'
    if role == 'Non-storage':
        if fact.get('can_store'):
            return 'K'
        return 'J' if str(fact.get('na_url') or '').startswith('http') else 'L'
    if fact.get('provider') in PUBLIC:
        return 'E'
    holds, cas, cost, ci = (word(fact.get(k)) for k in ('holds', 'cas', 'cost', 'ci'))
    if holds.startswith('no'):
        return 'I'
    if cas.startswith('no') or word(fact.get('crash_safe')).startswith('no'):
        return 'G'
    if cas.startswith('partly'):
        return 'F'
    if not cas.startswith('yes'):
        return 'H'
    if role in ('EVM', 'Non-EVM chain', 'IPFS/content-addressed'):
        return 'E'
    if word(fact.get('crash_safe')).startswith('unverified'):
        return 'D'
    if cost.startswith('paid'):
        return 'C'
    if 'account' in ci and not ci.startswith('yes') or cost.startswith('free with limit'):
        return 'B'
    if ci.startswith('yes') and cost.startswith('free'):
        return 'A'
    return 'D'


def cell(fact, key):
    text = str(fact.get(key) or 'unverified').replace('|', '/').replace('\n', ' ')
    url = fact.get(key + '_url') or ''
    return f'[{text}]({url})' if url.startswith('http') else text


def main():
    matrix = (DOCS / 'PROVIDER_MATRIX.md').read_text(encoding='utf-8')
    roles = {name: role.strip() for name, role, status in re.findall(
        r'\| \[([^\]]+)\]\([^)]+\) \| ([^|]*)\|[^|]*\|([^|]*)\|', matrix) if status.strip() != 'Retired'}
    facts = {}
    for line in (DOCS / 'HYPERDRIVE_READINESS_FACTS.jsonl').read_text(encoding='utf-8').splitlines():
        if line.strip():
            row = json.loads(line)
            facts[row['provider']] = row
    # Providers deleted from the repository stay out even while an older matrix still lists them.
    for gone in ('GaladrielOASIS', 'ZapperOASIS'):
        roles.pop(gone, None)
    missing = sorted(set(roles) - set(facts))
    if missing:
        raise SystemExit(f'No facts for: {missing}')
    unknown = sorted((COPY | SAVES) - set(roles))
    if unknown:
        raise SystemExit(f'Current-state names not in the matrix: {unknown}')
    total = len(roles)
    groups = {key: sorted(n for n, r in roles.items() if group(r, facts[n]) == key) for key, _ in GROUPS}
    shared = sum(word(facts[n].get('shared')) == 'shared' for n in groups['A'])
    checked = sum(bool(facts[n].get('checked')) for n in roles)
    storing = total - len(groups['J']) - len(groups['M'])
    checked_storing = sum(bool(facts[n].get('checked')) for key in groups if key not in ('J', 'M') for n in groups[key])
    out = [
        '# HyperDrive readiness, every provider', '',
        'Generated by `Scripts/Providers/update_hyperdrive_readiness.py`; edit the facts file, not this page.', '',
        '## Done / total', '',
        '| Category | Done |', '|---|---|',
        f'| Being copied to | {len(COPY)}/{storing} |',
        f'| Taking over saves | {len(SAVES)}/{storing} |',
        f'| Taking over reads | {READS}/{storing} |',
        f'| Voting | {VOTES}/{storing} |',
        f'| Facts checked against the official page | {checked_storing}/{storing} |',
        '',
        f'Counted out of the {storing} providers that can, or may, store data. Another {len(groups["J"])} of the {total} '
        'are not applicable, each with an official page (group J), and '
        f'{len(groups["M"])} is not a storage provider (group M); they are not dropped.', '',
        'The current counts are Warp\'s read of the code (28 December 2026). "Ready" will mean passing the shared '
        'conformance suite on a real engine.', '',
        '**How far to trust the facts:** a row counts as checked only when holding data, atomic write, cost and '
        'CI route were each read on an official page (other cells may not be). Unchecked rows come from search '
        'summaries and are leads, not proof. A provider counts as not applicable only in group J; '
        'those pages were read through a summarising fetch tool.', '',
        '## Notes', '', *[f'- {note}' for note in NOTES], '',
        '## Groups, closest to ready first', '',
    ]
    for key, title in GROUPS:
        names = groups[key]
        out += [f'### {key}. {title} ({len(names)}/{total if key == "J" else storing})', '', ', '.join(names) or 'None.', '']
    completeness = (DOCS.parents[1] / 'Devs' / 'Provider-Completeness-Matrix.md').read_text(encoding='utf-8')
    block = completeness.split('## Stub methods by provider', 1)[1].split('## N/A verdicts', 1)[0]
    basic = re.compile(r'(Save|Load|Delete)(Soft)?(Holon|AllHolons)|DeleteHolon')
    out += ['## Why the non-storage providers are not applicable or need a decision', '']
    for key in ('J', 'K', 'L'):
        for n in groups[key]:
            f = facts[n]
            url = str(f.get('na_url') or '')
            link = f' ([page]({url}))' if url.startswith('http') else ''
            out.append(f'- {n} ({key}): {str(f.get("na_reason") or "no reason recorded").strip()}{link}')
    out.append('')
    out += ['## Group A by reach', '',
            f'Shared by several services: {shared}/{len(groups["A"])}. The rest are tied to one machine: they can take '
            'over for their own node only.', '']
    out += ['## Missing basic operations', '',
            'Data stores whose static audit still shows a stub for saving, loading or deleting holons. The revision '
            'check is missing from every provider except the three under "Taking over saves"; the new record-store '
            'adapter supplies it.', '']
    for name, methods in re.findall(r'- \*\*([^*]+)\*\*: (.*)', block):
        stubs = [m for m in methods.split(', ') if basic.match(m)]
        if stubs and roles.get(name, 'Non-storage') != 'Non-storage':
            out.append(f'- {name} (group {group(roles[name], facts[name])}): {", ".join(stubs)}')
    out.append('')
    out += ['## Facts', '',
            '| Provider | Group | Holds data | Atomic write | Transactions | Change feed | Durable | Cost | Real engine in CI | Survives a crash | Shared or one machine |',
            '|---|---|---|---|---|---|---|---|---|---|---|']
    for key, _ in GROUPS:
        for n in groups[key]:
            f = facts[n]
            out.append('| ' + ' | '.join([n, key] + [cell(f, k) for k in (
                'holds', 'cas', 'tx', 'feed', 'durable', 'cost', 'ci', 'crash_safe', 'shared')]) + ' |')
    (DOCS / 'HYPERDRIVE_READINESS.md').write_text('\n'.join(out) + '\n', encoding='utf-8', newline='\n')
    print({k: len(v) for k, v in groups.items()}, total)


if __name__ == '__main__':
    main()
