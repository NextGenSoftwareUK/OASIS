"""Read-only: what the chain keys in the Railway DNA still control. Run this before rotate_chain_keys.py.

For each environment and chain it shows the network the DNA points at, the public address of the key, and whether
that address holds a balance, holds tokens or NFTs, has deployed a contract, or owns or administers one. The same
address is also looked up on the chain's main network. Private keys stay in memory; only public addresses are
printed or sent to the RPC and explorer services. Nothing is written to Railway.

Verdicts: CLEAR (every check ran and found nothing), HOLDS (something must be moved or handed over first),
UNKNOWN (a check could not run, so it proves nothing). Some public explorers refuse scripts; those chains show
UNKNOWN with a link to check by eye before naming them with --moved.

  python check_chain_keys.py --env dev --env staging --env prod
  python check_chain_keys.py --env prod --only ethereum --contract 0x1234...

--contract adds a contract address to test for ownership or admin rights, on top of those the DNA lists. An owner
or role on a contract that neither lists cannot be found this way.
"""
import argparse
import json
import sys
import urllib.parse
import urllib.request

import chain_addresses as addresses
import rotate_dna_secret as dna

CHAINS = {
    "eosio": ("OASIS.StorageProviders.EOSIOOASIS", "AccountPrivateKey"),
    "ethereum": ("OASIS.StorageProviders.EthereumOASIS", "ChainPrivateKey"),
    "arbitrum": ("OASIS.StorageProviders.ArbitrumOASIS", "ChainPrivateKey"),
    "polygon": ("OASIS.StorageProviders.PolygonOASIS", "ChainPrivateKey"),
    "rootstock": ("OASIS.StorageProviders.RootstockOASIS", "ChainPrivateKey"),
}
MAINNET = {"ethereum": "https://ethereum-rpc.publicnode.com", "arbitrum": "https://arb1.arbitrum.io/rpc",
           "polygon": "https://polygon-bor-rpc.publicnode.com", "rootstock": "https://public-node.rsk.co"}
# Blockscout instances by chain id, for tokens, NFTs and contracts the address deployed.
EXPLORERS = {1: "https://eth.blockscout.com", 11155111: "https://eth-sepolia.blockscout.com",
             42161: "https://arbitrum.blockscout.com", 421614: "https://arbitrum-sepolia.blockscout.com",
             137: "https://polygon.blockscout.com", 30: "https://rootstock.blockscout.com",
             31: "https://rootstock-testnet.blockscout.com"}
EOSIO_APIS = {"EOS mainnet": "https://eos.greymass.com", "Jungle testnet": "https://jungle4.greymass.com"}
CLEAR, HOLDS, UNKNOWN = "CLEAR", "HOLDS", "UNKNOWN"


def fetch(url, body=None):
    req = urllib.request.Request(url, None if body is None else json.dumps(body).encode(),
                                 {"Content-Type": "application/json", "User-Agent": "oasis-chain-key-check"})
    with urllib.request.urlopen(req, timeout=30) as response:
        return json.load(response)


def rpc(url, method, params):
    out = fetch(url, {"jsonrpc": "2.0", "id": 1, "method": method, "params": params})
    if "error" in out or "result" not in out:
        raise ValueError(f"{method} failed")
    return out["result"]


def host(url):
    """The host of an endpoint, never its path (an RPC path can carry an API key)."""
    return urllib.parse.urlparse(url if "://" in url else "http://" + url).hostname or "(not set)"


def contract_rights(url, contract, address, call=rpc):
    """Which of owner or admin the address holds on a contract. Raises when the node cannot be asked."""
    if call(url, "eth_getCode", [contract, "latest"]) in ("0x", "0x0"):
        return []
    found = []
    admin_role = "0x91d14854" + "0" * 64 + address[2:].lower().rjust(64, "0")  # hasRole(DEFAULT_ADMIN_ROLE, address)
    for label, data in (("owner", "0x8da5cb5b"), ("admin", admin_role)):
        try:
            result = call(url, "eth_call", [{"to": contract, "data": data}, "latest"])
        except ValueError:
            continue  # the contract has no such function
        if label == "owner" and result[-40:].lower() == address[2:].lower():
            found.append(label)
        if label == "admin" and len(result) == 66 and int(result, 16) == 1:
            found.append(label)
    return found


