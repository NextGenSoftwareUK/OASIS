#!/usr/bin/env python3
"""Exact source/build receipt only. Never starts a provider, test, app or database."""
import hashlib,json,os,re,subprocess,xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
CORE=ROOT/'OASIS Architecture/NextGenSoftware.OASIS.API.Core'
def git(*args,cwd=ROOT):return subprocess.check_output(['git',*args],cwd=cwd,text=True).strip()
if __import__('sys').argv[1:]==['--build']:
    subprocess.run(['dotnet','build','ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI','-m:2','-nr:false','-p:UseSharedCompilation=false'],cwd=ROOT,check=True)
elif __import__('sys').argv[1:]:
    raise SystemExit('Only --build is supported.')
source=git('rev-parse','HEAD');core=git('rev-parse','HEAD',cwd=CORE)
assert source==os.environ['GITHUB_SHA']
manifest=(ROOT/'Docker/oasis-dependency-versions.env').read_text()
assert 'OASIS_API_CORE_COMMIT='+core in manifest and git('rev-parse','HEAD:OASIS Architecture/NextGenSoftware.OASIS.API.Core')==core
providers=[ROOT/'Providers/Storage'/('NextGenSoftware.OASIS.API.Providers.'+name) for name in ['MongoOASIS','SQLLiteDBOASIS','Neo4jOASIS']]
capability_providers=set()
registration_providers=set()
for provider in providers:
    for file in provider.rglob('*.cs'):
        if any(part in ('bin','obj') for part in file.relative_to(provider).parts):continue
        text=file.read_text(encoding='utf-8-sig')
        if '.WithConcreteTypePartitions(' in text:
            allowed = {providers[0]/'MongoCqlContract.cs': 'MongoDBOASIS', providers[1]/'SqliteCqlContract.cs': 'SQLLiteDBOASIS', providers[2]/'NeoCqlContract.cs': 'Neo4jOASIS'}
            assert file in allowed
            capability_providers.add(allowed[file])
        if re.search(r'class\s+(?:MongoDBOASIS|SQLLiteDBOASIS|Neo4jOASIS)\s*[^;{]*\bICosmicConcreteTypeStorageProvider\b',text):
            allowed = {providers[0]/'MongoDBOASIS.ConcreteTypes.cs': 'MongoDBOASIS', providers[1]/'SQLLiteDBOASIS.ConcreteTypes.cs': 'SQLLiteDBOASIS', providers[2]/'Neo4jOASIS.ConcreteTypes.cs': 'Neo4jOASIS'}
            assert file in allowed
            registration_providers.add(allowed[file])
projects=[ROOT/'ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI',CORE,*providers,
    ROOT/'Providers/Shared/NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage']
assemblies={}
for directory in projects:
    project=next(directory.glob('*.csproj'));config=ET.parse(project)
    name=config.findtext('.//AssemblyName') or project.stem
    candidates=list((directory/'bin/Debug').glob('net*/'+name+'.dll'))
    assert len(candidates)==1,(name,[str(p) for p in candidates])
    assembly=candidates[0];assemblies[str(assembly.relative_to(ROOT))]=hashlib.sha256(assembly.read_bytes()).hexdigest()
receipt={'source':source,'core':core,'actualWeb4Compiled':True,'actualProviderAndSharedAssembliesCompiled':True,
    'assemblySha256':assemblies,'nativeQualified':False,'nativeProvidersDone':0,'nativeProvidersTotal':3,
    'managedTestsRun':0,'nativeTestsRun':0,'databaseProcessesStarted':0,'sharedDatabaseCalls':0,
    'providerCapabilityEnrolled':bool(capability_providers),'providerRegistrationSpiEnrolled':bool(registration_providers),
    'capabilityProviders':sorted(capability_providers),'registrationProviders':sorted(registration_providers),'deployed':False}
out=ROOT/'TestResults/SetContract/source-compile.json';out.parent.mkdir(parents=True,exist_ok=True)
out.write_text(json.dumps(receipt,indent=2)+'\n',encoding='utf-8')
