"""Official Netlify Blobs filesystem server; only isolated CI owns processes and storage."""
import argparse,hashlib,json,os,platform,re,secrets,shutil,signal,socket,subprocess,sys,time
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
VERSION='11.1.12'
INTEGRITY='sha512-ZWz93bFnawIlMgFE4+nid/NnNTB6/dYCgh6MIWZYjVU4+Em8UdLr30q5qpTWCeWNvueUGYk0gevGNhM1QSAvFQ=='
PHASE='scope'
def cmd(args,**kw):
    return subprocess.run(args,capture_output=True,text=True,timeout=kw.pop('timeout',30),**kw)
def check(args,**kw):
    result=cmd(args,**kw)
    if result.returncode:raise RuntimeError('Command failed: '+args[0])
    return result.stdout.strip()
def scope():
    if os.environ.get('GITHUB_ACTIONS')!='true' or platform.system()!='Linux':raise ValueError('Owned Linux CI only.')
    owner=os.environ['GITHUB_RUN_ID']+'-'+os.environ['GITHUB_RUN_ATTEMPT']
    if not re.fullmatch('[0-9]+-[0-9]+',owner):raise ValueError('Invalid owner.')
    temp=Path(os.environ['RUNNER_TEMP']).resolve(strict=True);workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated checkout.')
    return temp/('oasis-netlify-'+owner),workspace/'netlify-native-receipt',owner

def port_open(port):
    with socket.socket() as s:
        s.settimeout(1);return s.connect_ex(('127.0.0.1',int(port)))==0

def stop_owned(owned,state):
    pid=state.get('pid')
    if not pid:return False
    proc=Path('/proc')/str(pid)
    if proc.exists():
        command=(proc/'cmdline').read_bytes().split(b'\0')
        if str(owned/'server.mjs').encode() not in command:raise ValueError('Refusing foreign process.')
        os.kill(pid,signal.SIGTERM)
        for attempt in range(50):
            if (owned/'server-stopped.json').exists():break
            time.sleep(.1)
    receipt=owned/'server-stopped.json'
    if not receipt.is_file() or not json.loads(receipt.read_text()).get('gracefulStop'):raise RuntimeError('Official server did not acknowledge stop.')
    ready=owned/'server-ready.json'
    if ready.is_file() and port_open(json.loads(ready.read_text())['port']):raise RuntimeError('Owned listener remains.')
    return True

