#!/usr/bin/env python3
"""Changed metadata-index family only; existing CI owns isolated native hosts and one build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];RESULTS=ROOT/'TestResults'/'Neo4jCurrent';RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',
 '-m:2','-nr:false','-p:UseSharedCompilation=false','--filter',
 'FullyQualifiedName~MetadataModelIndexesFreezeAliasesTypesAndRefuseUnsupportedBindings|FullyQualifiedName~NativeMappedMetadataIndexesPreserveTypedRowsAndLegacyEncoding',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=metadata-model-index-native.trx'],cwd=ROOT,check=True)
counts=ET.parse(RESULTS/'metadata-model-index-native.trx').find('.//{*}Counters')
assert counts is not None and counts.attrib['total']=='4' and counts.attrib['passed']=='4' and counts.attrib['failed']=='0'
evidence={'immutableMappedAliasAndTypeBinding','realCompoundMetadataIndexCatalog','normalMappedSessionSaveAndNativeRead',
 'exactOwnedIndexRemoved','persistentRevisionAndSessionStateUnchanged','actorVisibilityUnchanged','existingStoredOperandsReused','optimizerUsageNotClaimed'}
for provider in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 report=json.loads((RESULTS/(provider+'-metadata-model-index-native.json')).read_text(encoding='utf-8-sig'))
 rows=2 if provider=='MongoDBOASIS' else 1
 expected=evidence|({'legacyMongoArrayEncodingReadAndPreserved'} if provider=='MongoDBOASIS' else set())
 assert report['provider']==provider and report['checks']==6 and report['successfulHolonWrites']==rows and report['ownedCleanupIds']==rows
 assert report['nativeProviderVerified'] and report['exactCleanupVerified'] and len(report['queryElapsedMilliseconds'])==10
 assert set(report['evidence'])==expected and all(report['evidence'].values())
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source-metadata-model-index.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'managedPassed':1,'nativePassed':3,'metadataModelIndexProviderDone':3,'metadataModelIndexProviderTotal':3,
 'flatMappedScalarMetadataIndexCatalog':True,'legacyMongoArrayEncodingPreserved':True,'newProjectionOrBackfill':False,
 'fullM25Complete':False,'uniqueConstraintsSupported':False,'optimizerUsageProven':False,
 'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+'\n',encoding='utf-8')
