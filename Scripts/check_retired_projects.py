"""Fails when a retired project is listed in a solution file again (deep audit DRIFT-8)."""
import pathlib
import sys

RETIRED = ("NextGenSoftware.OASIS.STAR.WebUI",)
root = pathlib.Path(__file__).resolve().parent.parent
found = [f"{solution.name}: {name}" for solution in root.glob("*.sln*")
         for name in RETIRED if name in solution.read_text(encoding="utf-8-sig", errors="replace")]
print("\n".join(found) or "No retired project is listed in a solution.")
sys.exit(1 if found else 0)
