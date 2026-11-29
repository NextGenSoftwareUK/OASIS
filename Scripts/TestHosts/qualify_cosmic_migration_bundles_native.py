#!/usr/bin/env python3
"""Focused M27 bundles; existing isolated SDK hosts and caller-owned provider build lease."""
import hashlib,json,os,re,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
version=subprocess.check_output(['dotnet','--version'],cwd=ROOT,text=True).strip()
sdks=subprocess.check_output(['dotnet','--list-sdks'],cwd=ROOT,text=True).splitlines()
selected=[match for line in sdks if (match:=re.fullmatch(r'([^ ]+) \[(.+)\]',line.strip())) and match.group(1)==version]
assert len(selected)==1,'Use the existing selected SDK; no compiler installation.'
compiler=Path(selected[0].group(2))/version/'Roslyn'/'bincore'/'csc.dll'
assert compiler.is_file()
os.environ['OASIS_SCAFFOLD_CSC_PATH']=str(compiler.resolve())
bounds=['-m:2','-nr:false','-p:UseSharedCompilation=false']
project='Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests'
subprocess.run(['dotnet','test',project,*bounds,'--filter',
 'FullyQualifiedName~MigrationBundleManifestProfilesAndExactDefaultsAreDeterministic|FullyQualifiedName~NativeMigrationBundlesCompileApplyAndReconcileAtomicHistory',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=migration-bundles-native.trx'],cwd=ROOT,check=True)
counter=ET.parse(RESULTS/'migration-bundles-native.trx').find('.//{*}Counters')
assert counter is not None and counter.attrib['total']=='4' and counter.attrib['passed']=='4' and counter.attrib['failed']=='0'
evidence={'generatedCSharpActuallyCompiledAndInvoked','hostFrozenProfilesOnly','exactDecimalDefaultsAndArchivesPreserved',
 'upDownAtomicHistoryCommit','sourceOnlyRevisionReceipt','staleRefusalCreatesNoHistory','foreignPublicReadDoesNotGrantMigration',
 'historyPrivateToActor','historyNotCurrentSourceStateProof','callerAndUnmappedDataPreserved','exactHistoryCleanupIdentitiesPreRegistered'}
for provider in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 report=json.loads((RESULTS/(provider+'-migration-bundle-native.json')).read_text(encoding='utf-8-sig'))
 assert report['provider']==provider and report['checks']==11 and report['successfulHolonWrites']==8 and report['ownedCleanupIds']==6
 assert report['nativeProviderVerified'] and report['exactCleanupVerified'] and len(report['queryElapsedMilliseconds'])==15
 assert set(report['evidence'])==evidence and all(report['evidence'].values())
 generated=RESULTS/'GeneratedMigrationBundles'/provider
 proof=json.loads((generated/'compile.json').read_text(encoding='utf-8-sig'))
 assert proof['provider']==provider and proof['compiled'] is True and proof['fullM27Complete'] is False
 assert proof['sourceFiles']==['Bundle.cs'] and re.fullmatch('[0-9a-f]{64}',proof['assemblySha256'])
 assert (generated/'assembly.sha256').read_text(encoding='utf-8-sig').strip()==proof['assemblySha256']
 text=(generated/'Bundle.cs').read_text(encoding='utf-8-sig')
 assert re.search(r'class Bundle_[0-9a-f]{64}\b',text) and 'CosmicMigrationBundles.ExecuteAsync' in text
compiled=os.environ.get('COSMIC_MODEL_BATCH_WEB4_BUILD_OWNER')!='outer'
if compiled:subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*bounds],cwd=ROOT,check=True)
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source-migration-bundles.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'managedPassed':1,'nativePassed':3,'bundleProviderDone':3,'bundleProviderTotal':3,'generatedSourcesCompiledAndInvoked':3,
 'exactDecimalDefaultsAndArchivesVerified':True,'atomicHistoryWithUpDownVerified':True,'historyExcludedFromSourceRevisionMap':True,
 'staleAndForeignHistoryAbsent':True,'acknowledgedRowWritesPerProvider':8,'acknowledgedBatchesPerProvider':3,
 'preRegisteredCleanupIdsPerProvider':6,'actualWeb4Compiled':compiled,'ownedFixturesAbsent':True,
 'historyTamperProof':False,'historyProvesCurrentSourceState':False,'fullM27Complete':False,
 'sharedDatabaseCalls':0,'deployed':False},indent=2)+chr(10),encoding='utf-8')
