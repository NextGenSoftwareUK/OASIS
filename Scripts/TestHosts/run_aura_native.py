"""One official Neo4j container on an owned GitHub runner; secrets stay in process memory."""
import argparse,json,os,platform,re,shutil,subprocess,sys,time,secrets,base64,urllib.request,urllib.error
from pathlib import Path
IMAGE='docker.io/library/neo4j@sha256:b944bf395bc785d9f3f270a7f0dc3ff0b25c5f4268d01d63b727485fda5587d2'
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
    owned=temp/('oasis-aura-'+run+'-'+attempt)
    workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated CI checkout.')
    output=workspace/'aura-native-receipt'
    return owned,output,'oasis_aura_'+run+'_'+attempt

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
    container_env=dict(os.environ,NEO4J_AUTH='neo4j/'+password)
    check(['docker','create','--name',owner,'--label','oasis.aura.owner='+owner,'--memory','2g','-e','NEO4J_AUTH','-e','NEO4J_server_memory_heap_initial__size=256m','-e','NEO4J_server_memory_heap_max__size=512m','-e','NEO4J_server_memory_pagecache_size=128m','-p','127.0.0.1::7687','-p','127.0.0.1::7474',IMAGE],env=container_env)
    check(['docker','start',owner])
    def port_for(port):
        value=check(['docker','inspect','--format','{{(index (index .NetworkSettings.Ports "'+str(port)+'/tcp") 0).HostPort}}',owner])
        if not re.fullmatch('[0-9]+',value):raise ValueError('Invalid owned port.')
        return value
    bolt='bolt://127.0.0.1:'+port_for(7687)
    http='http://127.0.0.1:'+port_for(7474)+'/db/neo4j/tx/commit'
    def query(statement,timeout=5):
        auth=base64.b64encode(('neo4j:'+password).encode()).decode()
        request=urllib.request.Request(http,data=json.dumps({'statements':[{'statement':statement}]}).encode(),headers={'Authorization':'Basic '+auth,'Content-Type':'application/json'})
        with urllib.request.urlopen(request,timeout=timeout) as response:body=json.load(response)
        if body.get('errors'):raise RuntimeError('Owned Neo4j query rejected.')
        return body['results'][0]['data'][0]['row'][0]
    PHASE='readiness'
    ready=False
    for attempt in range(60):
        try:
            ready=query('RETURN 1 AS ready',2)==1
            if ready:break
        except urllib.error.HTTPError as error:
            if error.code not in (503,404):raise RuntimeError('Owned Neo4j readiness HTTP '+str(error.code)) from None
        except (urllib.error.URLError,TimeoutError,ConnectionResetError,ConnectionAbortedError):pass
        time.sleep(1)
    if not ready:raise RuntimeError('Owned Neo4j readiness deadline.')
    if query('MATCH (n) RETURN count(n) AS count')!=0:raise RuntimeError('Owned graph must begin empty.')
    env=dict(os.environ,OASIS_AURA_CI_FIXTURE=str(owned),OASIS_AURA_NATIVE_ENDPOINT=bolt,OASIS_AURA_CI_PASSWORD=password,
        DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    project=ROOT/'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura.IntegrationTests/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura.IntegrationTests.csproj'
    PHASE='native-tests'
    result=cmd(['dotnet','test',str(project),'--logger','console;verbosity=detailed','-c','Release','--filter','FullyQualifiedName~AuraNativeCoreStorageConformanceTests','-m:2','-nr:false','-p:UseSharedCompilation=false','--results-directory',str(owned/'test-results'),'--logger','console;verbosity=normal'],env=env,timeout=600)
    for line in (result.stdout+'\n'+result.stderr).splitlines():
        if re.search(r'AURA_NATIVE_OUTCOME:|HYPERDRIVE_|AURA_NATIVE_GRAPH:|error [A-Z]+[0-9]+|Test Run |Total tests:|Passed:|Failed:|Skipped:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):
            print(line.replace(password,'[REDACTED]')[:1200],flush=True)
    if result.returncode:
        PHASE='failed-native-graph-observation'
        observed=query('MATCH (n) WITH labels(n) AS labels, count(*) AS count, collect(keys(n))[0] AS fields RETURN collect({labels:labels,count:count,fields:fields}) AS observed')
        (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'accepted':False,'nativeGraphLabelsAndFieldsOnly':observed,'scope':'Owned fresh CI graph only; no record values, credentials or shared graph inspected.'},indent=2))
        print('AURA_NATIVE_FAILED_GRAPH:'+json.dumps({'labelsAndFieldsOnly':observed}),flush=True)
        return result.returncode
    PHASE='native-receipts'
    for mode in ('async','sync'):
        report=json.loads((owned/(mode+'.json')).read_text())
        identity=json.loads((owned/('identity-'+mode+'.json')).read_text())
        if report['Mode']!='native' or not report['Succeeded'] or not report['FixtureCleanupComplete'] or len(report['Passed'])!=26:raise RuntimeError('Native suite receipt incomplete.')
        if not identity['providerKeyRoundTrip'] or identity['remainingNativeDataNodes']!=0 or identity['retainedSchemaMarkers']!=1 or not identity['falseCodeGenerationAdmissionRemoved']:raise RuntimeError('Native identity/cleanup receipt incomplete.')
    nodes=query('MATCH (n) RETURN count(n) AS count')
    edges=query('MATCH ()-[r]->() RETURN count(r) AS count')
    markers=query("MATCH (g) WHERE labels(g)=['CosmicMigrationRecordGate'] AND g.HolonId='cosmic-migration-record-gate-schema-v1' AND g.Format=1 AND size(keys(g))=2 RETURN count(g) AS count")
    if nodes!=1 or markers!=1 or edges!=0:raise RuntimeError('Independent native data/coordination state is invalid.')
    (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'image':IMAGE,'nativeDataNodes':0,'nativeTotalNodes':nodes,'retainedRequiredSchemaMarkers':markers,'nativeRelationships':edges,'done':52,'total':52,'providerKeyModes':2,'hosted':False,'canonicalProviderIdentity':'Neo4jOASIS','independentHttpClient':True},indent=2))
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
    inspected=cmd(['docker','inspect','--format','{{index .Config.Labels "oasis.aura.owner"}}',owner])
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
        print('AURA_NATIVE_RUNNER_FAILURE:'+json.dumps({'phase':PHASE,'type':type(error).__name__}),file=sys.stderr);sys.exit(1)
