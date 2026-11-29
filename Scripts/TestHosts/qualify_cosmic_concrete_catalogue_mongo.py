import json
import os
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path


root = Path(__file__).resolve().parents[2]
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT'] = str(root)
results = root / 'TestResults/Neo4jCurrent'
results.mkdir(parents=True, exist_ok=True)
assert os.environ.get('GITHUB_ACTIONS') == 'true'
assert os.environ.get('SUBSCRIPTION_TEST_MONGODB_URI') == (
    'mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000')
bounds = ['-m:2', '-nr:false', '-p:UseSharedCompilation=false']
project = 'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests'
subprocess.run(['dotnet', 'test', project, *bounds, '--filter',
    'FullyQualifiedName~NativeMongoConcreteCatalogueCreatesOwnedCollections',
    '--results-directory', str(results), '--logger', 'trx;LogFileName=concrete-catalogue-native.trx'],
    cwd=root, check=True)
counters = ET.parse(results / 'concrete-catalogue-native.trx').find('.//{*}Counters')
assert counters is not None and counters.attrib['total'] == counters.attrib['passed'] == '1' and counters.attrib['failed'] == '0'
report = json.loads((results / 'MongoDBOASIS-concrete-catalogue-native.json').read_text(encoding='utf-8-sig'))
assert report['provider'] == 'MongoDBOASIS' and report['checks'] == 3
assert report['ownedCleanupIds'] == report['successfulHolonWrites'] == 0
assert report['nativeProviderVerified'] and report['exactCleanupVerified']
assert set(report['evidence']) == {'explicitRegistrationAcknowledged', 'actualPartitionsAndCatalogPersisted', 'registrationIdempotent'}
assert all(report['evidence'].values())
source = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=root, text=True).strip()
assert source == os.environ['GITHUB_SHA']
core = subprocess.check_output(['git', 'rev-parse', 'HEAD:OASIS Architecture/NextGenSoftware.OASIS.API.Core'],
    cwd=root, text=True).strip()
(results / 'source-concrete-catalogue.json').write_text(json.dumps(dict(source=source, core=core,
    sqliteEvidenceReused=True, mongoCatalogueQualified=True, nativeM21Qualified=False, databaseCleanupVerified=True), indent=2) + '\n')
