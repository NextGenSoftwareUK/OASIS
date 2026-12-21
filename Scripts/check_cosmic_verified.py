#!/usr/bin/env python3
"""Fails if the COSMIC native CQL verified list repeats a provider, names an unknown one, or disagrees with the published count.

Add a provider to NATIVE_CQL_VERIFIED.txt (one name per line) only after its CI job is green, then update the two headlines.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
VERIFIED = "Docs/WIP/COSMIC ORM/NATIVE_CQL_VERIFIED.txt"
HEADLINES = (
    ("Docs/MASTER_ROADMAP.md", r"COSMIC native CQL \((\d+)/\d+\)"),
    ("Docs/MASTER_ROADMAP.md#track3", r"Native CQL CI-verified on (\d+)/\d+"),
    ("Docs/WIP/COSMIC ORM/PHASE2_PROVIDER_MATRIX.md", r"(?m)^(\d+)/\d+ provider projects have a green native CQL workflow"),
)


def read_names(text):
    return [line.strip() for line in text.splitlines() if line.strip() and not line.startswith("#")]


def problems(names, known, headlines):
    """names: verified list; known: provider names with a project; headlines: {document: published count or None}."""
    found, seen = [], {}
    for name in names:
        key = name.lower()
        if key in seen:
            found.append(f"listed twice: {name}" + (f" (also as {seen[key]})" if seen[key] != name else ""))
        seen.setdefault(key, name)
        if key not in known:
            found.append(f"no provider project for: {name}")
    for document, count in headlines.items():
        if count != len(seen):
            found.append(f"{document} says {count}, the list has {len(seen)} providers")
    return found


def main():
    names = read_names((ROOT / VERIFIED).read_text(encoding="utf-8"))
    known = {path.name.split(".Providers.")[1].lower()
             for path in ROOT.glob("Providers/*/NextGenSoftware.OASIS.API.Providers.*") if path.is_dir()}
    headlines = {}
    for document, pattern in HEADLINES:
        match = re.search(pattern, (ROOT / document.split("#")[0]).read_text(encoding="utf-8"))
        headlines[document] = int(match.group(1)) if match else None
    found = problems(names, known, headlines)
    for problem in found:
        print(problem)
    if not found:
        print(f"{len(names)} verified providers, no duplicates.")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
