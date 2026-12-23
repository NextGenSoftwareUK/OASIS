"""Count the wallets on avatar records that have no stored private key. Read-only, and counts only.

The server does the counting: the only values that leave the database are a chain, some yes/no answers and a number.
No address, name, email, id, key or recovery phrase is read into this script, printed or saved.

The connection string comes from the environment variable OASIS_WALLET_COUNT_MONGO, never from the command line, and
is never printed. A server other than this computer is refused without --allow-remote. Running it on an OASIS
environment needs David's own yes first.

  python count_wallets_without_keys.py --database <name from that environment's DNA> --allow-remote
  python count_wallets_without_keys.py --database <name> --json

A wallet without a key is put in one of three groups:
  signUp   OASIS made the address when the avatar signed up, so nobody else holds its key.
  phrase   A recovery phrase is stored but no key. Mostly wallets OASIS made before 28 November 2026; that phrase was
           random and cannot recover the key. A wallet imported from the owner's own phrase looks the same.
  unknown  Neither. Either the owner linked an address OASIS never had the key for, or OASIS made it and lost the key.

Wallets that have a public key but no private key are also counted by where they came from:
  createdByOasis  A sign-up wallet, a stored recovery phrase, or a name or description. Creating a wallet writes a name or
                  description; linking one never does.
  linkedByUser    None of those, so it looks like a public key the owner linked, which never had a private key here.
The record does not say how a wallet was made, so the split has limits. A linked wallet that was renamed later counts as
created. A wallet created without a name, or a key pair that OASIS made and linked in one step, counts as linked once its key
and phrase are gone. Linking a public key never makes it the default, so linkedByUserDefault are the ones most likely to have
had a key.
"""
import argparse
import json
import os
import re
import sys

COLLECTION = "Avatar"
CONNECTION_VARIABLE = "OASIS_WALLET_COUNT_MONGO"
SIGN_UP_DESCRIPTION = "Default wallet for chain "  # AvatarManager.PrepareToRegisterAvatar
MAX_TIME_MS = 60_000
GROUPS = ("signUp", "phrase", "unknown")
SOURCES = ("createdByOasis", "linkedByUser", "linkedByUserDefault")

PROVIDER_TYPES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "OASIS Architecture",
                              "NextGenSoftware.OASIS.API.Core", "Enums", "ProviderType.cs")


def provider_names(path=PROVIDER_TYPES):
    """The names behind the stored provider numbers, read from Core. Empty when the Core submodule is not checked out."""
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8-sig") as source:
        body = re.sub(r"//.*", "", source.read()).split("enum ProviderType", 1)[1]
    names = [name.strip() for name in body[body.index("{") + 1:body.index("}")].split(",") if name.strip()]
    if any("=" in name for name in names):
        raise ValueError("ProviderType now has explicit numbers; update provider_names to read them.")
    return dict(enumerate(names))


def _filled(field):
    """True for text that is not empty. Missing and null sort below every string, so they are false."""
    return {"$gt": [{"$ifNull": [field, ""]}, ""]}


def _written(field):
    """True for text that was written at all, empty or not. Missing and null are false."""
    return {"$gt": [{"$ifNull": [field, None]}, None]}


def wallet_stages():
    """One row per wallet, holding only the chain and yes/no answers."""
    wallet = "$wallet"
    return [
        {"$project": {"_id": 1, "pair": "$ProviderWallets"}},
        {"$unwind": "$pair"},
        {"$project": {"_id": 1, "chain": {"$arrayElemAt": ["$pair", 0]}, "wallet": {"$arrayElemAt": ["$pair", 1]}}},
        {"$unwind": "$wallet"},
        {"$project": {
            "_id": 1,
            "chain": 1,
            "key": _filled(wallet + ".PrivateKey"),
            "phrase": _filled(wallet + ".SecretRecoveryPhrase"),
            "publicKey": _filled(wallet + ".PublicKey"),
            "named": {"$or": [_written(wallet + ".Name"), _written(wallet + ".Description")]},
            "signUp": {"$regexMatch": {"input": {"$ifNull": [wallet + ".Description", ""]}, "regex": "^" + SIGN_UP_DESCRIPTION}},
            "isDefault": {"$eq": [wallet + ".IsDefaultWallet", True]},
            "balance": {"$gt": [{"$ifNull": [wallet + ".Balance", 0]}, 0]},
        }},
    ]


def wallet_pipeline():
    """How many wallets share each combination of chain and answers."""
    answers = ("chain", "key", "phrase", "publicKey", "named", "signUp", "isDefault", "balance")
    return wallet_stages() + [{"$group": {"_id": {name: "$" + name for name in answers}, "count": {"$sum": 1}}}]


def avatar_pipeline():
    """How many avatars have a wallet without a key, and how many of those have one as a default. No ids are returned."""
    return wallet_stages() + [
        {"$match": {"key": False}},
        {"$group": {"_id": "$_id", "certain": {"$max": {"$cond": [{"$or": ["$signUp", "$phrase"]}, 1, 0]}},
                    "isDefault": {"$max": {"$cond": ["$isDefault", 1, 0]}}}},
        {"$group": {"_id": None, "avatars": {"$sum": 1}, "certain": {"$sum": "$certain"},
                    "isDefault": {"$sum": "$isDefault"}}},
    ]


def group_of(answers):
    return "signUp" if answers["signUp"] else "phrase" if answers["phrase"] else "unknown"


def created_by_oasis(answers):
    return answers["signUp"] or answers["phrase"] or answers["named"]


def _empty():
    return {"wallets": 0, "keyStored": 0, "keyMissing": 0,
            **{group: {"wallets": 0, "default": 0, "withRecordedBalance": 0} for group in GROUPS},
            "publicKeyOnly": {"wallets": 0, **{source: 0 for source in SOURCES}}}