def explorer_holdings(base, address):
    """(findings, complete) from a Blockscout instance: tokens, NFTs and contracts the address created."""
    findings, complete = [], True
    tokens = fetch(f"{base}/api/v2/addresses/{address}/tokens")
    for item in tokens.get("items", []):
        token = item.get("token") or {}
        findings.append(f"token or NFT {token.get('address_hash') or token.get('address')} ({token.get('type')})")
    complete &= not tokens.get("next_page_params")
    sent = fetch(f"{base}/api/v2/addresses/{address}/transactions?filter=from")
    for item in sent.get("items", []):
        created = item.get("created_contract")
        if created:
            findings.append(f"deployed contract {created.get('hash')}")
    complete &= not sent.get("next_page_params")
    return findings, complete


def check_network(url, address, contracts, call=rpc, explore=explorer_holdings):
    """(verdict, findings) for one address on the network behind url."""
    findings, unknown = [], []
    try:
        chain_id = int(call(url, "eth_chainId", []), 16)
        balance = int(call(url, "eth_getBalance", [address, "latest"]), 16)
        sent = int(call(url, "eth_getTransactionCount", [address, "latest"]), 16)
    except Exception as error:  # an unreachable node proves nothing either way
        return UNKNOWN, [f"the node did not answer ({type(error).__name__})"]
    if balance:
        findings.append(f"balance {balance / 10 ** 18:.8f}")
    for contract in contracts:
        try:
            findings += [f"{right} of contract {contract}" for right in contract_rights(url, contract, address, call)]
        except Exception as error:
            unknown.append(f"contract {contract} could not be read ({type(error).__name__})")
    base = EXPLORERS.get(chain_id)
    if not base:
        unknown.append(f"no explorer for chain {chain_id}, so tokens and NFTs were not checked")
    else:
        try:
            held, complete = explore(base, address)
            findings += held
            if not complete:
                unknown.append("the explorer has more pages than were read")
        except Exception as error:
            unknown.append(f"the explorer refused the request ({type(error).__name__}); look for tokens, NFTs and "
                           f"deployed contracts in a browser at {base}/address/{address}")
    verdict = HOLDS if findings else UNKNOWN if unknown else CLEAR
    # Sent transactions leave nothing to move by themselves, so they are shown but do not decide the verdict.
    history = [f"has sent {sent} transaction(s)"] if sent else []
    return verdict, findings + history + unknown


def check_eosio(public_key, apis=EOSIO_APIS, get=fetch):
    """[(network, verdict, findings)] for the accounts an EOSIO key controls."""
    rows = []
    for network, api in apis.items():
        try:
            accounts = get(api + "/v1/chain/get_accounts_by_authorizers", {"keys": [public_key]})["accounts"]
        except Exception as error:
            rows.append((network, UNKNOWN, [f"the node did not answer ({type(error).__name__})"]))
            continue
        names = sorted({f"controls account {a['account_name']} ({a['permission_name']})" for a in accounts})
        rows.append((network, HOLDS if names else CLEAR, names))
    return rows


