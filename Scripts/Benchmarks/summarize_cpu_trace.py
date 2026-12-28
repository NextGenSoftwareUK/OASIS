#!/usr/bin/env python3
"""Where managed CPU time goes, from a dotnet-trace speedscope file.

Counts only samples whose leaf is CPU_TIME, so threads that are waiting do not hide the work.
Usage: summarize_cpu_trace.py <file.speedscope.json> [rows]
"""
import json
import sys
from collections import Counter


def main():
    path, rows = sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 60
    with open(path, encoding="utf-8-sig") as handle:
        trace = json.load(handle)
    names = [frame["name"] for frame in trace["shared"]["frames"]]
    inclusive, self_time, total = Counter(), Counter(), 0.0

    def add(stack, weight):
        nonlocal total
        if weight <= 0 or not stack or names[stack[-1]] != "CPU_TIME":
            return
        total += weight
        if len(stack) > 1:
            self_time[names[stack[-2]]] += weight
        for name in {names[i] for i in stack[:-1]}:
            inclusive[name] += weight

    for profile in trace["profiles"]:
        if profile["type"] == "sampled":
            for stack, weight in zip(profile["samples"], profile["weights"]):
                add(stack, weight)
            continue
        stack, at = [], profile["startValue"]
        for event in profile["events"]:
            add(stack, event["at"] - at)
            at = event["at"]
            if event["type"] == "O":
                stack.append(event["frame"])
            elif stack:
                stack.pop()

    if not total:
        sys.exit("No CPU_TIME samples in " + path)
    for title, counter, only in (("Self", self_time, ""), ("Inclusive", inclusive, ""), ("Inclusive, OASIS code", inclusive, "OASIS")):
        print(f"\n{title} (% of {total:.0f} ms CPU)")
        for name, weight in [item for item in counter.most_common() if only in item[0]][:rows]:
            print(f"{100 * weight / total:6.1f}  {name[:220]}")


if __name__ == "__main__":
    main()
