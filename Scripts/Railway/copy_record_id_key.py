"""Copy OASIS.Security.RecordIdKey from the WEB4 service to other services in the same Railway environment.

The key is never printed. Every other setting is proven identical before anything is written, and each write is read
back. Nothing is redeployed: the key takes effect at each service's next deployment. A service that already holds a
different key is refused, because changing it would orphan records.

Usage: py -3 -B Scripts/Railway/copy_record_id_key.py <dev|staging|prod> WEB5 [WEB6 ...] [--apply]   (default: dry run)
"""
import json
import os
import re
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Security"))
import rotate_dna_secret as d

PATH = "OASIS.Security.RecordIdKey"


def with_key(text, key):
    """(new text, what changed). Raises if another setting would change."""
    spans = d._value_spans(text).get(PATH, [])
    if len(spans) > 1:
        raise SystemExit("RecordIdKey is set more than once")
    if spans:
        start, end, _ = spans[0]
        old = json.loads(text[start:end])
        if old == key:
            return text, "already matches WEB4"
        if old:
            raise SystemExit("holds a different RecordIdKey; not changed")
        new, what = text[:start] + json.dumps(key) + text[end:], "empty -> set"
    else:
        heads = list(re.finditer(r'"Security"\s*:\s*\{', text))
        if len(heads) != 1:
            raise SystemExit("the Security section was not found exactly once")
        at = heads[0].end()
        new, what = text[:at] + '"RecordIdKey":' + json.dumps(key) + "," + text[at:], "missing -> set"
    keep = lambda t: {p: h for p, h in d.setting_hashes(t).items() if p != PATH}
    if keep(text) != keep(new) or d.get_path(d.load_dna(new), PATH) != key:
        raise SystemExit("another setting would change; not changed")
    return new, f"{what}; {len(keep(text))} other settings identical"


def main():
    apply, args = "--apply" in sys.argv, [a for a in sys.argv[1:] if a != "--apply"]
    if len(args) < 2 or args[0] not in d.ENVS:
        raise SystemExit(__doc__)
    env, eid = args[0], d.ENVS[args[0]]
    ids = {s["name"].split()[0]: s["id"] for s in d.services() if re.match(r"WEB\d+ ", s["name"])}
    key = d.get_path(d.load_dna(d.dna_of(eid, ids["WEB4"])[0]), PATH)
    if not isinstance(key, str) or len(key) < 40:
        raise SystemExit("WEB4 holds no usable RecordIdKey")
    plans = []
    for name in args[1:]:
        text, parts = d.dna_of(eid, ids[name])
        new, what = with_key(text, key)
        plans.append((name, text, parts, new))
        print(f"{env} {name}: {what}")
    if not apply:
        print("dry run: nothing written")
        return
    for name, text, parts, new in plans:
        if new == text:
            continue
        written = d.write_dna(eid, ids[name], new, parts, (), lambda i: d.upsert_variable({**i, "skipDeploys": True}))
        ok = d.dna_of(eid, ids[name]) == (new, written)
        print(f"{env} {name}: {'written, read back and matches WEB4' if ok else 'WRITE NOT CONFIRMED'}")
        if not ok:
            sys.exit(1)


if __name__ == "__main__":
    main()
