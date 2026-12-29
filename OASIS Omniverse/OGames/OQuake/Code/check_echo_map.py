"""Validate Echo button -> relay -> door chains in a compiled Quake BSP29."""
import argparse
import math
from pathlib import Path
import re
import struct

from build_echo_gates import verify


def entities(data):
    header = 4 + 15 * 8
    if len(data) < header:
        raise ValueError("Truncated BSP header")
    version, start, size = struct.unpack_from("<iii", data)
    if version != 29 or start < header or size <= 0 or start + size > len(data):
        raise ValueError("Expected BSP29 with a valid entity lump")
    text = data[start:start + size].rstrip(b"\0").decode("latin1")
    if "\0" in text:
        raise ValueError("Embedded terminator in entity lump")
    tokens = re.compile(r'\s+|//[^\n]*|[{}]|"[^"]*"')
    pos = 0
    item = key = None
    while pos < len(text):
        match = tokens.match(text, pos)
        if not match:
            raise ValueError("Malformed entity text")
        pos = match.end()
        word = match.group()
        if word.isspace() or word.startswith("//"):
            continue
        if word == "{" and item is None:
            item = {}
        elif word == "}" and item is not None and key is None:
            yield item
            item = None
        elif item is not None and word.startswith('"'):
            if key is None:
                key = word[1:-1].rstrip(" ")
                if key in item:
                    raise ValueError("Duplicate entity property " + key)
            else:
                item[key] = word[1:-1]
                key = None
        else:
            raise ValueError("Unexpected entity token")
    if item is not None:
        raise ValueError("Unfinished entity")


def check(data, required=("silver", "gold")):
    rows = list(entities(data))
    if not rows or rows[0].get("classname") != "worldspawn":
        raise ValueError("Missing worldspawn")
    found = set()
    for index, relay in enumerate(rows):
        if relay.get("classname") not in ("oasis_silver_gate", "oasis_gold_gate"):
            continue
        metal = relay["classname"].split("_")[1]
        found.add(metal)

        def require(condition, reason):
            if not condition:
                raise ValueError(f"Entity {index} ({metal} relay): {reason}")

        name, target = relay.get("targetname"), relay.get("target")
        require(name and target and name != target, "use distinct relay and door names")
        for link in (name, target):
            require(sum(e.get("targetname") == link for e in rows) == 1,
                    f"expected one destination named {link}")
            require(not any(e.get("killtarget") == link for e in rows), "chain can be removed")
        door = next(e for e in rows if e.get("targetname") == target)
        require(door.get("classname") == "func_door", "target must be a func_door")
        require(all(e is relay or e.get("target") != target for e in rows), "door has another trigger")
        require(float(door.get("wait", "0")) == -1, "door must stay open (wait -1)")
        require(not int(door.get("spawnflags", "0")) & (1 | 8 | 16 | 32),
                "remove start-open, key and toggle flags")
        require(float(door.get("health", "0")) == 0, "door must not open from damage")
        buttons = [e for e in rows if e.get("target") == name]
        require(buttons, "missing button")
        for button in buttons:
            wait = float(button.get("wait", "0"))
            require(button.get("classname") == "func_button" and math.isfinite(wait) and wait >= 0,
                    "use a repeatable func_button")
        for entity in [relay, door, *buttons]:
            require(not int(entity.get("spawnflags", "0")) & 1792, "chain excluded on a skill level")
            require(not entity.get("killtarget"), "remove killtarget from the chain")
    missing = set(required) - found
    if missing:
        raise ValueError("Missing Echo relay: " + ", ".join(sorted(missing)))
    return sorted(found)


def check_mod(mod):
    """Check installed loose files together, without launching or using an account."""
    program = mod / "progs.dat"
    level = mod / "maps" / "echo_walk.bsp"
    for path in (program, level):
        if not path.is_file():
            raise ValueError(f"Missing required file {path}")
    verify(program.read_bytes(), playable=True)
    return check(level.read_bytes())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("level", nargs="?", type=Path)
    source.add_argument("--mod", type=Path, help="Check Echo Walk with the installed progs.dat")
    parser.add_argument("--require", choices=("silver", "gold", "both"), default="both")
    args = parser.parse_args()
    try:
        if args.mod:
            if args.require != "both":
                parser.error("Echo Walk needs both keys")
            metals = check_mod(args.mod)
        else:
            metals = check(args.level.read_bytes(), ("silver", "gold") if args.require == "both" else (args.require,))
    except (OSError, ValueError) as error:
        parser.error(str(error))
    print("Checked Echo wiring:", ", ".join(metals))
