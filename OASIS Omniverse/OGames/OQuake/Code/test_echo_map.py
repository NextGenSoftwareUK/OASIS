"""Synthetic entity lumps only. These are not playable levels."""
import struct
import unittest
import tempfile
from pathlib import Path

from check_echo_map import check, check_mod


def fixture(change=None):
    rows = [dict(classname="worldspawn")]
    for key in ("silver", "gold"):
        rows.extend([
            dict(classname="func_button", target=key),
            dict(classname="oasis_" + key + "_gate", targetname=key, target=key + "_door"),
            dict(classname="func_door", targetname=key + "_door", wait="-1"),
        ])
    if change:
        change(rows)
    lump = "".join("{\n" + "".join(f'"{k}" "{v}"\n' for k, v in row.items()) +
                   "}\n" for row in rows).encode() + b"\0"
    return struct.pack("<iii", 29, 124, len(lump)) + bytes(112) + lump


class EchoMapTests(unittest.TestCase):
    def test_installed_files(self):
        symbols = ["ex_OQuake_CheckDoorAccess", "oasis_silver_gate", "oasis_gold_gate",
                   "oasis_echo_use", "worldspawn", "PutClientInServer", "info_player_start",
                   "func_button", "func_door", "trigger_once", "SUB_UseTargets"]
        functions, strings = bytearray(), bytearray()
        for index, symbol in enumerate(symbols):
            functions.extend(struct.pack("<i12xi16x", index, len(strings)))
            strings.extend(symbol.encode() + b"\0")
        header = bytearray(60)
        code = bytes(8*len(symbols))
        struct.pack_into("<4i", header, 0, 6, 0, 60, len(symbols))
        struct.pack_into("<4i", header, 32, 60+len(code), len(symbols),
                         60+len(code)+len(functions), len(strings))
        stub = header + code + functions + strings
        with tempfile.TemporaryDirectory() as folder:
            mod = Path(folder)
            (mod/"maps").mkdir()
            (mod/"maps"/"echo_walk.bsp").write_bytes(fixture())
            with self.assertRaisesRegex(ValueError, "progs.dat"):
                check_mod(mod)
            program = mod/"progs.dat"
            program.write_bytes(stub)
            self.assertEqual(check_mod(mod), ["gold", "silver"])
            for symbol in symbols:
                program.write_bytes(stub.replace(symbol.encode(), b"x"*len(symbol)))
                with self.subTest(symbol=symbol), self.assertRaises(ValueError):
                    check_mod(mod)

    def test_both_and_split(self):
        self.assertEqual(check(fixture()), ["gold", "silver"])
        single = fixture(lambda rows: rows.__delitem__(slice(4, None)))
        self.assertEqual(check(single, ("silver",)), ["silver"])
        with self.assertRaisesRegex(ValueError, "Missing Echo"):
            check(single)

    def test_broken_chains(self):
        for index, fields in [
            (1, dict(wait="-1")), (1, dict(target="absent")), (2, dict(target="silver")),
            (2, dict(spawnflags="256")), (3, dict(classname="trigger_once")),
            (3, dict(wait="5")), (3, dict(spawnflags="16")), (3, dict(health="1")),
            (6, dict(targetname="silver_door")), (4, dict(killtarget="silver")),
        ]:
            with self.subTest(index=index, fields=fields), self.assertRaises(ValueError):
                check(fixture(lambda rows: rows[index].update(fields)))
        with self.assertRaisesRegex(ValueError, "another trigger"):
            check(fixture(lambda rows: rows.append(dict(classname="trigger_once", target="silver_door"))))

    def test_truncation(self):
        for length in (0, 123, -1):
            with self.assertRaises(ValueError):
                check(fixture()[:length])


if __name__ == "__main__":
    unittest.main()
