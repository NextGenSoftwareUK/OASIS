#!/usr/bin/env python3
"""Run every built provider TestHarness console program and classify the outcome.

Intended to run inside a network namespace that only has loopback, so a harness can never reach (or write to) a
real remote service. Harness programs print OASISResult messages and usually exit 0 even when an operation failed,
so a pass needs all of: exit code 0, no failure text, and a save and a load that each report success. Activation is
counted separately, because a provider can activate without ever proving it can store anything.
"""
import csv
import glob
import os
import re
import subprocess
import sys

TIMEOUT = int(os.environ.get('HARNESS_TIMEOUT', '45'))
ERROR = re.compile(r'unhandled exception|\bexception\b|\berror\b|\bfail\b|\bfailed\b|\bfailure\b|unable to|could not|refused', re.I)
NETWORK = re.compile(r'network is unreachable|connection refused|name or service not known|temporary failure in name resolution'
                     r'|no such host|nodename nor servname|cannot assign requested address|SocketException|HttpRequestException'
                     r'|error making request|broken pipe|fetch failed|resource temporarily unavailable|failed to connect|unable to connect|failed to download', re.I)
CONFIG = re.compile(r'is required|not set|missing|environment variable|must (be )?(set|provide|configure)|api ?key|private key|connection string'
                    r'|requires an? |requires explicit |needs the |credentials|\+code|\bset [A-Z][A-Z0-9]*_[A-Z0-9_]+', re.I)


def harness_timeout(short):
    """HARNESS_TIMEOUT, or HARNESS_TIMEOUT_<NAME> for a chain whose every write waits for a finalised transaction."""
    return int(os.environ.get('HARNESS_TIMEOUT_' + short.upper(), TIMEOUT))


def harnesses():
    for project in sorted(glob.glob('Providers/*/TestProjects/*TestHarness/*.csproj')):
        folder = os.path.dirname(project)
        configs = glob.glob(os.path.join(folder, 'bin', 'Debug', 'net*', '*.runtimeconfig.json'))
        dll = configs[0].replace('.runtimeconfig.json', '.dll') if configs else None
        yield os.path.basename(folder), dll


def run(dll, timeout=TIMEOUT):
    import pty  # POSIX only; imported here so the classifier can be tested anywhere.

    # Many harnesses end with Console.ReadKey, which needs a terminal; give them one with Enter already typed.
    terminal, stdin = pty.openpty()
    os.write(terminal, b'\r' * 64)
    try:
        done = subprocess.run(['dotnet', os.path.basename(dll)], cwd=os.path.dirname(dll), stdin=stdin,
                              capture_output=True, timeout=timeout)
        return done.returncode, (done.stdout + done.stderr).decode('utf-8', 'replace')
    except subprocess.TimeoutExpired as expired:
        return 'timeout', ((expired.stdout or b'') + (expired.stderr or b'')).decode('utf-8', 'replace')
    finally:
        os.close(stdin)
        os.close(terminal)


# What a harness prints when an operation really succeeded. Reaching the end ("Done", "Test completed") is not proof.
SUCCESS = re.compile(r'^\s*PASS\b|\bResult: Success\b|\bchecks passed\b|\bTests Completed Successfully\b|\bactivated successfully\b', re.M)
ACTIVATED = re.compile(r'^\s*PASS\b[:\s].*\bactivat|\bActivation Result: Success\b|\bactivated successfully\b', re.M | re.I)
SAVED = re.compile(r'^\s*PASS\b[:\s]+save\b|\bSave (?:Avatar |Holon )?Result: Success\b', re.M | re.I)
LOADED = re.compile(r'^\s*PASS\b[:\s]+load\b|\bLoad (?:Avatar |Holon )?Result: Success\b', re.M | re.I)
# A conformance harness that reports its whole storage check in one line.
STORAGE_CHECKS = re.compile(r'\bnative avatar, holon and search checks passed\b')
# A caught and printed .NET exception, such as "System.FormatException: ...".
EXCEPTION = re.compile(r'\b\w+Exception\b\s*:')


