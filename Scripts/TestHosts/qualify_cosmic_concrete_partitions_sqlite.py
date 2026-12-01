#!/usr/bin/env python3
"""One SQLite physical concrete-partition journey; existing isolated fixture and caller-owned build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];RESULTS=ROOT/'TestResults'/'Neo4jCurrent';RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
compiled=os.environ.get('COSMIC_MODEL_BATCH_WEB4_BUILD_OWNER')!='outer'
if compiled:subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*BOUNDS],cwd=ROOT,check=True)
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','FullyQualifiedName~NativeSqliteConcretePartitionsPreserveGlobalIdentityAndBaseQueries',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=concrete-partitions-native.trx'],cwd=ROOT,check=True)
c=ET.parse(RESULTS/'concrete-partitions-native.trx').find('.//{*}Counters')
assert c is not None and c.attrib['total']=='1' and c.attrib['passed']=='1' and c.attrib['failed']=='0'
for store in ['SQLLiteDBOASIS']:
 r=json.loads((RESULTS/(store+'-concrete-partitions-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==12 and r['ownedCleanupIds']==2 and r['successfulHolonWrites']==4
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==21
 assert 'tpc-sql-projection-visibility' in r['queryElapsedMilliseconds']
 assert 'tpc-authenticated-sql-and-ask-projection' in r['queryElapsedMilliseconds']
 assert set(r['evidence'])=={'nativeUpdateChangesRevision', 'archivedFullPayloadUnchanged', 'realPhysicalPartitionsRegistered', 'nativeBaseCountAndTakeZero', 'abstractBaseReturnsActualLeafTypes', 'legacyIdAndParentReturnFullPayload', 'ordinaryDetachedRouteAndDiscriminatorRestored', 'actorReadPolicyPreserved', 'actualStorageFencePublished', 'nativePayloadSeparateFromMinimalLocator', 'hardDeleteRemovesGlobalRoute', 'conflictingOrdinaryDiscriminatorRefusedAtomically'} and all(r['evidence'].values())
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source-concrete-partitions.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'nativeProviders':['SQLLiteDBOASIS'],'managedPassed':0,'nativePassed':1,
 'concretePartitionProviderDone':1,'concretePartitionProviderTotal':3,'fullM21Complete':False,
 'nativePhysicalPartitions':True,'managedPostFilterHydration':False,'schemaSetupExplicit':True,
 'acknowledgedBatchesPerProvider':4,'acknowledgedRowMutationsPerProvider':5,
 'actualWeb4Compiled':compiled,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+chr(10),encoding='utf-8')
