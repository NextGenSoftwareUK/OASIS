"""Prove a Founders mint end to end on a private Solana validator, using only this PC and throwaway data.

A built WEB4 (Release) runs on 127.0.0.1 with its own MongoDB container, the Founders site's real mint handler runs
against it with its own Redis container, and the chain is read back from a solana-test-validator container that loads
the real Metaplex Token Metadata program (a read-only copy taken from devnet at start-up). No Stripe call is made (the
card-style orders are written as paid; SOL orders are made by the site and paid on the validator), no email is sent, and no key or database from any environment is used.

Usage:
  python Scripts/TestHosts/prove_founders_mint_local.py --release <checkout built in Release> \
      --site <NFTFoundersLandingPage copy with node_modules> --work <empty folder for logs> \
      --provider-lists <JSON of the deployed provider lists, no secrets>

Requires Docker running, node, and the Python 'cryptography' package. The node key is made for the run and funded on
the private validator. Containers are removed when the script ends.
"""
import _thread, argparse, base64, ctypes, json, os, secrets, subprocess, sys, threading, time, urllib.error, urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

CLONE_FROM = 'https://api.devnet.solana.com'
TOKEN_METADATA_PROGRAM = 'metaqbxxUerdq28cj1RbAWkYQm3ybzjb6a8bt518x1s'
VALIDATOR = 'http://127.0.0.1:8899'
# WEB4 talks to the validator through this local relay, which can be told to refuse transactions naming one wallet.
RELAY_PORT = 8898
RELAY = f'http://127.0.0.1:{RELAY_PORT}'
VALIDATOR_IMAGE, VALIDATOR_NAME = 'anzaxyz/agave:v2.1.21', 'founders-proof-solana'
refused_wallets = set()
chain_requests = []  # everything WEB4 sent to the chain
API = 'http://127.0.0.1:18080'
MONGO_PORT, REDIS_PORT = 27031, 16379
MONGO_NAME, REDIS_NAME = 'founders-proof-mongo', 'founders-proof-redis'
MONGO = f'mongodb://127.0.0.1:{MONGO_PORT}/?replicaSet=proofRs&serverSelectionTimeoutMS=5000'
ALPHABET = '123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz'
TOKEN_PROGRAM = 'TokenkegQfeZyiNwAJbNbGKPFXCWuBvf9Ss623VQ5DA'
NO_ID = '00000000-0000-0000-0000-000000000000'
results = []
ADMIN_PASSWORD = 'Owned!' + secrets.token_hex(16)
OWNER = 'owner@proof.invalid'


def base58(data):
    number, text = int.from_bytes(data, 'big'), ''
    while number:
        number, rest = divmod(number, 58)
        text = ALPHABET[rest] + text
    return '1' * (len(data) - len(data.lstrip(b'\0'))) + text


def new_keypair():
    from cryptography.hazmat.primitives import serialization as s
    from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey
    key = Ed25519PrivateKey.generate()
    seed = key.private_bytes(s.Encoding.Raw, s.PrivateFormat.Raw, s.NoEncryption())
    public = key.public_key().public_bytes(s.Encoding.Raw, s.PublicFormat.Raw)
    return {'public': base58(public), 'private': base58(seed + public)}


def decode58(text):
    number = 0
    for character in text:
        number = number * 58 + ALPHABET.index(character)
    return b'\0' * (len(text) - len(text.lstrip('1'))) + number.to_bytes((number.bit_length() + 7) // 8, 'big')


def commit_left_mb():
    """Free commit (physical memory plus page file) in MB; Windows only, elsewhere unlimited."""
    if os.name != 'nt':
        return sys.maxsize
    class Status(ctypes.Structure):
        _fields_ = [('length', ctypes.c_ulong), ('load', ctypes.c_ulong)] + [
            (name, ctypes.c_ulonglong) for name in ('total', 'available', 'commit_total', 'commit_free', 'v', 'va', 've')]
    status = Status()
    status.length = ctypes.sizeof(status)
    ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(status))
    return status.commit_free >> 20


def watch_memory():
    while True:
        left = commit_left_mb()
        if left < 1024:
            print(f'PROOF|MEMORY STOP|commit left {left} MB', flush=True)
            _thread.interrupt_main()
            return
        time.sleep(5)


