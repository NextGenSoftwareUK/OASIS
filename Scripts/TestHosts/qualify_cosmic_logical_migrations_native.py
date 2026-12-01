#!/usr/bin/env python3
"""Focused M26 logical scalar migrations on the existing isolated native fixture; caller owns build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','FullyQualifiedName~LogicalMigrationSnapshotsAndInverseStepsAreFrozenAndRequireExplicitDefaults|FullyQualifiedName~NativeLogicalModelMigrationsPreserveDataAcrossReversibleChanges',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=logical-migrations-native.trx'],cwd=ROOT,check=True)
c=ET.parse(RESULTS/'logical-migrations-native.trx').find('.//{*}Counters')
assert c is not None and c.attrib['total']=='4' and c.attrib['passed']=='4' and c.attrib['failed']=='0'
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-logical-migrations-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==12 and r['ownedCleanupIds']==2 and r['successfulHolonWrites']==6
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==13
 assert set(r['evidence'])=={'immutableLogicalModelSnapshots','orderedReversibleMigrationPlan','aliasSwapBeforeWrite',
  'losslessNativeScalarDomainChange','explicitAddedDefault','retiredBeforeImagePreserved',
  'changedAddedValueNotDiscarded','expectedNativeRevisionRequired','foreignReadDoesNotGrantMigration',
  'upDownUpArchiveLifecycle','populatedNativeTypedQueries','sourceCallerAndUnmappedDataPreserved'} and all(r['evidence'].values())
compiled=os.environ.get('COSMIC_MODEL_BATCH_WEB4_BUILD_OWNER')!='outer'
if compiled:subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*BOUNDS],cwd=ROOT,check=True)
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'nativeProviders':['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS'],'managedPassed':1,'nativePassed':3,
 'namedScalarMigrationBreadthVerified':True,'migrationProviderDone':3,'migrationProviderTotal':3,
 'fullM26Complete':False,'physicalDdlVerified':False,'automaticStoreEnumeration':False,
 'actualWeb4Compiled':compiled,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+'\n',encoding='utf-8')
