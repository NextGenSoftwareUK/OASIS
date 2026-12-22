"""Deploy one or more Railway services in an environment to an exact commit, then wait for each result.

Uses the Railway CLI login token from ~/.railway/config.json. Prints no variables or secrets.

Usage:
  py -3 Scripts/Railway/deploy_production.py --list
  py -3 Scripts/Railway/deploy_production.py --env production --commit <40-hex SHA> WEB4 [WEB5 ...]

Services deploy one at a time, in the order given. The script stops at the first service
that doesn't reach SUCCESS, so the services after it keep their current deployment.
"""
import argparse
import json
import os
import re
import subprocess
import sys
import time
import urllib.request

API = "https://backboard.railway.com/graphql/v2"
PROJECT = "712f50f6-3b7b-46d4-b229-44b49922f16b"
ENVIRONMENTS = {
    "dev": "a31011a2-d047-4057-b5e8-57d52ebcfefe",
    "staging": "e0796a6e-8afe-4a38-8472-675ef572f7d7",
    "production": "86de55b2-51e3-4c83-ae6b-806d554349cc",
}
DONE = {"SUCCESS", "FAILED", "CRASHED", "REMOVED", "SKIPPED"}


def read_token():
    with open(os.path.expanduser("~/.railway/config.json"), encoding="utf-8") as f:
        return json.load(f)["user"]["accessToken"]


def gql(_token, query, variables=None, retried=False):
    # The CLI's access token is short-lived. Read it fresh on every call, and on a
    # refusal ask the CLI to refresh it ("railway whoami") and retry once.
    token = read_token()
    try:
        return _gql(token, query, variables)
    except PermissionError:
        if retried:
            raise SystemExit("Railway API error: Not Authorized (run 'railway login' in Git Bash)")
        subprocess.run(["railway", "whoami"], capture_output=True, timeout=60, shell=os.name == "nt")
        return gql(None, query, variables, retried=True)


def _gql(token, query, variables=None):
    req = urllib.request.Request(
        API,
        data=json.dumps({"query": query, "variables": variables or {}}).encode(),
        headers={"Authorization": f"Bearer {token}", "Content-Type": "application/json",
                 "User-Agent": "oasis-production-deploy"},
    )
    with urllib.request.urlopen(req, timeout=60) as resp:
        body = json.load(resp)
    if body.get("errors"):
        message = body["errors"][0].get("message", "unknown")
        if "Not Authorized" in message:
            raise PermissionError(message)
        raise SystemExit("Railway API error: " + message)
    return body["data"]


def services(token):
    edges = gql(token, "query($id:String!){project(id:$id){services{edges{node{id name}}}}}",
                {"id": PROJECT})["project"]["services"]["edges"]
    return {e["node"]["name"]: e["node"]["id"] for e in edges}


def latest(token, env_id, svc_id):
    q = ("query($p:String!,$e:String!,$s:String!){deployments(first:1,input:{projectId:$p,"
         "environmentId:$e,serviceId:$s}){edges{node{id status meta}}}}")
    edges = gql(token, q, {"p": PROJECT, "e": env_id, "s": svc_id})["deployments"]["edges"]
    return edges[0]["node"] if edges else None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--list", action="store_true")
    ap.add_argument("--env", choices=ENVIRONMENTS)
    ap.add_argument("--commit")
    ap.add_argument("--timeout-minutes", type=int, default=25)
    ap.add_argument("--wait-only", action="store_true", help="don't request a deploy; wait for the one already running for --commit")
    ap.add_argument("names", nargs="*")
    a = ap.parse_args()
    with open(os.path.expanduser("~/.railway/config.json"), encoding="utf-8") as f:
        token = json.load(f)["user"]["accessToken"]
    svcs = services(token)
    if a.list:
        for n in sorted(svcs):
            print(n)
        return
    if not (a.env and a.commit and a.names) or not re.fullmatch(r"[0-9a-f]{40}", a.commit):
        raise SystemExit("Give --env, a full 40-hex --commit and at least one service name.")
    env_id = ENVIRONMENTS[a.env]
    for name in a.names:
        if name not in svcs:
            raise SystemExit(f"No service named {name}. Use --list.")
        before = None if a.wait_only else latest(token, env_id, svcs[name])
        if not a.wait_only:
          gql(token, "mutation($s:String!,$e:String!,$c:String!){serviceInstanceDeployV2(serviceId:$s,environmentId:$e,commitSha:$c)}",
            {"s": svcs[name], "e": env_id, "c": a.commit})
        print(f"{name}: {'waiting for' if a.wait_only else 'deploy requested for'} {a.commit[:10]}", flush=True)
        deadline = time.time() + a.timeout_minutes * 60
        status = None
        while time.time() < deadline:
            time.sleep(30)
            d = latest(token, env_id, svcs[name])
            same_commit = d and (d.get("meta") or {}).get("commitHash") == a.commit
            if d and same_commit and (not before or d["id"] != before["id"]):
                status = d["status"]
                if status in DONE:
                    break
        print(f"{name}: {status or 'no new deployment seen'}", flush=True)
        if status != "SUCCESS":
            sys.exit(1)


if __name__ == "__main__":
    main()
