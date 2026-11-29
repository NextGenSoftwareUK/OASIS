#!/usr/bin/env python3
"""Focused real typed XML references; existing isolated native hosts and caller-owned build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent';RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','FullyQualifiedName~TypedXmlReferenceAdmissionIsAtomicAndRequiresRealDiscriminatorTargets|FullyQualifiedName~NativeXmlTypedReferencesUseRealTargetsAndAuthorizedNativeReads',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=xml-fixed-reference-native.trx'],cwd=ROOT,check=True)
c=ET.parse(RESULTS/'xml-fixed-reference-native.trx').find('.//{*}Counters')
assert c is not None and c.attrib['total']=='4' and c.attrib['passed']=='4' and c.attrib['failed']=='0'
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-xml-fixed-reference-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==14 and r['ownedCleanupIds']==3 and r['successfulHolonWrites']==3
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==17
 assert set(r['evidence'])=={'typedNavigationWithoutEmbedding','nativeDiscriminatorTargetIdentity','freshAuthorizedReferenceLoad',
  'sameSessionIdentityResolution','foreignTargetRemainsHidden','publicOwnerDoesNotGrantWrite','explicitRebindCapturesForeignKey',
  'clearRemovesOldForeignKey','targetRowsNeverCascade','directClearRefusedBeforeWrite','explicitXmlAllowlistMapping',
  'modelCopyRetainsAssociation','reloadInvalidatesIgnoredNavigation','navigationBaselinesFollowSessionLifetime'} and all(r['evidence'].values())
subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*BOUNDS],cwd=ROOT,check=True)
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'nativeProviders':['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS'],'managedPassed':1,'nativePassed':3,
 'fixedTypedReferenceProviderDone':3,'fixedTypedReferenceProviderTotal':3,'explicitTypedNavigationNativeVerified':True,
 'fullM04Complete':False,'nativeForeignKeyConstraintsCreated':False,'targetExistenceGuaranteedBySet':False,
 'implicitCascadeSupported':False,'automaticLazyLoadingSupported':False,
 'actualWeb4Compiled':True,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+'\n',encoding='utf-8')
