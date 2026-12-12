#!/usr/bin/env python3
"""Build Docs/WIP/Stats/DOWNLOAD_DASHBOARD.md and charts/*.svg from DOWNLOAD_STATS_HISTORY.csv.

Run fetch_download_stats.py first. Standard library only. The npm daily series, versions and release
dates are read live from the npm and NuGet APIs; every NuGet total comes from the CSV.

% change compares the downloads in the latest period with the period before it. npm uses the real
daily series. NuGet needs a snapshot near the start of both periods (see TOLERANCE), otherwise "new".
"""
import csv, gzip, json
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor
from datetime import date, timedelta
from html import escape

from fetch_download_stats import CSV_PATH, NPM_START, NUGET_REPLICAS, STALE, get

OUT = CSV_PATH.parent
CHARTS = OUT / "charts"
DAYS = {"week": 7, "month": 30, "year": 365}
TOLERANCE = {"week": 2, "month": 5, "year": 20}  # how far (days) a snapshot may be from the period edge
MILESTONES = [100_000, 250_000, 500_000, 600_000, 700_000, 750_000, 800_000, 900_000, 1_000_000, 1_500_000, 2_000_000]


# ---------- data ----------
def load():
    hist = defaultdict(dict)  # (registry, package) -> {date: total}
    rows = defaultdict(dict)  # date -> {(registry, package): row}
    with CSV_PATH.open(newline="", encoding="utf-8") as f:
        for r in csv.DictReader(f):
            if r["method"] == STALE:
                continue
            key, d = (r["registry"], r["package"]), date.fromisoformat(r["date"])
            hist[key][d] = int(r["total"])
            rows[d][key] = r
    return hist, rows


def npm_daily(pkg, today):
    out, start = {}, NPM_START
    while start <= today:
        end = min(start + timedelta(days=500), today)
        for x in get(f"https://api.npmjs.org/downloads/range/{start}:{end}/{pkg}").get("downloads", []):
            out[date.fromisoformat(x["day"])] = x["downloads"]
        start = end + timedelta(days=1)
    return out


def npm_meta(pkg):
    d = get(f"https://registry.npmjs.org/{pkg.replace('/', '%2f')}")
    v = d["dist-tags"]["latest"]
    versions = get(f"https://api.npmjs.org/versions/{pkg.replace('/', '%2f')}/last-week")["downloads"]
    return v, d["time"][v][:10], versions


def nuget_published(pkg, version):
    def parse(r):
        b = r.read()
        return json.loads(gzip.decompress(b) if b[:2] == b"\x1f\x8b" else b)
    leaf = get(f"https://api.nuget.org/v3/registration5-gz-semver2/{pkg.lower()}/{version.lower()}.json", parse=parse)
    return leaf["published"][:10]


def pct(now, before):
    if before is None or now is None or before <= 0:
        return None
    return (now - before) / before * 100


def npm_change(series, last, days):
    cur = sum(v for d, v in series.items() if last - timedelta(days=days) < d <= last)
    old = sum(v for d, v in series.items() if last - timedelta(days=2 * days) < d <= last - timedelta(days=days))
    return pct(cur, old)


def snap_change(snaps, today, period):
    days, tol = DAYS[period], TOLERANCE[period]
    def near(target):
        c = [d for d in snaps if abs((d - target).days) <= tol and d < today]
        return min(c, key=lambda d: abs((d - target).days)) if c else None
    a, b = near(today - timedelta(days=days)), near(today - timedelta(days=2 * days))
    if not a or not b or a <= b:
        return None
    return pct((snaps[today] - snaps[a]) / (today - a).days, (snaps[a] - snaps[b]) / (a - b).days)


# ---------- formatting ----------
def n(v):
    return "-" if v in (None, "") else f"{int(v):,}"


def p(v):
    return "new" if v is None else f"{v:+.0f}%"


