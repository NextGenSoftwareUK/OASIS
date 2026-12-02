"""One official Milvus container on an owned GitHub runner; secrets stay in process memory."""
import argparse,json,os,platform,re,shutil,subprocess,sys,time,secrets,base64,urllib.request,urllib.error
from pathlib import Path
IMAGE='docker.io/milvusdb/milvus@sha256:e6066d0afc4eeab69b7c9269e49be2b9ae54c740a21c05f230c4e5743c646ee3'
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
    owned=temp/('oasis-zilliz-'+run+'-'+attempt)
    workspace=Path(os.environ['GITHUB_WORKSPACE']).resolve(strict=True)
    if ROOT.parent!=workspace:raise ValueError('Expected isolated CI checkout.')
    output=workspace/'zilliz-native-receipt'
    return owned,output,'oasis_zilliz_'+run+'_'+attempt

def run():
    global PHASE
    owned,output,owner=scope()
    if owned.exists() or owned.is_symlink() or output.exists():raise ValueError('Owned fixture and report paths must be new.')
    owned.mkdir();state={'owner':owner,'imageOwned':False};(owned/'owner.json').write_text(json.dumps(state))
    PHASE='image'
    existed=cmd(['docker','image','inspect',IMAGE]).returncode==0
    check(['docker','pull',IMAGE],timeout=180)
    state['imageOwned']=not existed;(owned/'owner.json').write_text(json.dumps(state))
    token='root:Milvus'
    configuration='''etcd:
  use: { embed: true }
  data: { dir: /var/lib/milvus/etcd }
  endpoints: 127.0.0.1:2379
common:
  storageType: local
  security: { authorizationEnabled: true }
mq: { type: rocksmq }
rocksmq: { path: /var/lib/milvus/rdb_data }
localStorage: { path: /var/lib/milvus/data }
proxy:
  port: 19532
  http: { port: 19530, enabled: true }
rootCoord: { dmlChannelNum: 4 }
'''
    (owned/'user.yaml').write_text(configuration)
    (owned/'etcd.yaml').write_text('listen-client-urls: http://127.0.0.1:2379\nadvertise-client-urls: http://127.0.0.1:2379\nquota-backend-bytes: 134217728\n')
    check(['docker','create','--name',owner,'--label','oasis.zilliz.owner='+owner,'--cpus','2','--memory','4g','-p','127.0.0.1::19530','-e','ETCD_USE_EMBED=true','-e','ETCD_DATA_DIR=/var/lib/milvus/etcd','-e','ETCD_CONFIG_PATH=/etc/oasis-etcd.yaml','-e','COMMON_STORAGETYPE=local','-e','COMMON_SECURITY_AUTHORIZATIONENABLED=true','-e','DEPLOY_MODE=STANDALONE','-e','GOMAXPROCS=2','-e','OMP_NUM_THREADS=2','-v',str(owned/'user.yaml')+':/milvus/configs/user.yaml:ro','-v',str(owned/'etcd.yaml')+':/etc/oasis-etcd.yaml:ro',IMAGE,'milvus','run','standalone'])
    check(['docker','start',owner])
    port=check(['docker','inspect','--format','{{(index (index .NetworkSettings.Ports "19530/tcp") 0).HostPort}}',owner])
    if not re.fullmatch('[0-9]+',port):raise ValueError('Invalid owned port.')
    endpoint='http://127.0.0.1:'+port+'/'
    def native(operation,payload,timeout=10):
        request=urllib.request.Request(endpoint+'v2/vectordb/'+operation,data=json.dumps(payload).encode(),headers={'Authorization':'Bearer '+token,'Content-Type':'application/json'})
        with urllib.request.urlopen(request,timeout=timeout) as response:body=json.load(response)
        if body.get('code')!=0:raise RuntimeError('Native Milvus operation rejected: '+operation)
        return body['data']
    PHASE='readiness'
    ready=False
    for attempt in range(60):
        try:
            ready=native('collections/list',{},2)==[]
            if ready:break
        except urllib.error.HTTPError as error:
            if error.code not in (503,404):raise RuntimeError('Owned readiness HTTP '+str(error.code)) from None
        except (urllib.error.URLError,TimeoutError,ConnectionResetError,ConnectionAbortedError):pass
        time.sleep(2)
    if not ready:raise RuntimeError('Owned Milvus readiness deadline.')
    PHASE='provision'
    for collection in ('oasis_avatars','oasis_avatar_details','oasis_holons'):
        fields=[{'fieldName':name,'dataType':'VarChar','elementTypeParams':{'max_length':str(bound)},**({'isPrimary':True} if name=='id' else {})} for name,bound in [('id',64),('doc',65535),('username',512),('email',512),('parent_holon_id',64)]]
        fields.append({'fieldName':'vector','dataType':'FloatVector','elementTypeParams':{'dim':'2'}})
        native('collections/create',{'collectionName':collection,'params':{'consistencyLevel':'Strong'},'schema':{'autoId':False,'enableDynamicField':False,'fields':fields},'indexParams':[{'fieldName':'vector','indexName':'vector_idx','metricType':'L2','params':{'index_type':'FLAT'}}]})
        loaded=False
        for attempt in range(30):
            if native('collections/describe',{'collectionName':collection})['load']=='LoadStateLoaded':loaded=True;break
            time.sleep(1)
        if not loaded:raise RuntimeError('Owned collection loading deadline.')
    env=dict(os.environ,OASIS_ZILLIZ_CI_FIXTURE=str(owned),OASIS_ZILLIZ_NATIVE_ENDPOINT=endpoint,OASIS_ZILLIZ_CI_TOKEN=token,
        DOTNET_CLI_HOME=str(owned/'dotnet-home'),NUGET_PACKAGES=str(owned/'nuget'),NUGET_HTTP_CACHE_PATH=str(owned/'nuget-http'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    project=ROOT/'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.ZillizOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.ZillizOASIS.IntegrationTests.csproj'
    PHASE='native-tests'
    result=cmd(['dotnet','test',str(project),'--logger','console;verbosity=detailed','-c','Release','--filter','FullyQualifiedName~ZillizNativeStorageConformanceTests','-m:2','-nr:false','-p:UseSharedCompilation=false','--results-directory',str(owned/'test-results'),'--logger','console;verbosity=normal'],env=env,timeout=600)
    for line in (result.stdout+'\n'+result.stderr).splitlines():
        if re.search(r'ZILLIZ_NATIVE_OUTCOME:|HYPERDRIVE_|ZILLIZ_NATIVE_GRAPH:|error [A-Z]+[0-9]+|Test Run |Total tests:|Passed:|Failed:|Skipped:',line) and not re.search(r'password|credential|authorization|refresh.?token',line,re.I):
            print(line.replace(token,'[REDACTED]')[:1200],flush=True)
    if result.returncode:return result.returncode
    PHASE='native-receipts'
    for mode in ('async','sync'):
        report=json.loads((owned/('oasis_storage_'+mode+'.json')).read_text())
        identity=json.loads((owned/('identity-'+mode+'.json')).read_text())
        if report['Mode']!='native' or not report['Succeeded'] or not report['FixtureCleanupComplete'] or len(report['Passed'])!=26:raise RuntimeError('Native suite receipt incomplete.')
        if not identity['providerKeyRoundTrip'] or not identity['innerMilvusKeyAbsent'] or identity['remainingNativeRows']!=0:raise RuntimeError('Native identity/cleanup receipt incomplete.')
    remaining={collection:len(native('entities/query',{'collectionName':collection,'filter':'id != ""','outputFields':['id'],'consistencyLevel':'Strong','limit':1})) for collection in ('oasis_avatars','oasis_avatar_details','oasis_holons')}
    if any(remaining.values()):raise RuntimeError('Independent native collections are not empty.')
    (owned/'independent.json').write_text(json.dumps({'source':check(['git','-C',str(ROOT),'rev-parse','HEAD']),'image':IMAGE,'nativeRows':remaining,'done':52,'total':52,'providerKeyModes':2,'hosted':False,'providerIdentity':'ZillizOASIS','independentHttpClient':True,'scope':'Real Milvus REST v2 adapter; managed Zilliz Cloud not certified.'},indent=2))
    return 0

def cleanup():
    owned,output,owner=scope()
    if not owned.exists():return
    if owned.is_symlink() or owned.resolve().parent!=Path(os.environ['RUNNER_TEMP']).resolve():raise ValueError('Unsafe fixture path.')
    state=json.loads((owned/'owner.json').read_text())
    if state.get('owner')!=owner:raise ValueError('Wrong fixture owner.')
    output.mkdir(parents=True,exist_ok=True)
    for name in ('oasis_storage_async.json','oasis_storage_sync.json','identity-async.json','identity-sync.json','independent.json'):
        p=owned/name
        if p.exists():
            if p.is_symlink() or p.stat().st_size>65536:raise ValueError('Unexpected report.')
            json.loads(p.read_text());shutil.copyfile(p,output/name)
    inspected=cmd(['docker','inspect','--format','{{index .Config.Labels "oasis.zilliz.owner"}}',owner])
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
        print('ZILLIZ_NATIVE_RUNNER_FAILURE:'+json.dumps({'phase':PHASE,'type':type(error).__name__}),file=sys.stderr);sys.exit(1)
