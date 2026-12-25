"""Tests for new_oidc_signing_key.py. Keys are made in a temporary folder and deleted with it; none is kept.

    python -m unittest test_new_oidc_signing_key
"""
import datetime, io, json, os, tempfile, unittest
from contextlib import redirect_stdout

import new_oidc_signing_key as k


class NewKey(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.out = os.path.join(self.folder.name, "keys", "oidc.pem")

    def test_writes_a_3072_bit_private_key_and_prints_only_the_kid_and_the_entry(self):
        output = io.StringIO()
        with redirect_stdout(output):
            k.main(["--out", self.out, "--not-before", "2027-01-15T00:00:00Z"])

        serialization, rsa = k.load_cryptography()
        with open(self.out, "rb") as f:
            pem = f.read()
        key = serialization.load_pem_private_key(pem, password=None)
        self.assertIsInstance(key, rsa.RSAPrivateKey)
        self.assertEqual(key.key_size, 3072)
        text = output.getvalue()
        body = b"".join(pem.splitlines()[1:-1]).decode("ascii")
        self.assertNotIn(body[:40], text)
        self.assertNotIn("PRIVATE KEY-----", text)
        entry = json.loads(text[text.index("{"):])
        self.assertEqual(entry["PrivateKeyPem"], "pending")
        self.assertEqual(entry["NotBefore"], "2027-01-15T00:00:00Z")
        self.assertIsNone(entry["RetireAfter"])
        self.assertIn("kid: " + entry["Kid"], text)

    def test_the_kid_is_the_date_and_the_start_of_the_jwk_thumbprint(self):
        now = datetime.datetime(2026, 12, 21, 9, 30, tzinfo=datetime.timezone.utc)

        entry = k.create_key(self.out, bits=2048, now=now)

        serialization, _ = k.load_cryptography()
        with open(self.out, "rb") as f:
            numbers = serialization.load_pem_private_key(f.read(), password=None).public_key().public_numbers()
        self.assertRegex(entry["Kid"], r"^oasis-20261221-[A-Za-z0-9_-]{12}$")
        self.assertEqual(entry["Kid"], k.kid_for(numbers, now))
        self.assertEqual(entry["NotBefore"], "2026-12-21T09:30:00Z")

    def test_refuses_a_path_inside_a_git_repository(self):
        repo = os.path.join(self.folder.name, "repo")
        os.makedirs(os.path.join(repo, ".git"))
        target = os.path.join(repo, "sub", "key.pem")

        with self.assertRaises(SystemExit):
            k.create_key(target)
        self.assertFalse(os.path.exists(target))

    def test_never_overwrites_a_file(self):
        os.makedirs(os.path.dirname(self.out))
        with open(self.out, "w") as f:
            f.write("existing")

        with self.assertRaises(SystemExit):
            k.create_key(self.out)
        with open(self.out) as f:
            self.assertEqual(f.read(), "existing")

    def test_refuses_a_key_smaller_than_2048_bits(self):
        with self.assertRaises(SystemExit):
            k.create_key(self.out, bits=1024)
        self.assertFalse(os.path.exists(self.out))


if __name__ == "__main__":
    unittest.main()
