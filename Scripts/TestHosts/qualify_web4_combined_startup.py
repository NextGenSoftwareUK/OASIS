"""Cloud-only combined WEB4/OpenVINO startup with fresh isolated accounting data."""
import argparse, bz2, ipaddress, json, os, re, secrets, subprocess, tempfile, time, uuid
from pathlib import Path
from contextlib import ExitStack
from owned_web5_startup import OwnedApiBridge, OwnedWeb5Process, run_owned_browser
from owned_docker_resources import missing_resource


def configuration(root, mongo, marker, profile='full'):
    if profile not in ('full', 'tron-api', 'maplibre', 'cql-api'):
        raise ValueError('Explicit known startup profile required.')
    dna = json.loads((root / 'OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json').read_text(encoding='utf-8-sig'))
    oasis = dna['OASIS']; storage = oasis['StorageProviders']
    oasis['HyperDriveMode'] = 'OASISHyperDrive2'
    for key in list(storage):
        if key.startswith('Auto') and isinstance(storage[key], bool): storage[key] = False
        if key.startswith('Auto') and isinstance(storage[key], str): storage[key] = 'MongoDBOASIS'
    storage['OASISProviderBootType'] = 'Warm'
    storage['MongoDBOASIS'] = {'ConnectionString': mongo, 'DBName': marker + '_avatars'}
    hd = oasis['OASISHyperDriveConfig']
    for key in ['OfflineSyncEnabled','EnableHostedSync','EnableSyncHistoryCompaction','AutoFailoverEnabled','AutoReplicationEnabled','AutoLoadBalancingEnabled']: hd[key] = False
    for key in ['EnabledProviders','AutoFailoverProviders','AutoReplicationProviders','LoadBalancingProviders']: hd[key] = ['MongoDBOASIS']
    hd['ProviderConfigs'] = {}
    oasis['ONET']['EnableHyperDriveSyncHost'] = False
    oasis['ONET']['EnableMDNS'] = False
    oasis['ONET']['AutoRegisterOnBootstrap'] = False
    oasis['ONET']['BootstrapServers'] = []
    oasis['Security']['SecretKey'] = secrets.token_hex(64)
    oasis['Security']['RequireApiKey'] = False
    oasis['OfflineSessionGrants']['Enabled'] = False
    oasis['Sandbox']['Enabled'] = True
    oasis['Logging']['LogToFile'] = False
    oasis['Email']['DisableAllEmails'] = True
    policy = {'requiresProviderMeasurement':True,'meterCategory':'cql.package-startup','reservedUnits':1,'fixedCostUsd':0,
              'estimatedCostUsd':0,'maximumNativeFeeCostUsd':0,'maximumProviderAttempts':1,
              'pricingCatalogueVersion':'package-startup-v1'}
    query_only = ['IntelOpenVINOOASIS'] if profile == 'full' else []
    admission = {'nativeProviders':[], 'ordinaryProviders':['MongoDBOASIS'],
        'queryOnlyProviders':query_only, 'storageTariffs':[],
        'queryTariffs':[{'provider':p,'costUsd':0,'catalogueVersion':'package-startup-v1'} for p in ['MongoDBOASIS'] + query_only],
        'routes':[{'method':'POST','path':'/api/data/query-cql','policy':policy}]}
    env = {'OASIS_DNA_JSON':json.dumps(dna,separators=(',',':')),
        'PREPARED_STORAGE_ADMISSION_JSON':json.dumps(admission,separators=(',',':')),
        'SUBSCRIPTION_USAGE_ENABLED':'true','SUBSCRIPTION_MONGODB_CONNECTION_STRING':mongo,
        'SUBSCRIPTION_MONGODB_DATABASE':marker+'_accounting',
        'SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING':mongo,'SUBSCRIPTION_OUTBOX_DATABASE':marker+'_outbox',
        'SUBSCRIPTION_LEDGER_INITIAL_STATE':'empty-new-installation',
        'PORT':'8080','ASPNETCORE_URLS':'http://+:8080'}
    if profile == 'full':
        env.update(OASIS_SANDBOX_OPENVINO='true', CQL_OPENVINO_MODEL_QUERY_SOURCE_OWNER='a5808c3e-7031-47e7-92de-48a659568f1b')
    else:
        env['OASIS_SANDBOX_OPENVINO'] = 'false'
    return env




def image_health_ready(state):
    test = state.get('Config', {}).get('Healthcheck', {}).get('Test', [])
    if not test or test[0] not in ('CMD', 'CMD-SHELL'):
        raise RuntimeError('Full image must declare an executable Docker healthcheck.')
    observed = state['State']
    if not observed['Running']:
        raise RuntimeError('Full image exited before Docker health readiness.')
    health = observed.get('Health', {})
    status = health.get('Status')
    if status == 'starting':
        return False
    if status != 'healthy' or not health.get('Log') or health['Log'][-1]['ExitCode'] != 0:
        raise RuntimeError('Full image Docker healthcheck failed or has no successful execution.')
    return True



