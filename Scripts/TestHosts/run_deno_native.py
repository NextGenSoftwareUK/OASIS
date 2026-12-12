"""One official Deno KV container on an owned GitHub runner; secrets stay in process memory."""
import argparse,json,os,platform,re,shutil,subprocess,sys,time,secrets,sqlite3,urllib.request,urllib.error
from pathlib import Path
IMAGE='ghcr.io/denoland/denokv@sha256:894e40628364db441978f5c9d0b4c8d7516d02002676b9feaa2114ac41d0d26b'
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
    owned=temp/('oasis-deno-'+run+'-'+attempt)
    workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated CI checkout.')
    output=workspace/'deno-native-receipt'
    return owned,output,'oasis_deno_'+run+'_'+attempt

def run():
    global PHASE
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Owned fixture and report paths must be new.')
    owned.mkdir();state={'owner':owner,'imageOwned':False};(owned/'owner.json').write_text(json.dumps(state))
    PHASE='image'
    existed=cmd(['docker','image','inspect',IMAGE]).returncode==0
    check(['docker','pull',IMAGE],timeout=180)
    state['imageOwned']=not existed;(owned/'owner.json').write_text(json.dumps(state))
    token=secrets.token_hex(24)
    container_env=dict(os.environ,DENO_KV_ACCESS_TOKEN=token,DENO_KV_SQLITE_PATH='/data/denokv.sqlite')
    check(['docker','create','--name',owner,'--label','oasis.deno.owner='+owner,'--memory','1g','-e','DENO_KV_ACCESS_TOKEN','-e','DENO_KV_SQLITE_PATH','--mount','type=volume,target=/data','-p','127.0.0.1::4512',IMAGE,'serve'],env=container_env)
    check(['docker','start',owner])
    port=check(['docker','inspect','--format','{{(index (index .NetworkSettings.Ports "4512/tcp") 0).HostPort}}',owner])
    if not re.fullmatch('[0-9]+',port):raise ValueError('Invalid owned port.')
    endpoint='http://127.0.0.1:'+port+'/'
    PHASE='readiness'
    metadata=None
    for attempt in range(30):
        try:
            request=urllib.request.Request(endpoint,data=json.dumps({'supportedVersions':[1,2,3]}).encode(),headers={'Authorization':'Bearer '+token,'Content-Type':'application/json'})
            with urllib.request.urlopen(request,timeout=2) as response:metadata=json.load(response)
            break
        except urllib.error.HTTPError:raise RuntimeError('Owned Deno metadata rejected.') from None
        except (urllib.error.URLError,TimeoutError,ConnectionResetError,ConnectionAbortedError):time.sleep(1)
    if metadata is None:raise RuntimeError('Owned Deno readiness deadline.')
    if metadata.get('version')!=3 or not any(e.get('url')=='/v2' and e.get('consistency')=='strong' for e in metadata.get('endpoints',[])):raise RuntimeError('Unexpected native Deno protocol metadata.')
    env=dict(os.environ,OASIS_DENO_CI_FIXTURE=str(owned),OASIS_DENO_NATIVE_ENDPOINT=endpoint,OASIS_DENO_NATIVE_TOKEN=token,
        DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    project=ROOT/'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.IntegrationTests.csproj'
    PHASE='native-tests'
    result=cmd(['dotnet','test',str(project),'--logger','console;verbosity=detailed','-c','Release','--filter','FullyQualifiedName~DenoNativeCoreStorageConformanceTests','-m:2','-nr:false','-p:UseSharedCompilation=false','--results-directory',str(owned/'test-results')],env=env,timeout=600)
    for line in (result.stdout+'\n'+result.stderr).splitlines():
        if re.search(r'DENO_NATIVE_OUTCOME:|HYPERDRIVE_|error [A-Z]+[0-9]+|Test Run |Total tests:|Passed:|Failed:|Skipped:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):
            print(line.replace(token,'[REDACTED]')[:1200],flush=True)
    if result.returncode:return result.returncode
    PHASE='native-receipts'
    for mode in ('async','sync'):
        report=json.loads((owned/(mode+'.json')).read_text())
        identity=json.loads((owned/('identity-'+mode+'.json')).read_text())
        if report['Mode']!='native' or not report['Succeeded'] or not report['FixtureCleanupComplete'] or len(report['Passed'])!=26:raise RuntimeError('Native suite receipt incomplete.')
        if not identity['providerKeyRoundTrip']:raise RuntimeError('Native provider-key receipt incomplete.')
    native_data=json.loads((owned/'native-data.json').read_text())
    if native_data!={'passed':1,'applicationKeysRemoved':True}:raise RuntimeError('Native data acceptance receipt incomplete.')
    PHASE='native-sqlite-count'
    check(['docker','stop','--time','10',owner],timeout=20)
    snapshot=owned/'native-snapshot';snapshot.mkdir()
    check(['docker','cp',owner+':/data/.',str(snapshot)])
    database=snapshot/'denokv.sqlite'
    if database.is_symlink() or not database.is_file():raise ValueError('Missing owned native database snapshot.')
    with sqlite3.connect(database) as db:
        db.execute('PRAGMA query_only=ON')
        count=db.execute('SELECT count(*) FROM kv').fetchone()[0]
    if count!=0:raise RuntimeError('Independent native Deno KV keys remain.')
    (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'image':IMAGE,'nativeKvRows':count,'protocolVersion':metadata['version'],'nativeRelativeDataEndpoint':True,'done':52,'total':52,'providerKeyModes':2,'hosted':False,'snapshotTakenAfterOwnedServerStopped':True},indent=2))
    PHASE='native-cql'
    check(['docker','start',owner])
    port=check(['docker','inspect','--format','{{(index (index .NetworkSettings.Ports "4512/tcp") 0).HostPort}}',owner])
    if not re.fullmatch('[0-9]+',port):raise ValueError('Invalid owned port.')
    env['OASIS_DENO_NATIVE_ENDPOINT']='http://127.0.0.1:'+port+'/'
    time.sleep(5)
    result=cmd(['dotnet','test',str(project),'-c','Release','--filter','FullyQualifiedName~DenoDeployNativeCqlTests','-m:2','-nr:false','-p:UseSharedCompilation=false','--logger','console;verbosity=normal'],env=env,timeout=600)
    if result.returncode or not re.search(r'Total tests:\s+1\b',result.stdout) or not re.search(r'Passed:\s+1\b',result.stdout):
        print(result.stdout[-3000:].replace(token,'[REDACTED]'));raise RuntimeError('Native CQL did not pass.')
    print('NATIVE_CQL_PASSED')
    return 0

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    if owned.is_symlink() or owned.resolve().parent!=Path(os.environ['RUNNER_TEMP']).resolve():raise ValueError('Unsafe fixture path.')
    state=json.loads((owned/'owner.json').read_text())
    if state.get('owner')!=owner:raise ValueError('Wrong fixture owner.')
    output.mkdir(parents=True,exist_ok=True)
    for name in ('async.json','sync.json','identity-async.json','identity-sync.json','independent.json','native-data.json'):
        p=owned/name
        if p.exists():
            if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected report.')
            json.loads(p.read_text());shutil.copyfile(p,output/name)
    inspected=cmd(['docker','inspect','--format','{{index .Config.Labels "oasis.deno.owner"}}',owner])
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
        print('DENO_NATIVE_RUNNER_FAILURE:'+json.dumps({'phase':PHASE,'type':type(error).__name__}),file=sys.stderr);sys.exit(1)