def table(head, rows):
    return "\n".join(["| " + " | ".join(head) + " |", "|" + "---|" * len(head)]
                     + ["| " + " | ".join(str(c) for c in r) + " |" for r in rows])


# ---------- charts ----------
STYLE = """<style>
svg{--bg:#ffffff;--ink:#191919;--ink2:#666666;--grid:#e6e6e6;--s1:#257de0;--s2:#f47230;--neg:#ec4647}
@media (prefers-color-scheme:dark){svg{--bg:#191919;--ink:#efefef;--ink2:#9c9c9c;--grid:#333333;--s1:#338ced;--s2:#e76624;--neg:#eb6263}}
text{font:12px system-ui,-apple-system,'Segoe UI',sans-serif;fill:var(--ink2)}
.t{font-size:15px;font-weight:600;fill:var(--ink)}.v{fill:var(--ink)}.g{stroke:var(--grid);stroke-width:1}
</style>"""


def save(name, w, h, title, sub, body):
    (CHARTS / name).write_text(
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}" role="img" '
        f'aria-label="{escape(title)}">{STYLE}<rect width="{w}" height="{h}" style="fill:var(--bg)"/>'
        f'<text class="t" x="16" y="26">{escape(title)}</text><text x="16" y="45">{escape(sub)}</text>\n'
        + "\n".join(body) + "\n</svg>\n", encoding="utf-8", newline="\n")


def nice_max(v):
    mag = 10 ** (len(str(int(max(v, 1)))) - 1)
    return next(m * mag for m in (1, 1.2, 1.6, 2, 3, 4, 5, 6, 8, 10) if m * mag >= v)


def short(v):
    return f"{v / 1000:g}K" if v >= 10_000 else f"{v:,.0f}"


def axis(x0, x1, y0, y1, top):
    out = []
    for i in range(5):
        y = y1 - (y1 - y0) * i / 4
        out.append(f'<line class="g" x1="{x0}" x2="{x1}" y1="{y:.1f}" y2="{y:.1f}"/>'
                   f'<text x="{x0 - 6}" y="{y + 4:.1f}" text-anchor="end">{short(top * i / 4)}</text>')
    return out


def line_panel(x0, x1, y0, y1, pts, label, color, dots):
    """One panel with its own y scale: pts is [(date, value)]."""
    d0, d1 = pts[0][0], pts[-1][0]
    top = nice_max(max(v for _, v in pts) * 1.02)
    X = lambda d: x0 + (x1 - x0) * (d - d0).days / max((d1 - d0).days, 1)
    Y = lambda v: y1 - (y1 - y0) * v / top
    out = axis(x0, x1, y0, y1, top)
    out.append(f'<text class="v" x="{x0}" y="{y0 - 12}">{label}: {pts[-1][1]:,}</text>')
    path = " ".join(f"{X(d):.1f},{Y(v):.1f}" for d, v in pts)
    out.append(f'<polyline points="{path}" style="fill:none;stroke:var({color});stroke-width:2;stroke-linejoin:round;stroke-linecap:round"/>')
    for d, v in (pts if dots else pts[-1:]):
        out.append(f'<circle cx="{X(d):.1f}" cy="{Y(v):.1f}" r="4" style="fill:var({color});stroke:var(--bg);stroke-width:2">'
                   f'<title>{d}: {v:,}</title></circle>')
    out.append(f'<text x="{x0}" y="{y1 + 18}">{d0:%d %b %Y}</text><text x="{x1}" y="{y1 + 18}" text-anchor="end">{d1:%d %b %Y}</text>')
    return out


