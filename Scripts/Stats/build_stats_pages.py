#!/usr/bin/env python3
"""Build two self-contained static HTML pages (inline SVG, no scripts, no external requests).

  Docs/WIP/Stats/package-downloads.html   PUBLIC: download totals, daily chart, top 10 packages.
                                          Copy it into the public site (OPORTAL-JS/package-downloads.html).
  Docs/WIP/Team/TEAM_DASHBOARD.html       INTERNAL ONLY: agent ratings from TEAM_SCORECARD.md. Never publish.

Run after fetch_download_stats.py (reads DOWNLOAD_STATS_HISTORY.csv). Standard library only.
"""
import csv, re
from collections import defaultdict
from datetime import date
from html import escape

from fetch_download_stats import CSV_PATH, ROOT, STALE

STYLE = """body{font:16px/1.5 system-ui,sans-serif;max-width:860px;margin:0 auto;padding:24px;color:#1b1b1f;background:#fff}
h1{font-size:28px;margin:0 0 4px}h2{margin-top:36px}.sub{color:#5b5b66}
.tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:12px;margin:20px 0}
.tile{border:1px solid #dcdce2;border-radius:10px;padding:14px}.tile b{display:block;font-size:26px;font-variant-numeric:tabular-nums}
.tile span{color:#5b5b66;font-size:13px}table{border-collapse:collapse;width:100%;font-variant-numeric:tabular-nums}
th,td{text-align:left;padding:6px 10px;border-bottom:1px solid #e6e6ec}.r{text-align:right}.wrap{overflow-x:auto}
svg{width:100%;height:auto}.note{color:#5b5b66;font-size:13px}
@media(prefers-color-scheme:dark){body{background:#16161a;color:#ececf1}.tile,th,td{border-color:#34343c}.sub,.note,.tile span{color:#a0a0ac}}"""


def page(title, body):
    return (f'<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">'
            f'<title>{escape(title)}</title><style>{STYLE}</style></head><body>{body}</body></html>\n')


def load():
    rows = [r for r in csv.DictReader(CSV_PATH.open(newline="", encoding="utf-8")) if r["method"] != STALE]
    npm, prof = defaultdict(int), {}
    for r in rows:
        if r["registry"] == "npm":
            npm[r["date"]] += int(r["total"])
        elif r["registry"] == "nuget-profile":
            prof[r["date"]] = int(r["total"])
    days = sorted(set(npm) & set(prof))
    last = max(r["date"] for r in rows)
    top = sorted((r for r in rows if r["date"] == last and r["registry"] in ("npm", "nuget")), key=lambda r: -int(r["total"]))[:10]
    return days, npm, prof, last, top


def line_chart(days, vals):
    W, H, L, B = 800, 260, 64, 30
    lo, hi = min(vals) * 0.99, max(vals)
    xs = lambda i: L + i * (W - L - 16) / max(1, len(vals) - 1)
    ys = lambda v: 12 + (H - B - 12) * (1 - (v - lo) / (hi - lo or 1))
    pts = " ".join(f"{xs(i):.1f},{ys(v):.1f}" for i, v in enumerate(vals))
    grid = "".join(f'<line x1="{L}" x2="{W-16}" y1="{ys(v):.1f}" y2="{ys(v):.1f}" stroke="#8884" /><text x="{L-6}" y="{ys(v)+4:.1f}" text-anchor="end" font-size="12" fill="currentColor">{v:,.0f}</text>'
                   for v in (lo + (hi - lo) * k / 4 for k in range(5)))
    ticks = "".join(f'<text x="{xs(i):.1f}" y="{H-8}" text-anchor="middle" font-size="12" fill="currentColor">{date.fromisoformat(days[i]):%d %b}</text>'
                    for i in range(0, len(days), max(1, len(days) // 5)))
    return (f'<svg viewBox="0 0 {W} {H}" role="img" aria-label="Combined downloads per day">{grid}{ticks}'
            f'<polyline fill="none" stroke="#2563eb" stroke-width="2.5" points="{pts}"/></svg>')


def downloads_page():
    days, npm, prof, last, top = load()
    comb = [npm[d] + prof[d] for d in days]
    d = date.fromisoformat(last)
    tr = "".join(f'<tr><td>{escape(r["package"])}</td><td>{r["registry"]}</td><td class="r">{int(r["total"]):,}</td><td class="r">{int(r["week"] or 0):,}</td></tr>' for r in top)
    body = (f'<h1>OASIS package downloads</h1><p class="sub">OASIS packages on npm and NuGet have {comb[-1]:,} downloads in total as of {d.day} {d:%B %Y}.</p>'
            f'<div class="tiles"><div class="tile"><span>Combined</span><b>{comb[-1]:,}</b></div>'
            f'<div class="tile"><span>NuGet</span><b>{prof[days[-1]]:,}</b></div><div class="tile"><span>npm</span><b>{npm[days[-1]]:,}</b></div></div>'
            f'<h2>Downloads over time</h2>{line_chart(days, comb)}'
            f'<p class="note">Downloads include mirrors, bots and CI restores, so they are not user counts. NuGet is the nuget.org profile total.</p>'
            f'<h2>Top 10 packages</h2><div class="wrap"><table><thead><tr><th>Package</th><th>Registry</th><th class="r">All time</th><th class="r">Last week</th></tr></thead><tbody>{tr}</tbody></table></div>')
    (ROOT / "Docs/WIP/Stats/package-downloads.html").write_text(page("OASIS package downloads", body), encoding="utf-8", newline="\n")


def team_page():
    md = (ROOT / "Docs/WIP/Team/TEAM_SCORECARD.md").read_text(encoding="utf-8").replace("\r\n", "\n")
    m = re.search(r"^## (Week ending [^\n]+)\n(.*?)(?=^## )", md, re.S | re.M)
    week, block = m.group(1), m.group(2)
    rows = [[c.strip().strip("*") for c in ln.strip().strip("|").split("|")] for ln in block.splitlines() if ln.startswith("|")]
    head, data = rows[0], [r for r in rows[1:] if not set(r[0]) <= set("-: ")]
    th = "".join(f"<th>{escape(h)}</th>" for h in head)
    td = "".join("<tr>" + "".join(f"<td>{escape(re.sub(r'[*`]', '', c))}</td>" for c in r) + "</tr>" for r in data)
    body = (f'<h1>OASIS team dashboard (internal only)</h1><p class="sub">Agent ratings from TEAM_SCORECARD.md, {escape(week.lower())}. '
            f'Only CI-verified results count. Do not publish this page.</p><div class="wrap"><table><thead><tr>{th}</tr></thead><tbody>{td}</tbody></table></div>'
            f'<p class="note">Built by Scripts/Stats/build_stats_pages.py from the newest week in the scorecard.</p>')
    (ROOT / "Docs/WIP/Team/TEAM_DASHBOARD.html").write_text(page("OASIS team dashboard (internal)", body), encoding="utf-8", newline="\n")


if __name__ == "__main__":
    downloads_page()
    team_page()
    print("wrote Docs/WIP/Stats/package-downloads.html and Docs/WIP/Team/TEAM_DASHBOARD.html")