def environment_keys(env, chains):
    """{chain: {address: {services, rpc, chain_id, contracts}}} plus the services that could not be read."""
    keys, unread = {chain: {} for chain in chains}, []
    for service in dna.services():
        raw, _ = dna.dna_of(dna.ENVS[env], service["id"])
        if not raw:
            continue
        try:
            document = dna.load_dna(raw)
        except ValueError:
            unread.append(service["name"])
            continue
        for chain in chains:
            section = dna.get_path(document, CHAINS[chain][0]) or {}
            private = section.get(CHAINS[chain][1])
            if not private:
                continue
            try:
                address = (addresses.eosio_public_key if chain == "eosio" else addresses.evm_address)(private)
            except ValueError as error:
                unread.append(f"{service['name']} ({chain}: {error})")
                continue
            entry = keys[chain].setdefault(address, {"services": [], "rpc": "", "contracts": set(), "chain_id": ""})
            entry["services"].append(service["name"])
            entry["rpc"] = section.get("ConnectionString") or section.get("RpcEndpoint") or entry["rpc"]
            entry["chain_id"] = str(section.get("ChainId") or entry["chain_id"])
            entry["contracts"] |= {v for k, v in section.items()
                                   if "contract" in k.lower() and isinstance(v, str) and len(v) == 42
                                   and v.startswith("0x")}
    return keys, unread


def worst(verdicts):
    return HOLDS if HOLDS in verdicts else UNKNOWN if UNKNOWN in verdicts else CLEAR


def check_key(chain, address, entry, extra_contracts=()):
    """Verdict for one key over its configured network and the main network, with the lines to print."""
    lines, verdicts = [], []
    known = addresses.well_known(address)
    if known:
        lines.append(f"      NOTE: this is {known}, published for anyone to use. Never use it on a real network.")
    if chain == "eosio":
        lines.append(f"      configured: {host(entry['rpc'])}, chain {entry['chain_id'] or '(not set)'}")
        rows = check_eosio(address)
    else:
        contracts = sorted(entry["contracts"] | set(extra_contracts))
        url = entry["rpc"]
        url = url if not url or "://" in url else "https://" + url
        lines.append(f"      configured: {host(url)}; contracts tested: {', '.join(contracts) or 'none listed'}")
        configured = check_network(url, address, contracts) if url else (UNKNOWN, ["no endpoint in the DNA"])
        rows = [("configured network", *configured),
                ("main network", *check_network(MAINNET[chain], address, contracts))]
    for network, verdict, findings in rows:
        verdicts.append(verdict)
        lines.append(f"      {network}: {verdict}" + ("" if not findings else " - " + "; ".join(findings)))
    return worst(verdicts), lines


def run(envs, chains, contracts=()):
    """Prints the report and returns {env: {chain: verdict}}."""
    result, seen = {}, {}
    for env in envs:
        print(f"\n== {env}")
        keys, unread = environment_keys(env, chains)
        for name in unread:
            print(f"  could not read: {name}")
        result[env] = {}
        for chain in chains:
            verdicts = [UNKNOWN] if unread else []
            if not keys[chain]:
                print(f"  {chain}: no key in any service DNA")
            for address, entry in keys[chain].items():
                seen.setdefault((chain, address), []).append(env)
                verdict, lines = check_key(chain, address, entry, contracts)
                verdicts.append(verdict)
                print(f"  {chain}: {address} - {verdict}")
                print(f"      services: {', '.join(sorted(entry['services']))}")
                print("\n".join(lines))
            result[env][chain] = worst(verdicts)
    for (chain, address), used in seen.items():
        if len(used) > 1:
            print(f"\nSHARED: the same {chain} key ({address}) is used in {', '.join(used)}.")
    return result


def main():
    parser = argparse.ArgumentParser(description="Read-only check of what the chain keys control.")
    parser.add_argument("--env", action="append", choices=list(dna.ENVS), required=True)
    parser.add_argument("--only", action="append", choices=list(CHAINS))
    parser.add_argument("--contract", action="append", default=[])
    args = parser.parse_args()
    result = run(args.env, args.only or list(CHAINS), args.contract)
    print("\nSummary:")
    for env, chains in result.items():
        print(f"  {env}: " + ", ".join(f"{chain} {verdict}" for chain, verdict in chains.items()))
    return 0 if all(v == CLEAR for chains in result.values() for v in chains.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