def hbars(name, title, sub, items, fmt):
    """items: [(label, value, css colour variable)]; negative values grow left from zero."""
    w, rh, left = 900, 26, 400
    h = 70 + rh * len(items)
    lo, hi = min(0, *(v for _, v, _ in items)), max(0, *(v for _, v, _ in items))
    x0, x1 = left + (50 if lo < 0 else 0), w - 80
    X = lambda v: x0 + (x1 - x0) * (v - lo) / ((hi - lo) or 1)
    body = [f'<line class="g" x1="{X(0):.1f}" x2="{X(0):.1f}" y1="58" y2="{h - 8}"/>']
    for i, (lab, v, c) in enumerate(items):
        y, z, e = 62 + i * rh, X(0), X(v)
        r, s = min(4, abs(e - z)), 1 if v >= 0 else -1
        body.append(f'<path d="M{z:.1f},{y}H{e - s * r:.1f}Q{e:.1f},{y} {e:.1f},{y + r:.1f}V{y + 16 - r:.1f}Q{e:.1f},{y + 16} {e - s * r:.1f},{y + 16}H{z:.1f}Z" '
                    f'style="fill:var({c})"><title>{escape(lab)}: {fmt(v)}</title></path>'
                    f'<text x="{left - 8}" y="{y + 12}" text-anchor="end">{escape(lab)}</text>'
                    f'<text class="v" x="{e + s * 6:.1f}" y="{y + 12}" text-anchor="{"start" if s > 0 else "end"}">{fmt(v)}</text>')
    save(name, w, h, title, sub, body)


def weekly_chart(weeks):
    w, h, x0, x1, y0, y1 = 900, 340, 60, 880, 90, 300
    top = nice_max(max(v for _, v in weeks))
    body = axis(x0, x1, y0, y1, top)
    band = (x1 - x0) / len(weeks)
    bw = min(24, band - 2)
    avg = []
    for i, (d, v) in enumerate(weeks):
        x, y = x0 + band * i + (band - bw) / 2, y1 - (y1 - y0) * v / top
        r = min(4, (y1 - y) / 2)
        body.append(f'<path d="M{x:.1f},{y1}V{y + r:.1f}Q{x:.1f},{y:.1f} {x + r:.1f},{y:.1f}H{x + bw - r:.1f}Q{x + bw:.1f},{y:.1f} {x + bw:.1f},{y + r:.1f}V{y1}Z" '
                    f'style="fill:var(--s1)"><title>week to {d}: {v:,}</title></path>')
        if i >= 3:
            avg.append((x + bw / 2, y1 - (y1 - y0) * sum(q for _, q in weeks[i - 3:i + 1]) / 4 / top))
        if i % 4 == 0 and i < len(weeks) - 2 or i == len(weeks) - 1:
            body.append(f'<text x="{x + bw / 2:.1f}" y="{y1 + 18}" text-anchor="middle">{d:%d %b}</text>')
    body.append('<polyline points="' + " ".join(f"{a:.1f},{b:.1f}" for a, b in avg)
                + '" style="fill:none;stroke:var(--s2);stroke-width:2;stroke-linejoin:round"/>')
    body.append(f'<rect x="{x0}" y="60" width="12" height="12" rx="2" style="fill:var(--s1)"/><text x="{x0 + 18}" y="71">Week</text>'
                f'<line x1="{x0 + 64}" x2="{x0 + 84}" y1="66" y2="66" style="stroke:var(--s2);stroke-width:2"/><text x="{x0 + 90}" y="71">4-week rolling average</text>')
    save("weekly_downloads.svg", w, h, "npm downloads per week",
         "Weeks end on the last full day. NuGet joins once it has four weeks of daily snapshots.", body)


def share_chart(npm, nuget):
    w, x0, x1 = 900, 16, 884
    cut = x1 - (x1 - x0) * npm / (npm + nuget)
    sh = npm / (npm + nuget) * 100
    save("registry_share.svg", w, 130, "Share of all downloads by registry", "All-time totals", [
        f'<rect x="{x0}" y="60" width="{cut - x0 - 1:.1f}" height="24" style="fill:var(--s1)"><title>NuGet {nuget:,}</title></rect>',
        f'<rect x="{cut + 1:.1f}" y="60" width="{x1 - cut - 1:.1f}" height="24" style="fill:var(--s2)"><title>npm {npm:,}</title></rect>',
        f'<rect x="{x0}" y="99" width="12" height="12" rx="2" style="fill:var(--s1)"/><text class="v" x="{x0 + 18}" y="110">NuGet {100 - sh:.1f}% ({nuget:,})</text>',
        f'<rect x="{x0 + 220}" y="99" width="12" height="12" rx="2" style="fill:var(--s2)"/><text class="v" x="{x0 + 238}" y="110">npm {sh:.1f}% ({npm:,})</text>'])


