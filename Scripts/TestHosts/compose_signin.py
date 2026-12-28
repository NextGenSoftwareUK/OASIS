"""CI only: start oasis-api and star-api from Docker/docker-compose.yml against a throwaway MongoDB, then sign in to
star-api with a test account registered at oasis-api. The account exists only in that MongoDB, so a successful sign-in
shows star-api sent it to the oasis-api in this Compose file. Also shows that without the opt-in nothing is sent.
"""
import json, os, secrets, subprocess, sys, tempfile, time, urllib.error, urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from qualify_web4_combined_startup import configuration

ROOT = Path(__file__).resolve().parents[2]
WEB4, WEB5 = 'http://127.0.0.1:5000', 'http://127.0.0.1:5001'
MARKER = 'oasis_compose_signin'
NEWLINE = '\n'


def override(work, name, lines):
    path = work / name
    path.write_text(NEWLINE.join(lines) + NEWLINE, encoding='utf-8')
    return path


def compose(files, env, *arguments, capture=False):
    command = ['docker', 'compose', '-p', MARKER]
    for file in files:
        command += ['-f', str(file)]
    return subprocess.run(command + list(arguments), env=env, check=True, text=True,
                          capture_output=capture, timeout=3600).stdout


def call(base, path, body=None):
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(base + path, data, {'Content-Type': 'application/json'})
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            return response.status, response.read().decode()
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode()


def wait(base):
    deadline = time.monotonic() + 300
    while True:
        try:
            call(base, '/api/health')
            return
        except OSError:
            if time.monotonic() > deadline:
                raise
            time.sleep(3)


def find(document, key):
    if isinstance(document, dict):
        for name, value in document.items():
            if name.lower() == key.lower() and value:
                return value
        document = list(document.values())
    if isinstance(document, list):
        for item in document:
            found = find(item, key)
            if found:
                return found
    return None


def main():
    assert os.environ.get('GITHUB_ACTIONS') == 'true', 'CI only.'
    work = Path(tempfile.mkdtemp(dir=os.environ['RUNNER_TEMP']))
    settings = configuration(ROOT, 'mongodb://mongo:27017/?replicaSet=rs0', MARKER, 'cql-api')
    dna = json.loads(settings['OASIS_DNA_JSON'])
    dna['OASIS']['Security']['RateLimiting'] = {'Enabled': False}
    dna['OASIS']['Sandbox']['Enabled'] = False
    settings['OASIS_DNA_JSON'] = json.dumps(dna, separators=(',', ':'))
    env = {**os.environ, **settings}

    # Values come from this process's environment; the override only names them, so none is written to a file.
    names = [name for name in settings if name not in ('PORT', 'ASPNETCORE_URLS', 'OASIS_DNA_JSON')]
    test = override(work, 'compose.ci.yml', [
        'services:',
        '  mongo:',
        '    image: mongo:8.0.15',
        '    command: ["--replSet", "rs0", "--bind_ip_all"]',
        '    networks: [oasis-network]',
        '  oasis-api:',
        '    build:',
        '      args:',
        '        - OASIS_SANDBOX_RUNTIMES=false',
        '    environment:',
        *[f'      - {name}' for name in names],
    ])
    closed = override(work, 'compose.closed.yml', [
        'services:',
        '  star-api:',
        '    environment:',
        '      - OASIS_ALLOW_HTTP_WEB4=false',
    ])
    files = [ROOT / 'Docker' / 'docker-compose.yml', test]
    try:
        compose(files, env, 'build', 'oasis-api', 'star-api')
        compose(files, env, 'up', '-d', 'mongo')
        mongo = lambda script: compose(files, env, 'exec', '-T', 'mongo', 'mongosh', '--quiet', '--eval', script, capture=True).strip()
        for attempt in range(60):
            try:
                mongo('db.adminCommand({ping:1})')
                break
            except subprocess.CalledProcessError:
                time.sleep(2)
        mongo('rs.initiate({_id:"rs0",members:[{_id:0,host:"mongo:27017"}]})')
        mongo('for(let i=0;i<60&&!db.hello().isWritablePrimary;i++) sleep(1000); if(!db.hello().isWritablePrimary) quit(1)')
        compose(files, env, 'up', '-d', 'oasis-api', 'star-api')
        wait(WEB4)
        wait(WEB5)

        username = 'compose' + secrets.token_hex(6)
        password = 'Owned!' + secrets.token_hex(16)
        status, text = call(WEB4, '/api/avatar/register', {
            'title': '', 'firstName': 'Owned', 'lastName': 'Compose', 'avatarType': 'User',
            'email': username + '@startup.invalid', 'username': username, 'password': password,
            'confirmPassword': password, 'acceptTerms': True, 'suppressVerificationEmail': True})
        assert status == 200, f'register: HTTP {status}'
        token = mongo(f'print(db.getSiblingDB("{MARKER}_avatars").Avatar.findOne({{Username:"{username}"}}).VerificationToken)')
        status, text = call(WEB4, '/api/avatar/verify-email', {'token': token})
        assert status == 200, f'verify-email: HTTP {status}'

        status, text = call(WEB5, '/api/avatar/authenticate', {'username': username, 'password': password})
        assert status == 200 and find(json.loads(text), 'jwtToken'), \
            f'star-api sign-in: HTTP {status} {text.replace(password, "[password]")[:600]}'
        print('PASS: star-api signed in an account that exists only in this Compose file\'s oasis-api.')

        compose(files + [closed], env, 'up', '-d', '--no-deps', 'star-api')
        wait(WEB5)
        status, text = call(WEB5, '/api/avatar/authenticate', {'username': username, 'password': password})
        assert not find(json.loads(text), 'jwtToken'), 'Signed in without the opt-in.'
        assert 'OASIS_ALLOW_HTTP_WEB4' in text, f'The refusal does not name the setting: HTTP {status}'
        print('PASS: without OASIS_ALLOW_HTTP_WEB4 nothing is sent and the message names the setting.')
    except BaseException:
        compose(files, env, 'logs', '--no-color', '--tail', '150', 'oasis-api', 'star-api')
        raise
    finally:
        compose(files, env, 'down', '-v', '--remove-orphans')


if __name__ == '__main__':
    main()
