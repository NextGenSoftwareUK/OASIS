#!/usr/bin/env python3
"""Append today's OASIS package download snapshot to Docs/WIP/Stats/DOWNLOAD_STATS_HISTORY.csv.

npm (@oasisomniverse): day/week/month/year come from api.npmjs.org point endpoints; total is the
sum of the daily range series since 2025-01-01.
NuGet (owner OASISOmniverse): only totalDownloads is published, so day/week/month/year are derived
from earlier dated snapshots in the CSV (average per day between snapshots, scaled to the period)
and marked method=derived. Blank means the snapshots do not go back far enough for that period.
Both NuGet search replicas are read and the higher total is kept for each package: totals only ever
rise, and one replica can lag by days (on 6 and 7 December 2026 usnc still served the 4 December
figures). If no package total has moved since the last snapshot, the rows are marked stale-replica
and are never used as a base for derived figures.
registry=nuget-profile holds the total shown on the nuget.org profile page (the figure we quote).

Usage: python Scripts/Stats/fetch_download_stats.py [--date YYYY-MM-DD]
Idempotent: rows for the snapshot date are replaced, not duplicated.
"""
import csv, json, re, sys, time, urllib.error, urllib.request
from datetime import date, timedelta
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CSV_PATH = ROOT / "Docs/WIP/Stats/DOWNLOAD_STATS_HISTORY.csv"
FIELDS = ["date", "registry", "package", "total", "day", "week", "month", "year", "method"]
PERIODS = {"day": 1, "week": 7, "month": 30, "year": 365}
NPM_START = date(2025, 1, 1)
UA = {"User-Agent": "oasis-download-stats"}
NUGET_REPLICAS = ("azuresearch-usnc", "azuresearch-ussc")
STALE = "stale-replica"


def get(url, tries=6, parse=json.load):
    """GET with backoff. npm answers bursts with 429: honour Retry-After, else back off exponentially."""
    for i in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60) as r:
                return parse(r)
        except Exception as e:  # rate limit or transient network error: back off, then fail loudly
            if i == tries - 1:
                raise RuntimeError(f"{url}: {e}") from e
            wait = 10 * 2 ** i  # 10, 20, 40, 80, 160 s
            if isinstance(e, urllib.error.HTTPError) and e.code == 429:
                retry_after = e.headers.get("Retry-After", "")
                if retry_after.isdigit():
                    wait = max(wait, int(retry_after))
            time.sleep(min(wait, 300))


def npm_rows(today):
    pkgs = sorted(get("https://registry.npmjs.org/-/org/oasisomniverse/package"))
    rows = []
    for p in pkgs:
        total, start = 0, NPM_START
        while start <= today:
            end = min(start + timedelta(days=500), today)
            d = get(f"https://api.npmjs.org/downloads/range/{start}:{end}/{p}")
            total += sum(x["downloads"] for x in d.get("downloads", []))
            start = end + timedelta(days=1)
        row = {"date": today.isoformat(), "registry": "npm", "package": p, "total": total, "method": "api"}
        for name, key in (("day", "last-day"), ("week", "last-week"), ("month", "last-month"), ("year", "last-year")):
            row[name] = get(f"https://api.npmjs.org/downloads/point/{key}/{p}").get("downloads", 0)
        rows.append(row)
    return rows


def derive(today, total, prev):
    """Downloads per period from earlier (date, total) snapshots; blank when history is too short."""
    out = {}
    for name, days in PERIODS.items():
        start = today - timedelta(days=days)
        usable = [s for s in prev if (today - s[0]).days >= 0.4 * days]
        out[name] = ""
        if not usable:
            continue
        ref = min(usable, key=lambda s: abs((s[0] - start).days))  # the snapshot nearest the period start
        value = round((total - ref[1]) / (today - ref[0]).days * days)
        if value <= total:  # more than the lifetime total means the extrapolation is not valid
            out[name] = value
    return out


def snapshots(history, registry, package, today):
    return sorted((date.fromisoformat(r["date"]), int(r["total"])) for r in history
                  if r["registry"] == registry and r["package"] == package
                  and r["date"] < today.isoformat() and r["method"] != STALE)


def nuget_totals():
    totals = {}
    for host in NUGET_REPLICAS:
        d = get(f"https://{host}.nuget.org/query?q=owner:OASISOmniverse&take=1000&prerelease=true")
        if len(d["data"]) != d["totalHits"]:
            raise RuntimeError(f"{host}: got {len(d['data'])} of {d['totalHits']} packages")
        for p in d["data"]:
            totals[p["id"]] = max(totals.get(p["id"], 0), int(p["totalDownloads"]))
    return totals


def nuget_rows(today, history):
    rows = []
    totals = nuget_totals()
    prev = {p: snapshots(history, "nuget", p, today) for p in totals}
    known = [p for p in totals if prev[p]]
    stale = bool(known) and all(totals[p] == prev[p][-1][1] for p in known)
    if stale:
        print("WARNING: no NuGet total has moved since the last snapshot; rows marked", STALE)
    for pid in sorted(totals, key=str.lower):
        row = {"date": today.isoformat(), "registry": "nuget", "package": pid, "total": totals[pid],
               "method": STALE if stale else "derived"}
        rows.append(row if stale else {**row, **derive(today, totals[pid], prev[pid])})
    html = get("https://www.nuget.org/profiles/OASISOmniverse", parse=lambda r: r.read().decode("utf-8"))
    m = re.search(r'class="value">([\d,]+)</div>\s*<div class="description">Total downloads', html)
    if not m:
        raise RuntimeError("nuget.org profile page: total downloads not found")
    total = int(m.group(1).replace(",", ""))
    rows.append({"date": today.isoformat(), "registry": "nuget-profile", "package": "OASISOmniverse",
                 "total": total, "method": "derived",
                 **derive(today, total, snapshots(history, "nuget-profile", "OASISOmniverse", today))})
    return rows


def main():
    today = date.fromisoformat(sys.argv[sys.argv.index("--date") + 1]) if "--date" in sys.argv else date.today()
    history = []
    if CSV_PATH.exists():
        with CSV_PATH.open(newline="", encoding="utf-8") as f:
            history = list(csv.DictReader(f))
    new = npm_rows(today) + nuget_rows(today, history)
    kept = [r for r in history if r["date"] != today.isoformat()]
    CSV_PATH.parent.mkdir(parents=True, exist_ok=True)
    with CSV_PATH.open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=FIELDS, lineterminator="\n")
        w.writeheader()
        w.writerows(sorted(kept + new, key=lambda r: (r["date"], r["registry"], r["package"].lower())))
    for reg in ("npm", "nuget", "nuget-profile"):
        rs = [r for r in new if r["registry"] == reg]
        print(f"{reg}: {len(rs)} packages, total {sum(int(r['total']) for r in rs):,}")


if __name__ == "__main__":
    main()
