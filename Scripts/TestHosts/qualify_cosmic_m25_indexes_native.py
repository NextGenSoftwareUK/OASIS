#!/usr/bin/env python3
"""Canonical model native-index slice only; the existing CI job owns isolated SDK hosts and one provider build lease."""
import json,os,subprocess,sys,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
assert sys.argv[1:] in ([], ['migration-additions'], ['receipt-admission'])
include_plan = sys.argv[1:] == ['migration-additions']
receipt_admission = sys.argv[1:] == ['receipt-admission']
managed = 4 if receipt_admission else (3 if include_plan else 2)
build_args = ['-m:2', '-nr:false', '-p:UseSharedCompilation=false']
plan_filter = 'FullyQualifiedName~MigrationBundleManifestProfilesAndExactDefaultsAreDeterministic|' if include_plan else ''
base_filter = (plan_filter + 'FullyQualifiedName~ModelIndexesFreezeCanonicalNonuniqueCollectionWideDeclarations|'
    'FullyQualifiedName~ModelIndexOperatorDenialAndUndefinedOperationsNeverDispatch')
if receipt_admission:
 base_filter = 'FullyQualifiedName~NativeIndexOperatorRejectsUnboundOrContradictoryReceipts|FullyQualifiedName~NativeIndexPlanReportsConfirmedPrefixWhenAnAdditionFails|FullyQualifiedName~NativeIndexPlanRefusesEveryDropWhenOneReviewedIndexIsRetained|FullyQualifiedName~PhysicalIndexDeploymentRestoresExactPendingAttemptWithoutCreditingAnUncertainOutcome'
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',
 *build_args,'--filter',
 base_filter+'|FullyQualifiedName~NativeModelIndexesCreateInspectDropWithoutChangingDataOrActorVisibility',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=model-index-native.trx'],cwd=ROOT,check=True)
counts=ET.parse(RESULTS/'model-index-native.trx').find('.//{*}Counters')
assert counts is not None and counts.attrib['total']==str(managed+3) and counts.attrib['passed']==str(managed+3) and counts.attrib['failed']=='0'
evidence={'frozenCanonicalIndexModel','realNativeCreateAndCatalog','fullSpecificationOwnedCleanup','collectionWideNonuniqueProfile',
 'unchangedPersistentValuesAndRevision','actorVisibilityUnchanged','operatorAdmissionRequired','optimizerUsageNotClaimed','physicalMigrationAdditionAdmission','physicalMigrationRetirementGuard','physicalMigrationInspection','physicalMigrationPlanFingerprint','physicalMigrationApplyAdditions','physicalMigrationApplyRetirements','physicalIndexDeploymentHistory','publicIndexDeploymentHost'}
for provider in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 report=json.loads((RESULTS/(provider+'-model-index-native.json')).read_text(encoding='utf-8-sig'))
 assert report['provider']==provider and report['checks']==7 and report['successfulHolonWrites']==7 and report['ownedCleanupIds']==3
 assert report['nativeProviderVerified'] and report['exactCleanupVerified'] and len(report['queryElapsedMilliseconds'])==12
 assert set(report['evidence'])==evidence and all(report['evidence'].values())
def git(*args):
 return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD')
assert source==os.environ['GITHUB_SHA']
if include_plan or receipt_admission:
 subprocess.run(['dotnet', 'build', 'ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI', *build_args], cwd=ROOT, check=True)
(RESULTS/'source-model-index.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'managedPassed':managed,'nativePassed':3,'physicalMigrationAdditionAdmission':True,'physicalMigrationRetirementGuard':True,'physicalMigrationPlanManagedVerified':include_plan,'actualWeb4Compiled':include_plan or receipt_admission,'receiptAdmissionVerified':receipt_admission,'physicalMigrationInspectionVerified':True,'physicalMigrationPlanFingerprintVerified':True,'physicalMigrationApplyAdditionsVerified':True,'physicalMigrationApplyRetirementsVerified':True,'physicalIndexDeploymentHistoryVerified':True,'publicIndexDeploymentHostVerified':True,'canonicalModelIndexProviderDone':3,'canonicalModelIndexProviderTotal':3,
 'collectionWideNonuniqueCatalogSlice':True,'fullM25Complete':False,'customMetadataIndexesSupported':False,
 'uniqueConstraintsSupported':False,'optimizerUsageProven':False,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+'\n',encoding='utf-8')
