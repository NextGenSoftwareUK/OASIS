#!/usr/bin/env python3
"""Backfill the "StarnetPublished" metadata key on existing STARNET records.

The anonymous STARNET list/search now asks the store for records whose metadata has StarnetPublished = "1". New saves write the
key; this one-off script writes it on records saved before that change, from each record's own DNA (PublishedOnSTARNET).

Safe to re-run: a record whose key already matches its DNA is left alone. Ids are preserved (a save with an existing id is an update
through the Data API, so it goes through HolonManager). DRY RUN BY DEFAULT: nothing is written without --apply.

Needs: OASIS_API_URL (e.g. https://api.oasisweb4.com) and OASIS_API_TOKEN (JWT of an admin avatar) in the environment. The token is
read from the environment only; this script never contains or prints secrets. Do not run against dev, staging or production without
David's approval (see ACTIONS-FOR-DAVID.md).

  python Scripts/Migrations/backfill_starnet_published.py            # report what would change
  python Scripts/Migrations/backfill_starnet_published.py --apply    # write it
"""
import argparse, json, os, sys, urllib.request

KEY = "StarnetPublished"


def call(method, url, token, body=None):
    data = None if body is None else json.dumps(body).encode()
    req = urllib.request.Request(url, data=data, method=method,
                                 headers={"Authorization": "Bearer " + token, "Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=300) as r:
        return json.load(r)


def dna_of(meta):
    for k, v in (meta or {}).items():
        if "DNAJSON" in k.upper() and v:
            try:
                dna = json.loads(v) if isinstance(v, str) else v
            except ValueError:
                continue
            if isinstance(dna, dict) and "PublishedOnSTARNET" in dna:
                return dna
    return None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--apply", action="store_true", help="write the changes (default is a dry run)")
    a = ap.parse_args()
    base, token = os.environ.get("OASIS_API_URL"), os.environ.get("OASIS_API_TOKEN")
    if not base or not token:
        sys.exit("Set OASIS_API_URL and OASIS_API_TOKEN in the environment.")
    base = base.rstrip("/")

    resp = call("GET", f"{base}/api/data/load-all-holons/All", token)
    holons = resp.get("result") or []
    seen = changed = failed = 0
    for h in holons:
        dna = dna_of(h.get("metaData"))
        if dna is None:
            continue
        seen += 1
        want = "1" if dna.get("PublishedOnSTARNET") else "0"
        if (h.get("metaData") or {}).get(KEY) == want:
            continue
        changed += 1
        print(("SET " if a.apply else "WOULD SET ") + f"{KEY}={want} on {h.get('holonType')} {h.get('id')} {h.get('name')}")
        if a.apply:
            h["metaData"][KEY] = want
            out = call("POST", f"{base}/api/data/save-holon", token, h)
            if out.get("isError"):
                failed += 1
                print("  FAILED: " + str(out.get("message")))
    print(f"{seen} STARNET records, {changed} {'updated' if a.apply else 'to update'}, {failed} failed")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
