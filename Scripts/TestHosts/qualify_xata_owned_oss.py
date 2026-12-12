"""Project and SQL controls for the pinned first-party Xata CI cluster."""
from contextlib import contextmanager
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import time
from urllib.error import HTTPError
from urllib.request import ProxyHandler, Request, build_opener
from uuid import uuid4


API = 'http://127.0.0.1:5081'
OPENER = build_opener(ProxyHandler({}))


def command(arguments, *, env=None, timeout=35):
    return subprocess.run(arguments, text=True, capture_output=True, env=env, timeout=timeout)


def native_api(method, resource, token, payload=None, allowed=(200,)):
    body = None if payload is None else json.dumps(payload).encode()
    headers = {'Host': 'localhost', 'Authorization': 'Bearer ' + token, 'Content-Type': 'application/json'}
    request = Request(API + resource, data=body, headers=headers, method=method)
    try:
        with OPENER.open(request, timeout=15) as response:
            raw = response.read(128 * 1024 + 1)
            if response.status not in allowed or len(raw) > 128 * 1024:
                raise RuntimeError('Xata returned an unexpected native API response.')
            return json.loads(raw) if raw else {}
    except HTTPError as error:
        raise RuntimeError(f'Xata native {method} returned HTTP {error.code}.') from None


def resource_id(value):
    if not isinstance(value, str) or not re.fullmatch(r'[A-Za-z0-9_-]{3,64}', value):
        raise RuntimeError('Xata returned an invalid native resource identity.')
    return value


@contextmanager
def native_branch():
    minted = command(['kubectl', '-n', 'xata', 'exec', 'deploy/auth', '-c', 'auth', '--', '/server', 'create_dev_api_key'])
    token = minted.stdout.strip()
    if minted.returncode or not token or any(ch.isspace() for ch in token):
        raise RuntimeError('The isolated Xata dev API did not mint its local credential.')
    print('::add-mask::' + token, flush=True)
    marker = 'oasis-cql-' + uuid4().hex[:12]
    organizations = native_api('GET', '/organizations', token)['organizations']
    # The upstream OSS public gateway exposes its configured default organization.
    if len(organizations) != 1 or organizations[0]['id'] != 'default-org':
        raise RuntimeError('The isolated Xata OSS gateway did not return its configured default organization.')
    organization = resource_id(organizations[0]['id'])
    organization_path = '/organizations/' + organization
    regions = native_api('GET', organization_path + '/regions', token)['regions']
    if len(regions) != 1:
        raise RuntimeError('The isolated Xata cluster did not report its one native region.')
    region = resource_id(regions[0]['id'])
    projects = organization_path + '/projects'
    project = resource_id(native_api('POST', projects, token, {'name': marker}, (201,))['id'])
    project_path = projects + '/' + project
    branches = project_path + '/branches'
    try:
        created = native_api('POST', branches, token, {
            'name': 'main', 'mode': 'custom',
            'configuration': {'region': region, 'image': 'postgresql:17', 'instanceType': 'xata.small',
                              'storage': 5, 'replicas': 0},
        }, (201,))
        branch = resource_id(created['id'])
        try:
            if created['name'] != 'main' or created['region'] != region:
                raise RuntimeError('Xata created an unexpected teaching branch.')
            credentials, cluster = ready_main_branch(token, branches, branch)
            yield credentials, branch, cluster
        finally:
            native_api('DELETE', branches + '/' + branch, token, allowed=(200, 202, 204))
    finally:
        native_api('DELETE', project_path, token, allowed=(200, 202, 204))