class Relay(BaseHTTPRequestHandler):
    def log_message(self, *arguments):
        pass

    def do_POST(self):
        body = self.rfile.read(int(self.headers['Content-Length']))
        request = json.loads(body)
        chain_requests.append(body)
        refused = False
        if isinstance(request, dict) and request.get('method') in ('sendTransaction', 'simulateTransaction'):
            encoded = request['params'][0]
            options = request['params'][1] if len(request['params']) > 1 else {}
            raw = base64.b64decode(encoded) if options.get('encoding') == 'base64' else decode58(encoded)
            refused = any(decode58(wallet) in raw for wallet in refused_wallets)
        if refused:
            reply = json.dumps({'jsonrpc': '2.0', 'id': request.get('id'),
                                'error': {'code': -32002, 'message': 'Refused by the mint proof: send to this wallet fails'}}).encode()
        else:
            forward = urllib.request.Request(VALIDATOR, body, {'Content-Type': 'application/json'})
            with urllib.request.urlopen(forward, timeout=90) as response:
                reply = response.read()
        self.send_response(200)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(reply)))
        self.end_headers()
        self.wfile.write(reply)


def rpc(method, params):
    for attempt in range(6):
        request = urllib.request.Request(VALIDATOR, json.dumps({'jsonrpc': '2.0', 'id': 1, 'method': method, 'params': params}).encode(),
                                         {'Content-Type': 'application/json'})
        try:
            with urllib.request.urlopen(request, timeout=60) as response:
                return json.load(response)['result']
        except urllib.error.HTTPError as error:
            if error.code != 429 or attempt == 5:
                raise
            time.sleep(5 * (attempt + 1))


def signatures(address):
    return [x['signature'] for x in rpc('getSignaturesForAddress', [address, {'limit': 1000, 'commitment': 'confirmed'}])]


def holdings(owner):
    accounts = rpc('getTokenAccountsByOwner', [owner, {'programId': TOKEN_PROGRAM}, {'encoding': 'jsonParsed', 'commitment': 'confirmed'}])
    return {a['account']['data']['parsed']['info']['mint']: a['account']['data']['parsed']['info']['tokenAmount']['amount']
            for a in accounts['value']}


def confirmed(signature):
    for _ in range(30):
        status = rpc('getSignatureStatuses', [[signature], {'searchTransactionHistory': True}])['value'][0]
        if status and status.get('confirmationStatus') in ('confirmed', 'finalized'):
            return status.get('err') is None
        time.sleep(2)
    return False


def check(name, passed, detail=''):
    results.append((name, passed))
    print(f'PROOF|{name}|{"PASS" if passed else "FAIL"}|{detail}', flush=True)


def docker(*arguments, timeout=600):
    done = subprocess.run(['docker', *arguments], capture_output=True, text=True, timeout=timeout)
    if done.returncode:
        raise RuntimeError(f'docker {arguments[0]} failed: {done.stderr[-600:]}')
    return done.stdout.strip()


def mongo(script):
    return docker('exec', MONGO_NAME, 'mongosh', '--quiet', '--port', str(MONGO_PORT), '--eval', script, timeout=60)


def redis(*arguments):
    return docker('exec', REDIS_NAME, 'redis-cli', *arguments, timeout=60)


def until(what, attempt, seconds=120):
    deadline = time.monotonic() + seconds
    while True:
        try:
            if attempt() is not False:
                return
        except (RuntimeError, OSError):
            pass
        if time.monotonic() > deadline:
            raise RuntimeError(what + ' did not become ready')
        time.sleep(2)


def call(path, body=None, token=None, timeout=420):
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(API + path, None if body is None else json.dumps(body).encode(), headers)
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            status, text = response.status, response.read().decode()
    except urllib.error.HTTPError as error:
        status, text = error.code, error.read().decode()
    try:
        return status, json.loads(text)
    except ValueError:
        return status, {'raw': text[:500]}


def find(document, key):
    """The first value of a key anywhere in a reply, whatever its casing: the API wraps results at different depths."""
    if isinstance(document, dict):
        for name, value in document.items():
            if name.lower() == key.lower() and value not in (None, '', NO_ID):
                return value
        document = list(document.values())
    if isinstance(document, list):
        for item in document:
            value = find(item, key)
            if value is not None:
                return value
    return None


