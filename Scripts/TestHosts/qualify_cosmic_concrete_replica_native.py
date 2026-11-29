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
trx = 'concrete-replica-native.trx'
suite = sys.argv[1] if len(sys.argv)>1 else 'neo-sqlite'
provider,test,count = {
    'neo-sqlite': ('Neo4jOASIS','NativeNeoConcreteReplicaPreservesRoutesInBothDirections',2),
    'neo-mongo': ('Neo4jOASIS','NativeNeoMongoConcreteReplicaPreservesRoutesInBothDirections',2),
    'mongo-sqlite': ('MongoDBOASIS','NativeMongoConcreteReplicaPreservesRoutesInBothDirections',2),
}[suite]
subprocess.run(['dotnet', 'test', project, '-m:2', '-nr:false', '-p:UseSharedCompilation=false',
                '--filter', f'FullyQualifiedName~{test}',
                '--results-directory', str(results), '--logger', f'trx;LogFileName={trx}'],
               cwd=root, check=True)
counters = ET.parse(results / trx).find('.//{*}Counters')
assert counters is not None and counters.attrib['total'] == counters.attrib['passed'] == '1' and counters.attrib['failed'] == '0'
report = json.loads((results / f'{provider}-concrete-replica-native.json').read_text(encoding='utf-8-sig'))
assert report['provider'] == provider and report['checks'] == 4
assert report['ownedCleanupIds'] == count and report['successfulHolonWrites'] == 2 * count
assert report['nativeProviderVerified'] and report['exactCleanupVerified']
assert set(report['evidence']) == {'sourceCommittedWithConcreteCapture', 'targetAppliedToItsOwnNativeBinding',
                                   'targetReplayedWithoutRevisionChange', 'targetPointReadReturnedRoutedPayload'}
assert all(report['evidence'].values())
source = subprocess.check_output(['git','rev-parse','HEAD'],cwd=root,text=True).strip()
assert source == os.environ['GITHUB_SHA']
