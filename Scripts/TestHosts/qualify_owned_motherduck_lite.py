"""Qualify a real MotherDuck Lite warehouse on an owned GitHub runner."""
from contextlib import contextmanager
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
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


# https://motherduck.com/docs/sql-reference/rest-api/tokens-create-short-lived/
def mint_read_scaling_token(owner_token):
    request = Request(
        'https://api.motherduck.com/v1/tokens/short-lived',
        data=json.dumps({'token_type': 'read_scaling'}).encode('utf-8'),
        headers={'Authorization': 'Bearer ' + owner_token,
                 'Content-Type': 'application/json', 'Accept': 'application/json'},
        method='POST')
    try:
        with build_opener(NoRedirect()).open(request, timeout=25) as response:
            raw = response.read(65537)
            if response.status != 200 or len(raw) > 65536:
                raise RuntimeError('MotherDuck short-lived read token response was invalid.')
        payload = json.loads(raw)
        reader = payload['token']
    except (OSError, KeyError, ValueError, TypeError) as error:
        raise RuntimeError('MotherDuck could not issue the short-lived read-scaling token (' +
                           type(error).__name__ + ').') from None
    if not isinstance(reader, str) or not re.fullmatch(r'[A-Za-z0-9._~-]{16,4096}', reader) or reader == owner_token:
        raise RuntimeError('MotherDuck did not issue a distinct read-scaling token.')
    return reader


def approved_database():
    root = Path(__file__).resolve().parents[2]
    dna_path = root / 'OASIS Architecture' / 'NextGenSoftware.OASIS.API.DNA' / 'OASIS_DNA.Development.json'
    with dna_path.open(encoding='utf-8-sig') as source:
        name = json.load(source)['OASIS']['StorageProviders']['MongoDBOASIS']['DBName']
    if not isinstance(name, str) or not re.fullmatch(r'[A-Za-z][A-Za-z0-9_]*', name):
        raise RuntimeError('The Development DNA database name is missing or invalid.')
    return name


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

    def sql(operation, database, statement, *, expect_read_only_rejection=False):
        result = subprocess.run(
            [psql, '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-h', HOST, '-p', '5432',
             '-U', 'postgres', '-d', database],
            input=statement, env=environment, text=True, capture_output=True, timeout=45,
        )
        if expect_read_only_rejection:
            if not result.returncode or not re.search(r'(?i)read.only|read.scaling|permission denied|not allowed to write|cannot.*write',
                                                       result.stderr):
                raise RuntimeError('The scoped MotherDuck reader did not explicitly reject the write.')
            return ''
        if result.returncode:
            raise RuntimeError(f'MotherDuck {operation} failed (psql exit {result.returncode}).')
        return result.stdout.strip()

    return sql


@contextmanager
def owned_catalogue(psql):
    if os.environ.get('GITHUB_ACTIONS') != 'true':
        raise RuntimeError('The managed MotherDuck fixture runs exclusively in owned GitHub Actions CI.')
    if not psql or not Path('/etc/ssl/certs/ca-certificates.crt').is_file():
        raise RuntimeError('The CI runner must provide psql and the system TLS trust bundle.')
    owner = str(uuid4())
    identifiers = [str(uuid4()) for _ in range(3)]
    records = []
    for index, identifier in enumerate(identifiers, start=1):
        records.append((identifier, json.dumps({
            'Id': identifier, 'CreatedByAvatarId': owner, 'Name': f'Owned MotherDuck lesson {index}',
            'IsPublic': True, 'IsDeleted': False,
        }, separators=(',', ':'))))
    values = ','.join(f"('{identifier}','{document}')" for identifier, document in records)

    database = approved_database()
    owner_token = create_temporary_organization()
    sql = connect(psql, owner_token)
    if sql('check the newly provisioned organization', 'my_db',
           f"SELECT count(*) FROM duckdb_databases() WHERE lower(database_name) = lower('{database}');") != '0':
        raise RuntimeError('The approved database already exists in the temporary organization.')
    sql('create approved owned database', 'my_db', f'CREATE DATABASE "{database}";')
    try:
        sql('seed reviewed catalogue', database, f'''
            CREATE TABLE oasis_holons (id VARCHAR PRIMARY KEY, doc VARCHAR NOT NULL);
            INSERT INTO oasis_holons VALUES {values};
        ''')
        reader_token = mint_read_scaling_token(owner_token)
        reader = connect(psql, reader_token)
        escaped_keys = ','.join(f"'{identifier}'" for identifier in identifiers)
        actual = reader('read exact catalogue from a new connection', database, f'''
            SELECT json_object('id', id, 'doc', doc)
            FROM oasis_holons WHERE id IN ({escaped_keys}) ORDER BY id;
        ''')
        observed = [(row['id'], row['doc']) for row in map(json.loads, actual.splitlines())]
        if observed != sorted(records):
            raise RuntimeError('MotherDuck did not return the three exact reviewed rows.')
        missing = str(uuid4())
        if reader('verify a missing key', database,
               f"SELECT count(*) FROM oasis_holons WHERE id = '{missing}';") != '0':
            raise RuntimeError('MotherDuck returned a row for an absent key.')
        reader('deny an insert with the scoped reader', database,
               f"INSERT INTO oasis_holons VALUES ('{missing}', '{{}}');", expect_read_only_rejection=True)
        if reader('confirm denied write did not insert a row', database,
                  f"SELECT count(*) FROM oasis_holons WHERE id = '{missing}';") != '0':
            raise RuntimeError('The scoped MotherDuck reader changed the teaching database.')
        yield {'database': database, 'readerToken': reader_token, 'keys': identifiers, 'owner': owner}
    finally:
        sql('drop the owned database', 'my_db', f'DROP DATABASE IF EXISTS "{database}";')
        remaining = sql('verify owned database cleanup', 'my_db',
                        f"SELECT count(*) FROM duckdb_databases() WHERE lower(database_name) = lower('{database}');")
        if remaining != '0':
            raise RuntimeError('The temporary MotherDuck test database is still present.')

