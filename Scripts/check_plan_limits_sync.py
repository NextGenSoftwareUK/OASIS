#!/usr/bin/env python3
"""Checks that the docs and sites quote the plan limits and karma multipliers WEB4 enforces.

  python3 Scripts/check_plan_limits_sync.py [--site <Web6Site checkout>] [--web6 <OASIS-WEB6 checkout>]

Source of truth: SubscriptionUsagePolicyProvider.cs. Exits 1 and lists every stale or missing number. OPORTAL needs no check: it shows what WEB4 returns.
"""
import argparse
import html
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
POLICY = 'ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/SubscriptionUsagePolicyProvider.cs'
DOCS = 'Docs/Devs/API Documentation/WEB6/'


def read(base, path):
    with open(os.path.join(base, path), encoding='utf-8-sig') as f:
        return f.read()


def parse(source):
    plans = {}
    for name, monthly, daily, tokens, budget in re.findall(r'"(free|bronze|silver|gold)" => \(([\d_]+), ([\d_]+), ([\d_]+)L, ([\d.]+)m\)', source):
        plans[name.capitalize()] = (int(monthly), int(daily), int(tokens), budget)
    karma = [(int(k.replace('_', '')), m) for k, m in re.findall(r'>= ([\d_]+) => ([\d.]+)m', source)]
    if len(plans) != 4 or len(karma) != 5:
        sys.exit(f'ERROR: could not read the plans and karma steps from {POLICY}')
    return plans, sorted(karma)


def scaled(daily, multiplier):
    return f'{int(round(daily * float(multiplier))):,}'


def main():
    args = argparse.ArgumentParser()
    args.add_argument('--site')
    args.add_argument('--web6')
    args = args.parse_args()
    plans, karma = parse(read(ROOT, POLICY))
    problems = []

    def need(label, text, *wanted):
        problems.extend(f'{label}: missing "{w}"' for w in wanted if w not in text)

    top = karma[-1][1]
    edges = [0] + [k for k, _ in karma]
    steps = [(f'{low:,} – {edges[i + 1] - 1:,}' if i + 1 < len(edges) else f'{low:,}+', m)
             for i, (low, m) in enumerate(zip(edges, ['1'] + [m for _, m in karma]))]
    rows = [f'| {span} | {m}× |' for span, m in steps]

    need('Quotas', read(ROOT, DOCS + 'WEB6_Quotas_and_Tiers.md'), *rows,
         *(f'| {p} | {a:,} | {d:,} | {t:,} | ${b} |' for p, (a, d, t, b) in plans.items()))
    need('DNA reference', read(ROOT, 'Docs/Devs/OASIS_DNA_Reference.md'), *rows)
    for name in ('WEB6-Getting-Started-Guide.md', 'WEB6_vs_OpenRouter_vs_Hermes.md'):
        need(name, read(ROOT, DOCS + name), f'up to {top}×', *(f'| {a:,} | {d:,} | {t:,} | ${b} |' for a, d, t, b in plans.values()))
    need('AIProviders', read(ROOT, DOCS + 'AIProviders.md'), f'up to {top}× at {karma[-1][0]:,}+')
    need('Railway configuration', read(ROOT, 'Docs/WIP/Subscriptions/SUBSCRIPTION_RAILWAY_CONFIGURATION.md'), *(f'{k:,}→{m}×' for k, m in karma))

    if args.site:
        pricing = re.sub(r'\s+', ' ', html.unescape(re.sub(r'<[^>]+>', ' ', read(args.site, 'pricing.html'))))
        need('Web6Site pricing.html', pricing, f'capped at {top}×',
             *(f'{d:,} calls/day (up to {scaled(d, top)} with karma)' for _, d, _, _ in plans.values()),
             *(f'{span} {m}× ' + ' '.join(scaled(d, m) for _, d, _, _ in plans.values()) for span, m in steps))
        index = read(args.site, 'index.html')
        for k, m in karma:
            short = f'{k // 1000}k' if k >= 1000 else str(k)
            if not re.search(rf'\b{short}(?: karma)? = {re.escape(m)}×', index):
                problems.append(f'Web6Site index.html: missing "{short} = {m}×"')
    if args.web6:
        need('WEB6 sdk-python/README.md', re.sub(r'\s+', ' ', read(args.web6, 'sdk-python/README.md')), *(f' {m}×' for _, m in karma))

    print('\n'.join(problems) if problems else 'Plan limits and karma multipliers are in sync.')
    return 1 if problems else 0


if __name__ == '__main__':
    sys.exit(main())