def summarise(rows, names):
    """Adds the grouped rows up into a total and one line per chain."""
    total, chains = _empty(), {}
    for row in rows:
        answers, count = row["_id"], row["count"]
        chain = answers["chain"]
        name = chain if isinstance(chain, str) else names.get(chain, f"provider {chain}")
        for target in (total, chains.setdefault(name, _empty())):
            target["wallets"] += count
            if answers["key"]:
                target["keyStored"] += count
                continue
            target["keyMissing"] += count
            group = target[group_of(answers)]
            group["wallets"] += count
            group["default"] += count if answers["isDefault"] else 0
            group["withRecordedBalance"] += count if answers["balance"] else 0
            if not answers["publicKey"]:
                continue
            public = target["publicKeyOnly"]
            public["wallets"] += count
            if created_by_oasis(answers):
                public["createdByOasis"] += count
            else:
                public["linkedByUser"] += count
                public["linkedByUserDefault"] += count if answers["isDefault"] else 0
    return total, dict(sorted(chains.items(), key=lambda item: (-item[1]["keyMissing"], item[0])))


def count(database):
    """The whole report for one database. Four bounded reads and no writes."""
    avatars = database[COLLECTION]
    total, chains = summarise(avatars.aggregate(wallet_pipeline(), maxTimeMS=MAX_TIME_MS), provider_names())
    affected = next(iter(avatars.aggregate(avatar_pipeline(), maxTimeMS=MAX_TIME_MS)), None) or {}
    return {
        "avatars": {
            "total": avatars.count_documents({}, maxTimeMS=MAX_TIME_MS),
            "withWallets": avatars.count_documents({"ProviderWallets.0": {"$exists": True}}, maxTimeMS=MAX_TIME_MS),
            "withAWalletWithoutKey": affected.get("avatars", 0),
            "withASignUpOrPhraseWalletWithoutKey": affected.get("certain", 0),
            "whoseDefaultWalletHasNoKey": affected.get("isDefault", 0),
        },
        "wallets": total,
        "chains": chains,
    }


def render(report):
    avatars, wallets = report["avatars"], report["wallets"]
    public = wallets["publicKeyOnly"]
    lines = [
        f"Avatars: {avatars['total']}, of which {avatars['withWallets']} have wallets",
        f"Avatars with a wallet that has no key: {avatars['withAWalletWithoutKey']}"
        f" ({avatars['withASignUpOrPhraseWalletWithoutKey']} with a sign-up or phrase wallet,"
        f" {avatars['whoseDefaultWalletHasNoKey']} with one as a default)",
        f"Wallets with a stored key: {wallets['keyStored']}/{wallets['wallets']}",
        f"Wallets with a public key but no private key: {public['wallets']} ({public['createdByOasis']} created by OASIS,"
        f" {public['linkedByUser']} linked by the user, {public['linkedByUserDefault']} of those a default)",
        "",
        f"{'Chain':<24}{'Wallets':>9}{'Key':>7}{'No key':>8}{'signUp':>8}{'phrase':>8}{'unknown':>9}{'Default':>9}{'Balance':>9}",
    ]
    for name, row in list(report["chains"].items()) + [("Total", wallets)]:
        lines.append(f"{name:<24}{row['wallets']:>9}{row['keyStored']:>7}{row['keyMissing']:>8}"
                     + f"{row['signUp']['wallets']:>8}{row['phrase']['wallets']:>8}{row['unknown']['wallets']:>9}"
                     + f"{sum(row[group]['default'] for group in GROUPS):>9}"
                     + f"{sum(row[group]['withRecordedBalance'] for group in GROUPS):>9}")
    lines += ["", "Default and Balance count only wallets without a key. Balance is the last amount OASIS recorded, "
                  "not a check of the chain."]
    return "\n".join(lines)


def is_local(nodes):
    return bool(nodes) and all(host in ("localhost", "127.0.0.1", "::1") for host, _ in nodes)


def main(argv=None, environ=os.environ):
    parser = argparse.ArgumentParser(description="Count wallets without a stored private key (read-only, counts only).")
    parser.add_argument("--database", required=True, help="the DBName in that environment's DNA")
    parser.add_argument("--allow-remote", action="store_true",
                        help="allow a server other than this computer; needs David's yes for an OASIS environment")
    parser.add_argument("--json", action="store_true", help="print the counts as JSON")
    options = parser.parse_args(argv)

    connection = environ.get(CONNECTION_VARIABLE)
    if not connection:
        print(f"Set {CONNECTION_VARIABLE} to the connection string first. Nothing was read.", file=sys.stderr)
        return 2

    from pymongo import MongoClient
    from pymongo.errors import PyMongoError
    from pymongo.uri_parser import parse_uri

    try:
        remote = connection.startswith("mongodb+srv://") or not is_local(parse_uri(connection)["nodelist"])
        if remote and not options.allow_remote:
            print("That server is not this computer. Add --allow-remote once David has agreed. Nothing was read.", file=sys.stderr)
            return 2
        with MongoClient(connection, appname="oasis-wallet-key-count", readPreference="secondaryPreferred",
                         retryReads=False, serverSelectionTimeoutMS=15_000, maxPoolSize=1) as client:
            report = count(client[options.database])
    except PyMongoError as error:
        # The driver's own message can name the server or the user, so only its type is shown.
        print(f"The count failed: {type(error).__name__}.", file=sys.stderr)
        return 1

    print(json.dumps(report, indent=2) if options.json else render(report))
    return 0


if __name__ == "__main__":
    sys.exit(main())
