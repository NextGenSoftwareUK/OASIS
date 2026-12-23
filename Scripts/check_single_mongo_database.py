#!/usr/bin/env python3
"""Fail when product code opens a Mongo database other than the environment's main one.

OASIS uses exactly one MongoDB database per environment, named by MongoDBOASIS.DBName in the DNA (AGENTS.md,
"Only three databases"). Product code must not call GetDatabase("literal"), carry its own Mongo connection or database
setting, or name a legacy per-feature database. Tests and test harnesses (which create throwaway databases on a local or
CI Mongo) are exempt, as are the admin/local/config system databases.
"""
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
SYSTEM_DATABASES = {"admin", "local", "config"}
# FrozenRawMongoBaseline: the labelled raw-Mongo copy used only as the old side of the holon billing benchmark (see its README).
EXEMPT = re.compile(r"(^|/)(Tests?|TestProjects|TestHosts|Docs|Archived|FrozenRawMongoBaseline|bin|obj|node_modules)(/|$)|Tests?(\.|/)|\.(UnitTests|IntegrationTests|TestHarness)(/|$)|(^|/)Scripts/(check_single_mongo_database|railway_release_gate|test_railway_release_gate)\.py$")
CODE = (".cs", ".ps1", ".py", ".js", ".ts", ".yml", ".yaml", ".sh", ".json", ".env", ".toml")
GET_DATABASE = re.compile(r'GetDatabase\(\s*"([^"]*)"')
FORBIDDEN = [
    (re.compile(r"SUBSCRIPTION_MONGODB_(DATABASE|CONNECTION_STRING)|SUBSCRIPTION_OUTBOX_(DATABASE|MONGO_CONNECTION_STRING)"),
     "separate Mongo connection/database setting"),
    (re.compile(r"\boasis_(subscription_accounting|gardens|places|oland|staging|web\d+_subscription_outbox)\w*|SANDBOX_NATIVE_APPS"),
     "legacy per-feature database name"),
    (re.compile(r'"MongoDatabase"\s*:'), "per-feature MongoDatabase DNA key"),
]

# Billing still reads its own database settings until the holon billing ledger replaces it (a separate pull request).
# That pull request removes this entry; the check fails if a listed file no longer needs it.
PENDING = {"ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/SubscriptionMongoConfiguration.cs"}


def tracked_files():
    out = subprocess.run(["git", "ls-files", "-z", "--recurse-submodules"], cwd=ROOT, capture_output=True, check=True).stdout
    return [f for f in out.decode("utf-8", "replace").split("\0") if f]


def main():
    problems = []
    for name in tracked_files():
        if not name.endswith(CODE) or EXEMPT.search(name):
            continue
        path = ROOT / name
        try:
            text = path.read_text(encoding="utf-8", errors="replace")
        except OSError:
            continue
        for number, line in enumerate(text.splitlines(), 1):
            for match in GET_DATABASE.finditer(line):
                if match.group(1) not in SYSTEM_DATABASES:
                    problems.append(f"{name}:{number}: GetDatabase(\"{match.group(1)}\") names a database; use the DNA MongoDBOASIS.DBName")
            for pattern, why in FORBIDDEN:
                if pattern.search(line):
                    problems.append(f"{name}:{number}: {why}")
    for pending in sorted(PENDING):
        if not any(problem.startswith(pending + ":") for problem in problems):
            problems.append(f"{pending}: no longer breaks the rule; remove it from PENDING")
        else:
            print(f"PENDING (billing pull request): {pending}")
            problems = [problem for problem in problems if not problem.startswith(pending + ":")]
    if problems:
        print("OASIS uses only its environment's main Mongo database (AGENTS.md, 'Only three databases'):")
        print("\n".join(problems))
        return 1
    print("OK: no extra Mongo database or connection setting in product code.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
