#!/usr/bin/env python3
"""Fail on any skipped or not-run test that is not explained in allowed-skips.json.

Usage: check_skips.py <results directory>. Reads every .trx under it; no results at all is also a failure.
"""
import json
import pathlib
import sys
import xml.etree.ElementTree as ET

RAN = {'Passed', 'Failed'}


def unexplained(results, allowed):
    files = sorted(pathlib.Path(results).rglob('*.trx'))
    if not files:
        return ['no test results found'], []
    bad, explained = [], []
    for path in files:
        for result in ET.parse(path).getroot().iterfind('.//{*}UnitTestResult'):
            if result.get('outcome') in RAN:
                continue
            name = result.get('testName', '')
            reason = next((why for test, why in allowed.items() if name == test or name.endswith('.' + test)), None)
            (explained if reason else bad).append(f'{name}: {reason}' if reason else name)
    return bad, explained


def main():
    allowed = json.loads(pathlib.Path(__file__).with_name('allowed-skips.json').read_text(encoding='utf-8'))
    bad, explained = unexplained(sys.argv[1], allowed)
    for line in explained:
        print(f'skipped, explained: {line}')
    for line in bad:
        print(f'::error::skipped without an explanation: {line}')
    sys.exit(1 if bad else 0)


if __name__ == '__main__':
    main()
