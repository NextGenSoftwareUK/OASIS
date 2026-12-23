"""Create an RSA key for signing OASIS OIDC tokens (OASIS.Security.Oidc.SigningKeys).

Run by the operator. The private key is written to a PEM file outside every git repository and is never printed; the
script prints only the key id (kid) and the DNA entry to add, with the PEM left as "pending":

  python Scripts/Oidc/new_oidc_signing_key.py --out C:/Users/<you>/oidc-keys/oasis-2026-12.pem
  python Scripts/Oidc/new_oidc_signing_key.py --out ~/oidc-keys/next.pem --not-before 2027-01-15T00:00:00Z

Then:
  1. add the printed entry to SigningKeys in the deployment's DNA (OASIS_DNA_JSON on Railway), as the last item;
  2. set its PEM with Scripts/Security/rotate_dna_secret.py --path "OASIS.Security.Oidc.SigningKeys[N].PrivateKeyPem"
     --value-file <the --out file> (N is the entry's position, counting from 0);
  3. delete the PEM file (or keep it in a password manager, never in a repository).

To rotate, add a new key with a --not-before a few days ahead (it is published at /oauth/jwks before it signs), and set
RetireAfter on the old key to a time after the last token it signed has expired.

The `cryptography` package is installed for the current user (pip install --user) if it is missing.
Tests: python -m unittest test_new_oidc_signing_key (from Scripts/Oidc)
"""
import argparse, base64, datetime, hashlib, importlib, json, os, subprocess, sys

DEFAULT_BITS = 3072
MINIMUM_BITS = 2048


def load_cryptography():
    """The cryptography modules, installing the package for this user first when it is missing."""
    try:
        importlib.import_module("cryptography")
    except ImportError:
        print("Installing the cryptography package for this user (pip install --user cryptography)...", file=sys.stderr)
        subprocess.run([sys.executable, "-m", "pip", "install", "--user", "--quiet", "cryptography"], check=True)
        importlib.invalidate_caches()
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.asymmetric import rsa
    return serialization, rsa


def inside_git_repository(path):
    """True when `path` (a file to be written) is inside a git working tree: a folder on its way up holds .git."""
    folder = os.path.dirname(os.path.abspath(path))
    while True:
        if os.path.exists(os.path.join(folder, ".git")):
            return True
        parent = os.path.dirname(folder)
        if parent == folder:
            return False
        folder = parent


def b64url(number):
    raw = number.to_bytes((number.bit_length() + 7) // 8, "big")
    return base64.urlsafe_b64encode(raw).rstrip(b"=").decode("ascii")


def kid_for(public_numbers, created):
    """oasis-<date>-<first 12 characters of the RFC 7638 JWK thumbprint>: unique per key and safe to publish."""
    jwk = json.dumps({"e": b64url(public_numbers.e), "kty": "RSA", "n": b64url(public_numbers.n)}, separators=(",", ":"), sort_keys=True)
    thumbprint = base64.urlsafe_b64encode(hashlib.sha256(jwk.encode("ascii")).digest()).rstrip(b"=").decode("ascii")
    return f"oasis-{created:%Y%m%d}-{thumbprint[:12]}"


def iso_utc(value):
    return value.astimezone(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def create_key(out, bits=DEFAULT_BITS, not_before=None, now=None):
    """Write a new RSA private key (PKCS#8 PEM) to `out` and return the DNA entry for it (PEM left as "pending")."""
    if bits < MINIMUM_BITS:
        raise SystemExit(f"An OIDC signing key needs at least {MINIMUM_BITS} bits.")
    if inside_git_repository(out):
        raise SystemExit(f"{out} is inside a git repository. Write the key outside every repository.")
    if os.path.exists(out):
        raise SystemExit(f"{out} already exists; nothing was written.")
    serialization, rsa = load_cryptography()
    now = now or datetime.datetime.now(datetime.timezone.utc)
    key = rsa.generate_private_key(public_exponent=65537, key_size=bits)
    pem = key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    # Created for the owner only where the file system supports it; never overwritten.
    fd = os.open(out, os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, "O_BINARY", 0), 0o600)
    with os.fdopen(fd, "wb") as f:
        f.write(pem)
    return {
        "Kid": kid_for(key.public_key().public_numbers(), now),
        "PrivateKeyPem": "pending",
        "NotBefore": iso_utc(not_before or now),
        "RetireAfter": None,
    }


def main(argv=None):
    ap = argparse.ArgumentParser(description="Create an RSA key for OASIS OIDC token signing.")
    ap.add_argument("--out", required=True, help="the PEM file to write, outside every git repository")
    ap.add_argument("--bits", type=int, default=DEFAULT_BITS, help=f"key size (default {DEFAULT_BITS}, at least {MINIMUM_BITS})")
    ap.add_argument("--not-before", help="UTC time from which the key signs, e.g. 2027-01-15T00:00:00Z (default now)")
    a = ap.parse_args(argv)
    not_before = None
    if a.not_before:
        not_before = datetime.datetime.fromisoformat(a.not_before.replace("Z", "+00:00"))
        if not_before.tzinfo is None:
            not_before = not_before.replace(tzinfo=datetime.timezone.utc)
    entry = create_key(os.path.expanduser(a.out), a.bits, not_before)
    print("kid: " + entry["Kid"])
    print("Private key written to the --out file (not printed). Add this entry to OASIS.Security.Oidc.SigningKeys, then set its")
    print("PrivateKeyPem from the file with Scripts/Security/rotate_dna_secret.py --value-file:")
    print(json.dumps(entry, indent=2))


if __name__ == "__main__":
    main()
