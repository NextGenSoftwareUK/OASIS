#!/usr/bin/env python3
"""Focused real typed XML references; existing isolated native hosts and caller-owned build lease."""
import json,os,subprocess,sys,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent';RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
if sys.argv[1:] == ['type-defaults']:
    assert os.environ.get('GITHUB_ACTIONS') == 'true'
    trx = 'xml-type-defaults-native.trx'
    subprocess.run(['dotnet', 'test',
        'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests', *BOUNDS,
        '--filter', 'FullyQualifiedName~NativeXmlRootTypeDefaultsResolveEnrolledHolonAndOrdinaryClass',
        '--results-directory', str(RESULTS), '--logger', f'trx;LogFileName={trx}'], cwd=ROOT, check=True)
    counters = ET.parse(RESULTS / trx).find('.//{*}Counters')
    assert counters is not None and counters.attrib['total'] == counters.attrib['passed'] == '3'
    assert counters.attrib['failed'] == '0'
    providers = ['MongoDBOASIS', 'SQLLiteDBOASIS', 'Neo4jOASIS']
    for provider in providers:
        report = json.loads((RESULTS / f'{provider}-xml-type-defaults-native.json').read_text(encoding='utf-8-sig'))
        assert report['provider'] == provider and report['checks'] == 8
        assert report['ownedCleanupIds'] == report['successfulHolonWrites'] == 3
        assert report['nativeProviderVerified'] and report['exactCleanupVerified']
        assert report['evidence']['rootNamespaceAndAssemblyResolvedOnlyEnrolledTypes']
        assert len(report['evidence']) == 8 and all(report['evidence'].values())
    subprocess.run(['dotnet', 'build', 'ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI', *BOUNDS], cwd=ROOT, check=True)
    source = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip()
    assert source == os.environ['GITHUB_SHA']
    (RESULTS / 'source-xml-type-defaults.json').write_text(json.dumps({
        'source': source, 'nativeProviders': providers, 'nativePassed': 3, 'actualWeb4Compiled': True,
        'ownedFixturesAbsent': True, 'sharedDatabaseCalls': 0, 'deployed': False,
    }) + '\n', encoding='utf-8')
    sys.exit(0)
if sys.argv[1:] == ['ordinal-like']:
    assert os.environ.get('GITHUB_ACTIONS') == 'true'
    trx = 'ordinal-like-native.trx'
    subprocess.run(['dotnet', 'test',
        'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests', *BOUNDS,
        '--filter', 'FullyQualifiedName~NativeOrdinalLikeCompilesSqlAndPreservesUnicodeAndAuthorization',
        '--results-directory', str(RESULTS), '--logger', f'trx;LogFileName={trx}'], cwd=ROOT, check=True)
    counters = ET.parse(RESULTS / trx).find('.//{*}Counters')
    assert counters is not None and counters.attrib['total'] == counters.attrib['passed'] == '3'
    assert counters.attrib['failed'] == '0'
    providers = ['MongoDBOASIS', 'SQLLiteDBOASIS', 'Neo4jOASIS']
    for provider in providers:
        report = json.loads((RESULTS / f'{provider}-ordinal-like-native.json').read_text(encoding='utf-8-sig'))
        assert report['provider'] == provider and report['checks'] == 3
        assert report['ownedCleanupIds'] == report['successfulHolonWrites'] == 5
        assert report['nativeProviderVerified'] and report['exactCleanupVerified']
        assert set(report['evidence']) == {'oneUnicodeScalarAndEscapedLiterals', 'interiorWildcardAndBoundPattern',
            'strictOrdinalNegationAndForeignRowsRemainHidden'}
        assert all(report['evidence'].values())
    subprocess.run(['dotnet', 'build', 'ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI', *BOUNDS], cwd=ROOT, check=True)
    source = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip()
    assert source == os.environ['GITHUB_SHA']
    (RESULTS / 'source-ordinal-like.json').write_text(json.dumps({
        'source': source, 'nativeProviders': providers, 'nativePassed': 3, 'actualWeb4Compiled': True,
        'ownedFixturesAbsent': True, 'sharedDatabaseCalls': 0, 'deployed': False,
    }) + '\n', encoding='utf-8')
    sys.exit(0)
if sys.argv[1:] in (['required-reference'], ['nested-reference']):
    assert os.environ.get('GITHUB_ACTIONS') == 'true'
    nested = sys.argv[1:] == ['nested-reference']
    report_stem = 'xml-nested-reference' if nested else 'xml-required-reference'
    trx = f'{report_stem}-native.trx'
    target = ('FullyQualifiedName~NativeXmlNestedRequiredColumnUsesExistingReferenceOwner|'
              'FullyQualifiedName~NestedXmlReferenceRejectsAmbiguousColumnsAndConstraints') if nested else (
                  'FullyQualifiedName~NativeXmlRequiredReferencePersistsAndRejectsClear')
    subprocess.run(['dotnet', 'test',
        'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests', *BOUNDS,
        '--filter', target,
        '--results-directory', str(RESULTS), '--logger', f'trx;LogFileName={trx}'], cwd=ROOT, check=True)
    counters = ET.parse(RESULTS / trx).find('.//{*}Counters')
    assert counters is not None and counters.attrib['total'] == counters.attrib['passed'] == ('4' if nested else '3')
    assert counters.attrib['failed'] == '0'
    for provider in ('MongoDBOASIS', 'SQLLiteDBOASIS', 'Neo4jOASIS'):
        report = json.loads((RESULTS / f'{provider}-{report_stem}-native.json').read_text(encoding='utf-8-sig'))
        assert report['provider'] == provider and report['checks'] == 3
        assert report['ownedCleanupIds'] == 2 and report['successfulHolonWrites'] == 1
        assert report['nativeProviderVerified'] and report['exactCleanupVerified']
        assert all(report['evidence'].values()) and len(report['evidence']) == 3
    subprocess.run(['dotnet', 'build', 'ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI', *BOUNDS], cwd=ROOT, check=True)
    sys.exit(0)
assert not sys.argv[1:], 'Unknown XML qualification suite'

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
