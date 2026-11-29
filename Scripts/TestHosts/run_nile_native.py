"""One first-party Nile container on an owned GitHub runner; secrets stay in process memory."""
import argparse,json,os,platform,re,shutil,subprocess,sys,time,secrets,xml.etree.ElementTree as ET
from pathlib import Path
IMAGE='ghcr.io/niledatabase/testingcontainer@sha256:83735c90f37032128f7377cdf2e6b1e39c29bd1ef7636dc9ef98a8768a735f01'
PHASE='scope'
ROOT=Path(__file__).resolve().parents[2]
def cmd(args,**kw):
    return subprocess.run(args,capture_output=True,text=True,timeout=kw.pop('timeout',30),**kw)
def check(args,**kw):
    result=cmd(args,**kw)
    if result.returncode:raise RuntimeError('Command failed: '+args[0])
    return result.stdout.strip()
def scope():
    if os.environ.get('GITHUB_ACTIONS')!='true' or platform.system()!='Linux':raise ValueError('Owned Linux CI only.')
    run=os.environ['GITHUB_RUN_ID'];attempt=os.environ['GITHUB_RUN_ATTEMPT']
    if not re.fullmatch(r'[0-9]+',run+attempt):raise ValueError('Invalid run identity.')
    temp=Path(os.environ['RUNNER_TEMP']).resolve(strict=True)
    owned=temp/('oasis-nile-'+run+'-'+attempt)
    workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated CI checkout.')
    output=workspace/'nile-native-receipt'
    return owned,output,'oasis_nile_'+run+'_'+attempt

