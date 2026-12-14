"""Qualify a real MotherDuck Lite warehouse on an owned GitHub runner."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from urllib.request import HTTPRedirectHandler, Request, build_opener
from uuid import uuid4

SIGNUP = 'https://new.motherduck.com'
HOST = 'pg.us-east-1-aws.motherduck.com'


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, request, file, code, message, headers, new_url):
        return None


def create_temporary_organization():
    try:
        with build_opener(NoRedirect()).open(Request(SIGNUP, method='POST'), timeout=25) as response:
            if response.status not in (200, 201):
                raise RuntimeError('Temporary MotherDuck signup returned an unexpected status.')
            raw = response.read(65537)
        if len(raw) > 65536:
            raise RuntimeError('Temporary MotherDuck signup exceeded its response budget.')
        payload = json.loads(raw)
        token = payload['motherduck_token']
    except (OSError, KeyError, ValueError, TypeError) as error:
        raise RuntimeError('Temporary MotherDuck signup failed (' + type(error).__name__ + ').') from None

    if (not isinstance(token, str) or not re.fullmatch(r'[A-Za-z0-9._~-]{16,4096}', token) or
            payload.get('region') not in ('aws-us-east-1', 'us-east-1-aws')):
        raise RuntimeError('Temporary MotherDuck signup did not return a supported region and token.')
    return token


def connect(psql, token):
    # This credential belongs only to the new temporary organization. Keep it out
    # of arguments, source files, GitHub environment files and the receipt.
    environment = {
        'PATH': os.environ['PATH'],
        'PGSSLMODE': 'verify-full',
        'PGSSLROOTCERT': '/etc/ssl/certs/ca-certificates.crt',
        'PGCONNECT_TIMEOUT': '15',
        'PGPASSWORD': token,
    }

    def sql(operation, database, statement):
        result = subprocess.run(
            [psql, '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-h', HOST, '-p', '5432',
             '-U', 'postgres', '-d', database],
            input=statement, env=environment, text=True, capture_output=True, timeout=45,
        )
        if result.returncode:
            raise RuntimeError(f'MotherDuck {operation} failed (psql exit {result.returncode}).')
        return result.stdout.strip()

    return sql


def verify_web4(host, database, token, identifiers):
    expected = {'exactRows': 3, 'subsetRows': 2, 'outsideCatalogueDenied': True}
    with tempfile.TemporaryDirectory(prefix='oasis-motherduck-web4-', dir=os.environ['RUNNER_TEMP']) as home:
        env = {
            'PATH': os.environ['PATH'],
            'HOME': home,
            'GITHUB_ACTIONS': 'true',
            'OASIS_MOTHERDUCK_TEST_DATABASE': database,
            'OASIS_MOTHERDUCK_TEST_READER': token,
            'OASIS_MOTHERDUCK_TEST_RECORDS': ','.join(identifiers),
        }
        result = subprocess.run(['dotnet', str(host)], env=env, text=True,
                                capture_output=True, timeout=75, check=False)
    if result.returncode:
        codes = re.findall(r'\bCQL_[A-Z0-9_]{1,80}\b', result.stderr)
        diagnostic = ', '.join(sorted(set(codes))) if codes else f'exit {result.returncode}'
        raise RuntimeError(f'Owned WEB4 MotherDuck adapter did not qualify ({diagnostic}).')
    try:
        proof = json.loads(result.stdout.strip().splitlines()[-1])
    except (IndexError, ValueError):
        raise RuntimeError('The managed WEB4 adapter did not emit its proof.') from None
    if proof != expected:
        raise RuntimeError('The managed WEB4 adapter proof did not show exact reviewed rows.')
    return proof


def qualify(psql, web4_host=None):
    owner = str(uuid4())
    identifiers = [str(uuid4()) for _ in range(3)]
    records = []
    for index, identifier in enumerate(identifiers, start=1):
        records.append((identifier, json.dumps({
            'Id': identifier, 'CreatedByAvatarId': owner, 'Name': f'Owned MotherDuck lesson {index}',
            'IsPublic': True, 'IsDeleted': False,
        }, separators=(',', ':'))))
    values = ','.join(f"('{identifier}','{document}')" for identifier, document in records)

    database = 'oasis_sandy_track9_' + uuid4().hex
    token = create_temporary_organization()
    sql = connect(psql, token)
    web4_proof = None
    try:
        sql('create owned database', 'my_db', f'CREATE DATABASE {database};')
        sql('seed reviewed catalogue', database, f'''
            CREATE TABLE oasis_holons (id VARCHAR PRIMARY KEY, doc VARCHAR NOT NULL);
            INSERT INTO oasis_holons VALUES {values};
        ''')
        escaped_keys = ','.join(f"'{identifier}'" for identifier in identifiers)
        actual = sql('read exact catalogue from a new connection', database, f'''
            SELECT json_object('id', id, 'doc', doc)
            FROM oasis_holons WHERE id IN ({escaped_keys}) ORDER BY id;
        ''')
        observed = [(row['id'], row['doc']) for row in map(json.loads, actual.splitlines())]
        if observed != sorted(records):
            raise RuntimeError('MotherDuck did not return the three exact reviewed rows.')
        missing = str(uuid4())
        if sql('verify a missing key', database,
               f"SELECT count(*) FROM oasis_holons WHERE id = '{missing}';") != '0':
            raise RuntimeError('MotherDuck returned a row for an absent key.')
        if web4_host is not None:
            web4_proof = verify_web4(web4_host, database, token, identifiers)
    finally:
        sql('drop the owned database', 'my_db', f'DROP DATABASE IF EXISTS {database};')
        remaining = sql('verify owned database cleanup', 'my_db',
                        f"SELECT count(*) FROM duckdb_databases() WHERE database_name = '{database}';")
        if remaining != '0':
            raise RuntimeError('The temporary MotherDuck test database is still present.')

    return {'engine': 'MotherDuck Lite', 'transport': 'Postgres endpoint with verified TLS',
            'exactManagedRows': 3, 'absentKeyRows': 0, 'ownedDatabaseRemoved': True,
            **({'web4TypedCql': web4_proof} if web4_proof is not None else {})}


def main():
    if os.environ.get('GITHUB_ACTIONS') != 'true':
        raise RuntimeError('The managed MotherDuck test runs exclusively in owned GitHub Actions CI.')
    parser = argparse.ArgumentParser()
    parser.add_argument('--web4-host', type=Path)
    options = parser.parse_args()
    if options.web4_host is not None and not options.web4_host.is_file():
        parser.error('--web4-host must point to an already built test host')
    psql = shutil.which('psql')
    if psql is None or not Path('/etc/ssl/certs/ca-certificates.crt').is_file():
        raise RuntimeError('The CI runner must provide psql and the system TLS trust bundle.')
    try:
        proof = qualify(psql, options.web4_host)
    except subprocess.TimeoutExpired:
        raise RuntimeError('A bounded managed MotherDuck SQL operation timed out.') from None
    directory = Path(os.environ['RUNNER_TEMP']) / 'oasis-motherduck-lite-receipt'
    directory.mkdir(exist_ok=False)
    proof['source'] = os.environ['GITHUB_SHA']
    (directory / 'native.json').write_text(json.dumps(proof, indent=2) + '\n', encoding='utf-8')


if __name__ == '__main__':
    main()
