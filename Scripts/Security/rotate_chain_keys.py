"""Give one environment brand-new chain keys, written straight into every service DNA on Railway that uses them.

Run by David, once per environment, so no two environments share a key. Keys are generated here and never
printed or logged; only the old and new public addresses and the services that changed are shown.

  python rotate_chain_keys.py --env dev --dry-run          # what would change; writes nothing
  python rotate_chain_keys.py --env dev                    # check, save the way back, write, read back
  python rotate_chain_keys.py --env dev --restore FILE     # put the previous keys back

Before writing it runs check_chain_keys.py's checks. A key that still holds something, or could not be checked, is
NOT replaced. Once you have moved or handed over what it controls (or know there is nothing), name it:
  --moved ethereum --moved arbitrum

The way back: the previous values are first saved to %USERPROFILE%\\.oasis-key-rotation, encrypted with Windows
data protection, so only this Windows user on this PC can read them. The rotation writes no plain key to any new
file. The existing local DNA backups (C:\\Source\\BACKUP) are updated to the new keys, as rotate_dna_secret.py does.

--only picks chains (eosio, ethereum, arbitrum, polygon, rootstock); the default is all five. The HerzID seed is
rotated only when named: --only herzid. The new wallets are unfunded; an EOSIO account also needs its on-chain
key changed before the provider can sign again.
"""
import argparse
import ctypes
import hashlib
import json
import os
import secrets
import sys
import time

import chain_addresses as addresses
import check_chain_keys as check
import rotate_dna_secret as dna

HERZID = "OASIS.Security.HerzId.QeaPrivateSeed"
CHAINS = list(check.CHAINS)
SAVED = os.path.join(os.path.expanduser("~"), ".oasis-key-rotation")


def secp256k1_key():
    while True:
        k = secrets.token_bytes(32)
        if 0 < int.from_bytes(k, "big") < addresses.N:
            return k


def evm_key():
    return "0x" + secp256k1_key().hex()


def eosio_wif():
    payload = b"\x80" + secp256k1_key()
    return addresses.b58encode(payload + hashlib.sha256(hashlib.sha256(payload).digest()).digest()[:4])


def path_of(name):
    return HERZID if name == "herzid" else ".".join(check.CHAINS[name])


def new_value(name):
    return secrets.token_hex(32) if name == "herzid" else eosio_wif() if name == "eosio" else evm_key()


def public(name, value):
    """What may be shown about a value: its public address, or nothing for a seed."""
    if name == "herzid":
        return "(no public address)"
    try:
        return (addresses.eosio_public_key if name == "eosio" else addresses.evm_address)(value)
    except ValueError:
        return "(not a readable key)"


class _Blob(ctypes.Structure):
    _fields_ = [("size", ctypes.c_uint32), ("data", ctypes.POINTER(ctypes.c_char))]


def _dpapi(function, data):
    buffer = ctypes.create_string_buffer(data, len(data))
    source, out = _Blob(len(data), ctypes.cast(buffer, ctypes.POINTER(ctypes.c_char))), _Blob()
    if not function(ctypes.byref(source), None, None, None, None, 0, ctypes.byref(out)):
        raise SystemExit("Windows data protection failed; nothing was changed.")
    try:
        return ctypes.string_at(out.data, out.size)
    finally:
        ctypes.windll.kernel32.LocalFree(out.data)


def protect(data):
    if sys.platform != "win32":
        raise SystemExit("The way back needs Windows data protection; run this on Windows. Nothing was changed.")
    return _dpapi(ctypes.windll.crypt32.CryptProtectData, data)


def unprotect(data):
    if sys.platform != "win32":
        raise SystemExit("The saved file can only be read on the Windows PC that made it.")
    return _dpapi(ctypes.windll.crypt32.CryptUnprotectData, data)


def save_previous(env, previous, folder=SAVED):
    """previous = {service id: {path: value}}. Writes it encrypted and proves it reads back before returning."""
    os.makedirs(folder, exist_ok=True)
    name = os.path.join(folder, f"{env}-{time.strftime('%Y%m%d-%H%M%S', time.gmtime())}-{secrets.token_hex(3)}.dpapi")
    body = json.dumps({"env": env, "services": previous}).encode("utf-8")
    with open(name, "xb") as handle:
        handle.write(protect(body))
    if load_previous(name)["services"] != previous:
        raise SystemExit("The saved copy did not read back; nothing was changed.")
    return name


def load_previous(file):
    with open(file, "rb") as handle:
        return json.loads(unprotect(handle.read()).decode("utf-8"))


def read_services(env, names):
    """[(service, raw DNA, parts, {name: current value})]. Stops if any DNA cannot be changed exactly."""
    found = []
    for service in dna.services():
        raw, parts = dna.dna_of(dna.ENVS[env], service["id"])
        if not raw:
            continue
        try:
            document = dna.load_dna(raw)
            current = {}
            for name in names:
                value = dna.get_path(document, path_of(name))
                if isinstance(value, str) and value:
                    dna.string_span(raw, path_of(name))
                    current[name] = value
        except ValueError as error:
            raise SystemExit(f"{service['name']}: {error}. Fix that DNA first; nothing was changed.")
        if current:
            found.append((service, raw, parts, current))
    return found


