import json
import os
import sys
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
results = root / 'TestResults/Neo4jCurrent'
results.mkdir(parents=True, exist_ok=True)
assert os.environ.get('GITHUB_ACTIONS') == 'true'
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT'] = str(root)
project = 'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests'
suite = sys.argv[1] if len(sys.argv)>1 else 'neo-sqlite'
if suite == 'baseline-source-completion':
    from time import monotonic, sleep

    container = 'owned-cosmic-baseline-source'
    image = 'neo4j:5.26.0-community@sha256:5a015e53de1895e7eee1574ae0325cf8c4b89587222778108c594bdd45a474b5'
    assert subprocess.run(['docker', 'container', 'inspect', container], capture_output=True).returncode != 0
    subprocess.run(['docker', 'run', '--detach', '--name', container, '-p', '127.0.0.1:17687:7687',
                    '-e', 'NEO4J_AUTH=neo4j/oasis-local-test-only', image], check=True)
    try:
        deadline = monotonic() + 120
        while subprocess.run(['docker', 'exec', container, 'cypher-shell', '-u', 'neo4j', '-p',
                              'oasis-local-test-only', 'RETURN 1'], capture_output=True, timeout=10).returncode:
            if monotonic() >= deadline:
                raise TimeoutError('Owned Neo4j fixture did not become ready.')
            sleep(2)
        os.environ['OASIS_OWNED_NEO4J_URI'] = 'bolt://127.0.0.1:17687'
        os.environ['OASIS_OWNED_NEO4J_WORK'] = str(results)
        trx = 'concrete-baseline-source-completion.trx'
        test = 'NativeNeoConcreteBaselineCompletesHeldSourceDelivery'
        subprocess.run(['dotnet', 'test', project, '-m:2', '-nr:false', '-p:UseSharedCompilation=false',
                        '--filter', f'FullyQualifiedName~{test}', '--results-directory', str(results),
                        '--logger', f'trx;LogFileName={trx}'], cwd=root, check=True)
        counters = ET.parse(results / trx).find('.//{*}Counters')
        assert counters is not None and counters.attrib['total'] == counters.attrib['passed'] == '1'
        state = root / 'LocalState/COSMIC/Neo4jSourceCompletionCurrent'
        manifest = json.loads((state / 'fixture.json').read_text())
        assert manifest['cleaned'] and manifest['partition'] and len(manifest['operations']) == 5
        target = results / 'source-baseline-completion-target.db'
        assert all(not path.exists() for path in [target, Path(str(target) + '-wal'), Path(str(target) + '-shm'),
            *(state / name for name in ('application.json', 'application.json.lock', 'application.json.tmp'))])
    finally:
        subprocess.run(['docker', 'rm', '--force', container], check=True)
    assert subprocess.run(['docker', 'container', 'inspect', container], capture_output=True).returncode != 0
    (results / 'concrete-baseline-source-completion.json').write_text(json.dumps({
        'source': os.environ['GITHUB_SHA'], 'nativePassed': 1, 'exactCleanupVerified': True,
        'sourceDeliveryCompleted': True, 'journalReplayStable': True, 'nextDeliveryCompleted': True
    }) + '\n')
    sys.exit(0)

baseline = suite.startswith('baseline-')
report_type = 'baseline' if baseline else 'replica'
trx = f'concrete-{report_type}-native.trx'
provider,test,count = {
    'neo-sqlite': ('Neo4jOASIS','NativeNeoConcreteReplicaPreservesRoutesInBothDirections',2),
    'neo-mongo': ('Neo4jOASIS','NativeNeoMongoConcreteReplicaPreservesRoutesInBothDirections',2),
    'mongo-sqlite': ('MongoDBOASIS','NativeMongoConcreteReplicaPreservesRoutesInBothDirections',2),
    'baseline-neo-sqlite': ('Neo4jOASIS','NativeConcreteBaselinesCoverNeoAndSqlite',2),
    'baseline-neo-mongo': ('Neo4jOASIS','NativeConcreteBaselinesCoverNeoAndMongo',2),
}[suite]
subprocess.run(['dotnet', 'test', project, '-m:2', '-nr:false', '-p:UseSharedCompilation=false',
                '--filter', f'FullyQualifiedName~{test}',
                '--results-directory', str(results), '--logger', f'trx;LogFileName={trx}'],
               cwd=root, check=True)
counters = ET.parse(results / trx).find('.//{*}Counters')
assert counters is not None and counters.attrib['total'] == counters.attrib['passed'] == '1' and counters.attrib['failed'] == '0'
report = json.loads((results / f'{provider}-concrete-{report_type}-native.json').read_text(encoding='utf-8-sig'))
assert report['provider'] == provider and report['checks'] == 4
assert report['ownedCleanupIds'] == count and report['successfulHolonWrites'] == 2 * count
assert report['nativeProviderVerified'] and report['exactCleanupVerified']
expected = {'sourceCommittedWithConcreteCapture', 'targetAppliedToItsOwnNativeBinding',
                                   'targetReplayedWithoutRevisionChange', 'targetPointReadReturnedRoutedPayload'}
if baseline:
    expected = {'boundReceiptWasAbsentBeforeInitialization', 'bothNativeBaselineWritesAcknowledged',
                'reviewedFingerprintMatchesCommittedReceipt', 'readBackUsedTargetConcreteRoute'}
assert set(report['evidence']) == expected and all(report['evidence'].values())
source = subprocess.check_output(['git','rev-parse','HEAD'],cwd=root,text=True).strip()
assert source == os.environ['GITHUB_SHA']
