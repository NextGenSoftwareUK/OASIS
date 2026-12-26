"""Synthetic entity lumps only. These are not playable levels."""
import struct
import unittest

from check_echo_map import check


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
