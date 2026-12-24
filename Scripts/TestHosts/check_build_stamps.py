"""Fails unless the OASIS DLLs in a build output were compiled from the expected commits.

Usage: check_build_stamps.py <bin folder> <dll>=<commit> [<dll>=<commit> ...]
The commit is read from the informational version the .NET SDK writes into each assembly.
"""
import re
import sys
from pathlib import Path


def stamps(path):
    data = path.read_bytes()
    found = {m.decode() for m in re.findall(rb'\+([0-9a-f]{40})', data)}
    return found | {m.decode('utf-16le')[1:] for m in re.findall(rb'\+\x00(?:[0-9a-f]\x00){40}', data)}


def main():
    folder, wrong = Path(sys.argv[1]), []
    for pair in sys.argv[2:]:
        name, commit = pair.split('=')
        found = stamps(folder / name)
        print(f'STAMP|{name}|{",".join(sorted(found)) or "none"}', flush=True)
        if found != {commit}:
            wrong.append(f'{name} expected {commit}')
    if wrong or len(sys.argv) < 3:
        raise SystemExit('Build stamps do not match: ' + '; '.join(wrong or ['nothing was checked']))


if __name__ == '__main__':
    main()
