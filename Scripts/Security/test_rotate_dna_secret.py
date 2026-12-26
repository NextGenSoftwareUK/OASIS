"""Tests for rotate_dna_secret.py: part handling and single-path mode. No network: Railway calls are replaced by
recorders and an in-memory variable store.

    python -m unittest test_rotate_dna_secret
"""
import io, json, os, sys, tempfile, unittest
from contextlib import redirect_stdout
from unittest import mock

import rotate_dna_secret as r

SECRET_OLD = "mongodb+srv://u:OLDpass@cluster.example/db"
SECRET_NEW = "mongodb+srv://u:NEWpass@cluster.example/db"


def big_dna(secret, size):
    filler = "x" * size
    return json.dumps({"OASIS": {"A": filler, "StorageProviders": {"MongoDBOASIS": {"ConnectionString": secret}},
                                 "B": filler}}, separators=(",", ":"))


class Parts(unittest.TestCase):
    def test_join_single_and_multiple(self):
        self.assertEqual(r.join_parts({}), (None, 0))
        self.assertEqual(r.join_parts({"OASIS_DNA_JSON": "{}"}), ("{}", 1))
        v = {"OASIS_DNA_JSON": "ab", "OASIS_DNA_JSON_2": "cd", "OASIS_DNA_JSON_3": "ef", "OASIS_DNA_JSON_5": "zz"}
        self.assertEqual(r.join_parts(v), ("abcdef", 3))  # stops at the first gap, as the entrypoint does

    def test_split_round_trips_and_respects_limit(self):
        text = big_dna(SECRET_NEW, 20000)
        parts = r.split_parts(text, [], limit=32000)
        self.assertEqual("".join(parts), text)
        self.assertTrue(all(len(p) <= 32000 for p in parts))
        self.assertEqual(len(parts), 2)

    def test_split_never_cuts_through_the_secret(self):
        for offset in range(-5, len(SECRET_NEW) + 5):
            text = "a" * (100 + offset) + SECRET_NEW + "b" * 100
            parts = r.split_parts(text, [SECRET_NEW], limit=110)
            self.assertEqual("".join(parts), text)
            self.assertEqual(sum(p.count(SECRET_NEW) for p in parts), 1, f"offset {offset}")

    def test_split_refuses_a_secret_longer_than_a_part(self):
        with self.assertRaises(SystemExit):
            r.split_parts("a" + "S" * 50 + "b", ["S" * 50], limit=20)


class Writing(unittest.TestCase):
    def test_rotation_over_two_parts_writes_head_last_and_round_trips(self):
        before = big_dna(SECRET_OLD, 17000)
        stored = dict(zip(["OASIS_DNA_JSON", "OASIS_DNA_JSON_2"], r.split_parts(before)))
        joined, nparts = r.join_parts(stored)
        self.assertEqual((joined, nparts), (before, 2))

        updated = joined.replace(r.esc(SECRET_OLD), r.esc(SECRET_NEW))
        calls = []
        written = r.write_dna("env", "svc", updated, nparts, [r.esc(SECRET_NEW)], calls.append)

        self.assertEqual(written, 2)
        self.assertEqual([c["name"] for c in calls], ["OASIS_DNA_JSON_2", "OASIS_DNA_JSON"])
        self.assertEqual([c["skipDeploys"] for c in calls], [True, False])  # one redeploy, all parts in place
        stored.update({c["name"]: c["value"] for c in calls})
        back, back_parts = r.join_parts(stored)
        self.assertEqual((back, back_parts), (updated, 2))
        self.assertEqual(r.get_path(json.loads(back), "OASIS.StorageProviders.MongoDBOASIS.ConnectionString"), SECRET_NEW)
        self.assertNotIn(SECRET_OLD, back)

    def test_single_part_dna_stays_single(self):
        calls = []
        self.assertEqual(r.write_dna("e", "s", big_dna(SECRET_NEW, 10), 1, [SECRET_NEW], calls.append), 1)
        self.assertEqual([(c["name"], c["skipDeploys"]) for c in calls], [("OASIS_DNA_JSON", False)])

    def test_refuses_to_shrink_the_part_count(self):
        calls = []
        with self.assertRaises(SystemExit):
            r.write_dna("e", "s", big_dna(SECRET_NEW, 10), 2, [SECRET_NEW], calls.append)
        self.assertEqual(calls, [])


