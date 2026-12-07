#!/usr/bin/env python3
"""Builds Docs/WIP/HyperDrive-Providers/HYPERDRIVE_FEATURE_MATRIX.md from the CI logs of one commit.

Each provider's native conformance test ends with HyperDriveFeatureConformance, which prints one line:
    HYPERDRIVE_MATRIX|<Provider>|mode=<native|controlled>|replication=pass|load-balancing=pass|failover=pass
This script reads those lines from every workflow run of the given commit (default: the head of Development), keeps the
latest result per provider, and writes the table and the done/total (three features per provider).

Usage: update_hyperdrive_matrix.py [commit] [--repo OWNER/NAME] [--out FILE] [--merge]
  --merge keeps providers already in the file that this commit's runs did not report.
"""
import argparse, json, re, subprocess, sys

FEATURES = ("replication", "load-balancing", "failover")
LINE = re.compile(r"HYPERDRIVE_MATRIX\|([^|]+)\|mode=([^|]+)\|replication=(\w+)\|load-balancing=(\w+)\|failover=(\w+)")

# Providers whose cells do not apply, each with its source (an official vendor page, or the interface in this repository).
NOT_APPLICABLE = (
    ("HoloOASIS.Edge", "Replication target, not a storage provider: `HoloEdgeMutationRepository.cs` implements `IHyperDriveIdempotentReplicationTarget`."),
    ("EdgeSQLiteOASIS", "Sync journal, not a storage provider: `EdgeSQLiteSyncStateStore.cs` implements `IHyperDriveSyncStateStore`."),
    ("VercelKVOASIS", "Vercel KV is no longer available: https://vercel.com/docs/redis"),
    ("LensV2OASIS", "Lens v2 data moved to Lens v3: https://lens.xyz/docs/protocol/migration/overview"),
    ("LoomOASIS", "Loom offers no open API: https://support.atlassian.com/loom/docs/does-loom-have-an-open-api/"),
    ("FarcasterOASIS", "Messages are pruned at per-account limits, so it cannot keep arbitrary records: https://docs.farcaster.xyz/learn/what-is-farcaster/messages"),
    ("EASOASIS", "Attestations can only be made and revoked: the contract has no update, delete or listing, so it is not a record store: https://github.com/ethereum-attestation-service/eas-contracts/blob/master/contracts/EAS.sol"),
)

def not_applicable_section():
    return ["", "## Not applicable", "", "| Provider | Reason and source |", "|---|---|"] + [f"| {name} | {reason} |" for name, reason in NOT_APPLICABLE]

def gh(*args):
    return subprocess.run(["gh", *args], capture_output=True, timeout=600, check=True).stdout.decode("utf-8", "replace")

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("commit", nargs="?")
    ap.add_argument("--repo", default="NextGenSoftwareUK/OASIS")
    ap.add_argument("--out", default="Docs/WIP/HyperDrive-Providers/HYPERDRIVE_FEATURE_MATRIX.md")
    ap.add_argument("--merge", action="store_true")
    ap.add_argument("--latest", action="store_true", help="read the latest completed runs of every *native-storage*/*native-engine* workflow and every workflow with a '# hyperdrive-matrix' line, instead of one commit")
    a = ap.parse_args()
    commit = a.commit or json.loads(gh("api", f"repos/{a.repo}/commits/Development"))["sha"]
    runs = json.loads(gh("run", "list", "--repo", a.repo, "--commit", commit, "--limit", "300", "--json", "databaseId,workflowName,conclusion"))
    results = {}
    if a.latest:
        import glob, os
        runs = []
        # Native storage/engine workflows by name, plus any other workflow that declares a "# hyperdrive-matrix" marker line.
        marked = [p for p in glob.glob(".github/workflows/*.yml")
                  if any(line.startswith("# hyperdrive-matrix") for line in open(p, encoding="utf-8").read().splitlines())]
        for path in sorted(set(glob.glob(".github/workflows/*native-storage*.yml") + glob.glob(".github/workflows/*native-engine*.yml") + marked)):
            # The REST runs endpoint is current; `gh run list` can lag behind recent runs.
            page = json.loads(gh("api", f"repos/{a.repo}/actions/workflows/{os.path.basename(path)}/runs?per_page=8&status=completed"))
            listed = [{"databaseId": run["id"], "workflowName": run["name"], "conclusion": run["conclusion"], "createdAt": run["created_at"]} for run in page["workflow_runs"]]
            runs.extend(listed)
        runs.sort(key=lambda run: run["createdAt"])
    if a.merge:
        try:
            for row in open(a.out, encoding="utf-8"):
                m = re.match(r"\| ([\w.]+) \| (\w+) \| (\w+) \| (\w+) \| (\w+) \|", row)
                if m and m.group(1) not in ("Provider",): results[m.group(1)] = (m.group(2), m.group(3), m.group(4), m.group(5))
        except FileNotFoundError: pass
    for run in runs:
        log = None
        for attempt in range(3):
            try:
                log = gh("run", "view", str(run["databaseId"]), "--repo", a.repo, "--log")
                break
            except (subprocess.CalledProcessError, subprocess.TimeoutExpired):
                continue
        if log is None:
            print(f"warning: could not read the log of run {run['databaseId']} ({run['workflowName']}); its lines are missing", file=sys.stderr)
            continue
        for m in LINE.finditer(log):
            results[m.group(1)] = (m.group(2), m.group(3), m.group(4), m.group(5))
    done = sum(v == "pass" for row in results.values() for v in row[1:])
    total = 3 * len(results)
    lines = ["# HyperDrive feature matrix", "",
        f"Generated by `Scripts/Providers/update_hyperdrive_matrix.py` from the CI logs of commit `{commit[:10]}`. Each provider is paired with a real SQLite peer:",
        "auto replication in both directions, auto load balancing across the pair, and auto failover when either side goes down.", "",
        f"**{done} of {total} cells proven** ({len(results)} providers reporting, three features each).", "",
        "| Provider | Mode | Replication | Load balancing | Failover |", "|---|---|---|---|---|"]
    for name in sorted(results): lines.append(f"| {name} | {results[name][0]} | {results[name][1]} | {results[name][2]} | {results[name][3]} |")
    lines += not_applicable_section()
    open(a.out, "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
    print(f"{done}/{total}")

if __name__ == "__main__": main()
