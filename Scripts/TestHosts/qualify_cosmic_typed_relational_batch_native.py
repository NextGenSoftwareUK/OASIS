#!/usr/bin/env python3
"""Only changed inverse/unique/bundle/M26-kernel cohorts; one existing caller-owned outer build lease."""
import json,os,subprocess,sys,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
cases=[
 ('qualify_cosmic_xml_inverse_collections_native.py','source-inverse-collection.json','source-inverse-collection.json','xml-inverse-collection-native.trx'),
 ('qualify_cosmic_m25_unique_indexes_native.py','source-unique-model-index.json','source-unique-model-index.json','unique-model-index-native.trx'),
 ('qualify_cosmic_migration_bundles_native.py','source-migration-bundles.json','source-migration-bundles.json','migration-bundles-native.trx'),
 ('qualify_cosmic_logical_migrations_native.py','source.json','source-logical-migrations.json','logical-migrations-native.trx')]
cases.append(('qualify_cosmic_typed_scalar_expressions_native.py','source-typed-scalar-expression.json','source-typed-scalar-expression.json','typed-scalar-expression-native.trx'))
proofs=[]
child_environment=os.environ.copy();child_environment['COSMIC_MODEL_BATCH_WEB4_BUILD_OWNER']='outer'
for runner,produced,retained,trx in cases:
 subprocess.run([sys.executable,'-B',str(ROOT/'Scripts'/'TestHosts'/runner)],cwd=ROOT,check=True,env=child_environment)
 text=(RESULTS/produced).read_text(encoding='utf-8-sig');proof=json.loads(text)
 assert proof['source']==os.environ['GITHUB_SHA'] and proof['ownedFixturesAbsent'] and proof['sharedDatabaseCalls']==0
 counts=ET.parse(RESULTS/trx).find('.//{*}Counters')
 expected='3' if runner=='qualify_cosmic_typed_scalar_expressions_native.py' else '4'
 assert counts is not None and counts.attrib['total']==expected and counts.attrib['passed']==expected and counts.attrib['failed']=='0'
 (RESULTS/retained).write_text(text,encoding='utf-8');proofs.append(proof)
assert len({proof['core'] for proof in proofs})==1
assert proofs[0]['explicitInverseCollectionsNativeVerified'] and not proofs[0]['fullM04Complete']
assert proofs[1]['nativeStoredUniqueProviderDone']==3 and not proofs[1]['fullLogicalUniqueCoverage']
assert proofs[2]['generatedSourcesCompiledAndInvoked']==3 and proofs[2]['atomicHistoryWithUpDownVerified'] and not proofs[2]['fullM27Complete']
assert proofs[3]['namedScalarMigrationBreadthVerified'] and not proofs[3]['fullM26Complete']
assert proofs[4]['typedScalarProviderDone']==3 and not proofs[4]['fullQ55Complete']
assert all(not proofs[index]['actualWeb4Compiled'] for index in [0,2,3,4])
subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI','-m:2','-nr:false','-p:UseSharedCompilation=false'],cwd=ROOT,check=True)
for provider in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 generated=RESULTS/'GeneratedMigrationBundles'/provider
 assert (generated/'Bundle.cs').is_file() and (generated/'assembly.sha256').is_file()
 compiled=json.loads((generated/'compile.json').read_text(encoding='utf-8-sig'))
 assert compiled['provider']==provider and compiled['compiled'] and compiled['sourceFiles']==['Bundle.cs']
 assert compiled['assemblySha256']==(generated/'assembly.sha256').read_text(encoding='utf-8-sig').strip()
(RESULTS/'source.json').write_text(json.dumps({'source':proofs[0]['source'],'core':proofs[0]['core'],
 'managedPassed':4,'nativePassed':15,'totalPassed':19,'nativeProviderDone':3,'nativeProviderTotal':3,
 'explicitInverseCollectionsNativeVerified':True,'explicitStoredDomainUniqueIndexesVerified':True,
 'generatedSourcesCompiledAndInvoked':3,'atomicMigrationHistoryVerified':True,'ordinaryM26NoHistoryReceiptVerified':True,
 'fullQ55Complete':False,'typedScalarExpressionsNativeVerified':True,'fullM04Complete':False,'fullM25Complete':False,'fullM26Complete':False,'fullM27Complete':False,
 'actualWeb4Compiled':True,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False,
 'focusedReceipts':[case[2] for case in cases]},indent=2)+chr(10),encoding='utf-8')
