"""Collect immutable provider source inventory without builds, SDK installs or backend calls."""
import argparse,hashlib,json,os,pathlib,shutil,subprocess,sys
sys.dont_write_bytecode=True
import update_provider_matrix as matrix
ROOT=pathlib.Path(__file__).resolve().parents[2]
def output():
    assert os.environ.get('GITHUB_ACTIONS')=='true'
    base=pathlib.Path(os.environ['RUNNER_TEMP']).resolve(strict=True)
    run=os.environ['GITHUB_RUN_ID'];attempt=os.environ['GITHUB_RUN_ATTEMPT']
    assert run.isdecimal() and attempt.isdecimal()
    return base/('oasis-provider-inventory-'+run+'-'+attempt)
def rows(text):
    result={}
    for line in text.splitlines():
        if not line.startswith('| ['):continue
        parts=[p.strip() for p in line.strip().strip('|').split('|',4)]
        assert len(parts)==5
        name=parts[0].split(']',1)[0][1:]
        assert name not in result
        result[name]=dict(zip(['family','sdk','status','blockers'],parts[1:]))
    return result
def run():
    target=output();assert not target.exists() and not target.is_symlink()
    target.mkdir();(target/'.owner').write_text(os.environ['GITHUB_RUN_ID'])
    current=(ROOT/'Docs/WIP/HyperDrive-Providers/PROVIDER_MATRIX.md').read_text(encoding='utf-8-sig')
    registry_path=ROOT/'Docs/WIP/HyperDrive-Providers/CONFORMANCE_RESULTS.json'
    original=registry_path.read_bytes()
    registry=json.loads(original)
    migrations=[]
    for entry in registry['results']:
        report=ROOT/entry['report']
        data=report.read_bytes()
        actual=hashlib.sha256(data).hexdigest()
        if actual==entry['sha256']:continue
        windows=data.replace(b'\r\n',b'\n').replace(b'\n',b'\r\n')
        if hashlib.sha256(windows).hexdigest()!=entry['sha256']:
            raise ValueError('Evidence differs beyond line endings: '+entry['provider'])
        migrations.append({'provider':entry['provider'],'report':entry['report'],
            'previousSha256':entry['sha256'],'trackedSha256':actual,'onlyLineEndings':True})
        entry['sha256']=actual
    audit_originals={}
    for filename in ('map-facade-source-review.json','remaining-adapter-source-review.json'):
        path=ROOT/'Docs/WIP/HyperDrive-Providers/NativeEvidence'/filename
        audit_originals[path]=path.read_bytes()
        audit=json.loads(audit_originals[path])
        for entry in audit['providers']:
            source=ROOT/entry['path']
            if not source.is_file():continue # Historical review; missing source cannot establish a current negative.
            data=source.read_bytes()
            actual=hashlib.sha256(data).hexdigest()
            windows=data.replace(b'\r\n',b'\n').replace(b'\n',b'\r\n')
            if actual!=entry['sha256'] and hashlib.sha256(windows).hexdigest()==entry['sha256']:
                entry['previousWindowsSha256']=entry['sha256']
                entry['sha256']=actual
        audit_text=json.dumps(audit,indent=2)+'\n'
        (target/filename).write_text(audit_text,encoding='utf-8')
        path.write_text(audit_text,encoding='utf-8')
    proposal=json.dumps(registry,indent=2)+'\n'
    (target/'proposed_CONFORMANCE_RESULTS.json').write_text(proposal,encoding='utf-8')
    (target/'evidence_line_endings.json').write_text(json.dumps(migrations,indent=2)+'\n',encoding='utf-8')
    try:
        registry_path.write_text(proposal,encoding='utf-8')
        generated=matrix.build()
        subprocess.run([sys.executable,'-B','-m','unittest','test_provider_matrix.ProviderMatrixTests.test_negative_sdk_review_requires_unchanged_complete_source'],cwd=ROOT/'Scripts/Providers',check=True)
    finally:
        registry_path.write_bytes(original)
        for path,data in audit_originals.items():path.write_bytes(data)
    (target/'generated_matrix.md').write_text(generated,encoding='utf-8')
    before=rows(current);after=rows(generated)
    changes=[{'provider':name,'before':before.get(name),'generated':after.get(name)}
        for name in sorted(before.keys()|after.keys()) if before.get(name)!=after.get(name)]
    source=subprocess.check_output(['git','rev-parse','HEAD'],cwd=ROOT,text=True).strip()
    summary={'source':source,'trackedRows':len(after),'nonStorageRows':sum(r['family']=='Non-storage' for r in after.values()),
        'changedRows':len(changes),'differences':changes,'backendCalls':0,'nativeAcceptanceAdded':0,
        'sdkRuntimeInstalled':False,'localLaptopFilesCreated':False}
    (target/'source_inventory.json').write_text(json.dumps(summary,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:v for k,v in summary.items() if k!='differences'}))
def cleanup():
    target=output()
    if target.exists():
        assert not target.is_symlink() and target.parent==pathlib.Path(os.environ['RUNNER_TEMP']).resolve()
        assert (target/'.owner').read_text()==os.environ['GITHUB_RUN_ID']
        shutil.rmtree(target)
    assert not target.exists()
if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--cleanup',action='store_true');args=parser.parse_args()
    cleanup() if args.cleanup else run()
