#!/usr/bin/env python3
"""Combine the main harness run with the per-chain jobs: a chain job's row replaces the main run's row.

Usage: merge_harness_results.py <output directory> <main results directory> [<chain results directory> ...]
"""
import collections
import csv
import os
import shutil
import sys


def main(out, base, *chains):
    os.makedirs(os.path.join(out, 'logs'), exist_ok=True)
    rows = {}
    for folder in (base, *chains):
        path = os.path.join(folder, 'results.csv')
        if not os.path.exists(path):
            print('::warning::no results in %s' % folder)
            continue
        with open(path, encoding='utf-8', newline='') as handle:
            for row in csv.DictReader(handle):
                rows[row['harness']] = row
                log = os.path.join(folder, 'logs', row['harness'] + '.log')
                if os.path.exists(log):
                    shutil.copy(log, os.path.join(out, 'logs'))
    if not rows:
        raise SystemExit('No harness results to merge.')
    with open(os.path.join(out, 'results.csv'), 'w', encoding='utf-8', newline='') as handle:
        writer = csv.DictWriter(handle, fieldnames=list(next(iter(rows.values()))))
        writer.writeheader()
        writer.writerows(rows.values())
    counts = collections.Counter(row['status'] for row in rows.values())
    applicable = [row for row in rows.values() if row['status'] != 'not-applicable']
    print('FULL PASS %d/%d, ACTIVATES %d' % (counts['pass'], len(applicable),
                                              sum(row['activates'] == 'yes' for row in applicable)))
    print('TOTAL %d: %s' % (len(rows), ', '.join('%s=%d' % pair for pair in sorted(counts.items()))))


if __name__ == '__main__':
    main(*sys.argv[1:])
