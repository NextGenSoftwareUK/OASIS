"""One build slot, in order: WEB4 build, the unit suites, the private Core tests and the ancestor-query tests.

Usage: python run_build_slot_suites.py <log folder> [steps to run, comma separated]
Run from a clean checkout. It starts one loopback MongoDB container for the database tests (only when the Unity editor is
closed) or uses the one left for it under that name, and removes that container afterwards. The ONODE.Core tests run with the one filter this PC allows: the ONET and
ONODEManager classes open listeners and are reported as not run.
"""
import os
import re
import shutil
import subprocess
import sys
import time

LOGS = sys.argv[1]
ONLY = sys.argv[2].split(',') if len(sys.argv) > 2 else None
ONODE_FILTER = 'FullyQualifiedName!~ONET&FullyQualifiedName!~ONODEManager'
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
os.chdir(ROOT)
os.makedirs(LOGS, exist_ok=True)

CONTAINER, PORT = 'atlas-claude-mongo', 27029
REPLICA = f'mongodb://127.0.0.1:{PORT}/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000'
DIRECT = f'mongodb://127.0.0.1:{PORT}/?directConnection=true&serverSelectionTimeoutMS=2000'
CORE = 'OASIS Architecture/NextGenSoftware.OASIS.API.Core'
WEB = 'ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI'
ONODE_TESTS = 'ONODE/TestProjects/NextGenSoftware.OASIS.API.ONODE.Core.UnitTests'
STORAGE = 'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.'
FLAGS = ['-m:1', '-nr:false', '-p:UseSharedCompilation=false']
results = []
created = []


def say(message):
    line = time.strftime('%H:%M:%S ') + message
    print(line, flush=True)
    with open(os.path.join(LOGS, 'run.log'), 'a', encoding='utf-8') as log:
        log.write(line + '\n')
        log.flush()
        os.fsync(log.fileno())


def output(*command):
    return subprocess.run(command, capture_output=True, text=True, errors='replace').stdout


def running(*names):
    tasks = output('tasklist').lower()
    return any(line.split()[0] in names for line in tasks.splitlines() if line.split())


def clean_outputs():
    tracked = subprocess.run(['git', 'ls-files', '--recurse-submodules', '-z'], capture_output=True).stdout
    folders = set()
    for name in tracked.decode('utf-8', 'replace').split('\0'):
        parts = name.split('/')[:-1]
        folders.update('/'.join(parts[:i]) for i in range(1, len(parts) + 1))
    removed = 0
    for root, dirs, _ in os.walk('.'):
        for name in list(dirs):
            if name in ('bin', 'obj'):
                path = os.path.join(root, name).replace('\\', '/')[2:]
                if path not in folders:
                    shutil.rmtree('\\\\?\\' + os.path.abspath(path), ignore_errors=True)
                    dirs.remove(name)
                    removed += 1
            elif name in ('.git', 'node_modules'):
                dirs.remove(name)
    say(f'cleaned {removed} bin/obj folders')


def step(name, arguments, env=None):
    if ONLY and name not in ONLY:
        return True
    say('start ' + name)
    log_path = os.path.join(LOGS, name + '.log')
    extra = ['--blame-hang-timeout', '10m'] if arguments[0] == 'test' else []
    with open(log_path, 'w') as log:
        code = subprocess.run(['dotnet'] + arguments + FLAGS + extra, stdout=log, stderr=subprocess.STDOUT,
                              env=env, creationflags=subprocess.BELOW_NORMAL_PRIORITY_CLASS).returncode
    with open(log_path, encoding='utf-8', errors='replace') as log:
        totals = [line.strip() for line in log if re.search(r'Passed!|Failed!|Error\(s\)|Total tests:', line)]
    # A filtered run that matches nothing exits 0; that is not a pass.
    ran = arguments[0] != 'test' or any('Total' in line for line in totals)
    results.append((name, code, ' | '.join(totals[-2:]) if ran else 'NO TESTS RAN'))
    say(f'end {name} exit {code}')
    return code == 0


