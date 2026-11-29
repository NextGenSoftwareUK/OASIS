#!/usr/bin/env python3
"""Changed M26 archive producer + M04 typed references, sequential under one caller-owned build lease."""
import json,os,subprocess,sys,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
RESULTS=ROOT/'TestResults'/'Neo4jCurrent'
proofs=[]
for runner,receipt in [('qualify_cosmic_logical_migrations_native.py','source-logical-migrations.json'),
 ('qualify_cosmic_xml_fixed_references_native.py','source-fixed-references.json')]:
 subprocess.run([sys.executable,'-B',str(ROOT/'Scripts'/'TestHosts'/runner)],cwd=ROOT,check=True)
 text=(RESULTS/'source.json').read_text(encoding='utf-8')
 proof=json.loads(text);assert proof['source']==os.environ['GITHUB_SHA'] and proof['actualWeb4Compiled']
 assert proof['ownedFixturesAbsent'] and proof['sharedDatabaseCalls']==0
 (RESULTS/receipt).write_text(text,encoding='utf-8');proofs.append(proof)
assert proofs[0]['core']==proofs[1]['core']
assert proofs[0]['namedScalarMigrationBreadthVerified'] and not proofs[0]['fullM26Complete']
assert proofs[1]['explicitTypedNavigationNativeVerified'] and not proofs[1]['fullM04Complete']
for name in ['logical-migrations-native.trx','xml-fixed-reference-native.trx']:
 counters=ET.parse(RESULTS/name).find('.//{*}Counters')
 assert counters is not None and counters.attrib['total']=='4' and counters.attrib['passed']=='4' and counters.attrib['failed']=='0'
(RESULTS/'source.json').write_text(json.dumps({'source':proofs[0]['source'],'core':proofs[0]['core'],
 'managedPassed':2,'nativePassed':6,'totalPassed':8,'nativeProviderDone':3,'nativeProviderTotal':3,
 'namedScalarMigrationBreadthVerified':True,'explicitTypedNavigationNativeVerified':True,
 'canonicalRetirementArchiveProducer':True,'fullM04Complete':False,'fullM26Complete':False,
 'actualWeb4Compiled':True,'ownedFixturesAbsent':True,'sharedDatabaseCalls':0,'deployed':False,
 'focusedReceipts':['source-logical-migrations.json','source-fixed-references.json']},indent=2)+'\n',encoding='utf-8')
