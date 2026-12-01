#!/usr/bin/env python3
"""One representative current-graph M17 cohort; caller owns the producer/consumer build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','FullyQualifiedName~GetterOnlyStorageSlotAdmissionMatchesReflection|FullyQualifiedName~TypeFragmentModelCapturesAliasesInheritanceAndNativeRefusal|FullyQualifiedName~TypeFragmentModelRejectsDuplicateOwnershipAndDiscriminatorAliases|FullyQualifiedName~JoinedSubclassXmlCapturesNestedOwnershipAndAliases|FullyQualifiedName~JoinedSubclassXmlInvalidImportsRemainAtomic','--results-directory',str(RESULTS),'--logger','trx;LogFileName=materialization-admission.trx'],cwd=ROOT,check=True)
admission=ET.parse(RESULTS/'materialization-admission.trx').find('.//{*}Counters')
assert admission is not None and admission.attrib['total']=='5' and admission.attrib['passed']=='5' and admission.attrib['failed']=='0'
methods=['NativeBackingFieldsUseOneStorageSlotAcrossOrmPaths','NativeExplicitPrivateSettersHydrateTrackAndQuery','NativeOrdinaryClassesPersistQueryAndTrackWithoutHolonInheritance','NativeTypeFragmentsPreserveQueriesAndRequiredParts','NativeJoinedSubclassXmlPreservesQueriesAndRequiredParts']
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','|'.join('FullyQualifiedName~'+name for name in methods),'--results-directory',str(RESULTS),'--logger','trx;LogFileName=materialization-native.trx'],cwd=ROOT,check=True)
c=ET.parse(RESULTS/'materialization-native.trx').find('.//{*}Counters')
assert c is not None and c.attrib['total']=='15' and c.attrib['passed']=='15' and c.attrib['failed']=='0'
cohorts={
 'backing-field':(8,2,4,10,{'declaredFieldRoundtrip','nativeFieldFilterOrderProjection','fieldSnapshotsRestoreWithoutGetter','acknowledgedFieldUpdates','optionalNullOverridesConstructorDefault','immutableFluentFieldAlias','constraintsUseFieldValues','callerFieldIsolation'}),
 'private-setter':(7,1,2,8,{'privateScalarAliasWriteRead','domainMethodTrackedUpdate','nativeMappedPredicateProjection','xmlExplicitPrivateSetter','privateSetterConstraints','foreignScopePreserved','getterOnlyMappingRefused'}),
 'ordinary-class':(10,4,7,18,{'ordinaryClassNoBaseOrInterface','nativeScalarFilterOrderProjection','asyncNativeCardinalityReductionElement','trackedUpdateAndIdentityMap','staleNativeRevisionRejected','callerVisibilityPreserved','constructorOnlyReplacement','shadowNativeIdentity','immutableMappingAndContractIsolation','acknowledgedSoftDelete'})}
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 for name,(checks,ids,writes,timings,groups) in cohorts.items():
  r=json.loads((RESULTS/(store+'-'+name+'-native.json')).read_text(encoding='utf-8-sig'))
  assert r['provider']==store and r['checks']==checks and r['ownedCleanupIds']==ids and r['successfulHolonWrites']==writes
  assert r['nativeProviderVerified'] is True and r['exactCleanupVerified'] is True
  assert set(r['evidence'])==groups and all(r['evidence'].values()) and len(r['queryElapsedMilliseconds'])==timings
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-type-fragments-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==8 and r['ownedCleanupIds']==5 and r['successfulHolonWrites']==6
 assert r['nativeProviderVerified'] is True and r['exactCleanupVerified'] is True
 assert len(r['evidence'])==8 and all(r['evidence'].values()) and len(r['queryElapsedMilliseconds'])==18
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-joined-subclass-xml-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==8 and r['ownedCleanupIds']==5 and r['successfulHolonWrites']==6
 assert r['nativeProviderVerified'] is True and r['exactCleanupVerified'] is True
 assert len(r['evidence'])==8 and all(r['evidence'].values()) and len(r['queryElapsedMilliseconds'])==18
subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*BOUNDS],cwd=ROOT,check=True)
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source.json').write_text(json.dumps({'source':source,'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'nativePassed':15,'admissionControlsPassed':5,'joinedSubclassXmlControlsPassed':2,'joinedSubclassXmlProviderDone':3,'fullM04Complete':False,'namedM20BreadthVerified':True,'typeFragmentModelControlsPassed':2,'nativeTypeFragmentProviderDone':3,'fullM20Complete':False,'backingFieldsVerified':True,'privateSetterVerified':True,'constructorOnlyMaterializationVerified':True,'namedM17BreadthVerified':True,
 'readonlyFieldMutationSupported':False,'allAccessModeCombinationsVerified':False,'legacyHolonConstructorConstraintRemoved':False,
 'actualWeb4Compiled':True,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+'\n',encoding='utf-8')