KEY_PATH = "OASIS.Security.OASISProviderPrivateKeys.Rijndael256Key"
K_OLD = "a" * 64 + "0123456789abcdef" * 4
K_NEW = "f" * 64 + "fedcba9876543210" * 4


def shared_dna(key=K_OLD):
    """A DNA where three blocks share the key, with escapes and look-alike text before the target."""
    return ("﻿{\r\n"
            '  "OASIS": {\r\n'
            '    "Note": "a \\"Rijndael256Key\\": {\\"x\\": [1]} \\\\ \\u00e9 ' + key + '",\r\n'
            '    "Numbers": [1, -2.5e3, true, false, null, {"k": []}, {}],\r\n'
            '    "Security": {\r\n'
            '      "AvatarPassword": { "Rijndael256EncryptionEnabled": true, "Rijndael256Key": "' + key + '" },\r\n'
            '      "OASISProviderPrivateKeys": {\r\n'
            '        "Rijndael256EncryptionEnabled": true,\r\n'
            '        "Rijndael256Key": "' + key + '",\r\n'
            '        "QuantumEncryptionKey": ""\r\n'
            '      },\r\n'
            '      "HolonDataEncryption": {"Rijndael256Key":"' + key + '"}\r\n'
            '    },\r\n'
            '    "StorageProviders": { "MongoDBOASIS": { "ConnectionString": "mongodb://u:p@h/db", "DBName": "x" } }\r\n'
            '  }\r\n'
            '}\r\n')


class SinglePath(unittest.TestCase):
    def test_changes_only_the_path_when_other_keys_share_the_value(self):
        text = shared_dna()
        updated, compared = r.set_path_text(text, KEY_PATH, K_NEW)
        dna = json.loads(updated.lstrip("﻿"))

        self.assertEqual(r.get_path(dna, KEY_PATH), K_NEW)
        self.assertEqual(r.get_path(dna, "OASIS.Security.AvatarPassword.Rijndael256Key"), K_OLD)
        self.assertEqual(r.get_path(dna, "OASIS.Security.HolonDataEncryption.Rijndael256Key"), K_OLD)
        self.assertIn(K_OLD, r.get_path(dna, "OASIS.Note"))
        self.assertEqual(compared, len(r.setting_hashes(text)) - 1)
        # Every byte outside the one value is kept: BOM, CRLF, spacing.
        start, end = r.string_span(text, KEY_PATH)
        self.assertEqual(updated[:start], text[:start])
        self.assertEqual(updated[start + len(K_NEW) + 2:], text[end:])

    def test_spans_match_the_parsed_values(self):
        text = shared_dna()
        dna = json.loads(text.lstrip("﻿"))
        for path, value in r.leaves(dna):
            if isinstance(value, str) and "[" not in path:
                start, end = r.string_span(text, path)
                self.assertEqual(json.loads(text[start:end]), value, path)

    def test_refuses_a_missing_non_string_or_duplicated_path(self):
        with self.assertRaises(ValueError):
            r.string_span(shared_dna(), "OASIS.Security.Missing.Rijndael256Key")
        with self.assertRaises(ValueError):
            r.string_span(shared_dna(), "OASIS.Security.OASISProviderPrivateKeys.Rijndael256EncryptionEnabled")
        duplicated = '{"OASIS":{"Security":{"OASISProviderPrivateKeys":{"Rijndael256Key":"a","Rijndael256Key":"b"}}}}'
        with self.assertRaises(ValueError):
            r.string_span(duplicated, KEY_PATH)
        for broken in ['{"OASIS": {"a": 1}', '{"OASIS": {"a" 1}}', '{"OASIS": {a: 1}}', '{"OASIS": {}} x']:
            with self.assertRaises(ValueError, msg=broken):
                r.string_span(broken, KEY_PATH)

    def test_any_other_change_is_refused(self):
        text = shared_dna()
        start, end = r.string_span(text, KEY_PATH)
        with mock.patch.object(r, "string_span", return_value=(start, end + 1)):
            with self.assertRaises(SystemExit):
                r.set_path_text(text, KEY_PATH, K_NEW)  # would swallow the following comma
        wrong = r.string_span(text, "OASIS.Security.AvatarPassword.Rijndael256Key")
        with mock.patch.object(r, "string_span", return_value=wrong):
            with self.assertRaises(SystemExit):
                r.set_path_text(text, KEY_PATH, K_NEW)  # valid JSON, but another setting would change

    def test_shared_paths_and_exposed_hashes(self):
        dna = json.loads(shared_dna().lstrip("﻿"))
        self.assertEqual(r.shared_paths(dna, KEY_PATH, K_OLD),
                         ["OASIS.Security.AvatarPassword.Rijndael256Key", "OASIS.Security.HolonDataEncryption.Rijndael256Key"])
        with tempfile.TemporaryDirectory() as folder:
            listed = os.path.join(folder, "exposed.txt")
            with open(listed, "w", encoding="utf-8") as f:
                f.write("# exposed keys\n" + r.value_sha256(K_OLD).upper() + "  # 2026 DNA\n\n")
            hashes = r.load_hashes(listed)
        self.assertIn(r.value_sha256(K_OLD), hashes)
        self.assertNotIn(r.value_sha256(K_NEW), hashes)


