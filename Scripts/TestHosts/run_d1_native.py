"""Official Cloudflare D1 filesystem server; only isolated CI owns processes and storage."""
import argparse,hashlib,json,os,platform,re,shutil,signal,socket,subprocess,sys,time,urllib.request
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
VERSION='4.20260730.0'
INTEGRITY='sha512-1Z9SB9r/o//80UA02Re3QhtcecSHAyAjf5EcKBfQVlQrCg7Miy79hl2PvtkwFLIaJ5rcrOPdDcRr577okwZPsg=='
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
    return temp/('oasis-d1-'+owner),workspace/'d1-native-receipt',owner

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
        request=owned/'stop-request.json'
        if not request.exists():
            pending=owned/'stop-request.next'
            pending.write_text(json.dumps({'owner':state['owner'],'operation':'observe-and-dispose'}))
            pending.replace(request)
        elif json.loads(request.read_text()).get('owner')!=state['owner']:raise ValueError('Foreign shutdown request.')
        for attempt in range(350):
            if (owned/'server-stopped.json').exists():break
            time.sleep(.1)
    receipt=owned/'server-stopped.json'
    if not receipt.is_file() or not json.loads(receipt.read_text()).get('gracefulStop'):raise RuntimeError('Official server did not acknowledge stop.')
    ready=owned/'server-ready.json'
    if ready.is_file() and port_open(json.loads(ready.read_text())['port']):raise RuntimeError('Owned listener remains.')
    return True