def ready_main_branch(token, branches, branch):
    deadline = time.monotonic() + 300
    while time.monotonic() < deadline:
        state = native_api('GET', branches + '/' + branch, token)
        if state['status']['statusType'] == 'STATUS_TYPE_HEALTHY' and state['status']['instanceReadyCount'] >= 1:
            break
        time.sleep(4)
    else:
        raise RuntimeError('The first-party Xata control plane did not create a ready main data branch.')

    credentials = native_api('GET', branches + '/' + branch + '/credentials', token)
    print('::add-mask::' + credentials['password'], flush=True)
    found = command(['kubectl', 'get', 'clusters.postgresql.cnpg.io', '--all-namespaces', '-l',
                     'xata.io/branchID=' + branch, '-o', 'json'])
    if found.returncode:
        raise RuntimeError('The Xata branch could not be resolved to its native CNPG cluster.')
    clusters = json.loads(found.stdout)['items']
    if len(clusters) != 1 or clusters[0]['metadata']['name'] != branch:
        raise RuntimeError('The native CNPG target does not belong to the exact Xata branch.')
    return rotate_and_confirm_app_login(token, branches + '/' + branch, credentials, clusters[0])


def rotate_and_confirm_app_login(token, resource, credentials, cluster):
    namespace = resource_id(cluster['metadata']['namespace'])
    cluster_name = resource_id(cluster['metadata']['name'])
    username = credentials['username']
    native_api('POST', resource + '/credentials/rotate', token, {'username': username}, (204,))
    fresh = native_api('GET', resource + '/credentials', token)
    if any(fresh[field] != credentials[field] for field in ('hostname', 'port', 'dbname', 'username')):
        raise RuntimeError('Xata rotation changed the native branch connection identity.')
    if not fresh['password'] or fresh['password'] == credentials['password']:
        raise RuntimeError('Xata rotation did not return a fresh app credential.')
    print('::add-mask::' + fresh['password'], flush=True)
    secret_version = command(['kubectl', '-n', namespace, 'get', 'secret', cluster_name + '-app',
                              '-o', 'jsonpath={.metadata.resourceVersion}'])
    version = secret_version.stdout.strip()
    if secret_version.returncode or not version.isdecimal():
        raise RuntimeError('The isolated branch did not expose its native app password version.')
    deadline = time.monotonic() + 120
    while time.monotonic() < deadline:
        current = command(['kubectl', '-n', namespace, 'get', 'clusters.postgresql.cnpg.io',
                           cluster_name, '-o', 'json'])
        if current.returncode == 0:
            cluster = json.loads(current.stdout)
            status = cluster.get('status', {}).get('managedRolesStatus', {})
            synced = status.get('passwordStatus', {}).get(username, {}).get('resourceVersion')
            if synced == version:
                return fresh, cluster
        time.sleep(2)
    raise RuntimeError('The native Xata primary did not reconcile the rotated app password within 120 seconds.')


class NativeSqlReadinessError(RuntimeError):
    pass


def sql_readiness_category(stderr):
    message = stderr.lower()
    for detail, category in (
        ('password authentication failed', 'authentication'),
        ('database "', 'database'),
        ('no pg_hba.conf entry', 'host_access'),
        ('ssl', 'tls'),
        ('connection refused', 'connection_refused'),
        ('timeout expired', 'timeout'),
        ('server closed the connection', 'connection_closed'),
    ):
        if detail in message:
            return category
    return 'other'


def diagnose_branch_login(credentials, cluster):
    namespace = resource_id(cluster['metadata']['namespace'])
    primary = resource_id(cluster['status']['currentPrimary'])
    # Compare the public gateway result with the very same login against the owned primary.
    # Pass the credential over stdin so it is absent from process arguments and logs.
    result = subprocess.run(
        ['kubectl', '-n', namespace, 'exec', '-i', primary, '-c', 'postgres', '--',
         'sh', '-ec', 'IFS= read -r PGPASSWORD; export PGPASSWORD; exec psql -XqAt -h 127.0.0.1 "$@"',
         'psql', '-U', credentials['username'], '-d', credentials['dbname'], '-c', 'SELECT current_database()'],
        input=credentials['password'] + '\n', text=True, capture_output=True, timeout=25)
    if not result.returncode and result.stdout.strip() == credentials['dbname']:
        return 'accepted'
    return sql_readiness_category(result.stderr)


