"""Compile campaign relays into a separate mod from a trusted QuakeC tree."""
import argparse
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile


def verify(data, *, playable=False):
    if len(data) < 60 or struct.unpack_from("<i", data)[0] != 6:
        raise ValueError("Expected a standard version 6 progs.dat")
    offset, count, strings, size = struct.unpack_from("<4i", data, 32)
    if min(offset, count, strings, size) < 0 or offset + 36*count > len(data) or strings + size > len(data):
        raise ValueError("Invalid function or string table")
    names = {}
    for i in range(count):
        statement, parm_start, locals_count, name = struct.unpack_from("<iii4xi", data, offset + i*36)
        if not 0 <= name < size:
            raise ValueError("Invalid function name offset")
        start = strings + name
        symbol = data[start:data.index(b"\0", start, strings+size)]
        # OQUAKE's pr_ext.c remaps named #0 functions only without local storage.
        if symbol == b"ex_OQuake_CheckDoorAccess" and (parm_start or locals_count):
            raise ValueError("Door builtin cannot be remapped by OQUAKE")
        names[symbol] = statement
    for entry in (b"oasis_silver_gate", b"oasis_gold_gate", b"oasis_echo_use"):
        if names.get(entry, 0) <= 0:
            raise ValueError("Missing relay function " + entry.decode())
    if names.get(b"ex_OQuake_CheckDoorAccess") != 0:
        raise ValueError("Missing named OQuake door builtin")
    if playable:
        # The minimal compiler fixture contains the relay symbols too. It cannot
        # spawn a player, a button, a door or the end of the corridor.
        code, statements = struct.unpack_from("<ii", data, 8)
        if code < 60 or statements <= 0 or code + statements*8 > len(data):
            raise ValueError("Invalid statement table")
        for entry in (b"worldspawn", b"PutClientInServer", b"info_player_start",
                      b"func_button", b"func_door", b"trigger_once", b"SUB_UseTargets",
                      b"oasis_silver_gate", b"oasis_gold_gate", b"oasis_echo_use"):
            if not 0 < names.get(entry, 0) < statements:
                raise ValueError("Missing playable level function " + entry.decode())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path)
    parser.add_argument("compiler", type=Path)
    parser.add_argument("mod", type=Path)
    args = parser.parse_args()
    destination = args.mod / "progs.dat"
    if destination.exists():
        parser.error("Refusing to overwrite existing progs.dat")
    source = args.manifest.resolve()
    lines = source.read_bytes().splitlines()
    if not lines or not lines[0].strip().lower().endswith(b"progs.dat"):
        parser.error("Expected a progs.src with an output path on the first line")
    relay = Path(__file__).with_name("oquake_echo_gate.qc")
    with tempfile.TemporaryDirectory() as tmp:
        work = Path(tmp) / "qc"
        shutil.copytree(source.parent, work)
        shutil.copyfile(relay, work / relay.name)
        output = Path(tmp) / "progs.dat"
        body = b"\n".join(lines[1:])
        if relay.name.encode() not in [line.strip() for line in lines[1:]]:
            body += b"\n" + relay.name.encode()
        (work / "progs.src").write_bytes(b"../progs.dat\n" + body + b"\n")
        subprocess.run([str(args.compiler.resolve())], cwd=work, check=True)
        data = output.read_bytes()
        verify(data)
        args.mod.mkdir(parents=True, exist_ok=True)
        with destination.open("xb") as dest:
            dest.write(data)


if __name__ == "__main__":
    main()
