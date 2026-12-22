"""Read-only: print one boolean DNA setting for each Railway service.

Reads OASIS_DNA_JSON (and OASIS_DNA_JSON_2 when the DNA is split) for every
service in the chosen environments and prints only the value at the given
dotted path, for example OASIS.Security.Oidc.Enabled. Nothing else from the DNA
is printed or saved, and nothing is written to Railway.

Uses the Railway CLI login token from ~/.railway/config.json.

Usage: py -3 Scripts/Railway/check_dna_flag.py OASIS.Security.Oidc.Enabled production staging
"""
import json
import os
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


def lookup(dna, path):
    node = dna
    for part in path.split("."):
        if not isinstance(node, dict):
            return "<missing>"
        match = next((k for k in node if k.lower() == part.lower()), None)
        if match is None:
            return "<missing>"
        node = node[match]
    return node if isinstance(node, (bool, int, float)) or node is None else "<not a scalar>"


def main():
    if len(sys.argv) < 3:
        raise SystemExit(__doc__)
    path, envs = sys.argv[1], sys.argv[2:]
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
                value = lookup(json.loads(raw), path)
            except ValueError:
                value = "<DNA does not parse>"
            print(f"{env:10} {svc['name']:28} {path} = {json.dumps(value)}")
            del raw, vars_


if __name__ == "__main__":
    main()
