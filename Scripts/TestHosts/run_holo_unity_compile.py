"""Compile the exact shipping Unity/Core dependency graph; no backend is started."""
import argparse,hashlib,json,os,platform,re,shutil,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
def cmd(args,timeout=60,**kw):
    return subprocess.run(args,capture_output=True,text=True,timeout=timeout,**kw)
def check(args,**kw):
    result=cmd(args,**kw)
    if result.returncode:raise RuntimeError('Command failed: '+args[0])
    return result.stdout.strip()
def scope():
    if os.environ.get('GITHUB_ACTIONS')!='true' or platform.system()!='Linux':raise ValueError('Owned Linux CI only.')
    owner=os.environ['GITHUB_RUN_ID']+'-'+os.environ['GITHUB_RUN_ATTEMPT']
    if not re.fullmatch('[0-9]+-[0-9]+',owner):raise ValueError('Invalid run identity.')
    temp=Path(os.environ['RUNNER_TEMP']).resolve(strict=True);workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated checkout.')
    return temp/('oasis-holo-unity-compile-'+owner),workspace/'holo-unity-compile-receipt',owner

def run():
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Fresh owned fixture required.')
    owned.mkdir();(owned/'owner.json').write_text(json.dumps({'owner':owner}))
    env=dict(os.environ,DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    project=ROOT/'Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.HoloOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.HoloOASIS.IntegrationTests.csproj'
    result=cmd(['dotnet','build',str(project),'-c','Release','-p:HoloUnityTests=true','-m:2','-nr:false','-p:UseSharedCompilation=false','--nologo'],env=env,timeout=900)
    errors=[]
    for line in (result.stdout+'\n'+result.stderr).splitlines():
        if re.search(r'error [A-Z]+[0-9]+|Build succeeded|Build FAILED|Time Elapsed:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):
            print(line[:1200],flush=True)
            if 'error ' in line:errors.append(line[:1200])
    record={'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'core':check(['git','-C',str(ROOT),'rev-parse','HEAD:OASIS Architecture/NextGenSoftware.OASIS.API.Core']),'compiled':result.returncode==0,'backendCalls':0,'nativeTestsRun':0,'conductorStarted':False,'errors':errors[:15]}
    if result.returncode:
        (owned/'compiler.json').write_text(json.dumps(record,indent=2));return result.returncode
    core=ROOT/'OASIS Architecture/NextGenSoftware.OASIS.API.Core/bin/Release'
    binaries=[core/'net10.0/NextGenSoftware.OASIS.API.Core.dll',core/'netstandard2.1/NextGenSoftware.OASIS.API.Core.dll',ROOT/'Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity/bin/Release/netstandard2.1/NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity.dll']
    artifacts=[]
    for p in binaries:
        if not p.is_file() or p.stat().st_size==0:raise ValueError('Required compiled framework output missing: '+p.name)
        artifacts.append({'path':p.relative_to(ROOT).as_posix(),'bytes':p.stat().st_size,'sha256':hashlib.sha256(p.read_bytes()).hexdigest()})
    record['frameworkOutputs']=artifacts;record['scope']='Combined-source compiler gate only; retained native Unity receipt is separate, no native/provider/current CQL functional replay.'
    (owned/'compiler.json').write_text(json.dumps(record,indent=2));return 0

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    if owned.is_symlink() or owned.resolve().parent!=Path(os.environ['RUNNER_TEMP']).resolve() or json.loads((owned/'owner.json').read_text()).get('owner')!=owner:raise ValueError('Unsafe owned cleanup path.')
    output.mkdir(exist_ok=True)
    p=owned/'compiler.json'
    if p.exists():
        if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected compact report.')
        json.loads(p.read_text());shutil.copyfile(p,output/'compiler.json')
    for repo in (ROOT,ROOT.parent/'NextGenSoftware-Libraries',ROOT.parent/'holochain-client-csharp'):
        if (repo/'.git').exists():
            check(['git','-C',str(repo),'submodule','foreach','--recursive','git clean -qfdX'])
            check(['git','-C',str(repo),'clean','-qfdX'])
    shutil.rmtree(owned)
    if owned.exists():raise RuntimeError('Owned cache/output remains.')
    (output/'cleanup.json').write_text(json.dumps({'ownedIgnoredOutputsCleaned':True,'ownedFixtureAndCachesAbsent':True,'backendCalls':0,'localLaptopRuntimeCreated':False},indent=2))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--cleanup',action='store_true');args=parser.parse_args()
    try:sys.exit(cleanup() if args.cleanup else run())
    except Exception as error:
        print('HOLO_UNITY_COMPILE_FAILURE:'+json.dumps({'type':type(error).__name__}),file=sys.stderr);sys.exit(1)
