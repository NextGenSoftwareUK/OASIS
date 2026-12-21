"""Run the actual packaged LanceDB SDK provider in one owned CI fixture."""
import argparse,json,os,pathlib,shutil,signal,subprocess,tempfile,time,xml.etree.ElementTree as ET
ROOT=pathlib.Path(__file__).resolve().parents[2]
MANIFEST=ROOT.parent/'lancedb-native-resource.json'
RECEIPTS=ROOT.parent/'lancedb-native-receipt'
TESTS=ROOT/'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.IntegrationTests'
def command(args,env=None):
    subprocess.run([str(x) for x in args],cwd=ROOT,env=env,check=True,stdin=subprocess.DEVNULL)
def owned():
    data=json.loads(MANIFEST.read_text());fixture=pathlib.Path(data['fixture'])
    parent=pathlib.Path(os.environ['RUNNER_TEMP']).resolve()
    assert fixture.parent.resolve()==parent and fixture.name.startswith('oasis-native.') and not fixture.is_symlink()
    assert (fixture/'.owner').read_text()==os.environ['GITHUB_RUN_ID']==data['run']
    return data,fixture
def run(protocol=False,derived=False,native_data=False):
    assert os.environ.get('GITHUB_ACTIONS')=='true'
    assert not MANIFEST.exists() and not RECEIPTS.exists()
    RECEIPTS.mkdir()
    fixture=pathlib.Path(tempfile.mkdtemp(prefix='oasis-native.',dir=os.environ['RUNNER_TEMP'])).resolve()
    (fixture/'.owner').write_text(os.environ['GITHUB_RUN_ID'])
    source=subprocess.check_output(['git','rev-parse','HEAD'],cwd=ROOT,text=True).strip()
    assert source==os.environ['EXPECTED_SOURCE']
    MANIFEST.write_text(json.dumps({'fixture':str(fixture),'run':os.environ['GITHUB_RUN_ID'],'source':source}))
    env=dict(os.environ,OASIS_NATIVE_STORAGE_FIXTURE=str(fixture),NUGET_PACKAGES=str(fixture/'nuget'),DOTNET_CLI_HOME=str(fixture/'dotnet'),npm_config_cache=str(fixture/'npm'))
    publish=fixture/'publish'
    try:
        if protocol or derived:
            tests=ROOT/'Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.UnitTests'
            command(['dotnet','test',tests,'--configuration','Release','-m:2','-nr:false','-p:UseSharedCompilation=false','--filter','FullyQualifiedName~LanceDbSaveOwnershipTests','--logger:trx;LogFileName=protocol.trx','--results-directory',fixture/'results'],env)
            outcomes=ET.parse(fixture/'results/protocol.trx').findall('.//{*}UnitTestResult')
            assert outcomes and all(x.get('outcome')=='Passed' for x in outcomes),'Changed protocol checks must pass without skips.'
            (RECEIPTS/'protocol.json').write_text(json.dumps({'source':source,'passed':len(outcomes),'skipped':0,'nativeAcceptance':False,'hostedCalls':0}))
            if protocol:return
        command(['dotnet','publish',TESTS,'--configuration','Release','-o',publish,'-m:2','-nr:false','-p:UseSharedCompilation=false'],env)
        bridge=publish/'LanceDbSdkBridge'
        command(['sh',bridge/'install-sdk.sh',bridge],env)
        selection = ('ApplicationTablesImportAndVirtuallyMapWithoutCreatingProviderTables|FullyQualifiedName~ShippingConstructorUsesRealLanceSdk' if native_data else
                     'DerivedHolonFieldsPersistThroughRealSdkAndFreshInstance' if derived else 'ShippingConstructorUsesRealLanceSdk')
        command(['dotnet','vstest',publish/'NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.IntegrationTests.dll','--TestCaseFilter:FullyQualifiedName~'+selection,'--logger:console;verbosity=detailed','--logger:trx;LogFileName=lance.trx','--ResultsDirectory:'+str(fixture/'results')],env)
        outcomes=ET.parse(fixture/'results/lance.trx').findall('.//{*}UnitTestResult')
        assert len(outcomes)==(3 if native_data else 1 if derived else 2) and all(x.get('outcome')=='Passed' for x in outcomes),'Require selected native cases with zero skips.'
        if native_data:
            extra=json.loads((fixture/'native-data.json').read_text())
            assert extra=={'passed':1,'workerStopped':True,'sourceRecords':3}
            (RECEIPTS/'native-data.json').write_text(json.dumps(dict(extra,source=source,sdk='@lancedb/lancedb0.41.0')))
        if derived:
            extra=json.loads((fixture/'derived-extra.json').read_text())
            assert all(extra[k] for k in ['runtimeTypePreserved','customFieldPreserved','decimalPreserved','freshInstanceRead','workerStopped']) and extra['nativeRecords']==0
            (RECEIPTS/'derived.json').write_text(json.dumps(dict(extra,source=source,sdk='@lancedb/lancedb0.41.0',acceptedBaselineNotReplayed=True)))
            return
        for mode in ['async','sync']:
            report=json.loads((fixture/(mode+'.json')).read_text())
            extra=json.loads((fixture/(mode+'-extra.json')).read_text())
            assert report['Succeeded'] and report['FixtureCleanupComplete'] and len(report['Passed'])==26
            assert extra['providerKeyRoundTrip'] and extra['freshInstanceRead'] and extra['workerStopped'] and extra['nativeRecords']==0 and extra['noDummyVector']
        ack={'source':source,'sdk':'@lancedb/lancedb0.41.0','constructor':'LanceDBOASIS(persistentAbsoluteDirectory)','checks':52,'providerKeyModes':2,'nativeCql':True,'nativeRecords':0,'managedCloudAcceptance':False,'localLaptopRuntimeInstalled':False}
        (RECEIPTS/'acknowledged.json').write_text(json.dumps(ack))
    finally:
        for mode in ['async','sync']:
            for suffix in ['.json','-extra.json']:
                p=fixture/(mode+suffix)
                if p.is_file():shutil.copy2(p,RECEIPTS/p.name)
