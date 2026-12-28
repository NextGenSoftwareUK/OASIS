#!/usr/bin/env python3
"""Writes the pages that several OASIS sites share from their one source in this folder.

Edit the page here, never in a site repository, then:

    python3 Scripts/Sites/sync_shared_pages.py --repos ..          # write every copy
    python3 Scripts/Sites/sync_shared_pages.py --repos .. --check  # exit 1 if a copy differs

--repos is the folder holding the site repositories side by side.
"""
import argparse
import pathlib
import sys

PAGES = {
    "providers.html": ["Web4Site", "oasisweb4.com", "OASISOmniverseSite"],
}


def normalise(path):
    return path.read_bytes().replace(b"\r\n", b"\n")


def sync(source_dir, repos, check):
    """Returns the copies that differed (check) or were written."""
    changed = []
    for page, sites in PAGES.items():
        content = normalise(source_dir / page)
        for site in sites:
            if not (repos / site).is_dir():
                raise SystemExit(f"{repos / site} is not cloned")
            target = repos / site / page
            if target.exists() and normalise(target) == content:
                continue
            if not check:
                target.write_bytes(content)
            changed.append(f"{site}/{page}")
    return changed


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repos", type=pathlib.Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args(argv)
    changed = sync(pathlib.Path(__file__).parent, args.repos, args.check)
    for name in changed:
        print(("differs: " if args.check else "wrote: ") + name)
    return 1 if args.check and changed else 0


if __name__ == "__main__":
    sys.exit(main())
