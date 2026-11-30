#!/usr/bin/env python3
"""Actual three-SDK resumable migration fixture; caller owns one build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','FullyQualifiedName~NativeResumableLogicalMigrationsCommitProgressAcrossBoundedBatches',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=resumable-migrations-native.trx'],cwd=ROOT,check=True)
c=ET.parse(RESULTS/'resumable-migrations-native.trx').find('.//{*}Counters')
assert c is not None and c.attrib['total']=='3' and c.attrib['passed']=='3' and c.attrib['failed']=='0'
evidence={'thirtyThreeRecordsAcrossTwoBatches','persistedJobResumeUpAndDown','atomicJobSourceHistoryCommit',
 'sourceOnlyRevisionReceipts','staleJobRevisionRefusesWithoutHistory','operationIdentityNeverReplays',
 'exactDecimalAndUnmappedValuesPreserved','publicReadDoesNotGrantMigration','privateActorOwnedProgressAndHistory',
 'emptyDrainIsSnapshotObservationOnly','actualNativeTypedReloads','cleanupIdentitiesRegisteredBeforeDispatch','heldBatchStateReconciliation'}
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-resumable-migrations-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==12 and r['ownedCleanupIds']==44 and r['successfulHolonWrites']==11
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==12
 assert set(r['evidence'])==evidence and all(r['evidence'].values())
compiled=os.environ.get('COSMIC_MODEL_BATCH_WEB4_BUILD_OWNER')!='outer'
if compiled:subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*BOUNDS],cwd=ROOT,check=True)
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source-resumable-migrations.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'nativeProviders':['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS'],'managedPassed':0,'nativePassed':3,
 'resumableMigrationProviderDone':3,'resumableMigrationProviderTotal':3,'recordsPerNativeFixture':33,
 'nonemptyBatchesPerDirection':2,'emptyDrainStepsPerDirection':1,'successfulAcknowledgedBatchesPerProvider':11,
 'jobProgressSourceAndHistoryAtomic':True,'heldBatchStateReconciliation':True,'drainedAtSnapshotIsPermanentCompletion':False,
 'explicitConfiguredStorageIdentitySetupPerProvider':1,'ordinaryBeginAddsIdentityReads':False,
 'fullM26Complete':False,'physicalDdlVerified':False,'actualWeb4Compiled':compiled,
 'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+'\n',encoding='utf-8')
