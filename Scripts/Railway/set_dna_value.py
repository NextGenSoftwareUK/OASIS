"""Set true/false or provider-list settings in every service's OASIS_DNA_JSON in one Railway environment.

Dry run unless --apply is given. Each change replaces only the value at that exact path. Before anything is written,
every other setting is compared before and after by SHA-256 and must be identical. The result is read back and compared,
and Railway redeploys each service once (unless --no-deploy is given). All services are checked before the first one is written.
Only switches and lists of provider names can be set, so this never handles a secret and prints no other DNA value.

Usage: py -3 -B Scripts/Railway/set_dna_value.py <dev|staging|prod> <path>=<json> [<path>=<json> ...] [--apply] [--no-deploy]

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


def allowed(value):
    return isinstance(value, bool) or (isinstance(value, list) and value
                                       and all(isinstance(v, str) and re.fullmatch(r"[A-Za-z0-9]{2,30}", v) for v in value))


def under(path, root):
    return path == root or path.startswith(root + "[")


def edit(text, changes):
    """(new text, old values, number of other settings proven unchanged)"""
    new, old = text, {}
    for path, value in changes.items():
        spans = d._value_spans(new).get(path, [])
        if len(spans) != 1:
            raise ValueError(f"{path} is {'missing' if not spans else 'set more than once'}")
        start, end, _ = spans[0]
        old[path] = json.loads(new[start:end])
        if not allowed(old[path]) and old[path] != []:
            raise ValueError(f"{path} does not hold a switch or a provider list")
        new = new[:start] + json.dumps(value) + new[end:]
    keep = lambda t: {p: h for p, h in d.setting_hashes(t).items() if not any(under(p, c) for c in changes)}
    before, after = keep(text), keep(new)
    if before != after or any(d.get_path(d.load_dna(new), p) != v for p, v in changes.items()):
        raise ValueError("another setting would change")
    return new, old, len(before)


def main():
    apply, hold = "--apply" in sys.argv, "--no-deploy" in sys.argv
    args = [a for a in sys.argv[1:] if a not in ("--apply", "--no-deploy")]
    if len(args) < 2 or args[0] not in d.ENVS:
        raise SystemExit(__doc__)
    env, changes = args[0], {}
    for a in args[1:]:
        path, _, value = a.partition("=")
        changes[path] = json.loads(value)
        if not allowed(changes[path]):
            raise SystemExit(f"{path}: only true, false or a list of provider names can be set")
    eid = d.ENVS[env]

    def plan(svc):
        text, parts = d.dna_of(eid, svc["id"])
        return None if not text else (svc, text, parts, *edit(text, changes))

    with ThreadPoolExecutor(7) as pool:
        plans = [p for p in pool.map(plan, d.services()) if p]
    print(f"== {env}: {len(plans)} services, {'APPLYING' if apply else 'dry run'}")
    for svc, text, parts, new, old, others in plans:
        print(f"  {svc['name']}: " + "; ".join(f"{p.split('.', 1)[1]} {json.dumps(old[p])} -> {json.dumps(v)}" for p, v in changes.items())
              + f"; {others} other settings identical")
    if not apply:
        return

    def write(p):
        svc, text, parts, new, _, _ = p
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
