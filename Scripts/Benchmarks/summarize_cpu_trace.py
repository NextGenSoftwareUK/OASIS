#!/usr/bin/env python3
"""Where managed CPU time goes, from a dotnet-trace speedscope file.

Counts only samples whose leaf is CPU_TIME, and leaves out waits the sampler reports as CPU (an idle finalizer or
thread pool thread), so threads that are waiting do not hide the work. For the most expensive frames it also names the
nearest OASIS or MongoDB caller.
Usage: summarize_cpu_trace.py <file.speedscope.json> [rows]
"""
import json
import sys
from collections import Counter, defaultdict

IDLE = ("GC.RunFinalizers", "LowLevelLifoSemaphore.Wait", "LowLevelLifoSemaphore.WaitNative", "WaitHandle.WaitOne",
        "Monitor.Wait(", "ManualResetEventSlim.Wait", "MaintenanceExecutingContext.Wait")
OURS = ("NextGenSoftware", "MongoDB")
# Entering a lock someone else holds. Sampled as CPU or unmanaged time, so matched anywhere in the stack.
LOCKED = ("Monitor.Enter_Slowpath", "Monitor.ReliableEnter", "Lock.EnterSlow", "Lock.TryEnterSlow")


def main():
    path, rows = sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 60
    with open(path, encoding="utf-8-sig") as handle:
        trace = json.load(handle)
    names = [frame["name"] for frame in trace["shared"]["frames"]]
    inclusive, self_time, total = Counter(), Counter(), 0.0
    callers, blocked, idle = defaultdict(Counter), Counter(), 0.0
    locked = Counter()

    def nearest(stack):
        return next((names[i] for i in reversed(stack) if any(word in names[i].split("!")[0] for word in OURS)), "(none of ours)")

    def add(stack, weight):
        nonlocal total, idle
        if weight > 0:
            for depth, frame in enumerate(stack):
                if any(word in names[frame] for word in LOCKED):
                    locked[nearest(stack[:depth])] += weight
                    break
        if weight <= 0 or not stack or names[stack[-1]] != "CPU_TIME":
            return
        top = names[stack[-2]] if len(stack) > 1 else ""
        if any(word in top for word in IDLE):
            idle += weight
            # A wait with our own code under it is a blocked thread, not an idle one.
            if nearest(stack[:-1]) != "(none of ours)":
                blocked[nearest(stack[:-1])] += weight
            return
        if len(stack) > 1:
            callers[top][nearest(stack[:-1])] += weight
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
    print(f"\nNearest OASIS or MongoDB caller of the most expensive frames (% of CPU)")
    for name, weight in self_time.most_common(8):
        print(f"{100 * weight / total:6.1f}  {name[:160]}")
        for caller, part in callers[name].most_common(5):
            print(f"        {100 * part / total:5.1f}  {caller[:220]}")
    print("\nWaiting to enter a lock (ms of thread time), by the code that took it")
    for name, weight in locked.most_common(10):
        print(f"{weight:9.0f}  {name[:220]}")
    print(f"\nBlocked in our code (ms of thread time; idle and blocked together were {idle:.0f} ms)")
    for name, weight in blocked.most_common(15):
        print(f"{weight:9.0f}  {name[:220]}")


if __name__ == "__main__":
    main()
