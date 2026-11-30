#!/usr/bin/env python3
"""Are the dev services the end-to-end demo uses reachable? Run before a rehearsal.

    python3 Scripts/demo_readiness_check.py

One anonymous GET per service: no sign-in, no writes. Exit code 1 if any service does not answer 200.
This only proves a service answers; the demo steps themselves are in
Docs/WIP/Release and Status/END_TO_END_DEMO_PLAN.md.
"""
import sys
import time
import urllib.error
import urllib.request

# (demo story step, what, URL)
SERVICES = [
    (1, "WEB5 STAR API (STARNET)", "https://dev.api.starnet.oasisomniverse.one/api/Health"),
    (3, "OPORTAL", "https://dev.oportal.oasisomniverse.one"),
    (5, "WEB4 API", "https://dev.api.web4.oasisomniverse.one/swagger/index.html"),
    (5, "WEB4 sandbox page", "https://sandbox.web4.oasisomniverse.one"),
    (6, "WEB6 sandbox page", "https://sandbox.web6.oasisomniverse.one"),
    (6, "WEB6 API", "https://dev.api.web6.oasisomniverse.one/v1/health"),
    (7, "HoloNET sandbox page", "https://sandbox.holonet.oasisomniverse.one"),
] + [(5, f"WEB{n} API", f"https://dev.api.web{n}.oasisomniverse.one/health") for n in range(7, 11)]


def probe(url):
    started = time.monotonic()
    try:
        request = urllib.request.Request(url, headers={"User-Agent": "demo-readiness-check"})
        with urllib.request.urlopen(request, timeout=20) as response:
            status = str(response.status)
    except urllib.error.HTTPError as error:
        status = str(error.code)
    except OSError as error:
        status = str(getattr(error, "reason", error))
    return status, time.monotonic() - started


def main():
    failed = 0
    for step, name, url in sorted(SERVICES):
        status, seconds = probe(url)
        ready = status == "200"
        failed += not ready
        print(f"{'OK  ' if ready else 'FAIL'} step {step}  {name:<26} {seconds:5.1f}s  {url}" + ("" if ready else f"  -> {status}"))
    print(f"\n{len(SERVICES) - failed}/{len(SERVICES)} services ready")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