def avatar(database, wizard):
    """Registers a made-up avatar, verifies it through the API and, for a Wizard, sets the role in the local database."""
    tag = 'proof' + secrets.token_hex(5)
    account = {'username': tag, 'email': tag + '@proof.invalid', 'password': 'Owned!' + secrets.token_hex(16)}
    status, reply = call('/api/avatar/register', {
        'title': 'Mx', 'firstName': 'Proof', 'lastName': 'Account', 'avatarType': 'User', 'email': account['email'],
        'username': tag, 'password': account['password'], 'confirmPassword': account['password'], 'acceptTerms': True,
        'suppressVerificationEmail': True})
    select = f'const c=db.getSiblingDB("{database}").Avatar;const a=c.findOne({{Email:"{account["email"]}"}});'
    token = mongo(select + 'print(a ? a.VerificationToken : "")')
    if status != 200 or not token:
        raise RuntimeError(f'register failed: {status} {str(reply)[:400]}')
    call('/api/avatar/verify-email?token=' + token)
    if wizard:
        mongo(select + 'const v=a.AvatarType.Value;c.updateOne({_id:a._id},{$set:{"AvatarType.Value":typeof v==="string"?"Wizard":0}})')
    status, reply = call('/api/avatar/authenticate', {'username': account['username'], 'password': account['password']})
    account.update(id=find(reply, 'avatarId') or find(reply, 'id'), token=find(reply, 'jwtToken'), type=find(reply, 'avatarType'))
    if not account['token']:
        raise RuntimeError(f'sign-in failed: {status} {str(reply)[:400]}')
    return account


def order(wallet):
    identifier = 'proof-' + secrets.token_hex(8)
    record = {'orderId': identifier, 'status': 'paid', 'tier': 'supporter', 'wallet': wallet,
              'email': f'buyer-{secrets.token_hex(5)}@proof.invalid', 'signature': 'PROOF-NO-PAYMENT', 'priceSOL': 0}
    redis('SET', 'test:order:' + identifier, json.dumps(record))
    return identifier


def run_site(arguments, platform, collection, order_id, body=None, mode='mint', treasury=None):
    """One call of the site; how long a mint takes is logged."""
    started = time.monotonic()
    environment = {**os.environ, 'TEST_MODE': 'true', 'REDIS_URL': f'redis://127.0.0.1:{REDIS_PORT}',
                   'OASIS_API_URL_TEST': API, 'OASIS_AVATAR_USERNAME_TEST': platform['username'],
                   'OASIS_AVATAR_PASSWORD_TEST': platform['password'], 'OASIS_AVATAR_ID_TEST': str(platform['id']),
                   'COLLECTION_PUBLIC_KEY_TEST': collection, 'EMAIL_FROM': 'proof@proof.invalid', 'RESEND_API_KEY': 'stubbed',
                   'ADMIN_PASSWORD': ADMIN_PASSWORD, 'SALES_PAUSED': 'false', 'MINT_OPEN': 'true',
                   'PROOF_SOLANA_URL': VALIDATOR, 'OWNER_NOTIFICATION_EMAIL': OWNER}
    if treasury:
        environment['TREASURY_WALLET_SOL'] = treasury
    driver = Path(__file__).with_name('founders_mint_proof_driver.js')
    done = subprocess.run(['node', str(driver), str(arguments.site), mode,
                           json.dumps(body if body is not None else {'orderId': order_id})], capture_output=True, text=True,
                          env=environment, timeout=900, encoding='utf-8', errors='replace')
    with (arguments.work / 'site.log').open('a', encoding='utf-8') as log:
        log.write(f'--- {order_id}\n{done.stdout}\n{done.stderr}\n')
    lines = [x for x in done.stdout.splitlines() if x.startswith('PROOF-ANSWERS ')]
    if done.returncode or not lines:
        raise RuntimeError('the site handler did not finish: ' + done.stderr[-800:])
    answer = json.loads(lines[-1].split(' ', 1)[1])
    if mode == 'mint' and body is None:
        print(f'PROOF|mint call took|{time.monotonic() - started:.1f} s|{order_id}', flush=True)
    return answer, json.loads(redis('GET', 'test:order:' + order_id)) if order_id else None


def buyer_emails(answer):
    return [to for to in answer['emailedTo'] if to != OWNER]


def sol_payment(arguments, platform, collection, treasury, commitment='finalized'):
    """An order made by the site and paid on chain by a throwaway buyer wallet; the site is not told yet.
    With commitment 'confirmed' the payment is returned before it is finalized."""
    buyer = new_keypair()
    rpc('requestAirdrop', [buyer['public'], 100_000_000_000])
    until('the buyer airdrop', lambda: rpc('getBalance', [buyer['public'], {'commitment': 'finalized'}])['value'] > 0)
    answer, _ = run_site(arguments, platform, collection, None, {
        'wallet': buyer['public'], 'tier': 'supporter', 'email': f'buyer-{secrets.token_hex(5)}@proof.invalid'},
        mode='create-sol', treasury=treasury)
    order_id = answer['body'].get('orderId')
    if not order_id:
        raise RuntimeError(f'create-sol-order: {answer["status"]} {answer["body"]}')
    paid, _ = run_site(arguments, platform, collection, None, {
        'secret': list(decode58(buyer['private'])), 'treasury': treasury, 'lamports': answer['body']['lamports'],
        'orderId': order_id, 'commitment': commitment}, mode='pay')
    return buyer['public'], order_id, paid['body']['signature']


