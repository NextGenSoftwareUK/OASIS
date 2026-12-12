"""Deletes only the demo avatars this run recorded, through DELETE sandbox/session with each avatar's own token.

Safe after a part-way failure: it works from whatever acknowledgements exist, records each confirmed deletion, and can be
run again. Nothing is matched by prefix. It prints what is kept on purpose and what it could not confirm (left to the
sandbox's expiry sweep).
"""
import argparse
import importlib.util
import json
from pathlib import Path

SPEC = importlib.util.spec_from_file_location("flow", Path(__file__).with_name("Verify-HostedQuerySource.py"))
flow = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(flow)

from HostedRunLimits import RunLimits

STATES = {"routing-v3": "HostedHyperdriveRoutingV3Current"}
LABELS = ("foreign", "owner")


def cleanup(state, session, call):
    report = {"deleted": [], "alreadyDeleted": [], "unconfirmed": [], "retained": []}
    for label in LABELS:
        done = state / (label + ".deleted.json")
        if done.exists():
            report["alreadyDeleted"].append(json.loads(done.read_text())["avatarId"])
            continue
        if not (state / (label + ".acknowledged.json")).exists():
            # A creation that was sent but never acknowledged has no id here, so it cannot be targeted exactly.
            if (state / (label + ".intent.json")).exists():
                report["unconfirmed"].append({"label": label, "reason": "avatar creation was never acknowledged"})
            continue
        recorded = json.loads((state / (label + ".acknowledged.json")).read_text())["id"]
        try:
            identity, token = session(state, label, allow_create=False)
            if identity["id"] != recorded:
                raise RuntimeError("retained session belongs to a different avatar")
            result = call("sandbox/session", token, method="DELETE")["result"]
            if result["avatarId"] != recorded or result["avatarRemoved"] is not True or result["failures"]:
                raise RuntimeError("deletion was not acknowledged for exactly the recorded avatar")
        except Exception as error:  # report every label, then fail the run
            report["unconfirmed"].append({"label": label, "avatarId": recorded, "reason": str(error)})
            continue
        flow.write_new(done, json.dumps({"avatarId": recorded, "holonsRemoved": result["holonsRemoved"]}).encode())
        report["deleted"].append(recorded)
        report["retained"] = result["retained"]
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cohort", choices=sorted(STATES), required=True)
    options = parser.parse_args()
    state = flow.ROOT / "LocalState/COSMIC" / STATES[options.cohort]
    # Its own small budget, so a run stopped by the cap or a 429 can still be cleaned up.
    flow.LIMITS = RunLimits(state / "cleanup", maximum_calls=8)
    (state / "cleanup" / "run-limits.json").unlink(missing_ok=True)
    report = cleanup(state, flow.session, flow.call)
    print(json.dumps(report))
    if report["unconfirmed"]:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
