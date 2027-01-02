#!/usr/bin/env python3
"""Fail when product code outside the MongoDB provider starts opening its own MongoDB client.

All data is held as holons (AGENTS.md, "Only three databases"). The files below did so before this check existed; the
list may only shrink, so a file that no longer opens a client must be removed from it.
"""
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
PROVIDER = "Providers/Storage/NextGenSoftware.OASIS.API.Providers.MongoOASIS/"
EXEMPT = re.compile(r"(^|/)(Tests?|TestProjects|TestHosts|TestSupport|Docs|Archived|Examples|FrozenRawMongoBaseline)(/|$)"
                    r"|Tests?(\.|/)|\.(UnitTests|IntegrationTests|TestHarness)(/|$)")
NEW_CLIENT = re.compile(r"new\s+(MongoDB\.Driver\.)?MongoClient\s*\(|IdleAwareMongo\.Create\s*\(|IMongoClient\s+\w+\s*=\s*new\b")
BASELINE = {
    "OASIS Architecture/NextGenSoftware.OASIS.API.Core/Security/Mfa/MongoMfaStore.cs",
    "OASIS Architecture/NextGenSoftware.OASIS.API.Core/Services/Hosting/IdleAwareMongo.cs",
    "OASIS Architecture/NextGenSoftware.OASIS.API.Core/Services/Subscriptions/MongoUsageOutboxStore.cs",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/AccessLog/MongoAccessLogStore.cs",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/HyperDrive/ReplicaBaselineRepairCommand.cs",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Purge/MongoHolonPurgeStore.cs",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Seal/HolonSealPolicy.cs",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/MongoSubscriptionUsageRepository.cs",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/SubscriptionReconciliation/MongoUsageReconciler.cs",
    "Providers/Network/NextGenSoftware.OASIS.API.Providers.TelegramOASIS/TelegramOASISProvider.cs",
    "Tools/MongoReplicaSetCoordinator/Program.cs",
    "WEB6/NextGenSoftware.OASIS.Web6.WebAPI/Services/LegacyScheduleCopy.cs",
}


def main():
    out = subprocess.run(["git", "ls-files", "-z", "--recurse-submodules", "*.cs"], cwd=ROOT, capture_output=True, check=True).stdout
    found = set()
    for name in out.decode("utf-8", "replace").split("\0"):
        if not name or name.startswith(PROVIDER) or EXEMPT.search(name):
            continue
        if NEW_CLIENT.search((ROOT / name).read_text(encoding="utf-8", errors="replace")):
            found.add(name)
    problems = [f"{name}: opens its own MongoDB client; keep the data in holons through the managers" for name in sorted(found - BASELINE)]
    problems += [f"{name}: no longer opens a MongoDB client; remove it from BASELINE" for name in sorted(BASELINE - found)]
    if problems:
        print("\n".join(problems))
        return 1
    print(f"OK: no new direct MongoDB clients ({len(found)} earlier ones remain).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