class SinglePathRun(unittest.TestCase):
    """main() against an in-memory Railway: the shared value stays on every other path, in every service and backup."""

    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.backup = os.path.join(self.folder.name, "OASIS_DNA.json")
        with open(self.backup, "w", encoding="utf-8", newline="") as f:
            f.write(shared_dna().lstrip("﻿"))
        self.store = {"s1": {"OASIS_DNA_JSON": shared_dna()}, "s2": {"OASIS_DNA_JSON": shared_dna()}}
        self.patches = [
            mock.patch.object(r, "services", lambda: [{"id": "s1", "name": "WEB4"}, {"id": "s2", "name": "WEB5"}]),
            mock.patch.object(r, "variables_of", lambda env, svc: dict(self.store[svc])),
            mock.patch.object(r, "upsert_variable", lambda i: self.store[i["serviceId"]].__setitem__(i["name"], i["value"])),
            mock.patch.object(r, "BACKUPS", {"dev": self.backup}),
            mock.patch.dict(os.environ, {"ROTATION_TEST_NEW_KEY": K_NEW}),
        ]
        for p in self.patches:
            p.start()

    def tearDown(self):
        for p in reversed(self.patches):
            p.stop()
        self.folder.cleanup()

    def run_main(self, *args):
        out = io.StringIO()
        with mock.patch.object(sys, "argv", ["rotate_dna_secret.py", "--env", "dev", "--path", KEY_PATH, *args]), redirect_stdout(out):
            r.main()
        return out.getvalue()

    def test_security_paths_change_one_path_without_the_flag(self):
        before = {svc: r.setting_hashes(v["OASIS_DNA_JSON"]) for svc, v in self.store.items()}

        output = self.run_main("--value-env", "ROTATION_TEST_NEW_KEY")

        for svc, variables in self.store.items():
            after = r.setting_hashes(variables["OASIS_DNA_JSON"])
            changed = [p for p in after if after[p] != before[svc][p]]
            self.assertEqual(changed, [KEY_PATH], svc)
            dna = json.loads(variables["OASIS_DNA_JSON"].lstrip("﻿"))
            self.assertEqual(r.get_path(dna, KEY_PATH), K_NEW)
            self.assertEqual(r.get_path(dna, "OASIS.Security.AvatarPassword.Rijndael256Key"), K_OLD)
        with open(self.backup, encoding="utf-8", newline="") as f:
            text = f.read()
        backup = json.loads(text)
        self.assertEqual(text.count("\r\n"), shared_dna().count("\r\n"), "line endings are kept")
        self.assertEqual(r.get_path(backup, KEY_PATH), K_NEW)
        self.assertEqual(r.get_path(backup, "OASIS.Security.HolonDataEncryption.Rijndael256Key"), K_OLD)
        self.assertIn("single path", output)
        self.assertIn("other settings unchanged", output)
        self.assertNotIn(K_OLD, output)
        self.assertNotIn(K_NEW, output)

    def test_dry_run_lists_shared_paths_and_exposure_and_writes_nothing(self):
        listed = os.path.join(self.folder.name, "exposed.txt")
        with open(listed, "w", encoding="utf-8") as f:
            f.write(r.value_sha256(K_OLD) + "\n")
        original = json.dumps(self.store)

        output = self.run_main("--dry-run", "--exposed-sha256", listed)

        self.assertEqual(json.dumps(self.store), original)
        self.assertIn("OASIS.Security.AvatarPassword.Rijndael256Key", output)
        self.assertEqual(output.count("MATCHES A KNOWN EXPOSED VALUE"), 3)  # two services and the local backup
        self.assertIn("same as the Railway value", output)
        self.assertNotIn(K_OLD, output)
        with open(self.backup, encoding="utf-8", newline="") as f:
            self.assertEqual(f.read(), shared_dna().lstrip("\ufeff"))

    def test_services_with_different_values_are_refused(self):
        self.store["s2"]["OASIS_DNA_JSON"] = shared_dna(K_NEW)
        original = json.dumps(self.store)

        with self.assertRaises(SystemExit):
            self.run_main("--value-env", "ROTATION_TEST_NEW_KEY")
        self.assertEqual(json.dumps(self.store), original)

    def test_a_service_where_the_path_cannot_be_located_exactly_stops_every_change(self):
        # A duplicated key: changing the other services alone would leave this one on the old value.
        marker = '"OASISProviderPrivateKeys": {\r\n'
        self.assertIn(marker, shared_dna())
        self.store["s2"]["OASIS_DNA_JSON"] = shared_dna().replace(marker, marker + '        "Rijndael256Key": "' + K_OLD + '",\r\n', 1)
        with self.assertRaises(ValueError):
            r.string_span(self.store["s2"]["OASIS_DNA_JSON"], KEY_PATH)
        original = json.dumps(self.store)
        with open(self.backup, encoding="utf-8", newline="") as f:
            backup = f.read()

        self.assertIn("could not be located exactly", self.run_main("--dry-run"))
        with self.assertRaises(SystemExit):
            self.run_main("--value-env", "ROTATION_TEST_NEW_KEY")
        self.assertEqual(json.dumps(self.store), original)
        with open(self.backup, encoding="utf-8", newline="") as f:
            self.assertEqual(f.read(), backup)

    def test_the_backup_keeps_its_byte_order_mark(self):
        with open(self.backup, "w", encoding="utf-8", newline="") as f:
            f.write("\ufeff" + shared_dna().lstrip("\ufeff"))

        self.run_main("--value-env", "ROTATION_TEST_NEW_KEY")

        with open(self.backup, encoding="utf-8", newline="") as f:
            text = f.read()
        self.assertTrue(text.startswith("\ufeff"))
        self.assertEqual(r.get_path(json.loads(text.lstrip("\ufeff")), KEY_PATH), K_NEW)

    def test_a_missing_value_variable_changes_nothing(self):
        original = json.dumps(self.store)
        with mock.patch.dict(os.environ, {"ROTATION_TEST_NEW_KEY": ""}):
            with self.assertRaises(SystemExit):
                self.run_main("--value-env", "ROTATION_TEST_NEW_KEY")
        self.assertEqual(json.dumps(self.store), original)


