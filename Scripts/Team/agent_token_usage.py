#!/usr/bin/env python3
"""Weekly token use of the Claude agents, from Claude Code's local session files.

Reads only token counts, model names and times. Never prints or stores any message text.
Usage: py -3 Scripts/Team/agent_token_usage.py [--weeks 4] [--match OASIS] [--json out.json]
Weeks run Sunday to Saturday (UTC) to match TEAM_SCORECARD.md. GPT agents aren't covered.
"""
import argparse, collections, datetime as dt, json, os, pathlib, time
from concurrent.futures import ProcessPoolExecutor

KEYS = ("input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens", "output_tokens")

def read(job):
    path, since = job
    seen, bad = {}, 0
    try:
        with open(path, "rb") as f:
            for line in f:
                if b'"usage"' not in line or b'"assistant"' not in line:
                    continue
                try:
                    o = json.loads(line)
                    if o.get("type") != "assistant" or o.get("timestamp", "") < since:
                        continue
                    m = o["message"]; u = m["usage"]
                    # A reply is written once per content block with the same id: keep the largest counts.
                    v = [int(u.get(k) or 0) for k in KEYS]
                    old = seen.get(m["id"])
                    if old: v = [max(a, b) for a, b in zip(v, old[2])]
                    seen[m["id"]] = (o["timestamp"][:10], m.get("model", "?"), v)
                except (ValueError, KeyError, TypeError):
                    bad += 1
    except OSError:
        bad += 1
    return seen, bad

def main():
    a = argparse.ArgumentParser(); a.add_argument("--weeks", type=int, default=4)
    a.add_argument("--match", default="OASIS"); a.add_argument("--json")
    a = a.parse_args()
    today = dt.datetime.now(dt.timezone.utc).date()
    start = today - dt.timedelta(days=(today.weekday() + 1) % 7 + 7 * (a.weeks - 1))
    root = pathlib.Path.home() / ".claude" / "projects"
    cut = time.mktime(start.timetuple()) - 86400
    files = [str(f) for d in root.iterdir() if d.is_dir() and a.match in d.name
             for f in d.rglob("*.jsonl") if f.stat().st_mtime >= cut]
    files.sort(key=os.path.getsize, reverse=True)
    replies, bad = {}, 0
    with ProcessPoolExecutor(3) as ex:
        for seen, b in ex.map(read, [(f, start.isoformat()) for f in files]):
            bad += b
            for k, v in seen.items():  # forked sessions copy history: count each reply once
                if k in replies: v = (v[0], v[1], [max(x, y) for x, y in zip(v[2], replies[k][2])])
                replies[k] = v
    weeks = collections.defaultdict(lambda: collections.defaultdict(lambda: [0] * 5))
    for day, model, v in replies.values():
        d = dt.date.fromisoformat(day); end = d + dt.timedelta(days=(5 - d.weekday()) % 7)
        for name in (model, "ALL"):
            row = weeks[end.isoformat()][name]
            for i, n in enumerate(v): row[i] += n
            row[4] += 1
    print(f"{len(files)} session files, {len(replies)} replies, {bad} unreadable lines. Millions of tokens.")
    for w in sorted(weeks):
        print(f"\nWeek ending {w}{' (part week)' if w >= today.isoformat() else ''}")
        for m, r in sorted(weeks[w].items(), key=lambda x: -x[1][3]):
            print(f"  {m:28} new in {r[0]/1e6:8.1f}  cache write {r[1]/1e6:8.1f}  cache read {r[2]/1e6:10.1f}  out {r[3]/1e6:7.1f}  replies {r[4]}")
    if a.json:
        with open(a.json, "w", encoding="utf-8") as f:
            json.dump({w: {m: dict(zip((*KEYS, "replies"), r)) for m, r in x.items()} for w, x in weeks.items()}, f, indent=1)

if __name__ == "__main__":
    main()
