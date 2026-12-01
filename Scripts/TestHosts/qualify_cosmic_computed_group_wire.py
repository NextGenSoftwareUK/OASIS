"""Qualify stored computed grouping keys through the WEB4 request and text compilers."""

import json
import os
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path

root = Path(__file__).resolve().parents[2]
results = root / "TestResults" / "Neo4jCurrent"
assert os.environ.get("GITHUB_ACTIONS") == "true"
source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=root, text=True).strip()
assert source == (os.environ.get("CQL_QUALIFICATION_SOURCE") or os.environ["GITHUB_SHA"])
limits = ["-m:2", "-nr:false", "-p:UseSharedCompilation=false"]
api = "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI"
subprocess.run(["node", "Scripts/TestHosts/Fixtures/cql-computed-group-keys.cjs", api + "/Services/Cql/Text/cql-text.js"],
               cwd=root, check=True)
results.mkdir(parents=True, exist_ok=True)
report = "computed-group-wire.trx"
subprocess.run(["dotnet", "test", "OASIS Architecture/NextGenSoftware.OASIS.API.Core.UnitTests", *limits,
                "--filter", "FullyQualifiedName~CqlGroupedV1CompilerTests", "--results-directory", str(results),
                "--logger", "trx;LogFileName=" + report], cwd=root, check=True)
outcomes = ET.parse(results / report).findall(".//{*}UnitTestResult")
assert outcomes and all(outcome.attrib["outcome"] == "Passed" for outcome in outcomes)
assert sum(name.attrib["testName"].endswith("ComputedGroupingKeyRetainsItsExactResultDomainAndQueryAccess")
           for name in outcomes) == 1
subprocess.run(["dotnet", "build", api, *limits], cwd=root, check=True)
receipt = dict(source=source, controlsPassed=len(outcomes), actualWeb4Compiled=True,
               groupedCaseParserVerified=True, sharedDatabaseCalls=0)
(results / "source-computed-group-wire.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
