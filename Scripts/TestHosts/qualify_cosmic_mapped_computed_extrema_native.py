"""Verify mixed computed reductions on the three isolated native providers in CI."""

import json
import os
import subprocess
import sys
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
RESULTS = ROOT / "TestResults" / "Neo4jCurrent"
BOUNDS = ["-m:2", "-nr:false", "-p:UseSharedCompilation=false"]
PROVIDERS = ["MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS"]
EVIDENCE = {"computedMinimumVerified", "computedMaximumVerified", "staleSnapshotExcluded",
            "foreignActorRefused", "rawSourcesPreserved", "virtualOnlyNotImported"}


def qualify(project, method, report_name, expected):
    subprocess.run(["dotnet", "test", project, *BOUNDS, "--filter", f"FullyQualifiedName~{method}",
                    "--results-directory", str(RESULTS), "--logger", f"trx;LogFileName={report_name}"],
                   cwd=ROOT, check=True)
    counts = ET.parse(RESULTS / report_name).find(".//{*}Counters").attrib
    assert counts["total"] == counts["passed"] == str(expected) and counts["failed"] == "0"


assert os.environ.get("GITHUB_ACTIONS") == "true"
RESULTS.mkdir(parents=True, exist_ok=True)
os.environ["OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT"] = str(ROOT)
assert sys.argv[1:] in ([], ["numeric"], ["grouping"], ["case-grouping"], ["grouped-reduction"])
numeric = sys.argv[1:] == ["numeric"]
case_grouping = sys.argv[1:] == ["case-grouping"]
grouped_reduction = sys.argv[1:] == ["grouped-reduction"]
grouping = case_grouping or grouped_reduction or sys.argv[1:] == ["grouping"]
suite = sys.argv[1] if sys.argv[1:] else "extrema"
native_test = ("NativeMappedComputedNumericPreservesExactSumAndMean" if numeric
               else "NativeMappedComputedExtremaExcludeStaleSnapshots")
if grouping:
    native_test = ("NativeMappedCaseGroupingUsesLiveKeys" if case_grouping else "NativeMappedComputedGroupingUsesLiveKeys")
if grouped_reduction:
    native_test = "NativeMixedGroupedReductionUsesExactComputedInputs"
report_stem = f"mapped-computed-{suite}"
evidence = (EVIDENCE - {"computedMinimumVerified", "computedMaximumVerified"}
            | {"computedSumVerified", "computedAverageVerified"}) if numeric else EVIDENCE
if grouping:
    evidence = EVIDENCE - {"computedMinimumVerified", "computedMaximumVerified"} | {"computedGroupsVerified"}
qualify("Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests",
        native_test, f"{report_stem}-native.trx", 3)
for provider in PROVIDERS:
    report = json.loads((RESULTS / f"{provider}-{report_stem}-native.json").read_text(encoding="utf-8-sig"))
    assert report["provider"] == provider and report["checks"] == 5
    assert report["ownedCleanupIds"] == report["successfulHolonWrites"] == 2
    assert report["nativeProviderVerified"] and report["exactCleanupVerified"]
    assert set(report["evidence"]) == evidence and all(report["evidence"].values())
if grouped_reduction:
    qualify("ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests",
            "MixedGroupedComputedReductionsBindOnlyExactCapturedInputAliases", f"{report_stem}-wire.trx", 1)
elif grouping:
    qualify("ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests",
            ("MixedCaseGroupingBindsBothArmsOfEachProjectedKey" if case_grouping else
             "MixedComputedGroupingBindsExactReplacementAndAcceptsDistinctInputs"), f"{report_stem}-wire.trx", 1)
elif not numeric:
    qualify("ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests", "MixedComputedReductionUsesTheNativeOutputDomain",
            f"{report_stem}-wire.trx", 4)
subprocess.run(["dotnet", "build", "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI", *BOUNDS], cwd=ROOT, check=True)
source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
assert source == os.environ["GITHUB_SHA"]
core_path = "OASIS Architecture/NextGenSoftware.OASIS.API.Core"
core = subprocess.check_output(["git", "-C", core_path, "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
pinned_core = subprocess.check_output(["git", "rev-parse", f"{source}:{core_path}"], cwd=ROOT, text=True).strip()
assert core == pinned_core
(RESULTS / f"source-{report_stem}.json").write_text(json.dumps({
    "source": source, "core": core, "nativeProviders": PROVIDERS, "nativePassed": 3, "wirePassed": 1 if grouping else (0 if numeric else 4),
    "actualWeb4Compiled": True, "ownedFixturesAbsent": True, "sharedDatabaseCalls": 0,
}) + "\n", encoding="utf-8")
