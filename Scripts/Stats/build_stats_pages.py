#!/usr/bin/env python3
"""Build two self-contained static HTML pages (inline SVG, no scripts, no external requests).

  Docs/WIP/Stats/package-downloads.html   PUBLIC: download totals, daily chart, top 10 packages.
                                          Copy it into the public site (OPORTAL-JS/package-downloads.html).
  Docs/WIP/Team/TEAM_DASHBOARD.html       INTERNAL ONLY: agent ratings from TEAM_SCORECARD.md. Never publish.

Run after fetch_download_stats.py (reads DOWNLOAD_STATS_HISTORY.csv). Standard library only.
"""
import csv, re
from collections import defaultdict
from datetime import date, datetime
from html import escape

from fetch_download_stats import CSV_PATH, ROOT, STALE

STYLE = """body{font:16px/1.5 system-ui,sans-serif;max-width:2200px;margin:0 auto;padding:clamp(12px,3vw,32px);color:#efefef;background:#000}
h1{font-size:28px;margin:0 0 4px}h2{margin-top:36px}.sub{color:#9c9c9c}a{color:#6cb0ff}
.tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:12px;margin:20px 0}
.tile{border:1px solid #333;border-radius:10px;padding:14px}.tile b{display:block;font-size:26px;font-variant-numeric:tabular-nums}
.tile span{color:#9c9c9c;font-size:13px}table{border-collapse:collapse;width:100%;font-size:13px;font-variant-numeric:tabular-nums}td{vertical-align:top}
th,td{text-align:left;padding:6px 8px;border-bottom:1px solid #2a2a2a}.r{text-align:right}.wrap{overflow-x:auto;-webkit-overflow-scrolling:touch;max-width:100%}td,th{overflow-wrap:anywhere}td:not(:nth-child(3)){overflow-wrap:normal}
svg{width:100%;height:auto}.note{color:#9c9c9c;font-size:13px}
.chart{margin:16px 0;background:#191919;border:1px solid #333;border-radius:10px;padding:8px}
.chart svg{--bg:#191919;--ink:#efefef;--ink2:#9c9c9c;--grid:#333333;--s1:#338ced;--s2:#e76624;--neg:#eb6263}code{font-size:.9em}
ul{padding-left:24px;margin:16px 0}li{margin-bottom:14px;line-height:1.6}li:last-child{margin-bottom:0}
@media(min-width:1600px){table{font-size:15px}body{font-size:17px}}p{margin:16px 0}"""


def page(title, body):
    return (f'<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="color-scheme" content="dark"><meta name="viewport" content="width=device-width,initial-scale=1">'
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


def inline(t):
    t = escape(t)
    t = re.sub(r"`([^`]+)`", r"<code>\1</code>", t)
    t = re.sub(r"\*\*([^*]+)\*\*", r"<b>\1</b>", t)
    return re.sub(r"\[([^\]]+)\]\(([^)]+)\)", lambda m: m.group(1) if not m.group(2).startswith("http") else f'<a href="{m.group(2)}">{m.group(1)}</a>', t)


def md_to_html(md, base):
    """Convert DOWNLOAD_DASHBOARD.md (headings, paragraphs, bullets, tables, images) to HTML, inlining the chart SVGs."""
    out, lines, i = [], md.replace("\r\n", "\n").split("\n"), 0
    while i < len(lines):
        ln = lines[i]
        if ln.startswith("# "):
            out.append(f"<h1>{inline(ln[2:])}</h1>")
        elif ln.startswith("## "):
            out.append(f"<h2>{inline(ln[3:])}</h2>")
        elif ln.startswith("!["):
            m = re.match(r"!\[([^\]]*)\]\(([^)]+)\)", ln)
            svg = re.sub(r"<\?xml[^>]*\?>", "", (base / m.group(2)).read_text(encoding="utf-8"))
            out.append(f'<figure class="chart" aria-label="{escape(m.group(1))}">{svg}</figure>')
        elif ln.startswith("|"):
            blk = []
            while i < len(lines) and lines[i].startswith("|"):
                blk.append([c.strip() for c in lines[i].strip().strip("|").split("|")])
                i += 1
            i -= 1
            head, body = blk[0], [r for r in blk[2:]]
            out.append('<div class="wrap"><table><thead><tr>' + "".join(f"<th>{inline(h)}</th>" for h in head) + "</tr></thead><tbody>"
                       + "".join("<tr>" + "".join(f"<td>{inline(c)}</td>" for c in r) + "</tr>" for r in body) + "</tbody></table></div>")
        elif ln.startswith("- "):
            items = []
            while i < len(lines) and lines[i].startswith("- "):
                items.append(f"<li>{inline(lines[i][2:])}</li>")
                i += 1
            i -= 1
            out.append("<ul>" + "".join(items) + "</ul>")
        elif ln.strip():
            out.append(f"<p>{inline(ln)}</p>")
        i += 1
    return "\n".join(out)


def downloads_page():
    base = ROOT / "Docs/WIP/Stats"
    body = md_to_html((base / "DOWNLOAD_DASHBOARD.md").read_text(encoding="utf-8"), base)
    body = re.sub(r" Generated by <code>[^<]*</code> from \S+\. Do not edit by hand\.", "", body)
    (base / "package-downloads.html").write_text(page("OASIS package downloads", body), encoding="utf-8", newline="\n")


def team_page():
    md = (ROOT / "Docs/WIP/Team/TEAM_SCORECARD.md").read_text(encoding="utf-8").replace("\r\n", "\n")
    weeks = []
    for m in re.finditer(r"^## (Week ending (\d+) (\w+) (\d{4})[^\n]*)\n(.*?)(?=^## )", md, re.S | re.M):
        when = datetime.strptime(f"{m.group(2)} {m.group(3)} {m.group(4)}", "%d %B %Y")
        weeks.append((when, m.group(1), m.group(5)))
    weeks.sort(key=lambda w: w[0], reverse=True)  # newest first
    parts = []
    for _, title, block in weeks:
        rows = [[c.strip().strip("*") for c in ln.strip().strip("|").split("|")] for ln in block.splitlines() if ln.startswith("|")]
        head, data = rows[0], [r for r in rows[1:] if not set(r[0]) <= set("-: ")]
        th = "".join(f"<th>{escape(h)}</th>" for h in head)
        td = "".join("<tr>" + "".join(f"<td>{escape(re.sub(r'[*`]', '', c))}</td>" for c in r) + "</tr>" for r in data)
        notes = "".join(f"<p>{escape(re.sub(r'[*`]', '', ln))}</p>" for ln in block.splitlines()
                        if ln.startswith(("**Top 3", "**Falling behind", "**Change at the end", "**Team issues")))
        parts.append(f'<h2>{escape(title)}</h2><div class="wrap"><table><thead><tr>{th}</tr></thead><tbody>{td}</tbody></table></div>{notes}')
    body = ('<h1>OASIS team dashboard (internal only)</h1><p class="sub">Agent ratings from TEAM_SCORECARD.md, newest week first. '
            'Only CI-verified results count. Do not publish this page.</p>' + "".join(parts) +
            '<p class="note">Built by Scripts/Stats/build_stats_pages.py from every "Week ending" section in the scorecard.</p>')
    (ROOT / "Docs/WIP/Team/TEAM_DASHBOARD.html").write_text(page("OASIS team dashboard (internal)", body), encoding="utf-8", newline="\n")


if __name__ == "__main__":
    downloads_page()
    team_page()
    print("wrote Docs/WIP/Stats/package-downloads.html and Docs/WIP/Team/TEAM_DASHBOARD.html")
