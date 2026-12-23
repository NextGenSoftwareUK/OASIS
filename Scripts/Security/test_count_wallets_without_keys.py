"""Tests for count_wallets_without_keys.py that need no database. The counting itself runs on a real MongoDB in
integration_count_wallets_without_keys.py.   python -B -m unittest discover -s Scripts/Security -p "test_count_*.py"
"""
import contextlib
import io
import json
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import count_wallets_without_keys as script


def row(chain, count, key=False, phrase=False, signUp=False, isDefault=False, balance=False, publicKey=False, named=False):
    return {"_id": {"chain": chain, "key": key, "phrase": phrase, "publicKey": publicKey, "named": named, "signUp": signUp,
                    "isDefault": isDefault, "balance": balance}, "count": count}


def run(argv, environ):
    out, err = io.StringIO(), io.StringIO()
    with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
        code = script.main(argv, environ)
    return code, out.getvalue(), err.getvalue()


class Pipelines(unittest.TestCase):
    def test_no_stage_writes(self):
        stages = {name for pipeline in (script.wallet_pipeline(), script.avatar_pipeline()) for stage in pipeline for name in stage}
        self.assertEqual(stages, {"$project", "$unwind", "$group", "$match"})

    def test_secrets_and_personal_fields_never_leave_the_server(self):
        self.assertEqual(set(script.wallet_pipeline()[-1]["$group"]), {"_id", "count"})
        self.assertEqual(set(script.wallet_pipeline()[-1]["$group"]["_id"]),
                         {"chain", "key", "phrase", "publicKey", "named", "signUp", "isDefault", "balance"})
        self.assertIsNone(script.avatar_pipeline()[-1]["$group"]["_id"])
        rows = script.wallet_stages()[-1]["$project"]
        for name in set(rows) - {"_id", "chain"}:
            self.assertIn(next(iter(rows[name])), ("$gt", "$eq", "$or", "$regexMatch"), name + " must be a yes/no answer")


class Summary(unittest.TestCase):
    def test_each_wallet_without_a_key_is_in_one_group(self):
        total, chains = script.summarise([
            row(3, 5, key=True, signUp=True, isDefault=True),
            row(3, 2, signUp=True, phrase=True, isDefault=True, balance=True),
            row(7, 4, phrase=True),
            row(7, 3),
        ], {3: "SolanaOASIS", 7: "EthereumOASIS"})
        self.assertEqual((total["wallets"], total["keyStored"], total["keyMissing"]), (14, 5, 9))
        self.assertEqual({group: total[group]["wallets"] for group in script.GROUPS}, {"signUp": 2, "phrase": 4, "unknown": 3})
        self.assertEqual(total["signUp"], {"wallets": 2, "default": 2, "withRecordedBalance": 2})
        self.assertEqual(list(chains), ["EthereumOASIS", "SolanaOASIS"])

    def test_public_key_wallets_without_a_key_are_split_by_where_they_came_from(self):
        total, chains = script.summarise([
            row(3, 1, publicKey=True, key=True, named=True),
            row(3, 2, publicKey=True, signUp=True, named=True, isDefault=True),
            row(3, 4, publicKey=True, named=True),
            row(7, 8, publicKey=True, phrase=True),
            row(7, 16, publicKey=True),
            row(7, 32, publicKey=True, isDefault=True),
            row(7, 64, named=True),
        ], {3: "SolanaOASIS", 7: "EthereumOASIS"})
        self.assertEqual(total["publicKeyOnly"], {"wallets": 62, "createdByOasis": 14, "linkedByUser": 48, "linkedByUserDefault": 32})
        self.assertEqual(chains["SolanaOASIS"]["publicKeyOnly"],
                         {"wallets": 6, "createdByOasis": 6, "linkedByUser": 0, "linkedByUserDefault": 0})
        self.assertEqual(total["keyMissing"], 126)

    def test_an_unknown_provider_number_is_still_counted(self):
        self.assertEqual(list(script.summarise([row(999, 1)], {})[1]), ["provider 999"])

    def test_provider_names_follow_the_enum_order(self):
        with tempfile.TemporaryDirectory() as folder:
            path = os.path.join(folder, "ProviderType.cs")
            with open(path, "w", encoding="utf-8-sig") as target:
                target.write("public enum ProviderType\n{\n  None,\n  All, // every, one\n  Default,\n  SolanaOASIS //Chains\n}\n")
            self.assertEqual(script.provider_names(path), {0: "None", 1: "All", 2: "Default", 3: "SolanaOASIS"})
            self.assertEqual(script.provider_names(path + ".missing"), {})


class Refusals(unittest.TestCase):
    def test_nothing_is_read_without_a_connection_string(self):
        code, out, err = run(["--database", "example"], {})
        self.assertEqual((code, out), (2, ""))
        self.assertIn(script.CONNECTION_VARIABLE, err)

    def test_another_server_needs_allow_remote_and_is_not_named(self):
        for address in ("mongodb://user:secret@db.example.test:27017", "mongodb+srv://user:secret@cluster.example.test"):
            code, out, err = run(["--database", "example"], {script.CONNECTION_VARIABLE: address})
            self.assertEqual((code, out), (2, ""))
            self.assertIn("--allow-remote", err)
            for private in ("user", "secret", "example.test"):
                self.assertNotIn(private, err)

    def test_a_bad_connection_string_is_not_echoed(self):
        code, out, err = run(["--database", "example"], {script.CONNECTION_VARIABLE: "mongodb://user:sec@ret@host"})
        self.assertEqual((code, out), (1, ""))
        self.assertNotIn("sec", err)
        self.assertNotIn("host", err)


class Report(unittest.TestCase):
    def test_text_and_json_hold_the_same_counts(self):
        total, chains = script.summarise([row(3, 2, signUp=True, isDefault=True, publicKey=True), row(3, 1, key=True)], {3: "SolanaOASIS"})
        report = {"avatars": {"total": 9, "withWallets": 3, "withAWalletWithoutKey": 2,
                              "withASignUpOrPhraseWalletWithoutKey": 2, "whoseDefaultWalletHasNoKey": 2},
                  "wallets": total, "chains": chains}
        text = script.render(report)
        self.assertIn("Avatars: 9, of which 3 have wallets", text)
        self.assertIn("Wallets with a stored key: 1/3", text)
        self.assertIn("a public key but no private key: 2 (2 created by OASIS, 0 linked by the user, 0 of those a default)", text)
        self.assertEqual(json.loads(json.dumps(report)), report)


if __name__ == "__main__":
    unittest.main()
