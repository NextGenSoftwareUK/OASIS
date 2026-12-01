#!/usr/bin/env python3
"""Verify computed grouping keys and exact fixture cleanup on each native provider."""
import json
import os
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path

root = Path(__file__).resolve().parents[2]
results = root / "TestResults" / "Neo4jCurrent"
report = "computed-group-reductions-native.trx"
assert os.environ.get("GITHUB_ACTIONS") == "true"
results.mkdir(parents=True, exist_ok=True)
os.environ["OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT"] = str(root)
limits = ["-m:2", "-nr:false", "-p:UseSharedCompilation=false"]
web4 = "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI"
project = ("Providers/Storage/TestProjects/"
           "NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests")
tests = {"GroupedComputedReductionsUseRealNativeProvider": "computed-group-reductions-native"}
subprocess.run(["dotnet", "build", web4, *limits], cwd=root, check=True)
filters = "|".join("FullyQualifiedName~" + name for name in tests)
subprocess.run(["dotnet", "test", project, *limits, "--filter", filters, "--results-directory",
                str(results), "--logger", "trx;LogFileName=" + report], cwd=root, check=True)
providers = ("MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS")
trx = ET.parse(results / report)
outcomes = trx.findall(".//{*}UnitTestResult")
assert len(outcomes) == len(tests) * len(providers)
assert all(item.attrib["outcome"] == "Passed" for item in outcomes)
receipts = {}
for test, suffix in tests.items():
    assert sum(test in item.attrib["testName"] for item in outcomes) == len(providers)
    for provider in providers:
        name = provider + "-" + suffix + ".json"
        evidence = json.loads((results / name).read_text(encoding="utf-8-sig"))
        assert evidence["provider"] == provider and evidence["nativeProviderVerified"]
        assert evidence["exactCleanupVerified"] and evidence["successfulHolonWrites"] == 4
        assert evidence["checks"] == 2
        assert evidence["evidence"] == {
            "computedInt32ReductionsExact": True,
            "nullInputExcludedFromParticipation": True,
            "unselectedBranchNotEvaluated": True,
            "malformedSelectedBranchRefusedOffPage": True,
        }
        receipts[name] = dict(nativeProviderVerified=True, exactCleanupVerified=True)
source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=root, text=True).strip()
assert source == (os.environ.get("CQL_QUALIFICATION_SOURCE") or os.environ["GITHUB_SHA"])
core = subprocess.check_output(["git", "rev-parse", "HEAD:OASIS Architecture/NextGenSoftware.OASIS.API.Core"],
                               cwd=root, text=True).strip()
payload = dict(source=source, core=core, nativePassed=len(outcomes), testReceipts=receipts,
               actualWeb4Compiled=True, sharedDatabaseCalls=0)
(results / "source-computed-group-reductions.json").write_text(
    json.dumps(payload, indent=2) + "\n", encoding="utf-8")
