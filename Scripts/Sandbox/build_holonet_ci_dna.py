"""Print a WEB4 OASIS_DNA_JSON for the HoloNET sandbox CI run, from the default DNA.

Everything in it is disposable: a local MongoDB, a local SQLite file and a secret made up here.

Usage: python Scripts/Sandbox/build_holonet_ci_dna.py mongodb://127.0.0.1:27017/?replicaSet=holonet
"""
import json
import sys
from pathlib import Path

from build_sandbox_dna import build

PROVIDERS = "MongoDBOASIS, SQLLiteDBOASIS"
DEFAULT = Path(__file__).resolve().parents[2] / "OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json"


def build_ci(default_dna: dict, mongo: str) -> dict:
    holo = {**default_dna["OASIS"]["StorageProviders"]["HoloOASIS"], "LocalNodeURI": "ws://127.0.0.1:65464",
            "UseLocalNode": True, "UseHoloNetwork": False, "HoloNETORMUseReflection": True}
    dna = build(default_dna)
    oasis = dna["OASIS"]
    # Session-bound tokens (every signed-in call) need HyperDrive V2.
    oasis["HyperDriveMode"] = "OASISHyperDrive2"
    hyperdrive = oasis["OASISHyperDriveConfig"]
    hyperdrive["AutoReplicationEnabled"] = hyperdrive["AutoLoadBalancingEnabled"] = False
    for key in ("EnabledProviders", "AutoFailoverProviders", "AutoReplicationProviders", "LoadBalancingProviders"):
        hyperdrive[key] = PROVIDERS.split(", ")
    # Every visitor, the test and the health checks come from one address here.
    oasis["Security"]["RateLimiting"]["Enabled"] = False
    oasis["OASISAPIURL"] = "http://127.0.0.1:8080"
    storage = oasis["StorageProviders"]
    storage["MongoDBOASIS"]["ConnectionString"] = mongo
    storage["Neo4jOASIS"] = None
    storage["HoloOASIS"] = holo
    storage["AutoReplicationEnabled"] = storage["AutoLoadBalanceEnabled"] = False
    for key in [k for k in storage if k.startswith("AutoFailOverProviders")] + ["AutoReplicationProviders", "AutoLoadBalanceProviders"]:
        storage[key] = PROVIDERS
    storage["AutoFailOverLocalProviders"] = PROVIDERS
    oasis["Sandbox"].update(Enabled=True, Providers=PROVIDERS, MaximumSessionsPerAddressPerHour=200,
                            Sidecars={"OnDemand": True, "IdleMinutes": 2, "AlwaysOn": ""})
    return dna


if __name__ == "__main__":
    print(json.dumps(build_ci(json.loads(DEFAULT.read_text(encoding="utf-8-sig")), sys.argv[1])))
