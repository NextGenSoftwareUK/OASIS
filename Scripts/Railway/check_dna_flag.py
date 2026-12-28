"""Read-only: print one boolean DNA setting for each Railway service.

Reads OASIS_DNA_JSON (and OASIS_DNA_JSON_2 when the DNA is split) for every
service in the chosen environments and prints only the value at the given
dotted path, for example OASIS.Security.Oidc.Enabled. Nothing else from the DNA
is printed or saved, and nothing is written to Railway.

Uses the Railway CLI login token from ~/.railway/config.json.

With --usable-key it prints only yes or no: whether the value at the path is a key SharedStoreSealer accepts.

Usage: py -3 Scripts/Railway/check_dna_flag.py [--usable-key] OASIS.Security.Oidc.Enabled production staging
"""
import base64
import binascii
import json
import os
import re
import sys
import urllib.request

API = "https://backboard.railway.com/graphql/v2"
PROJECT = "712f50f6-3b7b-46d4-b229-44b49922f16b"
ENVIRONMENTS = {
    "dev": "a31011a2-d047-4057-b5e8-57d52ebcfefe",
    "staging": "e0796a6e-8afe-4a38-8472-675ef572f7d7",
    "production": "86de55b2-51e3-4c83-ae6b-806d554349cc",
}


def gql(token, query, variables):
    req = urllib.request.Request(
        API,
        data=json.dumps({"query": query, "variables": variables}).encode(),
        headers={"Authorization": f"Bearer {token}", "Content-Type": "application/json",
                 "User-Agent": "oasis-dna-flag-check"},
    )
    with urllib.request.urlopen(req, timeout=60) as resp:
        body = json.load(resp)
    if body.get("errors"):
        raise SystemExit("Railway API error: " + body["errors"][0].get("message", "unknown"))
    return body["data"]


def usable_key(value):
    """The same rule as SharedStoreSealer.IsUsableKey: 32 or more bytes in base64 or hex, and not a pattern."""
    text = value.strip() if isinstance(value, str) else ""
    if not 43 <= len(text) <= 1024 or re.search(r"\s", text):
        return False
    if len(text) % 2 == 0 and len(text) >= 64 and re.fullmatch(r"[0-9a-fA-F]+", text):
        key = bytes.fromhex(text)
    else:
        try:
            key = base64.b64decode(text, validate=True)
        except (binascii.Error, ValueError):
            return False
    return len(key) >= 32 and len(set(key)) >= 16


def find(dna, path):
    node = dna
    for part in path.split("."):
        if not isinstance(node, dict):
            return "<missing>"
        match = next((k for k in node if k.lower() == part.lower()), None)
        if match is None:
            return "<missing>"
        node = node[match]
    return node


def lookup(dna, path):
    node = find(dna, path)
    if node == "<missing>":
        return node
    return node if isinstance(node, (bool, int, float)) or node is None else "<not a scalar>"


def main():
    args = sys.argv[1:]
    key_check = "--usable-key" in args
    args = [arg for arg in args if arg != "--usable-key"]
    if len(args) < 2:
        raise SystemExit(__doc__)
    path, envs = args[0], args[1:]
    with open(os.path.expanduser("~/.railway/config.json"), encoding="utf-8") as f:
        token = json.load(f)["user"]["accessToken"]
    services = gql(token, "query($id:String!){project(id:$id){services{edges{node{id name}}}}}",
                   {"id": PROJECT})["project"]["services"]["edges"]
    for env in envs:
        env_id = ENVIRONMENTS[env]
        for edge in sorted(services, key=lambda e: e["node"]["name"]):
            svc = edge["node"]
            vars_ = gql(token, "query($p:String!,$e:String!,$s:String!){variables(projectId:$p,environmentId:$e,serviceId:$s)}",
                        {"p": PROJECT, "e": env_id, "s": svc["id"]})["variables"]
            raw = vars_.get("OASIS_DNA_JSON")
            if not raw:
                continue
            raw += vars_.get("OASIS_DNA_JSON_2", "")
            try:
                dna = json.loads(raw)
                value = ("yes" if usable_key(find(dna, path)) else "no") if key_check else lookup(dna, path)
                del dna
            except ValueError:
                value = "<DNA does not parse>"
            print(f"{env:10} {svc['name']:28} {path} = {json.dumps(value)}")
            del raw, vars_


if __name__ == "__main__":
    main()
