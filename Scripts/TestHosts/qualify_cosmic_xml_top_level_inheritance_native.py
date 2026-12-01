#!/usr/bin/env python3
"""Verify the discriminator and joined strategies using top-level NHibernate extends."""
import json
import os
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path

root = Path(__file__).resolve().parents[2]
results = root / "TestResults" / "Neo4jCurrent"
report = "xml-top-level-inheritance.trx"
assert os.environ.get("GITHUB_ACTIONS") == "true"
results.mkdir(parents=True, exist_ok=True)
os.environ["OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT"] = str(root)
limits = ["-m:2", "-nr:false", "-p:UseSharedCompilation=false"]
web4 = "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI"
project = ("Providers/Storage/TestProjects/"
           "NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests")
tests = {"NativeNHibernateXmlModelsRoundtripThroughSharedOwners": "nhibernate-xml-native"}
managed = "XmlMappingsRejectUnsupportedDeclarationsAtomically"
subprocess.run(["dotnet", "build", web4, *limits], cwd=root, check=True)
filters = "|".join("FullyQualifiedName~" + name for name in (*tests, managed))
subprocess.run(["dotnet", "test", project, *limits, "--filter", filters, "--results-directory",
                str(results), "--logger", "trx;LogFileName=" + report], cwd=root, check=True)
providers = ("MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS")
trx = ET.parse(results / report)
outcomes = trx.findall(".//{*}UnitTestResult")
assert len(outcomes) == len(tests) * len(providers) + 1
assert sum(managed in item.attrib["testName"] for item in outcomes) == 1
assert all(item.attrib["outcome"] == "Passed" for item in outcomes)
receipts = {}
for test, suffix in tests.items():
    assert sum(test in item.attrib["testName"] for item in outcomes) == len(providers)
    for provider in providers:
        name = provider + "-" + suffix + ".json"
        evidence = json.loads((results / name).read_text(encoding="utf-8-sig"))
        assert evidence["provider"] == provider and evidence["nativeProviderVerified"]
        assert evidence["exactCleanupVerified"]
        receipts[name] = dict(nativeProviderVerified=True, exactCleanupVerified=True)
source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=root, text=True).strip()
assert source == os.environ["GITHUB_SHA"]
core = subprocess.check_output(["git", "rev-parse", "HEAD:OASIS Architecture/NextGenSoftware.OASIS.API.Core"],
                               cwd=root, text=True).strip()
payload = dict(source=source, core=core, nativePassed=len(outcomes) - 1, managedPassed=1, testReceipts=receipts,
               actualWeb4Compiled=True, sharedDatabaseCalls=0)
(results / "source-xml-top-level-inheritance.json").write_text(
    json.dumps(payload, indent=2) + "\n", encoding="utf-8")
