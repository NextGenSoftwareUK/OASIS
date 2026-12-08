"""CI only: sign-up through the real WEB4 API against a throwaway MongoDB, with the strict availability check off and on.

Never point this at a shared database: it needs the mongo container named in OASIS_SIGNUP_MONGO_CONTAINER on 127.0.0.1:27029.
"""
import base64, json, os, secrets, uuid, subprocess, sys, time, urllib.error, urllib.request
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from qualify_web4_combined_startup import configuration

ROOT = Path(__file__).resolve().parents[2]
CONTAINER = os.environ['OASIS_SIGNUP_MONGO_CONTAINER']
MONGO = 'mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=5000'
BASE = 'http://127.0.0.1:8080'
failures = []


def mongo(database, script):
    done = subprocess.run(['docker', 'exec', CONTAINER, 'mongosh', '--quiet', '--port', '27029', '--eval',
                           f'const d=db.getSiblingDB("{database}");{script}'], capture_output=True, text=True, timeout=60)
    if done.returncode:
        raise RuntimeError(done.stderr[-800:])
    return done.stdout.strip()


def stored(database, field, value):
    return int(mongo(database, f'print(d.Avatar.countDocuments({{{field}:{json.dumps(value)}}}))'))


def register(username, email, base=BASE):
    password = 'Owned!' + secrets.token_hex(16)
    body = {'title': '', 'firstName': 'Owned', 'lastName': 'Signup', 'avatarType': 'User', 'email': email, 'username': username,
            'password': password, 'confirmPassword': password, 'acceptTerms': True, 'suppressVerificationEmail': True}
    request = urllib.request.Request(base + '/api/avatar/register', json.dumps(body).encode(), {'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(request, timeout=90) as response:
            text, status = response.read().decode(), response.status
    except urllib.error.HTTPError as error:
        text, status = error.read().decode(), error.code
    try:
        document = json.loads(text)
        result = document.get('result') if isinstance(document.get('result'), dict) and 'isError' in document['result'] else document
        ok, message = result.get('isError') is False, str(result.get('message') or document.get('title') or '')
    except ValueError:
        ok, message = False, 'non-JSON response'
    return {'ok': ok, 'status': status, 'message': message.replace(password, '[password]')[:200], 'leaked': password in text}


def check(phase, name, condition, detail=''):
    print(f'SIGNUP|{phase}|{name}|{"PASS" if condition else "FAIL"}|{detail}', flush=True)
    if not condition:
        failures.append(f'{phase}: {name}: {detail}')


def observe(phase, name, detail):
    print(f'SIGNUP|{phase}|{name}|OBSERVED|{detail}', flush=True)


def scenarios(phase, database, strict):
    tag = 'su' + secrets.token_hex(5)
    name, email = tag + 'a', tag + 'a@startup.invalid'
    first = register(name, email)
    check(phase, 'free username and email sign up', first['ok'] and stored(database, 'Username', name) == 1, first['message'])

    for label, username, address in [('taken email', tag + 'b', email), ('taken username', name, tag + 'c@startup.invalid')]:
        answer = register(username, address)
        check(phase, label + ' is refused', not answer['ok'] and 'already in use' in answer['message'], answer['message'])
        check(phase, label + ' creates nothing', stored(database, 'Email', email) == 1 and stored(database, 'Username', name) == 1)
        check(phase, label + ' response holds no password', not answer['leaked'])

    upper = register(name.upper(), tag + 'd@startup.invalid')
    observe(phase, 'username differing only in case', 'accepted' if upper['ok'] else 'refused: ' + upper['message'])
    upper = register(tag + 'e', email.upper())
    observe(phase, 'email differing only in case', 'accepted' if upper['ok'] else 'refused: ' + upper['message'])

    # A lookup that fails while writes still work: a stored record MongoDB returns but the provider cannot read.
    for field in ['Username', 'Email']:
        username, address = f'{tag}x{field}', f'{tag}x{field}@startup.invalid'
        value = username if field == 'Username' else address
        mongo(database, f'd.Avatar.insertOne({{{field}:{json.dumps(value)},Version:{{unreadable:true}}}})')
        answer = register(username, address)
        created = stored(database, field, value) - 1
        mongo(database, f'd.Avatar.deleteMany({{{field}:{json.dumps(value)},"Version.unreadable":true}})')
        if strict:
            check(phase, f'failed {field} lookup is not "free"', not answer['ok'] and 'try again' in answer['message'] and created == 0,
                  f'created={created} {answer["message"]}')
        else:
            observe(phase, f'failed {field} lookup', f'accepted={answer["ok"]} created={created}')
        check(phase, f'failed {field} lookup response holds no password', not answer['leaked'])

    for field, same_name, same_email in [('username', True, False), ('email', False, True), ('username and email', True, True)]:
        doubled = rounds = 0
        for index in range(10):
            race = f'{tag}r{field[0]}{int(same_name)}{int(same_email)}{index}'
            pairs = [(race if same_name else race + side, (race if same_email else race + side) + '@startup.invalid') for side in 'pq']
            with ThreadPoolExecutor(2) as pool:
                answers = list(pool.map(lambda pair: register(*pair), pairs))
            rounds += 1
            doubled += all(a['ok'] for a in answers)
        observe(phase, f'two sign-ups at the same moment, same {field}', f'both accepted in {doubled}/{rounds} rounds')

    if strict:
        # Same stored type as the first account's id: another type is unreadable to the driver, which is a failed lookup, not a duplicate.
        second, raw = str(uuid.uuid4()), base64.b64encode(secrets.token_bytes(16)).decode()
        mongo(database, f'const a=d.Avatar.findOne({{Username:{json.dumps(name)}}});delete a._id;'
                        f'a.HolonId=typeof a.HolonId==="string"?"{second}":BinData(a.HolonId.sub_type,"{raw}");d.Avatar.insertOne(a)')
        answer = register(name, tag + 'f@startup.invalid')
        check(phase, 'a name already held twice is refused as taken', not answer['ok'] and 'already in use' in answer['message'], answer['message'])


def claim_scenarios(phase, database, bases):
    """UniqueAvatarNames on, two WEB4 processes: exactly one winner every time, whatever the letter case."""
    tag = 'cl' + secrets.token_hex(5)

    # Without the two case-insensitive indexes the switch is a configuration error, not a weaker check.
    answer = register(f'{tag}early', f'{tag}early@startup.invalid', bases[0])
    check(phase, 'missing indexes are reported', not answer['ok'] and 'case-insensitive index' in answer['message'], answer['message'])
    mongo(database, 'for (const f of ["Username","Email"]) d.Avatar.createIndex({[f]:1},{collation:{locale:"en",strength:2}})')

    # An account from before the switch has no claim; its name is still taken.
    answer = register(f'{tag}Old', f'{tag}old@startup.invalid', bases[0])
    check(phase, 'an account is created once the indexes exist', answer['ok'], answer['message'])
    mongo(database, 'd.AvatarNameClaim.deleteMany({})')
    answer = register(f'{tag}OLD', f'{tag}other@startup.invalid', bases[1])
    check(phase, 'a name held by an unclaimed account is refused', not answer['ok'] and 'already in use' in answer['message'], answer['message'])

    for shared in ['username', 'email']:
        for index in range(15):
            race = f'{tag}{shared[0]}{index}'
            def attempt(writer):
                variant = race if writer % 3 else race.upper()
                username = variant if shared == 'username' else f'{race}n{writer}'
                email = (variant if shared == 'email' else f'{race}m{writer}') + '@startup.invalid'
                return register(username, email, bases[writer % len(bases)])
            with ThreadPoolExecutor(8) as pool:
                answers = list(pool.map(attempt, range(8)))
            value = race if shared == 'username' else race + '@startup.invalid'
            field = shared.title()
            count = int(mongo(database, f'print(d.Avatar.countDocuments({{{field}:{{$regex:"^{value}$",$options:"i"}}}}))'))
            losers = [a for a in answers if not a['ok']]
            check(phase, f'same {shared} round {index}: one winner', len(losers) == 7 and count == 1,
                  f'accepted={8 - len(losers)} stored={count} {sorted({a["message"] for a in losers})[:3]}')
            check(phase, f'same {shared} round {index}: losers told it is taken, without a password',
                  all('already in use' in a['message'] and not a['leaked'] for a in losers))


def run(phase, strict, published, work, unique=False):
    marker = f'oasis_signup_{phase}_{secrets.token_hex(4)}'
    env = configuration(ROOT, MONGO, marker, 'cql-api')
    dna = json.loads(env['OASIS_DNA_JSON'])
    dna['OASIS']['Security']['StrictAvatarAvailabilityCheck'] = strict
    dna['OASIS']['Security']['UniqueAvatarNames'] = unique
    dna['OASIS']['Security']['RateLimiting'] = {'Enabled': False}
    env.update(PORT='8080', ASPNETCORE_URLS=BASE)
    env['OASIS_DNA_JSON'] = json.dumps(dna)
    (published / 'OASIS_DNA.json').write_text(env['OASIS_DNA_JSON'], encoding='utf-8')
    ports = [8080, 8081] if unique else [8080]
    processes, bases, outputs = [], [f'http://127.0.0.1:{port}' for port in ports], []
    try:
        for port, base in zip(ports, bases):
            log = work / f'{phase}-{port}.log'
            outputs.append(log.open('w'))
            api = subprocess.Popen(['dotnet', 'NextGenSoftware.OASIS.API.ONODE.WebAPI.dll'], cwd=published,
                                   env={**os.environ, **env, 'PORT': str(port), 'ASPNETCORE_URLS': base},
                                   stdout=outputs[-1], stderr=subprocess.STDOUT)
            processes.append(api)
            deadline = time.monotonic() + 180
            while True:
                if api.poll() is not None or time.monotonic() > deadline:
                    raise RuntimeError('WEB4 did not start:\n' + log.read_text()[-4000:])
                try:
                    urllib.request.urlopen(base + '/api/settings/version', timeout=5)
                    break
                except urllib.error.HTTPError:
                    break
                except OSError:
                    time.sleep(2)
        if unique:
            claim_scenarios(phase, marker + '_avatars', bases)
        else:
            scenarios(phase, marker + '_avatars', strict)
    finally:
        for api in processes:
            api.terminate()
            api.wait(timeout=60)
        for output in outputs:
            output.close()


if __name__ == '__main__':
    assert os.environ.get('GITHUB_ACTIONS') == 'true'
    published, work = Path(sys.argv[1]).resolve(), Path(os.environ['RUNNER_TEMP'])
    run('strict-off', False, published, work)
    run('strict-on', True, published, work)
    run('claim-on', True, published, work, unique=True)
    if failures:
        raise SystemExit('Sign-up checks failed:\n' + '\n'.join(failures))
