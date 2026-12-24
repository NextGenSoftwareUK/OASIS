"""Prove a Founders mint end to end on Solana devnet, using only this PC and throwaway data.

A built WEB4 (Release) runs on 127.0.0.1 with its own MongoDB container, the Founders site's real mint handler runs
against it with its own Redis container, and the chain is read back from devnet. No Stripe call is made (the orders are
written as paid), no email is sent, and no key or database from any environment is used.

Usage:
  python Scripts/TestHosts/prove_founders_mint_devnet.py --new-key <key.json>     make a throwaway node key, then fund it
  python Scripts/TestHosts/prove_founders_mint_devnet.py --key <key.json> --release <checkout built in Release> \
      --site <NFTFoundersLandingPage copy with node_modules> --work <empty folder for logs>

Requires Docker running, node, and the Python 'cryptography' package. The key file holds only a devnet key; delete it
after the run. Containers are removed when the script ends.
"""
import argparse, json, os, secrets, subprocess, sys, time, urllib.error, urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

DEVNET = 'https://api.devnet.solana.com'
API = 'http://127.0.0.1:18080'
MONGO_PORT, REDIS_PORT = 27031, 16379
MONGO_NAME, REDIS_NAME = 'founders-proof-mongo', 'founders-proof-redis'
MONGO = f'mongodb://127.0.0.1:{MONGO_PORT}/?replicaSet=proofRs&serverSelectionTimeoutMS=5000'
ALPHABET = '123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz'
TOKEN_PROGRAM = 'TokenkegQfeZyiNwAJbNbGKPFXCWuBvf9Ss623VQ5DA'
NO_ID = '00000000-0000-0000-0000-000000000000'
results = []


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