def run(native_data_only=False):
    global PHASE
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Fresh owned fixture required.')
    owned.mkdir();state={'owner':owner};(owned/'owner.json').write_text(json.dumps(state))
    token=secrets.token_hex(24)
    env=dict(os.environ,OASIS_NETLIFY_OWNED=str(owned),OASIS_NETLIFY_NATIVE_TOKEN=token,OASIS_NETLIFY_CI_FIXTURE=str(owned),npm_config_cache=str(owned/'npm-cache'),DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    PHASE='official-package'
    (owned/'package.json').write_text(json.dumps({'private':True,'type':'module','dependencies':{'@netlify/blobs':VERSION}}))
    check(['npm','install','--ignore-scripts','--no-audit','--no-fund'],cwd=owned,env=env,timeout=180)
    package=json.loads((owned/'node_modules/@netlify/blobs/package.json').read_text())
    if package['version']!=VERSION:raise ValueError('Unexpected official package version.')
    lock=(owned/'package-lock.json').read_bytes();locked=json.loads(lock)['packages']['node_modules/@netlify/blobs']
    if locked.get('integrity')!=INTEGRITY or locked.get('version')!=VERSION:raise ValueError('Missing package integrity.')
    shutil.copyfile(ROOT/'Scripts/TestHosts/netlify_native_server.mjs',owned/'server.mjs')
    PHASE='official-server'
    with (owned/'server.log').open('w') as log:
        process=subprocess.Popen(['node',str(owned/'server.mjs')],env=env,stdout=log,stderr=log,start_new_session=True)
    state['pid']=process.pid;(owned/'owner.json').write_text(json.dumps(state))
    try:
        for attempt in range(30):
            if (owned/'server-ready.json').exists():break
            if process.poll() is not None:raise RuntimeError('Official server exited before ready.')
            time.sleep(.2)
        ready=json.loads((owned/'server-ready.json').read_text())
        endpoint=ready['address']
        if not re.fullmatch(r'http://(?:127\.0\.0\.1|localhost):[0-9]+/?',endpoint):raise ValueError('Nonloopback owned endpoint.')
        env['OASIS_NETLIFY_NATIVE_ENDPOINT']=endpoint
        PHASE='native-tests'
        project=ROOT/'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS.IntegrationTests.csproj'
        test_class='NetlifyBlobsNativeDataTests' if native_data_only else 'NetlifyBlobsNativeCoreStorageConformanceTests'
        result=cmd(['dotnet','test',str(project),'--logger','console;verbosity=detailed','-c','Release','--filter','FullyQualifiedName~'+test_class,'-m:2','-nr:false','-p:UseSharedCompilation=false','--results-directory',str(owned/'test-results'),'--logger','console;verbosity=normal'],env=env,timeout=600)
        for line in (result.stdout+'\n'+result.stderr).splitlines():
            if re.search(r'NETLIFY_NATIVE_OUTCOME:|HYPERDRIVE_|error [A-Z]+[0-9]+|Test Run |Total tests:|Passed:|Failed:|Skipped:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):print(line.replace(token,'[REDACTED]')[:1200],flush=True)
        if result.returncode:return result.returncode
        PHASE='native-receipts'
        if native_data_only:
            if not re.search(r'Total tests:\s+1\b',result.stdout+'\n'+result.stderr):raise RuntimeError('Expected exactly one real native data integration test.')
            remaining=[p for p in (owned/'native-blobs').rglob('*') if p.is_file()]
            if remaining:raise RuntimeError('The native data fixture retained its original blobs or metadata.')
            (owned/'independent.json').write_text(json.dumps({'officialPackage':'@netlify/blobs','version':VERSION,'done':1,'total':1,'hosted':False,'transport':'official-uncached-runtime','scope':'Application blob import and virtual mapping, exact original bytes, and owned cleanup.'},indent=2))
            return 0
        for mode in ('async','sync'):
            report=json.loads((owned/(mode+'.json')).read_text());identity=json.loads((owned/('identity-'+mode+'.json')).read_text())
            if report['Mode']!='native' or not report['Succeeded'] or not report['FixtureCleanupComplete'] or len(report['Passed'])!=26 or not identity['providerKeyRoundTrip']:raise RuntimeError('Incomplete native suite or key receipt.')
        remaining=[p for p in (owned/'native-blobs').rglob('*') if p.is_file()]
        if remaining:raise RuntimeError('Independent official filesystem retains blobs or metadata.')
        (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'officialPackage':'@netlify/blobs','version':VERSION,'npmIntegrity':locked['integrity'],'packageLockSha256':hashlib.sha256(lock).hexdigest(),'nativeDataAndMetadataFiles':len(remaining),'done':52,'total':52,'providerKeyModes':2,'hosted':False,'transport':'official-uncached-runtime','apiTransportAccepted':False,'scope':'Official unmodified filesystem-backed Netlify development runtime transport, not managed global consistency/IAM/durability or API-prefix qualification.'},indent=2))
        PHASE='native-cql'
        result=cmd(['dotnet','test',str(project),'-c','Release','--filter','FullyQualifiedName~NetlifyBlobsNativeCqlTests','-m:2','-nr:false','-p:UseSharedCompilation=false','--logger','console;verbosity=normal'],env=env,timeout=600)
        if result.returncode or not re.search(r'Total tests:\s+1\b',result.stdout) or not re.search(r'Passed:\s+1\b',result.stdout):
            print(result.stdout[-3000:].replace(token,'[REDACTED]'));raise RuntimeError('Native CQL did not pass.')
        print('NATIVE_CQL_PASSED')
        return 0
    finally:
        stop_owned(owned,state)
        process.wait(timeout=10)
        if process.returncode!=0:raise RuntimeError('Official server exit failed.')

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    if owned.is_symlink() or owned.resolve().parent!=Path(os.environ['RUNNER_TEMP']).resolve():raise ValueError('Unsafe fixture path.')
    state=json.loads((owned/'owner.json').read_text())
    if state.get('owner')!=owner:raise ValueError('Foreign fixture.')
    stopped=stop_owned(owned,state) if state.get('pid') else False
    output.mkdir(exist_ok=True)
    for name in ('async.json','sync.json','identity-async.json','identity-sync.json','independent.json','server-stopped.json'):
        p=owned/name
        if p.exists():
            if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected compact report.')
            json.loads(p.read_text());shutil.copyfile(p,output/name)
    for repo in (ROOT,ROOT.parent/'NextGenSoftware-Libraries',ROOT.parent/'holochain-client-csharp'):
        if (repo/'.git').exists():
            check(['git','-C',str(repo),'submodule','foreach','--recursive','git clean -qfdX'],timeout=60)
            check(['git','-C',str(repo),'clean','-qfdX'],timeout=60)
    shutil.rmtree(owned)
    if owned.exists():raise RuntimeError('Owned fixture/cache remains.')
    (output/'cleanup.json').write_text(json.dumps({'ownedOfficialServerStopped':stopped,'ownedFixtureAndCachesAbsent':True,'ownedIgnoredBuildOutputsCleaned':True,'localLaptopRuntimeCreated':False},indent=2))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--cleanup',action='store_true');parser.add_argument('--native-data',action='store_true');args=parser.parse_args()
    try:sys.exit(cleanup() if args.cleanup else run(args.native_data))
    except Exception as error:
        print('NETLIFY_NATIVE_RUNNER_FAILURE:'+json.dumps({'phase':PHASE,'type':type(error).__name__}),file=sys.stderr);sys.exit(1)