# ---------- build ----------
def main():
    CHARTS.mkdir(parents=True, exist_ok=True)
    hist, rows = load()
    today = max(d for d, r in rows.items() if any(k[0] == "nuget" for k in r))
    cur = rows[today]
    pkgs = [k for k in cur if k[0] in ("npm", "nuget")]
    npm = [k[1] for k in pkgs if k[0] == "npm"]

    daily = {q: npm_daily(q, today) for q in npm}
    allnpm = defaultdict(int)
    for s in daily.values():
        for d, v in s.items():
            allnpm[d] += v
    last = max(d for d, v in allnpm.items() if v)  # the last day npm has counted

    meta = {("npm", q): npm_meta(q) for q in npm}
    nuget_versions = {}
    for host in NUGET_REPLICAS:
        for x in get(f"https://{host}.nuget.org/query?q=owner:OASISOmniverse&take=1000&prerelease=true")["data"]:
            vs = {v["version"]: v["downloads"] for v in x["versions"]}
            old = nuget_versions.get(x["id"])
            if not old or sum(vs.values()) >= sum(old[1].values()):
                nuget_versions[x["id"]] = (x["version"].split("+")[0], vs)
    ids = [k[1] for k in pkgs if k[0] == "nuget"]
    with ThreadPoolExecutor(8) as ex:
        dates = list(ex.map(lambda i: nuget_published(i, nuget_versions[i][0]), ids))
    for i, d in zip(ids, dates):
        meta[("nuget", i)] = (nuget_versions[i][0], d, nuget_versions[i][1])

    prof = ("nuget-profile", "OASISOmniverse")
    change = {}
    for k in pkgs:
        change[k] = {q: (npm_change(daily[k[1]], last, DAYS[q]) if k[0] == "npm" else snap_change(hist[k], today, q)) for q in DAYS}
    npm_tot = sum(hist[("npm", q)][today] for q in npm)
    nu_tot = hist[prof][today]
    total = npm_tot + nu_tot
    npm_p = {q: sum(int(cur[("npm", x)][q]) for x in npm) for q in ("day", "week", "month", "year")}
    nu_p = {q: cur[prof][q] for q in npm_p}
    npm_c = {q: npm_change(allnpm, last, DAYS[q]) for q in DAYS}
    nu_c = {q: snap_change(hist[prof], today, q) for q in DAYS}
    # combined snapshots at every date we have a NuGet profile total
    npm_at = lambda d: npm_tot if d == today else sum(v for x, v in allnpm.items() if x <= d)
    combined = {d: t + npm_at(d) for d, t in hist[prof].items()}
    co_c = {q: snap_change(combined, today, q) for q in DAYS}

    rank = {k: i + 1 for i, k in enumerate(sorted(pkgs, key=lambda k: (-hist[k][today], k[1].lower())))}
    prior = [d for d in rows if d < today and sum(k[0] == "nuget" for k in rows[d]) > 100]
    base = min(prior, key=lambda d: abs((d - (today - timedelta(days=7))).days)) if prior else None
    old = {k: i + 1 for i, k in enumerate(sorted((k for k in rows[base] if k[0] in ("npm", "nuget")),
                                                 key=lambda k: (-hist[k][base], k[1].lower())))} if base else {}
    move = lambda k: "new" if k not in old else (f"{old[k] - rank[k]:+d}" if old[k] != rank[k] else "0")

    # charts
    body, pts = [], sorted(hist[prof].items())
    npm_pts, run = [], 0
    for d in sorted(x for x in allnpm if x <= last):
        run += allnpm[d]
        if run:
            npm_pts.append((d, run))
    body += line_panel(60, 290, 95, 260, sorted(combined.items()), "Combined", "--s1", True)
    body += line_panel(350, 580, 95, 260, pts, "NuGet", "--s1", True)
    body += line_panel(640, 870, 95, 260, npm_pts, "npm", "--s2", False)
    save("totals_over_time.svg", 900, 295, "All-time downloads over time",
         "Each panel has its own scale. NuGet and combined dots are dated snapshots; npm is daily.", body)
    weeks = []
    e = last
    while e - timedelta(days=6) >= npm_pts[0][0]:
        weeks.append((e, sum(allnpm.get(e - timedelta(days=i), 0) for i in range(7))))
        e -= timedelta(days=7)
    weeks = weeks[:26][::-1]
    weekly_chart(weeks)
    colour = {"npm": "--s2", "nuget": "--s1"}
    hbars("top10_packages.svg", "Top 10 packages by all-time downloads", "NuGet and npm together; blue is NuGet, orange is npm",
          [(k[1], hist[k][today], colour[k[0]]) for k in sorted(pkgs, key=rank.get)[:10]], lambda v: f"{v:,}")
    ch = sorted(((k[1], change[k]["week"]) for k in pkgs if change[k]["week"] is not None), key=lambda x: -x[1])
    shown = ch if len(ch) <= 40 else ch[:20] + ch[-20:]
    hbars("package_change.svg", "Week-on-week change in downloads, by package",
          "Packages with two comparable weeks" + ("" if len(ch) <= 40 else " (top 20 and bottom 20)")
          + ". Blue is up, red is down.", [(a, v, "--s1" if v >= 0 else "--neg") for a, v in shown], p)
    share_chart(npm_tot, nu_tot)

    # dashboard
    L = [f"# OASIS Download Dashboard\n\nSnapshot: {today.day} {today:%B %Y}. Generated by `Scripts/Stats/build_download_dashboard.py` from "
         "[DOWNLOAD_STATS_HISTORY.csv](DOWNLOAD_STATS_HISTORY.csv). Do not edit by hand.\n", "## Totals\n"]
    add = lambda a, b: "-" if a in (None, "") or b in (None, "") else n(int(a) + int(b))
    L.append(table(["", "All time", "Day", "Week", "Month", "Year", "WoW", "MoM", "YoY", "Packages"], [
        ["npm", n(npm_tot), *(n(npm_p[q]) for q in npm_p), *(p(npm_c[q]) for q in DAYS), len(npm)],
        ["NuGet (derived)", n(nu_tot), *(n(nu_p[q]) for q in npm_p), *(p(nu_c[q]) for q in DAYS), len(ids)],
        ["**Combined**", f"**{total:,}**", *(add(npm_p[q], nu_p[q]) for q in npm_p), *(p(co_c[q]) for q in DAYS), len(pkgs)]]))
    s_sum = sum(hist[k][today] for k in pkgs if k[0] == "nuget")
    first = min(hist[prof])
    L.append(f"""
How to read this:

- NuGet totals are the nuget.org profile figure. The sum of the per-package search figures is {s_sum:,}; the two update at different times.
- NuGet publishes only running totals. Its day, week and month figures are derived: the average per day since the snapshot nearest the start of the period, scaled to the period. "-" means the snapshots do not go back far enough. NuGet has grown by {nu_tot - hist[prof][first]:,} since {first.day} {first:%B %Y}, our first snapshot.
- % change compares a period with the one before it. "new" means there is no comparable earlier period.
- Downloads include mirrors, bots and CI restores, and npm spikes usually follow a release. They are not user counts.""")
    if base and (today - base).days < 7:
        L.append(f"- Per-package NuGet figures and rank movement compare with {base.day} {base:%B %Y}, {(today - base).days} days ago. That snapshot came from a "
                 "search replica that was lagging, so per-package NuGet rates are overstated until a full week of daily snapshots exists. The NuGet row above is not affected.")
    L += ["\n![Totals over time](charts/totals_over_time.svg)\n", "![Share by registry](charts/registry_share.svg)\n",
          "## Weekly downloads\n", "![Weekly downloads](charts/weekly_downloads.svg)\n"]
    L.append(table(["Week to", "npm downloads", "4-week average"],
                   [[d, n(v), n(sum(q for _, q in weeks[i - 3:i + 1]) / 4) if i >= 3 else "-"] for i, (d, v) in enumerate(weeks)][::-1][:8]))
    L += ["\n## Highlights\n"]
    up = [(a, v) for a, v in ch if v > 0][:5]
    dn = [(a, v) for a, v in ch[::-1] if v < 0][:5]
    L.append("- Fastest growing (week on week): " + (", ".join(f"{a} {p(v)}" for a, v in up) or "none") + ".")
    L.append("- Declining (week on week): " + (", ".join(f"{a} {p(v)}" for a, v in dn) or "none") + ".")
    if base:
        newp = [k[1] for k in pkgs if k not in old]
        L.append(f"- First seen since the {base.day} {base:%B} snapshot: " + (", ".join(f"{q} (latest release {meta[k][1]})" for k in pkgs if k not in old for q in [k[1]]) if newp else "none") + ".")
    prev_c = max((d for d in combined if d < today), default=None)
    if prev_c:
        crossed = [m for m in MILESTONES if combined[prev_c] < m <= total]
        crossed_n = [m for m in MILESTONES if hist[prof][prev_c] < m <= nu_tot]
        L.append(f"- Milestones crossed since {prev_c.day} {prev_c:%B}: combined " + (", ".join(f"{m:,}" for m in crossed) or "none")
                 + "; NuGet " + (", ".join(f"{m:,}" for m in crossed_n) or "none") + ".")
    nxt = next((m for m in MILESTONES if m > total), None)
    if nxt:
        L.append(f"- Next combined milestone: {nxt:,} ({nxt - total:,} to go).")
    L += ["\n## Top packages\n", "![Top 10 packages](charts/top10_packages.svg)\n", "## Change by package\n",
          "![Week-on-week change by package](charts/package_change.svg)\n", "## Downloads by version\n",
          "npm shows the last 7 days; NuGet shows all time. Top five versions of each package.\n"]
    vr = []
    for reg in ("npm", "nuget"):
        for k in sorted((k for k in pkgs if k[0] == reg), key=rank.get)[:5]:
            top = sorted(meta[k][2].items(), key=lambda x: -x[1])[:5]
            vr.append([k[1], "last 7 days" if reg == "npm" else "all time", ", ".join(f"{v} ({c:,})" for v, c in top)])
    L.append(table(["Package", "Period", "Versions (downloads)"], vr))
    L += ["\n## All packages\n", "Rank movement is positive when a package has climbed. Share is of all package downloads.\n"]
    allsum = sum(hist[k][today] for k in pkgs)
    L.append(table(["Rank", "Move", "Package", "Registry", "Total", "Share", "Day", "Week", "Month", "Year", "WoW", "MoM", "YoY", "Latest", "Released"],
                   [[rank[k], move(k), k[1], k[0], n(hist[k][today]), f"{hist[k][today] / allsum * 100:.2f}%",
                     *(n(cur[k][q]) for q in npm_p), *(p(change[k][q]) for q in DAYS), meta[k][0],
                     "unlisted" if meta[k][1].startswith("1900") else meta[k][1]] for k in sorted(pkgs, key=rank.get)]))
    (OUT / "DOWNLOAD_DASHBOARD.md").write_text("\n".join(L) + "\n", encoding="utf-8", newline="\n")
    print(f"combined {total:,}; npm {npm_tot:,}; NuGet {nu_tot:,}; {len(pkgs)} packages; {len(ch)} with a week-on-week figure")


if __name__ == "__main__":
    main()