def accept_reader(credentials, branch, cluster):
    password = secrets.token_hex(32)
    print('::add-mask::' + password, flush=True)
    advertised = credentials.get('hostname', '')
    if not re.fullmatch(r'[A-Za-z0-9-]+(?:[.][A-Za-z0-9-]+)+', advertised) or not advertised.startswith(branch + '.'):
        raise NativeSqlReadinessError('The isolated Xata gateway did not advertise the exact native branch hostname.')
    # The upstream local Tilt profile forwards its native PostgreSQL gateway on 7654.
    # libpq uses the advertised branch name for SNI and only connects to runner loopback.
    environment = dict(os.environ, PGHOST=advertised, PGHOSTADDR='127.0.0.1', PGPORT='7654',
                       PGCONNECT_TIMEOUT='5', PGDATABASE=credentials['dbname'], PGSSLMODE='require')

    def sql(statement, *, reader=False):
        session = dict(environment, PGUSER='oasis_reader' if reader else credentials['username'],
                       PGPASSWORD=password if reader else credentials['password'])
        return command(['psql', '-XqAt', '-v', 'ON_ERROR_STOP=1', '-v', 'VERBOSITY=verbose', '-c', statement],
                       env=session)

    deadline = time.monotonic() + 45
    while True:
        check = sql('SELECT current_database();')
        if check.returncode == 0:
            if check.stdout.strip() != credentials['dbname']:
                raise NativeSqlReadinessError('Xata answered for an unexpected native database.')
            break
        if time.monotonic() >= deadline:
            category = sql_readiness_category(check.stderr)
            direct = diagnose_branch_login(credentials, cluster)
            raise NativeSqlReadinessError(f'Xata PostgreSQL readiness failed: gateway={category}, primary={direct}.')
        time.sleep(1)
    ids = sorted(str(uuid4()) for _ in range(3))
    values = ','.join(f"('{key}', true)" for key in ids) + f",('{uuid4()}', false)"
    operations = ['CREATE TABLE public.oasis_cql_teaching (id uuid PRIMARY KEY, is_public boolean NOT NULL)',
                  'CREATE TABLE public.oasis_cql_private (id uuid PRIMARY KEY)',
                  'INSERT INTO public.oasis_cql_teaching VALUES ' + values,
                  f"CREATE ROLE oasis_reader LOGIN PASSWORD '{password}'",
                  'GRANT USAGE ON SCHEMA public TO oasis_reader',
                  'GRANT SELECT ON public.oasis_cql_teaching TO oasis_reader']
    for position, operation in enumerate(operations, start=1):
        result = sql(operation)
        if result.returncode:
            states = re.findall(r'(?:ERROR|FATAL): +([0-9A-Z]{5}):', result.stderr)
            raise RuntimeError(f'Xata native setup statement {position} failed (SQLSTATE {states}).')
    select_public = 'SELECT id FROM public.oasis_cql_teaching WHERE is_public ORDER BY id'
    actual = sql(select_public, reader=True)
    if actual.returncode or actual.stdout.splitlines() != ids:
        raise RuntimeError('The Xata reader did not return the exact three teaching identities.')
    for statement in ('DELETE FROM public.oasis_cql_teaching', 'SELECT id FROM public.oasis_cql_private'):
        denied = sql(statement, reader=True)
        if denied.returncode == 0 or '42501' not in denied.stderr:
            raise RuntimeError('The native Xata reader did not enforce restricted access.')
    if sql(select_public, reader=True).stdout.splitlines() != ids:
        raise RuntimeError('The native Xata catalogue changed after the denied SQL operations.')
    Path(os.environ['XATA_RECEIPT']).write_text(json.dumps({'nativeBranchHealthy': True, 'nativeCredentialRotationVerified': True,
        'nativeReadIdsMatched': len(ids), 'restrictedWriteRejected': True, 'privateTableDenied': True}))


if __name__ == '__main__':
    with native_branch() as (credentials, branch, cluster):
        accept_reader(credentials, branch, cluster)