def minted_to_buyer(arguments, platform, collection, wallet, order_id):
    answer, record = run_site(arguments, platform, collection, order_id)
    held = [address for address, amount in holdings(wallet).items() if amount == '1']
    passed = record['status'] == 'minted' and bool(record.get('mintTx')) and bool(record.get('sendTx')) and len(held) == 1
    return passed, (f'{answer["status"]} status={record["status"]} mint={record.get("mintTx")} send={record.get("sendTx")} '
                    f'wallet={wallet} nft={",".join(held)} error={record.get("lastMintError") or record.get("mintUnknownReason")}')


def sol_payment_scenarios(arguments, platform, collection):
    treasury = new_keypair()['public']
    wallet, order_id, signature = sol_payment(arguments, platform, collection, treasury)
    answer, record = run_site(arguments, platform, collection, order_id, {'orderId': order_id, 'signature': signature},
                              mode='verify-sol')
    check('a real SOL payment is verified by the site', answer['status'] == 200 and record['status'] == 'paid'
          and record.get('signature') == signature, f'{answer["status"]} {answer["body"]} signature={signature}')
    check('the SOL-paid order mints and the buyer wallet holds the NFT',
          *minted_to_buyer(arguments, platform, collection, wallet, order_id))

    closed_tab(arguments, platform, collection, reported=False)
    closed_tab(arguments, platform, collection, reported=True)


def closed_tab(arguments, platform, collection, reported):
    """The buyer's tab closes. Either the site never heard of the payment (the job finds it in the history), or the page
    reported it once while it was not final, and never again."""
    route = 'reported once before it was final' if reported else 'never reported, found in the history'
    treasury = new_keypair()['public']
    wallet, order_id, signature = sol_payment(arguments, platform, collection, treasury,
                                              'confirmed' if reported else 'finalized')
    if reported:
        answer, record = run_site(arguments, platform, collection, order_id,
                                  {'orderId': order_id, 'signature': signature}, mode='verify-sol')
        check('a payment that is not final yet is answered 202 and the order stays pending',
              answer['status'] == 202 and record['status'] == 'pending', f'{answer["status"]} {answer["body"]}')
        until('the payment to be final', lambda: rpc('getSignatureStatuses', [[signature]])['value'][0]
              ['confirmationStatus'] == 'finalized')
    node_signatures = signatures(arguments.node_wallet)
    redis('DEL', 'test:reconcile:lock')
    answer, record = run_site(arguments, platform, collection, order_id, {}, mode='reconcile')
    time.sleep(20)
    check(f'the job settles a payment {route}, and mints nothing', answer['status'] == 200
          and record['status'] == 'paid' and record.get('signature') == signature and not record.get('mintTx')
          and signatures(arguments.node_wallet) == node_signatures and not holdings(wallet),
          f'{answer["status"]} status={record["status"]} signature={record.get("signature")} paid={signature}')
    check(f'the order the job settled ({route}) then mints normally',
          *minted_to_buyer(arguments, platform, collection, wallet, order_id))


def shop_open(arguments, platform, collection):
    redis('DEL', 'test:mint_account_ok', 'test:mint_account_ok:lock')
    answer, _ = run_site(arguments, platform, collection, None, {}, mode='config')
    return answer['status'] == 200 and answer['body'].get('mintOpen'), answer