def run(lifecycle_only=False,core_only=False,deletion_only=False,native_data_only=False):
    global PHASE
    if sum((lifecycle_only,core_only,deletion_only))>1:raise ValueError('Select one explicit native scope.')
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Fresh owned fixture required.')
    owned.mkdir();(owned/'sdk-temp').mkdir();state={'owner':owner,'nativeDataOnly':native_data_only};(owned/'owner.json').write_text(json.dumps(state))
    env=dict(os.environ,TMPDIR=str(owned/'sdk-temp'),TMP=str(owned/'sdk-temp'),TEMP=str(owned/'sdk-temp'),OASIS_D1_OWNED=str(owned),OASIS_D1_CI_FIXTURE=str(owned),npm_config_cache=str(owned/'npm-cache'),DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    PHASE='official-package'
    (owned/'package.json').write_text(json.dumps({'private':True,'type':'module','dependencies':{'miniflare':VERSION}}))
    check(['npm','install','--ignore-scripts','--no-audit','--no-fund'],cwd=owned,env=env,timeout=180)
    package=json.loads((owned/'node_modules/miniflare/package.json').read_text())
    if package['version']!=VERSION:raise ValueError('Unexpected official package version.')
    lock=(owned/'package-lock.json').read_bytes();locked=json.loads(lock)['packages']['node_modules/miniflare']
    if locked.get('integrity')!=INTEGRITY or locked.get('version')!=VERSION:raise ValueError('Missing package integrity.')
    shutil.copyfile(ROOT/'Scripts/TestHosts/d1_native_server.mjs',owned/'server.mjs')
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
        api_root=ready['explorerApi']
        if api_root!=endpoint.rstrip('/')+'/cdn-cgi/explorer/api/':raise ValueError('Unexpected pinned Explorer API root.')
        PHASE='official-openapi'
        with urllib.request.urlopen(api_root.rstrip('/'),timeout=15) as response:spec=json.load(response)
        if not any(path.endswith('/raw') and '/d1/database/' in path for path in spec.get('paths',{})):raise RuntimeError('Pinned official D1 raw API is not advertised.')
        (owned/'openapi.json').write_text(json.dumps({'firstPartyOpenApi':True,'apiRoot':api_root,'sdk':'miniflare4.20260730.0','providerNativeAccepted':False}))
        env['OASIS_D1_NATIVE_ENDPOINT']=api_root
        if lifecycle_only:
            PHASE='lifecycle-only'
            def sql(statement,parameters=()):
                payload=json.dumps({'sql':statement,'params':list(parameters)}).encode()
                request=urllib.request.Request(api_root+'d1/database/oasis-ci/raw',data=payload,headers={'Content-Type':'application/json'},method='POST')
                with urllib.request.urlopen(request,timeout=15) as response:answer=json.load(response)
                if not answer.get('success') or not all(item.get('success') for item in answer['result']):raise RuntimeError('Official lifecycle SQL failed.')
                return answer['result'][0]['results']['rows']
            sql('CREATE TABLE oasis_records_v2 (record_key TEXT NOT NULL PRIMARY KEY,record_value TEXT NOT NULL)')
            sql('INSERT INTO oasis_records_v2 VALUES (?,?)',('owned-lifecycle','real-native-value'))
            if sql('SELECT record_value FROM oasis_records_v2 WHERE record_key=?',('owned-lifecycle',))!=[['real-native-value']]:raise RuntimeError('Native lifecycle point read differs.')
            sql('DELETE FROM oasis_records_v2 WHERE record_key=?',('owned-lifecycle',))
            if sql('SELECT record_key FROM oasis_records_v2'):raise RuntimeError('Owned lifecycle row remains.')
            (owned/'lifecycle.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'officialPackage':'miniflare','version':VERSION,'npmIntegrity':locked['integrity'],'packageLockSha256':hashlib.sha256(lock).hexdigest(),'casePassed':True,'nativeCoreSuiteReplayed':False,'providerCodeChanged':False,'realNativeWriteReadDelete':True,'hosted':False},indent=2))
            return 0
        PHASE='native-tests'
        project=ROOT/'Providers/Cloud/TestProjects/NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.IntegrationTests.csproj'
        native_filter = ('FullyQualifiedName~NativeImportAndVirtualMappingReadApplicationTable' if native_data_only else
                         'FullyQualifiedName~D1DeletionCompatibilityTests' if deletion_only else
                         'FullyQualifiedName~OfficialCloudflareD1Storage' if core_only else
                         'FullyQualifiedName~CloudflareD1NativeCoreStorageConformanceTests')
        result=cmd(['dotnet','test',str(project),'--logger','console;verbosity=detailed','-c','Release','--filter',native_filter,'-m:2','-nr:false','-p:UseSharedCompilation=false','--results-directory',str(owned/'test-results'),'--logger','console;verbosity=normal'],env=env,timeout=600)
        for line in (result.stdout+'\n'+result.stderr).splitlines():
            if re.search(r'D1_NATIVE_OUTCOME:|HYPERDRIVE_|error [A-Z]+[0-9]+|Test Run |Total tests:|Passed:|Failed:|Skipped:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):print(line[:1200],flush=True)
        if result.returncode:
            details=[line for line in (result.stdout+'\n'+result.stderr).splitlines() if re.search(r'Error Message|Assert|Exception|D1|JSON|Error:',line)]
            (owned/'test-failure.json').write_text(json.dumps({'isolatedFixture':True,'details':details[-45:]},indent=2))
            return result.returncode
        if native_data_only:
            acceptance = json.loads((owned/'native-data.json').read_text())
            if acceptance != {'passed': 1, 'sourceTableRemoved': True}:
                raise RuntimeError('The native import and virtual mapping acceptance receipt was incomplete.')
            (owned/'independent.json').write_text(json.dumps({**acceptance, 'source': check(['git','-C',str(ROOT),'rev-parse','HEAD']),
                'transport': 'official-local-explorer-raw', 'officialPackage': 'miniflare', 'version': VERSION, 'hosted': False}, indent=2))
            return 0
        if deletion_only:
            for mode in ('async','sync'):
                report=json.loads((owned/('deletion-'+mode+'.json')).read_text())
                for field in ('defaultGuidRetained','defaultKeyRetained','deletedChildExcluded','freshTombstonePersisted','explicitHardPurgeAbsent','preservedOwner','completed'):
                    if not report.get(field):raise RuntimeError('Incomplete native deletion compatibility: '+field)
            (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'officialPackage':'miniflare','version':VERSION,'npmIntegrity':locked['integrity'],'packageLockSha256':hashlib.sha256(lock).hexdigest(),'scope':'Changed D1 default-soft/explicit-hard deletion and owner/membership/fresh-instance checks only.','deletionModesPassed':2,'nativeCoreSuiteReplayed':False,'hosted':False},indent=2))
            return 0
        PHASE='native-receipts'
        for mode in ('async','sync'):
            report=json.loads((owned/(mode+'.json')).read_text());identity=json.loads((owned/('identity-'+mode+'.json')).read_text())
            if report['Mode']!='native' or not report['Succeeded'] or not report['FixtureCleanupComplete'] or len(report['Passed'])!=26 or not identity['providerKeyRoundTrip']:raise RuntimeError('Incomplete native suite or key receipt.')
        if not core_only and not json.loads((owned/'legacy-preservation.json').read_text()).get('preservedAndRejected'):raise RuntimeError('Legacy data-preservation check failed.')
        if not any(p.suffix=='.sqlite' for p in (owned/'native-d1').rglob('*')):raise RuntimeError('Official persistent D1 database is absent.')
        (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'officialPackage':'miniflare','version':VERSION,'npmIntegrity':locked['integrity'],'packageLockSha256':hashlib.sha256(lock).hexdigest(),'done':52,'total':52,'providerKeyModes':2,'retainedLegacyGuard':{'run':46240324621,'source':'c71d6ed0b81e249e792e2182e6e0e39c76f0b171','casePassed':True} if core_only else None,'hosted':False,'transport':'official-local-explorer-raw','scope':'Official Miniflare/workerd local D1, not hosted API/IAM/replication/durability or legacy migration acceptance.'},indent=2))
        PHASE='native-cql'
        result=cmd(['dotnet','test',str(project),'-c','Release','--filter','FullyQualifiedName~CloudflareD1NativeCqlTests|FullyQualifiedName~CloudflareD1CqlBreadthNativeTests','-m:2','-nr:false','-p:UseSharedCompilation=false','--logger','console;verbosity=normal'],env=env,timeout=600)
        if result.returncode or not re.search(r'Total tests:\s+2\b',result.stdout) or not re.search(r'Passed:\s+2\b',result.stdout):
            print(result.stdout[-3000:]);raise RuntimeError('Native CQL did not pass.')
        print('NATIVE_CQL_PASSED')
        return 0
    finally:
        stop_owned(owned,state)
        process.wait(timeout=10)
        if process.returncode!=0:raise RuntimeError('Official server exit failed.')
        observation=json.loads((owned/'server-stopped.json').read_text())
        if observation.get('nativeObservationError'):raise RuntimeError('Independent native observation failed at '+observation.get('phase','unknown')+': '+observation.get('message','unknown'))
        if observation.get('nativeRecordCount')!=0 or any(observation.get('legacyCounts',{}).values()):raise RuntimeError('Independent D1 native tables are not empty.')

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    if owned.is_symlink() or owned.resolve().parent!=Path(os.environ['RUNNER_TEMP']).resolve():raise ValueError('Unsafe fixture path.')
    state=json.loads((owned/'owner.json').read_text())
    if state.get('owner')!=owner:raise ValueError('Foreign fixture.')
    output.mkdir(exist_ok=True)
    stopped=False
    try:
        stopped=stop_owned(owned,state) if state.get('pid') else False
    finally:
        for name in ('async.json','sync.json','identity-async.json','identity-sync.json','independent.json','server-stopped.json','legacy-preservation.json','openapi.json','test-failure.json','lifecycle.json','deletion-async.json','deletion-sync.json'):
            p=owned/name
            if p.exists():
                if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected compact report.')
                json.loads(p.read_text());shutil.copyfile(p,output/name)
        log=owned/'server.log'
        if log.is_file() and not log.is_symlink():
            text=log.read_text(errors='replace')[-65536:]
            lines=[line[:1000] for line in text.splitlines() if re.search(r'Error|Exception|failed|shutdown|dispose',line,re.I)]
            (output/'server-diagnostics.json').write_text(json.dumps({'isolatedFixture':True,'errors':lines[-25:],'stopAcknowledged':stopped},indent=2))
    for repo in (ROOT,ROOT.parent/'NextGenSoftware-Libraries',ROOT.parent/'holochain-client-csharp'):
        if (repo/'.git').exists():
            check(['git','-C',str(repo),'submodule','foreach','--recursive','git clean -qfdX'],timeout=60)
            check(['git','-C',str(repo),'clean','-qfdX'],timeout=60)
    shutil.rmtree(owned)
    if owned.exists():raise RuntimeError('Owned fixture/cache remains.')
    (output/'cleanup.json').write_text(json.dumps({'ownedOfficialServerStopped':stopped,'ownedFixtureAndCachesAbsent':True,'ownedIgnoredBuildOutputsCleaned':True,'localLaptopRuntimeCreated':False},indent=2))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--cleanup',action='store_true');parser.add_argument('--lifecycle-only',action='store_true');parser.add_argument('--core-only',action='store_true');parser.add_argument('--deletion-only',action='store_true');parser.add_argument('--native-data-only',action='store_true');args=parser.parse_args()
    try:sys.exit(cleanup() if args.cleanup else run(args.lifecycle_only,args.core_only,args.deletion_only,args.native_data_only))
    except Exception as error:
        print('D1_NATIVE_RUNNER_FAILURE:'+json.dumps({'phase':PHASE,'type':type(error).__name__,'message':str(error)[:400]}),file=sys.stderr);sys.exit(1)
