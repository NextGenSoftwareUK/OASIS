#!/usr/bin/env python3
"""Fail if a project in the repository (submodules included) is not in "The OASIS.sln" and has no recorded reason.

    python3 Scripts/CI/check_solution.py
"""
import re
import sys

from test_inventory import ROOT, tracked_files

# Path prefix -> why the projects under it are not in the solution.
NOT_IN_SOLUTION = {
    "Archived/": "retired code",
    "External Libs/": "vendored extras that nothing references (Docs/Devs/VENDORED_LIBRARIES.md)",
    "OASIS Architecture/NextGenSoftware.OASIS.Edge.NearbySync.Ble/": "needs a mobile workload; built by the Edge release",
    "Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EOSIOOASIS/EOSNewYork.EOSCore/": "its sources are compiled directly into the EOSIO provider",
    "Scripts/TestHosts/Fixtures/GoMapSandboxSeed/": "builds only against references exported from the pinned sandbox image",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.Core.TestHarness/": "same project name as the copy under ONODE/TestProjects, pending merge",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests/": "same project name as the copy under ONODE/TestProjects, pending merge",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.TestHarness/": "same project name as the copy under ONODE/TestProjects, pending merge",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests/": "same project name as the copy under ONODE/TestProjects, pending merge",
}


def missing_projects(files, solution):
    listed = {path.replace("\\", "/").lower() for path in re.findall(r'"([^"]+\.csproj)"', solution)}
    return [path for path in files
            if path.endswith(".csproj") and path.lower() not in listed
            and not any(path.startswith(prefix) for prefix in NOT_IN_SOLUTION)]


def main():
    missing = missing_projects(tracked_files(ROOT), (ROOT / "The OASIS.sln").read_text(encoding="utf-8-sig"))
    if missing:
        sys.exit('Projects missing from "The OASIS.sln":\n' + "\n".join(missing))


if __name__ == "__main__":
    main()
