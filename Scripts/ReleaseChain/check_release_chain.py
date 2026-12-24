#!/usr/bin/env python3
"""Check that a release commit contains the one before it, so deploying it undoes nothing.

    python Scripts/ReleaseChain/check_release_chain.py <previous> <next> [--repo DIR]

<previous> and <next> are OASIS commits. Three things must hold: <next> contains <previous>; every submodule link in
<next> contains the one in <previous>; and every Railway pin (Docker/oasis-dependency-versions.env) does too, because
Railway builds the pins, not the links. Run it once per service, with the commit that service runs now as <previous>.
Exit code 0 when everything holds, 1 when something does not or cannot be checked.
"""
import argparse
import os
import subprocess
import sys

MANIFEST = "Docker/oasis-dependency-versions.env"
# Pin name -> the folder, relative to the OASIS checkout, whose history holds that pin's commits.
PIN_PATHS = {
    "OASIS_API_CORE_COMMIT": "OASIS Architecture/NextGenSoftware.OASIS.API.Core",
    "OASIS_ONODE_CORE_COMMIT": "ONODE/NextGenSoftware.OASIS.API.ONODE.Core",
    "ONODE_MANAGER_COMMIT": "ONODE/ONODEManager",
    "STAR_ODK_COMMIT": "STAR ODK",
    "OASIS_WEB6_COMMIT": "WEB6",
    "OGENGINE_CLIENT_COMMIT": "OASIS Omniverse/OGEngineClient",
    "HOLONET_ORM_COMMIT": "HoloNET-ORM",
}


def git(repo, *args):
    return subprocess.run(["git", "-C", repo, *args], capture_output=True, text=True, encoding="utf-8")


def contains(repo, older, newer):
    """True when newer contains older, False when it does not, None when either commit cannot be had."""
    if older == newer:
        return True
    for sha in (older, newer):  # a stale checkout is not a failed release: fetch what it has not got yet
        if git(repo, "cat-file", "-e", sha + "^{commit}").returncode:
            git(repo, "fetch", "-q", "origin", sha)
    code = git(repo, "merge-base", "--is-ancestor", older, newer).returncode
    return True if code == 0 else False if code == 1 else None


def gitlinks(repo, commit):
    out = git(repo, "ls-tree", "-r", commit)
    if out.returncode:
        raise SystemExit(f"cannot read commit {commit}: {out.stderr.strip()}")
    links = {}
    for line in out.stdout.splitlines():
        meta, path = line.split("\t", 1)
        mode, _, sha = meta.split()
        if mode == "160000":
            links[path.strip('"')] = sha
    return links


def pins(repo, commit):
    out = git(repo, "show", f"{commit}:{MANIFEST}")
    if out.returncode:
        raise SystemExit(f"cannot read {MANIFEST} at {commit}: {out.stderr.strip()}")
    rows = (line.strip() for line in out.stdout.splitlines())
    return dict(row.split("=", 1) for row in rows if "_COMMIT=" in row and not row.startswith("#"))


def check(repo, previous, new):
    """Returns (rows, ok). Each row is (status, what, previous sha, new sha)."""
    rows = []

    def add(what, older, newer, folder):
        if older == newer:
            rows.append(("same", what, older, newer))
            return
        full = os.path.join(repo, folder) if folder is not None else None
        held = contains(full, older, newer) if full and os.path.exists(os.path.join(full, ".git")) else None
        status = "ok" if held else "UNCHECKED" if held is None else "MISSING"
        rows.append((status, what, older, newer))

    add("OASIS", git(repo, "rev-parse", previous).stdout.strip(), git(repo, "rev-parse", new).stdout.strip(), "")

    old_links, new_links = gitlinks(repo, previous), gitlinks(repo, new)
    for path, sha in sorted(old_links.items()):
        if path in new_links:
            add(f"link {path}", sha, new_links[path], path)
        else:
            rows.append(("MISSING", f"link {path}", sha, "removed"))

    old_pins, new_pins = pins(repo, previous), pins(repo, new)
    for name, sha in sorted(old_pins.items()):
        if name in new_pins:
            add(f"pin {name}", sha, new_pins[name], PIN_PATHS.get(name))
        else:
            rows.append(("MISSING", f"pin {name}", sha, "removed"))

    for name, path in sorted(PIN_PATHS.items()):
        if name in new_pins and path in new_links and new_pins[name] != new_links[path]:
            rows.append(("MISMATCH", f"pin {name} vs link", new_links[path], new_pins[name]))

    return rows, all(status in ("ok", "same") for status, *_ in rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("previous")
    parser.add_argument("new", metavar="next")
    parser.add_argument("--repo", default=".")
    args = parser.parse_args()

    rows, ok = check(os.path.abspath(args.repo), args.previous, args.new)
    for status, what, older, newer in rows:
        print(f"{status:9} {what:48} {older[:10]} -> {newer[:10]}")
    print(f"{'PASS' if ok else 'FAIL'}: {args.new} {'contains' if ok else 'does not provably contain'} {args.previous}")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