def apply(env, service, raw, parts, values):
    """Writes {name: value} into one service's DNA with a single redeploy and reads it back."""
    updated = raw
    for name, value in values.items():
        updated, _ = dna.set_path_text(updated, path_of(name), value)
    written = dna.write_dna(dna.ENVS[env], service["id"], updated, parts,
                            [dna.esc(v) for v in values.values()], dna.upsert_variable)
    back, back_parts = dna.dna_of(dna.ENVS[env], service["id"])
    return back == updated and back_parts == written


def update_backup(env, values):
    file = dna.BACKUPS.get(env)
    if not file or not os.path.exists(file):
        return
    with open(file, encoding="utf-8", newline="") as handle:
        text = handle.read()
    changed = []
    for name, value in values.items():
        if dna.get_path(dna.load_dna(text), path_of(name)):
            text, _ = dna.set_path_text(text, path_of(name), value)
            changed.append(name)
    with open(file, "w", encoding="utf-8", newline="") as handle:
        handle.write(text)
    print(f"  backup {file}: {', '.join(changed) or 'nothing'} updated")


def rotate(env, names, moved=(), dry_run=False, folder=SAVED):
    found = read_services(env, names)
    present = [n for n in names if any(n in current for *_, current in found)]
    for name in names:
        if name not in present:
            print(f"{name}: no value in any service DNA on {env}")
    if not present:
        return 0

    chains = [n for n in present if n != "herzid"]
    verdicts = check.run([env], chains)[env] if chains else {}
    blocked = [n for n in chains if verdicts[n] != check.CLEAR and n not in moved]
    chosen = [n for n in present if n not in blocked]

    print(f"\n== {env}: {'would replace' if dry_run else 'replacing'} {', '.join(chosen) or 'nothing'}")
    for name in blocked:
        print(f"  {name}: kept, verdict {verdicts[name]}. Move or hand over what it controls, then add --moved {name}.")
    if not chosen:
        return 1
    fresh = {name: new_value(name) for name in chosen}
    for name in chosen:
        old = sorted({public(name, current[name]) for *_, current in found if name in current})
        users = sorted(service["name"] for service, *_, current in found if name in current)
        after = "(generated when run without --dry-run)" if dry_run else public(name, fresh[name])
        print(f"  {name}: {', '.join(old)} -> {after}\n      services: {', '.join(users)}")
    if dry_run:
        return 1 if blocked else 0

    previous = {s["id"]: {path_of(n): v for n, v in current.items() if n in chosen}
                for s, _, _, current in found if any(n in chosen for n in current)}
    saved = save_previous(env, previous, folder)
    print(f"  way back saved (encrypted): {saved}")
    failed = []
    for service, raw, parts, current in found:
        values = {n: fresh[n] for n in chosen if n in current}
        if not values:
            continue
        ok = apply(env, service, raw, parts, values)
        print(f"  {service['name']}: {'changed and checked' if ok else 'WRITE NOT CONFIRMED'}")
        if not ok:
            failed.append(service["name"])
            break
    if failed:
        print(f"Stopped at {', '.join(failed)}. To go back: --env {env} --restore \"{saved}\"")
        return 1
    update_backup(env, fresh)
    print(f"  {env} done. Railway is redeploying the changed services.")
    return 1 if blocked else 0


def restore(env, file, dry_run=False):
    saved = load_previous(file)
    if saved["env"] != env:
        raise SystemExit(f"That file holds {saved['env']} keys, not {env}; nothing was changed.")
    names = {path_of(n): n for n in CHAINS + ["herzid"]}
    print(f"== {env}: {'would restore' if dry_run else 'restoring'} from {file}")
    failed, restored = [], {}
    for service in dna.services():
        values = {names[p]: v for p, v in saved["services"].get(service["id"], {}).items()}
        if not values:
            continue
        shown = ", ".join(f"{n} {public(n, v)}" for n, v in values.items())
        if dry_run:
            print(f"  {service['name']}: {shown}")
            continue
        raw, parts = dna.dna_of(dna.ENVS[env], service["id"])
        ok = apply(env, service, raw, parts, values)
        print(f"  {service['name']}: {shown} - {'restored and checked' if ok else 'WRITE NOT CONFIRMED'}")
        restored.update(values)
        if not ok:
            failed.append(service["name"])
    if restored and not failed:
        update_backup(env, restored)
    return 1 if failed else 0


def main(argv=None):
    parser = argparse.ArgumentParser(description="Replace the chain keys of one Railway environment.")
    parser.add_argument("--env", action="append", choices=list(dna.ENVS), required=True)
    parser.add_argument("--only", action="append", choices=CHAINS + ["herzid"])
    parser.add_argument("--moved", action="append", choices=CHAINS, default=[])
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--restore", metavar="FILE")
    args = parser.parse_args(argv)
    if len(args.env) != 1:
        parser.error("give exactly one --env, so each environment gets its own keys")
    if args.restore:
        return restore(args.env[0], args.restore, args.dry_run)
    return rotate(args.env[0], args.only or CHAINS, args.moved, args.dry_run)


if __name__ == "__main__":
    sys.exit(main())
