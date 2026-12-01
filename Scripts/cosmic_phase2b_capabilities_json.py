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

# Matrix labels that are not their provider project's name (NextGenSoftware.OASIS.API.Providers.<Name>OASIS).
PROJECT_ALIASES = {
    "SQL Server": "SQLServerDB", "Azure Cosmos DB": "AzureCosmosDB", "PlanetScale (MySQL family)": "PlanetScale",
    "Fly Managed Postgres": "FlyIO", "Nile (local Nile engine)": "Nile", "pgvector": "PgVector",
    "Oracle Database (Free 23ai)": "OracleDB", "PouchDB (CouchDB 3.5 server)": "PouchDB",
    "Litestream (local SQLite)": "Litestream", "DynamoDB (DynamoDB Local)": "DynamoDB",
}
OUTBOX = re.compile(r"\bI(Bound)?HolonReplicationOutboxSource\b")
# Route planning (HolonReplicationRoutes.PlanAsync) also needs the outbox to expose a destination catalogue.
CATALOGUE = re.compile(r"\bIHolonReplicationDestinationCatalogue\b")


def project_dir(label: str):
    name = PROJECT_ALIASES.get(label, re.sub(r"[^A-Za-z0-9]", "", label))
    matches = [p for p in (ROOT / "Providers").glob(f"*/NextGenSoftware.OASIS.API.Providers.{name}OASIS") if p.is_dir()]
    if len(matches) != 1:
        raise SystemExit(f"Matrix provider '{label}' does not resolve to exactly one provider project ({name}OASIS).")
    return matches[0]


def implements_outbox(directory, seen=None) -> bool:
    """Source presence of a native replication outbox in the project or a provider project it references."""
    seen = seen or set()
    if directory in seen:
        return False
    seen.add(directory)
    sources = [path.read_text(encoding="utf-8", errors="ignore") for path in directory.glob("*.cs")]
    if any(OUTBOX.search(text) for text in sources) and any(CATALOGUE.search(text) for text in sources):
        return True
    for project in directory.glob("*.csproj"):
        for reference in re.findall(r'ProjectReference Include="([^"]*Providers\.[A-Za-z0-9]+OASIS[^"]*\.csproj)"', project.read_text(encoding="utf-8")):
            target = (directory / reference.replace("\\", "/")).resolve().parent
            # Only a provider that inherits from a class of the referenced provider project gets its outbox
            # (e.g. Neon/Fly from PostgreSQL); merely referencing a project (Litestream -> SQLite) does not.
            declared = {name for path in target.glob("*.cs")
                        for name in re.findall(r"\bclass\s+(\w+)", path.read_text(encoding="utf-8", errors="ignore"))}
            inherits = any(re.search(r"\bclass\s+\w+\s*:\s*(?:[\w.]+\.)?(" + "|".join(map(re.escape, declared)) + r")\b", text)
                           for text in sources) if declared else False
            if target.is_dir() and inherits and implements_outbox(target, seen):
                return True
    return False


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
        # Recommendation 2: the CQL tier is derived from verified cells only, never declared.
        tier = "gold" if native == len(FEATURES) and runs else "silver" if native >= 6 and runs else "bronze"
        rows.append({
            "provider": provider,
            "features": dict(zip(FEATURES, states)),
            "nativeCount": native,
            "featureCount": len(FEATURES),
            "cqlTier": tier,
            # Recommendation 3: atomic native save, plus outbox replication when the provider exposes a native outbox.
            "writeConsistency": ["atomic", "replicated"] if implements_outbox(project_dir(provider)) else ["atomic"],
            "evidenceRuns": runs,
            "evidence": re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", evidence),
        })
    if not rows:
        raise SystemExit("No provider rows found in the phase 2b matrix.")
    document = {
        "source": "Docs/WIP/COSMIC ORM/PHASE_2B_PROVIDER_FEATURE_MATRIX.md",
        "featureOrder": FEATURES,
        "tiers": {"gold": "all 11 features native, verified in CI", "silver": "at least 6 features native, verified in CI",
                  "bronze": "identity reads only, or fewer than 6 native features",
                  "scope": "CQL only; storage-suite and replication certification are tracked separately"},
        "writeConsistency": {"atomic": "committed in one native transaction when the save returns",
                             "replicated": "routed replication can be planned from this provider (outbox source plus destination catalogue); targets receive writes later through its durable outbox"},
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
