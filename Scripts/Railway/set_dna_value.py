"""Set true/false or provider-list settings in every service's OASIS_DNA_JSON in one Railway environment.

Dry run unless --apply is given. Each change replaces only the value at that exact path. Before anything is written,
every other setting is compared before and after by SHA-256 and must be identical. The result is read back and compared,
and Railway redeploys each service once (unless --no-deploy is given). All services are checked before the first one is written.
Only switches and lists of provider names can be set, so this never handles a secret and prints no other DNA value.
A list is stored either as a JSON list or as one comma-separated string; a change keeps whichever form the setting has.
<path>-=Name,Name removes those providers from each service's current list and keeps the order of the rest.

Usage: py -3 -B Scripts/Railway/set_dna_value.py <dev|staging|prod> <path>=<json> [<path>-=Name,Name ...] [--apply] [--no-deploy]

A redeploy that Railway starts by itself builds the newest commit of the branch, not the running one. To change only the
setting, use --no-deploy and then deploy the running commit with deploy_production.py.
"""
import json
import os
import re
import sys
from concurrent.futures import ThreadPoolExecutor

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Security"))
import rotate_dna_secret as d


class Remove:
    """Take these providers out of whatever list the setting holds now."""

    def __init__(self, names):
        self.names = set(names)


def provider_names(value):
    """The names in a JSON list or a comma-separated string, or None when the value is neither."""
    if isinstance(value, str):
        value = [v.strip() for v in value.split(",")]
    if isinstance(value, list) and value and all(isinstance(v, str) and re.fullmatch(r"[A-Za-z0-9]{2,30}", v) for v in value):
        return value
    return None


def allowed(value):
    return isinstance(value, bool) or provider_names(value) is not None


def resolve(path, old, change):
    """The value to write at path, in the same form (switch, list or string) as the value there now."""
    if isinstance(change, Remove):
        names = provider_names(old)
        if names is None:
            raise ValueError(f"{path} does not hold a provider list")
        kept = [n for n in names if n not in change.names]
        if not kept:
            raise ValueError(f"{path} would be left empty")
        if len(kept) == len(names):
            return old
        if isinstance(old, list):
            return kept
        return (", " if ", " in old else ",").join(kept)
    if type(old) is not type(change) and not (old == [] and isinstance(change, list)):
        raise ValueError(f"{path} is stored as {type(old).__name__}, not {type(change).__name__}")
    return change


def parse_change(argument):
    path, _, value = argument.partition("=")
    if path.endswith("-"):
        names = provider_names(value)
        if names is None:
            raise SystemExit(f"{path}: give the provider names to remove, separated by commas")
        return path[:-1], Remove(names)
    change = json.loads(value)
    if not allowed(change):
        raise SystemExit(f"{path}: only true, false or provider names can be set")
    return path, change


def under(path, root):
    return path == root or path.startswith(root + "[")


def edit(text, changes):
    """(new text, old values, new values, number of other settings proven unchanged)"""
    new, old, values = text, {}, {}
    for path, change in changes.items():
        spans = d._value_spans(new).get(path, [])
        if len(spans) != 1:
            raise ValueError(f"{path} is {'missing' if not spans else 'set more than once'}")
        start, end, _ = spans[0]
        old[path] = json.loads(new[start:end])
        if not allowed(old[path]) and old[path] != []:
            raise ValueError(f"{path} does not hold a switch or a provider list")
        values[path] = resolve(path, old[path], change)
        if values[path] != old[path]:
            new = new[:start] + json.dumps(values[path]) + new[end:]
    keep = lambda t: {p: h for p, h in d.setting_hashes(t).items() if not any(under(p, c) for c in changes)}
    before, after = keep(text), keep(new)
    if before != after or any(d.get_path(d.load_dna(new), p) != v for p, v in values.items()):
        raise ValueError("another setting would change")
    return new, old, values, len(before)


def main():
    apply, hold = "--apply" in sys.argv, "--no-deploy" in sys.argv
    args = [a for a in sys.argv[1:] if a not in ("--apply", "--no-deploy")]
    if len(args) < 2 or args[0] not in d.ENVS:
        raise SystemExit(__doc__)
    env, changes = args[0], {}
    for a in args[1:]:
        path, change = parse_change(a)
        changes[path] = change
    eid = d.ENVS[env]

    def plan(svc):
        text, parts = d.dna_of(eid, svc["id"])
        return None if not text else (svc, text, parts, *edit(text, changes))

    with ThreadPoolExecutor(7) as pool:
        plans = [p for p in pool.map(plan, d.services()) if p]
    print(f"== {env}: {len(plans)} services, {'APPLYING' if apply else 'dry run'}")
    for svc, text, parts, new, old, values, others in plans:
        print(f"  {svc['name']}: " + "; ".join(f"{p.split('.', 1)[1]} {json.dumps(old[p])} -> {json.dumps(v)}" for p, v in values.items())
              + f"; {others} other settings identical")
    if not apply:
        return

    def write(p):
        svc, text, parts, new, _, _, _ = p
        if new == text:
            return f"  {svc['name']}: already set"
        written = d.write_dna(eid, svc["id"], new, parts, (),
                              lambda i: d.upsert_variable({**i, "skipDeploys": hold or i["skipDeploys"]}))
        back = d.dna_of(eid, svc["id"])
        return f"  {svc['name']}: {'written and read back' if back == (new, written) else 'WRITE NOT CONFIRMED'}"

    with ThreadPoolExecutor(3) as pool:
        for line in pool.map(write, plans):
            print(line)


if __name__ == "__main__":
    main()
