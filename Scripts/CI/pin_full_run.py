#!/usr/bin/env python3
"""Starts the provider workflows that do not start on a shared pin change, and reports how they went.

  pin_full_run.py start [--ref Development] [--force]   start them in small batches, only if the pins changed
  pin_full_run.py report                                 open or update one issue listing those not green
  pin_full_run.py verify --ref release/2026-01-02        exit 1 unless every one passed on that exact commit

Needs the gh CLI and GH_TOKEN. The progress of `start` is kept in --state, which pin-full-run.yml carries from one run
to the next, so a run that stops early is finished by the next one and nothing is silently missed.
"""
import argparse
import hashlib
import json
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]
LIST = ROOT / 'Scripts' / 'CI' / 'pin-full-run.txt'
ENV = 'Docker/oasis-dependency-versions.env'
CORE = 'OASIS Architecture/NextGenSoftware.OASIS.API.Core'
BATCH = 10
QUEUE_LIMIT = 20
QUEUE_WAIT_SECONDS = 300
ISSUE_TITLE = 'Pin full run: provider workflows that are not green'


def run(*args):
    return subprocess.run(args, cwd=ROOT, check=True, capture_output=True, text=True, encoding='utf-8').stdout


def names():
    return LIST.read_text(encoding='utf-8').split()


def pins(ref):
    """Identifies the shared pins at a commit: the manifest and the Core gitlink."""
    text = run('git', 'show', f'{ref}:{ENV}').replace('\r\n', '\n')
    gitlink = run('git', 'ls-tree', ref, CORE).split()[2]
    return hashlib.sha256(f'{text}\n{gitlink}'.encode()).hexdigest()


def pending(state, current, wanted, force):
    """What is still to start: everything for new pins (or when forced), otherwise the unfinished rest."""
    done = state.get('started', []) if state.get('pins') == current and not force else []
    return [name for name in wanted if name not in done], done


def queued(repo):
    return int(run('gh', 'api', f'repos/{repo}/actions/runs?status=queued&per_page=1', '--jq', '.total_count'))


def start(arguments, repo):
    path = pathlib.Path(arguments.state)
    state = json.loads(path.read_text(encoding='utf-8')) if path.exists() else {}
    current = pins(f'origin/{arguments.ref}')
    todo, done = pending(state, current, names(), arguments.force)
    if not todo:
        print('The shared pins have not changed since the last completed full run: nothing to start.')
        return 0
    deadline = time.time() + arguments.hours * 3600
    failed = []
    while todo:
        waiting = queued(repo)
        if waiting > QUEUE_LIMIT:
            if time.time() + QUEUE_WAIT_SECONDS > deadline:
                print(f'::warning::Queue still has {waiting} runs. {len(todo)} workflows not started; the next run resumes them.')
                break
            print(f'Queue has {waiting} runs (limit {QUEUE_LIMIT}): waiting {QUEUE_WAIT_SECONDS // 60} minutes.')
            time.sleep(QUEUE_WAIT_SECONDS)
            continue
        batch, todo = todo[:BATCH], todo[BATCH:]
        for name in batch:
            try:
                run('gh', 'workflow', 'run', f'{name}.yml', '--repo', repo, '--ref', arguments.ref)
                done.append(name)
            except subprocess.CalledProcessError as error:
                failed.append(name)
                print(f'::error::{name} could not be started: {error.stderr.strip()}')
        path.write_text(json.dumps({'pins': current, 'started': done}), encoding='utf-8')
        print(f'Started {len(done)}, {len(todo)} to go.')
        time.sleep(60)
    path.write_text(json.dumps({'pins': current, 'started': done}), encoding='utf-8')
    return 1 if failed else 0


def latest_runs(repo, query):
    """Newest dispatched run of each workflow among those matching the query, keyed by workflow name."""
    lines = run('gh', 'api', '--paginate', f'repos/{repo}/actions/runs?event=workflow_dispatch&per_page=100&{query}',
                '--jq', '.workflow_runs[] | {path, status, conclusion, html_url, created_at} | @json')
    latest = {}
    for item in sorted((json.loads(line) for line in lines.splitlines()), key=lambda r: r['created_at']):
        latest[pathlib.PurePosixPath(item['path'].split('@')[0]).stem] = item
    return latest


def not_green(wanted, latest):
    """One line for each workflow without a successful run."""
    lines = []
    for name in wanted:
        item = latest.get(name)
        if item is None:
            lines.append(f'- {name}: no run')
        elif item['conclusion'] != 'success':
            lines.append(f'- {name}: {item["conclusion"] or item["status"]} {item["html_url"]}')
    return lines


def report(arguments, repo):
    path = pathlib.Path(arguments.state)
    started = json.loads(path.read_text(encoding='utf-8')).get('started', []) if path.exists() else []
    since = time.strftime('%Y-%m-%d', time.gmtime(time.time() - 86400))
    latest = latest_runs(repo, f'branch=Development&created=%3E%3D{since}')
    # Only workflows with a run in the window: older results were reported on the night they ran.
    bad = not_green([name for name in started if name in latest], latest)
    if not bad:
        print('Every full-run workflow in the last day is green.')
        return 0
    body = '\n'.join([f'Not green on Development since {since}:', '', *bad])
    number = run('gh', 'issue', 'list', '--repo', repo, '--state', 'open', '--search', f'in:title "{ISSUE_TITLE}"',
                 '--json', 'number', '--jq', '.[0].number // empty').strip()
    if number:
        run('gh', 'issue', 'comment', number, '--repo', repo, '--body', body)
    else:
        run('gh', 'issue', 'create', '--repo', repo, '--title', ISSUE_TITLE, '--body', body)
    print(body)
    return 1


def verify(arguments, repo):
    sha = run('git', 'rev-parse', f'{arguments.ref}^{{commit}}').strip()
    bad = not_green(names(), latest_runs(repo, f'head_sha={sha}'))
    for line in bad:
        print(line)
    print(f'{len(names()) - len(bad)}/{len(names())} passed on {sha}.')
    return 1 if bad else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument('command', choices=['start', 'report', 'verify'])
    parser.add_argument('--ref', default='Development')
    parser.add_argument('--state', default='pin-full-run-state.json')
    parser.add_argument('--hours', type=float, default=5)
    parser.add_argument('--force', action='store_true')
    arguments = parser.parse_args()
    repo = os.environ.get('GITHUB_REPOSITORY', 'NextGenSoftwareUK/OASIS')
    return {'start': start, 'report': report, 'verify': verify}[arguments.command](arguments, repo)


if __name__ == '__main__':
    sys.exit(main())
