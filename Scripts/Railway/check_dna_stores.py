"""Read-only: print which stores each Railway service copies or fails over to, and which password layers are on.

Prints provider names, true/false switches and whether a key is set (yes/no). Never prints a key, password,
connection string or any other DNA value, and writes nothing to Railway.

Usage: py -3 -B Scripts/Railway/check_dna_stores.py dev staging production
"""
import json
import os
import re
import sys
from concurrent.futures import ThreadPoolExecutor

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_dna_flag as r

OUTSIDE = ("Pinata", "IPFS", "Arbitrum", "Avalanche", "Base", "EOSIO", "Telos", "Aptos", "Moralis", "Telegram", "PLAN")
QUERY = "query($p:String!,$e:String!,$s:String!){variables(projectId:$p,environmentId:$e,serviceId:$s)}"


def get(node, *path):
    for part in path:
        node = next((v for k, v in node.items() if k.lower() == part.lower()), None) if isinstance(node, dict) else None
    return node


def names(value):
    """Provider names only: anything that does not look like one is hidden."""
    items = value.split(",") if isinstance(value, str) else value if isinstance(value, list) else []
    items = [str(i).strip() for i in items if str(i).strip()]
    return ", ".join(i if re.fullmatch(r"[A-Za-z0-9]{2,30}", i) else "<hidden>" for i in items) or "(none)"


def switch(value):
    return str(value).lower() if str(value).lower() in ("true", "false") else "missing" if value is None else "<other>"


def check(job):
    token, env, svc = job
    head = f"== {env} | {svc['name']}"
    try:
        v = r.gql(token, QUERY, {"p": r.PROJECT, "e": r.ENVIRONMENTS[env], "s": svc["id"]})["variables"]
        raw = "".join(v.get(k) or "" for k in ("OASIS_DNA_JSON", "OASIS_DNA_JSON_2", "OASIS_DNA_JSON_3"))
        if not raw:
            return None
        dna = get(json.loads(raw), "OASIS")
    except (Exception, SystemExit) as ex:
        return f"{head}\n  could not be read ({type(ex).__name__})"
    out = [head, f"  mode: {names(get(dna, 'HyperDriveMode'))}"]
    for label, section in (("V2", "OASISHyperDriveConfig"), ("old", "StorageProviders")):
        s = get(dna, section) or {}
        for k in sorted(s):
            low = k.lower()
            if not any(w in low for w in ("replicat", "failover", "avatar", "username", "email", "systemaccount")):
                continue
            if low.endswith("enabled"):
                out.append(f"  {label} {k}: {switch(s[k])}")
            elif "providers" in low:
                out.append(f"  {label} {k}: {names(s[k])}")
    stores = get(dna, "StorageProviders") or {}
    filled = [k for k, s in stores.items() if isinstance(s, dict) and any(o.lower() in k.lower() for o in OUTSIDE)
              and any(isinstance(x, str) and x.strip() for x in s.values())]
    out.append(f"  outside stores with settings filled in: {names(filled)}")
    pw = get(dna, "Security", "AvatarPassword")
    if pw is None:
        out.append("  password section: MISSING")
    else:
        out.append(f"  password: BCrypt {switch(get(pw, 'BCryptEncryptionEnabled'))}"
                   f"; Rijndael {switch(get(pw, 'Rijndael256EncryptionEnabled'))}, key {'yes' if get(pw, 'Rijndael256Key') else 'no'}"
                   f"; Quantum {switch(get(pw, 'QuantumEncryptionEnabled'))}, key {'yes' if get(pw, 'QuantumEncryptionKey') else 'no'}")
    over = [k for k in v if "__" in k and re.search(r"hyperdrive|replicat|failover|avatarpassword", k, re.I)]
    out.append("  separate variables that may override these (names only): " + (", ".join(sorted(over)) or "(none)"))
    return "\n".join(out)


def main():
    envs = sys.argv[1:]
    if not envs or any(e not in r.ENVIRONMENTS for e in envs):
        raise SystemExit(__doc__)
    with open(os.path.expanduser("~/.railway/config.json"), encoding="utf-8") as f:
        token = json.load(f)["user"]["accessToken"]
    edges = r.gql(token, "query($id:String!){project(id:$id){services{edges{node{id name}}}}}", {"id": r.PROJECT})["project"]["services"]["edges"]
    jobs = [(token, env, s) for env in envs for s in sorted((e["node"] for e in edges), key=lambda n: n["name"])]
    with ThreadPoolExecutor(8) as pool:
        for text in pool.map(check, jobs):
            if text:
                print(text)


if __name__ == "__main__":
    main()
