"""OASIS_DNA for the isolated X10 run: the sandbox DNA built from the default template, on loopback containers.

    python Scripts/Sandbox/build_isolated_x10_dna.py <output OASIS_DNA.json> <sqlite file>

NEO4J_PASSWORD is the throwaway container's password.
"""
import json
import os
import sys
from pathlib import Path

from build_sandbox_dna import build

ROOT = Path(__file__).resolve().parents[2]


def isolated(default_dna, sqlite, neo4j_password):
    dna = build(default_dna)
    oasis = dna["OASIS"]
    oasis["HyperDriveMode"] = "OASISHyperDrive2"
    oasis["OASISAPIURL"] = "http://127.0.0.1:5080"
    storage = oasis["StorageProviders"]
    storage["MongoDBOASIS"]["ConnectionString"] = "mongodb://127.0.0.1:27017/?replicaSet=x10"
    storage["SQLLiteDBOASIS"] = {"ConnectionString": "Data Source=" + sqlite}
    storage["Neo4jOASIS"] = {"Username": "neo4j", "Password": neo4j_password, "ConnectionString": "bolt://127.0.0.1:7687"}
    oasis["Sandbox"]["Enabled"] = True
    return dna


if __name__ == "__main__":
    default = json.loads((ROOT / "OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json").read_text(encoding="utf-8-sig"))
    Path(sys.argv[1]).write_text(json.dumps(isolated(default, sys.argv[2], os.environ["NEO4J_PASSWORD"])), encoding="utf-8")
