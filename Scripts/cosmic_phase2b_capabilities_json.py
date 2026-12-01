#!/usr/bin/env python3
"""Generate the certified CQL provider capability matrix served by GET /api/data/query-cql/capabilities.

Source of truth: the provider x feature table in Docs/WIP/COSMIC ORM/PHASE_2B_PROVIDER_FEATURE_MATRIX.md
(a cell is "native" only when a native CI journey verified it). Output: an embedded JSON resource in the
WEB4 API, so the API never claims a feature the matrix does not.
Usage: python3 Scripts/cosmic_phase2b_capabilities_json.py [--check]
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MATRIX = ROOT / "Docs" / "WIP" / "COSMIC ORM" / "PHASE_2B_PROVIDER_FEATURE_MATRIX.md"
OUTPUT = ROOT / "ONODE" / "NextGenSoftware.OASIS.API.ONODE.WebAPI" / "Services" / "Cql" / "CqlCertifiedCapabilities.json"

FEATURES = [
    "IdEqualityMembership", "TextEquality", "TextInequality", "LogicalOperators", "Contains",
    "StartsWithEndsWith", "TextMetadata", "WholeNumberMetadata", "BooleanMetadata", "Ordering", "NativePaging",
]
CELLS = {"✅": "native", "🚫": "refused", "—": "notStarted"}


def build() -> str:
    text = MATRIX.read_text(encoding="utf-8")
    rows = []
    header_seen = False
    for line in text.splitlines():
        if line.startswith("| Provider |"):
            header_seen = True
            continue
        if not header_seen or not line.startswith("| ") or line.startswith("|---"):
            if header_seen and rows and not line.startswith("|"):
                break
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) != 14:
            raise SystemExit(f"Matrix row has {len(cells)} cells, expected 14: {line}")
        provider, marks, done, evidence = cells[0], cells[1:12], cells[12], cells[13]
        states = []
        for mark in marks:
            if mark not in CELLS:
                raise SystemExit(f"Unknown matrix cell '{mark}' in row {provider}")
            states.append(CELLS[mark])
        native = sum(1 for state in states if state == "native")
        if done != f"{native}/11":
            raise SystemExit(f"Row {provider}: Done column {done} disagrees with {native}/11 native cells")
        runs = re.findall(r"actions/runs/(\d+)", evidence)
        rows.append({
            "provider": provider,
            "features": dict(zip(FEATURES, states)),
            "nativeCount": native,
            "featureCount": len(FEATURES),
            "evidenceRuns": runs,
            "evidence": re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", evidence),
        })
    if not rows:
        raise SystemExit("No provider rows found in the phase 2b matrix.")
    document = {
        "source": "Docs/WIP/COSMIC ORM/PHASE_2B_PROVIDER_FEATURE_MATRIX.md",
        "featureOrder": FEATURES,
        "states": {"native": "verified natively in CI", "refused": "refused with a CQL error by design or until proven",
                   "notStarted": "not yet attempted"},
        "providers": rows,
    }
    return json.dumps(document, indent=2, ensure_ascii=False) + "\n"


def main() -> int:
    generated = build()
    if "--check" in sys.argv:
        # Line endings follow the checkout's core.autocrlf; compare content only.
        current = OUTPUT.read_text(encoding="utf-8").replace("\r\n", "\n") if OUTPUT.exists() else ""
        if current != generated:
            print(f"{OUTPUT.relative_to(ROOT)} is stale; run python3 Scripts/cosmic_phase2b_capabilities_json.py")
            return 1
        print("Certified CQL capability JSON matches the phase 2b matrix.")
        return 0
    OUTPUT.write_text(generated, encoding="utf-8", newline="\n")
    print(f"Wrote {OUTPUT.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