# Which providers store records is recorded in the provider matrix; harnesses of non-storage providers cannot do a round trip.
MATRIX = 'Docs/WIP/HyperDrive-Providers/PROVIDER_MATRIX.md'
MATRIX_ROW = re.compile(r'^\| \[([^\]]+)\]\([^)]*\) \| ([^|]+?) \|', re.M)
# Harness projects that do not test a provider at all.
NOT_PROVIDERS = ('AllProviders', 'NextGenSoftware.OASIS.API.Core.ARC.Membrane', 'NextGenSoftware.OASIS.API.Core.Apollo.Server')


# Providers whose service no longer exists are marked "Retired <date>: <reason>" in the matrix; nothing remains to test against.
RETIRED_ROW = re.compile(r'^\| \[([^\]]+)\]\([^)]*\) \|.*\| Retired \d{4}-\d{2}-\d{2}:', re.M)


def not_applicable(matrix_text):
    roles = MATRIX_ROW.findall(matrix_text)
    return (set(NOT_PROVIDERS) | {name for name, role in roles if role.startswith('Non-storage')}
            | set(RETIRED_ROW.findall(matrix_text)))


def round_trip(output):
    return bool(STORAGE_CHECKS.search(output) or (SAVED.search(output) and LOADED.search(output)))


def activates(output):
    """Activation succeeded, whatever happened afterwards."""
    return bool(ACTIVATED.search(output)) or round_trip(output)


def classify(code, output):
    errors = [line.strip() for line in output.splitlines() if ERROR.search(line) or EXCEPTION.search(line)]
    # A bare status line says nothing; report the explanation that follows it.
    if len(errors) > 1 and re.fullmatch(r'activation result: failed', errors[0], re.I):
        errors = errors[1:]
    first = errors[0] if errors else ''
    if code == 0 and not first:
        if round_trip(output):
            return 'pass', ''
        if SUCCESS.search(output):
            return 'no-round-trip', (output.strip().splitlines() or [''])[-1]
        if NETWORK.search(output):
            return 'needs-backend', ''
        if CONFIG.search(output):
            return 'needs-config', ''
        return 'no-proof', (output.strip().splitlines() or ['(no output)'])[-1]
    if NETWORK.search(output):
        return 'needs-backend', first
    if CONFIG.search(first):
        return 'needs-config', first
    if code == 'timeout':
        return 'timeout', first or (output.strip().splitlines() or [''])[-1]
    if code != 0:
        return 'crash', first or (output.strip().splitlines() or [''])[-1]
    return 'errors-reported', first


def main(out):
    os.makedirs(os.path.join(out, 'logs'), exist_ok=True)
    rows = []
    with open(MATRIX, encoding='utf-8') as matrix:
        excluded = not_applicable(matrix.read())
    if len(excluded) <= len(NOT_PROVIDERS):
        raise SystemExit('No non-storage providers found in ' + MATRIX)
    # A per-chain job runs only its own harnesses.
    only = set(filter(None, os.environ.get('HARNESS_ONLY', '').split(',')))
    for name, dll in harnesses():
        short = name.replace('NextGenSoftware.OASIS.API.Providers.', '').replace('.TestHarness', '')
        if only and short not in only:
            continue
        if dll is None:
            rows.append((short, 'not-built', '', '', 'no'))
            continue
        code, output = run(dll, harness_timeout(short))
        status, detail = classify(code, output)
        if short in excluded:
            status = 'not-applicable'
        with open(os.path.join(out, 'logs', short + '.log'), 'w', encoding='utf-8') as log:
            log.write(output if len(output) <= 20000 else output[:10000] + '\n...\n' + output[-10000:])
        rows.append((short, status, str(code), detail[:240], 'yes' if activates(output) else 'no'))
        print('%-45s %-16s %s' % (short, status, detail[:160]), flush=True)
    with open(os.path.join(out, 'results.csv'), 'w', newline='', encoding='utf-8') as f:
        writer = csv.writer(f)
        writer.writerow(('harness', 'status', 'exit', 'first_error', 'activates'))
        writer.writerows(rows)
    counts = {}
    for row in rows:
        counts[row[1]] = counts.get(row[1], 0) + 1
    applicable = [row for row in rows if row[1] != 'not-applicable']
    print('\nFULL PASS %d/%d, ACTIVATES %d' % (counts.get('pass', 0), len(applicable), sum(1 for row in applicable if row[4] == 'yes')))
    print('TOTAL %d: %s' % (len(rows), ', '.join('%s=%d' % kv for kv in sorted(counts.items()))))


if __name__ == '__main__':
    main(sys.argv[1])
