"""Qualify imported EF6 EDMX scalar mappings on real isolated providers."""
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
SUITES = {
    "scalar": ("EdmxScalarModelPreservesKeyOrderAndRejectsIncompatibleStoreSchema",
               "EdmxScalarModelRunsOnNativeStore", "edmxScalarCompositeRoundTrip"),
    "component": ("EdmxComponentModelRejectsIncompatibleShapeAtomically",
                  "EdmxComponentModelRunsOnNativeStore", "edmxNestedComponentNativeRoundTrip"),
}
assert len(sys.argv) <= 2
suite = sys.argv[1] if len(sys.argv) == 2 else "scalar"
SUITES["reference"] = (
    "EdmxFixedReferenceRejectsInvalidAssociationBeforeAdmission",
    "EdmxFixedReferenceUsesAuthorizedNativeReads",
    {"edmxFixedReferenceNativeLoad", "edmxFixedReferenceStoreAlias", "edmxFixedReferenceCallerIsolation", "edmxInverseForeignKeyNativeRoundTrip", "edmxRequiredForeignKeyEnforced"},
)
managed, native, evidence = SUITES[suite]
expected_evidence = evidence if suite == "reference" else {evidence}
expected_checks, expected_writes = (5, 2) if suite == "reference" else (1, 1)

assert os.environ.get("GITHUB_ACTIONS") == "true"
RESULTS.mkdir(parents=True, exist_ok=True)
os.environ["OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT"] = str(ROOT)
report_name = f"edmx-{suite}-native.trx"
subprocess.run(["dotnet", "test",
    "Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests", *BOUNDS,
    "--filter", f"FullyQualifiedName~{managed}|FullyQualifiedName~{native}",
    "--results-directory", str(RESULTS), "--logger", f"trx;LogFileName={report_name}"], cwd=ROOT, check=True)
counts = ET.parse(RESULTS / report_name).find(".//{*}Counters").attrib
assert counts["total"] == counts["passed"] == "4" and counts["failed"] == "0"
for provider in PROVIDERS:
    report = json.loads((RESULTS / f"{provider}-edmx-{suite}-native.json").read_text(encoding="utf-8-sig"))
    assert report["provider"] == provider and report["checks"] == expected_checks
    assert report["ownedCleanupIds"] == report["successfulHolonWrites"] == expected_writes
    assert report["nativeProviderVerified"] and report["exactCleanupVerified"]
    assert set(report["evidence"]) == expected_evidence and all(report["evidence"].values())
subprocess.run(["dotnet", "build", "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI", *BOUNDS], cwd=ROOT, check=True)
source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
assert source == os.environ["GITHUB_SHA"]
(RESULTS / f"source-edmx-{suite}.json").write_text(json.dumps({
    "source": source, "nativeProviders": PROVIDERS, "nativePassed": 3, "managedPassed": 1, "actualWeb4Compiled": True,
    "ownedFixturesAbsent": True, "sharedDatabaseCalls": 0, "deployed": False,
}) + chr(10), encoding="utf-8")