def rpc(method, params):
    for attempt in range(6):
        request = urllib.request.Request(DEVNET, json.dumps({'jsonrpc': '2.0', 'id': 1, 'method': method, 'params': params}).encode(),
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


def run_site(arguments, platform, collection, order_id):
    environment = {**os.environ, 'TEST_MODE': 'true', 'REDIS_URL': f'redis://127.0.0.1:{REDIS_PORT}',
                   'OASIS_API_URL_TEST': API, 'OASIS_AVATAR_USERNAME_TEST': platform['username'],
                   'OASIS_AVATAR_PASSWORD_TEST': platform['password'], 'OASIS_AVATAR_ID_TEST': str(platform['id']),
                   'COLLECTION_PUBLIC_KEY_TEST': collection, 'EMAIL_FROM': 'proof@proof.invalid', 'RESEND_API_KEY': 'stubbed'}
    environment.pop('OWNER_NOTIFICATION_EMAIL', None)
    driver = Path(__file__).with_name('founders_mint_proof_driver.js')
    done = subprocess.run(['node', str(driver), str(arguments.site), order_id, '1'], capture_output=True, text=True,
                          env=environment, timeout=900, encoding='utf-8', errors='replace')
    with (arguments.work / 'site.log').open('a', encoding='utf-8') as log:
        log.write(f'--- {order_id}\n{done.stdout}\n{done.stderr}\n')
    lines = [x for x in done.stdout.splitlines() if x.startswith('PROOF-ANSWERS ')]
    if done.returncode or not lines:
        raise RuntimeError('the site handler did not finish: ' + done.stderr[-800:])
    return json.loads(lines[-1].split(' ', 1)[1])['answers'][0], json.loads(redis('GET', 'test:order:' + order_id))


def scenarios(arguments, key, database):
    wizard, ordinary, other = avatar(database, True), avatar(database, False), avatar(database, False)
    stored = mongo(f'print(JSON.stringify(db.getSiblingDB("{database}").Avatar.findOne({{Email:"{wizard["email"]}"}}).AvatarType))')
    check('made-up platform account is stored as a Wizard', '"Value":0' in stored or '"Wizard"' in stored,
          f'stored={stored} sign-in reply={wizard["type"]}')

    status, reply = call('/api/nft/mint-on-chain-collection-nft', {
        'title': 'Proof collection', 'description': 'Throwaway devnet collection', 'symbol': 'PROOF',
        'jsonMetaDataURL': 'https://gateway.irys.xyz/7qVgd4m7d9hWAsbyV6yyjZYCXAtFskuMkvN1zDWfXSJw', 'initialSize': 0,
        'onChainProvider': 'SolanaOASIS', 'offChainProvider': 'MongoDBOASIS', 'nftOffChainMetaType': 'ExternalJSONURL',
        'nftStandardType': 'SPL', 'numberToMint': 1, 'waitTillNFTMinted': True, 'waitForNFTToMintInSeconds': 120}, wizard['token'])
    (arguments.work / 'collection.json').write_text(json.dumps(reply)[:200000], encoding='utf-8')
    collection = find(reply, 'nftTokenAddress') or find(reply, 'collectionPublicKey') or find(reply, 'mintAccount')
    check('throwaway devnet collection made by the Wizard', status == 200 and bool(collection), f'{status} {collection}')
    if not collection:
        return

    wallet = new_keypair()['public']
    order_id = order(wallet)
    answer, record = run_site(arguments, wizard, collection, order_id)
    mint, send = record.get('mintTx'), record.get('sendTx')
    check('paid order is minted with both transaction ids', record['status'] == 'minted' and bool(mint) and bool(send),
          f'{answer["status"]} status={record["status"]} mint={mint} send={send} '
          f'error={record.get("lastMintError") or record.get("mintUnknownReason")}')
    check('both transactions succeeded on devnet', bool(mint) and bool(send) and confirmed(mint) and confirmed(send))
    held = [address for address, amount in holdings(wallet).items() if amount == '1']
    check('the buyer wallet holds the NFT on devnet', len(held) == 1, f'wallet={wallet} nft={",".join(held)}')

    before = signatures(key['public'])
    answer, again = run_site(arguments, wizard, collection, order_id)
    time.sleep(20)
    check('a second call mints nothing more', answer['body'].get('alreadyMinted') is True
          and signatures(key['public']) == before and again.get('mintTx') == mint, f'{answer["status"]} {answer["body"]}')

    for name, platform, holder in [
            ('a non-Wizard platform account is refused and nothing is minted', ordinary, None),
            ('a wallet belonging to another avatar is refused and nothing is minted', wizard, other)]:
        wallet = new_keypair()['public']
        if holder:
            status, reply = call('/api/keys/link-provider-wallet-address-to-avatar-by-id', {
                'WalletId': NO_ID, 'AvatarId': holder['id'], 'ProviderType': 'SolanaOASIS', 'WalletAddress': wallet}, holder['token'])
            check('the other avatar linked the wallet first', status == 200 and find(reply, 'isError') in (None, False), str(status))
        order_id = order(wallet)
        before = signatures(key['public'])
        answer, record = run_site(arguments, platform, collection, order_id)
        time.sleep(20)
        check(name, record['status'] == 'paid' and not record.get('mintTx') and not holdings(wallet)
              and signatures(key['public']) == before,
              f'{answer["status"]} status={record["status"]} reason={record.get("lastMintError") or answer["body"]}')


def main():
    parser = argparse.ArgumentParser()
    for name in ('--new-key', '--key', '--release', '--site', '--work'):
        parser.add_argument(name, type=Path)
    arguments = parser.parse_args()
    if arguments.new_key:
        key = new_keypair()
        arguments.new_key.write_text(json.dumps(key), encoding='utf-8')
        print('Fund this devnet wallet at https://faucet.solana.com :', key['public'])
        return
    if not all((arguments.key, arguments.release, arguments.site, arguments.work)):
        parser.error('--key, --release, --site and --work are all required')

    from qualify_web4_combined_startup import configuration
    key = json.loads(arguments.key.read_text(encoding='utf-8'))
    balance = rpc('getBalance', [key['public'], {'commitment': 'confirmed'}])['value'] / 1e9
    print(f'PROOF|node wallet|{key["public"]}|{balance} SOL', flush=True)
    if balance < 0.2:
        raise SystemExit('The node wallet needs at least 0.2 devnet SOL. Fund it at https://faucet.solana.com')
    published = next(arguments.release.resolve().glob('ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/bin/Release/net*'))
    arguments.work.mkdir(parents=True, exist_ok=True)

    marker = 'founders_proof_' + secrets.token_hex(4)
    environment = configuration(arguments.release.resolve(), MONGO, marker, 'cql-api')
    dna = json.loads(environment['OASIS_DNA_JSON'])
    dna['OASIS']['StorageProviders']['SolanaOASIS'] = {'ConnectionString': DEVNET, 'PrivateKey': key['private'],
                                                      'PublicKey': key['public'], 'WalletMnemonicWords': ''}
    dna['OASIS']['Security']['RateLimiting'] = {'Enabled': False}
    environment.update(OASIS_DNA_JSON=json.dumps(dna), PORT='18080', ASPNETCORE_URLS=API)
    settings = published / 'OASIS_DNA.json'
    original = settings.read_bytes() if settings.exists() else None

    pulled, api = [], None
    try:
        for image in ('mongo:8.0.15', 'redis:7.4-alpine'):
            if subprocess.run(['docker', 'image', 'inspect', image], capture_output=True).returncode:
                docker('pull', '-q', image)
                pulled.append(image)
        docker('run', '-d', '--name', MONGO_NAME, '--label', 'owner=founders-proof', '--memory', '768m',
               '-p', f'127.0.0.1:{MONGO_PORT}:{MONGO_PORT}', 'mongo:8.0.15', '--port', str(MONGO_PORT), '--replSet', 'proofRs',
               '--bind_ip_all', '--wiredTigerCacheSizeGB', '0.25')
        docker('run', '-d', '--name', REDIS_NAME, '--label', 'owner=founders-proof', '--memory', '128m',
               '-p', f'127.0.0.1:{REDIS_PORT}:6379', 'redis:7.4-alpine')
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
            scenarios(arguments, key, marker + '_avatars')
    finally:
        if api and api.poll() is None:
            api.terminate()
            api.wait(timeout=60)
        if original is None:
            settings.unlink(missing_ok=True)
        else:
            settings.write_bytes(original)
        subprocess.run(['docker', 'rm', '-f', '-v', MONGO_NAME, REDIS_NAME], capture_output=True)
        for image in pulled:
            subprocess.run(['docker', 'rmi', image], capture_output=True)
        print('PROOF|cleanup|containers and volumes removed; images pulled by this run removed', flush=True)

    failed = [name for name, passed in results if not passed]
    if failed or not results:
        raise SystemExit('Mint proof FAILED: ' + '; '.join(failed or ['no check ran']))
    print(f'PROOF|all {len(results)} checks passed')


if __name__ == '__main__':
    main()
