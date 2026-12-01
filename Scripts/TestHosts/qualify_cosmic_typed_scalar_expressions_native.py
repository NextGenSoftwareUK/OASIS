#!/usr/bin/env python3
"""Focused typed scalar CASE/COALESCE; isolated shipping native providers, one caller-owned build lease."""
import json,os,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];RESULTS=ROOT/'TestResults'/'Neo4jCurrent';RESULTS.mkdir(parents=True,exist_ok=True)
os.environ['OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT']=str(ROOT)
BOUNDS=['-m:2','-nr:false','-p:UseSharedCompilation=false']
subprocess.run(['dotnet','test','Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests',*BOUNDS,
 '--filter','FullyQualifiedName~NativeTypedScalarExpressionsUseMultiplePathsAndSelectedBranches',
 '--results-directory',str(RESULTS),'--logger','trx;LogFileName=typed-scalar-expression-native.trx'],cwd=ROOT,check=True)
c=ET.parse(RESULTS/'typed-scalar-expression-native.trx').find('.//{*}Counters')
assert c is not None and c.attrib['total']=='3' and c.attrib['passed']=='3' and c.attrib['failed']=='0'
for store in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 r=json.loads((RESULTS/(store+'-typed-scalar-expression-native.json')).read_text(encoding='utf-8-sig'))
 assert r['provider']==store and r['checks']==8 and r['ownedCleanupIds']==6 and r['successfulHolonWrites']==2
 assert r['nativeProviderVerified'] and r['exactCleanupVerified'] and len(r['queryElapsedMilliseconds'])==6
 assert set(r['evidence'])=={'exactDecimalAndUtc', 'requiredConditionInvalidRefused', 'typedPathBranches', 'multiPathConditions', 'callerVisibilityPreserved', 'nestedCaseAndCoalesce', 'unchosenInvalidBranchIgnored', 'legacySimpleScalarsPreserved'} and all(r['evidence'].values())
compiled=os.environ.get('COSMIC_MODEL_BATCH_WEB4_BUILD_OWNER')!='outer'
if compiled:subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',*BOUNDS],cwd=ROOT,check=True)
def git(*args):return subprocess.check_output(['git',*args],cwd=ROOT,text=True).strip()
source=git('rev-parse','HEAD');assert source==os.environ['GITHUB_SHA']
(RESULTS/'source-typed-scalar-expression.json').write_text(json.dumps({'source':source,
 'core':git('-C','OASIS Architecture/NextGenSoftware.OASIS.API.Core','rev-parse','HEAD'),
 'nativeProviders':['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS'],'managedPassed':0,'nativePassed':3,
 'typedScalarProviderDone':3,'typedScalarProviderTotal':3,'fullQ55Complete':False,
 'nativeConditionalExpressions':True,'managedUserExpressionEvaluation':False,
 'acknowledgedBatchesPerProvider':2,'acknowledgedRowMutationsPerProvider':6,
 'actualWeb4Compiled':compiled,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False},indent=2)+chr(10),encoding='utf-8')
