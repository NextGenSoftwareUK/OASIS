#!/usr/bin/env python3
"""Delete rebuildable .NET output (bin/obj next to a project file) from worktrees nobody is using.

Usage: clean_idle_build_output.py <worktrees folder> [--idle-hours 6] [--busy-file FILE] [--apply]

Lists what it would delete unless --apply is given. A worktree is left alone when it is named in the busy file (one name
per line), when any of its build output changed within the idle time, or when git cannot be asked what is tracked.
Folders holding a file that git tracks are never deleted, and links and junctions are never followed.
with_build_slot.sh runs it at most once an hour.
"""
import argparse, os, shutil, stat, subprocess, sys, time

PROJECTS = (".csproj", ".vbproj", ".fsproj")
OUTPUT = ("bin", "obj")
# Shared sibling checkouts that builds in other worktrees write to and read from.
SHARED = {"nextgensoftware-libraries", "holochain-client-csharp"}


def is_plain_dir(entry):
    attributes = getattr(entry.stat(follow_symlinks=False), "st_file_attributes", 0)
    return entry.is_dir(follow_symlinks=False) and not attributes & 0x400


def scan(folder):
    try:
        with os.scandir(folder) as entries:
            return list(entries)
    except OSError:
        return []


def find_output(top):
    outputs, repos, stack = [], [], [top]
    while stack:
        folder = stack.pop()
        entries = scan(folder)
        if any(e.name == ".git" for e in entries):
            repos.append(folder)
        has_project = any(e.name.lower().endswith(PROJECTS) for e in entries)
        for e in entries:
            if e.name in (".git", "node_modules") or not is_plain_dir(e):
                continue
            if has_project and e.name.lower() in OUTPUT:
                outputs.append(e.path)
            else:
                stack.append(e.path)
    return outputs, repos


def tracked_output(repos):
    tracked = set()
    for repo in repos:
        listing = subprocess.run(["git", "-C", repo, "ls-files", "-z"], capture_output=True, check=True).stdout
        for name in listing.decode("utf-8", "replace").split("\0"):
            parts = name.split("/")
            for i, part in enumerate(parts[:-1]):
                if part.lower() in OUTPUT:
                    tracked.add(os.path.normcase(os.path.join(repo, *parts[: i + 1])))
    return tracked


def used_since(outputs, cutoff):
    stack = list(outputs)
    while stack:
        for e in scan(stack.pop()):
            try:
                if e.stat(follow_symlinks=False).st_mtime > cutoff:
                    return True
                if is_plain_dir(e):
                    stack.append(e.path)
            except OSError:
                return True
    return False


def make_writable_and_retry(function, path, _):
    try:
        os.chmod(path, stat.S_IWRITE)
        function(path)
    except OSError as error:
        print(f"  could not delete {path}: {error}", file=sys.stderr)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("root")
    parser.add_argument("--idle-hours", type=float, default=6)
    parser.add_argument("--busy-file")
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    busy = set(SHARED)
    if args.busy_file:
        with open(args.busy_file, encoding="utf-8") as names:
            busy |= {n.strip().lower() for n in names if n.strip()}
    cutoff = time.time() - args.idle_hours * 3600
    before = shutil.disk_usage(args.root).free
    for tree in sorted((e for e in scan(args.root) if is_plain_dir(e)), key=lambda e: e.name):
        if tree.name.lower() in busy:
            continue
        outputs, repos = find_output(tree.path)
        if not outputs or not repos or used_since(outputs, cutoff):
            continue
        try:
            tracked = tracked_output(repos)
        except (OSError, subprocess.CalledProcessError) as error:
            print(f"{tree.name}: skipped, git failed ({error})")
            continue
        doomed = [o for o in outputs if os.path.normcase(o) not in tracked]
        if args.apply:
            for folder in doomed:
                shutil.rmtree(folder, onerror=make_writable_and_retry)
        print(f"{tree.name}: {'deleted' if args.apply else 'would delete'} {len(doomed)} folders", flush=True)
    print(f"free space {before / 2**30:.0f} GB -> {shutil.disk_usage(args.root).free / 2**30:.0f} GB")


if __name__ == "__main__":
    main()