def use_lists(dna, lists, work):
    """The given provider lists, with real addresses only for the stores this run owns (MongoDB, the validator relay and
    files under the work folder). Every other provider is pointed at a closed local port and given no credential."""
    import re
    storage = dna['OASIS']['StorageProviders']
    for name, settings in storage.items():
        if not isinstance(settings, dict) or name in ('MongoDBOASIS', 'SolanaOASIS'):
            continue
        for key_name, value in settings.items():
            if not isinstance(value, str):
                continue
            if re.search('PrivateKey|Mnemonic|Secret|Password|Token$|ApiKey|AccountKey|AuthKey|AccessKey', key_name):
                settings[key_name] = ''
            elif re.search('ConnectionString|LocalAddress|Endpoint|URI|Url|LookUpIPFSAddress|ConsensusNodes|PodRoot', key_name) and value:
                settings[key_name] = 'http://127.0.0.1:1'
    # Made-up sign-in details so it registers, as it does where it is configured, and is then unreachable.
    storage['Neo4jOASIS'].update(ConnectionString='bolt://127.0.0.1:1', Username='neo4j', Password='made-up')
    storage['SQLLiteDBOASIS']['ConnectionString'] = f'Data Source={(work / "proof.db").resolve().as_posix()}'
    storage['SQLLiteDBOASIS']['NativeImportConnectionString'] = storage['SQLLiteDBOASIS']['ConnectionString']
    storage['LocalFileOASIS']['FilePath'] = (work / 'local-file.json').resolve().as_posix()
    storage['LocalFileOASIS']['StorageDirectory'] = (work / 'local-files').resolve().as_posix()
    dna['OASIS']['HyperDriveMode'] = lists['HyperDriveMode']
    storage.update(lists['StorageProviders'])
    dna['OASIS']['OASISHyperDriveConfig'].update(lists['OASISHyperDriveConfig'])
    hyperdrive = lists['OASISHyperDriveConfig']
    print(f'PROOF|provider lists|{lists["HyperDriveMode"]}|SolanaOASIS in the HyperDrive lists: '
          f'{"SolanaOASIS" in hyperdrive["EnabledProviders"] + hyperdrive["AutoFailoverProviders"]}', flush=True)


def buyers_stay_off_the_chain(arguments, database):
    """Each buyer's account is in MongoDB, and nothing that identifies a buyer was in any request to Solana."""
    import uuid
    accounts = json.loads(mongo(f'print(JSON.stringify(db.getSiblingDB("{database}").Avatar.find({{Email:/^buyer-/}}).toArray()'
                                '.map(a=>({email:a.Email,username:a.Username,id:a.HolonId&&a.HolonId.buffer?Buffer.from(a.HolonId.buffer).toString("hex"):String(a.HolonId||"").replace(/-/g,"")}))))'))
    sent = bytearray()
    for body in chain_requests:
        sent += body
        request = json.loads(body)
        if isinstance(request, dict) and request.get('method') in ('sendTransaction', 'simulateTransaction'):
            options = request['params'][1] if len(request['params']) > 1 else {}
            encoded = request['params'][0]
            sent += base64.b64decode(encoded) if options.get('encoding') == 'base64' else decode58(encoded)
    marks = []
    for account in accounts:
        marks += [value.encode() for value in (account['email'], account['username']) if value]
        if len(account['id']) == 32:
            identifier = uuid.UUID(account['id'])
            marks += [str(identifier).encode(), identifier.hex.encode(), identifier.bytes, identifier.bytes_le]
    found = sum(1 for mark in marks if mark in sent)
    check('buyer accounts are in MongoDB and nothing identifying them went to Solana', bool(accounts) and not found,
          f'buyerAccounts={len(accounts)} chainRequests={len(chain_requests)} identifiersSearched={len(marks)} found={found}')
    copies = {str(path.relative_to(arguments.work)): sum(a['email'].encode() in path.read_bytes() for a in accounts)
              for path in arguments.work.rglob('*') if path.is_file() and path.suffix in ('.db', '.db-wal', '.json')
              and path.name != 'collection.json'}
    print(f'PROOF|buyer emails found in other local stores|{json.dumps(copies)}|production replicates to SQLite', flush=True)


