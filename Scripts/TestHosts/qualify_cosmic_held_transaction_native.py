#!/usr/bin/env python3
"""Held native transaction owner and changed owned-write regression; caller owns the build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','FullyQualifiedName~PessimisticWriteLockAdmissionRefusesUnsupportedOwnerWithoutDispatch|FullyQualifiedName~PessimisticWriteLockNativeFailureAndMutationRequireRollback|FullyQualifiedName~NativeIsolationAdmissionRefusesUnsupportedBeforeOpeningAndPreservesBounds',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=write-lock-controls.trx'],cwd=ROOT,check=True)
a=ET.parse(RESULTS/'write-lock-controls.trx').find('.//{*}Counters')
assert a is not None and a.attrib['total']=='3' and a.attrib['passed']=='3' and a.attrib['failed']=='0'
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','FullyQualifiedName~NativeHeldTransactionsKeepProvisionalWritesAndReadsInsideOneOwner|FullyQualifiedName~NativeHeldOwnerPreservesExistingMixedUnitOfWork|FullyQualifiedName~NativeHeldOwnedPreparationEnforcesPermissionsAndDefersPublication|FullyQualifiedName~NativeHeldSessionDefersPublicationAcrossFlushesAndEnlistsQueries|FullyQualifiedName~NativePessimisticWriteLocksHoldExcludeAndReleaseWithPermissionChecks|FullyQualifiedName~NativeExplicitIsolationProfilesPreserveActualStoreVisibility',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=held-transaction-native.trx'],cwd=ROOT,check=True)
ns={'t':'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
c=ET.parse(RESULTS/'held-transaction-native.trx').find('.//t:Counters',ns)
assert c is not None and c.attrib['total']=='18' and c.attrib['passed']=='18' and c.attrib['failed']=='0'
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-held-transaction-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==(12 if store=='SQLLiteDBOASIS' else 11) and r['ownedCleanupIds']==2 and r['successfulHolonWrites']==3
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==21
 expected={'privateAuthorityReadsEnlistedWithoutGrant','nativeUniqueClaimsShareTransaction','heldNativeOwner','provisionalWriteWithoutSavedAcknowledgement','readOwnUncommittedWrites',
  'outsideReadCannotSeeProvisionalWrites','sequentialNativeRevisionUpdate','immutableProvisionalSnapshots',
  'acknowledgedCommitAndRollback','capturedCallerPolicy','cancelBeforeCommitDoesNotDispatch'}
 if store=='SQLLiteDBOASIS': expected.add('sqliteNativeSavepointRollbackKeepsReceiptsAligned')
 assert set(r['evidence'])==expected and all(r['evidence'].values())
 old=json.loads((RESULTS/(store+'-held-owner-mixed-uow-native.json')).read_text(encoding='utf-8-sig'))
 assert old['provider']==store and old['nativeProviderVerified'] and old['exactCleanupVerified']
 assert old['checks']==26 and old['successfulHolonWrites']==4 and all(old['evidence'].values())
 r=json.loads((RESULTS/(store+'-held-owned-preparation-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==11 and r['ownedCleanupIds']==2 and r['successfulHolonWrites']==2
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==11
 assert set(r['evidence'])=={'sharedOwnedPreparation','generatedIdentityDeferred','provisionalPublicationRefused',
  'acknowledgedTrackedPublication','writePermissionEnforced','rollbackLeavesCallerUnpublished','precreatedQueryBoundAtExecution','privateRevisionContinuation','latestCommittedPublicationPreservesLaterEdits','selectiveOriginalCallerPublication','loweredTypedSetRecipeRetained'} and all(r['evidence'].values())
 r=json.loads((RESULTS/(store+'-held-session-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==(94 if store=='SQLLiteDBOASIS' else 91) and r['ownedCleanupIds']==27 and r['successfulHolonWrites']==23
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==167
 expected={'knownCommitSurvivesLocalPublicationFailure','statelessHeldFreshUntrackedReads','statelessPrecreatedLinqAndScalarEnlisted','statelessExplicitConditionalUpdate','statelessCompoundStatementsEnlisted','statelessProvisionalFlagsWaitForCommit','statelessIndependentOperationPublication','statelessSourceLeaseRequiresFreshSnapshot','statelessRollbackLeavesSourcesUnpublished','statelessForeignWritesDenied','statelessAsyncDisposeRollsBack','statelessStatementCannotEscapeOwner','plainClassHeldRowsAndScalars','plainClassTrackingPreservesCaller','plainClassKeysWaitForCommit','plainClassPostFlushEditsPreserved','plainClassRollbackRetainsPendingObjects','plainClassOrdinarySaveAfterRollback','plainClassHeldDeleteAcknowledged','plainClassAsyncDisposeRollsBack','cachedSplitFragmentsReauthorizeCurrentGrant','explicitRefreshNeverAutoFlushes','stagedReloadKeepsIdentityAndRevisionPrivate','splitReloadDiscardsUnstagedDeleteAndEdits','generatedParentsSamePrivatePlan','earlierFlushParentIdentityResolved','generatedParentIdsWaitForCommit','generatedParentRollbackPreservesReferences','generatedReferenceCyclesRefused','generatedMixedCyclesRefused','explicitParentConflictRefused','heldSplitNativeReadYourWrites','heldSplitTrackingNeverAcceptsProvisional','heldSplitRepeatedFlushSameCommit','heldSplitPostFlushEditsPreserved','heldSplitStagedDeleteIncludesFragments','heldSplitRollbackPreservesCallers','stagedGeneratedDatabaseValuesDetached','synchronousSplitDefaultsRefused','synchronousSplitScalarRemainsNative','detachedSplitHydrationNative','detachedSplitDoesNotTrackOrRewrite','pendingSplitValuesPreserved','splitUpdateSameNativeUnitOfWork','temporalSplitDefaultsRefused','temporalUnrelatedModelsRemainAdmitted','heldTemporalNativeArchive','ordinaryTemporalIgnoresPendingEdits','heldTemporalIgnoresUnflushedEdits','heldTemporalCurrentGrantEnforced','heldTemporalRollbackPreservesCaller','heldGraphReadYourWrites','heldGraphNodesChargeTotalBudget','heldGraphRollbackPreservesCallers','ordinaryUniqueKeyOwnerPreserved','heldUniqueKeyReadYourWritesEnlisted','heldUniqueKeyForeignHolderHidden','stagedSaveThenDeletePublishesFinalState','heldProjectedSetRowsEnlisted','heldProjectedSetCountEnlisted','heldProjectedSetNumericEnlisted','heldSetSelectedCompositionEnlisted','heldEntitySelectedCompositionEnlisted','heldEntitySelectedCardinalityEnlisted','heldEntitySelectedNumericEnlisted','heldEntitySelectedAllEnlisted','heldSelectedCompositionEnlisted','heldSelectedCardinalityEnlisted','heldSelectedNumericEnlisted','heldSelectedAllEnlisted','publicHeldSession','deferredIdentityAndRevisionAcceptance','precreatedFutureEnlists',
  'trackingResolvesOriginalWithoutAcceptance','multipleFlushesOneNativeCommit','postFlushEditsPreserved','lifecycleWaitsForCommit',
  'autoFlushAndRollbackPreservePendingEdits','foreignWriteDenied','heldCardinalityEnlisted','heldSelectedScalarEnlisted','heldProjectionEnlisted','heldGroupingEnlisted','heldEntityElementEnlisted','heldEntitySetsEnlisted','heldJoinEnlisted','heldEntityCompositionEnlisted','heldEntityProjectionEnlisted','heldEntityCountEnlisted','heldSetCountEnlisted','heldSetProjectionEnlisted'}
 if store=='SQLLiteDBOASIS': expected.update(('sqliteManagedSavepointRestoresPrivatePublication','sqliteStatelessSavepointReleasesWriteLease','sqlitePocoSavepointKeepsRolledBackDeletePending'))
 assert set(r['evidence'])==expected and all(r['evidence'].values())
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-pessimistic-write-lock-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==9 and r['ownedCleanupIds']==1 and r['successfulHolonWrites']==3
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==26
 assert set(r['evidence'])=={'heldSdkWriteExclusion','truthfulRecordOrDatabaseScope','lockAcknowledgementWithoutPersistence','unchangedRevisionMetadataAndPersistentValues','rollbackReleasesForRealWriter','commitReleasesForRealWriter','publicReadDoesNotGrantWriteLock','originalRevisionRequiredAndFaultsUntilRollback','statefulAndStatelessNativeLockSurfaces'} and all(r['evidence'].values())
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-isolation-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==7 and r['ownedCleanupIds']==1
 assert r['successfulHolonWrites']==(2 if store=='SQLLiteDBOASIS' else 3)
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==10
 assert set(r['evidence'])=={'explicitNativeIsolationProfile','unsupportedIsolationRefusedBeforeOwner',
  'fixedProviderIsolationTruthfullyReported','nativeWithinOwnerVisibility','outsideChangesRespectAcceptedIsolation',
  'rollbackReleasesNativeOwner','freshWriterAfterRelease'} and all(r['evidence'].values())
subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*BOUNDS],cwd=ROOT,check=True)
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source.json').write_text(json.dumps({'source':source,'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'heldNativeProviders':['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS'],'heldProviderDone':3,'heldProviderTotal':3,'nativePassed':18,'isolationControlsPassed':1,'nativeIsolationProviderDone':3,'nativeIsolationProviderTotal':3,'namedO05NativeIsolationBreadthVerified':True,'allIsolationLevelsSupported':False,'nativeIsolationProfiles':{'MongoDBOASIS':'Snapshot','SQLLiteDBOASIS':'Serializable','Neo4jOASIS':'ReadCommitted'},'writeLockControlsPassed':2,'pessimisticWriteLockProviderDone':3,'pessimisticWriteLockProviderTotal':3,'namedO02WriteLockBreadthVerified':True,'allLockModesAndGrantProfilesSupported':False,'ownedPreparationNativeVerified':True,'privateAuthorityReadsEnlisted':True,'provisionalKernelOnly':False,'publicSessionRowWorkflowVerified':True,'heldCardinalityNativeVerified':True,'heldSelectedScalarNativeVerified':True,'heldProjectionGroupingNativeVerified':True,'heldSetJoinNativeVerified':True,'heldComposedReadNativeVerified':True,'heldSelectedCompositionNativeVerified':True,'heldEntitySelectedCompositionNativeVerified':True,'heldSetSelectedCompositionNativeVerified':True,'heldProjectedSetsNativeVerified':True,'stagedSaveThenDeleteNativeVerified':True,'heldUniqueKeyNativeVerified':True,'heldGraphNativeVerified':True,'heldTemporalNativeVerified':True,'detachedSplitReadNativeVerified':True,
 'publicSessionOwnedWriteEnlistmentComplete':True,'fullO03Complete':True,'fullEfNhParityComplete':False,'actualWeb4Compiled':True,
 'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+'\n',encoding='utf-8')
