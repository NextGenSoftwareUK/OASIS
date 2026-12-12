#!/usr/bin/env python3
"""Write the latest snapshot into the docs that quote download and package counts.

Updates Docs/OASIS-Package-Downloads.md, Docs/OASIS-IP-Repository-Report.md/.html and
Docs/NPM_PACKAGE_HISTORY_AND_STATS.md. Every pattern must match exactly once, so a reworded
doc fails loudly instead of being skipped. Run after fetch_download_stats.py.
"""
import csv, re
from datetime import date

from fetch_download_stats import CSV_PATH, ROOT, STALE

with CSV_PATH.open(newline="", encoding="utf-8") as f:
    rows = [r for r in csv.DictReader(f) if r["method"] != STALE]
last = max(r["date"] for r in rows if r["registry"] == "nuget")
d = date.fromisoformat(last)
day = f"{d.day} {d:%B %Y}"
get = lambda reg: sorted(((r["package"], int(r["total"])) for r in rows if r["date"] == last and r["registry"] == reg),
                         key=lambda x: (-x[1], x[0].lower()))
npm, nuget, profile = get("npm"), get("nuget"), get("nuget-profile")[0][1]
npm_sum, nuget_sum = sum(t for _, t in npm), sum(t for _, t in nuget)
num = r"[\d,]+"


def edit(path, subs):
    p = ROOT / path
    s = p.read_bytes().decode("utf-8")
    crlf = "\r\n" in s
    s = s.replace("\r\n", "\n")
    for pattern, new in subs:
        s, count = re.subn(pattern, lambda m: new, s, flags=re.M)
        if count != 1:
            raise SystemExit(f"{path}: {pattern!r} matched {count} times")
    p.write_bytes((s.replace("\n", "\r\n") if crlf else s).encode("utf-8"))
    print("updated", path)


def table(items):
    return "| Package | Total Downloads |\n|---|---|\n" + "".join(f"| {p} | {t:,} |\n" for p, t in items)


doc = "Docs/OASIS-Package-Downloads.md"
growth = f"| {day} | {profile:,} | nuget.org profile |\n"
has_row = growth.split(" |")[0] in (ROOT / doc).read_text(encoding="utf-8")
edit(doc, [
    (r"Last updated: .*$", f"Last updated: {day}"),
    (rf"^\| NuGet total downloads \(nuget.org profile page\) \| {num} \|", f"| NuGet total downloads (nuget.org profile page) | {profile:,} |"),
    (rf"^\| NuGet total downloads \(sum of per-package figures below\) \| {num} \|", f"| NuGet total downloads (sum of per-package figures below) | {nuget_sum:,} |"),
    (rf"^\| npm total downloads \| {num} \|", f"| npm total downloads | {npm_sum:,} |"),
    (rf"\*\*Combined total \(profile figure \+ npm\)\*\* \| \*\*{num}\*\*", f"**Combined total (profile figure + npm)** | **{profile + npm_sum:,}**"),
    (r"(OASISOmniverse\)|profiles/OASISOmniverse\]\([^)]*\)): .* packages\.\n\n\| Package \| Total Downloads \|\n\|---\|---\|\n(\|.*\n)+",
     f"profiles/OASISOmniverse](https://www.nuget.org/profiles/OASISOmniverse): {len(nuget)} packages.\n\n" + table(nuget)),
    (rf"\*\*Total: {num}\*\* across {num} packages \(NuGet search API, .*\)\.", f"**Total: {nuget_sum:,}** across {len(nuget)} packages (NuGet search API, {day})."),
    (r"(org/oasisomniverse\)): .* packages\.\n\n\| Package \| Total Downloads \|\n\|---\|---\|\n(\|.*\n)+",
     f"org/oasisomniverse): {len(npm)} packages.\n\n" + table(npm)),
    (rf"\*\*Total: {num}\*\* across {num} packages \(npm downloads API, .*\)\.", f"**Total: {npm_sum:,}** across {len(npm)} packages (npm downloads API, 1 January 2025 to {day})."),
] + ([] if has_row else [(r"(?<=nuget\.org profile \|\n)(?=\n)", growth)]))
edit("Docs/OASIS-IP-Repository-Report.md", [
    (rf"^\| Public NuGet packages \| {num} \|", f"| Public NuGet packages | {len(nuget)} |"),
    (rf"^\| NuGet total downloads \| .* \|", f"| NuGet total downloads | {profile:,} ({day}) |"),
    (rf"^\| Public NPM packages \| {num} \|", f"| Public NPM packages | {len(npm)} |"),
    (rf"^\| NPM total downloads \| .* \|", f"| NPM total downloads | {npm_sum:,} ({day}) |"),
])
stat = lambda value, label: (rf'(?<=">)[\dk,]+(?=</span>\s*<span class="stat-label">{label}<)', value)
edit("Docs/OASIS-IP-Repository-Report.html", [
    stat(str(len(nuget)), "Public NuGet packages"), stat(str(len(npm)), "Public NPM packages"),
    stat(f"{profile // 1000}k", "NuGet downloads"), stat(f"{npm_sum // 1000}k", "NPM downloads"),
    (rf"{num} NuGet packages · {num} NPM packages", f"{len(nuget)} NuGet packages · {len(npm)} NPM packages"),
])
edit("Docs/NPM_PACKAGE_HISTORY_AND_STATS.md", [(rf"\({num} on \d+ \w+ \d{{4}}\) for the C# packages", f"({profile:,} on {day}) for the C# packages")])
