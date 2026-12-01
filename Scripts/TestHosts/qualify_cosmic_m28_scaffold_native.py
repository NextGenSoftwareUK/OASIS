#!/usr/bin/env python3
"""M28 discovery plus explicit typed import/query slices; caller owns the provider build lease."""
import json, os, re, subprocess, xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
version=subprocess.check_output(['dotnet','--version'],cwd=ROOT,text=True).strip()
sdks=subprocess.check_output(['dotnet','--list-sdks'],cwd=ROOT,text=True).splitlines()
selected=[match for line in sdks if (match:=re.fullmatch(r'([^ ]+) \[(.+)\]',line.strip())) and match.group(1)==version]
assert len(selected)==1, 'Use the existing selected SDK; do not install a compiler for this cohort.'
compiler=Path(selected[0].group(2))/version/'Roslyn'/'bincore'/'csc.dll'
assert compiler.is_file(), 'Selected SDK compiler is unavailable.'
os.environ['OASIS_SCAFFOLD_CSC_PATH']=str(compiler.resolve())
bounds=['-m:2','-nr:false','-p:UseSharedCompilation=false']
project='Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests'
managed=['DatabaseFirstScaffoldIsDeterministicAndPreservesSafeAliases','DatabaseFirstScaffoldRefusesUnsafeNamesAndWrongScalarDomains','DatabaseFirstTypedImportBindingPreservesContractAndAtomicAdmission']
subprocess.run(['dotnet','test',project,*bounds,'--filter','|'.join('FullyQualifiedName~'+name for name in managed),
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=dbfirst-scaffold-managed.trx'],cwd=ROOT,check=True)
def passed(file,total):
 counters=ET.parse(RESULTS/file).find('.//{*}Counters')
 assert counters is not None and counters.attrib['total']==str(total) and counters.attrib['passed']==str(total) and counters.attrib['failed']=='0'
passed('dbfirst-scaffold-managed.trx',3)
subprocess.run(['dotnet','test',project,*bounds,'--no-build','--filter',
 'FullyQualifiedName~NativeDatabaseFirstScaffoldCompilesAndMaterializesReadOnlySources',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=dbfirst-scaffold-native.trx'],cwd=ROOT,check=True)
passed('dbfirst-scaffold-native.trx',3)
groups={'realNativeSchemaEvidence','deterministicSafeSourceGeneration','generatedCSharpCompiled','readonlyNativeRecordMaterialization',
 'opaqueNativeIdentityPreserved','generatedOrdinaryModelBuildAndUse','directSourceBindingExplicitlyUnclaimed','nativeSourcePreservedAndCleaned'}
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 report=json.loads((RESULTS/(store+'-database-first-scaffold-native.json')).read_text(encoding='utf-8-sig'))
 assert report['provider']==store and report['checks']==8 and report['successfulHolonWrites']==0 and report['ownedCleanupIds']==0
 assert report['nativeProviderVerified'] is True and report['exactCleanupVerified'] is True
 assert set(report['evidence'])==groups and all(report['evidence'].values()) and len(report['queryElapsedMilliseconds'])==8
 compiled=RESULTS/'GeneratedScaffolds'/store
 proof=json.loads((compiled/'compile.json').read_text(encoding='utf-8-sig'))
 assert proof['provider']==store and proof['compiled'] is True and proof['fullM28Complete'] is False and proof['directNativeQueryBinding'] is False
 assert re.fullmatch('[0-9a-f]{64}',proof['assemblySha256']) and set(proof['sourceFiles'])=={'Record.cs','Record.Mapping.cs'}
 assert all((compiled/file).is_file() for file in proof['sourceFiles'])
 assert (compiled/'assembly.sha256').read_text(encoding='utf-8-sig').strip()==proof['assemblySha256']
subprocess.run(['dotnet','test',project,*bounds,'--no-build','--filter',
 'FullyQualifiedName~NativeDatabaseFirstTypedImportQueriesAndReimportsGeneratedModel',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=dbfirst-typed-import-native.trx'],cwd=ROOT,check=True)
passed('dbfirst-typed-import-native.trx',3)
typed_groups=groups|{'typedContractBeforeAuthorizedImport','generatedPopulatedNativeQuery',
 'stableReimportAndStoredContractDecode','typedCallerVisibilityPreserved'}
typed_writes=0
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 report=json.loads((RESULTS/(store+'-database-first-typed-import-native.json')).read_text(encoding='utf-8-sig'))
 assert report['provider']==store and report['checks']==12 and report['ownedCleanupIds']==2
 assert 2<=report['successfulHolonWrites']<=4
 typed_writes+=report['successfulHolonWrites']
 assert report['nativeProviderVerified'] is True and report['exactCleanupVerified'] is True
 assert set(report['evidence'])==typed_groups and all(report['evidence'].values()) and len(report['queryElapsedMilliseconds'])==14
 compiled=RESULTS/'GeneratedScaffolds'/store/'typed-import'
 proof=json.loads((compiled/'compile.json').read_text(encoding='utf-8-sig'))
 assert proof['provider']==store and proof['compiled'] is True and proof['fullM28Complete'] is False and proof['directNativeQueryBinding'] is False
 assert re.fullmatch('[0-9a-f]{64}',proof['assemblySha256']) and set(proof['sourceFiles'])=={'Record.cs','Record.Mapping.cs'}
 assert all((compiled/file).is_file() for file in proof['sourceFiles'])
 assert (compiled/'assembly.sha256').read_text(encoding='utf-8-sig').strip()==proof['assemblySha256']
subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*bounds],cwd=ROOT,check=True)
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'dbfirst-scaffold-source.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'managedControlsPassed':3,'nativeProvidersPassed':3,'nativeCasesPassed':6,'generatedSourcesCompiled':6,'readonlyNativeMaterializationVerified':True,
 'sourcePreservationVerified':True,'sourceFixtureRowsPerProvider':2,'holonWrites':typed_writes,'dataImports':6,'typedImportProvidersPassed':3,'typedReimportPreservesIdentity':True,
 'directNativeQueryBinding':False,'fullM28Complete':False,'actualWeb4Compiled':True,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+'\n',encoding='utf-8')