PEM_OLD = "pending"
# Not a key: the PEM armour is split so the text never looks like one to a secret scanner.
PEM_NEW = "-----BEGIN " + "PRIVATE KEY-----\nTESTONLYnotakeyAAAA\nTESTONLYnotakeyBBBB\n-----END " + "PRIVATE KEY-----"
PEM_PATH = "OASIS.Security.Oidc.SigningKeys[1].PrivateKeyPem"


def oidc_dna(pem=PEM_OLD):
    return json.dumps({"OASIS": {"Security": {"Oidc": {"Enabled": True, "SigningKeys": [
        {"Kid": "old", "PrivateKeyPem": "kept-value", "NotBefore": None, "RetireAfter": "2027-01-31T00:00:00Z"},
        {"Kid": "new", "PrivateKeyPem": pem, "NotBefore": "2027-01-01T00:00:00Z", "RetireAfter": None}]}}}}, indent=2)


class ListPaths(unittest.TestCase):
    def test_get_path_reads_array_items(self):
        dna = json.loads(oidc_dna())
        self.assertEqual(r.get_path(dna, PEM_PATH), PEM_OLD)
        self.assertEqual(r.get_path(dna, "OASIS.Security.Oidc.SigningKeys[0].Kid"), "old")
        self.assertIsNone(r.get_path(dna, "OASIS.Security.Oidc.SigningKeys[2].PrivateKeyPem"))
        self.assertIsNone(r.get_path(dna, "OASIS.Security.Oidc[0]"))
        self.assertIsNone(r.get_path(dna, "OASIS.Security.Oidc.SigningKeys.PrivateKeyPem"))

    def test_set_path_text_changes_only_that_item(self):
        text = oidc_dna()
        updated, compared = r.set_path_text(text, PEM_PATH, PEM_NEW)
        dna = json.loads(updated)
        self.assertEqual(r.get_path(dna, PEM_PATH), PEM_NEW)
        self.assertEqual(r.get_path(dna, "OASIS.Security.Oidc.SigningKeys[0].PrivateKeyPem"), "kept-value")
        self.assertEqual(compared, len(list(r.leaves(json.loads(text)))) - 1)


