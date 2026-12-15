#!/usr/bin/env python3
"""Are the dev services the end-to-end demo uses reachable? Run before a rehearsal.

    python3 Scripts/demo_readiness_check.py

One anonymous request per service (a page being up does not mean the backend it calls is): no sign-in, no writes.
Exit code 1 if any service does not answer as expected.
This only proves a service answers; the demo steps themselves are in
Docs/WIP/Release and Status/END_TO_END_DEMO_PLAN.md.
"""
import json
import sys
import time
import urllib.error
import urllib.request

# (demo story step, what, URL)
SERVICES = [
    (1, "WEB5 STAR API (STARNET)", "https://dev.api.starnet.oasisomniverse.one/api/Health"),
    (3, "OPORTAL", "https://dev.oportal.oasisomniverse.one"),
    (5, "WEB4 API", "https://dev.api.web4.oasisomniverse.one/swagger/index.html"),
    (5, "WEB4 sandbox page", "https://web4.oasisomniverse.one/web4-sandbox.html"),
    (6, "WEB6 sandbox page", "https://web6.oasisomniverse.one/web6-sandbox.html"),
    (6, "WEB6 API", "https://dev.api.web6.oasisomniverse.one/v1/health"),
    (7, "HoloNET sandbox page", "https://sandbox.holonet.oasisomniverse.one"),
    # The page above is static; dev WEB4 runs the sandbox behind it. Asking for the status does not start the conductor.
    (7, "HoloNET sandbox on WEB4", "https://dev.api.web4.oasisomniverse.one/api/sandbox/holonet/status"),
    # Listing tools is anonymous and unbilled; the AI layer of the demo is driven through these.
    (6, "WEB6 MCP tools/list", "https://dev.api.web6.oasisomniverse.one/mcp", {"jsonrpc": "2.0", "id": 1, "method": "tools/list"}),
] + [(5, f"WEB{n} API", f"https://dev.api.web{n}.oasisomniverse.one/health") for n in range(7, 11)]


def probe(url, message=None):
    started = time.monotonic()
    try:
        headers = {"User-Agent": "demo-readiness-check"}
        data = None
        if message is not None:
            data = json.dumps(message).encode()
            headers.update({"Content-Type": "application/json", "Accept": "application/json, text/event-stream"})
        request = urllib.request.Request(url, data=data, headers=headers)
        with urllib.request.urlopen(request, timeout=20) as response:
            status = str(response.status)
            if message is not None and b'"tools"' not in response.read():
                status = "200 without a tool list"
    except urllib.error.HTTPError as error:
        status = str(error.code)
    except OSError as error:
        status = str(getattr(error, "reason", error))
    return status, time.monotonic() - started


def main():
    failed = 0
    for step, name, url, *message in sorted(SERVICES, key=lambda s: s[:3]):
        status, seconds = probe(url, *message)
        ready = status == "200"
        failed += not ready
        print(f"{'OK  ' if ready else 'FAIL'} step {step}  {name:<26} {seconds:5.1f}s  {url}" + ("" if ready else f"  -> {status}"))
    print(f"\n{len(SERVICES) - failed}/{len(SERVICES)} services ready")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
