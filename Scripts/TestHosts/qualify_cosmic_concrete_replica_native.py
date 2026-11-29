import json
import os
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
subprocess.run(['dotnet', 'test', project, '-m:2', '-nr:false', '-p:UseSharedCompilation=false',
                '--filter', 'FullyQualifiedName~NativeNeoConcreteReplicaPreservesRouteOnSqlite',
                '--results-directory', str(results), '--logger', f'trx;LogFileName={trx}'],
               cwd=root, check=True)
counters = ET.parse(results / trx).find('.//{*}Counters')
assert counters is not None and counters.attrib['total'] == counters.attrib['passed'] == '1' and counters.attrib['failed'] == '0'
report = json.loads((results / 'Neo4jOASIS-concrete-replica-native.json').read_text(encoding='utf-8-sig'))
assert report['provider'] == 'Neo4jOASIS' and report['checks'] == 4
assert report['ownedCleanupIds'] == 1 and report['successfulHolonWrites'] == 2
assert report['nativeProviderVerified'] and report['exactCleanupVerified']
assert set(report['evidence']) == {'sourceCommittedWithConcreteCapture', 'targetAppliedToItsOwnNativeBinding',
                                   'targetReplayedWithoutRevisionChange', 'targetPointReadReturnedRoutedPayload'}
assert all(report['evidence'].values())
source = subprocess.check_output(['git','rev-parse','HEAD'],cwd=root,text=True).strip()
assert source == os.environ['GITHUB_SHA']
