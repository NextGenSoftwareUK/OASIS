#!/usr/bin/env python3
"""Generate the MCP server's route catalogue (the routes web<n>_api_call may call) from the REST controllers.

    python3 Scripts/generate_mcp_route_catalogue.py            # write
    python3 Scripts/generate_mcp_route_catalogue.py --check    # exit 1 if stale

Routes allowlisted as intentionally tool-less in api_surface_allowlist.json are left out. APIs whose
controllers are not checked out keep their current entries.
"""
import fnmatch
import json
import sys

import check_api_surface_sync as sync

TARGET = sync.MCP_TOOLS / "ApiRouteCatalogue.json"


def build():
    current = json.loads(TARGET.read_text(encoding="utf-8")) if TARGET.exists() else {}
    rules = [p.lower() for p in sync.load("api_surface_allowlist.json", {}).get("intentional", {}).get("mcp", {})]
    catalogue = {}
    for api in sync.CONTROLLERS:
        routes = sync.rest_routes(api)
        if routes is None:
            catalogue[api] = current.get(api, [])
            continue
        catalogue[api] = sorted(
            (f"{verb} {path}" for verb, path, _, _ in routes.values()
             if not any(fnmatch.fnmatchcase(f"{api} {verb} {path}".lower(), rule) for rule in rules)),
            key=lambda line: (line.split(" ", 1)[1].lower(), line))
    return json.dumps(catalogue, indent=1) + "\n"


if __name__ == "__main__":
    text = build()
    if "--check" in sys.argv:
        if not TARGET.exists() or TARGET.read_text(encoding="utf-8") != text:
            sys.exit("ApiRouteCatalogue.json is stale; run Scripts/generate_mcp_route_catalogue.py")
        print("ApiRouteCatalogue.json is current")
    else:
        TARGET.write_text(text, encoding="utf-8", newline="\n")
        print("wrote " + ", ".join(f"{a}: {len(v)}" for a, v in json.loads(text).items()))
