"""Qualify signed SQL and controlled Ask against isolated native grouping providers."""

import json
import os
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path

root = Path(__file__).resolve().parents[2]
results = root / "TestResults" / "Neo4jCurrent"
assert os.environ.get("GITHUB_ACTIONS") == "true"
source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=root, text=True).strip()
assert source == os.environ["CQL_QUALIFICATION_SOURCE"]
os.environ["OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT"] = str(root)
limits = ["-m:2", "-nr:false", "-p:UseSharedCompilation=false"]
project = ("Providers/Storage/TestProjects/"
           "NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests")
results.mkdir(parents=True, exist_ok=True)
report = "hosted-grouped-case-native.trx"
subprocess.run(["dotnet", "test", project, *limits, "--filter", "FullyQualifiedName~GroupedCaseUsesSignedWeb4SqlAndAsk",
                "--results-directory", str(results), "--logger", "trx;LogFileName=" + report], cwd=root, check=True)
providers = ("MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS")
outcomes = ET.parse(results / report).findall(".//{*}UnitTestResult")
assert len(outcomes) == len(providers)
expected = {"signedSqlAndControlledAskExecutedGroupedCase", "callerVisibilityBeforeGroupingVerified",
            "anonymousRejectedBeforeMeteringOrDraft", "oneSettledNativeAttemptPerSignedRequest", "ownedUsageDatabaseAbsent"}
for provider in providers:
    test, = [row for row in outcomes if provider in row.attrib["testName"]]
    assert test.attrib["outcome"] == "Passed"
    receipt = json.loads((results / (provider + "-hosted-grouped-case-native.json")).read_text(encoding="utf-8-sig"))
    assert receipt["provider"] == provider and receipt["checks"] == 6
    assert receipt["ownedCleanupIds"] == receipt["successfulHolonWrites"] == 2
    assert receipt["nativeProviderVerified"] and receipt["exactCleanupVerified"]
    assert set(receipt["evidence"]) == expected and all(receipt["evidence"].values())
(results / "source-hosted-grouped-case.json").write_text(json.dumps(dict(
    source=source, nativeProviders=providers, nativePassed=3, hostedRequestsPerProvider=6, ownedFixturesAbsent=True,
    sharedDatabaseCalls=0, liveWeb6Inference=False), indent=2) + "\n", encoding="utf-8")
