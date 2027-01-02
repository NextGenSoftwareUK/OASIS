"""Point every STAGING service's DNA at the staging database (MongoDBOASIS.DBName).

Dry run unless --apply is given. Only that one value is replaced; every other setting is proven identical by SHA-256
before writing, and the result is read back. Nothing is redeployed: deploy the running commit afterwards.
Grant the staging database user readWrite on the new database first (see ACTIONS-FOR-DAVID, STAGING-DATABASE).

Usage: py -3 -B Scripts/Railway/set_staging_database.py [--apply]
"""
import json
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Security"))
import rotate_dna_secret as d

PATH = "OASIS.StorageProviders.MongoDBOASIS.DBName"
TARGET = "OASISAPI_STAGING"


def edit(text):
    spans = d._value_spans(text).get(PATH, [])
    if len(spans) != 1:
        raise ValueError(f"{PATH} is {'missing' if not spans else 'set more than once'}")
    start, end, _ = spans[0]
    old = json.loads(text[start:end])
    new = text[:start] + json.dumps(TARGET) + text[end:]
    others = lambda t: {p: h for p, h in d.setting_hashes(t).items() if p != PATH}
    if others(text) != others(new) or d.get_path(d.load_dna(new), PATH) != TARGET:
        raise ValueError("another setting would change")
    return new, old


def main():
    apply, eid = "--apply" in sys.argv[1:], d.ENVS["staging"]
    plans = []
    for svc in d.services():
        text, parts = d.dna_of(eid, svc["id"])
        if text:
            plans.append((svc, text, parts, *edit(text)))
    print(f"== staging: {len(plans)} services, {'APPLYING' if apply else 'dry run'}")
    for svc, text, parts, new, old in plans:
        print(f"  {svc['name']}: DBName {old} -> {TARGET}")
        if apply and new != text:
            written = d.write_dna(eid, svc["id"], new, parts, (),
                                  lambda i: d.upsert_variable({**i, "skipDeploys": True}))
            print("    written and read back" if d.dna_of(eid, svc["id"]) == (new, written) else "    WRITE NOT CONFIRMED")


if __name__ == "__main__":
    main()