def scenarios(arguments, key, database):
    wizard, ordinary, other = avatar(database, True), avatar(database, False), avatar(database, False)
    stored = mongo(f'print(JSON.stringify(db.getSiblingDB("{database}").Avatar.findOne({{Email:"{wizard["email"]}"}}).AvatarType))')
    check('made-up platform account is stored as a Wizard', '"Value":0' in stored or '"Wizard"' in stored,
          f'stored={stored} sign-in reply={wizard["type"]}')

    opened, answer = shop_open(arguments, wizard, 'unused')
    check('the shop is open with a Wizard mint account', opened is True, f'{answer["status"]} mintOpen={answer["body"].get("mintOpen")}')
    opened, answer = shop_open(arguments, ordinary, 'unused')
    check('the shop stays closed with an ordinary mint account', opened is False, f'{answer["status"]} mintOpen={answer["body"].get("mintOpen")}')

    status, reply = call('/api/nft/mint-on-chain-collection-nft', {
        'title': 'Proof collection', 'description': 'Throwaway proof collection', 'symbol': 'PROOF',
        'jsonMetaDataURL': 'https://gateway.irys.xyz/7qVgd4m7d9hWAsbyV6yyjZYCXAtFskuMkvN1zDWfXSJw', 'initialSize': 0,
        'onChainProvider': 'SolanaOASIS', 'offChainProvider': 'MongoDBOASIS', 'nftOffChainMetaType': 'ExternalJSONURL',
        'nftStandardType': 'SPL', 'numberToMint': 1, 'waitTillNFTMinted': True, 'waitForNFTToMintInSeconds': 120,
        'sendToAddressAfterMinting': new_keypair()['public'], 'waitTillNFTSent': True}, wizard['token'])
    (arguments.work / 'collection.json').write_text(json.dumps(reply)[:200000], encoding='utf-8')
    collection = find(reply, 'nftTokenAddress') or find(reply, 'collectionPublicKey') or find(reply, 'mintAccount')
    check('throwaway collection made by the Wizard', status == 200 and bool(collection), f'{status} {collection}')
    if not collection:
        return

    wallet = new_keypair()['public']
    order_id = order(wallet)
    answer, record = run_site(arguments, wizard, collection, order_id)
    mint, send = record.get('mintTx'), record.get('sendTx')
    check('paid order is minted with both transaction ids', record['status'] == 'minted' and bool(mint) and bool(send),
          f'{answer["status"]} status={record["status"]} emails={len(buyer_emails(answer))} mint={mint} send={send} '
          f'error={record.get("lastMintError") or record.get("mintUnknownReason")}')
    check('both transactions succeeded on chain', bool(mint) and bool(send) and confirmed(mint) and confirmed(send))
    held = [address for address, amount in holdings(wallet).items() if amount == '1']
    check('the buyer wallet holds the NFT on chain', len(held) == 1, f'wallet={wallet} nft={",".join(held)}')

    before = signatures(key['public'])
    answer, again = run_site(arguments, wizard, collection, order_id)
    time.sleep(20)
    check('a second call mints nothing more', answer['body'].get('alreadyMinted') is True
          and signatures(key['public']) == before and again.get('mintTx') == mint, f'{answer["status"]} {answer["body"]}')

    sol_payment_scenarios(arguments, wizard, collection)

    wallet = new_keypair()['public']
    order_id = order(wallet)
    refused_wallets.add(wallet)
    answer, record = run_site(arguments, wizard, collection, order_id)
    time.sleep(20)
    check('a send that fails after the mint leaves the order mint_unknown with the mint transaction and no buyer email',
          record['status'] == 'mint_unknown' and bool(record.get('mintTx')) and not record.get('sendTx')
          and not buyer_emails(answer) and OWNER in answer['emailedTo'] and not holdings(wallet),
          f'{answer["status"]} status={record["status"]} mintTx={record.get("mintTx")} emails={len(buyer_emails(answer))} ownerTold={OWNER in answer["emailedTo"]} '
          f'reason={record.get("mintUnknownReason")}')
    before = signatures(key['public'])
    answer, record = run_site(arguments, wizard, collection, order_id,
                              {'action': 'retry-mint', 'password': ADMIN_PASSWORD, 'orderId': order_id})
    check('the admin retry of that order is refused and mints nothing', answer['status'] == 409
          and signatures(key['public']) == before, f'{answer["status"]} {answer["body"]}')
    refused_wallets.discard(wallet)

    wallet = new_keypair()['public']
    order_id = order(wallet)
    before = signatures(key['public'])
    answer, record = run_site(arguments, ordinary, collection, order_id)
    time.sleep(20)
    check('a non-Wizard platform account is refused and nothing is minted', record['status'] == 'paid'
          and not record.get('mintTx') and not holdings(wallet) and signatures(key['public']) == before,
          f'{answer["status"]} status={record["status"]} reason={record.get("lastMintError") or answer["body"]}')

    shared_wallet(arguments, wizard, other, collection, database)


def linked(database, wallet):
    """Every avatar that has this address, with whether OASIS holds a private key for it (never the key itself)."""
    return json.loads(mongo(f'const out=db.getSiblingDB("{database}").Avatar.find().toArray().map(a=>{{const hits=[];'
                            f'(function walk(x){{if(x&&typeof x==="object"){{if(x.WalletAddress==="{wallet}")hits.push(x);'
                            'Object.values(x).forEach(walk)}})(a.ProviderWallets);'
                            'return {email:a.Email,version:a.Version,list:JSON.stringify(a.ProviderWallets),'
                            'links:hits.length,proven:hits.some(w=>!!w.PrivateKey)}}).filter(a=>a.links>0);'
                            'print(JSON.stringify(out.map(a=>({email:a.email,version:a.version,links:a.links,proven:a.proven,'
                            'fingerprint:require("crypto").createHash("sha256").update(a.list).digest("hex")}))))'))