def qualify(psql):
    with owned_catalogue(psql):
        pass
    return {'engine': 'MotherDuck Lite', 'transport': 'Postgres endpoint with verified TLS',
            'exactManagedRows': 3, 'absentKeyRows': 0, 'readScalingWriteRejected': True, 'ownedDatabaseRemoved': True}


def verify_web4_reader(psql):
    import tempfile
    import xml.etree.ElementTree as ET
    project = 'ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests'
    with owned_catalogue(psql) as fixture, tempfile.TemporaryDirectory(prefix='motherduck-reader-') as results:
        environment = dict(os.environ)
        environment.update(CQL_MOTHERDUCK_QUERY_DATABASE=fixture['database'],
                           CQL_MOTHERDUCK_QUERY_READER_TOKEN=fixture['readerToken'],
                           OASIS_MOTHERDUCK_OWNED_KEYS=json.dumps(fixture['keys']),
                           OASIS_MOTHERDUCK_OWNED_OWNER=fixture['owner'])
        command = ['dotnet', 'test', project, '--no-build', '-p:MotherDuckManagedProof=true',
                   '--filter', 'FullyQualifiedName~CqlMotherDuckManagedProofTests',
                   '--results-directory', results, '--logger', 'trx;LogFileName=managed.trx']
        result = subprocess.run(command, env=environment, text=True, capture_output=True, timeout=300)
        report = Path(results) / 'managed.trx'
        if not report.is_file():
            raise RuntimeError('The owned managed WEB4 reader did not produce a test receipt.')
        root = ET.parse(report).getroot()
        counters = root.find('.//{*}Counters')
        if result.returncode or counters is None or counters.get('passed') != '1' or counters.get('total') != '1':
            # The native SDK may echo a connection URI in detailed diagnostics.
            # Retain only the test identity and result status, never the raw exception.
            outcomes = [row.get('outcome', 'Unknown') for row in root.findall('.//{*}UnitTestResult')]
            safe = [value for value in outcomes if value in ('Passed', 'Failed', 'NotExecuted', 'Timeout')]
            raise RuntimeError('Managed WEB4 MotherDuck reader failed: ' + ','.join(safe))
        print('Managed MotherDuck typed and SQL CQL exact native read passed (1/1).')


def main():
    if os.environ.get('GITHUB_ACTIONS') != 'true':
        raise RuntimeError('The managed MotherDuck test runs exclusively in owned GitHub Actions CI.')
    psql = shutil.which('psql')
    if psql is None or not Path('/etc/ssl/certs/ca-certificates.crt').is_file():
        raise RuntimeError('The CI runner must provide psql and the system TLS trust bundle.')
    try:
        if '--web4-reader' in __import__('sys').argv[1:]:
            verify_web4_reader(psql)
            return
        proof = qualify(psql)
    except subprocess.TimeoutExpired:
        raise RuntimeError('A bounded managed MotherDuck SQL operation timed out.') from None
    directory = Path(os.environ['RUNNER_TEMP']) / 'oasis-motherduck-lite-receipt'
    directory.mkdir(exist_ok=False)
    proof['source'] = os.environ['GITHUB_SHA']
    (directory / 'native.json').write_text(json.dumps(proof, indent=2) + '\n', encoding='utf-8')


if __name__ == '__main__':
    main()
