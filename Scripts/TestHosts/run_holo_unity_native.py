"""Exact owned Windows CI fixture and compact native Holo Unity receipts."""
import argparse,hashlib,json,os,platform,re,shutil,socket,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
def command(args,timeout=60):
    result=subprocess.run(args,capture_output=True,text=True,timeout=timeout)
    if result.returncode:raise RuntimeError('Command failed: '+args[0])
    return result.stdout.strip()
def scope():
    if os.environ.get('GITHUB_ACTIONS')!='true' or platform.system()!='Windows':raise ValueError('Owned Windows CI only.')
    owner=os.environ['GITHUB_RUN_ID']+'-'+os.environ['GITHUB_RUN_ATTEMPT']
    if not re.fullmatch(r'[0-9]+-[0-9]+',owner):raise ValueError('Invalid run identity.')
    temp=Path(os.environ['RUNNER_TEMP']).resolve(strict=True)
    owned=temp/('oasis-holo-unity-'+owner)
    workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated CI checkout.')
    return owned,workspace/'holo-unity-native-receipt',owner

def prepare():
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Owned fixture/report must be new.')
    owned.mkdir();(owned/'results').mkdir();(owned/'owner.json').write_text(json.dumps({'owner':owner}))
    bundle=ROOT/'Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS/OASIS_hAPP'
    manifest=json.loads((bundle/'build-manifest.json').read_text(encoding='utf-8-sig'))
    digest=hashlib.sha256((bundle/'oasis.happ').read_bytes()).hexdigest()
    if manifest.get('schemaVersion')!=1 or not re.fullmatch('[0-9a-f]{40}',manifest.get('sourceCommit','')) or not manifest.get('producerRunId') or not manifest.get('producerArtifactId') or digest.lower()!=manifest.get('artifactSha256','').lower():raise ValueError('Shipped hApp provenance failed.')
    (owned/'provenance.json').write_text(json.dumps({'source':command(['git','-C',str(ROOT),'rev-parse','HEAD']),'happSha256':digest,'producerSource':manifest['sourceCommit'],'producerRun':manifest['producerRunId'],'producerArtifact':manifest['producerArtifactId'],'conductorVersion':'0.7.1','selectedUnityConstructor':True,'androidDeviceAccepted':False},indent=2))

def verify():
    owned,output,owner=scope()
    results=owned/'results'
    for mode in ('async','sync'):
        report=json.loads((results/'holo-unity'/(mode+'.json')).read_text(encoding='utf-8-sig'))
        identity=json.loads((results/'holo-unity'/('identity-'+mode+'.json')).read_text(encoding='utf-8-sig'))
        if report.get('Provider')!='HoloOASIS.Unity' or report.get('Mode')!='native' or not report.get('Succeeded') or not report.get('FixtureCleanupComplete') or len(report.get('Passed',[]))!=26:raise ValueError('Native suite incomplete.')
        if not identity.get('providerKeyRoundTrip') or identity.get('canonicalIdentity')!='HoloOASIS' or identity.get('newProviderIdentity') or identity.get('androidDeviceAccepted'):raise ValueError('Native identity scope invalid.')
    stopped=json.loads((results/'unity-conductor-stop.json').read_text(encoding='utf-8-sig'))
    if not stopped.get('ownedProcessTreeStopped') or not stopped.get('nativeAdminPortAbsent'):raise ValueError('Owned conductor teardown not acknowledged.')
    (owned/'accepted.json').write_text(json.dumps({'done':52,'total':52,'providerKeyModes':2,'nativeFixtureCleanupComplete':True,'conductorVersion':'0.7.1','hosted':False,'androidDeviceAccepted':False,'newHyperDriveIdentity':False,'scope':'Portable Unity constructor on real official conductor; native source-chain history removed only with the owned disposable conductor, no physical-device/mobile certification.'},indent=2))

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    temp=Path(os.environ['RUNNER_TEMP']).resolve(strict=True)
    if owned.is_symlink() or owned.resolve().parent!=temp or json.loads((owned/'owner.json').read_text()).get('owner')!=owner:raise ValueError('Unsafe owned cleanup path.')
    with socket.socket() as probe:
        probe.settimeout(2)
        if probe.connect_ex(('127.0.0.1',65464))==0:raise RuntimeError('Native conductor port still active; do not delete live storage.')
    output.mkdir(exist_ok=False)
    reports={'provenance.json':owned/'provenance.json','accepted.json':owned/'accepted.json','conductor-stop.json':owned/'results/unity-conductor-stop.json'}
    for mode in ('async','sync'):
        reports[mode+'.json']=owned/'results/holo-unity'/(mode+'.json')
        reports['identity-'+mode+'.json']=owned/'results/holo-unity'/('identity-'+mode+'.json')
    for name,p in reports.items():
        if p.exists():
            if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected report.')
            data=json.loads(p.read_text(encoding='utf-8-sig'));(output/name).write_text(json.dumps(data,indent=2))
    for repo in (ROOT,ROOT.parent/'NextGenSoftware-Libraries',ROOT.parent/'holochain-client-csharp'):
        if (repo/'.git').exists():
            command(['git','-C',str(repo),'submodule','foreach','--recursive','git clean -qfdX'])
            command(['git','-C',str(repo),'clean','-qfdX'])
    shutil.rmtree(owned)
    if owned.exists():raise RuntimeError('Owned fixture/cache remains.')
    (output/'cleanup.json').write_text(json.dumps({'nativeAdminPortAbsent':True,'ownedFixtureAndCachesAbsent':True,'ownedIgnoredBuildOutputsCleaned':True,'localLaptopRuntimeCreated':False,'conductorStopReceiptPresent':(output/'conductor-stop.json').exists(),'bundledTrackedExecutables':'Source checkout retained until hosted runner disposal; no laptop copy.'},indent=2))

def remove_receipt():
    owned,output,owner=scope()
    workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if output.is_symlink() or output.resolve().parent!=workspace or output.name!='holo-unity-native-receipt':raise ValueError('Unsafe uploaded receipt path.')
    if output.exists():shutil.rmtree(output)
    if output.exists():raise RuntimeError('Uploaded receipt remains.')

if __name__=='__main__':
    parser=argparse.ArgumentParser();group=parser.add_mutually_exclusive_group(required=True)
    for name in ('prepare','verify','cleanup','remove-receipt'):group.add_argument('--'+name,action='store_true')
    args=parser.parse_args()
    try:globals()['prepare' if args.prepare else 'verify' if args.verify else 'remove_receipt' if args.remove_receipt else 'cleanup']()
    except Exception as error:
        print('HOLO_UNITY_NATIVE_FIXTURE_FAILURE:'+json.dumps({'type':type(error).__name__,'message':str(error)[:300]}),file=sys.stderr);sys.exit(1)
