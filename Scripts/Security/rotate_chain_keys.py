"""Generate brand-new random keys for the chain and HerzID settings that were exposed in public git history
(EXPOSED_SECRETS_2026-12-08, items 4-7) and write them into every service's OASIS_DNA_JSON for one environment
with rotate_dna_secret.py. Run by David. Keys are generated here, passed through an environment variable and
never printed, logged or saved anywhere else. Each setting and each environment gets its own key.
The new chain keys are fresh, unfunded wallets; an EOSIO account must also have its on-chain key changed before
the provider can sign again (these providers are not in use).
  python rotate_chain_keys.py --env dev --dry-run
  python rotate_chain_keys.py --env dev
"""
import hashlib, os, secrets, subprocess, sys

SECP256K1_N = 0xFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEBAAEDCE6AF48A03BBFD25E8CD0364141
B58 = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz"


def secp256k1_key():
    while True:
        k = secrets.token_bytes(32)
        if 0 < int.from_bytes(k, "big") < SECP256K1_N:
            return k


def evm_key():
    return "0x" + secp256k1_key().hex()


def eosio_wif():
    payload = b"\x80" + secp256k1_key()
    payload += hashlib.sha256(hashlib.sha256(payload).digest()).digest()[:4]
    n, out = int.from_bytes(payload, "big"), ""
    while n:
        n, r = divmod(n, 58)
        out = B58[r] + out
    return out


SETTINGS = {
    "OASIS.StorageProviders.EOSIOOASIS.AccountPrivateKey": eosio_wif,
    "OASIS.StorageProviders.EthereumOASIS.ChainPrivateKey": evm_key,
    "OASIS.StorageProviders.ArbitrumOASIS.ChainPrivateKey": evm_key,
    "OASIS.StorageProviders.PolygonOASIS.ChainPrivateKey": evm_key,
    "OASIS.StorageProviders.RootstockOASIS.ChainPrivateKey": evm_key,
    "OASIS.Security.HerzId.QeaPrivateSeed": lambda: secrets.token_hex(32),
}

args = sys.argv[1:]
if args.count("--env") != 1:
    sys.exit("Give exactly one --env (dev, staging or prod), so each environment gets its own keys.")
here = os.path.dirname(os.path.abspath(__file__))
failed = []
for path, make in SETTINGS.items():
    print(f"\n#### {path}")
    env = dict(os.environ, OASIS_ROTATION_NEW_KEY=make())
    code = subprocess.call([sys.executable, os.path.join(here, "rotate_dna_secret.py"), "--path", path,
                            "--single-path", "--value-env", "OASIS_ROTATION_NEW_KEY", *args], env=env)
    if code:
        failed.append(path)
print("\nAll settings done." if not failed else "\nNot changed: " + ", ".join(failed))
sys.exit(1 if failed else 0)
