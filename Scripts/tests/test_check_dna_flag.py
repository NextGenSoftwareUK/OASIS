"""The yes/no key check follows the same rule as SharedStoreSealer.IsUsableKey."""
import base64
import importlib.util
import pathlib
import unittest

PATH = pathlib.Path(__file__).resolve().parents[1] / "Railway" / "check_dna_flag.py"
SPEC = importlib.util.spec_from_file_location("check_dna_flag", PATH)
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


class UsableKey(unittest.TestCase):
    def test_accepts_32_varied_bytes_in_either_form(self):
        self.assertTrue(MODULE.usable_key(base64.b64encode(bytes(range(32))).decode()))
        self.assertTrue(MODULE.usable_key(" " + bytes(range(32)).hex() + " "))

    def test_refuses_weak_or_missing_keys(self):
        for value in (None, "", 7, "<missing>", "a passphrase that is long enough to look like a key",
                      base64.b64encode(bytes(32)).decode(), base64.b64encode(bytes(range(31))).decode()):
            self.assertFalse(MODULE.usable_key(value))

    def test_never_returns_a_text_setting(self):
        self.assertEqual("<not a scalar>", MODULE.lookup({"A": {"B": "text"}}, "a.b"))
        self.assertEqual("<missing>", MODULE.lookup({"A": {}}, "a.b"))
        self.assertTrue(MODULE.lookup({"A": {"B": True}}, "a.b"))


if __name__ == "__main__":
    unittest.main()
