#!/usr/bin/env python3
"""Explicit native stored-domain uniqueness only; existing CI owns isolated SDK hosts and one outer build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];RESULTS=ROOT/'TestResults'/'Neo4jCurrent';RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',
 '-m:2','-nr:false','-p:UseSharedCompilation=false','--filter',
 'FullyQualifiedName~NativeUniqueModelPolicyRequiresExplicitCoverageAndOperatorAdmission|FullyQualifiedName~NativeUniqueIndexesAndConstraintsRejectDuplicatesAtomicallyAndDropCleanly',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=unique-model-index-native.trx'],cwd=ROOT,check=True)
counters=ET.parse(RESULTS/'unique-model-index-native.trx').find('.//{*}Counters')
assert counters is not None and counters.attrib['total']=='4' and counters.attrib['passed']=='4' and counters.attrib['failed']=='0'
expected={'explicitNativeStoredDomainPolicy','canonicalAndMappedNativeUniqueness','actualNativeConstraintCatalog',
 'compoundKeysAllowDistinctTuples','nullOrMissingMetadataExcluded','duplicateStagesFaultAndRequireRollback',
 'failedBatchLeavesDataAndRevisionsUnchanged','foreignReadsAndWritesRemainDenied','exactConstraintAndIndexCleanup',
 'duplicatesSaveOnlyAfterDrop','logicalFullCoverageNotClaimed'}
for provider in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 report=json.loads((RESULTS/(provider+'-unique-model-index-native.json')).read_text(encoding='utf-8-sig'))
 writes=6 if provider=='MongoDBOASIS' else 5;owned=7 if provider=='MongoDBOASIS' else 6
 evidence=expected|({'legacyMongoLogicalDuplicateExplicitlyExcludedAndPreserved'} if provider=='MongoDBOASIS' else set())
 assert report['provider']==provider and report['checks']==9 and report['successfulHolonWrites']==writes and report['ownedCleanupIds']==owned
 assert report['nativeProviderVerified'] and report['exactCleanupVerified'] and len(report['queryElapsedMilliseconds'])==16
 assert set(report['evidence'])==evidence and all(report['evidence'].values())
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source-unique-model-index.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'managedPassed':1,'nativePassed':3,'nativeStoredUniqueProviderDone':3,'nativeStoredUniqueProviderTotal':3,
 'canonicalAndMappedNativeUniqueCatalogVerified':True,'nativeConflictRollbackVerified':True,
 'explicitCoveragePolicyRequired':True,'ignoreMissingOrNullScalarMembers':True,'queryDefaultsImputed':False,
 'legacyMongoArrayOfArraysInsideMetadataUniqueDomain':False,'legacyMongoArrayBytesAndReadSemanticsPreserved':True,
 'fullLogicalUniqueCoverage':False,'fullM25Complete':False,'perContractOrTenantUniqueScopesSupported':False,
 'newProjectionOrBackfill':False,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+chr(10),encoding='utf-8')