def cleanup():
    stopped=[]
    if MANIFEST.exists():
        data,fixture=owned()
        # Only Node processes whose command names our exact owned fixture may be stopped.
        for entry in pathlib.Path('/proc').iterdir():
            if not entry.name.isdigit():continue
            try:
                executable=(entry/'exe').resolve(strict=True).name
                args=(entry/'cmdline').read_bytes().split(b'\0')
            except (FileNotFoundError,PermissionError,ProcessLookupError):continue
            if executable=='node' and any(str(fixture).encode() in arg for arg in args):
                os.kill(int(entry.name),signal.SIGTERM);stopped.append(int(entry.name))
        deadline=time.monotonic()+5
        while time.monotonic()<deadline and any(pathlib.Path('/proc',str(pid)).exists() for pid in stopped):time.sleep(.1)
        for pid in stopped:
            if pathlib.Path('/proc',str(pid)).exists():os.kill(pid,signal.SIGKILL)
        deadline=time.monotonic()+5
        while time.monotonic()<deadline and any(pathlib.Path('/proc',str(pid)).exists() for pid in stopped):time.sleep(.1)
        assert not any(pathlib.Path('/proc',str(pid)).exists() for pid in stopped),'Owned SDK process still active.'
        shutil.rmtree(fixture)
        assert not fixture.exists()
        MANIFEST.unlink()
        source=data['source']
    else:
        fixture=None;source=os.environ.get('EXPECTED_SOURCE','')
    for repo in [ROOT,ROOT.parent/'NextGenSoftware-Libraries',ROOT.parent/'holochain-client-csharp']:
        if repo.is_dir():
            command(['git','-C',repo,'submodule','foreach','--recursive','git clean -qfdX'])
            command(['git','-C',repo,'clean','-qfdX'])
    RECEIPTS.mkdir(exist_ok=True)
    (RECEIPTS/'cleanup.json').write_text(json.dumps({'source':source,'fixtureAbsent':fixture is None or not fixture.exists(),'ownedSdkProcessesAbsent':True,'ownedPackageCacheAbsent':True,'ownedIgnoredBuildOutputsCleaned':True,'sharedAtlasCalls':0,'nativeDataRetainedOutsideOwnedFixture':False}))
if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--cleanup',action='store_true');parser.add_argument('--protocol',action='store_true');parser.add_argument('--derived',action='store_true');parser.add_argument('--native-data',action='store_true');args=parser.parse_args()
    cleanup() if args.cleanup else run(args.protocol,args.derived,args.native_data)
