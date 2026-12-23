"""python -m unittest test_rotate_chain_keys (run from Scripts/Security). Uses only published test keys.

Railway is replaced by an in-memory variable store at the calls that leave the PC; the DNA text handling, key
derivation and Windows data protection are the real ones.
"""
import contextlib
import io
import json
import sys
import tempfile
import unittest
from unittest import mock

import chain_addresses as addresses
import check_chain_keys as check
import rotate_chain_keys as rotate
import rotate_dna_secret as dna

HARDHAT_KEY = "0xac0974bec39a17e36ba4a6b4d238ff944bacb478cbed5efcae784d7bf4f2ff80"
HARDHAT_ADDRESS = "0xf39Fd6e51aad88F6F4ce6aB8827279cffFb92266"
EOS_DEV_KEY = "5KQwrPbwdL6PhXujxW37FSSQZ1JiwsST4cqQzDeyXtP79zkvFD3"
EOS_DEV_PUBLIC = "EOS6MRyAjQq8ud7hVNYcfnVPJqcVpscN5So8BhtHuGYqET5GDW5CV"


class Addresses(unittest.TestCase):
    def test_published_vectors(self):
        self.assertEqual("c5d2460186f7233c927e7db2dcc703c0e500b653ca82273b7bfad8045d85a470",
                         addresses.keccak256(b"").hex())
        self.assertEqual("8eb208f7e05d987a9b044a8e98c6b087f15a0bfc", addresses.ripemd160(b"abc").hex())
        self.assertEqual("0x7E5F4552091A69125d5DfCb7b8C2659029395Bdf", addresses.evm_address("0" * 63 + "1"))
        self.assertEqual(HARDHAT_ADDRESS, addresses.evm_address(HARDHAT_KEY))
        self.assertEqual(EOS_DEV_PUBLIC, addresses.eosio_public_key(EOS_DEV_KEY))

    def test_published_keys_are_named_and_new_ones_are_not(self):
        self.assertIn("Hardhat", addresses.well_known(HARDHAT_ADDRESS))
        self.assertIsNone(addresses.well_known(addresses.evm_address(rotate.evm_key())))
        self.assertTrue(addresses.eosio_public_key(rotate.eosio_wif()).startswith("EOS"))

    def test_a_bad_key_is_refused_without_repeating_it(self):
        for function, value in ((addresses.evm_address, "not-hex-secret"), (addresses.eosio_public_key, "0secret")):
            with self.assertRaises(ValueError) as caught:
                function(value)
            self.assertNotIn("secret", str(caught.exception))


class Checks(unittest.TestCase):
    def node(self, balance=0, sent=0, owner="0" * 40):
        def call(url, method, params):
            if method == "eth_getCode":
                return "0x60"
            if method == "eth_call":
                if params[0]["data"].startswith("0x8da5cb5b"):
                    return "0x" + owner.rjust(64, "0")
                raise ValueError("no such function")
            return {"eth_chainId": "0x1", "eth_getBalance": hex(balance), "eth_getTransactionCount": hex(sent)}[method]
        return call

    def check(self, call, explore=lambda base, address: ([], True), contracts=()):
        return check.check_network("u", HARDHAT_ADDRESS, contracts, call, explore)

    def test_empty_is_clear_and_anything_held_is_not(self):
        self.assertEqual(check.CLEAR, self.check(self.node())[0])
        self.assertEqual(check.CLEAR, self.check(self.node(sent=3))[0])
        self.assertEqual(check.HOLDS, self.check(self.node(balance=1))[0])
        self.assertEqual(check.HOLDS, self.check(self.node(), lambda b, a: (["token or NFT x"], True))[0])
        owned = self.check(self.node(owner=HARDHAT_ADDRESS[2:]), contracts=["0x" + "1" * 40])
        self.assertEqual(check.HOLDS, owned[0])

    def test_a_check_that_could_not_run_is_unknown_never_clear(self):
        def down(*_):
            raise OSError()
        self.assertEqual(check.UNKNOWN, self.check(down)[0])
        verdict, lines = self.check(self.node(), down)
        self.assertEqual(check.UNKNOWN, verdict)
        self.assertIn("/address/" + HARDHAT_ADDRESS, lines[0])
        self.assertEqual(check.UNKNOWN, self.check(self.node(), lambda b, a: ([], False))[0])
        self.assertEqual(check.UNKNOWN, check.check_eosio(EOS_DEV_PUBLIC, {"x": "u"}, down)[0][1])

    def test_only_the_host_of_an_endpoint_is_shown(self):
        self.assertEqual("node.example", check.host("https://node.example/v3/an-api-key"))