def shared_wallet(arguments, wizard, other, collection, database):
    """An address another avatar has linked proves nothing, so the NFT goes where the buyer asked (a gift or a shared
    wallet). The other account must be untouched and neither link may count as proven control."""
    wallet = new_keypair()['public']
    status, reply = call('/api/keys/link-provider-wallet-address-to-avatar-by-id',
                         {'WalletId': NO_ID, 'AvatarId': other['id'], 'ProviderType': 'SolanaOASIS', 'WalletAddress': wallet},
                         other['token'])
    check('the other avatar linked the wallet first', status == 200 and find(reply, 'isError') in (None, False), str(status))
    before = linked(database, wallet)
    order_id = order(wallet)
    passed, detail = minted_to_buyer(arguments, wizard, collection, wallet, order_id)
    check('an address another avatar has linked still gets the NFT', passed, detail)
    after = linked(database, wallet)
    others = [a for a in after if a['email'] == other['email']]
    check('the other avatar record and wallets are unchanged', len(before) == 1 and others == before,
          f'before={before} after={others}')
    buyers = [a for a in after if a['email'] != other['email']]
    check('the address link counts as proven control on neither account', len(buyers) == 1
          and not any(a['proven'] for a in after), f'accounts={len(after)} proven={[a["proven"] for a in after]}')


