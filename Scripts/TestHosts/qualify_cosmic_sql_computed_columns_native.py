"""Qualify the backend SQL-to-native computed projection on isolated CI stores."""
import json
import os
import subprocess
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
RESULTS = ROOT / "TestResults" / "Neo4jCurrent"
BOUNDS = ["-m:2", "-nr:false", "-p:UseSharedCompilation=false"]
PROVIDERS = ["MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS"]
EVIDENCE = {"multiBranchAndPathValuedCase", "nestedTypedCoalesce", "callerVisibilityPreserved", "mismatchedDomainsRefused", "computedCaseExplicitCollation", "computedCaseOrdinalIgnoreCaseLike", "computedCaseDistinguishesOrdinalAndIgnoreCase", "computedNotILikeExcludesNull", "computedNotILikeExcludesMissing"}

assert os.environ.get("GITHUB_ACTIONS") == "true"
RESULTS.mkdir(parents=True, exist_ok=True)
os.environ["OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT"] = str(ROOT)
report_name = "sql-computed-columns-native.trx"
subprocess.run(["dotnet", "test",
    "Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests", *BOUNDS,
    "--filter", "FullyQualifiedName~NativeSqlComputedColumnsPreserveScopeAndTypedResults",
    "--results-directory", str(RESULTS), "--logger", f"trx;LogFileName={report_name}"], cwd=ROOT, check=True)
counts = ET.parse(RESULTS / report_name).find(".//{*}Counters").attrib
assert counts["total"] == counts["passed"] == "3" and counts["failed"] == "0"
for provider in PROVIDERS:
    report = json.loads((RESULTS / f"{provider}-sql-computed-columns-native.json").read_text(encoding="utf-8-sig"))
    assert report["provider"] == provider and report["checks"] == 4
    assert report["ownedCleanupIds"] == report["successfulHolonWrites"] == 4
    assert report["nativeProviderVerified"] and report["exactCleanupVerified"]
    assert set(report["evidence"]) == EVIDENCE and all(report["evidence"].values())
subprocess.run(["dotnet", "build", "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI", *BOUNDS], cwd=ROOT, check=True)
subprocess.run(["dotnet", "test",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests", *BOUNDS,
    "--filter", "FullyQualifiedName~NamedLikeCollationsMatchNativeWireOperations",
    "--results-directory", str(RESULTS), "--logger", "trx;LogFileName=explicit-collation-wire.trx"], cwd=ROOT, check=True)
wire = ET.parse(RESULTS / "explicit-collation-wire.trx").find(".//{*}Counters").attrib
assert wire["total"] == wire["passed"] == "1"
source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
assert source == (os.environ.get("OASIS_QUALIFICATION_SOURCE") or os.environ["GITHUB_SHA"])
core_path = "OASIS Architecture/NextGenSoftware.OASIS.API.Core"
core = subprocess.check_output(["git", "-C", core_path, "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
pinned_core = subprocess.check_output(["git", "rev-parse", f"{source}:{core_path}"], cwd=ROOT, text=True).strip()
assert core == pinned_core
(RESULTS / "source-sql-computed-columns.json").write_text(json.dumps({
    "source": source, "core": core, "nativeProviders": PROVIDERS, "nativePassed": 3, "actualWeb4Compiled": True, "wirePassed": 1,
    "ownedFixturesAbsent": True, "sharedDatabaseCalls": 0, "deployed": False,
}) + chr(10), encoding="utf-8")
