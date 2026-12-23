"""Runs count_wallets_without_keys.py on made-up avatars in a disposable local MongoDB (CI starts one; see
.github/workflows/wallet-key-count.yml). It refuses any server that is not on this machine, and fails rather than
skips when OASIS_WALLET_COUNT_TEST_MONGO is not set.   python -B Scripts/Security/integration_count_wallets_without_keys.py
"""
import datetime
import json
import os
import sys
import unittest
import uuid

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import count_wallets_without_keys as script
from test_count_wallets_without_keys import run

SOLANA, ETHEREUM = 3, 7
MARKER = "made-up-secret"


def connect():
    from pymongo import MongoClient
    from pymongo.uri_parser import parse_uri
    connection = os.environ["OASIS_WALLET_COUNT_TEST_MONGO"]
    if not script.is_local(parse_uri(connection)["nodelist"]):
        raise RuntimeError("The integration test only uses a MongoDB on this machine.")
    return MongoClient(connection, serverSelectionTimeoutMS=5_000)


def wallet(**fields):
    """The fields MongoDBOASIS stores for a wallet, with empty ones written as null."""
    return {"_id": str(uuid.uuid4()), "Name": None, "Description": None, "PublicKey": MARKER, "WalletAddress": MARKER,
            "PrivateKey": None, "SecretRecoveryPhrase": None, "IsDefaultWallet": False, "Balance": 0.0, **fields}


def sign_up(chain, **fields):
    return wallet(Name=f"Default {chain} Wallet", Description=script.SIGN_UP_DESCRIPTION + chain, IsDefaultWallet=True, **fields)


def avatar(*pairs):
    return {"_id": str(uuid.uuid4()), "Username": MARKER, "Email": MARKER, "ProviderWallets": [list(pair) for pair in pairs],
            "CreatedDate": datetime.datetime(2026, 1, 1)}


AVATARS = [
    # Signed up with two wallets, neither with a key; one has a recorded balance.
    avatar((SOLANA, [sign_up("SolanaOASIS", Balance=2.5)]), (ETHEREUM, [sign_up("EthereumOASIS", SecretRecoveryPhrase=MARKER)])),
    # Signed up on a server that keeps keys, and also linked an address of their own.
    avatar((SOLANA, [sign_up("SolanaOASIS", PrivateKey=MARKER), wallet()])),
    # An older wallet with a phrase and no key, and one whose key is an empty string rather than null.
    avatar((ETHEREUM, [wallet(SecretRecoveryPhrase=MARKER), wallet(PrivateKey="", IsDefaultWallet=True)])),
    # A wallet OASIS made on request that lost its key, once with an empty description, and an address linked without its public key.
    avatar((SOLANA, [wallet(Name="Savings"), wallet(Description="")]), (ETHEREUM, [wallet(PublicKey=None)])),
    # A chain with an empty list, no wallets at all, and a record from before wallets existed.
    avatar((SOLANA, [])),
    avatar(),
    {"_id": str(uuid.uuid4()), "Username": MARKER},
]


class CountOnMongo(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.client = connect()
        cls.database = cls.client["wallet_count_test_" + uuid.uuid4().hex]
        cls.database[script.COLLECTION].insert_many(AVATARS)

    @classmethod
    def tearDownClass(cls):
        cls.client.drop_database(cls.database.name)
        cls.client.close()

    def test_counts(self):
        report = script.count(self.database)
        self.assertEqual(report["avatars"], {
            "total": 7, "withWallets": 5, "withAWalletWithoutKey": 4,
            "withASignUpOrPhraseWalletWithoutKey": 2, "whoseDefaultWalletHasNoKey": 2})
        wallets = report["wallets"]
        self.assertEqual((wallets["wallets"], wallets["keyStored"], wallets["keyMissing"]), (9, 1, 8))
        self.assertEqual(wallets["signUp"], {"wallets": 2, "default": 2, "withRecordedBalance": 1})
        self.assertEqual(wallets["phrase"], {"wallets": 1, "default": 0, "withRecordedBalance": 0})
        self.assertEqual(wallets["unknown"], {"wallets": 5, "default": 1, "withRecordedBalance": 0})
        self.assertEqual(wallets["publicKeyOnly"], {"wallets": 7, "createdByOasis": 5, "linkedByUser": 2, "linkedByUserDefault": 1})
        self.assertEqual(sum(chain["wallets"] for chain in report["chains"].values()), 9)

    def test_nothing_private_is_returned(self):
        self.assertNotIn(MARKER, json.dumps(script.count(self.database)))
        for pipeline in (script.wallet_pipeline(), script.avatar_pipeline()):
            for result in self.database[script.COLLECTION].aggregate(pipeline):
                self.assertNotIn(MARKER, str(result))

    def test_the_records_are_unchanged(self):
        before = sorted(map(str, self.database[script.COLLECTION].find()))
        script.count(self.database)
        self.assertEqual(before, sorted(map(str, self.database[script.COLLECTION].find())))

    def test_an_empty_database_counts_zero(self):
        self.assertEqual(script.count(self.client["wallet_count_empty_" + uuid.uuid4().hex])["wallets"]["wallets"], 0)

    def test_the_command_prints_the_report(self):
        environ = {script.CONNECTION_VARIABLE: os.environ["OASIS_WALLET_COUNT_TEST_MONGO"]}
        code, out, err = run(["--database", self.database.name, "--json"], environ)
        self.assertEqual((code, err), (0, ""))
        self.assertEqual(json.loads(out), json.loads(json.dumps(script.count(self.database))))
        code, out, err = run(["--database", self.database.name], environ)
        self.assertEqual((code, err), (0, ""))
        self.assertIn("Wallets with a stored key: 1/9", out)
        self.assertIn("a public key but no private key: 7 (5 created by OASIS, 2 linked by the user, 1 of those a default)", out)
        self.assertNotIn(MARKER, out)


if __name__ == "__main__":
    if not os.environ.get("OASIS_WALLET_COUNT_TEST_MONGO"):
        sys.exit("OASIS_WALLET_COUNT_TEST_MONGO is not set, so nothing was tested.")
    unittest.main()