def run(protocol=False):
    global PHASE
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Owned fixture and report paths must be new.')
    owned.mkdir();state={'owner':owner,'imageOwned':False};(owned/'owner.json').write_text(json.dumps(state))
    PHASE='image'
    existed=cmd(['docker','image','inspect',IMAGE]).returncode==0
    check(['docker','pull',IMAGE],timeout=180)
    state['imageOwned']=not existed;(owned/'owner.json').write_text(json.dumps(state))
    password='password'
    username='00000000-0000-0000-0000-000000000000'
    check(['docker','create','--name',owner,'--label','oasis.nile.owner='+owner,'--memory','3g','--cpus','2','-p','127.0.0.1::5432',IMAGE])
    check(['docker','start',owner])
    port=check(['docker','inspect','--format','{{(index (index .NetworkSettings.Ports "5432/tcp") 0).HostPort}}',owner])
    if not re.fullmatch('[0-9]+',port):raise ValueError('Invalid owned port.')
    native_env=dict(os.environ,PGPASSWORD=password,PGCONNECT_TIMEOUT='2')
    def sql(statement):
        return check(['docker','exec','-e','PGPASSWORD',owner,'psql','-h','127.0.0.1','-U',username,'-d','test','-v','ON_ERROR_STOP=1','-At','-c',statement],env=native_env,timeout=5)
    PHASE='readiness'
    ready=False
    for attempt in range(120):
        try:
            ready=sql('SELECT 1')=='1'
            if ready:break
        except (RuntimeError,subprocess.TimeoutExpired):pass
        time.sleep(1)
    if not ready:raise RuntimeError('Owned Nile readiness deadline.')
    PHASE='nile-native-identity'
    if sql("SELECT to_regclass('tenants') IS NOT NULL")!='t':raise RuntimeError('Official Nile built-in tenant relation missing.')
    nile_extensions=sql('SELECT extname FROM pg_extension ORDER BY extname').splitlines()
    env=dict(os.environ,OASIS_NILE_CI_FIXTURE=str(owned),OASIS_NILE_CI_PORT=port,OASIS_NILE_CI_PASSWORD=password,
        DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    project=ROOT/'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.NileOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.NileOASIS.IntegrationTests.csproj'
    PHASE='native-tests'
    result=cmd(['dotnet','test',str(project),'-c','Release','--filter','FullyQualifiedName~'+('NileProtocolHandshakeTests' if protocol else 'NileNativeCoreStorageConformanceTests'),'-m:2','-nr:false','-p:UseSharedCompilation=false','--results-directory',str(owned/'test-results'),'--logger','console;verbosity=normal','--logger','trx;LogFileName=native.trx'],env=env,timeout=600)
    for line in (result.stdout+'\n'+result.stderr).splitlines():
        if re.search(r'NILE_NATIVE_OUTCOME:|NILE_PROTOCOL_OUTCOME:|error [A-Z]+[0-9]+|Test Run |Total tests:|Passed:|Failed:|Skipped:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):
            print(line.replace(password,'[REDACTED]')[:1200],flush=True)
    if result.returncode:
        trx=owned/'test-results/native.trx'
        failures=[]
        if trx.exists() and trx.stat().st_size<1048576:
            tree=ET.fromstring(trx.read_text())
            for element in tree.iter():
                if element.tag.endswith('Message') and element.text:
                    message=element.text.replace(password,'[REDACTED]')[:1800]
                    failures.append(message)
            (owned/'failure.json').write_text(json.dumps({'phase':'pre-suite-or-native','messages':failures,'source':check(['git','-C',str(ROOT),'rev-parse','HEAD'])},indent=2))
            print('NILE_NATIVE_TEST_FAILURE:'+json.dumps({'messages':failures}),flush=True)
        return result.returncode
    if protocol:
        receipt=json.loads((owned/'protocol.json').read_text())
        if not receipt['ProfileSucceeded'] or not receipt['ParameterRoundTrip'] or receipt['NativeStorageAcceptance']:raise RuntimeError('Protocol diagnosis incomplete.')
        if sql("SELECT count(*) FROM pg_tables WHERE schemaname='public' AND tablename IN ('oasis_avatars','oasis_avatar_details','oasis_holons')")!='0':raise RuntimeError('Read-only diagnosis created storage tables.')
        return 0
    PHASE='native-receipts'
    counts={}
    for mode in ('async','sync'):
        report=json.loads((owned/(mode+'.json')).read_text())
        identity=json.loads((owned/('identity-'+mode+'.json')).read_text())
        if report['Mode']!='native' or not report['Succeeded'] or not report['FixtureCleanupComplete'] or len(report['Passed'])!=26:raise RuntimeError('Native suite receipt incomplete.')
        if not identity['providerKeyRoundTrip'] or identity['ownedTombstonesRemoved']!=5 or not identity['nativeCurrentTablesEmpty']:raise RuntimeError('Native identity/cleanup receipt incomplete.')
        sql='SELECT (SELECT count(*) FROM oasis_avatars)::text || chr(44) || (SELECT count(*) FROM oasis_avatar_details)::text || chr(44) || (SELECT count(*) FROM oasis_holons)::text'
        observed=check(['docker','exec','-e','PGPASSWORD',owner,'psql','-h','127.0.0.1','-U',username,'-d','test','-v','ON_ERROR_STOP=1','-At','-c',sql],env=native_env)
        if observed!='0,0,0':raise RuntimeError('Independent native PostgreSQL tables not empty.')
        counts[mode]={'avatars':0,'details':0,'holons':0}
    (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'image':IMAGE,'nativeCounts':counts,'done':52,'total':52,'providerKeyModes':2,'hosted':False,'nileBuiltinTenantsVerified':True,'nileExtensions':nile_extensions,'scope':'Actual first-party Nile engine with shared non-tenant OASIS tables; hosted cloud and tenant-isolation features separate.'},indent=2))
    return 0

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    if owned.is_symlink() or owned.resolve().parent!=Path(os.environ['RUNNER_TEMP']).resolve():raise ValueError('Unsafe fixture path.')
    state=json.loads((owned/'owner.json').read_text())
    if state.get('owner')!=owner:raise ValueError('Wrong fixture owner.')
    output.mkdir(parents=True,exist_ok=True)
    for name in ('async.json','sync.json','identity-async.json','identity-sync.json','independent.json','failure.json','protocol.json'):
        p=owned/name
        if p.exists():
            if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected report.')
            json.loads(p.read_text());shutil.copyfile(p,output/name)
    inspected=cmd(['docker','inspect','--format','{{index .Config.Labels "oasis.nile.owner"}}',owner])
    if inspected.returncode==0:
        if inspected.stdout.strip()!=owner:raise ValueError('Refusing foreign container cleanup.')
        check(['docker','rm','--force','--volumes',owner])
    elif not re.search(r'No such (?:object|container)',inspected.stderr,re.I):raise RuntimeError('Cannot verify owned container absence.')
    if cmd(['docker','inspect',owner]).returncode==0:raise RuntimeError('Owned container remains.')
    if state['imageOwned']:check(['docker','image','rm',IMAGE],timeout=60)
    for repo in (ROOT,ROOT.parent/'NextGenSoftware-Libraries',ROOT.parent/'holochain-client-csharp'):
        if (repo/'.git').exists():
            check(['git','-C',str(repo),'submodule','foreach','--recursive','git clean -qfdX'],timeout=60)
            check(['git','-C',str(repo),'clean','-qfdX'],timeout=60)
    shutil.rmtree(owned)
    if owned.exists():raise RuntimeError('Owned fixture/cache remains.')
    output.mkdir(parents=True,exist_ok=True)
    (output/'cleanup.json').write_text(json.dumps({'ownedContainerAbsent':True,'ownedVolumeRemoved':True,'ownedFixtureAndCachesAbsent':True,'ownedIgnoredBuildOutputsCleaned':True,'imageRemovedIfOwned':True,'localLaptopRuntimeCreated':False},indent=2))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--cleanup',action='store_true');parser.add_argument('--protocol',action='store_true');args=parser.parse_args()
    try:sys.exit(cleanup() if args.cleanup else run(args.protocol))
    except Exception as error:
        print('NILE_NATIVE_RUNNER_FAILURE:'+json.dumps({'phase':PHASE,'type':type(error).__name__}),file=sys.stderr);sys.exit(1)
