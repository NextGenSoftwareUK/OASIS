"""Qualify aliased scalar and nested EDMX mappings in the same CI run."""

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
suites = {
    "scalar": ("EdmxScalarModelPreservesKeyOrderAndRejectsIncompatibleStoreSchema",
               "EdmxScalarModelRunsOnNativeStore", "edmxScalarCompositeRoundTrip"),
    "component": ("EdmxComponentModelRejectsIncompatibleShapeAtomically",
                  "EdmxComponentModelRunsOnNativeStore", "edmxNestedComponentNativeRoundTrip"),
}
providers = ("MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS")
filter_groups = "|".join("FullyQualifiedName~" + name for managed, native, _ in suites.values()
                         for name in (managed, native))
results.mkdir(parents=True, exist_ok=True)
report_name = "edmx-mapping-aliases-native.trx"
subprocess.run(["dotnet", "test", project, *limits, "--filter", filter_groups, "--results-directory", str(results),
                "--logger", "trx;LogFileName=" + report_name], check=True, cwd=root)
outcomes = ET.parse(results / report_name).findall(".//{*}UnitTestResult")
assert len(outcomes) == 8 and all(item.attrib["outcome"] == "Passed" for item in outcomes)
for suite, (managed, native, expected) in suites.items():
    managed_case, = [item for item in outcomes if managed in item.attrib["testName"]]
    assert managed_case.attrib["outcome"] == "Passed"
    for provider in providers:
        native_case, = [item for item in outcomes if native in item.attrib["testName"] and provider in item.attrib["testName"]]
        assert native_case.attrib["outcome"] == "Passed"
        receipt = json.loads((results / f"{provider}-edmx-{suite}-native.json").read_text(encoding="utf-8-sig"))
        assert receipt["provider"] == provider and receipt["checks"] == 1
        assert receipt["ownedCleanupIds"] == receipt["successfulHolonWrites"] == 1
        assert receipt["nativeProviderVerified"] and receipt["exactCleanupVerified"] and receipt["evidence"] == {expected: True}
subprocess.run(["dotnet", "build", "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI", *limits], check=True, cwd=root)
(results / "source-edmx-mapping-aliases.json").write_text(json.dumps(dict(
    source=source, nativeProviders=providers, nativePassed=6, managedPassed=2, actualWeb4Compiled=True,
    ownedFixturesAbsent=True, sharedDatabaseCalls=0), indent=2) + "\n", encoding="utf-8")
