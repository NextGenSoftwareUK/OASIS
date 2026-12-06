#!/usr/bin/env python3
"""Append today's OASIS package download snapshot to Docs/WIP/Stats/DOWNLOAD_STATS_HISTORY.csv.

npm (@oasisomniverse): day/week/month/year come from api.npmjs.org point endpoints; total is the
sum of the daily range series since 2025-01-01.
NuGet (owner OASISOmniverse): only totalDownloads is published, so day/week/month/year are derived
from earlier dated snapshots in the CSV (average per day between snapshots, scaled to the period)
and marked method=derived. Blank means no earlier snapshot exists yet.

Usage: python Scripts/Stats/fetch_download_stats.py [--date YYYY-MM-DD]
Idempotent: rows for the snapshot date are replaced, not duplicated.
"""
import csv, json, sys, time, urllib.request
from datetime import date, timedelta
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CSV_PATH = ROOT / "Docs/WIP/Stats/DOWNLOAD_STATS_HISTORY.csv"
FIELDS = ["date", "registry", "package", "total", "day", "week", "month", "year", "method"]
PERIODS = {"day": 1, "week": 7, "month": 30, "year": 365}
NPM_START = date(2025, 1, 1)
UA = {"User-Agent": "oasis-download-stats"}


def get(url, tries=3):
    for i in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60) as r:
                return json.load(r)
        except Exception as e:  # rate limit or transient network error: back off, then fail loudly
            if i == tries - 1:
                raise RuntimeError(f"{url}: {e}") from e
            time.sleep(5 * (i + 1))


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


def nuget_rows(today, history):
    d = get("https://azuresearch-usnc.nuget.org/query?q=owner:OASISOmniverse&take=1000&prerelease=true")
    rows = []
    for p in sorted(d["data"], key=lambda x: x["id"].lower()):
        pid, total = p["id"], int(p["totalDownloads"])
        prev = sorted((date.fromisoformat(r["date"]), int(r["total"])) for r in history
                      if r["registry"] == "nuget" and r["package"] == pid and r["date"] < today.isoformat())
        row = {"date": today.isoformat(), "registry": "nuget", "package": pid, "total": total, "method": "derived"}
        for name, days in PERIODS.items():
            start = today - timedelta(days=days)
            before = [s for s in prev if s[0] <= start]
            ref = before[-1] if before else (prev[0] if prev else None)
            if ref is None:
                row[name] = ""
            else:
                span = (today - ref[0]).days
                row[name] = round((total - ref[1]) / span * days)
        rows.append(row)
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
    for reg in ("npm", "nuget"):
        rs = [r for r in new if r["registry"] == reg]
        print(f"{reg}: {len(rs)} packages, total {sum(int(r['total']) for r in rs):,}")


if __name__ == "__main__":
    main()
