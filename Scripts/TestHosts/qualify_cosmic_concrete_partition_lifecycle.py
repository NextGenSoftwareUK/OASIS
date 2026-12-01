#!/usr/bin/env python3
"""One isolated physical concrete-partition journey; existing isolated fixture and caller-owned build lease."""
import json,os,subprocess,sys,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];RESULTS=ROOT/'TestResults'/'Neo4jCurrent';RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
assert os.environ.get('GITHUB_ACTIONS') == 'true'
suites = {
    'mongo': ('MongoDBOASIS', 'Mongo'),
    'neo': ('Neo4jOASIS', 'Neo'),
}
store, test_provider = suites[sys.argv[1]]
if store == 'MongoDBOASIS':
    assert os.environ.get('SUBSCRIPTION_TEST_MONGODB_URI') == (
        'mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000')
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
compiled=os.environ.get('COSMIC_MODEL_BATCH_WEB4_BUILD_OWNER')!='outer'
if compiled:subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*BOUNDS],cwd=ROOT,check=True)
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter',f'FullyQualifiedName~Native{test_provider}ConcretePartitionsPreserveGlobalIdentityAndBaseQueries',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=concrete-partitions-native.trx'],cwd=ROOT,check=True)
c=ET.parse(RESULTS/'concrete-partitions-native.trx').find('.//{*}Counters')
assert c is not None and c.attrib['total']=='1' and c.attrib['passed']=='1' and c.attrib['failed']=='0'
r=json.loads((RESULTS/(store+'-concrete-partitions-native.json')).read_text(encoding='utf-8-sig'))
assert r['provider']==store and r['checks']==(13 if store=='Neo4jOASIS' else 12) and r['ownedCleanupIds']==(3 if store=='Neo4jOASIS' else 2) and r['successfulHolonWrites']==(5 if store=='Neo4jOASIS' else 4)
assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==(22 if store=='Neo4jOASIS' else 21)
assert 'tpc-sql-projection-visibility' in r['queryElapsedMilliseconds']
if store == 'MongoDBOASIS':
    assert 'tpc-authenticated-sql-and-ask-projection' in r['queryElapsedMilliseconds']
else:
    assert 'tpc-authenticated-sql-projection' in r['queryElapsedMilliseconds']
expected_evidence={'nativeUpdateChangesRevision', 'archivedFullPayloadUnchanged', 'realPhysicalPartitionsRegistered', 'nativeBaseCountAndTakeZero', 'abstractBaseReturnsActualLeafTypes', 'legacyIdAndParentReturnFullPayload', 'ordinaryDetachedRouteAndDiscriminatorRestored', 'actorReadPolicyPreserved', 'actualStorageFencePublished', 'nativePayloadSeparateFromMinimalLocator', 'hardDeleteRemovesGlobalRoute', 'conflictingOrdinaryDiscriminatorRefusedAtomically'}
if store == 'Neo4jOASIS':
    expected_evidence.add('hardDeleteReceiptRecoveredAndReplayed')
assert set(r['evidence']) == expected_evidence and all(r['evidence'].values())
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source-concrete-partitions.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'nativeProviders':[store],'managedPassed':0,'nativePassed':1,
 'concretePartitionProvidersVerifiedByRun':1,'concretePartitionProviderTotal':3,'fullM21Complete':False,
 'nativePhysicalPartitions':True,'managedPostFilterHydration':False,'schemaSetupExplicit':True,
 'acknowledgedBatchesPerProvider':5 if store=='Neo4jOASIS' else 4,'acknowledgedRowMutationsPerProvider':6 if store=='Neo4jOASIS' else 5,
 'actualWeb4Compiled':compiled,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+chr(10),encoding='utf-8')
