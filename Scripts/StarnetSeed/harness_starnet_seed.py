"""CI only: run the STARNET seed against real WEB4 and WEB5 on a throwaway MongoDB.

Starts the published WEB4 and WEB5 APIs on a disposable Mongo container (never the shared
Atlas cluster), registers a throwaway avatar through WEB4, then runs the seed twice:
the first run must create and publish every entry, and the second must change nothing.
Finally checks that GET /api/games and GET /api/runtimes list the seeded names.

Usage: python3 Scripts/StarnetSeed/harness_starnet_seed.py <web4-publish-dir> <web5-publish-dir>
Needs OASIS_SEED_MONGO_CONTAINER (a Mongo replica set on 127.0.0.1:27029).
"""
import json
import os
import secrets
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / 'Scripts' / 'TestHosts'))
sys.path.insert(0, str(HERE))
from qualify_web4_combined_startup import configuration  # noqa: E402
import starnet_seed  # noqa: E402

CONTAINER = os.environ['OASIS_SEED_MONGO_CONTAINER']
MONGO = 'mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=5000'
WEB4, WEB5 = 'http://127.0.0.1:8080', 'http://127.0.0.1:8090'


def post(url, body):
    request = urllib.request.Request(url, json.dumps(body).encode(), {'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            return json.loads(response.read() or b'{}')
    except urllib.error.HTTPError as error:
        return {'isError': True, 'message': f'HTTP {error.code}: {error.read().decode()[:400]}'}


def start(name, directory, dll, env, url, health, log_dir):
    log = (log_dir / f'{name}.log').open('w')
    process = subprocess.Popen(['dotnet', dll], cwd=directory, env={**os.environ, **env},
                               stdout=log, stderr=subprocess.STDOUT)
    deadline = time.monotonic() + 240
    print(f'Starting {name}...', flush=True)
    while True:
        if process.poll() is not None or time.monotonic() > deadline:
            log.close()
            raise RuntimeError(f'{name} did not start:\n' + (log_dir / f'{name}.log').read_text()[-4000:])
        try:
            urllib.request.urlopen(url + health, timeout=5)
            break
        except urllib.error.HTTPError:
            break
        except OSError:
            time.sleep(2)
    print(f'{name} is up.', flush=True)
    return process, log


def main(web4_dir, web5_dir, work):
    marker = 'oasis_starnetseed_' + secrets.token_hex(4)
    env = configuration(ROOT, MONGO, marker, 'cql-api')
    dna = json.loads(env['OASIS_DNA_JSON'])
    dna['OASIS']['Security']['RateLimiting'] = {'Enabled': False}
    env['OASIS_DNA_JSON'] = json.dumps(dna)
    # WEB5 meters every call through WEB4's usage ledger; both sides share this throwaway service key.
    env['SUBSCRIPTION_SERVICE_KEY_WEB5'] = secrets.token_hex(32)
    for directory in (web4_dir, web5_dir):
        (directory / 'OASIS_DNA.json').write_text(env['OASIS_DNA_JSON'], encoding='utf-8')
    processes = []
    try:
        processes.append(start('WEB4', web4_dir, 'NextGenSoftware.OASIS.API.ONODE.WebAPI.dll',
                               {**env, 'PORT': '8080', 'ASPNETCORE_URLS': WEB4}, WEB4, '/api/settings/version', work))
        processes.append(start('WEB5', web5_dir, 'NextGenSoftware.OASIS.STAR.WebAPI.dll',
                               {**env, 'PORT': '8090', 'ASPNETCORE_URLS': WEB5, 'WEB4_API_BASE_URL': WEB4},
                               WEB5, '/api/health', work))

        username, password = 'seed' + secrets.token_hex(5), 'Seed!' + secrets.token_hex(16)
        answer = post(WEB4 + '/api/avatar/register', {
            'title': '', 'firstName': 'STARNET', 'lastName': 'Seed', 'avatarType': 'User',
            'email': username + '@seed.invalid', 'username': username, 'password': password,
            'confirmPassword': password, 'acceptTerms': True, 'suppressVerificationEmail': True})
        if json.dumps(answer).count('"isError": true') and 'already' not in json.dumps(answer):
            raise RuntimeError('Registering the throwaway avatar failed: ' + str(answer)[:400])
        # Throwaway database only: mark the avatar verified, as the email link would.
        subprocess.run(['docker', 'exec', CONTAINER, 'mongosh', '--quiet', '--port', '27029', '--eval',
                        f'db.getSiblingDB("{marker}_avatars").Avatar.updateMany({{Username:"{username}"}},'
                        '{$set:{Verified:new Date(),IsVerified:true}})'], check=True, timeout=60)

        os.environ['STARNET_SEED_USERNAME'], os.environ['STARNET_SEED_PASSWORD'] = username, password
        first, second = work / 'seed-first.json', work / 'seed-second.json'
        if starnet_seed.main(['--base-url', WEB5, '--report', str(first)]):
            raise RuntimeError('First seed run failed.')
        if starnet_seed.main(['--base-url', WEB5, '--report', str(second), '--expect-no-changes']):
            raise RuntimeError('Second seed run changed something; the seed is not idempotent.')

        data = starnet_seed.load_seed(starnet_seed.DEFAULT_SEED)
        client = starnet_seed.StarClient(WEB5)
        client.authenticate(username, password)
        failures = []
        for kind in data['kinds']:
            listed = {(e.get('name') or '').lower(): e
                      for e in starnet_seed.result_list(client.request('GET', f"/api/{kind['kind']}"))}
            for item in kind['items']:
                entry = listed.get(item['name'].lower())
                if not entry:
                    failures.append(f"{kind['kind']}: {item['name']} missing")
                elif not starnet_seed.is_published(entry):
                    failures.append(f"{kind['kind']}: {item['name']} not published")
            dupes = [n for n in listed if sum(1 for e in starnet_seed.result_list(
                client.request('GET', f"/api/{kind['kind']}")) if (e.get('name') or '').lower() == n) > 1]
            failures += [f"{kind['kind']}: {n} duplicated" for n in dupes]
        if failures:
            raise RuntimeError('Seeded content check failed:\n' + '\n'.join(failures))
        print('HARNESS PASS: seed created and published everything; a second run changed nothing.')
    finally:
        for process, log in processes:
            process.terminate()
            try:
                process.wait(timeout=60)
            except subprocess.TimeoutExpired:
                process.kill()
            log.close()
        for directory in (web4_dir, web5_dir):
            (directory / 'OASIS_DNA.json').unlink(missing_ok=True)


if __name__ == '__main__':
    assert os.environ.get('GITHUB_ACTIONS') == 'true', 'CI only: needs a throwaway MongoDB.'
    main(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve(), Path(os.environ['RUNNER_TEMP']))