@unittest.skipUnless(sys.platform == "win32", "the way back uses Windows data protection, so rotation runs on Windows")
class Rotation(unittest.TestCase):
    def setUp(self):
        providers = {"EthereumOASIS": {"ChainPrivateKey": HARDHAT_KEY}, "Other": {"Same": HARDHAT_KEY}}
        text = json.dumps({"OASIS": {"StorageProviders": providers}}, indent=2)
        self.store = {"a": {"OASIS_DNA_JSON": text}, "b": {"OASIS_DNA_JSON": text}}
        self.writes = []
        self.verdict = check.CLEAR
        for target, name, value in (
                (dna, "services", lambda: [{"id": "a", "name": "A"}, {"id": "b", "name": "B"}]),
                (dna, "variables_of", lambda env, service: dict(self.store[service])),
                (dna, "upsert_variable", self.upsert),
                (dna, "BACKUPS", {}),
                (check, "run", lambda envs, chains: {envs[0]: {c: self.verdict for c in chains}})):
            patcher = mock.patch.object(target, name, value)
            patcher.start()
            self.addCleanup(patcher.stop)
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.folder = folder.name

    def upsert(self, i):
        self.writes.append(i)
        self.store[i["serviceId"]][i["name"]] = i["value"]

    def key(self, service, provider="EthereumOASIS", setting="ChainPrivateKey"):
        return json.loads(self.store[service]["OASIS_DNA_JSON"])["OASIS"]["StorageProviders"][provider][setting]

    def run_rotate(self, **kwargs):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = rotate.rotate("dev", ["ethereum"], folder=self.folder, **kwargs)
        return code, out.getvalue()

    def saved_file(self, output):
        return output.split("way back saved (encrypted): ")[1].splitlines()[0]

    def test_one_new_key_reaches_every_service_and_is_never_shown(self):
        code, out = self.run_rotate()
        new = self.key("a")
        self.assertEqual(0, code)
        self.assertNotEqual(HARDHAT_KEY, new)
        self.assertEqual(new, self.key("b"))
        self.assertEqual(HARDHAT_KEY, self.key("a", "Other", "Same"))
        for secret in (new[2:], HARDHAT_KEY[2:]):
            self.assertNotIn(secret, out)
        self.assertIn(HARDHAT_ADDRESS, out)
        self.assertIn(addresses.evm_address(new), out)
        with open(self.saved_file(out), "rb") as handle:
            self.assertNotIn(HARDHAT_KEY[2:].encode(), handle.read())

    def test_restore_puts_the_previous_key_back(self):
        _, out = self.run_rotate()
        with contextlib.redirect_stdout(io.StringIO()) as restored:
            self.assertEqual(0, rotate.restore("dev", self.saved_file(out)))
        self.assertEqual(HARDHAT_KEY, self.key("a"))
        self.assertEqual(HARDHAT_KEY, self.key("b"))
        self.assertNotIn(HARDHAT_KEY[2:], restored.getvalue())
        with self.assertRaises(SystemExit):
            rotate.restore("prod", self.saved_file(out))

    def test_dry_run_writes_nothing(self):
        code, out = self.run_rotate(dry_run=True)
        self.assertEqual((0, []), (code, self.writes))
        self.assertNotIn(HARDHAT_KEY[2:], out)

    def test_a_key_that_holds_something_or_is_unknown_is_kept_unless_named_as_moved(self):
        for verdict in (check.HOLDS, check.UNKNOWN):
            self.verdict = verdict
            self.assertEqual(1, self.run_rotate()[0])
            self.assertEqual([], self.writes)
        self.assertEqual(0, self.run_rotate(moved=["ethereum"])[0])
        self.assertNotEqual(HARDHAT_KEY, self.key("a"))


if __name__ == "__main__":
    unittest.main()
