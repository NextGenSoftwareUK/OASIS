"""Check the actual native game ABI on a runner matching the target platform."""
import argparse
import ctypes
from pathlib import Path
import re


def exports(path):
    lines = path.read_text(encoding="ascii").splitlines()
    names = [line.strip() for line in lines[lines.index("EXPORTS") + 1:] if line.strip()]
    if len(set(names)) != len(names) or any(
        not re.fullmatch(r"(ogengine_|star_sync_)[A-Za-z0-9_]+", name) for name in names
    ):
        raise ValueError(f"Invalid or duplicate exports in {path}")
    return set(names)


def check(binary, definition):
    required = exports(definition)
    shared = {"ogengine_world_turn", "ogengine_rescue_cup_hud", "ogengine_rescue_cup_clan"}
    if not shared <= required:
        raise ValueError(f"Missing competition declarations: {sorted(shared - required)}")
    library = ctypes.CDLL(str(binary.resolve(strict=True)))
    missing = sorted(name for name in required if not hasattr(library, name))
    if missing:
        raise ValueError(f"{binary} missing native exports: {missing}")
    print(f"{binary.name}: verified {len(required)} native exports")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("binary", type=Path)
    parser.add_argument("definition", type=Path)
    args = parser.parse_args()
    check(args.binary, args.definition)
