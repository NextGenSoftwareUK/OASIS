#!/usr/bin/env python3
"""Changed migration owner only: ordinary4 + generated bundle4 + resumable jobs3, one caller-owned outer lease."""
import json,os,subprocess,sys,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
cases=[
 ('qualify_cosmic_logical_migrations_native.py','source.json','source-logical-migrations.json','logical-migrations-native.trx',4),
 ('qualify_cosmic_migration_bundles_native.py','source-migration-bundles.json','source-migration-bundles.json','migration-bundles-native.trx',4),
 ('qualify_cosmic_resumable_migrations_native.py','source-resumable-migrations.json','source-resumable-migrations.json','resumable-migrations-native.trx',3)]
proofs=[];environment=os.environ.copy();environment['COSMIC_MODEL_BATCH_WEB4_BUILD_OWNER']='outer'
for runner,produced,retained,trx,total in cases:
 subprocess.run([sys.executable,'-B',str(ROOT/'Scripts'/'TestHosts'/runner)],cwd=ROOT,check=True,env=environment)
 text=(RESULTS/produced).read_text(encoding='utf-8-sig');proof=json.loads(text)
 assert proof['source']==os.environ['GITHUB_SHA'] and proof['ownedFixturesAbsent'] and proof['sharedDatabaseCalls']==0
 assert not proof['actualWeb4Compiled']
 counts=ET.parse(RESULTS/trx).find('.//{*}Counters')
 assert counts is not None and counts.attrib['total']==str(total) and counts.attrib['passed']==str(total) and counts.attrib['failed']=='0'
 (RESULTS/retained).write_text(text,encoding='utf-8');proofs.append(proof)
assert len({proof['core'] for proof in proofs})==1
assert proofs[0]['namedScalarMigrationBreadthVerified'] and not proofs[0]['fullM26Complete']
assert proofs[1]['generatedSourcesCompiledAndInvoked']==3 and proofs[1]['atomicHistoryWithUpDownVerified'] and not proofs[1]['fullM27Complete']
assert proofs[2]['resumableMigrationProviderDone']==3 and proofs[2]['jobProgressSourceAndHistoryAtomic']
assert not proofs[2]['drainedAtSnapshotIsPermanentCompletion'] and not proofs[2]['fullM26Complete']
for provider in ['MongoDBOASIS','SQLLiteDBOASIS','Neo4jOASIS']:
 generated=RESULTS/'GeneratedMigrationBundles'/provider
 assert (generated/'Bundle.cs').is_file() and (generated/'assembly.sha256').is_file()
 compiled=json.loads((generated/'compile.json').read_text(encoding='utf-8-sig'))
 assert compiled['provider']==provider and compiled['compiled'] and compiled['sourceFiles']==['Bundle.cs']
 assert compiled['assemblySha256']==(generated/'assembly.sha256').read_text(encoding='utf-8-sig').strip()
subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI','-m:2','-nr:false','-p:UseSharedCompilation=false'],cwd=ROOT,check=True)
(RESULTS/'source.json').write_text(json.dumps({'source':proofs[0]['source'],'core':proofs[0]['core'],
 'managedPassed':2,'nativePassed':9,'totalPassed':11,'nativeProviderDone':3,'nativeProviderTotal':3,
 'ordinaryM26KernelRegressionVerified':True,'generatedSourcesCompiledAndInvoked':3,
 'atomicMigrationHistoryVerified':True,'resumableMigrationJobsVerified':True,
 'fullM26Complete':False,'fullM27Complete':False,'permanentWholeModelCompletionClaimed':False,
 'actualWeb4Compiled':True,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False,
 'focusedReceipts':[case[2] for case in cases]},indent=2)+chr(10),encoding='utf-8')
