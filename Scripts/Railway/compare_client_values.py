"""Read-only: say which private values of an old client configuration file are still set on a Railway service.

Reads the file from git (<repo> <revision:path>) and OASIS_DNA_JSON from every service of the chosen
environments, compares them in memory and prints key names only: "in use", "not in use" (no service DNA holds
it) or "unknown" (a DNA could not be read). No value or hash is printed or saved and nothing is written.

Usage: py -3 Scripts/Railway/compare_client_values.py <repo> <rev:path> production staging dev
"""
import json
import os
import re
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_dna_flag as railway  # noqa: E402

SECRET = re.compile(r"(secretkey|privatekey|mnemonicwords|password|apikey|clientsecret|accesstoken|jwttoken)$", re.I)
CREDENTIAL = re.compile(r"(?:password|pwd|secret|token|accesskey|apikey|api_key|jwt|key)\s*=\s*([^;&\s]{6,})", re.I)


def walk(node, path=""):
    if isinstance(node, dict):
        for key, value in node.items():
            yield from walk(value, f"{path}.{key}" if path else key)
    elif isinstance(node, list):
        for index, value in enumerate(node):
            yield from walk(value, f"{path}[{index}]")
    elif isinstance(node, str) and node.strip():
        yield path, node


def private_values(document):
    for path, value in walk(document):
        if SECRET.search(path.split(".")[-1]):
            yield path, value
        else:
            for part in CREDENTIAL.findall(value):
                yield path, part


def main():
    if len(sys.argv) < 4:
        raise SystemExit(__doc__)
    repo, spec, environments = sys.argv[1], sys.argv[2], sys.argv[3:]
    raw = subprocess.run(["git", "-C", repo, "show", spec], capture_output=True, check=True).stdout
    wanted = list(private_values(json.loads(raw.decode("utf-8-sig"))))
    with open(os.path.expanduser("~/.railway/config.json"), encoding="utf-8") as handle:
        token = json.load(handle)["user"]["accessToken"]
    edges = railway.gql(token, "query($id:String!){project(id:$id){services{edges{node{id name}}}}}",
                        {"id": railway.PROJECT})["project"]["services"]["edges"]

    held, unread, read = set(), [], 0
    for environment in environments:
        for service in (edge["node"] for edge in edges):
            variables = railway.gql(
                token, "query($p:String!,$e:String!,$s:String!){variables(projectId:$p,environmentId:$e,serviceId:$s)}",
                {"p": railway.PROJECT, "e": railway.ENVIRONMENTS[environment], "s": service["id"]})["variables"]
            text = variables.get("OASIS_DNA_JSON")
            if not text:
                continue
            part = 2
            while variables.get(f"OASIS_DNA_JSON_{part}"):
                text += variables[f"OASIS_DNA_JSON_{part}"]
                part += 1
            try:
                strings = [value for _, value in walk(json.loads(text))]
            except ValueError:
                unread.append(f"{environment}/{service['name']}")
                continue
            read += 1
            for index, (_, value) in enumerate(wanted):
                if any(value == other or (len(value) >= 12 and value in other) for other in strings):
                    held.add(index)

    print(f"{read} service DNA(s) read; not readable: {', '.join(unread) or 'none'}")
    for index, (path, _) in enumerate(wanted):
        verdict = "in use" if index in held else ("unknown" if unread or not read else "not in use")
        print(f"{verdict:11} {path}")


if __name__ == "__main__":
    main()
