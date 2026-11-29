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
