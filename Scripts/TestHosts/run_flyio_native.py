"""One real PostgreSQL container on an owned GitHub runner; secrets stay in process memory."""
import argparse,json,os,platform,re,shutil,subprocess,sys,time,secrets
from pathlib import Path
IMAGE='docker.io/library/postgres@sha256:45cd22f8d32e189d245403954882f88e7a8714301fda80dab6da90f1265b25a3'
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
    owned=temp/('oasis-flyio-'+run+'-'+attempt)
    workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated CI checkout.')
    output=workspace/'flyio-native-receipt'
    return owned,output,'oasis_flyio_'+run+'_'+attempt

def run():
    global PHASE
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Owned fixture and report paths must be new.')
    owned.mkdir();state={'owner':owner,'imageOwned':False};(owned/'owner.json').write_text(json.dumps(state))
    PHASE='image'
    existed=cmd(['docker','image','inspect',IMAGE]).returncode==0
    check(['docker','pull',IMAGE],timeout=180)
    state['imageOwned']=not existed;(owned/'owner.json').write_text(json.dumps(state))
    password=secrets.token_hex(24)
    container_env=dict(os.environ,POSTGRES_PASSWORD=password)
    check(['docker','create','--name',owner,'--label','oasis.flyio.owner='+owner,'--memory','2g','-e','POSTGRES_PASSWORD','-p','127.0.0.1::5432',IMAGE],env=container_env)
    check(['docker','start',owner])
    port=check(['docker','inspect','--format','{{(index (index .NetworkSettings.Ports "5432/tcp") 0).HostPort}}',owner])
    if not re.fullmatch('[0-9]+',port):raise ValueError('Invalid owned port.')
    PHASE='readiness'
    ready=False
    for attempt in range(40):
        try:
            ready=cmd(['docker','exec',owner,'pg_isready','-h','127.0.0.1','-U','postgres'],timeout=3).returncode==0
        except subprocess.TimeoutExpired:ready=False
        if ready:break
        time.sleep(1)
    if not ready:raise RuntimeError('Owned PostgreSQL readiness deadline.')
    PHASE='owned-databases'
    for mode in ('async','sync'):
        check(['docker','exec',owner,'psql','-U','postgres','-d','postgres','-v','ON_ERROR_STOP=1','-c','CREATE DATABASE oasis_fly_'+mode])
    env=dict(os.environ,OASIS_FLYIO_CI_FIXTURE=str(owned),OASIS_FLYIO_CI_PORT=port,OASIS_FLYIO_CI_PASSWORD=password,
        DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    project=ROOT/'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.IntegrationTests.csproj'
    PHASE='native-tests'
    result=cmd(['dotnet','test',str(project),'--logger','console;verbosity=detailed','-c','Release','--filter','FullyQualifiedName~FlyIoNativeCoreStorageConformanceTests','-m:2','-nr:false','-p:UseSharedCompilation=false','--results-directory',str(owned/'test-results'),'--logger','console;verbosity=normal'],env=env,timeout=600)
    for line in (result.stdout+'\n'+result.stderr).splitlines():
        if re.search(r'FLYIO_NATIVE_OUTCOME:|HYPERDRIVE_|error [A-Z]+[0-9]+|Test Run |Total tests:|Passed:|Failed:|Skipped:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):
            print(line.replace(password,'[REDACTED]')[:1200],flush=True)
    if result.returncode:return result.returncode
    PHASE='native-receipts'
    counts={}
    for mode in ('async','sync'):
        report=json.loads((owned/(mode+'.json')).read_text())
        identity=json.loads((owned/('identity-'+mode+'.json')).read_text())
        if report['Mode']!='native' or not report['Succeeded'] or not report['FixtureCleanupComplete'] or len(report['Passed'])!=26:raise RuntimeError('Native suite receipt incomplete.')
        if not identity['providerKeyRoundTrip'] or identity['ownedTombstonesRemoved']!=5 or not identity['nativeCurrentTablesEmpty']:raise RuntimeError('Native identity/cleanup receipt incomplete.')
        sql='SELECT (SELECT count(*) FROM oasis_avatars)::text || chr(44) || (SELECT count(*) FROM oasis_avatar_details)::text || chr(44) || (SELECT count(*) FROM oasis_holons)::text'
        observed=check(['docker','exec',owner,'psql','-U','postgres','-d','oasis_fly_'+mode,'-v','ON_ERROR_STOP=1','-At','-c',sql])
        if observed!='0,0,0':raise RuntimeError('Independent native PostgreSQL tables not empty.')
        counts[mode]={'avatars':0,'details':0,'holons':0}
    (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'image':IMAGE,'nativeCounts':counts,'done':52,'total':52,'providerKeyModes':2,'hosted':False},indent=2))
    return 0

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    if owned.is_symlink() or owned.resolve().parent!=Path(os.environ['RUNNER_TEMP']).resolve():raise ValueError('Unsafe fixture path.')
    state=json.loads((owned/'owner.json').read_text())
    if state.get('owner')!=owner:raise ValueError('Wrong fixture owner.')
    output.mkdir(parents=True,exist_ok=True)
    for name in ('async.json','sync.json','identity-async.json','identity-sync.json','independent.json'):
        p=owned/name
        if p.exists():
            if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected report.')
            json.loads(p.read_text());shutil.copyfile(p,output/name)
    inspected=cmd(['docker','inspect','--format','{{index .Config.Labels "oasis.flyio.owner"}}',owner])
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
    parser=argparse.ArgumentParser();parser.add_argument('--cleanup',action='store_true');args=parser.parse_args()
    try:sys.exit(cleanup() if args.cleanup else run())
    except Exception as error:
        print('FLYIO_NATIVE_RUNNER_FAILURE:'+json.dumps({'phase':PHASE,'type':type(error).__name__}),file=sys.stderr);sys.exit(1)