def main():
    parser = argparse.ArgumentParser()
    for name in ('--release', '--site', '--work'):
        parser.add_argument(name, type=Path, required=True)
    parser.add_argument('--provider-lists', type=Path, required=True,
                        help='JSON with HyperDriveMode and the StorageProviders and OASISHyperDriveConfig lists to prove')
    parser.add_argument('--admission', type=Path,
                        help='PREPARED_STORAGE_ADMISSION_JSON to boot the passive way with the sandbox on; else an ordinary boot')
    parser.add_argument('--omit-query-source', help='leave this provider out of the admission query sources')
    arguments = parser.parse_args()
    from qualify_web4_combined_startup import configuration
    key = new_keypair()
    arguments.node_wallet = key['public']
    published = next(arguments.release.resolve().glob('ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/bin/Release/net*'))
    arguments.work.mkdir(parents=True, exist_ok=True)

    marker = 'founders_proof_' + secrets.token_hex(4)
    environment = configuration(arguments.release.resolve(), MONGO, marker, 'cql-api')
    # The startup harness this borrows from makes up its own admission and turns the sandbox on; use the given shape.
    del environment['PREPARED_STORAGE_ADMISSION_JSON']
    if arguments.admission:
        admission = json.loads(arguments.admission.read_text(encoding='utf-8-sig'))
        if arguments.omit_query_source:
            admission['queryOnlyProviders'].remove(arguments.omit_query_source)
            admission['queryTariffs'] = [t for t in admission['queryTariffs'] if t['provider'] != arguments.omit_query_source]
        environment['PREPARED_STORAGE_ADMISSION_JSON'] = json.dumps(admission, separators=(',', ':'))
    # Only local services: web requests to anywhere else go to a closed port.
    environment.update(HTTP_PROXY='http://127.0.0.1:1', HTTPS_PROXY='http://127.0.0.1:1', NO_PROXY='127.0.0.1,localhost')
    dna = json.loads(environment['OASIS_DNA_JSON'])
    dna['OASIS']['Sandbox']['Enabled'] = bool(arguments.admission)
    print(f'PROOF|boot|{"passive (admitted storage), sandbox on" if arguments.admission else "ordinary"}|'
          f'omitted query source: {arguments.omit_query_source}', flush=True)
    dna['OASIS']['StorageProviders']['SolanaOASIS'] = {'ConnectionString': RELAY, 'PrivateKey': key['private'],
                                                      'PublicKey': key['public'], 'WalletMnemonicWords': ''}
    dna['OASIS']['Security']['RateLimiting'] = {'Enabled': False}
    use_lists(dna, json.loads(arguments.provider_lists.read_text(encoding='utf-8-sig')), arguments.work)
    environment.update(OASIS_DNA_JSON=json.dumps(dna), PORT='18080', ASPNETCORE_URLS=API)
    settings = published / 'OASIS_DNA.json'
    original = settings.read_bytes() if settings.exists() else None

    pulled, api = [], None
    relay = ThreadingHTTPServer(('127.0.0.1', RELAY_PORT), Relay)
    threading.Thread(target=relay.serve_forever, daemon=True).start()
    threading.Thread(target=watch_memory, daemon=True).start()
    try:
        for image in (VALIDATOR_IMAGE, 'mongo:8.0.15', 'redis:7.4-alpine'):
            if subprocess.run(['docker', 'image', 'inspect', image], capture_output=True).returncode:
                docker('pull', '-q', image)
                pulled.append(image)
        docker('run', '-d', '--name', MONGO_NAME, '--label', 'owner=founders-proof', '--memory', '768m',
               '-p', f'127.0.0.1:{MONGO_PORT}:{MONGO_PORT}', 'mongo:8.0.15', '--port', str(MONGO_PORT), '--replSet', 'proofRs',
               '--bind_ip_all', '--wiredTigerCacheSizeGB', '0.25')
        docker('run', '-d', '--name', REDIS_NAME, '--label', 'owner=founders-proof', '--memory', '128m',
               '-p', f'127.0.0.1:{REDIS_PORT}:6379', 'redis:7.4-alpine')
        docker('run', '-d', '--name', VALIDATOR_NAME, '--label', 'owner=founders-proof', '--memory', '2g',
               '--ulimit', 'nofile=1000000:1000000', '-p', '127.0.0.1:8899:8899', '-p', '127.0.0.1:8900:8900', '--entrypoint', 'solana-test-validator',
               VALIDATOR_IMAGE, '--reset', '--ledger', '/tmp/ledger', '--limit-ledger-size', '10000', '--bind-address', '0.0.0.0',
               '--url', CLONE_FROM, '--clone-upgradeable-program', TOKEN_METADATA_PROGRAM)
        try:
            until('the validator', lambda: rpc('getHealth', []) == 'ok', 180)
        except RuntimeError:
            logs = subprocess.run(['docker', 'logs', '--tail', '40', VALIDATOR_NAME], capture_output=True, text=True)
            raise RuntimeError('The private validator did not start. It reads the token metadata program from '
                               f'{CLONE_FROM} at start, so check that download first. Its last output:\n{logs.stdout}{logs.stderr}')
        rpc('requestAirdrop', [key['public'], 20_000_000_000])
        until('the airdrop', lambda: rpc('getBalance', [key['public'], {'commitment': 'confirmed'}])['value'] > 0)
        print(f'PROOF|node wallet|{key["public"]}|funded on the private validator', flush=True)
        until('MongoDB', lambda: mongo('db.adminCommand({ping:1})'))
        mongo(f'rs.initiate({{_id:"proofRs",members:[{{_id:0,host:"127.0.0.1:{MONGO_PORT}"}}]}})')
        until('the replica set', lambda: mongo('if(!db.hello().isWritablePrimary) quit(1)'))

        settings.write_text(environment['OASIS_DNA_JSON'], encoding='utf-8')
        with (arguments.work / 'web4.log').open('w') as log:
            api = subprocess.Popen(['dotnet', 'NextGenSoftware.OASIS.API.ONODE.WebAPI.dll'], cwd=published,
                                   env={**os.environ, **environment}, stdout=log, stderr=subprocess.STDOUT)

            def ready():
                if api.poll() is not None:
                    raise SystemExit('WEB4 did not start: see ' + str(arguments.work / 'web4.log'))
                return call('/api/health', timeout=5)[0] == 200

            until('WEB4', ready, 240)
            mongo(f'db.getSiblingDB("{marker}_avatars").setProfilingLevel(2)')
            try:
                scenarios(arguments, key, marker + '_avatars')
                buyers_stay_off_the_chain(arguments, marker + '_avatars')
            finally:
                errors = mongo(f'db.getSiblingDB("{marker}_avatars").system.profile.find({{errMsg:{{$exists:true}}}},'
                               '{_id:0,op:1,ns:1,errName:1,errMsg:1,ts:1}).limit(20).forEach(x=>print(JSON.stringify(x)))')
                print('PROOF|database errors|' + (errors[:3000] or 'none'), flush=True)
    finally:
        if api and api.poll() is None:
            api.terminate()
            api.wait(timeout=60)
        if original is None:
            settings.unlink(missing_ok=True)
        else:
            settings.write_bytes(original)
        relay.shutdown()
        subprocess.run(['docker', 'rm', '-f', '-v', MONGO_NAME, REDIS_NAME, VALIDATOR_NAME], capture_output=True)
        for image in pulled:
            subprocess.run(['docker', 'rmi', image], capture_output=True)
        print('PROOF|cleanup|containers and volumes removed; images pulled by this run removed', flush=True)

    failed = [name for name, passed in results if not passed]
    if failed or not results:
        raise SystemExit('Mint proof FAILED: ' + '; '.join(failed or ['no check ran']))
    print(f'PROOF|all {len(results)} checks passed')


if __name__ == '__main__':
    main()