def owned_solana_wallet(processes, gateway, nft_metadata=False):
    """Start the pinned Agave validator on this CI job's private Docker gateway."""
    import hashlib
    from urllib.request import ProxyHandler, Request, build_opener

    if not ipaddress.ip_address(gateway).is_private:
        raise ValueError('Solana wallet fixture requires a private network.')
    owner = Path(processes.enter_context(tempfile.TemporaryDirectory(prefix='oportal-agave-')))
    package = owner / 'agave.tar.bz2'
    url = ('https://github.com/anza-xyz/agave/releases/download/v4.3.0/'
           'solana-release-x86_64-unknown-linux-gnu.tar.bz2')
    subprocess.run(['curl', '--fail', '--silent', '--show-error', '--location',
                    '--max-time', '120', url, '--output', str(package)], check=True, timeout=130)
    with package.open('rb') as stream:
        assert hashlib.file_digest(stream, 'sha256').hexdigest() == 'c97289a8abb1d0efb497d8b5cb285baabd9b7f8ea6647f5d145c5dc8ff3611e8'
    subprocess.run(['tar', '-xjf', str(package), '-C', str(owner)], check=True, timeout=120)
    package.unlink()
    binary = owner / 'solana-release/bin/solana-test-validator'
    version = subprocess.check_output([binary, '--version'], text=True, timeout=15)
    assert 'solana-test-validator 4.3.0 (src:825efd18;' in version
    log = processes.enter_context((owner / 'validator.log').open('wb'))
    program = ['--url','https://api.mainnet-beta.solana.com','--clone-upgradeable-program',
               'metaqbxxUerdq28cj1RbAWkYQm3ybzjb6a8bt518x1s'] if nft_metadata else []
    validator = subprocess.Popen([binary, *program, '--ledger', str(owner / 'ledger'), '--bind-address', gateway,
        '--rpc-port', '18899', '--faucet-port', '18900',
        '--dynamic-port-range', '18901-18927', '--rpc-pubsub-worker-threads', '1',
        '--rpc-pubsub-notification-threads', '1', '--quiet'], stdout=log, stderr=subprocess.STDOUT, cwd=owner)

    def stop():
        if validator.poll() is None:
            validator.terminate()
            try:
                validator.wait(timeout=15)
            except subprocess.TimeoutExpired:
                validator.kill()
                validator.wait(timeout=5)
    processes.callback(stop)

    endpoint = 'http://' + gateway + ':18899'
    query = b'{"jsonrpc":"2.0","id":1,"method":"getSlot","params":[{"commitment":"finalized"}]}'
    request = Request(endpoint, query, {'Content-Type': 'application/json'})
    client = build_opener(ProxyHandler({}))
    deadline = time.monotonic() + 100
    while time.monotonic() < deadline and validator.poll() is None:
        try:
            with client.open(request, timeout=2) as response:
                slot = json.load(response).get('result')
            if isinstance(slot, int) and slot > 0:
                return endpoint, validator, owner
        except OSError:
            pass
        time.sleep(1)
    code = validator.poll()
    message = (owner / 'validator.log').read_text(errors='replace').lower()
    reason = next((hint for hint in ('unexpected argument', 'address already in use', 'unable to bind',
        'failed to start faucet', 'insufficient disk space', 'permission denied') if hint in message), 'no bounded startup reason')
    raise RuntimeError(f'Owned Agave validator did not reach a finalized slot ({code}; {reason}).');


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--digest',required=True);p.add_argument('--profile',choices=['full','tron-api','maplibre','cql-api'],default='full');o=p.parse_args()
    assert os.environ.get('GITHUB_ACTIONS')=='true' and re.fullmatch('sha256:[a-f0-9]{64}',o.digest)
    root=Path(__file__).resolve().parents[2];out=root/'TestResults/Web4CombinedStartup';out.mkdir(parents=True,exist_ok=False)
    package=json.loads((root/'TestResults/Web4FullPackage/acknowledged.json').read_text())
    assert package['profile'] == o.profile, 'Package/startup profiles differ.'
    assert package['checks']['modelHashes'] is (o.profile == 'full'), 'Package/startup profiles differ.'
    if o.profile == 'tron-api':
        assert package['checks']['assemblies'] == 3 and package['checks']['tronReaderPackaged'] is True
    image='ghcr.io/nextgensoftwareuk/oasis-web4@'+o.digest;assert package['image']==image
    marker='oasis_startup_'+os.environ['GITHUB_RUN_ID']+'_'+os.environ['GITHUB_RUN_ATTEMPT']
    assert re.fullmatch('oasis_startup_[0-9]+_[0-9]+',marker)
    network=marker+'_net';mongo=marker+'_mongo';api=marker+'_api';peer=marker+'_onet_peer';created=[]
    processes=ExitStack();web5_process=None;catalogue_proxy=None;wallet_validator=None
    web5_app=os.environ.get('OASIS_STARTUP_WEB5_APP', '')
    popup_group=os.environ.get('OASIS_STARTUP_POPUP_GROUP', '') or 'none'
    places_graphql_billing = popup_group == 'map-places-graphql-billing'
    places_graphql = places_graphql_billing or popup_group == 'map-places-graphql'
    places_mcp = popup_group == 'map-places-mcp'
    # CI-only WEB6 image from source 9b652398927b0b49447c4cd610606c64255e82b3 (run 46273132328).
    web6_digest = 'sha256:6d411aaef213d6cea6e21c26f1a2c145977c5d5852ba4c97b3bc89f5d80d382d' if places_mcp or popup_group in ('ai-braid', 'ai-memory') else None
    if popup_group in ('admin-catalogue-editor', 'ai-chat-models', 'ai-chat-consent', 'ai-orchestrator', 'ai-grouped-orchestrator', 'ai-reasoning', 'ai-reasoning-dispatch'):
        # WEB6 Orchestrator API image from source 29d88273608a0f99491d43a4c19577c117f0ce58 (CI run 47489540642).
        web6_digest = 'sha256:8dbc6ec430cd1a344b67d9d541f24c848024b98a4d44f09f0fbda53ba4a5a431'
    places_older = popup_group == 'map-places-history-older'
    isolated_catalogue = places_graphql or places_mcp or places_older or popup_group == 'map-places-isolated'
    if isolated_catalogue:
        popup_group = 'map-places'
    if popup_group not in ('none', 'dashboard-web4', 'dashboard-web4-cards', 'portal-shared-mobile', 'nft-provider-controls', 'nft-sale-explorer', 'nft-place-controls', 'nft-transfer-native', 'nft-transfer-wallet-native', 'nft-mint-native', 'nft-mint-address-native', 'nft-mint-avatar-native', 'nft-mint-collection-native', 'nft-mint-external-native', 'nft-mint-onchain-admission', 'dashboard-network', 'dashboard-configuration', 'dashboard-map', 'dashboard-subscription', 'header-web4', 'sidebar-web4', 'sidebar-grouped-account', 'sidebar-network', 'sidebar-grouped-network', 'sidebar-legacy-platform', 'sidebar-grouped-platform', 'web4-direct-links', 'web4-avatar-alias', 'web4-direct-utilities', 'web4-search-onode-direct', 'web4-avatar-search-direct', 'web4-onode-direct', 'web4-onode-providers', 'web4-onode-lifecycle', 'holon-designer-direct', 'header-sign-out', 'header-grouped-sign-out', 'header-search', 'mfa-restart', 'remember-login', 'standalone-avatar', 'avatar-popup', 'avatar-portrait', 'settings-preferences', 'settings-account-actions', 'settings-account-tabs', 'developer-subscription-handoff', 'settings-sessions', 'settings-mfa', 'settings-mfa-retry', 'activity-populated', 'provider-activity-pages', 'karma-ledger', 'gifts', 'web5-celestial', 'web5-grouped-celestial', 'web5-games-renewal', 'signup', 'eggs-quests', 'eggs-grouped-quests', 'web5-competition', 'web5-grouped-competition', 'web5-competition-pages', 'eggs-populated', 'eggs-navigation', 'eggs-grouped-navigation', 'eggs-popup-controls', 'provider-health', 'wallet-dashboard', 'web5-records', 'web5-grouped-records', 'web5-search', 'web5-search-directory', 'web5-game-links', 'web5-grouped-game-links', 'web5-games-controls', 'web5-missions', 'web5-grouped-missions', 'web5-inventory', 'web5-grouped-inventory', 'wallet-create', 'wallet-controls', 'wallet-native-portfolio', 'wallet-native-transfer', 'wallet-native-history', 'wallet-native-assets', 'clan-leave', 'clan-membership', 'map-purpose', 'map-visit', 'map-visit-history-older', 'map-search', 'map-renderer', 'map-visibility', 'map-use-location', 'map-geonft-marker', 'map-geo', 'map-places', 'onet', 'onet-peer-controls', 'web5-diff', 'web5-errors', 'provider-migration', 'web5-depth', 'nft', 'data', 'data-crud', 'data-controls', 'data-offchain', 'data-edit', 'data-search', 'data-search-fields', 'data-export', 'data-children', 'app-owner-startup', 'app-owner-policy', 'checkout-journal', 'checkout-unavailable', 'subscription-orders', 'subscription-order-labels', 'subscription-usage-opt-out', 'subscription-personal-overage-drafts', 'subscription-personal-overage-retry', 'subscription-warning-preferences', 'subscription-app-switch', 'subscription-app-billing-retry', 'subscription-list-retry', 'subscription-statement-links', 'subscription-mcp', 'ai-braid', 'ai-memory', 'ai-chat-models', 'ai-chat-consent', 'ai-orchestrator', 'ai-grouped-orchestrator', 'ai-reasoning', 'ai-reasoning-dispatch', 'startup-timing', 'admin-renewal', 'admin-read-tabs', 'admin-list-pagination', 'admin-catalogue-editor', 'admin-usage-owner', 'admin-plan-grant', 'admin-app-account', 'security-history', 'files-write', 'map-route', 'map-route-controls', 'map-routes-page', 'messaging', 'messaging-read', 'notifications-list', 'messaging-notifications', 'messaging-realtime', 'chat', 'chat-directory', 'chat-renewal', 'chat-controls', 'directory-message', 'clan', 'portal-breadth', 'chat-hyperdrive', 'hyperdrive-refresh', 'hyperdrive-app-storage', 'data-messaging', 'nft-messaging-data', 'social-activity', 'social-graph-direct', 'social-graph-pages', 'account-recovery', 'inline-reset'):
        raise ValueError('Unknown owned popup group.')
    popup_breadth=os.environ.get('OASIS_STARTUP_POPUP_BREADTH') == 'true'
    if popup_breadth and popup_group != 'none':
        raise ValueError('Select one new popup journey, not both.')
    def docker(*args,check=True,timeout=60):
        r=subprocess.run(['docker',*args],capture_output=True,text=True,timeout=timeout)
        if check and r.returncode: raise RuntimeError('Owned startup operation failed: '+r.stderr[-1500:])
        return r
    def absent(kind,name):
        r=docker(kind,'inspect',name,check=False)
        if missing_resource(kind,name,r.returncode,r.stderr): return True
        if r.returncode != 0: raise RuntimeError('Cannot prove owned '+kind+' absence: '+r.stderr[-1000:])
        return False
    for kind,name in [('network',network),('container',mongo),('container',api)]: assert absent(kind,name)
    try:
        docker('network','create','--internal','--label','oasis.startup.owner='+marker,network);created.append(('network',network))
        if isolated_catalogue:
            overpass = marker + '_overpass'
            assert absent('container', overpass)
            extract_dir = Path(processes.enter_context(tempfile.TemporaryDirectory(
                prefix='oasis-overpass-', dir=os.environ['RUNNER_TEMP'])))
            fixture = Path(os.environ['RUNNER_TEMP'])/'oasis-liechtenstein-peak.osm'
            (extract_dir/'region.osm.bz2').write_bytes(bz2.compress(fixture.read_bytes()))
            fixture.unlink()
            docker('create','--name',overpass,'--label','oasis.startup.owner='+marker,
                '--network',network,'--network-alias','overpass','--memory','2g','--cpus','2','--health-interval','3s',
                '--health-cmd',"curl --fail --silent --max-time 5 --get --data-urlencode 'data=[out:json][timeout:4];node(26863444);out;' http://127.0.0.1/api/interpreter | jq -e '.elements[0].id == 26863444'",
                '--mount',f'type=bind,source={extract_dir},target=/input,readonly',
                '-e','OVERPASS_MODE=init','-e','OVERPASS_STOP_AFTER_INIT=false','-e','OVERPASS_USE_AREAS=false',
                '-e','OVERPASS_PLANET_URL=file:///input/region.osm.bz2',
                'wiktorn/overpass-api@sha256:ae79749727001d5e17d0789382e67f8c03a33b92a8b5598f191414ee58c0848e',timeout=180)
            created.append(('container',overpass))
            docker('start',overpass)
            deadline=time.monotonic()+90
            while True:
                if docker('inspect','--format','{{.State.Running}}',overpass).stdout.strip() != 'true':
                    raise RuntimeError('Owned Overpass exited before readiness.')
                socket = '/db/db/osm3s_osm_base'
                if docker('exec',overpass,'test','-S',socket,check=False).returncode == 0:
                    docker('exec',overpass,'chgrp','nginx','/db',socket)
                    docker('exec',overpass,'chmod','710','/db')
                    docker('exec',overpass,'chmod','660',socket)
                if docker('inspect','--format','{{.State.Health.Status}}',overpass).stdout.strip() == 'healthy':
                    break
                if time.monotonic()>deadline:
                    raise RuntimeError('Owned Overpass readiness deadline.')
                time.sleep(2)
        elif popup_group == 'map-places':
            from owned_overpass_proxy import OwnedOverpassProxy
            selected_network=json.loads(docker('network','inspect',network).stdout)[0]
            assert selected_network['Internal'] is True and selected_network['Labels']['oasis.startup.owner']==marker
            catalogue_proxy=processes.enter_context(OwnedOverpassProxy(selected_network['IPAM']['Config'][0]['Gateway']))
        docker('create','--name',mongo,'--label','oasis.startup.owner='+marker,'--network',network,
            '--network-alias','mongo','--memory','1g','mongo:8.0.15','--replSet','rs0','--bind_ip_all',timeout=180);created.append(('container',mongo));docker('start',mongo)
        deadline=time.monotonic()+60
        while True:
            r=docker('exec',mongo,'mongosh','--quiet','--eval','db.adminCommand({ping:1}).ok',check=False,timeout=10)
            if r.returncode==0: break
            if not re.search(r'ECONNREFUSED|connection refused',r.stdout+r.stderr,re.I):
                raise RuntimeError('Mongo ping failed outside the startup connection-refusal contract.')
            if time.monotonic()>deadline: raise RuntimeError('Owned Mongo readiness deadline.')
            time.sleep(1)
        docker('exec',mongo,'mongosh','--quiet','--eval','rs.initiate({_id:"rs0",members:[{_id:0,host:"mongo:27017"}]})')
        deadline=time.monotonic()+60
        while True:
            r=docker('exec',mongo,'mongosh','--quiet','--eval','if(!db.hello().isWritablePrimary)quit(2)',check=False,timeout=10)
            if r.returncode==0: break
            if r.returncode!=2: raise RuntimeError('Mongo primary check failed outside the not-yet-primary contract.')
            if time.monotonic()>deadline: raise RuntimeError('Owned primary readiness deadline.')
            time.sleep(1)
        with tempfile.TemporaryDirectory(prefix='oasis-startup-',dir=os.environ['RUNNER_TEMP']) as tmp:
            mongo_uri='mongodb://mongo:27017/?replicaSet=rs0'
            if web5_app:
                selected_mongo=json.loads(docker('inspect', mongo).stdout)[0]
                assert selected_mongo['Config']['Labels']['oasis.startup.owner']==marker
                selected_ip=selected_mongo['NetworkSettings']['Networks'][network]['IPAddress']
                assert ipaddress.ip_address(selected_ip).version==4 and ipaddress.ip_address(selected_ip).is_private
                mongo_uri='mongodb://'+selected_ip+':27017/?replicaSet=rs0&directConnection=true'
            fixture_env=configuration(root,mongo_uri,marker,o.profile)
            if popup_group in ('admin-usage-owner','admin-app-account'):
                fixture_env['OASIS_POOLED_APP_QUOTAS']='true'
            if places_older or popup_group in ('gifts','karma-ledger','chat-controls','map-routes-page','map-visit-history-older'):
                # The seeded browser groups combine dozens of native writes and reads from one runner IP.
                seeded_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                rate=seeded_dna['OASIS']['Security'].setdefault('RateLimiting',{})
                rate['RequestsPerWindow']=200
                fixture_env['OASIS_DNA_JSON']=json.dumps(seeded_dna,separators=(',', ':'))
            if popup_group in ('messaging','settings-mfa-retry','subscription-list-retry'):
                # Exercise the real Retry control after one native rejection on this disposable API.
                seeded_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                seeded_dna['OASIS']['Security']['RateLimiting']={
                    'Enabled':True,'RequestsPerWindow':48,'WindowSeconds':5,'WindowSegments':1,'QueueLimit':0,
                }
                fixture_env['OASIS_DNA_JSON']=json.dumps(seeded_dna,separators=(',', ':'))
            if popup_group in ('mfa-restart','settings-mfa','settings-mfa-retry'):
                mfa_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                mfa_dna['OASIS']['Security']['Mfa']={'Enabled':True}
                fixture_env['OASIS_DNA_JSON']=json.dumps(mfa_dna,separators=(',', ':'))
            if popup_breadth or popup_group != 'none':
                # This explicit new-image scenario needs collection authority under passive boot.
                admission=json.loads(fixture_env['PREPARED_STORAGE_ADMISSION_JSON'])
                admission['authoritativeProvider']='MongoDBOASIS'
                if popup_group == 'admin-usage-owner':
                    admission['routes'][0]['policy']['meterCategory']='api.request'
                if popup_group in ('web5-competition-pages', 'nft-provider-controls', 'nft-sale-explorer', 'nft-place-controls', 'nft-transfer-native', 'nft-transfer-wallet-native', 'nft-mint-native', 'nft-mint-address-native', 'nft-mint-avatar-native', 'nft-mint-collection-native', 'nft-mint-external-native', 'nft-mint-onchain-admission', 'gifts', 'data-crud', 'data-controls', 'data-offchain', 'data-edit', 'data-search', 'data-search-fields', 'data-export', 'data-children', 'ai-orchestrator', 'ai-grouped-orchestrator', 'files-write', 'map-route', 'map-route-controls', 'map-routes-page', 'web5-celestial', 'web5-grouped-celestial', 'web5-depth', 'web5-diff', 'web5-records', 'web5-grouped-records', 'web5-search', 'web5-search-directory', 'web5-game-links', 'web5-grouped-game-links', 'web5-games-controls', 'web5-missions', 'web5-grouped-missions', 'web5-inventory', 'web5-grouped-inventory', 'map-search', 'map-renderer', 'map-visibility', 'map-use-location', 'map-geonft-marker', 'map-geo', 'map-places'):
                    # Same free ordinary-operation tariff kinds as the admitted dev write profile.
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs']=[{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadHolon','SaveHolon','SaveHolons','LoadHolonByProviderKey','DeleteHolon','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                    write_policy=dict(admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=512)
                    admission['routes'] += [{'method':method,'path':path,'policy':dict(write_policy)}
                        for method,path in ((('POST','/api/data/save-holon'),('POST','/api/map/search'),('POST','/graphql'),('POST','/oasis.web4.MapService/SearchMapLocations')) if popup_group == 'map-search' else ((('POST','/api/data/save-holon'),('POST','/api/nft/place-geo-nft')) if popup_group in ('nft-place-controls','map-geonft-marker') else ((('POST','/api/data/save-holon'),) if popup_group in ('web5-competition-pages','nft-provider-controls','nft-sale-explorer','gifts','map-renderer','map-visibility','map-use-location','data-export','data-children','ai-orchestrator','ai-grouped-orchestrator') else ((('POST','/api/geoHotSpots'),('POST','/api/quests')) if popup_group == 'map-geo' else ((('POST','/api/places/observe'),) if popup_group == 'map-places' else
                            ((('POST','/api/map/routes'),) if popup_group in ('map-route','map-route-controls','map-routes-page') else
                            ((('POST','/api/files/upload-file'),) if popup_group == 'files-write' else
                             (('POST','/api/data/save-holon'),('DELETE','/api/data/delete-holon')))))))))]
                if popup_group == 'avatar-portrait':
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadAvatarDetail','SaveAvatarDetail')]
                    portrait_policy=dict(admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=16)
                    admission['routes'].append({'method':'POST','path':'/api/avatar/upload-avatar-portrait','policy':portrait_policy})
                if popup_group in ('nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'):
                    action='mint-nft' if popup_group in ('nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission') else 'send-nft'
                    admission['routes'].append({'method':'POST','path':'/api/nft/'+action,'policy':write_policy})
                    if popup_group == 'nft-mint-collection-native':
                        admission['routes'].append({'method':'POST','path':'/api/nft/mint-on-chain-collection-nft','policy':write_policy})
                    # Admit the authoritative avatar read used by the stored wallet.
                    if not any(item['provider']=='MongoDBOASIS' and item['operation']=='LoadAvatar' for item in admission['storageTariffs']):
                        admission['storageTariffs'].append({'provider':'MongoDBOASIS','operation':'LoadAvatar','costUsd':0,'catalogueVersion':catalogue})
                    if popup_group in ('nft-transfer-native','nft-mint-avatar-native'):
                        # Only the recipient lookup variant requires the explicit directory tariffs.
                        for operation in ('LoadAvatarByUsername','LoadAvatarByEmail'):
                            if not any(item['provider']=='MongoDBOASIS' and item['operation']==operation for item in admission['storageTariffs']):
                                admission['storageTariffs'].append({'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue})
                if popup_group in ('nft-provider-controls','nft-sale-explorer','nft-place-controls','map-geonft-marker','nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission') and not any(item['provider']=='MongoDBOASIS' and item['operation']=='LoadHolonsByMetaData' for item in admission['storageTariffs']):
                    admission['storageTariffs'].append({'provider':'MongoDBOASIS','operation':'LoadHolonsByMetaData','costUsd':0,'catalogueVersion':catalogue})
                if popup_group in ('standalone-avatar','avatar-popup'):
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs'].append({'provider':'MongoDBOASIS','operation':'ApplyAvatarProfile','costUsd':0,'catalogueVersion':catalogue})
                    profile_policy=dict(admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=16)
                    admission['routes'].append({'method':'PATCH','path':'/api/avatar/profile','policy':profile_policy})
                if popup_group in ('data-search', 'data-search-fields'):
                    admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('Search','LoadAllHolons','LoadHolonsForParent','LoadHolonsByMetaData','LoadHolonsByMetaDataPairs')]
                    admission['routes'].append({'method':'POST','path':'/api/search','policy':dict(write_policy)})
                    search_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                    search_dna['OASIS']['UseTestDataWhenLiveDataNotAvailable']=True
                    fixture_env['OASIS_DNA_JSON']=json.dumps(search_dna,separators=(',',':'))
                if popup_group in ('map-renderer','map-visibility','map-search','map-use-location'):
                    admission['storageTariffs'].append({'provider':'MongoDBOASIS','operation':'LoadAvatar','costUsd':0,'catalogueVersion':catalogue})
                if popup_group == 'map-search':
                    admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadAllHolons','LoadHolonsForParent','LoadHolonsForParentByProviderKey')]
                if popup_group == 'web5-depth':
                    admission['routes'].append({'method':'POST','path':'/api/oapps','policy':dict(write_policy)})
                if popup_group in ('activity-populated', 'provider-activity-pages', 'karma-ledger'):
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs']=[{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue} for operation in ('LoadAvatar','LoadHolon','SaveHolon','SaveHolons','LoadHolonByProviderKey','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                if popup_group in ('web5-celestial', 'web5-grouped-celestial'):
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)} for path in ('/api/celestialspaces','/api/celestialbodies')]
                if popup_group in ('web5-inventory', 'web5-grouped-inventory'):
                    admission['routes'].append({'method':'POST','path':'/api/inventoryitems','policy':dict(write_policy)})
                if popup_group in ('web5-missions', 'web5-grouped-missions'):
                    admission['routes'].append({'method':'POST','path':'/api/missions/create','policy':dict(write_policy)})
                if popup_group == 'web5-search':
                    admission['routes'].append({'method':'POST','path':'/api/zomes','policy':dict(write_policy)})
                if popup_group in ('web5-records', 'web5-grouped-records'):
                    import hashlib
                    value=hashlib.sha256((marker+'_records_oapp').encode()).hexdigest()[:32]
                    identity='-'.join((value[:8],value[8:12],value[12:16],value[16:20],value[20:]))
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)}
                        for path in ('/api/holons','/api/oapps','/api/oapps/'+identity+'/publish')]
                if popup_group == 'web5-diff':
                    import hashlib
                    digest=hashlib.sha256((marker+'_diff').encode()).hexdigest()[:32]
                    diff_id='-'.join((digest[:8],digest[8:12],digest[12:16],digest[16:20],digest[20:]))
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)}
                        for path in ('/api/holons','/api/holons/'+diff_id+'/publish')]
                if popup_group in ('map-visit','map-purpose','map-visit-history-older'):
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs']=[{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadAvatar','LoadHolon','LoadAllHolons','LoadHolonsForParent','LoadHolonsForParentByProviderKey','SaveHolon','SaveHolons','LoadHolonByProviderKey','DeleteHolon','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                    write_policy=dict(admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=512)
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)} for path in ('/api/data/save-holon','/api/map/visit/6bf56398-6aa1-4f22-b01b-42cf941b8d38')]
                    if popup_group == 'map-visit-history-older':
                        admission['routes'].append({'method':'POST','path':'/api/map/visit/af7763fe-829a-4cc3-b620-27dcd93f1227','policy':dict(write_policy)})
                if popup_group in ('web5-competition', 'web5-grouped-competition', 'web5-competition-pages'):
                    import hashlib
                    value=hashlib.sha256((marker+'_competition_tournament').encode()).hexdigest()[:32]
                    tournament_id='-'.join((value[:8],value[8:12],value[12:16],value[16:20],value[20:]))
                    catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                    admission['storageTariffs']=[{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadAvatar','LoadHolon','SaveHolon','SaveHolons','LoadHolonByProviderKey','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                    policy=dict(admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=512)
                    admission['routes'] += [{'method':method,'path':path,'policy':dict(policy)} for method,path in
                        (('POST','/api/eggs/discover'),('PUT','/api/competition/tournaments'),('POST','/api/competition/tournaments/'+tournament_id+'/join'))]
                fixture_env['PREPARED_STORAGE_ADMISSION_JSON']=json.dumps(admission,separators=(',', ':'))
            if web6_digest:
                fixture_env['SUBSCRIPTION_SERVICE_KEY_WEB6']=secrets.token_hex(32)
            if web5_app:
                fixture_env['SUBSCRIPTION_SERVICE_KEY_WEB5']=secrets.token_hex(32)
            if popup_group in ('app-owner-policy', 'security-history'):
                policy_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                policy_dna['OASIS']['VersionPurge']={'Enabled':False,'PurgeAfterDays':47}
                policy_dna['OASIS']['HolonSeal']={'Enabled':False}
                fixture_env['OASIS_DNA_JSON']=json.dumps(policy_dna,separators=(',',':'))
            if popup_group == 'eggs-populated':
                eggs_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                eggs_dna['OASIS']['UseTestDataWhenLiveDataNotAvailable']=True
                fixture_env['OASIS_DNA_JSON']=json.dumps(eggs_dna,separators=(',',':'))
            if popup_group == 'provider-migration':
                # Only this disposable fixture admits the two already-qualified real stores.
                migration_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                migration_storage=migration_dna['OASIS']['StorageProviders']
                for key in list(migration_storage):
                    if key.startswith('Auto') and isinstance(migration_storage[key],str):
                        migration_storage[key]='MongoDBOASIS,SQLLiteDBOASIS'
                migration_storage['SQLLiteDBOASIS']={'ConnectionString':'Data Source=/tmp/'+marker+'_migration.sqlite'}
                migration_hd=migration_dna['OASIS']['OASISHyperDriveConfig']
                for key in ['EnabledProviders','AutoFailoverProviders','AutoReplicationProviders','LoadBalancingProviders']:
                    migration_hd[key]=['MongoDBOASIS','SQLLiteDBOASIS']
                fixture_env['OASIS_DNA_JSON']=json.dumps(migration_dna,separators=(',',':'))
                migration_admission=json.loads(fixture_env['PREPARED_STORAGE_ADMISSION_JSON'])
                migration_admission['ordinaryProviders']=['MongoDBOASIS','SQLLiteDBOASIS']
                catalogue=migration_admission['routes'][0]['policy']['pricingCatalogueVersion']
                migration_admission['storageTariffs']=[{'provider':provider,'operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                    for provider in ('MongoDBOASIS','SQLLiteDBOASIS')
                    for operation in ('LoadHolon','SaveHolon','SaveHolons','LoadHolonByProviderKey','DeleteHolon','ReadConditionalHolonWriteOutcome','ReadHolonWritePreparation')]
                policy=dict(migration_admission['routes'][0]['policy'],meterCategory='api.request',maximumProviderAttempts=512)
                migration_admission['routes'] += [{'method':'POST','path':path,'policy':dict(policy)}
                    for path in ('/api/data/save-holon','/api/data/load-holon','/api/data/copy-holon')]
                fixture_env['PREPARED_STORAGE_ADMISSION_JSON']=json.dumps(migration_admission,separators=(',',':'))
            if isolated_catalogue:
                fixture_env.update(Worldscape__OverpassEndpoint='http://overpass/api/interpreter', GEOAPIFY_API_KEY='')
            if catalogue_proxy:
                fixture_env.update(HTTPS_PROXY=catalogue_proxy.url,https_proxy=catalogue_proxy.url,
                    HTTP_PROXY='',http_proxy='',NO_PROXY='localhost,127.0.0.1,::1,mongo,'+api,no_proxy='localhost,127.0.0.1,::1,mongo,'+api,
                    GEOAPIFY_API_KEY='')
            if popup_group == 'map-places':
                admission=json.loads(fixture_env['PREPARED_STORAGE_ADMISSION_JSON'])
                if places_graphql:
                    admission['routes'] += [{'method':'POST','path':path,'policy':dict(write_policy)} for path in
                        ('/graphql', *('/oasis.web4.PlacesService/'+rpc for rpc in ('Presence','Visits','Observe')))]
                catalogue=admission['routes'][0]['policy']['pricingCatalogueVersion']
                admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                    for operation in ('LoadAvatar','LoadAvatarDetail','SaveAvatarDetail')]
                fixture_env['PREPARED_STORAGE_ADMISSION_JSON']=json.dumps(admission,separators=(',',':'))
            if popup_group == 'map-search' or places_graphql:
                fixture_env['ASPNETCORE_Kestrel__Endpoints__MapProbeGrpc__Url']='http://0.0.0.0:5002'
                fixture_env['ASPNETCORE_Kestrel__Endpoints__MapProbeGrpc__Protocols']='Http2'
            if popup_group in ('wallet-create','wallet-dashboard','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets','nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'):
                if popup_group in ('wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets','nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'):
                    ipam=json.loads(docker('network','inspect',network).stdout)[0]['IPAM']['Config'][0]
                    wallet_validator=owned_solana_wallet(processes,ipam['Gateway'],nft_metadata=popup_group in ('nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'))
                # Ephemeral, unfunded Ed25519 node identity; no external chain/network operation.
                signer=marker+'_wallet_signer'
                docker('create','--name',signer,'--label','oasis.startup.owner='+marker,
                    '--network','none','--entrypoint','node',image,'-e',"const {generateKeyPairSync}=require('node:crypto');\nconst {privateKey,publicKey}=generateKeyPairSync('ed25519');\nconst secret=privateKey.export({format:'jwk'}),pub=publicKey.export({format:'jwk'});\nfunction base58(bytes){\n const alphabet='123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz';\n let n=BigInt('0x'+bytes.toString('hex')),out='';\n while(n){out=alphabet[Number(n%58n)]+out;n/=58n;}\n for(const b of bytes){if(b!==0)break;out='1'+out;}return out;\n}\nconst seed=Buffer.from(secret.d,'base64url'),key=Buffer.from(pub.x,'base64url');\nif(seed.length!==32||key.length!==32)throw Error('Unexpected Ed25519 key format');\nconsole.log(JSON.stringify({privateKey:base58(Buffer.concat([seed,key])),publicKey:base58(key)}));")
                created.append(('container',signer))
                generated=json.loads(docker('start','--attach',signer).stdout)
                assert set(generated)=={'privateKey','publicKey'}
                assert all(re.fullmatch(r'[1-9A-HJ-NP-Za-km-z]{32,88}',v) for v in generated.values())
                wallet_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                wallet_dna['OASIS']['StorageProviders']['SolanaOASIS']={
                    'ConnectionString':wallet_validator[0] if wallet_validator else 'http://127.0.0.1:1','PrivateKey':generated['privateKey'],'PublicKey':generated['publicKey']}
                if popup_group == 'wallet-dashboard':
                    wallet_dna['OASIS']['UseTestDataWhenLiveDataNotAvailable']=True
                encryption=wallet_dna['OASIS']['Security']['OASISProviderPrivateKeys']
                encryption['Rijndael256Key']=secrets.token_hex(16)
                fixture_env['OASIS_DNA_JSON']=json.dumps(wallet_dna,separators=(',',':'))
                if popup_group in ('nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'):
                    public_mint_payer=generated['publicKey']
                del generated,wallet_dna
            if popup_group == 'onet-peer-controls':
                onet_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                onet=onet_dna['OASIS']['ONET']
                onet.update(InstanceId=marker+'_primary', NodeId='', NodePublicKey='', NodePrivateKey='',
                            TcpPort=38470, AdvertisedAddress='', BootstrapServers=[])
                fixture_env['OASIS_DNA_JSON']=json.dumps(onet_dna,separators=(',',':'))
            envfile=Path(tmp)/'environment';envfile.write_text(''.join(k+'='+v+'\n' for k,v in fixture_env.items()));envfile.chmod(0o600)
            portal_root = os.environ.get('OASIS_STARTUP_PORTAL_ROOT', '')
            if popup_group in ('web4-onode-providers','web4-onode-lifecycle'):
                supervisor_app=Path(os.environ['OASIS_STARTUP_SUPERVISOR_APP']).resolve(strict=True)
                expected_app=Path(os.environ['RUNNER_TEMP']).resolve(strict=True)/'oportal-supervisor-owned'/'app'
                assert supervisor_app==expected_app and (supervisor_app/'NextGenSoftware.OASIS.ONODE.Service.dll').is_file()
                supervisor_state=Path(processes.enter_context(tempfile.TemporaryDirectory(
                    prefix='oportal-onode-state-',dir=os.environ['RUNNER_TEMP'])))
                supervisor_token=supervisor_state/'supervisor-token'
                supervisor_token.write_text(secrets.token_urlsafe(32));supervisor_token.chmod(0o600)
                supervisor_dna=supervisor_state/'OASISDNA.json'
                supervisor_dna.write_text(json.dumps({'OASIS':{'HyperDriveMode':'Legacy','StorageProviders':{
                    'MongoDBOASIS':{},'SQLLiteDBOASIS':{},'AutoFailOverProviders':'MongoDBOASIS',
                    'AutoFailOverEnabled':False,'AutoReplicationProviders':'MongoDBOASIS','AutoReplicationEnabled':False,
                    'AutoLoadBalanceProviders':'','AutoLoadBalanceEnabled':False}}}))
                supervisor_dna.chmod(0o600)
                supervisor_env=supervisor_state/'native-environment'
                supervisor_env.write_bytes(envfile.read_bytes());supervisor_env.chmod(0o600)
            docker('create','--name',api,'--label','oasis.startup.owner='+marker,'--network',network,
                '--memory','3g','--cpus','2','--env-file',str(envfile),image);created.append(('container',api));docker('start',api)
            if popup_group == 'onet-peer-controls':
                onet['InstanceId']=marker+'_peer'
                peer_env=dict(fixture_env,OASIS_DNA_JSON=json.dumps(onet_dna,separators=(',',':')))
                peer_file=Path(tmp)/'peer-environment'
                peer_file.write_text(''.join(k+'='+v+'\n' for k,v in peer_env.items()))
                peer_file.chmod(0o600)
                docker('create','--name',peer,'--label','oasis.startup.owner='+marker,'--network',network,
                    '--memory','3g','--cpus','2','--env-file',str(peer_file),image)
                created.append(('container',peer))
                docker('start',peer)
            if catalogue_proxy:
                selected_api=json.loads(docker('inspect',api).stdout)[0]
                assert selected_api['Config']['Labels']['oasis.startup.owner']==marker
                catalogue_proxy.admit(selected_api['NetworkSettings']['Networks'][network]['IPAddress'])
        probe = r"""
(async()=>{
let r;try{r=await fetch('http://127.0.0.1:8080/api/health',{signal:AbortSignal.timeout(3000)});}
catch(e){if(e.cause?.code==='ECONNREFUSED')process.exit(2);throw e;}
if(r.status===503)process.exit(2);
if(!r.ok)throw Error('API health HTTP '+r.status);
const b=await r.json();if(b.status!=='healthy'||b.service!=='OASIS API ONODE WebAPI')throw Error('API health identity differs');
console.log(JSON.stringify(b));
})().catch(e=>{console.error(e);process.exit(1)});
"""
        deadline=time.monotonic()+180
        while True:
            state=json.loads(docker('inspect',api).stdout)[0]
            if not state['State']['Running']: raise RuntimeError('Combined API process exited before readiness.')
            r=docker('exec',api,'node','-e',probe,check=False,timeout=8)
            if r.returncode==0: break
            if r.returncode!=2:
                (out/'failed-health-probe.json').write_text(json.dumps({'exitCode':r.returncode,'stdout':r.stdout[-2000:],'stderr':r.stderr[-2000:]}))
                raise RuntimeError('API health failed outside connection-refusal/503 readiness contract; exit '+str(r.returncode)+': '+r.stderr[-1500:])
            if time.monotonic()>deadline: raise RuntimeError('Combined API readiness deadline.')
            time.sleep(2)
        if o.profile in ('full', 'maplibre'):
            while not image_health_ready(json.loads(docker('inspect',api).stdout)[0]):
                if time.monotonic() > deadline:
                    raise RuntimeError('Full image Docker health readiness deadline.')
                time.sleep(2)
        if popup_group in ('provider-migration', 'onet', 'onet-peer-controls', 'web4-search-onode-direct', 'web4-onode-direct', 'web4-onode-providers', 'web4-onode-lifecycle', 'dashboard-network', 'sidebar-network', 'sidebar-grouped-network', 'map-search', 'web5-competition', 'web5-grouped-competition', 'web5-competition-pages', 'eggs-populated', 'eggs-quests', 'eggs-grouped-quests', 'admin-renewal', 'admin-read-tabs', 'admin-list-pagination', 'admin-catalogue-editor', 'admin-usage-owner', 'admin-plan-grant', 'admin-app-account', 'ai-reasoning-dispatch', 'ai-chat-models', 'ai-chat-consent', 'nft-transfer-native', 'nft-transfer-wallet-native', 'nft-mint-native', 'nft-mint-address-native', 'nft-mint-avatar-native', 'nft-mint-collection-native', 'nft-mint-external-native', 'nft-mint-onchain-admission', 'subscription-app-switch', 'subscription-app-billing-retry'):
            from owned_migration_bootstrap import prepare
            fixture = "eggs-collection-bootstrap.cs" if popup_group in ("eggs-populated", "eggs-quests", "eggs-grouped-quests") else "migration-wizard-bootstrap.cs"
            prepare(root,api,marker,fixture)
        if popup_group in ('web4-onode-providers','web4-onode-lifecycle'):
            subprocess.run(['docker','exec','-i',api,'sh','-ec',
                            'umask 077; mkdir -p /root/.oasis; cat > /root/.oasis/supervisor-token'],
                           input=supervisor_token.read_bytes(),capture_output=True,check=True,timeout=20)
            supervisor_name=marker+'_supervisor'
            lifecycle = popup_group == 'web4-onode-lifecycle'
            supervisor_node=str(uuid.uuid4())
            services=[setting for number in range(4,11) for setting in
                ('--env',f'Supervisor__Services__web{number}__Enabled={str(lifecycle and number==4).lower()}')]
            entry=['--entrypoint','dotnet',image,'/oportal-supervisor/NextGenSoftware.OASIS.ONODE.Service.dll']
            memory='512m'
            if lifecycle:
                launcher=supervisor_state/'start-owned-web4'
                launcher.write_text('#!/bin/sh\nset -eu\nunset Supervisor__Web4AccessToken\ncd /app\nexport PORT=18790 ASPNETCORE_URLS=http://127.0.0.1:18790\nexec /entrypoint.sh\n')
                launcher.chmod(0o700)
                services += ['--env-file',str(supervisor_env),'--env','Supervisor__Services__web4__Port=18790',
                    '--env','Supervisor__Services__web4__ExecutablePath=/oportal-state/start-owned-web4',
                    '--env','Supervisor__Groups__all=web4','--env','Supervisor__CommandPollIntervalSeconds=1',
                    '--env','Supervisor__HolonPushIntervalSeconds=1','--env','Supervisor__HealthPollIntervalSeconds=2']
                entry=['--entrypoint','sh',image,'-ec',
                    'while [ ! -s /oportal-state/web4-access-token ]; do sleep 1; done; '
                    'export Supervisor__AvatarId="$(cat /oportal-state/web4-avatar-id)"; '
                    'export Supervisor__Web4AccessToken="$(cat /oportal-state/web4-access-token)"; '
                    'exec dotnet /oportal-supervisor/NextGenSoftware.OASIS.ONODE.Service.dll']
                memory='2g'
            docker('create','--name',supervisor_name,'--label','oasis.startup.owner='+marker,'--label','owner=mike-gpt',
                '--network','container:'+api,'--no-healthcheck','--memory',memory,'--cpus','1',
                '--mount',f'type=bind,source={supervisor_app},target=/oportal-supervisor,readonly',
                '--mount',f'type=bind,source={supervisor_state},target=/oportal-state',
                '--env','Supervisor__TokenPath=/oportal-state/supervisor-token',
                '--env','Supervisor__OASISDNAPath=/oportal-state/OASISDNA.json',
                '--env','Supervisor__Web4ApiBaseUrl=http://127.0.0.1:8080',
                '--env','Supervisor__NodeId='+supervisor_node,*services,*entry)
            created.append(('container',supervisor_name));docker('start',supervisor_name)
            if not lifecycle:
                deadline=time.monotonic()+40
                while True:
                    ready=docker('exec',api,'node','-e',
                        "fetch('http://127.0.0.1:8765/supervisor/providers',{signal:AbortSignal.timeout(1200)}).then(r=>process.exit(r.status===401?0:1)).catch(()=>process.exit(1))",check=False)
                    if ready.returncode==0:break
                    if time.monotonic()>=deadline:raise RuntimeError('Owned ONODE supervisor did not accept loopback requests.')
                    time.sleep(1)
        auth_checked = os.environ.get('OASIS_STARTUP_AUTHENTICATION') == 'true'
        portal_checked = False
        if portal_root:
            assert auth_checked, 'Portal Startup browser requires explicit auth qualification.'
            api_state = json.loads(docker('inspect', api).stdout)[0]
            assert api_state['Config']['Labels']['oasis.startup.owner'] == marker
            private_ip = api_state['NetworkSettings']['Networks'][network]['IPAddress']
            parsed_ip = ipaddress.ip_address(private_ip)
            assert parsed_ip.version == 4 and parsed_ip.is_private, 'Owned internal API IPv4 required.'
            bridge=processes.enter_context(OwnedApiBridge(private_ip))
            browser_env=dict(os.environ, OASIS_STARTUP_API_URL=bridge.url, OASIS_STARTUP_POPUP_GROUP=popup_group)
            if popup_group == 'web4-onode-lifecycle':
                browser_env['OASIS_STARTUP_SUPERVISOR_NODE']=supervisor_node
            if popup_group in ('wallet-native-transfer','wallet-native-history','wallet-native-assets','nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'):
                assert wallet_validator
                browser_env['OASIS_STARTUP_WALLET_VALIDATOR_RPC']=wallet_validator[0]
            if popup_group in ('nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'):
                browser_env['OASIS_STARTUP_NFT_MINT_PAYER']=public_mint_payer
            if popup_group in ('wallet-native-assets','nft-transfer-native','nft-transfer-wallet-native'):
                browser_env['OASIS_STARTUP_WALLET_ASSET_MODULES']=str(Path(os.environ['RUNNER_TEMP'])/'oportal-wallet-asset-sdk'/'node_modules')
            if popup_group == 'onet-peer-controls':
                peer_state=json.loads(docker('inspect',peer).stdout)[0]
                assert peer_state['Config']['Labels']['oasis.startup.owner']==marker
                peer_ip=peer_state['NetworkSettings']['Networks'][network]['IPAddress']
                peer_bridge=processes.enter_context(OwnedApiBridge(peer_ip))
                browser_env.update(OASIS_STARTUP_ONET_PEER_API=peer_bridge.url,
                    OASIS_STARTUP_ONET_PEER_ADDRESS=peer_ip+':38470',OASIS_STARTUP_ONET_PRIMARY_ADDRESS=private_ip+':38470')
            if isolated_catalogue:
                browser_env['OASIS_STARTUP_ISOLATED_CATALOGUE']='true'
            if places_older:
                browser_env['OASIS_STARTUP_PLACES_OLDER']='true'
            if popup_group == 'ai-reasoning-dispatch':
                runner=Path(os.environ['RUNNER_TEMP']).resolve(strict=True)
                model_dir=(runner/'oportal-reasoning-model').resolve(strict=True)
                assert model_dir==runner/'oportal-reasoning-model'
                ollama_image='ollama/ollama@sha256:828f1ca255c720ac19b564e47b79a52419dba40557d258667c3d311c1c3e261b'
                ollama=marker+'_ollama'
                docker('image','inspect',ollama_image,timeout=10)
                docker('create','--name',ollama,'--label','oasis.startup.owner='+marker,'--label','owner=mike-gpt',
                    '--network','container:'+api,'--memory','4g','--cpus','2',
                    '--mount',f'type=bind,source={model_dir},target=/root/.ollama',
                    '--env','OLLAMA_HOST=0.0.0.0:11434','--env','OLLAMA_NUM_PARALLEL=1',
                    '--env','OLLAMA_MAX_LOADED_MODELS=1','--env','CUDA_VISIBLE_DEVICES=-1',ollama_image)
                created.append(('container',ollama));docker('start',ollama)
                probe="fetch('http://127.0.0.1:11434/api/tags',{signal:AbortSignal.timeout(1200)}).then(r=>r.json()).then(b=>process.exit(b.models?.some(m=>m.name==='llama3.2:latest'&&m.digest.replace(/^sha256:/,'')==='a80c4f17acd55265feec403c7aef86be0c25983ab279d83f3bcd3abbcb5b8b72')?0:1)).catch(()=>process.exit(1))"
                deadline=time.monotonic()+30
                while docker('exec',api,'node','-e',probe,check=False,timeout=5).returncode!=0:
                    if time.monotonic()>=deadline:
                        raise RuntimeError('Owned Ollama or its pinned model did not become ready.')
                    time.sleep(1)
            if web6_digest:
                web6 = marker + '_web6'
                assert absent('container', web6)
                web6_image = 'ghcr.io/nextgensoftwareuk/oasis-web6-places-ci@' + web6_digest
                docker('pull', web6_image, timeout=180)
                web6_env = {
                    'OASIS_DNA_JSON': fixture_env['OASIS_DNA_JSON'], 'PORT': '8081',
                    'ASPNETCORE_ENVIRONMENT': 'Production', 'ASPNETCORE_FORWARDEDHEADERS_ENABLED': 'true',
                    'WEB4_API_BASE_URL': 'http://127.0.0.1:8080', 'SUBSCRIPTION_USAGE_ENABLED': 'true',
                    'SUBSCRIPTION_SERVICE_KEY_WEB6': fixture_env['SUBSCRIPTION_SERVICE_KEY_WEB6'],
                    'SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING': mongo_uri,
                    'SUBSCRIPTION_OUTBOX_DATABASE': marker+'_web6_outbox'
                }
                if popup_group in ('ai-reasoning','ai-reasoning-dispatch'):
                    admin_key=secrets.token_urlsafe(32)
                    web6_env['WEB6_ADMIN_API_KEY']=admin_key
                    browser_env['OASIS_STARTUP_WEB6_FIXTURE_ADMIN_KEY']=admin_key
                if popup_group == 'ai-reasoning-dispatch':
                    web6_env['OLLAMA_BASE_URL']='http://127.0.0.1:11434'
                web6_temp = processes.enter_context(tempfile.TemporaryDirectory(prefix='oasis-web6-',dir=os.environ['RUNNER_TEMP']))
                web6_envfile = Path(web6_temp)/'web6-environment'
                web6_envfile.write_text(''.join(k+'='+v+'\n' for k,v in web6_env.items()))
                web6_envfile.chmod(0o600)
                docker('create', '--name', web6, '--label', 'oasis.startup.owner='+marker,
                    '--network', 'container:'+api, '--env-file', str(web6_envfile), web6_image, timeout=45)
                created.append(('container',web6))
                docker('start',web6)
                web6_bridge = processes.enter_context(OwnedApiBridge(private_ip, port=8081))
                ready = 'fetch("http://127.0.0.1:8081/v1/health",{signal:AbortSignal.timeout(4000),headers:{"X-Forwarded-Proto":"https"}}).then(r=>process.exit(r.ok?0:1)).catch(()=>process.exit(1))'
                deadline = time.monotonic()+90
                while docker('exec',web6,'node','-e',ready,check=False,timeout=8).returncode != 0:
                    running = docker('inspect','--format','{{.State.Running}}',web6).stdout.strip()
                    if running != 'true' or time.monotonic()>deadline:
                        raise RuntimeError('Owned WEB6 readiness failed.')
                    time.sleep(2)
                if places_mcp:
                    browser_env['OASIS_STARTUP_PLACES_MCP_URL'] = web6_bridge.url + '/mcp'
                else:
                    browser_env['OASIS_STARTUP_WEB6_URL'] = web6_bridge.url
            if places_graphql:
                browser_env['OASIS_STARTUP_PLACES_GRAPHQL']='true'
            if places_graphql_billing:
                browser_env['OASIS_STARTUP_PLACES_GRAPHQL_BILLING']='true'
            if popup_group == 'map-search' or places_graphql:
                browser_env['OASIS_STARTUP_MAP_GRPC_URL']='http://'+private_ip+':5002'
            if web5_app:
                mongo_state=json.loads(docker('inspect', mongo).stdout)[0]
                assert mongo_state['Config']['Labels']['oasis.startup.owner']==marker
                mongo_ip=mongo_state['NetworkSettings']['Networks'][network]['IPAddress']
                assert ipaddress.ip_address(mongo_ip).version==4 and ipaddress.ip_address(mongo_ip).is_private
                direct_mongo='mongodb://'+mongo_ip+':27017/?replicaSet=rs0&directConnection=true'
                web5_dna=json.loads(fixture_env['OASIS_DNA_JSON'])
                web5_dna['OASIS']['StorageProviders']['MongoDBOASIS']['ConnectionString']=direct_mongo
                web5_environment=dict(fixture_env, WEB4_API_BASE_URL=bridge.url,
                    SUBSCRIPTION_MONGODB_CONNECTION_STRING=direct_mongo,
                    SUBSCRIPTION_OUTBOX_MONGO_CONNECTION_STRING=direct_mongo,
                    SUBSCRIPTION_OUTBOX_DATABASE=marker+'_web5_outbox')
                web5_admission=json.loads(web5_environment['PREPARED_STORAGE_ADMISSION_JSON'])
                web5_admission['authoritativeProvider']='MongoDBOASIS'
                if popup_group in ('web5-celestial', 'web5-grouped-celestial','web5-diff','web5-records', 'web5-grouped-records','web5-search', 'web5-search-directory', 'web5-game-links', 'web5-grouped-game-links', 'web5-games-controls','web5-missions', 'web5-grouped-missions','web5-inventory', 'web5-grouped-inventory','map-geo'):
                    catalogue=web5_admission['routes'][0]['policy']['pricingCatalogueVersion']
                    web5_admission['storageTariffs'] += [{'provider':'MongoDBOASIS','operation':operation,'costUsd':0,'catalogueVersion':catalogue}
                        for operation in ('LoadHolonsByMetaData','LoadHolonsByMetaDataPairs')]
                if popup_group in ('web5-celestial', 'web5-grouped-celestial', 'web5-depth', 'web5-diff', 'web5-records', 'web5-grouped-records', 'web5-search', 'web5-search-directory', 'web5-game-links', 'web5-grouped-game-links', 'web5-games-controls', 'web5-missions', 'web5-grouped-missions', 'web5-inventory', 'web5-grouped-inventory', 'map-geo'):
                    web5_admission['storageTariffs'].append({'provider':'MongoDBOASIS','operation':'LoadAvatar','costUsd':0,'catalogueVersion':web5_admission['routes'][0]['policy']['pricingCatalogueVersion']})
                web5_environment['PREPARED_STORAGE_ADMISSION_JSON']=json.dumps(web5_admission,separators=(',', ':'))
                if popup_group == 'web5-errors':
                    web5_environment['OASIS__UseTestDataWhenLiveDataNotAvailable']='true'
                web5_environment.pop('OASIS_DNA_JSON', None)
                web5_process=processes.enter_context(OwnedWeb5Process(web5_app, web5_dna, web5_environment))
                browser_env['OASIS_STARTUP_WEB5_URL']=web5_process.url
            browser_timeout=240 if places_older or popup_group in ('nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission','web4-onode-lifecycle','map-visit-history-older') else 150
            browser = run_owned_browser(['node', str(root / 'Scripts/TestHosts/Fixtures/portal-startup-browser.cjs')], browser_env, timeout=browser_timeout)
            billing_proof = {
                'subscription-order-labels': 'Orders distinguished open and credited native invoices.',
                'subscription-usage-opt-out': 'saved overage opt-out persisted on isolated WEB4 while the pricing request failed.',
                'subscription-personal-overage-drafts': 'native personal overage drafts changed locally with unchanged server settings.',
                'subscription-personal-overage-retry': 'native personal overage drafts changed locally with unchanged server settings.',
                'subscription-statement-links': 'Usage kept both real statements visible and exposed only the valid invoice link.',
            }.get(popup_group)
            if billing_proof and browser.returncode == 0:
                assert 'PORTAL_STARTUP_BROWSER_PROOF: ' + billing_proof in browser.stdout.splitlines()

            if popup_group == 'map-purpose' and browser.returncode == 0:
                purpose_proof=re.search(r'PORTAL_STARTUP_MAP_PURPOSE_CONTRACT:(\{[^\n]*\})',browser.stdout)
                assert purpose_proof, 'Actual SDK purpose acknowledgement required.'
                proof=json.loads(purpose_proof.group(1))
                assert set(proof)=={'actualSdk','jsonStringBody','savedAcknowledgement','persistedPurpose','identityMatched','visitWrites'}
                assert all(proof[key] is True for key in ('actualSdk','jsonStringBody','savedAcknowledgement','persistedPurpose','identityMatched')) and proof['visitWrites']==1
                (out/'map-purpose-contract.json').write_text(json.dumps({'source':package['source'],'image':image,'portal':subprocess.check_output(['git','-C',portal_root,'rev-parse','HEAD'],text=True).strip(),'done':1,'total':1,'checks':proof,'hosted':False},indent=2))
                print('PORTAL_STARTUP_MAP_PURPOSE_CONTRACT:'+json.dumps(proof,separators=(',',':')),flush=True)
            search_proof=re.search(r'PORTAL_STARTUP_MAP_SEARCH_CONTRACTS:(\{[^\n]*\})',browser.stdout)
            if popup_group == 'map-search' and browser.returncode == 0:
                assert search_proof, 'Real map search transport acknowledgements required.'
                proof=json.loads(search_proof.group(1))
                assert set(proof)=={'rest','grpc','graphql'}
                for name in ('rest','grpc','graphql'):
                    assert proof[name]['positiveCount']==1 and proof[name]['noMatchCount']==0 and proof[name]['identityMatched'] is True
                assert proof['grpc']['actualClient']=='Grpc.Net.Client' and proof['grpc']['actualSourceProto'] is True
                (out/'map-search-contracts.json').write_text(json.dumps({'source':package['source'],'image':image,'portal':subprocess.check_output(['git','-C',portal_root,'rev-parse','HEAD'],text=True).strip(),'done':3,'total':3,'transports':proof,'hosted':False,'mcp':False},indent=2))
                print('PORTAL_STARTUP_MAP_SEARCH_CONTRACTS:'+json.dumps(proof,separators=(',',':')),flush=True)
            popup_proof=re.search(r'PORTAL_STARTUP_POPUP_OUTCOMES:(\[[^\n]*\])', browser.stdout)
            if popup_proof:
                outcomes=json.loads(popup_proof.group(1))
                assert isinstance(outcomes,list) and 1 <= len(outcomes) <= 3
                for item in outcomes:
                    assert set(item) <= {'name','passed','stage','closePassed'}
                    assert item['name'] in ('PersonalOverageDrafts','PersonalOverageRetry','ActivityPopulated','ProviderActivityPopulated','CelestialPopulated','MissionControls','GameLinks','GamesControls','CompetitionPages','HolonDesignerDirect','SearchAndOnodeDirect','Signup','EggQuests','CompetitionPopulated','EggsPopulated','EggsNavigation','ProviderHealth','WalletDashboard','HolonBrowserPopulated','RecordSearch','SearchQuests','SearchCelestialBodies','SearchZomes','SearchAll','WalletCreate','ClanLeave','ClanMembership','MapVisit','MapRenderer','MapGeo','MapPlaces','ONET','HolonDiff','CatalogueErrors','Migration','OappMap','Launcher','NFT','Data','DataWrite','DataSearch','DataExport','DataChildren','FilesWrite','MapRoute','MapRoutesPage','Messaging','MessagingRead','MessagingRealtime','Chat','AdminRenewal','AdminReadTabs','AdminListPagination','AdminCatalogueEditor','AdminUsageOwner','AdminPlanGrant','AdminAppAccount','DirectoryMessage','Clan','HyperDrive','HyperDriveRefresh','HyperDriveAppStorage','SubscriptionAppSwitch','SocialGraph','ActivityFeed','AccountRecovery','HolonicBraid','HolonicMemory','ChatModelCatalogue','ChatConsentLink','Orchestrator','KarmaLedger','Gifts','Inventory','NotificationsList','DashboardWeb4','DashboardAccountCards','SharedPortalMobile','SubscriberWarningPreferences','SubscriberMcpLinks','NftProviderControls','NftPlaceControls','NftTransferNative','NftMintNative','ONODEProviders','ONODELifecycle','ReasoningNetwork','DashboardNetwork','DashboardConfiguration','DashboardMap','DashboardSubscription','SettingsPreferences','SettingsAccountActions','SettingsSessions','SettingsAuthenticator','HeaderWeb4','SidebarWeb4','SidebarNetwork','SidebarPlatform','Web4DirectLinks','HeaderSignOut','HeaderSearch','MfaRestart','RememberLogin','StandaloneAvatar','AvatarPopup','AvatarPortrait','InlineReset','MessagingNotifications') and isinstance(item['passed'],bool)
                    assert isinstance(item['closePassed'],bool)
                    assert re.fullmatch(r'[A-Za-z0-9 /-]{1,80}',item['stage'])
                portal_source=subprocess.check_output(['git','-C',portal_root,'rev-parse','HEAD'],text=True).strip()
                assert re.fullmatch(r'[a-f0-9]{40}',portal_source)
                (out/'portal-popup-outcomes.json').write_text(json.dumps({'source':package['source'],'image':image,'web5Source':subprocess.check_output(['git','rev-parse','HEAD'],cwd=root,text=True).strip() if web5_process else None,'portal':portal_source,'group':popup_group,'outcomes':outcomes},indent=2))
                print('PORTAL_STARTUP_POPUP_OUTCOMES:'+json.dumps(outcomes,separators=(',',':')),flush=True)
            expected_ai = {'ai-braid': 'HolonicBraid', 'ai-memory': 'HolonicMemory', 'ai-chat-models': 'ChatModelCatalogue', 'ai-chat-consent': 'ChatConsentLink', 'ai-orchestrator': 'Orchestrator', 'ai-grouped-orchestrator': 'Orchestrator', 'ai-reasoning': 'ReasoningNetwork', 'ai-reasoning-dispatch': 'ReasoningNetwork'}
            if popup_group == 'portal-shared-mobile' and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='SharedPortalMobile'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group in ('subscription-app-switch', 'subscription-app-billing-retry') and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='SubscriptionAppSwitch'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group == 'hyperdrive-app-storage' and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='HyperDriveAppStorage'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group == 'map-routes-page' and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='MapRoutesPage'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group == 'settings-sessions' and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='SettingsSessions'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group == 'web4-onode-lifecycle' and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='ONODELifecycle'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group == 'admin-usage-owner' and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='AdminUsageOwner'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group in ('nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission') and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='NftMintNative'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group in ('nft-transfer-native','nft-transfer-wallet-native') and not browser.returncode:
                assert popup_proof and len(outcomes)==1 and outcomes[0]['name']=='NftTransferNative'
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if popup_group in expected_ai and not browser.returncode:
                expected = expected_ai[popup_group]
                assert popup_proof and len(outcomes) == 1 and outcomes[0]['name'] == expected
                assert outcomes[0]['passed'] and outcomes[0]['closePassed']
            if browser.returncode:
                if popup_group in ('nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'):
                    diagnostics=[]
                    marker='PORTAL_OWNED_NFT_DIAGNOSTIC:'
                    for line in browser.stderr.splitlines():
                        if not line.startswith(marker):
                            continue
                        row=json.loads(line[len(marker):])
                        if set(row)=={'action','label','message'} and row['action'] in ('send','mint') and re.fullmatch(r'[ -~]{0,370}',row['message']):
                            diagnostics.append(row)
                    if diagnostics:
                        (out/'owned-nft-diagnostics.json').write_text(json.dumps(diagnostics,indent=2))
                failures=[]
                for match in re.finditer(r'PORTAL_STARTUP_POPUP_FAILURE:(\{[^\n]*\})',browser.stderr):
                    failure=json.loads(match.group(1))
                    assert set(failure)=={'name','stage','errorType','sourceLine'}
                    assert re.fullmatch(r'[A-Za-z][A-Za-z0-9]{0,39}',failure['name'])
                    assert re.fullmatch(r'[A-Za-z0-9 /-]{1,80}',failure['stage'])
                    assert failure['errorType'] in ('AssertionError','TimeoutError','TypeError','Error')
                    assert isinstance(failure['sourceLine'],int) and 0<=failure['sourceLine']<=20000
                    failures.append(failure)
                assert len(failures)<=3
                if failures:
                    (out/'portal-popup-failures.json').write_text(json.dumps(failures,indent=2))
                    print('PORTAL_STARTUP_POPUP_FAILURES:'+json.dumps(failures,separators=(',',':')),flush=True)
                native_egg=re.search(r'PORTAL_STARTUP_EGGS_NATIVE_FAILURE:(\{[^\n]*\})',browser.stderr)
                if native_egg:
                    detail=json.loads(native_egg.group(1))
                    assert set(detail)=={'phase'} and re.fullmatch(r'[A-Z_]{1,80}',detail['phase'])
                    print('PORTAL_STARTUP_EGGS_NATIVE_FAILURE:'+json.dumps(detail),flush=True)
                facts = re.search(r'PORTAL_STARTUP_HTTP_FACTS:(\[[^\n]*\])', browser.stderr)
                if facts:
                    selected = json.loads(facts.group(1))
                    assert isinstance(selected, list) and len(selected) <= 64
                    assert all(set(item) <= {'path','status','isError','errorCode','json','routingMessage','resultShape','resultCount','routeShape','routePage','oappShape','migrationShape','catalogueFailure','upstreamStatus'} for item in selected)
                    for item in selected:
                        if 'catalogueFailure' in item or 'upstreamStatus' in item:
                            assert item['path']=='/api/places/nearby'
                            assert item.get('catalogueFailure') in (None,'upstream-http','incomplete-query','timeout-or-cancellation','unclassified')
                            if 'upstreamStatus' in item:
                                assert type(item['upstreamStatus']) is int and 400 <= item['upstreamStatus'] <= 599
                    for item in selected:
                        if 'migrationShape' in item:
                            shape=item['migrationShape']
                            assert set(shape)=={'provider','rootPresent','childPresent','childCount'}
                            assert shape['provider'] in ('MongoDBOASIS','SQLLiteDBOASIS')
                            assert isinstance(shape['rootPresent'],bool) and isinstance(shape['childPresent'],bool)
                            assert isinstance(shape['childCount'],int) and shape['childCount']>=0
                        if 'oappShape' in item:
                            shape=item['oappShape']
                            assert set(shape)=={'loadChildren','rootPresent','childrenArray','childPresent','childCount'}
                            assert all(isinstance(shape[key],bool) for key in ('loadChildren','rootPresent','childrenArray','childPresent'))
                            assert isinstance(shape['childCount'],int) and shape['childCount']>=0
                        if 'routePage' in item:
                            assert set(item['routePage']) <= {'items','nextOffsetPresent','nextOffsetNull','nextOffsetInteger'}
                            assert all(isinstance(value,bool) for value in item['routePage'].values())
                        if 'routeShape' in item:
                            shape=item['routeShape']
                            assert set(shape) <= {'header','geometry','authority','revisions','headerIdMatches','headerPayload','geometryPayload','summaryPascal','summaryCamel','latitudePascal','latitudeCamel'}
                            for key,value in shape.items():
                                if key in ('headerPayload','geometryPayload'):
                                    assert value in ('undefined','string','object')
                                elif key == 'revisions':
                                    assert isinstance(value,int) and 0 <= value <= 2
                                else:
                                    assert isinstance(value,bool)
                    print('PORTAL_STARTUP_HTTP_FACTS:' + json.dumps(selected, separators=(',', ':')), flush=True)
                admission_failure=re.search(r'PORTAL_STARTUP_ADMISSION_FAILURE:(\{[^\n]*\})',browser.stderr)
                if admission_failure:
                    failure=json.loads(admission_failure.group(1))
                    assert set(failure)=={'stage','path','errorType','sourceLine'}
                    assert re.fullmatch(r'[A-Za-z0-9 /-]{1,80}',failure['stage'])
                    assert isinstance(failure['path'],str) and len(failure['path'])<=200 and failure['path'].startswith('/api/') and '?' not in failure['path']
                    assert failure['errorType'] in ('AssertionError','TypeError','Error') and isinstance(failure['sourceLine'],int)
                    print('PORTAL_STARTUP_ADMISSION_FAILURE:'+json.dumps(failure,separators=(',',':')),flush=True)
                renderer_failure=re.search(r'PORTAL_STARTUP_RENDERER_FAILURE:(\{[^\n]*\})',browser.stderr)
                if renderer_failure:
                    failure=json.loads(renderer_failure.group(1))
                    assert set(failure)=={'stage','errorType','sourceLine','message','rendererStatus','mapPresent','glContext','blockedAssetCount'}
                    assert re.fullmatch(r'[A-Za-z0-9 /-]{1,80}',failure['stage'])
                    assert failure['errorType'] in ('AssertionError','TimeoutError','TypeError','Error')
                    assert isinstance(failure['sourceLine'],int) and isinstance(failure['blockedAssetCount'],int)
                    assert isinstance(failure['mapPresent'],bool) and isinstance(failure['glContext'],bool)
                    for key in ('message','rendererStatus'):
                        assert isinstance(failure[key],str) and len(failure[key])<=320 and '\n' not in failure[key]
                    print('PORTAL_STARTUP_RENDERER_FAILURE:'+json.dumps(failure,separators=(',',':')),flush=True)
                clan_failure=re.search(r'PORTAL_STARTUP_CLAN_FAILURE:(\{[^\n]*\})',browser.stderr)
                if clan_failure:
                    failure=json.loads(clan_failure.group(1))
                    assert set(failure)<= {'errorType','sourceLine','status','nameLength','buttonDisabled','activeTab','unavailable','operation','formOwner','formValid','invalidFields','bound','hit'}
                    assert isinstance(failure.get('status',''),str) and len(failure.get('status',''))<=320
                    print('PORTAL_STARTUP_CLAN_FAILURE:'+json.dumps(failure,separators=(',',':')),flush=True)
                safe_stage = re.search(r'PORTAL_STARTUP_BROWSER_FAILURE stage=([^;\n]+)', browser.stderr)
                raise RuntimeError('Owned portal Startup browser failed at ' + (safe_stage.group(1) if safe_stage else 'unreported stage'))
            assert 'PORTAL_STARTUP_BROWSER_PROOF:' in browser.stdout
            if popup_group == 'startup-timing':
                match = re.search(r'PORTAL_STARTUP_TIMINGS:(\{[^\n]*\})', browser.stdout)
                assert match, 'Startup phase timings missing.'
                timings = json.loads(match.group(1))
                assert set(timings) == {'documentReadyMs','submitToAuthResponseMs','authResponseToDashboardMs','sameOriginScriptRequests'}
                assert all(type(value) is int and value >= 0 for value in timings.values())
                assert timings['sameOriginScriptRequests'] > 0
                (out/'portal-startup-timings.json').write_text(json.dumps(timings,indent=2))
                print('PORTAL_STARTUP_TIMINGS:'+json.dumps(timings,separators=(',',':')),flush=True)
            if places_graphql_billing:
                assert 'GraphQL catalogue POST and mixed storage settlement.' in browser.stdout
                ids = re.search(r'PORTAL_STARTUP_GRAPHQL_BILLING_IDS:(\[[^\n]+\])', browser.stdout)
                assert ids, 'GraphQL billing operation IDs missing.'
                operations = json.loads(ids.group(1))
                assert len(operations)==3 and len(set(operations))==3
                assert all(re.fullmatch(r'[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}',item) for item in operations)
                outbox = json.dumps(marker+'_outbox')
                operation_ids = json.dumps(operations)
                ledger_check = f"""
const records = db.getSiblingDB({outbox}).subscription_usage_outbox_v1;
const facts = {operation_ids}.map(id => {{
    const row = records.findOne({{_id:id}}, {{State:1, ObservedOutcome:1, Policy:1, ProviderAttempts:1}});
    return {{settled:row?.State==='settled' && row?.ObservedOutcome==='succeeded',
             measured:row?.Policy?.RequiresProviderMeasurement===true,
             attempts:row?.ProviderAttempts?.length ?? -1}};
}});
print(JSON.stringify(facts));
"""
                facts = json.loads(docker('exec',mongo,'mongosh','--quiet','--eval',ledger_check,timeout=10).stdout)
                assert all(row['settled'] for row in facts), 'GraphQL outbox did not confirm successful settlements.'
                assert [row['measured'] for row in facts]==[False,True,True], 'Unexpected GraphQL storage admission.'
                assert facts[0]['attempts']==0 and min(row['attempts'] for row in facts[1:])>0, 'Unexpected physical attempt evidence.'
                (out/'graphql-billing.json').write_text(json.dumps(dict(zip(('catalogue','observe','mixed'),facts)),indent=2))
            if places_mcp:
                assert 'shipping WEB6 MCP Places calls and independent WEB4 REST readback.' in browser.stdout
            scenario = 'WEB5 Games/OAPPs' if web5_process else (popup_group if popup_group != 'none' else ('Files/Wallet/Karma' if popup_breadth else 'dashboard/subscriptions/refresh'))
            print('PORTAL_STARTUP_BROWSER_PROOF: actual page sign-in/' + scenario + ' passed through isolated shipping Startup.', flush=True)
            portal_checked = True
        elif auth_checked:
            auth_script = root / 'Scripts/TestHosts/Fixtures/startup-authentication.cjs'
            docker('exec', api, 'node', '-e', auth_script.read_text(encoding='utf-8'), timeout=120)
            print('STARTUP_AUTH_PROOF: shipping registration/verification/password/session/subscription journey passed; owned Mongo only.', flush=True)
        processes.close()
        if catalogue_proxy:
            proof=catalogue_proxy.proof()
            assert 1<=proof['connections']<=2 and 0<proof['ciphertextBytes']<=proof['maximumCiphertextBytes']
            assert proof['failures']==0 and proof['deniedConnections']==0 and proof['proxyStopped'] and proof['activeTunnels']==0
        if web5_process and web5_process.graceful_exit!=0:
            raise RuntimeError('Owned WEB5 did not exit gracefully.')
        native="const x=require('/app/host-sandbox-openvino.cjs');x.verifyNative(require('/app/openvino-model-server-pins.json'),AbortSignal.timeout(10000)).then(()=>console.log('native-metadata-verified')).catch(e=>{console.error(e);process.exit(1)})"
        if o.profile == 'full':
            docker('exec',api,'node','-e',native,timeout=20)
        docker('stop','--time','20',api,timeout=30)
        state=json.loads(docker('inspect',api).stdout)[0];assert state['State']['ExitCode']==0 and not state['State']['OOMKilled']
        (out/'acknowledged.json').write_text(json.dumps({'source':package['source'],'image':image,'apiHealth':True,'dockerHealthVerified':o.profile in ('full', 'maplibre'),'nativeMetadata':o.profile == 'full','gracefulExit':0,'authentication':auth_checked,'portalBrowser':portal_checked,'portalWeb5Browser':bool(web5_process),'portalPopupBreadth':portal_checked and (popup_breadth or popup_group != 'none'),'portalPopupGroup':('map-places-mcp' if places_mcp else popup_group),'web6ImageDigest':web6_digest,'web5GracefulExit':web5_process.graceful_exit if web5_process else None,'internalNetwork':True,'liveDeployment':False,'cqlAcceptance':False},indent=2))
    finally:
        shutdown_error=None
        try:
            processes.close()
        except Exception as cause:
            shutdown_error=type(cause).__name__
        if web5_process and popup_group == 'web5-search' and os.environ.get('OASIS_OPORTAL_ZOME_DIAGNOSTIC') == '1':
            (out/'web5-zome-diagnostics.json').write_text(json.dumps(web5_process.zome_diagnostics))
        if catalogue_proxy:
            (out/'catalogue-proxy.json').write_text(json.dumps(catalogue_proxy.proof(),indent=2))
        if ('container',api) in created:
            observed=json.loads(docker('inspect',api).stdout)[0]
            assert observed['Config']['Labels']['oasis.startup.owner']==marker
            (out/'process-state.json').write_text(json.dumps(observed['State'],indent=2))
            logs=docker('logs','--tail','250',api,check=False)
            log=logs.stdout+'\n'+logs.stderr
            # Never retain configuration or generated signing material in diagnostic output.
            safe = [line for line in log.splitlines() if not re.search(r'(?i)secret|password|token|key|connectionstring|[{}]',line)]
            (out/'process.log').write_text('\n'.join(safe)[-32768:])
        for kind,name in reversed(created):
            state=json.loads(docker(kind,'inspect',name).stdout)[0]
            labels=state['Labels'] if kind=='network' else state['Config']['Labels'];assert labels['oasis.startup.owner']==marker
            if kind=='container':
                if state['State']['Running']: docker('stop','--time','20',name,timeout=30)
                volumes=[mount['Name'] for mount in state.get('Mounts',[]) if mount['Type']=='volume']
                docker('rm','--volumes',name)
                for volume in volumes:
                    assert absent('volume',volume), 'Owned anonymous database volume remains.'
            else: docker('network','rm',name)
            assert absent(kind,name)
        (out/'cleanup.json').write_text(json.dumps({'ownedContainersAbsent':True,'ownedNetworkAbsent':True,'ephemeralDatabaseVolumesRemoved':True,'web5ProcessStopped':web5_process is None or web5_process.process.poll() is not None,'web5DnaAbsent':web5_process is None or not web5_process.dna_path.exists()}))
        if wallet_validator:
            assert wallet_validator[1].poll() is not None and not wallet_validator[2].exists()
            (out/'wallet-solana-cleanup.json').write_text(json.dumps({'validatorStopped':True,'ledgerRemoved':True}))
        if shutdown_error:
            raise RuntimeError('Owned process cleanup failed ('+shutdown_error+').')

if __name__=='__main__':main()
