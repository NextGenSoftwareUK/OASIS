"""One real Fauna container on an owned GitHub runner; secrets stay in process memory."""
import argparse,json,os,platform,re,shutil,subprocess,sys,time,urllib.request,urllib.error
from pathlib import Path
from xml.etree import ElementTree
IMAGE='docker.io/fauna/faunadb@sha256:9de237ee088382be20fe9a740f447ddae4632fb5c5b031035d923b14b11a31c3'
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
    owned=temp/('oasis-fauna-'+run+'-'+attempt)
    workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated CI checkout.')
    output=workspace/'fauna-native-receipt'
    return owned,output,'oasis_fauna_'+run+'_'+attempt

def query(endpoint,key,text,timeout=5):
    request=urllib.request.Request(endpoint+'/query/1',data=json.dumps({'query':text}).encode(),headers={'Authorization':'Bearer '+key,'Content-Type':'application/json','X-Format':'simple'})
    with urllib.request.urlopen(request,timeout=timeout) as response:body=json.load(response)
    if 'error' in body:raise RuntimeError('Owned Fauna query rejected.')
    return body['data']

def run(native_data=False):
    global PHASE
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Owned fixture and report paths must be new.')
    owned.mkdir();state={'owner':owner,'imageOwned':False};(owned/'owner.json').write_text(json.dumps(state))
    PHASE='image'
    existed=cmd(['docker','image','inspect',IMAGE]).returncode==0
    check(['docker','pull',IMAGE],timeout=180)
    state['imageOwned']=not existed;(owned/'owner.json').write_text(json.dumps(state))
    check(['docker','create','--name',owner,'--label','oasis.fauna.owner='+owner,'--memory','6g','-p','127.0.0.1::8443',IMAGE])
    check(['docker','start',owner])
    port=check(['docker','inspect','--format','{{(index (index .NetworkSettings.Ports "8443/tcp") 0).HostPort}}',owner])
    if not re.fullmatch('[0-9]+',port):raise ValueError('Invalid owned port.')
    endpoint='http://127.0.0.1:'+port
    PHASE='readiness'
    ready=False
    for attempt in range(30):
        try:
            if query(endpoint,'secret','1 + 1',2)!=2:raise RuntimeError('Wrong native protocol result.')
            ready=True;break
        except urllib.error.HTTPError as error:
            if error.code!=503:raise RuntimeError('Fauna bootstrap HTTP '+str(error.code)) from None
        except (urllib.error.URLError,TimeoutError,ConnectionResetError,ConnectionAbortedError):pass
        time.sleep(1)
    if not ready:raise RuntimeError('Owned Fauna readiness deadline.')
    PHASE='owned-database'
    database=query(endpoint,'secret','Database.create({name:'+json.dumps(owner)+'})')
    if database.get('name')!=owner:raise ValueError('Wrong owned database.')
    key=query(endpoint,'secret','Key.create({role:"admin",database:'+json.dumps(owner)+'}).secret')
    if not isinstance(key,str) or not key or key=='secret':raise ValueError('Owned scoped key missing.')
    env=dict(os.environ,OASIS_FAUNA_CI_FIXTURE=str(owned),OASIS_FAUNA_NATIVE_ENDPOINT=endpoint,OASIS_FAUNA_NATIVE_SECRET=key,
        DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    project=ROOT/'Providers/Cloud/TestProjects/NextGenSoftware.OASIS.API.Providers.FaunaOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.FaunaOASIS.IntegrationTests.csproj'
    PHASE='native-tests'
    suite = 'FaunaNativeDataTests' if native_data else 'FaunaNativeCoreStorageConformanceTests'
    extra_logger = 'trx;LogFileName=engine.trx' if native_data else 'console;verbosity=detailed'
    result=cmd(['dotnet','test',str(project),'--logger',extra_logger,'-c','Release','--filter','FullyQualifiedName~'+suite,'-m:2','-nr:false','-p:UseSharedCompilation=false','--results-directory',str(owned/'test-results'),'--logger','console;verbosity=normal'],env=env,timeout=600)
    for line in (result.stdout+'\n'+result.stderr).splitlines():
        if re.search(r'FAUNA_NATIVE_OUTCOME:|HYPERDRIVE_|FaunaOASIS:|error [A-Z]+[0-9]+|Test Run |Total tests:|Passed:|Failed:|Skipped:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):
            print(line.replace(key,'[REDACTED]')[:1200],flush=True)
    if result.returncode:return result.returncode
    PHASE='native-receipts'
    if native_data:
        counters = ElementTree.parse(owned/'test-results'/'engine.trx').find('.//{*}Counters')
        if counters is None or any(counters.get(field) != expected for field, expected in
                                   {'total':'1', 'executed':'1', 'passed':'1', 'failed':'0'}.items()):
            raise RuntimeError('Native import qualification did not execute its exact real-engine test.')
        (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),
            'image':IMAGE,'nativeImport':1,'virtualMappings':1,'skipped':0},indent=2))
        return 0
    for mode in ('async','sync'):
        report=json.loads((owned/(mode+'.json')).read_text())
        if report['Mode']!='native' or not report['Succeeded'] or not report['FixtureCleanupComplete'] or len(report['Passed'])!=26:raise RuntimeError('Native suite receipt incomplete.')
    counts=query(endpoint,key,'{avatars:oasis_avatars.all().count(),details:oasis_avatar_details.all().count(),holons:oasis_holons.all().count()}')
    if counts!={'avatars':0,'details':0,'holons':0}:raise RuntimeError('Independent native fixture collections not empty.')
    (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'image':IMAGE,'nativeCounts':counts,'done':52,'total':52,'hosted':False},indent=2))
    return 0

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    if owned.is_symlink() or owned.resolve().parent!=Path(os.environ['RUNNER_TEMP']).resolve():raise ValueError('Unsafe fixture path.')
    state=json.loads((owned/'owner.json').read_text())
    if state.get('owner')!=owner:raise ValueError('Wrong fixture owner.')
    output.mkdir(parents=True,exist_ok=True)
    for name in ('async.json','sync.json','independent.json'):
        p=owned/name
        if p.exists():
            if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected report.')
            json.loads(p.read_text());shutil.copyfile(p,output/name)
    inspected=cmd(['docker','inspect','--format','{{index .Config.Labels "oasis.fauna.owner"}}',owner])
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
    parser=argparse.ArgumentParser();parser.add_argument('--cleanup',action='store_true');parser.add_argument('--native-data',action='store_true');args=parser.parse_args()
    try:sys.exit(cleanup() if args.cleanup else run(args.native_data))
    except Exception as error:
        print('FAUNA_NATIVE_RUNNER_FAILURE:'+json.dumps({'phase':PHASE,'type':type(error).__name__}),file=sys.stderr);sys.exit(1)