def start_mongo():
    """Returns (ready, started_docker)."""
    if running('unity.exe'):
        say('NOT RUN: database tests, the Unity editor is open')
        return False, False
    started = False
    if subprocess.run(['docker', 'info'], capture_output=True).returncode:
        subprocess.run(['docker', 'desktop', 'start'], check=True, timeout=300)
        started = True
    # One may have been left running for this slot; it is used as it is and removed here when the tests are done.
    left = CONTAINER in output('docker', 'ps', '--format', '{{.Names}}').split()
    if not left:
        subprocess.run(['docker', 'run', '-d', '--name', CONTAINER, '--memory', '1g', '--cpus', '2', '-p',
                        f'127.0.0.1:{PORT}:{PORT}', 'mongo:8.0.15', '--replSet', 'oasisRecoveryRs', '--port', str(PORT),
                        '--bind_ip_all'], check=True, timeout=300)
    created.append(CONTAINER)

    def shell(script):
        return output('docker', 'exec', CONTAINER, 'mongosh', '--quiet', '--port', str(PORT), '--eval', script)

    initiate = f"rs.initiate({{_id:'oasisRecoveryRs',members:[{{_id:0,host:'127.0.0.1:{PORT}'}}]}}).ok"
    for _ in range(60):
        if shell(initiate).strip() == '1':
            break
        if left:
            break
        time.sleep(1)
    for _ in range(60):
        if shell('db.hello().isWritablePrimary').strip() == 'true':
            return True, started
        time.sleep(1)
    say('NOT RUN: database tests, the replica set did not become writable')
    return False, started


say(f'head {output("git", "rev-parse", "HEAD").strip()}')
assert not output('git', 'status', '--porcelain', '--untracked-files=no').strip(), 'the checkout has uncommitted changes'
assert not running('dotnet.exe', 'testhost.exe', 'msbuild.exe'), 'another build is running'
assert shutil.disk_usage(ROOT).free > 15 * 2 ** 30, 'under 15 GB free'
clean_outputs()

docker_started = False
try:
    if step('build-web4', ['build', WEB + '/NextGenSoftware.OASIS.API.ONODE.WebAPI.csproj']):
        step('core-unit', ['test', CORE + '.UnitTests/NextGenSoftware.OASIS.API.Core.UnitTests.csproj'])
        step('onode-unit', ['test', ONODE_TESTS + '/NextGenSoftware.OASIS.API.ONODE.Core.UnitTests.csproj',
                            '--filter', ONODE_FILTER])
        step('web4-unit', ['test', WEB + '.UnitTests/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.csproj'])
        step('sqlite-ancestor', ['test', STORAGE + 'SQLLiteDBOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests.csproj',
                                 '--filter', 'FullyQualifiedName~NativeCqlAncestor'])
        wanted = ONLY is None or {'mongo-ancestor', 'core-private'} & set(ONLY)
        ready, docker_started = start_mongo() if wanted else (False, False)
        if ready:
            env = dict(os.environ, SUBSCRIPTION_TEST_MONGODB_URI=REPLICA, OASIS_OWNED_RECOVERY_REPLICA_URI=DIRECT,
                       OASIS_MONGO_METADATA_URI=REPLICA)
            step('mongo-ancestor', ['test', STORAGE + 'MongoDBOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests.csproj',
                                    '--filter', 'FullyQualifiedName~NativeMongoInheritedReads'], env)
            step('core-private', ['test', CORE + '/Tests/SubscriptionUsage/SubscriptionUsage.Tests.csproj'], env)
finally:
    if created:
        subprocess.run(['docker', 'rm', '-f', '-v', CONTAINER], capture_output=True)
    # Docker was started for these tests (here or by the session that left the container): close it when nothing else runs.
    if (docker_started or created) and not output('docker', 'ps', '-q').strip():
        subprocess.run(['docker', 'desktop', 'stop'], capture_output=True)
    clean_outputs()
    for name, code, totals in results:
        say(f'RESULT {name}: exit {code}. {totals}')
    say('NOT RUN: ONODE.Core ONET and ONODEManager classes (listeners); Neo4j ancestor test (GitHub later); '
        'M4 HTTP tests (M4 is not in this set).')
    say('done')