class ValueFile(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.file = os.path.join(self.folder.name, "key.pem")
        self.store = {"s1": {"OASIS_DNA_JSON": oidc_dna()}}
        for p in [mock.patch.object(r, "services", lambda: [{"id": "s1", "name": "WEB4"}]),
                  mock.patch.object(r, "variables_of", lambda env, svc: dict(self.store[svc])),
                  mock.patch.object(r, "upsert_variable", lambda i: self.store[i["serviceId"]].__setitem__(i["name"], i["value"])),
                  mock.patch.object(r, "BACKUPS", {})]:
            p.start()
            self.addCleanup(p.stop)

    def run_main(self, *args):
        out = io.StringIO()
        with mock.patch.object(sys, "argv", ["rotate_dna_secret.py", "--env", "dev", "--path", PEM_PATH, *args]), redirect_stdout(out):
            r.main()
        return out.getvalue()

    def test_a_pem_from_a_file_sets_one_list_item_and_is_never_printed(self):
        with open(self.file, "w", encoding="utf-8", newline="") as f:
            f.write(PEM_NEW.replace("\n", "\r\n") + "\r\n")

        output = self.run_main("--value-file", self.file)

        dna = json.loads(self.store["s1"]["OASIS_DNA_JSON"])
        self.assertEqual(r.get_path(dna, PEM_PATH), PEM_NEW)
        self.assertEqual(r.get_path(dna, "OASIS.Security.Oidc.SigningKeys[0].PrivateKeyPem"), "kept-value")
        self.assertIn("other settings unchanged", output)
        self.assertNotIn("TESTONLY", output)

    def test_an_empty_file_changes_nothing(self):
        open(self.file, "w").close()
        original = json.dumps(self.store)
        with self.assertRaises(SystemExit):
            self.run_main("--value-file", self.file)
        self.assertEqual(json.dumps(self.store), original)

    def test_a_file_and_a_variable_together_are_refused(self):
        with self.assertRaises(SystemExit), redirect_stdout(io.StringIO()), mock.patch.object(sys, "stderr", io.StringIO()):
            self.run_main("--value-file", self.file, "--value-env", "X")


if __name__ == "__main__":
    unittest.main()
