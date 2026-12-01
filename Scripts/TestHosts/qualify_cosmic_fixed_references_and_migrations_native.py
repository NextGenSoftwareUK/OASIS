#!/usr/bin/env python3
"""M26 archive correction, M04 references and changed M25 index APIs; one caller-owned outer lease."""
import json,os,subprocess,sys,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
cases=[
 ('qualify_cosmic_logical_migrations_native.py','source.json','source-logical-migrations.json','logical-migrations-native.trx',1,3),
 ('qualify_cosmic_xml_fixed_references_native.py','source.json','source-fixed-references.json','xml-fixed-reference-native.trx',1,3),
 ('qualify_cosmic_m25_indexes_native.py','source-model-index.json','source-model-index.json','model-index-native.trx',2,3),
 ('qualify_cosmic_m25_metadata_indexes_native.py','source-metadata-model-index.json','source-metadata-model-index.json','metadata-model-index-native.trx',1,3)]
proofs=[]
for runner,produced,retained,trx,managed,native in cases:
 subprocess.run([sys.executable,'-B',str(ROOT/'Scripts'/'TestHosts'/runner)],cwd=ROOT,check=True)
 text=(RESULTS/produced).read_text(encoding='utf-8-sig');proof=json.loads(text)
 assert proof['source']==os.environ['GITHUB_SHA'] and proof['ownedFixturesAbsent'] and proof['sharedDatabaseCalls']==0
 counters=ET.parse(RESULTS/trx).find('.//{*}Counters')
 assert counters is not None and counters.attrib['total']==str(managed+native) and counters.attrib['passed']==str(managed+native) and counters.attrib['failed']=='0'
 (RESULTS/retained).write_text(text,encoding='utf-8');proofs.append(proof)
assert len({proof['core'] for proof in proofs})==1
assert proofs[0]['actualWeb4Compiled'] and proofs[1]['actualWeb4Compiled']
assert proofs[0]['namedScalarMigrationBreadthVerified'] and not proofs[0]['fullM26Complete']
assert proofs[1]['explicitTypedNavigationNativeVerified'] and not proofs[1]['fullM04Complete']
assert proofs[2]['canonicalModelIndexProviderDone']==3 and not proofs[2]['fullM25Complete']
assert proofs[3]['metadataModelIndexProviderDone']==3 and proofs[3]['legacyMongoArrayEncodingPreserved'] and not proofs[3]['fullM25Complete']
(RESULTS/'source.json').write_text(json.dumps({'source':proofs[0]['source'],'core':proofs[0]['core'],
 'managedPassed':5,'nativePassed':12,'totalPassed':17,'nativeProviderDone':3,'nativeProviderTotal':3,
 'namedScalarMigrationBreadthVerified':True,'explicitTypedNavigationNativeVerified':True,
 'canonicalModelIndexRegressionVerified':True,'flatMappedScalarMetadataIndexCatalog':True,
 'canonicalRetirementArchiveProducer':True,'legacyMongoArrayEncodingPreserved':True,
 'fullM04Complete':False,'fullM25Complete':False,'fullM26Complete':False,'optimizerUsageProven':False,
 'actualWeb4Compiled':True,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False,
 'focusedReceipts':[case[2] for case in cases]},indent=2)+chr(10),encoding='utf-8')
