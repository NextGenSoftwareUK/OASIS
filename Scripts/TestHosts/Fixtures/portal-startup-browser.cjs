'use strict';
const assert=require('node:assert/strict'),fs=require('node:fs/promises'),path=require('node:path');
const http=require('node:http'),https=require('node:https'),{execFileSync,spawnSync}=require('node:child_process');
const {createOwnedAvatar}=require('./startup-authentication.cjs');
let stage='preparation';
const httpFacts=[];
function reportOwnedNftFailure(result,action){
 const source=String(result?.message||'').slice(0,1400);
 const matches=[
  [/NFT sending requires|NFT minting requires/i,'current role rejected'],
  [/sender wallet owned/i,'sender wallet ownership'],
  [/does not support NFT transfers/i,'native provider capability refused'],
  [/could not be registered|no NFT provider/i,'native provider registration'],
  [/bound wallet|bound signer/i,'bound signer or wallet'],
  [/metadata to the OASIS|JSON metadata/i,'metadata storage'],
  [/mint can only|does not support|not supported/i,'native unsupported operation'],
  [/insufficient|lamport/i,'private chain account balance'],
  [/signer|private key|seed phrase|credentials/i,'native signing material'],
  [/custom program error|instruction.*failed|simulation failed/i,'native program rejected transaction'],
  [/program.*not found|accountnotfound/i,'native program account unavailable'],
  [/duplicate|revision|concurrency/i,'native record revision'],
  [/reconcile|outcome unknown/i,'unconfirmed native receipt']
 ];
 const label=matches.find(([pattern])=>pattern.test(source))?.[1]||'unclassified native error';
 const clean=source
  .replace(/(?:https?|mongodb(?:\+srv)?):\/\/[^\s]+/gi,'[location]')
  .replace(/[A-Za-z0-9_+\/-]{25,}/g,'[identifier]')
  .replace(/[^\x20-\x7e]/g,' ')
  .slice(0,370);
 if(!/session|password|private.?key|seed.?phrase|bearer|refresh.?token|credential|secret/i.test(clean))
   console.error('PORTAL_OWNED_NFT_DIAGNOSTIC:'+JSON.stringify({action,label,message:clean}));
 return label;
}
function reportBrowserPhase(phase){
 console.error('PORTAL_STARTUP_BROWSER_PHASE:'+phase);
}
function ownedAuthenticator(secret){
 assert.ok(typeof secret==='string'&&/^[A-Z2-7]+$/.test(secret),'Expected a Base32 enrolment secret');
 const alphabet='ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
 const bits=[...secret].map(ch=>alphabet.indexOf(ch).toString(2).padStart(5,'0')).join('');
 const key=Buffer.from(bits.match(/.{8}/g).map(byte=>parseInt(byte,2)));
 let lastStep=-1;
 return {
  async next(){
   const untilNext=(lastStep+1)*30000-Date.now();
   if(untilNext>0)await new Promise(resolve=>setTimeout(resolve,untilNext+250));
   lastStep=Math.floor(Date.now()/30000);
   const counter=Buffer.alloc(8);
   counter.writeBigUInt64BE(BigInt(lastStep));
   const mac=require('node:crypto').createHmac('sha1',key).update(counter).digest();
   return ((mac.readUInt32BE(mac.at(-1)&15)&0x7fffffff)%1000000).toString().padStart(6,'0');
  },
  clear(){key.fill(0);}
 };
}

async function reachOwnedRateWindow(page){
 const limited=await page.evaluate(async()=>{
  const url='https://api.web4.oasisomniverse.one/api/health';
  const reads=await Promise.all(Array.from({length:54},()=>fetch(url,{cache:'no-store'}).then(r=>r.status)));
  return reads.some(status=>status===429);
 });
 assert.equal(limited,true);
}
async function main(){
 assert.equal(process.env.GITHUB_ACTIONS,'true');
 const api=new URL(process.env.OASIS_STARTUP_API_URL);assert.equal(api.hostname,'127.0.0.1');assert.equal(api.protocol,'http:');
 const api5=process.env.OASIS_STARTUP_WEB5_URL?new URL(process.env.OASIS_STARTUP_WEB5_URL):null;
 const popupGroup=process.env.OASIS_STARTUP_POPUP_GROUP||'none';
 const api6=process.env.OASIS_STARTUP_WEB6_URL?new URL(process.env.OASIS_STARTUP_WEB6_URL):null;
 assert.equal(Boolean(api6),['admin-catalogue-editor','ai-braid','ai-memory','ai-chat-models','ai-chat-consent','ai-orchestrator','ai-grouped-orchestrator','ai-reasoning','ai-reasoning-dispatch'].includes(popupGroup));
 if(api6){assert.equal(api6.hostname,'127.0.0.1');assert.equal(api6.protocol,'http:');}
 const braidTask='owned-'+require('node:crypto').randomUUID();
 const braidPath='/v1/holonic-braid/graph/'+braidTask;
 const braidRecord={mermaidDiagram:'flowchart TD\n  A[Input] --> B[Answer]',generatedByModel:'Owned portal CI'};
 let braidWrites=0,braidReads=0;
 const adapterId=require('node:crypto').randomUUID();
 const adapterName='Owned WEB6 sentiment adapter';
 const adapterInput='Great, excellent, wonderful work';
 let adapterInvocations=0;
 const memoryPrefix='/v1/holonic-memory';
 const memoryValue='oportal'+require('node:crypto').randomUUID().replaceAll('-','');
 const memoryItem={fieldName:'Insight',value:memoryValue,tags:['oportal'],retentionPolicy:'Persistent'};
 let memoryEarth, memoryHolon, memoryOwner, memoryRecords=0, memoryCreates=0;
 assert.ok(['none','dashboard-web4','dashboard-web4-cards','portal-shared-mobile','nft-provider-controls','nft-sale-explorer','nft-place-controls','nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission','dashboard-network','dashboard-configuration','dashboard-map','dashboard-subscription','header-web4','sidebar-web4','sidebar-grouped-account','sidebar-network','sidebar-grouped-network','sidebar-legacy-platform','sidebar-grouped-platform','web4-direct-links','web4-avatar-alias','web4-direct-utilities','web4-search-onode-direct','web4-avatar-search-direct','web4-onode-direct','web4-onode-providers','web4-onode-lifecycle','holon-designer-direct','header-sign-out','header-grouped-sign-out','header-search','mfa-restart','remember-login','standalone-avatar','avatar-popup','avatar-portrait','settings-preferences','settings-account-actions','settings-account-tabs','developer-subscription-handoff','settings-sessions','settings-mfa','settings-mfa-retry','activity-populated','provider-activity-pages','karma-ledger','gifts','web5-celestial','web5-grouped-celestial','web5-games-renewal','signup','eggs-quests','eggs-grouped-quests','web5-competition','web5-grouped-competition','web5-competition-pages','eggs-populated','eggs-navigation','eggs-grouped-navigation','eggs-popup-controls','provider-health','wallet-dashboard','web5-records','web5-grouped-records','web5-search','web5-search-directory','web5-game-links','web5-grouped-game-links','web5-games-controls','web5-missions','web5-grouped-missions','web5-inventory','web5-grouped-inventory','wallet-create','wallet-controls','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets','clan-leave','clan-membership','map-purpose','map-visit','map-visit-history-older','map-search','map-renderer','map-visibility','map-use-location','map-geonft-marker','map-geo','map-places','onet','onet-peer-controls','web5-diff','web5-errors','provider-migration','web5-depth','nft','data','data-crud','data-controls','data-offchain','data-edit','data-search','data-search-fields','data-export','data-children','app-owner-startup','app-owner-policy','checkout-journal','checkout-unavailable','subscription-orders','subscription-order-labels','subscription-usage-opt-out','subscription-personal-overage-drafts','subscription-personal-overage-retry','subscription-warning-preferences','subscription-app-switch','subscription-app-billing-retry','subscription-list-retry','subscription-statement-links','subscription-mcp','ai-braid','ai-memory','ai-chat-models','ai-chat-consent','ai-orchestrator','ai-grouped-orchestrator','ai-reasoning','ai-reasoning-dispatch','startup-timing','admin-renewal','admin-read-tabs','admin-list-pagination','admin-catalogue-editor','admin-usage-owner','admin-plan-grant','admin-app-account','security-history','files-write','map-route','map-route-controls','map-routes-page','messaging','messaging-read','notifications-list','messaging-notifications','messaging-realtime','chat','chat-directory','chat-renewal','chat-controls','directory-message','clan','portal-breadth','chat-hyperdrive','hyperdrive-refresh','hyperdrive-app-storage','data-messaging','nft-messaging-data','social-activity','social-graph-direct','social-graph-pages','account-recovery','inline-reset'].includes(popupGroup));
 let signupName,signupPassword,signupToken,signupAvatarId,signupRegistrations=0,signupVerifications=0;
 let visitWrites=0,competitionJoins=0,competitionTournamentId,eggHatchId,eggHatches=0;
 let recordStoredId,recordIdentity,recordOappIdentity,recordOappStoredId;
 const recordName='Owned Smart Brick '+process.env.GITHUB_RUN_ID,recordOappName='Owned Search OAPP '+process.env.GITHUB_RUN_ID;
 const recordSortName='Zulu catalogue order '+process.env.GITHUB_RUN_ID;
 let walletSummaryHeld=false,walletSummaryRequests=0,heldWalletOperation,walletSummaryReadyResolve,releaseWalletSummary;
 const walletSummaryReady=new Promise(resolve=>{walletSummaryReadyResolve=resolve;});
 const walletSummaryRelease=new Promise(resolve=>{releaseWalletSummary=resolve;});
 let walletCreates=0, walletTransferWrites=0;
 let walletTransferRequest;
 const groupedRecords=popupGroup==='web5-grouped-records';
 const selectedPopups=popupGroup==='hyperdrive-refresh'?['HyperDriveRefresh']:popupGroup==='provider-activity-pages'?['ProviderActivityPopulated']:popupGroup==='activity-populated'?['ActivityPopulated','ProviderActivityPopulated']:['web5-celestial','web5-grouped-celestial'].includes(popupGroup)?['CelestialPopulated']:popupGroup==='signup'?['Signup']:['eggs-quests','eggs-grouped-quests'].includes(popupGroup)?['EggQuests']:['web5-competition','web5-grouped-competition'].includes(popupGroup)?['CompetitionPopulated']:popupGroup==='eggs-populated'?['EggsPopulated']:popupGroup==='provider-health'?['ProviderHealth']:popupGroup==='wallet-dashboard'?['WalletDashboard']:['web5-records','web5-grouped-records'].includes(popupGroup)?['HolonBrowserPopulated','RecordSearch','SearchQuests']:popupGroup==='web5-search-directory'?['SearchCelestialBodies','SearchAll']:popupGroup==='web5-search'?['SearchCelestialBodies','SearchZomes','SearchAll']:['wallet-create','wallet-controls','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets'].includes(popupGroup)?['WalletCreate']:popupGroup==='clan-leave'?['ClanLeave']:popupGroup==='clan-membership'?['ClanMembership']:popupGroup==='map-purpose'?[]:popupGroup==='map-visit'?['MapVisit']:popupGroup==='map-search'?[]:['map-renderer','map-visibility'].includes(popupGroup)?['MapRenderer']:popupGroup==='map-geo'?['MapGeo']:popupGroup==='map-places'?['MapPlaces']:['onet','onet-peer-controls'].includes(popupGroup)?['ONET']:popupGroup==='web5-diff'?['HolonDiff']:popupGroup==='web5-errors'?['CatalogueErrors']:popupGroup==='provider-migration'?['Migration']:popupGroup==='web5-depth'?['OappMap','Launcher']:popupGroup==='account-recovery'?['AccountRecovery']:['social-graph-direct','social-graph-pages'].includes(popupGroup)?['SocialGraph']:popupGroup==='social-activity'?['SocialGraph','ActivityFeed']:popupGroup==='portal-breadth'?['Chat','DirectoryMessage','Clan']:popupGroup==='chat-directory'?['Chat','DirectoryMessage']:popupGroup==='chat-hyperdrive'?['Chat','HyperDrive']:popupGroup==='nft-messaging-data'?['NFT','Data','Messaging']:
  popupGroup==='data-messaging'?['Data','Messaging']:
  ['none','hyperdrive-app-storage','map-routes-page','holon-designer-direct','dashboard-web4','dashboard-web4-cards','portal-shared-mobile','nft-provider-controls','nft-sale-explorer','nft-place-controls','nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission','dashboard-network','dashboard-configuration','dashboard-map','dashboard-subscription','header-web4','sidebar-web4','sidebar-grouped-account','web4-direct-links','web4-avatar-alias','web4-direct-utilities','web4-search-onode-direct','web4-avatar-search-direct','web4-onode-direct','web4-onode-providers','header-sign-out','header-grouped-sign-out','header-search','mfa-restart','remember-login','standalone-avatar','avatar-popup','avatar-portrait','settings-preferences','settings-account-actions','settings-account-tabs','developer-subscription-handoff','settings-sessions','settings-mfa','inline-reset','web5-missions','web5-grouped-missions','web5-inventory','web5-grouped-inventory','notifications-list','messaging-notifications','karma-ledger','gifts','web5-games-renewal','app-owner-startup','app-owner-policy','checkout-journal','checkout-unavailable','subscription-orders','subscription-order-labels','subscription-usage-opt-out','subscription-personal-overage-drafts','subscription-personal-overage-retry','subscription-warning-preferences','subscription-app-switch','subscription-app-billing-retry','subscription-statement-links','subscription-mcp','ai-braid','ai-memory','ai-chat-models','ai-chat-consent','ai-orchestrator','ai-grouped-orchestrator','ai-reasoning','ai-reasoning-dispatch','startup-timing','admin-renewal','admin-read-tabs','admin-list-pagination','admin-catalogue-editor','admin-usage-owner','admin-plan-grant','admin-app-account','security-history'].includes(popupGroup)?[]:[{nft:'NFT',data:'Data','data-crud':'DataWrite','data-controls':'DataWrite','data-offchain':'DataWrite','data-edit':'DataWrite','data-search':'DataSearch','data-search-fields':'DataSearch','data-export':'DataExport','data-children':'DataChildren','files-write':'FilesWrite','map-route':'MapRoute','map-route-controls':'MapRoute',messaging:'Messaging','messaging-read':'MessagingRead','messaging-realtime':'MessagingRealtime',chat:'Chat','chat-renewal':'Chat','chat-controls':'Chat','directory-message':'DirectoryMessage',clan:'Clan'}[popupGroup]];
 let expectedMapSearchQuery=null,mapSearchRequestCount=0;
 let mapRendererRecordId;
 let mapGeoVisibleId,mapGeoHiddenId,mapGeoQuestId;
 let expectedPlaceObservation=null,placeObservationCount=0,mapPlaceId=null,mapKarmaBefore=null;const mapVisitIds=[];
 const hyperDrivePreferences={
  autoFailoverEnabled:false,autoFailoverProviders:'MongoDBOASIS',
  autoReplicationEnabled:false,autoReplicationProviders:'MongoDBOASIS',
  autoLoadBalancingEnabled:false,loadBalancingProviders:'MongoDBOASIS'
 };
 let hyperDriveWrites=0;
 let geoPlacementRequest,geoPlacementWrites=0;
 let onodeProviderWrites=0;
 const onetWrites={};
 let diffIdentity;const diffStoredIds=[],diffSealReads=[];
 let migrationRootId,migrationChildId;const migrationReads={MongoDBOASIS:0,SQLLiteDBOASIS:0};let migrationCopies=0;
 let catalogueAppId,catalogueIdentity;const catalogueName='Owned depth catalogue';
 let recoveryToken,recoveryPassword;const recoveryRequests={forgot:0,reset:0,login:0};
 const messageText='Owned portal message '+process.env.GITHUB_RUN_ID+'-'+process.env.GITHUB_RUN_ATTEMPT;
 let clanMemberRemovals=0;
 let clanId,clanCreates=0,clanUpdates=0,clanMembers=0,clanDeletes=0;
 const clanName='Owned portal clan '+process.env.GITHUB_RUN_ID;
 let chatId,chatStarts=0,chatSends=0,chatEnds=0;
 let earlierContact;
  let recipient,recipientToken,ownedToken,incomingMessageId,incomingNotificationIds,expectedPanelMessageIds,markedMessages=0,markedNotifications=0,sentMessage=0,dataReads=0;
  let directBeforeRetry=false,directRetryId;
 const fileBytes=Buffer.from('Owned portal file roundtrip.\n','utf8');
 const fileDisplayName='owned-portal-display.txt';
 let fileId,fileUploads=0,fileDeletes=0;
 let routeId,routeCreates=0,routeUpdates=0;
 let savedHolonId,holonSaves=0,holonDeletes=0,pointReads=0;
 let dataSearchRequests=0;const dataSearchRecords=[];let dataSearchForeignId;
 let dataExportRecordId,dataParentId,dataChildId;
 const dataChildImage="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgs4r6DwACngGiywzPOgAAAABJRU5ErkJggg==";
 const dataName='Owned portal record '+process.env.GITHUB_RUN_ID+'-'+process.env.GITHUB_RUN_ATTEMPT;
 if(api5){assert.equal(api5.hostname,'127.0.0.1');assert.equal(api5.protocol,'http:');}
 function readOwnedVerificationToken(username,avatarId){
  const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
  assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
  const mongo=owner+'_mongo',database=owner+'_avatars';
  assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owner,'Owned verification database');
  const query='const row=db.getSiblingDB('+JSON.stringify(database)+').getCollection("Avatar").findOne({Username:'+JSON.stringify(username)+'},{Id:1,VerificationToken:1,_id:0});if(!row)throw new Error("Owned avatar absent");print(JSON.stringify({token:row.VerificationToken??null}));';
  // Token output is captured in memory only; the query never contains a token or password.
  const native=JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',query],{encoding:'utf8',timeout:15000}));
  assert.equal(typeof native.token,'string');assert.ok(native.token.length>=32);return native.token;
 }
 function ownedWalletLedger(){
  const validator=new URL(process.env.OASIS_STARTUP_WALLET_VALIDATOR_RPC);
  assert.equal(validator.protocol,'http:');
  assert.equal(validator.port,'18899');
  assert.match(validator.hostname,/^(10\.|172\.(1[6-9]|2[0-9]|3[01])\.|192\.168\.)/);
  const rpc=async(method,params=[])=>{
   const response=await fetch(validator,{method:'POST',headers:{'content-type':'application/json'},signal:AbortSignal.timeout(5000),
    body:JSON.stringify({id:1,jsonrpc:'2.0',method,params})});
   assert.equal(response.status,200);
   const reply=await response.json();
   if(reply.error)stage += ' RPC '+method+' code '+String(Number(reply.error.code)||0);
   assert.ok(!reply.error);return reply.result;
  };
  const finalized=async signatures=>{
   for(let attempt=0;attempt<45;attempt++){
    const states=(await rpc('getSignatureStatuses',[signatures])).value;
    for(const status of states.filter(Boolean))assert.equal(status.err,null);
    if(states.length===signatures.length&&states.every(status=>status?.confirmationStatus==='finalized'))return;
    await new Promise(resolve=>setTimeout(resolve,750));
   }
   throw Error('The owned private validator did not finalize the transaction.');
  };
  return {validator,rpc,finalized};
 }
 function ownedResetState(account){
  const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
  assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
  const mongo=owner+'_mongo',database=owner+'_avatars';
  const nativeOwner=execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8'}).trim();
  assert.equal(nativeOwner,owner,'Read tokens only from this run owned native fixture');
  const query='const row=db.getSiblingDB('+JSON.stringify(database)+').getCollection("Avatar").findOne({Username:'+JSON.stringify(account.username)+'},{ResetToken:1,ResetTokenExpires:1,_id:0});if(!row)throw new Error("Owned avatar absent");print(JSON.stringify({token:row.ResetToken??null,expires:row.ResetTokenExpires??null}));';
  // Native reset secrets stay in memory; never put a token on a command line, in logs or an artifact.
  return JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',query],{encoding:'utf8',timeout:15000}));
 }
 async function prepareOwnedWizard(account,privilegedPath='/api/data/copy-holon/providers'){
  const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
  assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);assert.match(account.username,/^startup_[a-f0-9]{20}$/);
  const mongo=owner+'_mongo',apiName=owner+'_api',database=owner+'_avatars';
  for(const name of [mongo,apiName])assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',name],{encoding:'utf8',timeout:15000}).trim(),owner);
  const ordinary=await account.call('ordinary migration sign-in','POST','/api/avatar/authenticate',{username:account.username,password:account.password},undefined,true);
  const refused=await fetch(api.origin+privilegedPath,{headers:{Authorization:'Bearer '+ordinary.jwtToken},signal:AbortSignal.timeout(20000)});
  assert.equal(refused.status,403,'Ordinary role cannot enumerate admin copy providers');await refused.arrayBuffer();
  let expectedMongoUri='mongodb://mongo:27017/?replicaSet=rs0';
  if(api5){
   const networks=JSON.parse(execFileSync('docker',['inspect','--format','{{json .NetworkSettings.Networks}}',mongo],{encoding:'utf8',timeout:15000}));
   const attached=Object.values(networks);assert.equal(attached.length,1);const ip=attached[0].IPAddress;
   assert.equal(require('node:net').isIP(ip),4);assert.match(ip,/^(10\.|172\.(1[6-9]|2[0-9]|3[01])\.|192\.168\.)/);
   expectedMongoUri='mongodb://'+ip+':27017/?replicaSet=rs0&directConnection=true';
  }
  stage='Owned Wizard native provider bootstrap';
  try{
   const seeded=execFileSync('docker',['exec',apiName,'dotnet','exec','--depsfile','/app/NextGenSoftware.OASIS.API.ONODE.WebAPI.deps.json','--runtimeconfig','/app/NextGenSoftware.OASIS.API.ONODE.WebAPI.runtimeconfig.json','/app/OwnedMigrationBootstrap.dll',owner,account.username,account.avatar.id,expectedMongoUri],{encoding:'utf8',timeout:30000});
   assert.ok(seeded.split(/\r?\n/).includes('OWNED_WIZARD_NATIVE_PROVIDER_SEED'));
  }catch(error){
   const code=String(error.stderr||'').match(/MIGRATION_BOOTSTRAP_FAILURE:[A-Z_]+/);
   httpFacts.push({path:'/api/data/copy-holon/providers',status:0,isError:true,errorCode:'OWNED_NATIVE_BOOTSTRAP_FAILED',...(code?{routingMessage:code[0]}:{})});throw error;
  }
  execFileSync('docker',['restart','--time','20',apiName],{encoding:'utf8',timeout:30000});
  const probe="(async()=>{let r;try{r=await fetch('http://127.0.0.1:8080/api/health',{signal:AbortSignal.timeout(3000)});}catch(e){if(e.cause?.code==='ECONNREFUSED')process.exit(2);throw e;}if(r.status===503)process.exit(2);if(!r.ok)throw Error('Health status');const b=await r.json();if(b.status!=='healthy'||b.service!=='OASIS API ONODE WebAPI')throw Error('Health identity');})().catch(()=>process.exit(1));";
  const deadline=Date.now()+90000;let ready=false;
  while(Date.now()<deadline){
   const check=spawnSync('docker',['exec',apiName,'node','-e',probe],{encoding:'utf8',timeout:8000});
   if(check.status===0){ready=true;break;}assert.equal(check.status,2,'Owned restart failed outside the readiness contract');
   await new Promise(resolve=>setTimeout(resolve,1000));
  }
  assert.equal(ready,true,'Owned API restart ready; clears pre-grant process caches');
  if(['admin-catalogue-editor','ai-chat-models','ai-chat-consent','ai-reasoning-dispatch'].includes(popupGroup)){
   const services=popupGroup==='ai-reasoning-dispatch'?['_ollama','_web6']:['_web6'];
   for(const suffix of services){
    const service=owner+suffix;
    assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',service],{encoding:'utf8',timeout:15000}).trim(),owner);
    execFileSync('docker',['restart','--time','10',service],{encoding:'utf8',timeout:30000});
   }
   const web6Health="fetch('http://127.0.0.1:8081/v1/health',{headers:{'X-Forwarded-Proto':'https'}})";
   const status=popupGroup==='ai-reasoning-dispatch'
    ? "Promise.all(["+web6Health+",fetch('http://127.0.0.1:11434/api/tags')])" : "Promise.all(["+web6Health+"])";
   const health=status+".then(rs=>process.exit(rs.every(r=>r.ok)?0:1)).catch(()=>process.exit(1));";
   const waitUntil=Date.now()+60000;
   while(spawnSync('docker',['exec',apiName,'node','-e',health],{encoding:'utf8',timeout:3500}).status!==0){
    if(Date.now()>=waitUntil)throw Error('Owned WEB6 dependencies did not rejoin the API namespace.');
    await new Promise(resolve=>setTimeout(resolve,1000));
   }
  }
  if(['web4-onode-providers','web4-onode-lifecycle'].includes(popupGroup)){
   const supervisor=owner+'_supervisor';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',supervisor],{encoding:'utf8',timeout:15000}).trim(),owner);
   execFileSync('docker',['restart','--time','10',supervisor],{encoding:'utf8',timeout:30000});
  }
 }
 const root=await fs.realpath(process.env.OASIS_STARTUP_PORTAL_ROOT),owned=await fs.realpath(process.env.OASIS_PROFILE_BROWSER_RUNTIME);
 const {chromium,devices}=require(path.join(owned,'node_modules/playwright-core'));
 const cert=path.join(owned,'owned-localhost.crt'),key=path.join(owned,'owned-localhost.key');
 execFileSync('openssl',['req','-x509','-newkey','rsa:2048','-nodes','-days','1','-subj','/CN=127.0.0.1',
  '-addext','subjectAltName=IP:127.0.0.1','-keyout',key,'-out',cert],{stdio:'ignore'});
 const types={'.html':'text/html','.js':'application/javascript','.css':'text/css','.svg':'image/svg+xml','.png':'image/png','.jpg':'image/jpeg','.woff2':'font/woff2'};
 const {rewrites,redirects=[]}=JSON.parse(await fs.readFile(path.join(root,'vercel.json'),'utf8'));
 const avatarRedirect=redirects.find(rule=>rule.source==='/avatar');
 const portalRoutes=new Set(rewrites.filter(route=>route.destination==='/portal.html').map(route=>route.source));
 const server=http.createServer(async(req,res)=>{
  try{
   const url=new URL(req.url,'http://127.0.0.1');
   if(popupGroup==='web4-avatar-alias'&&avatarRedirect&&url.pathname===avatarRedirect.source){
    assert.equal(avatarRedirect.destination,'/avatar-popup');
    res.writeHead(avatarRedirect.permanent?308:307,{Location:avatarRedirect.destination+url.search});
    res.end();
    return;
   }
   if(popupGroup==='web5-errors'&&url.pathname==='/owned-sdk-host'){res.writeHead(200,{'Content-Type':'text/html'});res.end('<!doctype html><html><head><meta charset="utf-8"><script src="/assets/js/oasis-web5-sdk.js"></script></head><body></body></html>');return;}
   const name=(url.pathname==='/'||portalRoutes.has(url.pathname))?'portal.html':decodeURIComponent(url.pathname).replace(/^\//,'');
   let file=await fs.realpath(path.resolve(root,name));if((await fs.stat(file)).isDirectory())file=await fs.realpath(path.join(file,'index.html'));if(!file.startsWith(root+path.sep)){res.writeHead(403);res.end();return;}
   const body=await fs.readFile(file);res.writeHead(200,{'Content-Type':types[path.extname(file)]||'application/octet-stream'});res.end(body);
  }catch{res.writeHead(404);res.end();}
 });
 // Transparent transport proxy: production Startup supplies every API status, header and body.
 function createProxy(target){return https.createServer({key:keyBytes,cert:certBytes},(req,res)=>{
  const forward=http.request(new URL(req.url,target),{method:req.method,headers:{...req.headers,host:target.host,'x-forwarded-proto':'https'}},upstream=>{
   res.writeHead(upstream.statusCode,upstream.headers);upstream.pipe(res);
  });
  forward.on('error',()=>res.destroy());
  res.once('close',()=>{if(!res.writableEnded)forward.destroy();});
  req.pipe(forward);
 });}
 const keyBytes=await fs.readFile(key),certBytes=await fs.readFile(cert);
 const proxy=createProxy(api),proxy5=api5?createProxy(api5):null;
 const proxy6=api6?createProxy(api6):null;
 const listeners=[server,proxy,proxy5,proxy6].filter(Boolean);
 const ownedSockets=new Set();
 for(const listener of listeners)listener.on('connection',socket=>{
  ownedSockets.add(socket);
  socket.once('close',()=>ownedSockets.delete(socket));
 });
 let browser,context;
 try{
  await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));await new Promise(resolve=>proxy.listen(0,'127.0.0.1',resolve));
  if(proxy5)await new Promise(resolve=>proxy5.listen(0,'127.0.0.1',resolve));
  const origin='http://127.0.0.1:'+server.address().port,proxyOrigin='https://127.0.0.1:'+proxy.address().port;
  if(proxy6)await new Promise(resolve=>proxy6.listen(0,'127.0.0.1',resolve));
  const proxy6Origin=proxy6?'https://127.0.0.1:'+proxy6.address().port:null;
  const proxy5Origin=proxy5?'https://127.0.0.1:'+proxy5.address().port:null;
  stage='owned registration';const account=popupGroup==='signup'?null:await createOwnedAvatar(api.href,readOwnedVerificationToken);
  function ownedEggNative(mode,id){
     const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT,apiName=owner+'_api';
     assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
     assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',apiName],{encoding:'utf8',timeout:15000}).trim(),owner);
     const args=['exec',apiName,'dotnet','exec','--depsfile','/app/NextGenSoftware.OASIS.API.ONODE.WebAPI.deps.json','--runtimeconfig','/app/NextGenSoftware.OASIS.API.ONODE.WebAPI.runtimeconfig.json','/app/OwnedMigrationBootstrap.dll',owner,account.username,account.avatar.id,mode];if(id)args.push(id);
     let output;
     try{output=execFileSync('docker',args,{encoding:'utf8',timeout:30000});}
     catch(error){const phase=String(error.stderr||'').match(/EGGS_BOOTSTRAP_FAILURE:([A-Z_]+)/)?.[1];if(phase)console.error('PORTAL_STARTUP_EGGS_NATIVE_FAILURE:'+JSON.stringify({phase}));throw error;}
     const receipts=output.split('\n').filter(line=>line.startsWith('OWNED_EGGS_NATIVE_PROOF:'));
     assert.equal(receipts.length,1,'Exactly one owned native receipt');
     const receipt=JSON.parse(receipts[0].slice('OWNED_EGGS_NATIVE_PROOF:'.length));assert.equal(receipt.mode,mode);return receipt;
    }

  if(['onet','onet-peer-controls','dashboard-network'].includes(popupGroup))await prepareOwnedWizard(account,'/api/v1/onet/network/status');
  if(['sidebar-network','sidebar-grouped-network','web4-search-onode-direct','web4-onode-direct','web4-onode-providers'].includes(popupGroup))await prepareOwnedWizard(account,'/api/v1/onode/active-nodes');
  if(['provider-migration','map-search','web5-competition','web5-grouped-competition','web5-competition-pages'].includes(popupGroup))await prepareOwnedWizard(account);
  async function admitFree(owned){
   const signed=await owned.call('free account sign-in','POST','/api/avatar/authenticate',{username:owned.username,password:owned.password},undefined,true);
   await owned.call('free subscription','POST','/api/subscription/checkout/session',{planId:'free',successUrl:origin+'/subscription?tab=mysubs',cancelUrl:origin+'/'},signed.jwtToken);
   const subs=await owned.call('free readback','GET','/api/subscription/subscriptions/me',undefined,signed.jwtToken);
   assert.ok(Array.isArray(subs)&&subs.some(s=>s.planId==='free'&&s.status==='active'),'Persisted free subscription');
   return signed.jwtToken;
  }
  if(api5||['map-search','map-visit','map-purpose','map-routes-page','hyperdrive-app-storage'].includes(popupGroup))ownedToken=await admitFree(account);
  if(['ai-chat-models','ai-chat-consent'].includes(popupGroup)){
   stage='Grant the owned catalogue avatar an isolated Bronze entitlement without payment';
   const wizard=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   await prepareOwnedWizard(wizard,'/api/subscription/admin/invoices');
   const admin=await wizard.call('isolated catalogue Wizard sign-in','POST','/api/avatar/authenticate',{username:wizard.username,password:wizard.password},undefined,true);
   const grant=await wizard.call('grant owned catalogue entitlement','POST','/api/subscription/admin/plan-grant',{
    userId:account.avatar.id,planId:'bronze',reason:'Owned WEB6 catalogue verification',expiresAtUtc:new Date(Date.now()+86400000).toISOString()
   },admin.jwtToken);
   assert.equal(grant.userId,account.avatar.id);
   assert.equal(grant.planId,'bronze');
   assert.equal(grant.status,'active');
   assert.ok(!grant.stripeSubscriptionId);
   const signed=await account.call('owned Bronze catalogue account sign-in','POST','/api/avatar/authenticate',{username:account.username,password:account.password},undefined,true);
   ownedToken=signed.jwtToken;
   const ownedPlans=await account.call('owned Bronze catalogue account plan','GET','/api/subscription/subscriptions/me',undefined,ownedToken);
   assert.ok(ownedPlans.some(plan=>plan.planId==='bronze'&&plan.status==='active'));
  }
  if(popupGroup==='ai-reasoning-dispatch'){
   stage='Grant the isolated reasoning avatar a native Enterprise plan without Stripe';
   const wizard=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   await prepareOwnedWizard(wizard,'/api/subscription/admin/invoices');
   const admin=await wizard.call('fixture Wizard sign-in','POST','/api/avatar/authenticate',{username:wizard.username,password:wizard.password},undefined,true);
   const grant=await wizard.call('grant isolated inference plan','POST','/api/subscription/admin/plan-grant',{
    userId:account.avatar.id,planId:'enterprise',reason:'Owned isolated Ollama browser fixture',expiresAtUtc:new Date(Date.now()+86400000).toISOString()
   },admin.jwtToken);
   assert.equal(grant.userId,account.avatar.id);
   assert.equal(grant.planId,'enterprise');assert.equal(grant.status,'active');assert.ok(!grant.stripeSubscriptionId);
   const signed=await account.call('reasoning fixture sign-in','POST','/api/avatar/authenticate',{username:account.username,password:account.password},undefined,true);
   ownedToken=signed.jwtToken;
   const subs=await account.call('native granted reasoning plan','GET','/api/subscription/subscriptions/me',undefined,ownedToken);
   assert.ok(subs.some(row=>row.planId==='enterprise'&&row.status==='active'));
  }
  let ownedLifecycle;
  if(popupGroup==='web4-onode-lifecycle'){
   stage='Register an actual owned ONODE supervisor with its job-only Wizard';
   await prepareOwnedWizard(account,'/api/v1/onode/active-nodes');
   ownedToken=await admitFree(account);
   const node=process.env.OASIS_STARTUP_SUPERVISOR_NODE;
   assert.match(node,/^[a-f0-9-]{36}$/);
   const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
   const supervisor=owner+'_supervisor';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',supervisor],{encoding:'utf8',timeout:15000}).trim(),owner);
   const update=spawnSync('docker',['exec','-i',supervisor,'sh','-ec','umask 077; IFS= read -r avatar; printf %s "$avatar" > /oportal-state/web4-avatar-id; cat > /oportal-state/web4-access-pending; mv /oportal-state/web4-access-pending /oportal-state/web4-access-token'],{input:account.avatar.id+'\n'+ownedToken,timeout:15000});
   assert.equal(update.status,0);
   ownedLifecycle={node,supervisor,commandIndex:0};
  }
  let mintFixture;
  if(['nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'].includes(popupGroup)){
   stage='Prepare an owned Wizard and confirm the real private Metaplex program';
   await prepareOwnedWizard(account,'/api/subscription/admin/invoices');
   ownedToken=await admitFree(account);
   const key=process.env.OASIS_STARTUP_NFT_MINT_PAYER;
   assert.match(key,/^[1-9A-HJ-NP-Za-km-z]{32,44}$/);
   const chain=ownedWalletLedger();
   const program='metaqbxxUerdq28cj1RbAWkYQm3ybzjb6a8bt518x1s';
   assert.equal((await chain.rpc('getAccountInfo',[program,{encoding:'base64',commitment:'finalized'}])).value?.executable,true);
   await chain.finalized([await chain.rpc('requestAirdrop',[key,2_000_000_000])]);
   const headers={Authorization:'Bearer '+ownedToken};
   const registered=await fetch(api.origin+'/api/provider/register-provider-type/SolanaOASIS',{method:'POST',headers,signal:AbortSignal.timeout(15000)});
   assert.equal(registered.status,200);
   const active=await fetch(api.origin+'/api/provider/is-provider-registered/SolanaOASIS',{headers,signal:AbortSignal.timeout(15000)});
   assert.equal((await active.json()).result,true);
   const saved=await account.call('create owned mint receiver', 'POST', '/api/wallet/avatar/'+account.avatar.id+'/create-wallet',{
    name:'Owned default NFT mint receiver',walletProviderType:'SolanaOASIS',generateKeyPair:true,isDefaultWallet:true
   },ownedToken);
   assert.match(saved.walletAddress,/^[1-9A-HJ-NP-Za-km-z]{32,44}$/);
   const alternate=await account.call('create owned explicit mint receiver','POST','/api/wallet/avatar/'+account.avatar.id+'/create-wallet',{
    name:'Owned explicit NFT mint receiver',walletProviderType:'SolanaOASIS',generateKeyPair:true,isDefaultWallet:false
   },ownedToken);
   const explicit=alternate.walletAddress;
   assert.match(explicit,/^[1-9A-HJ-NP-Za-km-z]{32,44}$/);
   assert.notEqual(explicit,saved.walletAddress);
   assert.ok(saved.walletAddress!==key&&explicit!==key);
   mintFixture={chain,program,writes:0,title:'Owned NFT '+process.env.GITHUB_RUN_ID,owner:account.avatar.id,
    recipients:popupGroup==='nft-mint-avatar-native'
     ? [
       {method:'id',value:account.avatar.id,address:saved.walletAddress},
       {method:'username',value:account.username,address:saved.walletAddress},
       {method:'email',value:account.username+'@startup.invalid',address:saved.walletAddress}
      ]
     : [['nft-mint-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'].includes(popupGroup)
       ? {method:'none',address:saved.walletAddress}
       : {method:'address',value:explicit,address:explicit}]};
   if(popupGroup==='nft-mint-onchain-admission')mintFixture.onChainMetadata=true;
   if(popupGroup==='nft-mint-external-native')mintFixture.externalMetadata='https://lsc6xffbdvalb5dvymf5gwjpeou7rr2btkoltutn5ij5irlpg3wa.arweave.net/XIXrlKEdQLD0dcML01kvI6n4x0GanLnSbeoT1EVvNuw';
   if(popupGroup==='nft-mint-collection-native'){
    stage='Create an owned native Metaplex collection through WEB4';
    const operationId=require('node:crypto').randomUUID();
    const created=await fetch(api.origin+'/api/nft/mint-on-chain-collection-nft',{
     method:'POST',headers:{...headers,'Content-Type':'application/json','Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},signal:AbortSignal.timeout(90000),
     body:JSON.stringify({
      title:'Owned Coll '+process.env.GITHUB_RUN_ID,symbol:'OWNED',numberToMint:1,
      description:'Private OPORTAL collection',imageUrl:origin+'/assets/img/dummy-logo.svg',
      onChainProvider:'SolanaOASIS',offChainProvider:'MongoDBOASIS',nftStandardType:'SPL',
      nftOffChainMetaType:'OASIS',sendToAddressAfterMinting:saved.walletAddress,
      waitForNFTToMintInSeconds:45,waitTillCollectionSizeSet:false
     })
    });
    const raw=await created.json().catch(()=>null),collection=typeof raw?.isError==='boolean'?raw:raw?.result;
    if(created.status!==200||collection?.isError){
     const category=collection?.isError?reportOwnedNftFailure(collection,'mint'):
      raw?.errors?'request binding':raw?.title?'native problem response':'unclassified';
     stage='Native collection setup HTTP '+created.status+' '+category;
    }
    assert.equal(created.status,200);
    assert.equal(collection?.isError,false);
    const token=(collection.result.web3NFTs||collection.result.web3Nfts)?.[0];
    mintFixture.collection=token?.nftTokenAddress;
    assert.match(mintFixture.collection,/^[1-9A-HJ-NP-Za-km-z]{32,44}$/);
    await chain.finalized([token.mintTransactionHash||token.transactionResult]);
   }

  }
  let nftNative;
  if(['nft-transfer-native','nft-transfer-wallet-native'].includes(popupGroup)){
   stage='Create the private NFT sender and recipient wallets through WEB4';
   const receiver=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   await prepareOwnedWizard(account,'/api/subscription/admin/invoices');
   stage='Register the owned private Solana provider without changing avatar storage';
   const senderToken=await admitFree(account);
   const providerHeaders={Authorization:'Bearer '+senderToken};
   const registered=await fetch(api.origin+'/api/provider/register-provider-type/SolanaOASIS',{method:'POST',headers:providerHeaders,signal:AbortSignal.timeout(15000)});
   assert.equal(registered.status,200);
   const active=await fetch(api.origin+'/api/provider/is-provider-registered/SolanaOASIS',{headers:providerHeaders,signal:AbortSignal.timeout(15000)});
   assert.equal((await active.json()).result,true);
   const makeWallet=async (avatar,auth)=>{
    stage='Create a persisted isolated Solana wallet';
    const wallet=await avatar.call('create native Solana wallet','POST','/api/wallet/avatar/'+avatar.avatar.id+'/create-wallet',{
     name:'Owned NFT wallet',walletProviderType:'SolanaOASIS',generateKeyPair:true,isDefaultWallet:true
    },auth);
    assert.match(wallet.walletAddress,/^[1-9A-HJ-NP-Za-km-z]{32,44}$/);
    stage='Read back the exact native NFT wallet owner and provider';
    const stored=await avatar.call('read native Solana wallet','GET','/api/wallet/avatar/'+avatar.avatar.id+'/wallets/false/false',undefined,auth);
    const group=Object.entries(stored).find(([provider])=>provider==='SolanaOASIS'||provider==='3')?.[1];
    assert.ok(Array.isArray(group),'Native wallet provider group missing');
    const owned=group.find(saved=>saved.walletAddress===wallet.walletAddress);
    assert.ok(owned,'Native NFT wallet missing on independent read');
    assert.ok(owned.avatarId===avatar.avatar.id,'Native wallet owner mismatch');
    return {auth,address:wallet.walletAddress};
   };
   const sender=await makeWallet(account,senderToken),target=await makeWallet(receiver,await admitFree(receiver));
   ownedToken=sender.auth;
   stage='Mint the selected single-supply SPL tokens into the native sender account';
   const {validator,rpc,finalized}=ownedWalletLedger();
   const packages=process.env.OASIS_STARTUP_WALLET_ASSET_MODULES;
   assert.equal(packages,path.join(process.env.RUNNER_TEMP,'oportal-wallet-asset-sdk','node_modules'));
   const solana=require(path.join(packages,'@solana','web3.js'));
   const spl=require(path.join(packages,'@solana','spl-token'));
   const connection=new solana.Connection(validator.href,'confirmed');
   const payer=solana.Keypair.generate(),owner=new solana.PublicKey(sender.address),receive=new solana.PublicKey(target.address);
   await finalized([await rpc('requestAirdrop',[payer.publicKey.toBase58(),2_000_000_000]),await rpc('requestAirdrop',[sender.address,1_000_000_000])]);
   const mintRent=await connection.getMinimumBalanceForRentExemption(spl.MINT_SIZE);
   const {blockhash}=await connection.getLatestBlockhash('confirmed');
   const methods=popupGroup==='nft-transfer-wallet-native'?['wallet']:['wallet','avatar'];
   const tokens=await Promise.all(methods.map(async method=>{
    const mint=solana.Keypair.generate();
    const source=spl.getAssociatedTokenAddressSync(mint.publicKey,owner);
    const recipient=spl.getAssociatedTokenAddressSync(mint.publicKey,receive);
    const tx=new solana.Transaction({feePayer:payer.publicKey,recentBlockhash:blockhash}).add(
     solana.SystemProgram.createAccount({fromPubkey:payer.publicKey,newAccountPubkey:mint.publicKey,space:spl.MINT_SIZE,lamports:mintRent,programId:spl.TOKEN_PROGRAM_ID}),
     spl.createInitializeMint2Instruction(mint.publicKey,0,payer.publicKey,null),
     spl.createAssociatedTokenAccountInstruction(payer.publicKey,source,owner,mint.publicKey),
     spl.createMintToInstruction(mint.publicKey,source,payer.publicKey,1n),
     spl.createSetAuthorityInstruction(mint.publicKey,payer.publicKey,spl.AuthorityType.MintTokens,null)
    );
    tx.sign(payer,mint);
    const signature=await connection.sendRawTransaction(tx.serialize(),{preflightCommitment:'confirmed'});
    return {method,mint:mint.publicKey.toBase58(),source,recipient,signature};
   }));
   await finalized(tokens.map(token=>token.signature));
   for(const token of tokens){
    assert.equal((await spl.getMint(connection,new solana.PublicKey(token.mint),'finalized')).supply,1n);
    assert.equal((await spl.getAccount(connection,token.source,'finalized')).amount,1n);
    assert.equal(await connection.getAccountInfo(token.recipient,'finalized'),null);
   }
   nftNative={sender:sender.address,target:target.address,username:receiver.username,tokens,connection,spl,finalized,transfers:0};
  }
  let settingsSessionFixture;
  if(popupGroup==='settings-sessions'){
   const login=()=>account.call('create owned sign-in session','POST','/api/avatar/authenticate',{username:account.username,password:account.password},undefined,true);
   const sid=token=>JSON.parse(Buffer.from(token.split('.')[1],'base64url')).oasis_sid;
   const older=await login();
   const second=await login();
   const firstId=sid(older.jwtToken),secondId=sid(second.jwtToken);
   for(const id of [firstId,secondId])assert.match(id,/^[0-9a-f]{64}$/);
   assert.notEqual(firstId,secondId);
   settingsSessionFixture={login,sid,firstId,secondId,writes:0};
  }
  let appSwitchFixture;
  if(['subscription-app-switch','subscription-app-billing-retry'].includes(popupGroup)){
   stage='Provision two exact native apps and assign both to the browser avatar';
   const admin=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   await prepareOwnedWizard(admin,'/api/subscription/admin/invoices');
   const sign=await admin.call('fixture Wizard sign-in','POST','/api/avatar/authenticate',{username:admin.username,password:admin.password},undefined,true);
   ownedToken=await admitFree(account);
   const root='/api/subscription/admin/app-accounts';
   appSwitchFixture={ids:[],writes:0};
   for(const name of ['Owned app One','Owned app Two']){
    const appId='owned-'+require('node:crypto').randomBytes(8).toString('hex');
    const created=await admin.call('create a real owned application','POST',root,{appId,name,planId:'enterprise',reason:'Owned application switching browser fixture'},sign.jwtToken);
    assert.equal(created.account.appId,appId);
    const owned=await admin.call('grant the exact fixture application to the browser avatar','POST',root+'/'+appId+'/owners',{ownerAvatarIds:[account.avatar.id],reason:'Owned application switching browser fixture'},sign.jwtToken);
    assert.deepEqual(owned.ownerAvatarIds,[account.avatar.id]);
    appSwitchFixture.ids.push(appId);
   }
   const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owner+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owner);
   appSwitchFixture.mongo=mongo;
   appSwitchFixture.database=owner+'_accounting';
   appSwitchFixture.optOutWrites=0;
   appSwitchFixture.noChargeRequests=0;
   const seededTerms='owned-existing-app-terms';
   appSwitchFixture.seededTerms=seededTerms;
   const collection='db.getSiblingDB('+JSON.stringify(appSwitchFixture.database)+').subscription_app_accounts';
   const seed='const result='+collection+'.updateOne({_id:'+JSON.stringify(appSwitchFixture.ids[1])+'},{$set:{Payg:{Enabled:true,MonthlyCapUsd:Decimal128("5"),PricingVersion:'+JSON.stringify(seededTerms)+',Currency:"USD"}}});print(JSON.stringify(result.modifiedCount));';
   assert.equal(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',seed],{encoding:'utf8',timeout:15000})),1);
  }
  let orderLabelInvoices;
  if(popupGroup==='subscription-order-labels'){
   stage='Seed open and credited native invoices';
   ownedToken=await admitFree(account);
   const owned='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owned,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owned+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owned);
   orderLabelInvoices=[{status:'open',amount:0,billed:12,label:'Owned open invoice'},
    {status:'credited',amount:-4,billed:-4,label:'Owned credited invoice'}].map((row,index)=>{
    const id='in_'+owned+'_'+index;
    return {...row,id,record:{_id:id,StripeInvoiceId:id,UserId:account.avatar.id,Description:row.label,Currency:'GBP',Status:row.status,...(row.status==='open'?{HostedInvoiceUrl:'http://example.invalid/invoice'}:{})}};
   });
   const collection='db.getSiblingDB('+JSON.stringify(owned+'_accounting')+').subscription_orders';
   const docs=orderLabelInvoices.map(row=>'({...'+JSON.stringify(row.record)+',Amount:NumberDecimal('+JSON.stringify(String(row.amount))+'),BilledAmount:NumberDecimal('+JSON.stringify(String(row.billed))+'),CreatedAt:new Date()})');
   const write='const result='+collection+'.insertMany(['+docs.join(',')+']);print(JSON.stringify({acknowledged:result.acknowledged}));';
   assert.equal(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',write],{encoding:'utf8',timeout:15000})).acknowledged,true);
  }
  let optOutWrites=0, optOutFailedPricing=0;
  let personalBillingMonth, originalPersonalBillingRequest, personalBillingRetries=0;
  if(['subscription-warning-preferences','subscription-list-retry'].includes(popupGroup))ownedToken=await admitFree(account);
  if(['subscription-usage-opt-out','subscription-personal-overage-drafts','subscription-personal-overage-retry'].includes(popupGroup)){
   stage='Seed owned usage preference';
   ownedToken=await admitFree(account);
   const owned='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owned,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owned+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owned);
   const collection='db.getSiblingDB('+JSON.stringify(owned+'_accounting')+').subscription_records';
   const update='const result='+collection+'.updateOne({_id:'+JSON.stringify(account.avatar.id)+'},{$set:{PlanId:"silver",StripeCustomerId:"cus_owned_fixture",StripeSubscriptionId:"sub_owned_fixture",PayAsYouGoEnabled:true,PaidOverageTermsVersion:"owned-fixture",PaidOverageTermsSha256:"'+'a'.repeat(64)+'",PaidOverageTermsAcceptedAtUtc:new Date(),MonthlyOverageLimitUsd:NumberDecimal("5")}});print(JSON.stringify({matched:result.matchedCount,modified:result.modifiedCount}));';
   assert.deepEqual(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',update],{encoding:'utf8',timeout:15000})),{matched:1,modified:1});
  }
  let statementLinks;
  function reportStatementStep(step){
   if(popupGroup==='subscription-statement-links')console.error('OWNED_STATEMENT_STEP:'+step);
  }
  if(popupGroup==='subscription-statement-links'){
   stage='Seed owned overage statements';reportStatementStep('seed');
   const owned='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owned,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owned+'_mongo', scope=owned+'_accounting';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owned);
   statementLinks=[
    {_id:'ovg_'+'1'.repeat(64),Month:'2026-01',HostedInvoiceUrl:'https://example.invalid/invoice'},
    {_id:'ovg_'+'2'.repeat(64),Month:'2026-02',HostedInvoiceUrl:'http://example.invalid/invoice'}
   ].map(row=>({...row,Scope:scope,UserId:account.avatar.id,State:'open',PaymentFailed:false}));
   const collection='db.getSiblingDB('+JSON.stringify(scope)+').subscription_overage_statements';
   const records=statementLinks.map(row=>'({...'+JSON.stringify(row)+',AmountMinorUsd:NumberLong("123"),CreatedAtUtc:new Date()})');
   const write='const result='+collection+'.insertMany(['+records.join(',')+']);print(JSON.stringify({acknowledged:result.acknowledged}));';
   assert.equal(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',write],{encoding:'utf8',timeout:15000})).acknowledged,true);
  }
  let ownedInvoiceId, foreignOrdersToken;
  const invoiceDescription='Isolated November subscription invoice';
  if(popupGroup==='subscription-orders'){
   stage='Seed owned native subscription invoice';
   ownedToken=await admitFree(account);
   const other=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   foreignOrdersToken=(await other.call('other invoice avatar','POST','/api/avatar/authenticate',{username:other.username,password:other.password},undefined,true)).jwtToken;
   const owned='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owned,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owned+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owned);
   ownedInvoiceId='in_isolated_'+require('node:crypto').randomBytes(8).toString('hex');
   const record={_id:ownedInvoiceId,StripeInvoiceId:ownedInvoiceId,UserId:account.avatar.id,
    PlanId:'bronze',Description:invoiceDescription,Currency:'GBP',Status:'paid'};
   const collection='db.getSiblingDB('+JSON.stringify(owned+'_accounting')+').subscription_orders';
   const write='const result='+collection+'.insertOne({...'+JSON.stringify(record)+
    ',Amount:NumberDecimal("9.00"),BilledAmount:NumberDecimal("9.00"),CreatedAt:new Date()});print(JSON.stringify({acknowledged:result.acknowledged}));';
   assert.equal(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',write],{encoding:'utf8',timeout:15000})).acknowledged,true);
  }
  let checkoutOperation, checkoutForeignToken;
  if(['checkout-journal','checkout-unavailable'].includes(popupGroup)){
   stage='Seed unfinished checkout in isolated native journal';
   ownedToken=await admitFree(account);
   const foreign=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   checkoutForeignToken=(await foreign.call('other checkout avatar','POST','/api/avatar/authenticate',{username:foreign.username,password:foreign.password},undefined,true)).jwtToken;
   const owned='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owned,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owned+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owned);
   checkoutOperation=require('node:crypto').randomUUID();
   const journalId='checkout:'+checkoutOperation;
   const event={_id:journalId+':requested',Kind:'checkout-requested',UserId:account.avatar.id,
    CheckoutOperationId:checkoutOperation,PlanId:'bronze',CreatedEventId:journalId+':created',ClosedEventId:journalId+':closed'};
   const collection='db.getSiblingDB('+JSON.stringify(owned+'_accounting')+').subscription_billing_audit';
   const write='const result='+collection+'.insertOne({...'+JSON.stringify(event)+',OccurredAtUtc:new Date()});print(JSON.stringify({acknowledged:result.acknowledged}));';
   assert.equal(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',write],{encoding:'utf8',timeout:15000})).acknowledged,true);
  }
  let billingAppId, billingForeignToken, billingAppName;
  if(['app-owner-startup','app-owner-policy'].includes(popupGroup)){
   stage='Isolated app account setup';
   ownedToken=await admitFree(account);
   const other=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   const login=await other.call('ordinary non-owner sign-in','POST','/api/avatar/authenticate',{username:other.username,password:other.password},undefined,true);
   billingForeignToken=login.jwtToken;
   assert.notEqual(account.avatar.id,other.avatar.id);
   const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owner+'_mongo';
   const label=execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim();
   assert.equal(label,owner);
   billingAppId='owned-app-'+require('node:crypto').randomBytes(6).toString('hex');
   billingAppName='Owned subscription app';
   const record={_id:billingAppId,Name:billingAppName,PlanId:'enterprise',Status:'active',
    OwnerAvatarIds:[account.avatar.id],Overrides:{OwnerViewEnabled:true}};
   const db='db.getSiblingDB('+JSON.stringify(owner+'_accounting')+').subscription_app_accounts';
   const setup='const result='+db+'.insertOne('+JSON.stringify(record)+');print(JSON.stringify({acknowledged:result.acknowledged}));';
   const ack=JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',setup],{encoding:'utf8',timeout:15000}));
   assert.equal(ack.acknowledged,true);
  }
  if(selectedPopups.length&&!['account-recovery','signup'].includes(popupGroup)){
   stage='explicit backend selection';assert.equal(!!api5,['web5-celestial','web5-grouped-celestial','web5-competition','web5-grouped-competition','web5-competition-pages','web5-records','web5-grouped-records','web5-search','web5-search-directory','web5-game-links','web5-grouped-game-links','web5-games-controls','web5-missions','web5-grouped-missions','web5-depth','web5-errors','web5-diff','map-geo'].includes(popupGroup),'Explicit matching backend selection');if(!api5)ownedToken=await admitFree(account);
   if(['data-search','data-search-fields','map-route-controls'].includes(popupGroup)||selectedPopups.includes('Messaging')||selectedPopups.includes('MessagingRead')||selectedPopups.includes('MessagingRealtime')||selectedPopups.includes('Chat')||selectedPopups.includes('DirectoryMessage')||selectedPopups.includes('Clan')||selectedPopups.includes('ClanMembership')||selectedPopups.includes('ClanLeave')||selectedPopups.includes('SocialGraph')){
    recipient=await createOwnedAvatar(api.href,readOwnedVerificationToken);recipientToken=await admitFree(recipient);
   }
  }
  if(['settings-preferences','settings-account-actions','settings-account-tabs','developer-subscription-handoff','settings-sessions','settings-mfa','standalone-avatar','avatar-popup','avatar-portrait','holon-designer-direct','dashboard-web4-cards','portal-shared-mobile','nft-provider-controls','nft-sale-explorer','nft-place-controls','dashboard-network','dashboard-configuration','dashboard-map','dashboard-subscription','header-web4','sidebar-web4','sidebar-grouped-account','sidebar-network','sidebar-grouped-network','web4-direct-utilities','web4-search-onode-direct','web4-avatar-search-direct','web4-onode-direct','web4-onode-providers','header-search','mfa-restart','remember-login'].includes(popupGroup))ownedToken=await admitFree(account);
  let ownedUsageWarning;
  if(popupGroup==='portal-shared-mobile'){
   stage='Prepare a real native warning for the owned subscriber';
   const settings=await account.call('enable only the owned browser usage warning','POST','/api/subscription/usage/notifications',
    {thresholds:[1],emailRequested:false,warningsEnabled:true},ownedToken);
   assert.equal(settings.warningsEnabled,true);
   assert.equal(settings.emailRequested,false);
   const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owner+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owner);
   const month=new Date().toISOString().slice(0,7);
   const id=account.avatar.id+':month:'+month;
   const bucket={_id:id,UserId:account.avatar.id,PeriodType:'month',Period:month};
   const collection='db.getSiblingDB('+JSON.stringify(owner+'_accounting')+').subscription_usage_buckets';
   const script='const result='+collection+'.updateOne({_id:'+JSON.stringify(id)+'},{$setOnInsert:{...'+JSON.stringify(bucket)+'},$set:{Requests:NumberLong("5000"),UpdatedAtUtc:new Date()}},{upsert:true});print(JSON.stringify({acknowledged:result.acknowledged}));';
   assert.equal(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',script],{encoding:'utf8',timeout:15000})).acknowledged,true);
   const response=await account.call('read the owned native usage warning','GET','/api/subscription/usage/alerts',undefined,ownedToken);
   ownedUsageWarning=response.alerts.find(alert=>alert.scope==='user'&&alert.level==='warning'&&alert.used===5000);
   assert.ok(ownedUsageWarning&&typeof ownedUsageWarning.message==='string');
  }
  if(['notifications-list','messaging-notifications'].includes(popupGroup)){
   ownedToken=await admitFree(account);
   recipient=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   recipientToken=await admitFree(recipient);
  }
  if(popupGroup==='gifts'){
   ownedToken=await admitFree(account);
   recipient=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   recipientToken=await admitFree(recipient);
  }
  const giftMessage='Owned portal gift '+require('node:crypto').randomUUID();
  const updatedUsername='portal_profile_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
  const standaloneProfileChanges={title:'Dr',firstName:'Portal Updated',lastName:'Owned Avatar',
   username:updatedUsername,email:updatedUsername+'@startup.invalid',address:'1 Isolated Portal Way'};
  const popupUsername=updatedUsername+'_popup';
  const popupProfileChanges={title:'Mx',firstName:'Popup Updated',lastName:'Owned Popup',
   username:popupUsername,email:popupUsername+'@startup.invalid',address:'2 Isolated Portal Way'};
  let profileWrites=0,portraitWrites=0;
  const portraitPng=Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGOQSJrzHwADwgIW+Sj1YQAAAABJRU5ErkJggg==','base64');
  if(['header-search','web4-search-onode-direct','web4-avatar-search-direct','sidebar-web4','sidebar-grouped-account'].includes(popupGroup))recipient=await createOwnedAvatar(api.href,readOwnedVerificationToken);
  let giftId, giftWrites=0;
  const giftHolonId=popupGroup==='gifts'?require('node:crypto').randomUUID():null;
  let ownedLogoutToken, ownedLogoutPosts=0;
  if(popupGroup==='social-graph-pages'){
   stage='Persist two owned contacts across the native message page boundary';
   earlierContact=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   const oldToken=await admitFree(earlierContact);
   const send='/api/messaging/send-message-to-avatar/'+account.avatar.id;
   assert.equal(await earlierContact.call('owned first graph message','POST',send,'Owned earlier social message',oldToken),true);
   for(let index=0;index<50;index++){
    assert.equal(await recipient.call('owned recent graph message','POST',send,'Owned recent social message '+index,recipientToken),true);
   }
  }
  if(['social-activity','social-graph-direct'].includes(popupGroup)){
   assert.equal(await recipient.call('owned social contact','POST','/api/messaging/send-message-to-avatar/'+account.avatar.id,messageText,recipientToken),true);
  }
  if(popupGroup==='messaging-read'){
   assert.equal(await recipient.call('owned incoming message','POST','/api/messaging/send-message-to-avatar/'+account.avatar.id,messageText,recipientToken),true);
   const messages=await account.call('owned incoming read','GET','/api/messaging/messages?limit=50&offset=0',undefined,ownedToken);
   const matches=messages.filter(row=>row.content===messageText&&row.fromAvatarId===recipient.avatar.id&&row.toAvatarId===account.avatar.id);
   assert.equal(matches.length,1);assert.equal(matches[0].isRead,false);incomingMessageId=matches[0].id;
   const notifications=await account.call('owned notifications read','GET','/api/messaging/notifications?limit=20&offset=0',undefined,ownedToken);
   incomingNotificationIds=notifications.filter(row=>row.avatarId===account.avatar.id&&row.isRead===false).map(row=>row.id);
   assert.ok(incomingNotificationIds.length>0);
  }
  browser=await chromium.launch({channel:'chrome',headless:true,...(['map-renderer','map-visibility','map-geonft-marker'].includes(popupGroup)?{args:['--use-gl=angle','--use-angle=swiftshader','--enable-unsafe-swiftshader']}: {})});
  context=await browser.newContext({...(popupGroup==='portal-shared-mobile'?devices['Pixel 7']:{}),serviceWorkers:'block',ignoreHTTPSErrors:true,...(['data-export','subscription-mcp','admin-app-account','nft-mint-address-native','nft-provider-controls','wallet-create','wallet-controls','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets','map-route-controls'].includes(popupGroup)?{permissions:['clipboard-read','clipboard-write']}: {})});
  if(['sidebar-grouped-account','sidebar-grouped-network','web5-grouped-game-links','web5-grouped-missions','web5-grouped-records','eggs-grouped-navigation','eggs-grouped-quests','sidebar-grouped-platform','header-grouped-sign-out','web5-grouped-inventory','web5-grouped-celestial','ai-grouped-orchestrator','web5-grouped-competition'].includes(popupGroup))await context.addInitScript(portalOrigin=>{
   if(location.origin===portalOrigin)localStorage.setItem('nav_old_menu','false');
  },origin);
  if(popupGroup==='map-renderer')await context.addInitScript(()=>{window.portalMapStyle={version:8,sources:{},layers:[{id:'background',type:'background',paint:{'background-color':'#102030'}}]};});
  const errors=[],otherServices=[],reads=[];
  const publicDocuments=['holon-designer-direct','web5-depth'].includes(popupGroup)?
   [['STARNET CLI','https://starnet.oasisomniverse.one/#cli']]:['web5-grouped-inventory','web5-grouped-celestial'].includes(popupGroup)?
   [['STARNET guide','https://starnet.oasisomniverse.one/#holons']]:[
   ['Overview','https://oasisomniverse.one/'],
   ['Documentation','https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/GETTING_STARTED_INDEX.md'],
   ['Architecture','https://oasisomniverse.one/#web5'],
   ['Flightmap','https://oasisomniverse.one/#flightmap'],
   ...(popupGroup==='sidebar-grouped-platform'?[['Publish quests on STARNET','https://starnet.oasisomniverse.one/#cli',['World','Quests']]]:[]),
   ...(groupedRecords?[['Publish an OAPP with STARNET','https://starnet.oasisomniverse.one/#cli']]:[])
  ];

  let settingsMfaWrites=0;
  let ownerSettingsWrites=0, mfaConfirmations=0, expectedMfaChallenge, expectedMfaCode;
  let heldGames;
  let gamesScopeReads=0;
  let heldChatEnd, chatRenewalTickets=0;
  let heldAdminInvoices, adminInvoiceReads=0;
  let ownedDeadletter,ownedRequeueReason,ownedRequeueCount=0;
  let ownedAdminApp, appAccountWrites=0, adminOwnerFixture;
  const storageAppId=require('node:crypto').randomUUID();
  let storageWrites=0;
  let adminGrantTarget, adminGrantPosts=0;
  if(['chat-renewal','chat-controls'].includes(popupGroup))await context.routeWebSocket(/.*/,socket=>socket.close());
  let realtimeSocketReady, realtimeTicketRequests=0, realtimeMessageId, preventRealtimeCatchup=false, releaseRealtimeCatchup;
  const realtimeCatchup=new Promise(resolve=>{releaseRealtimeCatchup=resolve;});
  const realtimeHandshake=new Promise(resolve=>{realtimeSocketReady=resolve;});
  const usesOwnedMessagingSocket=['messaging','messaging-realtime','social-activity','web4-direct-links','web4-avatar-alias','sidebar-web4','sidebar-grouped-account'].includes(popupGroup);
  if(usesOwnedMessagingSocket){
   const localSocketOrigin=proxyOrigin.replace(/^https:/,'wss:');
   proxy.on('upgrade',(request,browserSocket,browserHead)=>{
    const url=new URL(request.url,api);
    if(url.origin!==api.origin||url.pathname!=='/ws/messaging'||!url.searchParams.get('ticket')||
       [...url.searchParams.keys()].length!==1){browserSocket.destroy();return;}
    const forward=http.request(url,{headers:{...request.headers,host:api.host,'x-forwarded-proto':'https'}});
    forward.on('upgrade',(response,serverSocket,serverHead)=>{
     browserSocket.write('HTTP/1.1 101 Switching Protocols\r\n'+response.rawHeaders.reduce(
      (headers,value,index)=>headers+value+(index%2===0?': ':'\r\n'),'')+'\r\n');
     if(serverHead.length)browserSocket.write(serverHead);
     if(browserHead.length)serverSocket.write(browserHead);
     browserSocket.on('close',()=>serverSocket.destroy());
     serverSocket.on('close',()=>browserSocket.destroy());
     serverSocket.on('error',()=>browserSocket.destroy());
     browserSocket.pipe(serverSocket).pipe(browserSocket);
     realtimeSocketReady();
    });
    browserSocket.on('error',()=>forward.destroy());
    browserSocket.on('close',()=>forward.destroy());
    forward.on('response',response=>{response.resume();browserSocket.destroy();});
    forward.on('error',()=>browserSocket.destroy());
    forward.setTimeout(8000,()=>forward.destroy());
    forward.end();
   });
   await context.addInitScript(localOrigin=>{
    window.WebSocket=new Proxy(window.WebSocket,{
     construct(Socket,args){
      const target=new URL(args[0]);
      if(target.origin!=='wss://api.web4.oasisomniverse.one'||target.pathname!=='/ws/messaging')
       throw new Error('Unadmitted test WebSocket');
      return new Socket(localOrigin+target.pathname+target.search,...args.slice(1));
     }
    });
   },localSocketOrigin);
  }
  await context.route('**/*',async route=>{
   try {
   const request=route.request(),url=new URL(request.url());
   if(popupGroup==='nft-mint-external-native'&&request.method()==='GET'&&url.href===mintFixture.externalMetadata)return route.continue();
   if(popupGroup==='nft-sale-explorer'){
    if(url.origin==='https://explorer.solana.com'&&request.method()==='GET'){
     if(!request.isNavigationRequest()||url.pathname==='/tx/5nNtjezQMYBHvgSQmoRmJPiXGsPAWmJPoGSa64xanqrauogiVzFyGQhKeFataHGXq51jR2hjbzNTkPUpP787HAmL')return route.continue();
    }
    if(url.origin==='https://api.mainnet-beta.solana.com'&&request.method()==='POST'){
     const rpc=request.postDataJSON(),calls=Array.isArray(rpc)?rpc:[rpc];
     if(calls.every(call=>['getTransaction','getSignatureStatuses','getSlot','getVersion','getBlockTime','getAccountInfo'].includes(call?.method)))return route.continue();
    }
   }

   if(popupGroup==='nft-provider-controls'&&request.method()==='GET'&&
      (url.origin==='https://github.com'&&url.pathname==='/NextGenSoftwareUK/OASIS/tree/master/OASIS%20Omniverse'||url.origin==='https://github.githubassets.com'))return route.continue();
   if(popupGroup==='subscription-mcp'&&request.method()==='GET'&&request.isNavigationRequest()){
    const overview=['https://www.oasisweb4.com','https://oasisweb4.com'].includes(url.origin)&&/^\/products\/mcp(?:\.html)?\/?$/.test(url.pathname);
    const reference=url.origin==='https://github.com'&&url.pathname==='/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/API%20Documentation/WEB6/WEB6_MCP_Tool_Reference.md';
    if(overview||reference)return route.continue();
   }
   if(popupGroup==='settings-preferences'&&request.method()==='GET'&&request.isNavigationRequest()&&
     url.origin==='https://www.nextgenworld.co.uk'&&url.pathname==='/')return route.continue();
   if(['sidebar-legacy-platform','sidebar-grouped-platform','web5-grouped-inventory','web5-grouped-celestial','web5-grouped-records','holon-designer-direct','web5-depth'].includes(popupGroup)&&request.isNavigationRequest()&&request.method()==='GET'&&
      publicDocuments.some(([,link])=>{
       const target=new URL(link);
       const publicHost=url.origin===target.origin||target.hostname==='oasisomniverse.one'&&url.origin==='https://www.oasisomniverse.one';
       return publicHost&&url.pathname===target.pathname;
      }))return route.continue();

   if(url.origin==='https://api.web4.oasisomniverse.one'){
    if(['header-sign-out','header-grouped-sign-out'].includes(popupGroup)&&request.method()==='POST'&&url.pathname==='/api/avatar/revoke-token'){
     const token=request.postDataJSON()?.token;
     assert.ok(ownedLogoutToken&&token===ownedLogoutToken,'Revoke request must use the browser-owned refresh credential.');
     assert.equal(++ownedLogoutPosts,1);
     return route.continue({url:proxyOrigin+url.pathname});
    }
    if(popupGroup==='avatar-portrait'&&request.method()==='POST'&&url.pathname==='/api/avatar/upload-avatar-portrait'){
     const body=request.postDataJSON();
     assert.equal(++portraitWrites,1);
     assert.equal(body.avatarId,account.avatar.id);
     assert.equal(body.username,account.username);
     assert.equal(body.imageBase64,portraitPng.toString('base64'));
     return route.continue({url:proxyOrigin+url.pathname});
    }
    if(['standalone-avatar','avatar-popup'].includes(popupGroup)&&request.method()==='PATCH'&&url.pathname==='/api/avatar/profile'){
     const body=request.postDataJSON();
     assert.equal(++profileWrites,1);
     assert.deepEqual(body.changes,popupGroup==='avatar-popup'?popupProfileChanges:standaloneProfileChanges);
     assert.ok(body.avatarRevision?.versionId&&body.detailRevision?.versionId&&body.providerType);
     return route.continue({url:proxyOrigin+url.pathname});
    }
    if(popupGroup==='gifts'&&request.method()==='POST'&&url.pathname.startsWith('/api/gifts/')){
     const allowed=['/api/gifts/send-gift/'+recipient.avatar.id,'/api/gifts/receive-gift/'+giftId,'/api/gifts/open-gift/'+giftId];
     assert.equal(url.pathname,allowed[giftWrites++]);
     if(giftWrites===1){
      assert.deepEqual(Object.fromEntries(url.searchParams),{giftType:'Custom',message:giftMessage});
      assert.equal(url.searchParams.size,2);
      assert.deepEqual(request.postDataJSON(),{holonId:giftHolonId});
     }else{
      assert.ok(giftId);
      assert.equal(url.search,'');
     }
     return route.continue({url:proxyOrigin+url.pathname+url.search});
    }
    if(popupGroup==='admin-plan-grant'&&request.method()==='POST'&&url.pathname==='/api/subscription/admin/plan-grant'){
     assert.equal(++adminGrantPosts,1);
     const grant=request.postDataJSON();
     assert.equal(grant.userId,adminGrantTarget.avatar.id);
     assert.equal(grant.planId,'bronze');
     assert.equal(grant.reason,'Owned isolated plan-grant verification');
     return route.continue({url:proxyOrigin+url.pathname});
    }
    if(['subscription-app-switch','subscription-app-billing-retry'].includes(popupGroup)&&request.method()==='POST'&&url.pathname.startsWith('/api/subscription/app-owner/')){
     const appRoot='/api/subscription/app-owner/'+appSwitchFixture.ids[1];
     if(url.pathname===appRoot+'/payg'){
      assert.equal(++appSwitchFixture.optOutWrites,1);
      assert.equal(request.postDataJSON().enabled,false);
      return route.continue({url:proxyOrigin+url.pathname});
     }
     if(url.pathname===appRoot+'/payg/pay-now'){
      const posted=request.postDataJSON();
      const attempt=++appSwitchFixture.noChargeRequests;
      assert.ok(appSwitchFixture.confirmedEmptyMonth);
      assert.equal(posted.month,appSwitchFixture.confirmedEmptyMonth);
      if(popupGroup==='subscription-app-billing-retry'&&attempt===1){
       appSwitchFixture.originalRequest=posted;
       const native=await route.fetch({url:proxyOrigin+url.pathname});
       assert.equal(native.status(),200);
       const raw=await native.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
       assert.equal(body.isError,false);
       assert.equal(body.result.appId,appSwitchFixture.ids[1]);
       assert.equal(body.result.noCharges,true);
       assert.equal(body.result.statement??null,null);
       return route.abort('failed');
      }
      if(popupGroup==='subscription-app-billing-retry'){
       assert.equal(attempt,2);
       assert.deepEqual(posted,appSwitchFixture.originalRequest);
      }else assert.equal(attempt,1);
      return route.continue({url:proxyOrigin+url.pathname});
     }
     assert.equal(url.pathname,appRoot+'/settings');
     assert.equal(++appSwitchFixture.writes,1);
     assert.equal(request.postDataJSON().warningsEnabled,false);
     return route.continue({url:proxyOrigin+url.pathname});
    }
    if(popupGroup==='admin-usage-owner'&&request.method()==='POST'&&url.pathname.startsWith('/api/subscription/admin/app-accounts')){
     const setup=adminOwnerFixture;
     assert.equal(url.pathname,'/api/subscription/admin/app-accounts/'+setup.id+'/owners');
     assert.equal(++setup.ownerWrites,1);
     assert.deepEqual(request.postDataJSON(),{ownerAvatarIds:[setup.user.avatar.id],reason:setup.reason});
     return route.continue({url:proxyOrigin+url.pathname});
    }
    if(popupGroup==='admin-app-account'&&request.method()==='POST'&&url.pathname.startsWith('/api/subscription/admin/app-accounts')){
     const body=request.postDataJSON();
     const endpoint='/api/subscription/admin/app-accounts';
     if(++appAccountWrites===1){
      assert.equal(url.pathname,endpoint);
      assert.equal(body.appId,ownedAdminApp);
      assert.equal(body.planId,'enterprise');
     }else if(appAccountWrites===2){
      assert.equal(url.pathname,endpoint+'/'+ownedAdminApp);
      assert.deepEqual(body,{planId:'gold',pooledQuota:true,perUserPlanId:'bronze',reason:'Owned isolated app account edit'});
     }else{
      assert.equal(appAccountWrites,3);
      assert.equal(url.pathname,endpoint+'/'+ownedAdminApp);
      assert.equal(body.status,'disabled');
     }
     return route.continue({url:proxyOrigin+url.pathname});
    }
    if(popupGroup==='admin-renewal'&&request.method()==='GET'&&url.pathname==='/api/subscription/admin/invoices'){
     assert.equal(++adminInvoiceReads,1,'One isolated invoice read');
     const response=await route.fetch({url:proxyOrigin+url.pathname+url.search});
     const body=await response.json();
     assert.equal(response.status(),200);
     assert.equal(body.isError,false);
     assert.ok(Array.isArray(body.result.items));
     heldAdminInvoices.acknowledge(body.result.items.length);
     await heldAdminInvoices.release;
     return route.fulfill({response});
    }
    if(popupGroup==='wallet-dashboard'&&request.method()==='GET'&&url.pathname==='/api/wallet/current-avatar/summary'){
     walletSummaryRequests++;
     if(!walletSummaryHeld){
      walletSummaryHeld=true;heldWalletOperation=request.headers()['idempotency-key'];
      const actual=await route.fetch({url:proxyOrigin+url.pathname+url.search});
      const raw=await actual.json();assert.equal(actual.status(),200);assert.equal(raw.isError,false);assert.equal(raw.result.count,0,'Real initial native summary');
      walletSummaryReadyResolve();
      await walletSummaryRelease;
      return route.fulfill({response:actual});
     }
    }
    const mutation=request.method()!=='GET'&&request.method()!=='OPTIONS';
    if(popupGroup==='messaging-notifications'&&request.method()==='POST'){
     if(url.pathname==='/api/messaging/mark-messages-read'){
      assert.equal(++markedMessages,1);
      assert.deepEqual(request.postDataJSON().slice().sort(),expectedPanelMessageIds);
      return route.continue({url:proxyOrigin+url.pathname});
     }
     if(url.pathname==='/api/messaging/mark-notifications-read'){
      assert.equal(++markedNotifications,1);
      assert.deepEqual(request.postDataJSON().slice().sort(),incomingNotificationIds);
      return route.continue({url:proxyOrigin+url.pathname});
     }
    }
    let ownedOperation=false;
    if(popupGroup==='admin-read-tabs'&&request.method()==='POST'&&url.pathname==='/api/subscription/admin/outboxes/requeue'){
     const data=request.postDataJSON();
     assert.equal(++ownedRequeueCount,1);
     assert.ok(ownedDeadletter&&ownedRequeueReason);
     assert.equal(data.operationId,ownedDeadletter);
     assert.equal(data.service,'WEB6');
     assert.equal(data.reason,ownedRequeueReason);
     assert.match(data.actionId,/^[0-9a-f-]{36}$/);
     ownedOperation=true;
    }
    if(popupGroup==='settings-sessions'&&request.method()==='POST'&&url.pathname.startsWith('/api/avatar/'+account.avatar.id+'/sessions/logout')){
     const f=settingsSessionFixture;
     const prefix='/api/avatar/'+account.avatar.id+'/sessions/';
     const seq=++f.writes;
     assert.equal(url.pathname,prefix+(seq===1?'logout':'logout-all'));
     assert.ok(seq<=2);
     if(seq===1)assert.deepEqual(request.postDataJSON(),[f.firstId]);
     else assert.equal(request.postData(),null);
     ownedOperation=true;
    }
    if(['nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'].includes(popupGroup)&&request.method()==='POST'&&url.pathname==='/api/nft/mint-nft'){
     const body=request.postDataJSON();
     const recipient=mintFixture.recipients[mintFixture.writes++];
     assert.ok(recipient);
     assert.equal(body.title,mintFixture.title+' '+recipient.method);
     assert.equal(body.onChainProvider,'SolanaOASIS');
     assert.equal(body.offChainProvider,'MongoDBOASIS');
     assert.equal(body.nftOffChainMetaType,mintFixture.externalMetadata?'ExternalJSONURL':'OASIS');
     if(mintFixture.externalMetadata)assert.equal(body.jSONMetaDataURL,mintFixture.externalMetadata);
     if(mintFixture.onChainMetadata)assert.equal(body.storeNFTMetaDataOnChain,true);
     assert.equal(body.nftStandardType,'SPL');
     assert.equal(body.numberToMint,1);
     if(mintFixture.collection){
      assert.equal(body.collectionPublicKey,mintFixture.collection);
      assert.equal(body.waitTillNFTVerified,true);
      assert.equal(body.waitForNFTToVerifyInSeconds,40);
      assert.equal(body.attemptToVerifyEveryXSeconds,2);
     }
     assert.deepEqual([body.waitTillNFTMinted,body.waitForNFTToMintInSeconds,body.attemptToMintEveryXSeconds],[true,45,2]);
     assert.deepEqual([body.waitTillNFTSent,body.waitForNFTToSendInSeconds,body.attemptToSendEveryXSeconds],[true,50,3]);
     assert.equal(body.sendToAddressAfterMinting,recipient.method==='address'?recipient.address:'');
     assert.equal(body.sendToAvatarAfterMintingId,['none','id'].includes(recipient.method)?account.avatar.id:'');
     assert.equal(body.sendToAvatarAfterMintingUsername,recipient.method==='username'?recipient.value:'');
     assert.equal(body.sendToAvatarAfterMintingEmail,recipient.method==='email'?recipient.value:'');
     assert.equal(body.collectionPublicKey,mintFixture.collection||'');
     ownedOperation=true;
    }
    if(['nft-transfer-native','nft-transfer-wallet-native'].includes(popupGroup)&&request.method()==='POST'&&url.pathname==='/api/nft/send-nft'){
     const item=nftNative.tokens[nftNative.transfers++];
     assert.ok(item);
     assert.deepEqual(request.postDataJSON(),{tokenAddress:item.mint,tokenId:item.mint,fromWalletAddress:nftNative.sender,
      fromProvider:'SolanaOASIS',toProvider:'SolanaOASIS',amount:1,memoText:'Owned OPORTAL '+item.method,
      ...(item.method==='wallet'?{toWalletAddress:nftNative.target}:{toAvatarUsername:nftNative.username})});
     ownedOperation=true;
    }
    if(popupGroup==='nft-place-controls'&&request.method()==='POST'&&url.pathname==='/api/nft/place-geo-nft'){
     assert.equal(++geoPlacementWrites,1);
     assert.deepEqual(request.postDataJSON(),geoPlacementRequest);
     ownedOperation=true;
    }
    if(popupGroup==='web4-onode-lifecycle'&&request.method()==='POST'&&url.pathname==='/api/v1/onode/commands'){
     const calls=[['Start','all'],['Restart','all'],['Stop','all'],['Start','web4'],['Restart','web4'],['Stop','web4']];
     const [command,service]=calls[ownedLifecycle.commandIndex++];
     assert.deepEqual(request.postDataJSON(),{targetNodeId:ownedLifecycle.node,command,service,payload:null});
     ownedOperation=true;
    }
    if(popupGroup==='web4-onode-providers'&&request.method()==='PUT'){
     const action=['enable','priority','priority','disable'][onodeProviderWrites++];
     assert.ok(action);
     assert.equal(url.pathname,'/api/v1/onode/providers/SQLLiteDBOASIS/'+action);
     assert.equal(url.searchParams.get('role'),'replication');
     assert.match(url.searchParams.get('expectedRevision')||'',/^[a-f0-9]{64}$/);
     if(action==='priority')assert.deepEqual(request.postDataJSON(),{priority:onodeProviderWrites-1});
     else assert.equal(request.postData(),null);
     ownedOperation=true;
    }
    if(popupGroup==='hyperdrive-app-storage'&&['PUT','DELETE'].includes(request.method())&&url.pathname==='/api/settings/holon-storage-policy'){
     const selected=++storageWrites;
     assert.ok(selected<=3);
     assert.equal(url.searchParams.get('applicationId'),selected===1?null:storageAppId);
     if(selected===3){assert.equal(request.method(),'DELETE');assert.equal(request.postData(),null);}
     else {
      assert.equal(request.method(),'PUT');
      assert.deepEqual(request.postDataJSON(),{schemaVersion:1,mode:selected===1?'Virtual':'Hybrid',readCache:'None',maximumCacheBytes:0,maximumCacheAgeSeconds:0,materializeOnExplicitSave:selected===2});
     }
     ownedOperation=true;
    }
    if(popupGroup==='hyperdrive-refresh' && request.method()==='PUT' && url.pathname.toLowerCase()==='/api/settings/hyperdrive-settings'){
     assert.equal(++hyperDriveWrites,1);
     assert.deepEqual(request.postDataJSON(),hyperDrivePreferences);
     ownedOperation=true;
    }
    if(popupGroup==='subscription-warning-preferences'&&request.method()==='POST'&&url.pathname==='/api/subscription/usage/notifications'){
     assert.deepEqual(request.postDataJSON(),{thresholds:[67,91],emailRequested:false,warningsEnabled:false});
     ownedOperation=true;
    }
    if(popupGroup==='subscription-personal-overage-retry'&&request.method()==='POST'&&url.pathname==='/api/subscription/overages/pay-now'){
     assert.ok(personalBillingMonth);
     const requestBody=request.postDataJSON();
     assert.deepEqual(Object.keys(requestBody).sort(),['billingRequestId','month']);
     assert.equal(requestBody.month,personalBillingMonth);
     assert.match(requestBody.billingRequestId,/^[0-9a-f-]{36}$/i);
     if(++personalBillingRetries===1){
      originalPersonalBillingRequest=requestBody;
      const native=await route.fetch({url:proxyOrigin+url.pathname});
      assert.equal(native.status(),200);
      const body=await native.json();
      assert.equal(body.isError,false);
      assert.equal(body.noCharges,true);
      assert.equal(body.statement??null,null);
      return route.abort('failed');
     }
     assert.equal(personalBillingRetries,2);
     assert.deepEqual(requestBody,originalPersonalBillingRequest);
     return route.continue({url:proxyOrigin+url.pathname});
    }
    if(popupGroup==='subscription-usage-opt-out'){
     const path=url.pathname.toLowerCase();
     if(request.method()==='GET'&&path==='/api/subscription/overages/prices'){
      optOutFailedPricing++;
      return route.abort('failed');
     }
     if(request.method()==='POST'&&path==='/api/subscription/toggle-pay-as-you-go'){
      assert.equal(++optOutWrites,1);
      assert.deepEqual(request.postDataJSON(),{enabled:false});
      ownedOperation=true;
     }
    }
    if(popupGroup==='security-history'&&request.method()==='POST'){
     if(url.pathname.toLowerCase()==='/api/avatar/holon-seal'){
      assert.deepEqual(request.postDataJSON(),{enabled:true});ownedOperation=true;
     }
     if(url.pathname.toLowerCase()==='/api/avatar/version-purge'){
      const policy=request.postDataJSON();
      assert.equal(policy.enabled,false);assert.ok([null,31].includes(policy.days));ownedOperation=true;
     }
    }
    if(popupGroup==='checkout-unavailable'&&request.method()==='POST'&&
     url.pathname.toLowerCase()==='/api/subscription/checkout/operations/'+checkoutOperation+'/reconcile') ownedOperation=true;
    if(popupGroup==='app-owner-startup'&&request.method()==='POST'&&url.pathname==='/api/subscription/app-owner/'+billingAppId+'/settings'){
     assert.equal(++ownerSettingsWrites,1,'Exactly one settings save from the browser');
     assert.deepEqual(request.postDataJSON(),{ownerViewEnabled:false,warningsEnabled:false,accessLogEnabled:true,sealedHistoryEnabled:true,versionPurgeEnabled:false,versionPurgeDays:37});
     ownedOperation=true;
    }
    if(selectedPopups.includes('Clan')){
     if(request.method()==='POST'&&url.pathname==='/api/clan'){
      assert.equal(++clanCreates,1);assert.deepEqual(request.postDataJSON(),{name:clanName,description:'Owned clan journey'});ownedOperation=true;
     }else if(request.method()==='PUT'&&clanId&&url.pathname==='/api/clan/'+clanId){
      assert.equal(++clanUpdates,1);assert.deepEqual(request.postDataJSON(),{name:clanName+' edited',description:'Edited clan journey'});ownedOperation=true;
     }else if(request.method()==='POST'&&clanId&&url.pathname==='/api/clan/'+clanId+'/members/'+recipient.avatar.id){assert.equal(++clanMembers,1);ownedOperation=true;
     }else if(request.method()==='DELETE'&&clanId&&url.pathname==='/api/clan/'+clanId){assert.equal(++clanDeletes,1);ownedOperation=true;}
    }
    if(selectedPopups.includes('Chat')&&request.method()==='POST'){
     if(url.pathname==='/api/chat/start-new-chat-session'){
      assert.equal(++chatStarts,1);assert.deepEqual(request.postDataJSON(),[account.avatar.id,recipient.avatar.id]);ownedOperation=true;
     }else if(chatId&&url.pathname==='/api/chat/send-message/'+chatId){
      assert.equal(++chatSends,1);assert.equal(request.postDataJSON(),messageText);ownedOperation=true;
     }else if(chatId&&url.pathname==='/api/chat/end-chat-session/'+chatId){assert.equal(++chatEnds,1);ownedOperation=true;}
    }
    if(popupGroup==='messaging-read'&&request.method()==='POST'){
     if(url.pathname==='/api/messaging/mark-messages-read'){
      assert.equal(++markedMessages,1);assert.deepEqual(request.postDataJSON(),[incomingMessageId]);ownedOperation=true;
     }else if(url.pathname==='/api/messaging/mark-notifications-read'){
      assert.equal(++markedNotifications,1);assert.deepEqual([...request.postDataJSON()].sort(),[...incomingNotificationIds].sort());ownedOperation=true;
     }
    }
    if(popupGroup==='files-write'){
     if(request.method()==='POST'&&url.pathname==='/api/files/upload-file'){
      assert.equal(++fileUploads,1,'One explicit owned upload');assert.equal(request.postDataJSON(),fileBytes.toString('base64'));
      assert.equal(url.searchParams.get('fileName'),fileDisplayName);assert.equal(url.searchParams.get('description'),'Owned file roundtrip');ownedOperation=true;
     }else if(request.method()==='DELETE'&&fileId&&url.pathname==='/api/files/delete-file/'+fileId){
      assert.equal(++fileDeletes,1,'One explicit owned file delete');ownedOperation=true;
     }
    }
    if(['map-route','map-route-controls'].includes(popupGroup)){
     if(request.method()==='POST'&&url.pathname==='/api/map/routes'){
      assert.equal(++routeCreates,1,'One explicit owned GPX publication');const body=request.postDataJSON();
      routeId=body.route.id;assert.match(routeId,/^[0-9a-f-]{36}$/i);
      assert.equal(body.route.sourceApp,'Our World');assert.equal(body.route.sourceRouteId,'owned-walk');
      assert.equal(body.route.isPublic,false);assert.equal(body.route.segments.length,1);assert.equal(body.route.segments[0].length,2);
      assert.equal(body.route.segments[0][0].utc,'2026-11-21T10:00:00.1234567Z');
      assert.equal(Object.keys(body.expectedRevisions).length,2);assert.ok(Object.values(body.expectedRevisions).every(v=>v===null));ownedOperation=true;
     }else if(request.method()==='PUT'&&routeId&&url.pathname==='/api/map/routes/'+routeId+'/access'){
      assert.ok(++routeUpdates<=(popupGroup==='map-route-controls'?2:1),'Only explicit owned route changes');const body=request.postDataJSON();
      assert.equal(body.name,'Renamed owned walk');assert.equal(body.isPublic,routeUpdates===2);
      assert.equal(body.providerType,'MongoDBOASIS');assert.equal(Object.keys(body.expectedRevisions).length,2);ownedOperation=true;
     }
    }
    if(popupGroup==='data-children'&&request.method()==='POST'&&url.pathname==='/api/data/load-holons-for-parent'){
     const allowed=[account.avatar.id,dataParentId];
     assert.deepEqual(request.postDataJSON(),{id:allowed[dataReads++],holonType:'All',loadChildren:false,recursive:false});
     assert.ok(dataReads<=allowed.length);ownedOperation=true;
    }
    if(popupGroup==='data-export'&&request.method()==='POST'&&url.pathname==='/api/data/load-holons-for-parent'){
     assert.equal(++dataReads,1,'One real loaded-record browse; actions do not refetch');
     assert.deepEqual(request.postDataJSON(),{id:account.avatar.id,holonType:'All',loadChildren:false,recursive:false});ownedOperation=true;
    }
    if(['data-search','data-search-fields'].includes(popupGroup)&&request.method()==='POST'){
     if(url.pathname==='/api/data/load-holons-for-parent'){
      assert.equal(++dataReads,1,'Only initial Data browse');assert.equal(request.postDataJSON().id,account.avatar.id);ownedOperation=true;
     }else if(url.pathname==='/api/search'){
      const byField=popupGroup==='data-search-fields';
      assert.ok(++dataSearchRequests<=(byField?2:3),'Bounded Data search queries');
      const body=request.postDataJSON();assert.equal(body.searchOnlyForCurrentAvatar,true);assert.equal(body.avatarId,undefined);
      assert.equal(body.recursive,false);assert.equal(body.searchGroups[0].searchQuery,dataName);
      if(byField){
       const flags=body.searchGroups[0].holonSearchParams;
       assert.equal(flags.searchAllFields,false);
       assert.equal(flags.name,dataSearchRequests===1);
       assert.equal(flags.description,dataSearchRequests===2);
       assert.equal(flags.metaData,false);
      }else{
       if(dataSearchRequests===1)assert.deepEqual(body.filterByMetaData,{category:'nature'});
       else assert.equal(body.filterByMetaData,undefined,'Hidden stale metadata cannot filter the search');
       if(dataSearchRequests===3)assert.equal(body.metaKeyValuePairMatchMode,2147483647,'Actual provider validation rejects the undefined mode');
      }
      ownedOperation=true;
     }
    }
    if(['data-crud','data-edit','data-controls','data-offchain'].includes(popupGroup)){
     if(request.method()==='POST'&&url.pathname==='/api/data/load-holons-for-parent'){
      assert.ok(++dataReads<=(popupGroup==='data-controls'?8:4),'Bounded actual Data browse');
      const body=request.postDataJSON();
      const expected={id:account.avatar.id,holonType:'All',loadChildren:false,recursive:false};
      if(popupGroup==='data-controls'&&body.providerType)expected.providerType='MongoDBOASIS';
      assert.deepEqual(body,expected);ownedOperation=true;
     }else if(request.method()==='POST'&&url.pathname==='/api/data/save-holon'){
      ++holonSaves;const body=request.postDataJSON();
      assert.equal(body.holon.parentHolonId,account.avatar.id);assert.equal(body.saveChildren,false);
      if(holonSaves===1){
       assert.equal(body.holon.name,dataName);assert.equal(body.holon.description,'Owned create read delete journey');
       if(['data-controls','data-offchain'].includes(popupGroup)){
        assert.equal(body.providerType,'MongoDBOASIS');
        assert.equal(body.holon.holonType,36);
       }else assert.ok(!body.providerType||body.providerType==='Default','Use actual default provider');
       if(popupGroup==='data-offchain'){
        assert.equal(body.autoFailOverMode,'OFF');
        assert.equal(body.autoReplicationMode,'OFF');
        assert.equal(body.autoLoadBalanceMode,'OFF');
       }
      }else{
       assert.equal(popupGroup,'data-edit');assert.equal(holonSaves,2,'One explicit owned update');
       assert.equal(body.holon.id,savedHolonId);assert.equal(body.holon.name,dataName+' edited');
       assert.equal(body.holon.description,'Updated through detail form');assert.equal(body.providerType,'MongoDBOASIS');
       assert.deepEqual(Object.keys(body.expectedRevisions),[savedHolonId]);assert.match(body.expectedRevisions[savedHolonId],/^[0-9a-f-]{36}$/i);
       assert.equal(body.recursive,false);
      }
      assert.match(body.operationId,/^[0-9a-f-]{36}$/i);ownedOperation=true;
     }else if(request.method()==='POST'&&url.pathname==='/api/data/load-holon'){
      assert.ok(++pointReads<=(popupGroup==='data-edit'?2:1),'Bounded actual point reads');
      const body=request.postDataJSON();
      assert.equal(body.id,savedHolonId);
      if(['data-controls','data-offchain'].includes(popupGroup))assert.equal(body.providerType,'MongoDBOASIS');
      ownedOperation=true;
     }else if(request.method()==='DELETE'&&url.pathname==='/api/data/delete-holon'){
      assert.equal(++holonDeletes,1,'One explicit owned deletion');const body=request.postDataJSON();
      assert.equal(body.id,savedHolonId);assert.equal(body.softDelete,false);
      assert.equal(body.providerType,'MongoDBOASIS');assert.deepEqual(Object.keys(body.expectedRevisions),[savedHolonId]);
      assert.match(body.expectedRevisions[savedHolonId],/^[0-9a-f-]{36}$/i);ownedOperation=true;
     }
    }
    if(popupGroup==='signup'&&request.method()==='POST'){
     if(url.pathname==='/api/avatar/register'){
      assert.equal(++signupRegistrations,1);const body=request.postDataJSON();
      assert.deepEqual(body,{firstName:'Owned',lastName:'Signup',username:signupName,email:signupName+'@startup.invalid',password:signupPassword,confirmPassword:signupPassword,acceptTerms:true,avatarType:'User'});ownedOperation=true;
     }else if(url.pathname==='/api/avatar/verify-email'){
      assert.equal(++signupVerifications,1);assert.deepEqual(request.postDataJSON(),{token:signupToken});ownedOperation=true;
     }
    }
    if(popupGroup==='eggs-populated'&&request.method()==='POST'&&eggHatchId&&url.pathname==='/api/eggs/hatch/'+eggHatchId){
     assert.equal(++eggHatches,1,'One explicit owned UI hatch');assert.equal(request.postData(),null);ownedOperation=true;
    }
    if(popupGroup==='wallet-native-transfer'&&request.method()==='POST'&&url.pathname==='/api/wallet/send-token'){
     assert.equal(++walletTransferWrites,1);
     assert.deepEqual(request.postDataJSON(),walletTransferRequest);
     ownedOperation=true;
    }
    if(['wallet-create','wallet-controls','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets','wallet-dashboard'].includes(popupGroup)&&request.method()==='POST'&&url.pathname==='/api/wallet/avatar/'+account.avatar.id+'/create-wallet'){
     assert.equal(++walletCreates,1,'One explicit owned wallet creation');
     assert.deepEqual(request.postDataJSON(),{name:'Solana wallet',walletProviderType:'SolanaOASIS',generateKeyPair:true,isDefaultWallet:['wallet-controls','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets'].includes(popupGroup)});ownedOperation=true;
    }
    if(popupGroup==='clan-leave'&&request.method()==='DELETE'&&clanId&&url.pathname==='/api/clan/'+clanId+'/members/'+account.avatar.id){
     assert.equal(++clanMemberRemovals,1,'One explicit authenticated self leave');ownedOperation=true;
    }
    if(popupGroup==='clan-membership'&&request.method()==='DELETE'&&clanId&&url.pathname==='/api/clan/'+clanId+'/members/'+recipient.avatar.id){
     assert.equal(++clanMemberRemovals,1,'One explicit owner member removal');ownedOperation=true;
    }
    if(popupGroup==='map-purpose'&&request.method()==='POST'&&url.pathname==='/api/map/visit/'+mapRendererRecordId){
     assert.equal(request.postDataJSON(),'Walking');assert.equal(url.search,'');assert.equal(visitWrites++,0,'One actual SDK purpose visit');ownedOperation=true;
    }
    if(popupGroup==='map-visit'&&request.method()==='POST'&&url.pathname==='/api/map/visit/'+mapRendererRecordId){
     assert.equal(request.postData(),null,'Existing UI sends no optional purpose');assert.equal(visitWrites++,0,'One explicit map visit');ownedOperation=true;
    }
    if(popupGroup==='map-search'&&request.method()==='POST'&&url.pathname==='/api/map/search'){
     assert.ok(expectedMapSearchQuery);assert.ok(++mapSearchRequestCount<=2);
     assert.deepEqual(request.postDataJSON(),{query:expectedMapSearchQuery,type:'Custom',latitude:46.98,longitude:8.25,radiusKm:5});
     ownedOperation=true;
    }
    if(popupGroup==='map-places'&&request.method()==='POST'&&url.pathname==='/api/places/observe'){
     assert.ok(expectedPlaceObservation,'Only an explicit owned visit intent');assert.deepEqual(request.postDataJSON(),expectedPlaceObservation);
     const maximum=process.env.OASIS_STARTUP_PLACES_OLDER==='true'?101:3;
     assert.ok(++placeObservationCount<=maximum,'Bounded native visit sequence');
     const headers=request.headers();assert.match(headers['idempotency-key'],/^[0-9a-f-]{36}$/i);assert.equal(headers['x-cosmic-operation-id'],headers['idempotency-key']);ownedOperation=true;
    }
    if(['onet','onet-peer-controls'].includes(popupGroup)&&request.method()==='POST'&&url.pathname.startsWith('/api/v1/onet/')){
     const actions=popupGroup==='onet-peer-controls'?['start','stop','connect','disconnect','broadcast']:['start','stop'];
     assert.ok(actions.some(action=>url.pathname==='/api/v1/onet/network/'+action),'Only owned local ONET writes');
     assert.equal(onetWrites[url.pathname]=(onetWrites[url.pathname]||0)+1,1,'One explicit lifecycle command');ownedOperation=true;
    }
    if(popupGroup==='web5-diff'&&request.method()==='GET'&&url.pathname.startsWith('/api/data/holon-seal/verify/')){
     const id=url.pathname.split('/').pop();assert.ok(diffStoredIds.includes(id),'Seal read uses returned stored identity');assert.ok(diffSealReads.filter(previous=>previous===id).length<2,'At most one seal read per selected version and comparison');diffSealReads.push(id);
    }
    if(popupGroup==='provider-migration'&&request.method()==='POST'){
     const body=request.postDataJSON();
     if(url.pathname==='/api/data/load-holon'){
      assert.equal(body.id,migrationRootId);assert.equal(body.loadChildren,false);assert.equal(body.recursive,false);
      assert.ok(Object.hasOwn(migrationReads,body.providerType));assert.equal(++migrationReads[body.providerType],1);ownedOperation=true;
     }else if(url.pathname==='/api/data/copy-holon'){
      assert.equal(++migrationCopies,1);assert.deepEqual(body,{holonId:migrationRootId,sourceProvider:'MongoDBOASIS',destinationProvider:'SQLLiteDBOASIS'});ownedOperation=true;
     }
    }
    if(popupGroup==='settings-account-actions'&&request.method()==='POST'&&url.pathname==='/api/avatar/forgot-password'){
     assert.equal(++recoveryRequests.forgot,1);
     assert.deepEqual(request.postDataJSON(),{email:account.username+'@startup.invalid',returnUrl:origin+'/reset-password.html'});
     ownedOperation=true;
    }
    if(['account-recovery','inline-reset'].includes(popupGroup)&&request.method()==='POST'){
     if(url.pathname==='/api/avatar/forgot-password'){
      assert.equal(++recoveryRequests.forgot,1);assert.deepEqual(request.postDataJSON(),{email:account.username+'@startup.invalid',returnUrl:origin+'/reset-password.html'});ownedOperation=true;
     }else if(url.pathname==='/api/avatar/reset-password'){
      assert.equal(++recoveryRequests.reset,1);
      assert.deepEqual(request.postDataJSON(),{token:recoveryToken,newPassword:recoveryPassword,confirmNewPassword:recoveryPassword});ownedOperation=true;
     }else if(url.pathname==='/api/avatar/authenticate'){
      assert.equal(++recoveryRequests.login,1);assert.equal(request.postDataJSON().username,account.username);
      assert.equal(request.postDataJSON().password,recoveryPassword);ownedOperation=true;
     }
    }
    if(popupGroup==='messaging'&&request.method()==='POST'&&url.pathname==='/api/messaging/send'){
     const body=request.postDataJSON();
     if(directBeforeRetry)directRetryId=body.id;
     else{
      assert.equal(++sentMessage,1,'One explicit owned message Retry');
      assert.equal(body.id,directRetryId);
     }
     assert.match(body.id,/^[a-f0-9-]{36}$/i);
     assert.equal(body.toAvatarId,recipient.avatar.id);
     assert.equal(body.content,messageText);
     ownedOperation=true;
    }
    if((selectedPopups.length||popupGroup==='dashboard-web4')&&request.method()==='POST'){
     if((selectedPopups.includes('Data')||popupGroup==='dashboard-web4')&&url.pathname==='/api/data/load-holons-for-parent'){
      assert.equal(++dataReads,1,'One actual Data browse');
      assert.deepEqual(request.postDataJSON(),{id:account.avatar.id,holonType:'All',loadChildren:false,recursive:false});
      ownedOperation=true;
     }else if((selectedPopups.includes('Messaging')||selectedPopups.includes('DirectoryMessage'))&&url.pathname==='/api/messaging/send-message-to-avatar/'+recipient.avatar.id){
      assert.equal(++sentMessage,1,'One explicit owned message send');
      assert.equal(request.postDataJSON(),messageText);ownedOperation=true;
     }
    }
    if(usesOwnedMessagingSocket&&request.method()==='POST'&&url.pathname==='/api/messaging/realtime-ticket'){
     const ticketLimit=popupGroup==='messaging-realtime'?2:4;
     assert.ok(++realtimeTicketRequests<=ticketLimit,'Bounded isolated ticket requests');ownedOperation=true;
    }
    if(popupGroup==='messaging-realtime'){
     if(request.method()==='GET'&&url.pathname.startsWith('/api/messaging/')){
      if(preventRealtimeCatchup)await realtimeCatchup;
      const upstream=await route.fetch({url:proxyOrigin+url.pathname+url.search});
      if(preventRealtimeCatchup)await realtimeCatchup;
      return route.fulfill({response:upstream});
     }

     if(request.method()==='POST'&&url.pathname==='/api/messaging/mark-messages-delivered'){
      const ids=request.postDataJSON();
      assert.equal(ids.length,1);
      assert.match(ids[0],/^[0-9a-f-]{36}$/i);
      assert.ok(!realtimeMessageId||ids[0]===realtimeMessageId);
      ownedOperation=true;
     }
    }
    if(['chat-renewal','chat-controls'].includes(popupGroup)&&request.method()==='POST'&&url.pathname==='/api/messaging/realtime-ticket'){
     assert.ok(++chatRenewalTickets<=4,'Bounded local realtime ticket requests');
     ownedOperation=true;
    }
    if(popupGroup==='settings-mfa'&&request.method()==='POST'&&url.pathname.startsWith('/api/avatar/mfa/')){
     const expected=['enrol','confirm','recovery-codes','disable'][settingsMfaWrites++];
     assert.ok(expected&&url.pathname==='/api/avatar/mfa/'+expected);
     ownedOperation=true;
    }
    if(popupGroup==='mfa-restart'&&request.method()==='POST'&&url.pathname==='/api/avatar/authenticate-mfa'){
     const body=request.postDataJSON();
     assert.equal(++mfaConfirmations,1);
     assert.ok(expectedMfaChallenge&&body.challengeToken===expectedMfaChallenge&&expectedMfaCode&&body.code===expectedMfaCode);
     ownedOperation=true;
    }
    if(!url.pathname.startsWith('/api/')||(mutation&&!ownedOperation&&!['/api/avatar/authenticate','/api/avatar/refresh-token'].includes(url.pathname)))
     throw new Error('Unadmitted browser API operation.');
    if(popupGroup==='chat-renewal'&&heldChatEnd&&ownedOperation&&request.method()==='POST'&&url.pathname==='/api/chat/end-chat-session/'+chatId){
     const pending=heldChatEnd;
     const actual=await route.fetch({url:proxyOrigin+url.pathname+url.search});
     const raw=await actual.json(),reply=typeof raw.isError==='boolean'?raw:raw.result;
     assert.equal(actual.status(),200);assert.equal(reply.isError,false);assert.equal(reply.result,true);
     pending.ready();
     await pending.release;
     return route.fulfill({response:actual});
    }
    return route.continue({url:proxyOrigin+url.pathname+url.search});
   }
   if(api6&&url.origin==='https://api.web6.oasisomniverse.one'){
    const method=request.method();
    if(popupGroup==='admin-catalogue-editor'&&['/v1/admin/config/catalogue','/v1/admin/config/catalogue/validate'].includes(url.pathname)){
     const expected=url.pathname.endsWith('/validate')?'POST':'GET';
     assert.ok([expected,'OPTIONS'].includes(method));
     if(method===expected)assert.match(request.headers().authorization||'',/^Bearer /);
     return route.continue({url:proxy6Origin+url.pathname});
    }
    if(popupGroup==='ai-chat-consent'&&url.pathname==='/v1/complete'){
     assert.ok(['POST','OPTIONS'].includes(method));
     if(method==='POST'){
      const body=request.postDataJSON();
      assert.equal(body.provider,'OpenServ');
      assert.equal(body.messages.at(-1).content,'Owned browser consent check');
      assert.match(request.headers().authorization||'',/^Bearer /);
     }
     return route.continue({url:proxy6Origin+url.pathname});
    }
    if(['ai-orchestrator','ai-grouped-orchestrator'].includes(popupGroup)&&url.pathname.startsWith('/v1/orchestrators')){
     assert.equal(url.search,'');
     if(method!=='OPTIONS')assert.match(request.headers().authorization||'',/^Bearer /);
     if(url.pathname==='/v1/orchestrators'){
      assert.ok(['GET','OPTIONS'].includes(method));
     }else{
      assert.equal(url.pathname,'/v1/orchestrators/invoke');
      assert.ok(['POST','OPTIONS'].includes(method));
      if(method==='POST'){
       assert.equal(++adapterInvocations,1);
       assert.deepEqual(request.postDataJSON(),{adapterId,input:adapterInput,parameters:{}});
      }
     }
     return route.continue({url:proxy6Origin+url.pathname});
    }
    if(popupGroup==='ai-memory'&&url.pathname.startsWith(memoryPrefix+'/')){
     if(method!=='OPTIONS')assert.match(request.headers().authorization||'',/^Bearer /);
     if(url.pathname===memoryPrefix+'/earth'){
      assert.ok(['GET','OPTIONS'].includes(method));
      assert.equal(url.search,'');
     }else if(url.pathname===memoryPrefix+'/holons'){
      assert.ok(['POST','OPTIONS'].includes(method));
      assert.ok(memoryEarth&&memoryOwner);
      assert.deepEqual(Object.fromEntries(url.searchParams),{level:'User',name:'OPORTAL '+memoryOwner,parentHolonId:memoryEarth});
      if(method==='POST'){
       assert.equal(++memoryCreates,1);
       const upstream=await route.fetch({url:proxy6Origin+url.pathname+url.search});
       assert.equal(upstream.status(),200);
       const created=await upstream.json();
       assert.equal(created.isError,false);
       assert.match(created.result.id,/^[0-9a-f-]{36}$/i);
       memoryHolon=created.result.id;
       return route.fulfill({response:upstream});
      }
     }else{
      assert.ok(memoryHolon);
      assert.equal(url.pathname,memoryPrefix+'/holons/'+memoryHolon+'/memory');
      assert.equal(url.search,'');
      assert.ok(['POST','OPTIONS'].includes(method));
      if(method==='POST'){
       assert.equal(++memoryRecords,1);
       assert.deepEqual(request.postDataJSON(),memoryItem);
      }
     }
     return route.continue({url:proxy6Origin+url.pathname+url.search});
    }
    assert.equal(url.search,'');
    if(popupGroup==='ai-reasoning-dispatch'&&url.pathname==='/v1/reasoning-network/dispatch'){
     assert.ok(['OPTIONS','POST'].includes(method));
     if(method==='POST')assert.match(request.headers().authorization||'',/^Bearer /);
     return route.continue({url:proxy6Origin+url.pathname});
    }
    if(['ai-reasoning','ai-reasoning-dispatch'].includes(popupGroup)&&url.pathname==='/v1/reasoning-network/agents'){
     assert.ok(['GET','OPTIONS'].includes(method));
     if(method==='GET')assert.match(request.headers().authorization||'',/^Bearer /);
     return route.continue({url:proxy6Origin+url.pathname});
    }
    if(popupGroup==='ai-braid'&&url.pathname===braidPath){
     assert.ok(['GET','POST','OPTIONS'].includes(method));
     if(method!=='OPTIONS')assert.match(request.headers().authorization||'',/^Bearer /);
     if(method==='POST'){
      assert.equal(++braidWrites,1);
      assert.deepEqual(request.postDataJSON(),braidRecord);
     }
     if(method==='GET')assert.equal(++braidReads,1);
    }else{
     assert.equal(url.pathname,'/v1/models');
     assert.ok(['GET','OPTIONS'].includes(method));
    }
    return route.continue({url:proxy6Origin+url.pathname});
   }
   if(api5&&url.origin==='https://api.starnet.oasisomniverse.one'){
    if(popupGroup==='web5-games-renewal'&&heldGames&&request.method()==='GET'&&url.pathname.toLowerCase()==='/api/games'){
     assert.equal(++gamesScopeReads,1,'One owned catalogue read while opening or renewing');
     const pending=heldGames;
     const actual=await route.fetch({url:proxy5Origin+url.pathname+url.search});
     const raw=await actual.json(),reply=typeof raw.isError==='boolean'?raw:raw.result;
     assert.equal(actual.status(),200);assert.equal(reply.isError,false);assert.deepEqual(reply.result,[]);
     pending.ready();
     await pending.release;
     return route.fulfill({response:actual});
    }
    if(['web5-competition','web5-grouped-competition'].includes(popupGroup)&&request.method()==='POST'&&competitionTournamentId&&url.pathname==='/api/competition/tournaments/'+competitionTournamentId+'/join'){
     assert.equal(++competitionJoins,1,'One explicit owned tournament registration');assert.equal(url.searchParams.get('competitionType'),'EggCollection');
     return route.continue({url:proxy5Origin+url.pathname+url.search});
    }
    if(request.method()!=='GET'&&request.method()!=='OPTIONS'){otherServices.push('unadmitted WEB5 mutation');return route.abort();}
    return route.continue({url:proxy5Origin+url.pathname+url.search});
   }
   if(popupGroup==='web5-games-controls'&&url.origin==='https://starnet.oasisomniverse.one'){
    if(request.method()==='GET'&&request.isNavigationRequest()&&url.pathname==='/')return route.continue();
    return route.abort();
   }
   if(['map-renderer','map-visibility','map-geonft-marker'].includes(popupGroup)&&url.origin==='https://unpkg.com'&&['/maplibre-gl@6.19.0/dist/maplibre-gl.mjs','/maplibre-gl@6.19.0/dist/maplibre-gl.css','/maplibre-gl@6.19.0/dist/maplibre-gl-worker.mjs'].includes(url.pathname))return route.continue();
   if(['map-visibility','map-geonft-marker'].includes(popupGroup)&&request.method()==='GET'&&url.origin==='https://tile.openstreetmap.org'&&/^\/\d+\/\d+\/\d+\.png$/.test(url.pathname))return route.continue();
   if(url.origin===origin||['data:','blob:'].includes(url.protocol)||['fonts.googleapis.com','fonts.gstatic.com'].includes(url.hostname))return route.continue();
   otherServices.push(request.method()+' '+url.origin+url.pathname);return route.abort();
   } catch (error) {
    errors.push('network-admission');
    const match=String(error.stack||'').match(/portal-startup-browser\.cjs:(\d+):/);
    console.error('PORTAL_STARTUP_ADMISSION_FAILURE:'+JSON.stringify({stage,path:new URL(route.request().url()).pathname,
     errorType:['AssertionError','TypeError','Error'].includes(error.name)?error.name:'Error',sourceLine:match?Number(match[1]):0}));
    await route.abort();
   }
  });
  if(popupGroup==='web5-errors'){
   assert.ok(api5);stage='First direct OAPP detail missing record';
   const probePage=await context.newPage();await probePage.goto(origin+'/owned-sdk-host',{waitUntil:'load'});
   const result=await probePage.evaluate(async({base,token,id})=>{
    const client=new window.STARClient({persistSession:false});client.setToken(token);
    const response=await client.oAPPs.getOAPP({id});
    return {status:response.statusCode,isError:response.isError,missing:response.result==null,errorCode:response.raw?.errorCode,message:response.message};
   },{base:proxy5Origin,token:ownedToken,id:require('node:crypto').randomUUID()});
   httpFacts.push({path:'/api/oapps/{id}',status:result.status,isError:result.isError,...(typeof result.errorCode==='string'&&/^[A-Z0-9_]{1,80}$/.test(result.errorCode)?{errorCode:result.errorCode}:{})});
   assert.equal(result.status,400);assert.equal(result.isError,true);assert.equal(result.missing,true);
   assert.equal(result.errorCode,'OASIS_RECORD_NOT_FOUND');assert.equal(result.message,'No Holon Found');
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'CatalogueErrors',passed:true,stage:'Direct detail real missing-record error',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: current shipping WEB5 SDK cold detail read reports real native missing record and declared400, with legacy test-data configuration explicitly enabled. API contract scope only; no new popup or whole-portal credit.');
   return;
  }
  let page=await context.newPage();
  page.on('pageerror',error=>{
   errors.push('page-error');
   if(['dashboard-subscription','dashboard-web4-cards','portal-shared-mobile','nft-provider-controls','nft-sale-explorer','nft-place-controls','nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission','web4-direct-links'].includes(popupGroup)){
    const stack=String(error.stack||'');
    const asset=stack.match(new RegExp('/([a-z0-9-]+)[.]js(?:[?][A-Za-z0-9_=-]+)?|/(portal)[.]html','i'));
    const line=stack.match(/:([0-9]+):[0-9]+/);
    const type=['TypeError','ReferenceError','SyntaxError','RangeError','Error'].includes(error.name)?error.name:'Error';
    errors.push(type+' '+(asset?.[1]||asset?.[2]||'unknown')+' '+(line?.[1]||0));
   }
  });
  if(['subscription-statement-links','mfa-restart','settings-mfa','web4-direct-links','web4-avatar-alias','web4-direct-utilities','web4-search-onode-direct','web4-avatar-search-direct','web4-onode-direct','holon-designer-direct','web5-records','web5-grouped-records','web5-search','web5-search-directory','web5-game-links','web5-grouped-game-links','web5-games-controls','remember-login','gifts','sidebar-web4','sidebar-grouped-account','sidebar-network','sidebar-grouped-network','dashboard-web4-cards','portal-shared-mobile','nft-provider-controls','nft-sale-explorer','nft-place-controls','nft-transfer-native','nft-transfer-wallet-native','nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission','dashboard-network','dashboard-configuration','dashboard-map','dashboard-subscription'].includes(popupGroup))page.setDefaultTimeout(12000);
  reportStatementStep('beam-in');
  page.on('response',async response=>{
   const url=new URL(response.url());if(!url.pathname.startsWith('/api/'))return;
   const fact={path:url.pathname,status:response.status()};reads.push(fact);
   if(httpFacts.length<64)httpFacts.push(fact);
   try{const body=await response.json(),result=typeof body.isError==='boolean'?body:body.result;
    fact.isError=result?.isError;const code=result?.errorCode;
    if(/^\/api\/(nft|oLand|data|messaging|map)\//i.test(url.pathname)){
     const value=result?.result;fact.resultShape=Array.isArray(value)?'array':value===null?'null':typeof value;
     if(Array.isArray(value))fact.resultCount=value.length;
    }
    if(popupGroup==='map-route'&&url.pathname==='/api/map/routes'&&response.request().method()==='GET'){const value=result?.result;fact.routePage={items:Array.isArray(value?.items),nextOffsetPresent:Object.hasOwn(value||{},'nextOffset'),nextOffsetNull:value?.nextOffset===null,nextOffsetInteger:Number.isInteger(value?.nextOffset)};}
    if(popupGroup==='map-route'&&url.pathname.startsWith('/api/map/routes/')&&result?.result){
     const detail=result.result,header=detail.header,geometry=detail.geometry;
     fact.routeShape={header:!!header,geometry:!!geometry,authority:typeof detail.authority==='string',revisions:detail.expectedRevisions?Object.keys(detail.expectedRevisions).length:0,headerIdMatches:header?.id===routeId,headerPayload:typeof header?.metaData?.payload,geometryPayload:typeof geometry?.metaData?.payload};
     try{const summary=JSON.parse(header?.metaData?.payload),points=JSON.parse(geometry?.metaData?.payload)?.[0]?.[0];fact.routeShape.summaryPascal=typeof summary.SourceApp==='string';fact.routeShape.summaryCamel=typeof summary.sourceApp==='string';fact.routeShape.latitudePascal=typeof points?.Latitude==='number';fact.routeShape.latitudeCamel=typeof points?.latitude==='number';}catch{}
    }
    if(typeof code==='string'&&/^[A-Z0-9_]{1,80}$/.test(code))fact.errorCode=code;
    if((code==='HYPERDRIVE_ROUTE_FAILED'||selectedPopups.includes('Chat')&&url.pathname.startsWith('/api/chat/end-chat-session/')&&result?.isError===true)&&typeof result.message==='string'){
     const message=result.message.replace(/(?:https?|mongodb(?:\+srv)?):\/\/[^\s]+/gi,'[URI]')
      .replace(/eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/g,'[JWT]')
      .replace(/[a-f0-9]{32,}/gi,'[identifier]').slice(0,320);
     fact.routingMessage=/password|secret|credential|connectionstring|refresh.?token/i.test(message)?'[sensitive routing detail withheld]':message;
    }
   }catch{fact.json=false;}
  });
  if(popupGroup==='signup'){
   stage='Signup real form';signupName='startup_'+require('node:crypto').randomBytes(10).toString('hex');signupPassword='OwnedSignup!'+require('node:crypto').randomBytes(24).toString('hex');
   await page.goto(origin+'/portal.html',{waitUntil:'domcontentloaded'});
   stage='Signup opens guest dialog';await page.locator('.js-modal-trigger[data-signin="login"]:visible').first().click();
   await page.locator('[data-type="login"] a[data-signin="signup"]').click();
   stage='Signup opens the real Terms of Service';
   const [terms]=await Promise.all([page.waitForEvent('popup'),
    page.locator('[data-type="signup"]').getByRole('link',{name:'Terms of Service',exact:true}).click()]);
   await terms.waitForLoadState('domcontentloaded');
   assert.equal(terms.url(),origin+'/TermsOfService.html');
   assert.equal(await terms.title(),'Terms of Service | OASIS Portal');
   assert.equal(await terms.evaluate(()=>window.opener===null),true);
   await terms.close();
   stage='Signup owned form fields';
   await page.locator('#signup-first-name').fill('Owned');await page.locator('#signup-last-name').fill('Signup');
   await page.locator('#signup-username').fill(signupName);await page.locator('#signup-email').fill(signupName+'@startup.invalid');
   await page.locator('#signup-password').fill(signupPassword);await page.locator('#confirm-signup-password').fill(signupPassword);stage='Signup visible terms consent';await page.locator('label[for="acceptTerms"]').click({position:{x:4,y:4}});assert.equal(await page.locator('#acceptTerms').isChecked(),true);
   stage='Signup acknowledged registration';const registration=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/avatar/register'&&r.request().method()==='POST');
   await page.locator('#signup-submit').click();const reply=await registration,raw=await reply.json();assert.equal(reply.status(),200);assert.equal(raw.result.isError,false);signupAvatarId=raw.result.result.id;assert.match(signupAvatarId,/^[0-9a-f-]{36}$/i);
   await page.waitForFunction(()=>!document.getElementById('signup-submit').disabled);await page.locator('#signup-error.success').waitFor({state:'visible'});assert.equal(signupRegistrations,1);
   signupToken=readOwnedVerificationToken(signupName,signupAvatarId);
   stage='Signup actual verification page';const verified=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/avatar/verify-email'&&r.request().method()==='POST');
   await page.goto(origin+'/avatar/verify-email?token='+encodeURIComponent(signupToken),{waitUntil:'domcontentloaded'});
   const verification=await verified,body=await verification.json();assert.equal(verification.status(),200);assert.equal(body.result.isError,false);assert.equal(body.result.result,true);
   await page.locator('#status-box.status--success').waitFor({state:'visible'});assert.ok((await page.locator('#status-box').textContent()).includes('Email verified'));
   assert.equal(await page.locator('a.logo').getAttribute('href'),'/portal.html');
   stage='Signup return and first login';await page.getByRole('link',{name:'Return to portal',exact:true}).click();await page.waitForURL(url=>url.pathname==='/portal.html');
   await page.locator('.js-modal-trigger[data-signin="login"]:visible').first().click();await page.locator('#login-email').fill(signupName);await page.locator('#login-password').fill(signupPassword);await page.locator('#login-submit').click();
   await page.waitForFunction(()=>(window.portalSession||localStorage).getItem('loggedIn')==='true');await page.locator('#dashboard').waitFor({state:'visible'});
   assert.equal(await page.locator('#dash-name').textContent(),signupName);assert.equal(await page.evaluate(()=>window.user.id),signupAvatarId);
   assert.equal(signupRegistrations,1);assert.equal(signupVerifications,1);assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'Signup',passed:true,stage:'Terms opened and all signup inputs persisted through native first login',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual signup, native registration/verification token, standard verification page and explicit bool acknowledgement, portal-home return and first password login. Email-disabled owned Startup; no delivery, Founder activation or hosted claim.');
   return;
  }
  if(['account-recovery','inline-reset'].includes(popupGroup)){
   const inline=popupGroup==='inline-reset';
   assert.equal(api5,null);
   const resetPopup=page.locator('.js-modal-block[data-type="reset"]');
   if(inline){
    stage='Open and dismiss the inline reset popup';
    await page.goto(origin+'/reset',{waitUntil:'domcontentloaded'});
    await resetPopup.waitFor({state:'visible'});
    await resetPopup.getByRole('button',{name:'Close',exact:true}).click();
    await resetPopup.waitFor({state:'hidden'});
   }
   stage=inline?'Open the inline forgot form':'Open the standalone forgot form';
   const forgotRoute=inline?'/forgot':'/avatar/forgot-password/';
   assert.equal((await page.goto(origin+forgotRoute,{waitUntil:'domcontentloaded'})).status(),200);
   await page.locator('#forgot-email').fill(account.username+'@startup.invalid');
   stage='Forgot password acknowledgement';await page.locator('#forgot-submit').click();
   await page.locator(inline?'#forgot-msg.forgot-status--success':'#forgot-status.status-card--success').waitFor({state:'visible'});
   if(!inline)await page.getByRole('button',{name:'Submit',exact:true}).waitFor({state:'visible'});
   const reset=ownedResetState(account);assert.equal(typeof reset.token,'string');assert.ok(reset.token.length>=32);
   const remaining=Date.parse(reset.expires)-Date.now();
   assert.ok(remaining>23.9*3600000&&remaining<=24*3600000,'Reset token must match the promised one-day lifetime');recoveryToken=reset.token;
   recoveryPassword='OwnedNew!'+require('node:crypto').randomBytes(24).toString('hex');
   stage=inline?'Inline reset form':'Standalone reset form';
   await page.goto(origin+(inline?'/reset':'/reset-password.html')+'?token='+encodeURIComponent(recoveryToken),{waitUntil:'domcontentloaded'});
   if(inline){
    await resetPopup.getByLabel('New Password',{exact:true}).fill(recoveryPassword);
    await resetPopup.getByLabel('Confirm Password',{exact:true}).fill(recoveryPassword);
    stage='Persisted inline password reset';
    await resetPopup.getByRole('button',{name:'Reset Password',exact:true}).click();
    await resetPopup.locator('#reset-status.status-card--success').waitFor({state:'visible'});
    const returnLink=resetPopup.getByRole('link',{name:'Return to sign-in'});
    assert.equal(await returnLink.getAttribute('referrerpolicy'),'no-referrer');
    await returnLink.click();
    await page.waitForURL(url=>url.pathname==='/beamin'&&url.search==='');
   }else{
    assert.equal(await page.locator('a.logo').getAttribute('href'),'/portal.html');
    await page.locator('#pw1').fill(recoveryPassword);await page.locator('#pw2').fill(recoveryPassword);
    stage='Persisted password reset';await page.locator('#submit-btn').click();
    await page.locator('#status-box.status--success').waitFor({state:'visible'});
    await page.waitForURL(url=>url.pathname==='/portal.html');
    await page.locator('#login-email').waitFor({state:'attached'});
    await page.locator('.js-modal-trigger[data-signin="login"]:visible').first().click();
   }
   assert.equal(ownedResetState(account).token,null,'Reset token consumed in native storage');
   stage='New password login';
   await page.locator('#login-email').fill(account.username);await page.locator('#login-password').fill(recoveryPassword);
   await page.locator('#login-submit').click();
   await page.waitForFunction(()=>(window.portalSession||localStorage).getItem('loggedIn')==='true');
   await page.locator('#dashboard').waitFor({state:'visible'});
   assert.equal(await page.locator('#dash-name').textContent(),account.username);
   stage='Old password refusal';
   const refused=await fetch(api.origin+'/api/avatar/authenticate',{method:'POST',signal:AbortSignal.timeout(20000),
    headers:{'Content-Type':'application/json'},body:JSON.stringify({username:account.username,password:account.password})});
   const rejected=await refused.json();assert.equal(rejected.result.isError,true,'Prior password must no longer authenticate');
   assert.equal(recoveryRequests.forgot,1);assert.equal(recoveryRequests.reset,1);assert.equal(recoveryRequests.login,1);
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:inline?'InlineReset':'AccountRecovery',passed:true,stage:'New password login and old password refusal',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual forgot form, '+(inline?'inline':'standalone')+' reset, native password and token mutation, and new-password login passed in email-disabled isolated Startup.');
   return;
  }
  if(['admin-renewal','admin-read-tabs','admin-list-pagination','admin-catalogue-editor'].includes(popupGroup))await prepareOwnedWizard(account,'/api/subscription/admin/invoices');
  if(['admin-read-tabs','admin-list-pagination','admin-catalogue-editor'].includes(popupGroup))ownedToken=await admitFree(account);
  if(popupGroup==='admin-plan-grant'){
   adminGrantTarget=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   await prepareOwnedWizard(account,'/api/subscription/admin/invoices');
  }
  if(popupGroup==='admin-app-account'){
   ownedAdminApp='owned-'+require('node:crypto').randomBytes(8).toString('hex');
   await prepareOwnedWizard(account,'/api/subscription/admin/invoices');
  }
  if(popupGroup==='admin-usage-owner'){
   stage='Prepare owned native pooled app account and nonowner avatar';
   const user=await createOwnedAvatar(api.href,readOwnedVerificationToken);
   await prepareOwnedWizard(account,'/api/subscription/admin/invoices');
   ownedToken=await admitFree(account);
   const userToken=await admitFree(user);
   const id='owned-'+require('node:crypto').randomBytes(8).toString('hex');
   const rootPath='/api/subscription/admin/app-accounts';
   const created=await account.call('create owned pooled app','POST',rootPath,{
    appId:id,name:'Owned usage fixture app',planId:'gold',pooledQuota:true,perUserPlanId:'bronze',reason:'Owned OPORTAL usage fixture provisioning'
   },ownedToken);
   assert.equal(created.account.appId,id);
   assert.equal(created.account.pooledQuota,true);
   assert.ok(typeof created.apiKey==='string'&&created.apiKey.startsWith('oak_'));
   const before=await user.call('read initial app ownership','GET','/api/subscription/app-owner/apps',undefined,userToken);
   assert.ok(!before.some(row=>row.appId===id));
   stage='Settle one real native Mongo request under the owned app and avatar';
   const key=require('node:crypto').randomUUID();
   const metered=await context.request.post(proxyOrigin+'/api/data/query-cql',{
    headers:{Authorization:'Bearer '+userToken,'X-OASIS-App-Id':id,'X-OASIS-App-Key':created.apiKey,'Idempotency-Key':key,'X-COSMIC-Operation-Id':key},
    data:{provider:'MongoDBOASIS',take:1}
   });
   const body=await metered.json();
   const code=[body.code,body.errorCode,body.result?.errorCode].find(v=>typeof v==='string'&&/^[A-Z0-9_]{1,80}$/.test(v));
   httpFacts.push({path:'/api/data/query-cql',status:metered.status(),errorCode:code});
   if(!metered.ok())stage='Native pooled usage HTTP '+metered.status()+' '+(code||'UNKNOWN').replaceAll('_',' ');
   assert.equal(metered.status(),200);
   assert.equal(body.isError,false);
   assert.equal(metered.headers()['x-oasis-usage-settlement'],'settled');
   adminOwnerFixture={id,user,userToken,ownerWrites:0,reason:'Owned application onboarding verification'};
  }
  let authenticatorCode;
  if(popupGroup==='mfa-restart'){
   stage='Configure authenticator for the owned avatar';
   reportBrowserPhase('mfa-configure');
   const {jwtToken}=await account.call('fixture sign-in','POST','/api/avatar/authenticate',
    {username:account.username,password:account.password},undefined,true);
   reportBrowserPhase('mfa-enrol');
   const {secret}=await account.call('authenticator enrolment','POST','/api/avatar/mfa/enrol',undefined,jwtToken,true);
   const authenticator=ownedAuthenticator(secret);
   await account.call('confirm authenticator','POST','/api/avatar/mfa/confirm',{code:await authenticator.next()},jwtToken,true);
   authenticatorCode=async()=>{try{return await authenticator.next();}finally{authenticator.clear();}};
  }
  if(popupGroup==='mfa-restart'){
   await page.goto(origin+'/portal.html',{waitUntil:'domcontentloaded'});
   await page.locator('.js-modal-trigger[data-signin="login"]:visible').first().click();
   const password=page.locator('#login-password'), panel=page.locator('#login-mfa-panel');
   const code=page.locator('#login-mfa-code'), signIn=page.locator('#login-submit');
   const challenge=async()=>{
    await page.locator('#login-email').fill(account.username);
    await password.fill(account.password);
    const [reply]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/avatar/authenticate'&&r.request().method()==='POST'),signIn.click()]);
    assert.equal(reply.status(),200);
    const envelope=await reply.json(), pending=envelope.result?.result??envelope.result;
    assert.ok(pending?.metaData?.mfaRequired===true&&typeof pending.metaData.mfaChallengeToken==='string');
    assert.ok(!pending.jwtToken&&!pending.refreshToken);
    await panel.waitFor({state:'visible'});
    return pending.metaData.mfaChallengeToken;
   };
   stage='Restart the token-free native MFA challenge';
   reportBrowserPhase('mfa-first-challenge');
   const firstChallenge=await challenge();
   reportBrowserPhase('mfa-reset-panel');
   await code.fill('000000');
   await page.getByRole('button',{name:'Start sign-in again',exact:true}).click();
   await panel.waitFor({state:'hidden'});
   assert.equal(await code.inputValue(),'');
   assert.equal(await password.inputValue(),'');
   assert.equal(await page.evaluate(()=>(window.portalSession||localStorage).getItem('loggedIn')==='true'),false);
   assert.equal(mfaConfirmations,0);
   reportBrowserPhase('mfa-second-challenge');
   expectedMfaChallenge=await challenge();
   assert.notEqual(expectedMfaChallenge,firstChallenge);
   stage='Complete the fresh native MFA challenge';
   reportBrowserPhase('mfa-submit');
   expectedMfaCode=await authenticatorCode();
   await code.fill(expectedMfaCode);
   const [confirmation]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/avatar/authenticate-mfa'&&r.request().method()==='POST'),signIn.click()]);
   assert.equal(confirmation.status(),200);
   const auth=await confirmation.json(), signed=auth.result?.result??auth.result;
   assert.ok(signed?.id===account.avatar.id&&signed.jwtToken);
   await page.locator('#dashboard').waitFor({state:'visible'});
   assert.equal(await page.evaluate(()=>window.user.id),account.avatar.id);
   assert.equal(mfaConfirmations,1);
   assert.deepEqual(errors,[]);
   reportBrowserPhase('mfa-complete');
   console.log('PORTAL_STARTUP_BROWSER_PROOF: restarting sign-in cleared the first challenge and the fresh native MFA challenge authenticated the owned avatar.');
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'MfaRestart',passed:true,stage:'Restarted sign-in and authenticated the same avatar by fresh native MFA',closePassed:true}]));
   return;
  }
  if(popupGroup==='remember-login'){
   stage='Dismiss the signed-out Login modal with Escape';
   const response=await page.goto(origin+'/beamin',{waitUntil:'domcontentloaded'});
   assert.equal(response.status(),200);
   const form=page.locator('#login-form'), loginBlock=page.locator('.js-modal-block[data-type="login"]');
   await form.locator('#login-email').focus();
   await form.waitFor({state:'visible'});
   await page.keyboard.press('Escape');
   await form.waitFor({state:'hidden'});
   assert.equal(await loginBlock.evaluate(block=>block.classList.contains('is-selected')),false);
   assert.ok(!reads.some(read=>read.path==='/api/avatar/authenticate'));
  }
  const navigationStart=performance.now();
  stage='page and Beam In';
  await page.goto(origin+(popupGroup==='portal-shared-mobile'?'/beamin':'/portal.html'),{waitUntil:'domcontentloaded'});
  const domReady=performance.now();
  if(popupGroup!=='portal-shared-mobile')
   await page.locator('.js-modal-trigger[data-signin="login"]:visible').first().click();
  await page.locator('#login-email').fill(account.username);await page.locator('#login-password').fill(account.password);
  const authentication=popupGroup==='startup-timing'?page.waitForResponse(response=>
   new URL(response.url()).pathname.toLowerCase()==='/api/avatar/authenticate'&&response.request().method()==='POST').then(response=>({status:response.status(),at:performance.now()})):null;
  const submitted=performance.now();
  if(popupGroup==='remember-login'){
   stage='Sign in with Enter from the shipping password field';
   const [signed]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/avatar/authenticate'&&r.request().method()==='POST'),
    page.locator('#login-password').press('Enter')]);
   assert.equal(signed.status(),200);
   const raw=await signed.json(), result=raw.result?.result??raw.result;
   assert.equal(result.id??result.avatarId,account.avatar.id);
  }else{
   await Promise.all([page.locator('#login-submit').click(),authentication]);
  }
  await page.waitForFunction(()=>(window.portalSession||localStorage).getItem('loggedIn')==='true');

  if(popupGroup==='remember-login'){
   const profileId=account.avatar.id;
   const loginState=active=>active.evaluate(()=>({
    local:JSON.parse(localStorage.getItem('avatar')||'null')?.id??null,
    session:JSON.parse(sessionStorage.getItem('avatar')||'null')?.id??null
   }));
   const checkNativeProfile=async active=>{
    const profile=await active.evaluate(async()=>await window.oasisClient.profile.getProfile());
    assert.equal(profile.isError,false);
    assert.equal(profile.result.profile.avatarId,profileId);
   };
   stage='Unchecked Remember me uses the active tab only';
   await page.locator('#dashboard').waitFor({state:'visible'});
   assert.deepEqual(await loginState(page),{local:null,session:profileId});
   await checkNativeProfile(page);
   await page.reload({waitUntil:'domcontentloaded'});
   await page.locator('#dashboard').waitFor({state:'visible'});
   assert.deepEqual(await loginState(page),{local:null,session:profileId});
   await checkNativeProfile(page);
   await page.close();

   stage='A fresh tab requires sign-in after the session-only tab closes';
   const remembered=await context.newPage();
   remembered.on('pageerror',()=>errors.push('page-error'));
   await remembered.goto(origin+'/portal.html',{waitUntil:'domcontentloaded'});
   const beamIn=remembered.locator('.js-modal-trigger[data-signin="login"]:visible').first();
   await beamIn.waitFor({state:'visible'});
   assert.deepEqual(await loginState(remembered),{local:null,session:null});
   assert.equal(await remembered.locator('#dashboard').isVisible(),false);

   stage='Checked Remember me persists real WEB4 authentication in a fresh tab';
   await beamIn.click();
   await remembered.locator('#login-email').fill(account.username);
   await remembered.locator('#login-password').fill(account.password);
   await remembered.locator('label[for="rememberMe"]').click();
   assert.equal(await remembered.locator('#rememberMe').isChecked(),true);
   await remembered.locator('#login-submit').click();
   await remembered.locator('#dashboard').waitFor({state:'visible'});
   assert.deepEqual(await loginState(remembered),{local:profileId,session:null});
   await remembered.close();
   const restored=await context.newPage();
   restored.on('pageerror',()=>errors.push('page-error'));
   await restored.goto(origin+'/portal.html',{waitUntil:'domcontentloaded'});
   await restored.locator('#dashboard').waitFor({state:'visible'});
   assert.deepEqual(await loginState(restored),{local:profileId,session:null});
   await checkNativeProfile(restored);
   assert.deepEqual(errors,[]);
   await restored.close();
   console.log('PORTAL_STARTUP_BROWSER_PROOF: tab-only and remembered sign-in restored the exact native WEB4 profile.');
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'RememberLogin',passed:true,stage:'Escape dismiss and Enter login with exact owned WEB4 profile readback',closePassed:true}]));
   return;
  }
  if(popupGroup==='admin-usage-owner'){
   const fixture=adminOwnerFixture;
   const base='/api/subscription/admin/app-accounts/'+fixture.id;
   const modal=page.locator('#subscription-admin-modal-block');
   const date=shift=>new Date(Date.now()+shift*86400000).toISOString().slice(0,10);
   const from=date(-1),to=date(0);
   const native=async response=>{
    assert.equal(response.status(),200);
    const data=await response.json();assert.equal(data.isError,false);
    return data.result;
   };
   const waitApi=(verb,path)=>page.waitForResponse(r=>r.request().method()===verb&&new URL(r.url()).pathname===path);
   stage='Open App usage and read the native app series and exact top user';
   await visitSignedInRoute('/admin');
   await modal.locator('[data-admin-tab="appusage"]').click();
   await modal.locator('#admin-app-id').fill(fixture.id);
   await modal.locator('#admin-app-from').fill(from);
   await modal.locator('#admin-app-to').fill(to);
   const [seriesReply,topReply]=await Promise.all([waitApi('GET',base+'/usage/series'),waitApi('GET',base+'/top-users'),modal.locator('#admin-app-load').click()]);
   const series=await native(seriesReply), top=await native(topReply);
   assert.equal(new URL(seriesReply.url()).searchParams.get('from'),from);
   assert.equal(new URL(seriesReply.url()).searchParams.get('to'),to);
   assert.equal(series.series.subject,'app:'+fixture.id);
   assert.equal(series.pool.account.appId,fixture.id);
   assert.equal(series.pool.poolActive,true);
   assert.equal(series.pool.usage.monthlyRequests,1);
   assert.equal(series.series.days.find(day=>day.date===to)?.requests,1);
   assert.deepEqual(top.map(row=>[row.userId,row.requests]),[[fixture.user.avatar.id,1]]);
   await modal.locator('#admin-app-usage').getByRole('img',{name:'Daily requests for '+fixture.id,exact:true}).waitFor({state:'visible'});
   const topRow=modal.locator('#admin-app-topusers tbody tr').filter({hasText:fixture.user.avatar.id});
   await topRow.getByText('1',{exact:true}).waitFor({state:'visible'});
   stage='Read the same owned avatar and real dated usage series';
   const userId=fixture.user.avatar.id;
   await modal.locator('#admin-user-id').fill(userId);
   const [userReply]=await Promise.all([waitApi('GET','/api/subscription/admin/users/'+userId+'/usage/series'),modal.locator('#admin-user-load').click()]);
   const userSeries=await native(userReply);
   assert.equal(new URL(userReply.url()).searchParams.get('from'),from);
   assert.equal(new URL(userReply.url()).searchParams.get('to'),to);
   assert.equal(userSeries.subject,userId);
   assert.ok(userSeries.days.find(day=>day.date===to)?.requests>=1);
   await modal.locator('#admin-user-usage').getByRole('img',{name:'Daily requests for '+userId,exact:true}).waitFor({state:'visible'});
   stage='Save app owners and read the exact application as its newly assigned owner';
   await modal.locator('#admin-app-owners').fill(userId);
   await modal.locator('#admin-app-owners-reason').fill(fixture.reason);
   const [result]=await Promise.all([waitApi('POST',base+'/owners'),modal.locator('#admin-app-owners-save').click()]);
   const owner=await native(result);
   assert.equal(owner.appId,fixture.id);
   assert.deepEqual(owner.ownerAvatarIds,[userId]);
   await modal.getByText('Owners for '+fixture.id+' saved and recorded in the audit trail.',{exact:true}).waitFor({state:'visible'});
   const apps=await fixture.user.call('read native owner assignment as the grantee','GET','/api/subscription/app-owner/apps',undefined,fixture.userToken);
   assert.deepEqual(apps.filter(row=>row.appId===fixture.id).map(row=>[row.appId,row.planId]),[[fixture.id,'gold']]);
   assert.equal(fixture.ownerWrites,1);
   await modal.locator('#subscription-admin-close').click();
   await modal.waitFor({state:'hidden'});assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AdminUsageOwner',passed:true,stage:'Read native app and avatar usage and verify the saved app ownership',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Subscription Admin displayed real app and avatar usage and persisted ownership.');
   return;
  }
  if(popupGroup==='admin-plan-grant'){
   stage='Open the direct Subscription Admin route as the isolated Wizard';
   await visitSignedInRoute('/admin');
   const modal=page.locator('#subscription-admin-modal-block');
   await modal.waitFor({state:'visible'});
   await modal.locator('[data-admin-tab="subscriptions"]').click();
   await modal.locator('#admin-grant-avatar').fill(adminGrantTarget.avatar.id);
   await modal.locator('#admin-grant-plan').selectOption('bronze');
   const expiry=await page.evaluate(()=>{
    const d=new Date(Date.now()+86400000);
    d.setMinutes(d.getMinutes()-d.getTimezoneOffset());
    return d.toISOString().slice(0,16);
   });
   await modal.locator('#admin-grant-expiry').fill(expiry);
   const reason='Owned isolated plan-grant verification';
   await modal.locator('#admin-grant-reason').fill(reason);
   stage='Grant one plan without Stripe and verify native acknowledgement';
   const [response]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname==='/api/subscription/admin/plan-grant'),
    modal.locator('#admin-grant-submit').click()
   ]);
   const envelope=await response.json();
   assert.equal(response.status(),200);assert.equal(envelope.isError,false);
   const grant=envelope.result;
   assert.equal(grant.userId,adminGrantTarget.avatar.id);assert.equal(grant.planId,'bronze');
   assert.equal(grant.status,'active');assert.ok(!grant.stripeSubscriptionId);
   await page.waitForFunction(()=>document.getElementById('subscription-admin-status')?.textContent.includes('Plan granted and recorded'));
   assert.equal(adminGrantPosts,1);
   stage='Read the saved plan as the grantee';
   const login=await adminGrantTarget.call('isolated grant target sign-in','POST','/api/avatar/authenticate',{username:adminGrantTarget.username,password:adminGrantTarget.password},undefined,true);
   const plans=await adminGrantTarget.call('plan grant persisted read','GET','/api/subscription/subscriptions/me',undefined,login.jwtToken);
   const persisted=plans.find(x=>x.planId==='bronze'&&x.status==='active');
   assert.ok(persisted);assert.equal(Date.parse(persisted.currentPeriodEnd),Date.parse(grant.currentPeriodEnd));
   stage='Verify the isolated Mongo billing audit entry';
   const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owner+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owner);
   const filter={Kind:'admin-plan-grant',UserId:adminGrantTarget.avatar.id};
   const expected={Actor:account.avatar.id,PlanId:'bronze',Reason:reason,expiry:Date.parse(grant.currentPeriodEnd)};
   const audit='const rows=db.getSiblingDB('+JSON.stringify(owner+'_accounting')+').subscription_billing_audit.find('+JSON.stringify(filter)+').limit(2).toArray();'+
    'const expected='+JSON.stringify(expected)+';const record=rows.length===1?JSON.parse(rows[0].PayloadJson):{};'+
    'print(JSON.stringify({count:rows.length,actor:record.Actor===expected.Actor,plan:record.PlanId===expected.PlanId,reason:record.Reason===expected.Reason,expiry:Date.parse(record.ExpiresAtUtc)===expected.expiry}));';
   const record=JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',audit],{encoding:'utf8',timeout:15000}));
   assert.deepEqual(record,{count:1,actor:true,plan:true,reason:true,expiry:true});
   await modal.locator('#subscription-admin-close').click();
   await modal.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AdminPlanGrant',passed:true,stage,closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: isolated plan grant, grantee readback and owned billing audit matched.');
   return;
  }
  if(popupGroup==='admin-app-account'){
   stage='Open the owned Wizard App Accounts form';
   const modal=page.locator('#subscription-admin-modal-block');
   await modal.waitFor({state:'attached'});
   await page.evaluate(()=>window.openSubscriptionAdminModal());
   await modal.locator('[data-admin-tab="appaccounts"]').click();
   const endpoint='/api/subscription/admin/app-accounts';
   const keyField=modal.locator('#admin-account-key');
   await modal.locator('#admin-account-id').fill(ownedAdminApp);
   await modal.locator('#admin-account-name').fill('Owned isolated app');
   await modal.locator('#admin-account-plan').selectOption('enterprise');
   await modal.locator('#admin-account-reason').fill('Owned isolated app account creation');
   stage='Create one native app account and show its one-time key';
   const [created]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname===endpoint&&r.request().method()==='POST'),
    modal.locator('#admin-account-submit').click()
   ]);
   const createBody=await created.json();
   assert.equal(created.status(),200);assert.equal(createBody.isError,false);
   assert.equal(createBody.result.account.appId,ownedAdminApp);assert.equal(createBody.result.account.status,'active');
   const ownedKey=createBody.result.apiKey;
   assert.ok(typeof ownedKey==='string'&&ownedKey.startsWith('oak_'));
   await modal.locator('#admin-account-secret').waitFor({state:'visible'});
   assert.ok(await keyField.inputValue()===ownedKey,'The one-time fixture key shown must match the issued key');
   stage='Copy the creation key through the shipping one-time key field';
   await keyField.focus();
   await keyField.press('Control+a');
   await keyField.press('Control+c');
   assert.ok(await page.evaluate(async expected=>await navigator.clipboard.readText()===expected,ownedKey),'Clipboard should match the issued key');
   await page.evaluate(()=>navigator.clipboard.writeText(''));
   stage='Clear the just issued key through its own visible button';
   await modal.getByRole('button',{name:'Clear key from this view',exact:true}).click();
   await modal.locator('#admin-account-secret').waitFor({state:'hidden'});
   assert.ok((await keyField.inputValue()).length===0);
   assert.equal(await modal.locator('#admin-account-key-app').textContent(),'');
   await modal.locator('[data-admin-tab="analytics"]').click();
   await modal.locator('#admin-account-secret').waitFor({state:'hidden'});
   assert.ok((await keyField.inputValue()).length===0,'Leaving App Accounts must clear the one-time key');
   stage='Reopen App Accounts and confirm the persisted app without its key';
   const [listing]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname===endpoint&&r.request().method()==='GET'),
    modal.locator('[data-admin-tab="appaccounts"]').click()
   ]);
   const list=await listing.json();
   assert.equal(listing.status(),200);assert.equal(list.isError,false);
   assert.ok(!JSON.stringify(list).includes(ownedKey),'The account list must never return the issued fixture key');
   assert.equal(list.result.filter(row=>row.appId===ownedAdminApp&&row.status==='active').length,1);
   await modal.locator('#admin-appaccounts tbody tr').filter({hasText:ownedAdminApp}).waitFor({state:'visible'});
   stage='Edit the owned app plan quota and verify the independently refreshed account';
   await modal.locator('#admin-account-action').selectOption('update');
   await modal.locator('#admin-account-plan').selectOption('gold');
   await modal.locator('#admin-account-pooled').selectOption('true');
   await modal.locator('#admin-account-user-plan').selectOption('bronze');
   await modal.locator('#admin-account-reason').fill('Owned isolated app account edit');
   const accountPath=endpoint+'/'+ownedAdminApp;
   const [edited]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname===accountPath&&r.request().method()==='POST'),
    modal.locator('#admin-account-submit').click()
   ]);
   const editedBody=await edited.json();
   if(edited.status()!==200||editedBody.isError){
    const code=[editedBody.code,editedBody.errorCode].find(value=>typeof value==='string'&&/^[A-Z0-9_]{1,60}$/.test(value));
    stage='Native app edit rejected HTTP '+edited.status()+(code?' '+code.replaceAll('_',' '):'');
   }
   assert.equal(edited.status(),200);
   assert.equal(editedBody.isError,false);
   assert.equal(editedBody.result.appId,ownedAdminApp);
   stage='Explicit Refresh accounts reads the exact edited native app';
   const [refreshed]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname===endpoint&&r.request().method()==='GET'),
    modal.locator('#admin-accounts-refresh').click()
   ]);
   assert.equal(refreshed.status(),200);
   const refreshedBody=await refreshed.json();
   assert.equal(refreshedBody.isError,false);
   const refreshedAccount=refreshedBody.result.find(row=>row.appId===ownedAdminApp);
   assert.deepEqual([refreshedAccount.planId,refreshedAccount.pooledQuota,refreshedAccount.perUserPlanId],['gold',true,'bronze']);
   stage='Disable the same app and independently read the durable status';
   await modal.locator('#admin-account-action').selectOption('update');
   await modal.locator('#admin-account-id').fill(ownedAdminApp);
   await modal.locator('#admin-account-state').selectOption('disabled');
   await modal.locator('#admin-account-reason').fill('Owned isolated app account disable');
   const [updated]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname===endpoint+'/'+ownedAdminApp&&r.request().method()==='POST'),
    modal.locator('#admin-account-submit').click()
   ]);
   const updateBody=await updated.json();
   assert.equal(updated.status(),200);assert.equal(updateBody.isError,false);
   assert.equal(updateBody.result.appId,ownedAdminApp);assert.equal(updateBody.result.status,'disabled');
   await page.waitForFunction(()=>document.getElementById('subscription-admin-status')?.textContent.includes('App account action completed'));
   await modal.locator('[data-admin-tab="analytics"]').click();
   const [verified]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname===endpoint&&r.request().method()==='GET'),
    modal.locator('[data-admin-tab="appaccounts"]').click()
   ]);
   const check=await verified.json();
   assert.equal(verified.status(),200);assert.equal(check.isError,false);
   assert.equal(check.result.filter(row=>row.appId===ownedAdminApp&&row.status==='disabled').length,1);
   assert.ok(!JSON.stringify(check).includes(ownedKey));assert.equal(appAccountWrites,3);
   await modal.locator('#subscription-admin-close').click();
   await modal.waitFor({state:'hidden'});assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AdminAppAccount',passed:true,stage,closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: isolated app account creation, edit and explicit refresh, one-time key copy, and durable disable passed.');
   return;
  }
  if(popupGroup==='admin-list-pagination'){
   const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=owner+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),owner);
   stage='Seed native admin lists and void invoices in the owned accounting store';
   const dbName=JSON.stringify(owner+'_accounting');
   const actor=JSON.stringify(account.avatar.id);
   const seed='const dbx=db.getSiblingDB('+dbName+');const actor='+actor+';const subscription=[],event=[],audit=[],invoices=[];'+
    'for(let i=0;i<101;i++){const step=String(i).padStart(12,"0");const day=new Date(Date.UTC(2025,0,1)+i*1000);const id="ffffffff-ffff-4fff-8fff-"+step;'+
    'subscription.push({_id:id,PlanId:"free",Status:"free",CreatedAt:day,UpdatedAt:day});'+
    'event.push({UserId:actor,OperationId:id,ConsumingService:"WEB6",Status:"settled",AuthorizedAtUtc:day,Units:Long(0),SettledCostUsd:Decimal128("0")});'+
    'audit.push({_id:id,UserId:actor,OperationId:id,Kind:"oportal-owned-pagination",Actor:actor,Reason:"Owned audit row "+step,OccurredAtUtc:day});'+
    'invoices.push({_id:id,UserId:actor,PlanId:"free",StripeInvoiceId:"in_test_oportal_"+step,Amount:Decimal128("0"),Currency:"USD",Status:"void",CreatedAt:day});}'+
    'const results=[dbx.subscription_records.insertMany(subscription),dbx.subscription_usage_events.insertMany(event),dbx.subscription_usage_audit.insertMany(audit),dbx.subscription_orders.insertMany(invoices)];'+
    'print(JSON.stringify(results.map(r=>Object.keys(r.insertedIds).length)));';
   assert.deepEqual(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',seed],{encoding:'utf8',timeout:15000})),[101,101,101,101]);
   await visitSignedInRoute('/admin');
   const panel=page.locator('#subscription-admin-modal-block');
   await panel.waitFor({state:'visible'});
   const endpoint='/api/subscription/admin/';
   const read=async response=>{
    if(response.status()!==200)stage+=' HTTP '+response.status();
    assert.equal(response.status(),200);
    const envelope=await response.json();
    assert.equal(envelope.isError,false);
    return envelope.result;
   };
   const reply=(route,check)=>page.waitForResponse(r=>{
    const url=new URL(r.url());
    return r.request().method()==='GET'&&url.pathname===endpoint+route&&check(url.searchParams);
   });
   const id='ffffffff-ffff-4fff-8fff-000000000000';
   for(const [tab,route,key,tail,text] of [
    ['subscriptions','subscriptions','userId','ffffffff-ffff-4fff-8fff-000000000100','ffffffff-ffff-4fff-8fff-000000000100'],
    ['usage','usage/events','operationId',id,id],
    ['audit','usage/audit','id',id,'Owned audit row 000000000000'],
    ['invoices','invoices','id',id,'in_test_oportal_000000000000']
   ]){
    stage='Verify native Load more for Subscription Admin '+tab;
    const [first]=await Promise.all([reply(route,q=>!q.has('cursor')&&!q.has('before')),panel.locator('[data-admin-tab="'+tab+'"]').click()]);
    const initial=await read(first);
    assert.equal(initial.items.length,100);
    assert.ok(initial.nextCursor);
    assert.equal(initial.items.some(row=>row[key]===tail),false);
    const more=panel.locator('#admin-'+tab+'-more');
    await more.waitFor({state:'visible'});
    const [next]=await Promise.all([reply(route,q=>tab==='subscriptions'?q.get('cursor')===initial.nextCursor:
     q.get('before')===initial.nextCursor&&q.get('beforeId')===initial.nextId),more.click()]);
    const second=await read(next);
    assert.equal(second.items.filter(row=>row[key]===tail).length,1);
    assert.equal(second.nextCursor??null,null);
    await panel.locator('#admin-'+tab+' tbody').getByText(text,{exact:true}).waitFor({state:'visible'});
    assert.equal(await panel.locator('#admin-'+tab+' tbody tr').count(),100+second.items.length);
    await more.waitFor({state:'hidden'});
   }
   stage='Press Escape to dismiss the signed-in native Subscription Admin popup';
   const invoiceTab=panel.locator('[data-admin-tab=invoices]');
   await invoiceTab.focus();
   await invoiceTab.press('Escape');
   await panel.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AdminListPagination',passed:true,stage,closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: native Subscription Admin paging passed for all three owned persisted lists.');
   return;
  }
  if(popupGroup==='admin-catalogue-editor'){
   stage='Open the Subscription Admin WEB6 Pricing tab as the owned Wizard';
   await visitSignedInRoute('/admin');
   const panel=page.locator('#subscription-admin-modal-block');
   await panel.waitFor({state:'visible'});
   const cataloguePath='/v1/admin/config/catalogue';
   const editor=panel.locator('#admin-catalogue-json');
   const responseFor=(method,path)=>page.waitForResponse(r=>r.request().method()===method&&new URL(r.url()).pathname===path);
   const read=async (response)=>{
    if(response.status()!==200)stage+=' HTTP '+response.status();
    assert.equal(response.status(),200);
    const body=await response.json();
    assert.notEqual(body.isError,true);
    return body.result??body.Result??body;
   };
   const authorization={Authorization:'Bearer '+await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken())};
   stage='Read the native WEB6 catalogue independently as the owned Wizard';
   let nativeCatalogue;
   try{
    nativeCatalogue=await fetch(new URL(cataloguePath,api6),{headers:{...authorization,'X-Forwarded-Proto':'https'},signal:AbortSignal.timeout(12000)});
   }catch(error){
    const code=String(error.cause?.code||error.name);
    if(/^[A-Za-z0-9_]{1,40}$/.test(code))stage='Native WEB6 catalogue transport '+code.replaceAll('_',' ');
    throw error;
   }
   if(nativeCatalogue.status!==200)stage+=' HTTP '+nativeCatalogue.status;
   assert.equal(nativeCatalogue.status,200);
   const direct=await nativeCatalogue.json();
   assert.ok(typeof direct.version==='string'&&direct.version);
   stage='Load the catalogue through the shipping WEB6 Pricing tab';
   let sawBrowserRequest=false,sawRequestFailure=false;
   page.on('request',request=>{if(new URL(request.url()).pathname===cataloguePath)sawBrowserRequest=true;});
   page.on('requestfailed',request=>{if(new URL(request.url()).pathname===cataloguePath)sawRequestFailure=true;});
   let opened;
   try{
    [opened]=await Promise.all([responseFor('GET',cataloguePath),panel.locator('[data-admin-tab="catalogue"]').click()]);
   }catch(error){
    stage='WEB6 Pricing browser read '+(sawBrowserRequest?'sent':'not sent')+' '+(sawRequestFailure?'request failed':'response absent');
    throw error;
   }
   const saved=await read(opened);
   assert.deepEqual(saved,direct);
   assert.ok(typeof saved.version==='string'&&saved.version);
   assert.ok(Array.isArray(saved.models));
   await page.waitForFunction(value=>document.getElementById('admin-catalogue-json')?.value===value,JSON.stringify(saved,null,2));
   stage='Refresh the exact saved WEB6 catalogue';
   const [fresh]=await Promise.all([responseFor('GET',cataloguePath),panel.locator('#admin-catalogue-refresh').click()]);
   assert.deepEqual(await read(fresh),saved);
   stage='Edit the shipping catalogue textarea and format its saved JSON';
   await editor.fill(JSON.stringify(saved));
   await panel.locator('#admin-catalogue-format').click();
   assert.equal(await editor.inputValue(),JSON.stringify(saved,null,2));
   stage='Validate the exact catalogue against actual WEB6 and confirm the version';
   const [validated]=await Promise.all([responseFor('POST',cataloguePath+'/validate'),panel.locator('#admin-catalogue-validate').click()]);
   assert.deepEqual(validated.request().postDataJSON(),saved);
   const confirmed=await read(validated);
   assert.equal(confirmed.valid,true);
   assert.equal(confirmed.version,saved.version);
   await panel.getByText('Catalogue version '+saved.version+' is valid.',{exact:true}).waitFor({state:'visible'});
   await panel.locator('#subscription-admin-close').click();
   await panel.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AdminCatalogueEditor',passed:true,stage,closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: native WEB6 pricing read, refresh, editor, format and validation.');
   return;
  }
  if(popupGroup==='admin-read-tabs'){
   const panel=page.locator('#subscription-admin-modal-block');
   const endpoint='/api/subscription/admin/';
   const reply=(route,query)=>page.waitForResponse(response=>{
    const url=new URL(response.url());
    return response.request().method()==='GET'&&url.pathname===route&&(!query||query(url.searchParams));
   });
   const native=async response=>{
    assert.equal(response.status(),200);
    const body=await response.json();
    if(typeof body.isError==='boolean'){assert.equal(body.isError,false);return body.result;}
    return body;
   };
   const [initial]=await Promise.all([reply(endpoint+'analytics'),visitSignedInRoute('/admin')]);
   stage='Read the native Subscription Admin analytics and change its calendar range';
   await native(initial);
   await panel.locator('#admin-kpis strong').first().waitFor({state:'visible'});
   const end=new Date().toISOString().slice(0,10),start=new Date(Date.now()-86400000).toISOString().slice(0,10);
   const exclusive=new Date(Date.parse(end+'T00:00:00Z')+86400000).toISOString();
   await panel.locator('#admin-from').fill(start);
   await panel.locator('#admin-to').fill(end);
   const [analytics]=await Promise.all([
    reply(endpoint+'analytics',q=>q.get('from')===start+'T00:00:00Z'&&q.get('to')===exclusive),
    panel.locator('#admin-refresh').click()
   ]);
   const summary=await native(analytics);
   assert.ok(Number.isInteger(summary.customers)&&summary.customers>=1);
   await panel.locator('#admin-kpis > div').filter({hasText:'Customers'}).getByText(String(summary.customers),{exact:true}).waitFor({state:'visible'});
   for(const [tab,name,route,paged] of [
    ['subscriptions','Subscriptions',endpoint+'subscriptions',true],
    ['overages','USD Overages','/api/subscription/overages/admin/statements',false],
    ['usage','Usage',endpoint+'usage/events',true],
    ['audit','Audit',endpoint+'usage/audit',true]
   ]){
    stage='Read native Subscription Admin '+name+' and show the returned rows';
    const [response]=await Promise.all([reply(route),panel.locator('[data-admin-tab="'+tab+'"]').click()]);
    const body=await native(response),rows=paged?body.items:body;
    assert.ok(Array.isArray(rows));
    const table=panel.locator('#admin-'+tab+' table');
    await table.waitFor({state:'visible'});
    assert.equal(await table.locator('tbody tr').count(),rows.length);
    if(tab==='subscriptions'){
     assert.ok(rows.some(row=>row.userId===account.avatar.id));
     await table.getByText(account.avatar.id,{exact:true}).waitFor({state:'visible'});
    }
   }
   stage='Read native Outboxes and refresh the selected state';
   const [first]=await Promise.all([reply(endpoint+'outboxes'),panel.locator('[data-admin-tab="outboxes"]').click()]);
   await native(first);
   const table=panel.locator('#admin-outboxes table');
   await table.waitFor({state:'visible'});
   await panel.locator('#admin-outbox-state').selectOption('settled');
   const [filtered]=await Promise.all([
    reply(endpoint+'outboxes',q=>q.get('state')==='settled'),
    panel.locator('#admin-outbox-refresh').click()
   ]);
   const groups=await native(filtered);
   assert.ok(groups&&typeof groups==='object');
   const settled=Object.values(groups).flat();
   assert.ok(settled.every(row=>row.state==='settled'));
   await panel.locator('#subscription-admin-status').waitFor({state:'hidden'});
   assert.equal(await table.locator('tbody tr').count(),settled.length);
   const ownership='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   assert.match(ownership,/^oasis_startup_[0-9]+_[0-9]+$/);
   const mongo=ownership+'_mongo';
   assert.equal(execFileSync('docker',['inspect','--format','{{ index .Config.Labels "oasis.startup.owner" }}',mongo],{encoding:'utf8',timeout:15000}).trim(),ownership);
   ownedDeadletter=require('node:crypto').randomUUID();
   ownedRequeueReason='Owned terminal settlement recovery check';
   const settlement={OperationId:ownedDeadletter,UserId:account.avatar.id,ConsumingService:'WEB6',Outcome:'cancelled',ProviderReceipts:[],CostSource:'no-provider-execution'};
   stage='Seed one terminal WEB6 settlement in the owned native outbox';
   const seed='const now=new Date();const c=db.getSiblingDB('+JSON.stringify(ownership+'_outbox')+').getCollection("subscription_usage_outbox_v1");'+
    'const inserted=c.insertOne({_id:'+JSON.stringify(ownedDeadletter)+',UserId:'+JSON.stringify(account.avatar.id)+',Service:"WEB6",State:"deadletter",CreatedAtUtc:now,UpdatedAtUtc:now,NextAttemptAtUtc:now,LeaseUntilUtc:now,EvidenceRevision:Long(1),Attempts:3,AdministrativeActions:[],Settlement:'+JSON.stringify(settlement)+'});print(JSON.stringify({acknowledged:inserted.acknowledged}));';
   assert.equal(JSON.parse(execFileSync('docker',['exec',mongo,'mongosh','--quiet','--eval',seed],{encoding:'utf8',timeout:15000})).acknowledged,true);
   stage='Show the owned native dead-letter record through the Outboxes filter';
   await panel.locator('#admin-outbox-state').selectOption('deadletter');
   const [deadletter]=await Promise.all([reply(endpoint+'outboxes',q=>q.get('state')==='deadletter'),panel.locator('#admin-outbox-refresh').click()]);
   const failed=(await native(deadletter)).WEB6.find(row=>row.id===ownedDeadletter);
   assert.equal(failed.state,'deadletter');
   assert.equal(failed.settlement.operationId,ownedDeadletter);
   const row=table.locator('tbody tr').filter({hasText:ownedDeadletter});
   const requeue=row.getByRole('button',{name:'Requeue',exact:true});
   stage='Cancel the actual Requeue reason prompt with no native write';
   const cancel=page.waitForEvent('dialog').then(async dialog=>{
    assert.equal(dialog.type(),'prompt');
    assert.match(dialog.message(),/Reason for requeueing/);
    await dialog.dismiss();
   });
   await Promise.all([cancel,requeue.click()]);
   assert.equal(ownedRequeueCount,0);
   await requeue.waitFor({state:'visible'});
   stage='Submit the exact Requeue reason and independently read its native audit';
   const accept=page.waitForEvent('dialog').then(dialog=>dialog.accept(ownedRequeueReason));
   const submitted=page.waitForResponse(r=>r.request().method()==='POST'&&new URL(r.url()).pathname===endpoint+'outboxes/requeue');
   const [saved]=await Promise.all([submitted,accept,requeue.click()]);
   assert.equal(await native(saved),true);
   const actionId=saved.request().postDataJSON().actionId;
   await row.waitFor({state:'hidden'});
   await panel.locator('#admin-outbox-state').selectOption('pending');
   const [reloaded]=await Promise.all([reply(endpoint+'outboxes',q=>q.get('state')==='pending'),panel.locator('#admin-outbox-refresh').click()]);
   const item=(await native(reloaded)).WEB6.find(entry=>entry.id===ownedDeadletter);
   assert.equal(item.state,'pending');
   assert.deepEqual(item.settlement,failed.settlement);
   assert.equal(item.administrativeActions.length,1);
   const audit=item.administrativeActions[0];
   assert.deepEqual([audit.actionId,audit.actor,audit.reason,audit.kind],[actionId,account.avatar.id,ownedRequeueReason,'requeue-deadletter']);
   assert.match(audit.settlementFingerprint,/^[0-9a-fA-F]{64}$/);
   await table.getByText(ownedDeadletter,{exact:true}).waitFor({state:'visible'});
   assert.equal(ownedRequeueCount,1);
   await panel.locator('#subscription-admin-close').click();
   await panel.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AdminReadTabs',passed:true,stage:'Native Admin dead-letter prompt cancel and one audited durable requeue',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Subscription Admin rendered native Wizard analytics, subscriptions, usage, audit, overages and outboxes.');
   return;
  }
  if(popupGroup==='admin-renewal'){
   stage='Open Subscription Admin as the isolated Wizard';
   const modal=page.locator('#subscription-admin-modal-block');
   await modal.waitFor({state:'attached'});
   await page.evaluate(()=>window.openSubscriptionAdminModal());
   await modal.waitFor({state:'visible'});
   let acknowledge,release;
   const acknowledged=new Promise(resolve=>{acknowledge=resolve;});
   heldAdminInvoices={acknowledge,release:new Promise(resolve=>{release=resolve;})};
   const response=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/subscription/admin/invoices');
   stage='Hold one acknowledged WEB4 invoice read during native renewal';
   let rows;
   try {
    await modal.locator('[data-admin-tab="invoices"]').click();
    rows=await Promise.race([acknowledged,response.then(()=>assert.fail('Invoice response was released before renewal'))]);
    assert.equal(await page.evaluate(async()=>{
     const previous=window.oasisClient.http.tokenStore.getToken();
     return !!previous&&await window.refreshPortalSession()&&window.oasisClient.http.tokenStore.getToken()!==previous;
    }),true);
   }finally{release();}
   await response;
   stage='Render the same invoice response after native renewal';
   await modal.locator('#admin-invoices table').waitFor({state:'visible'});
   assert.equal(await modal.locator('#admin-invoices tbody tr').count(),rows);
   assert.equal(adminInvoiceReads,1);
   await modal.locator('#subscription-admin-retry').waitFor({state:'hidden'});
   await modal.locator('#subscription-admin-close').click();
   await modal.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AdminRenewal',passed:true,stage,closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: isolated Wizard invoice read rendered after real WEB4 token renewal.');
   return;
  }
  if(!["subscription-order-labels","subscription-usage-opt-out","subscription-personal-overage-drafts","subscription-personal-overage-retry","subscription-statement-links"].includes(popupGroup)){
   stage='dashboard';await page.locator('#dashboard').waitFor({state:'visible'});
   assert.equal(await page.locator('#dash-name').textContent(),account.username);
  }
  if(popupGroup==='subscription-order-labels'){
   stage='Render open and credited Orders';
   const settings=page.locator('#settings-modal-block.is-selected');
   const modal=settings.locator('#settings-tab-subscription #subscription-content');
   const [response]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/subscription/orders/me'&&r.request().method()==='GET'),
    page.goto(origin+'/subscription?tab=orders',{waitUntil:'domcontentloaded'})]);
   assert.equal(response.status(),200);
   const body=await response.json();
   assert.equal(body.isError,false);
   assert.equal(body.result.length,orderLabelInvoices.length);
   for(const record of orderLabelInvoices){
    const stored=body.result.find(order=>order.id===record.id);
    assert.deepEqual([stored.status,stored.amount,stored.billedAmount],[record.status,record.amount,record.billed]);
    const row=modal.locator('.modal-item-row').filter({hasText:record.label});
    await row.waitFor({state:'visible'});
    assert.doesNotMatch(await row.locator('.modal-item-meta').innerText(),/paid/i);
    if(record.status==='open'){
     assert.equal(await row.getByText('View invoice unavailable',{exact:true}).isVisible(),true);
     assert.equal(await row.getByRole('link',{name:'View invoice'}).count(),0);
    }
    assert.match(await row.locator('.modal-item-meta').innerText(),record.status==='open'?/GBP 12 billed/:/GBP 4 credited/);
   }
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Orders distinguished open and credited native invoices.');
   return;
  }
  if(popupGroup==='subscription-warning-preferences'){
   stage='Open native subscriber Usage warning settings';
   const settings=page.locator('#settings-modal-block.is-selected');
   const mode=settings.locator('#uw-mode'), thresholds=settings.locator('#uw-thresholds'), email=settings.locator('#uw-email');
   const endpoint='/api/subscription/usage/notifications';
   const wait=method=>page.waitForResponse(r=>new URL(r.url()).pathname===endpoint&&r.request().method()===method);
   const [initial]=await Promise.all([wait('GET'),visitSignedInRoute('/subscription?tab=usage')]);
   assert.equal(initial.status(),200);
   const stored=(await initial.json()).result;
   assert.equal(stored.emailRequested,true);
   await mode.selectOption('off');
   await thresholds.fill('67, 91');
   await email.uncheck();
   stage='Save all three warning preferences and independently reread the owned values';
   const [saved]=await Promise.all([wait('POST'),settings.locator('#uw-save').click()]);
   assert.equal(saved.status(),200);
   const body=await saved.json();
   assert.equal(body.isError,false);
   assert.deepEqual([body.result.warningsOverride,body.result.thresholds,body.result.emailRequested],[false,[67,91],false]);
   await settings.locator('#uw-msg').getByText('Saved.',{exact:true}).waitFor({state:'visible'});
   const independent=await account.call('owned subscriber warning settings readback','GET',endpoint,undefined,ownedToken);
   assert.deepEqual([independent.warningsOverride,independent.thresholds,independent.emailRequested],[false,[67,91],false]);
   const [reopened]=await Promise.all([wait('GET'),page.reload({waitUntil:'domcontentloaded'})]);
   assert.equal(reopened.status(),200);
   await mode.waitFor({state:'visible'});
   assert.equal(await mode.inputValue(),'off');
   assert.equal(await thresholds.inputValue(),'67, 91');
   assert.equal(await email.isChecked(),false);
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SubscriberWarningPreferences',passed:true,stage:'Owned subscriber warning mode thresholds and email preference persisted',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual subscriber warning preferences persisted and reopened on native WEB4.');
   return;
  }
  if(['subscription-personal-overage-drafts','subscription-personal-overage-retry'].includes(popupGroup)){
   stage='Load the real personal Usage and price catalogue';
   const settings=page.locator('#settings-modal-block.is-selected');
   const panel=settings.locator('#subscription-content #sub-usage-panel');
   const usagePath='/api/subscription/usage';
   const read=page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname===usagePath);
   const prices=page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname==='/api/subscription/overages/prices');
   const [loaded,pricing]=await Promise.all([read,prices,visitSignedInRoute('/subscription?tab=usage')]);
   assert.equal(loaded.status(),200);
   assert.equal(pricing.status(),200);
   const before=await loaded.json();
   assert.equal(before.payAsYouGoAvailable,true);
   assert.equal(before.monthlyOverageLimitUsd,5);
   const cap=panel.locator('#sub-overage-cap'),consent=panel.locator('#sub-overage-consent');
   await cap.waitFor({state:'visible'});
   assert.equal(await cap.inputValue(),'5');
   assert.equal(await consent.isChecked(),false);
   stage='Edit and read back draft cap and consent without submitting either';
   await cap.fill('7.25');
   await consent.check();
   assert.equal(await cap.inputValue(),'7.25');
   assert.equal(await consent.isChecked(),true);
   await consent.uncheck();
   await cap.fill('5');
   const independent=await context.request.get(proxyOrigin+usagePath,{headers:{Authorization:'Bearer '+ownedToken}});
   assert.equal(independent.status(),200);
   const after=await independent.json();
   for(const key of ['monthlyOverageLimitUsd','paidOverageTermsVersion','paidOverageTermsSha256','payAsYouGoEnabled'])assert.equal(after[key],before[key]);
   if(popupGroup==='subscription-personal-overage-retry'){
    stage='Retry the exact native no-charge personal billing request';
    const statementPath='/api/subscription/overages/statements';
    const payPath='/api/subscription/overages/pay-now';
    const readStatements=async()=>{
     const read=await context.request.get(proxyOrigin+statementPath,{headers:{Authorization:'Bearer '+ownedToken}});
     assert.equal(read.status(),200);
     return read.json();
    };
    assert.deepEqual(await readStatements(),[]);
    personalBillingMonth=new Date().toISOString().slice(0,7);
    const lost=page.waitForEvent('requestfailed',{predicate:r=>r.method()==='POST'&&new URL(r.url()).pathname===payPath});
    await panel.getByRole('button',{name:'Pay incurred overages now',exact:true}).click();
    await lost;
    const retry=panel.getByRole('button',{name:'Retry billing for '+personalBillingMonth,exact:true});
    const [retried]=await Promise.all([
     page.waitForResponse(r=>r.request().method()==='POST'&&new URL(r.url()).pathname===payPath),retry.click()]);
    assert.equal(retried.status(),200);
    const outcome=await retried.json();
    assert.equal(outcome.isError,false);
    assert.equal(outcome.noCharges,true);
    assert.equal(outcome.statement??null,null);
    await settings.getByText('There are no uninvoiced paid overages for '+personalBillingMonth+'.',{exact:true}).waitFor({state:'visible'});
    assert.deepEqual(await readStatements(),[]);
    assert.equal(personalBillingRetries,2);
   }
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:popupGroup==='subscription-personal-overage-retry'?'PersonalOverageRetry':'PersonalOverageDrafts',passed:true,stage,closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: native personal overage drafts changed locally with unchanged server settings.');
   return;
  }
  if(popupGroup==='subscription-usage-opt-out'){
   stage='Disable saved overages while pricing is unavailable';
   const settings=page.locator('#settings-modal-block.is-selected');
   const modal=settings.locator('#settings-tab-subscription #subscription-content');
   const usage=page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/subscription/usage'&&r.request().method()==='GET');
   await page.goto(origin+'/subscription?tab=usage',{waitUntil:'domcontentloaded'});
   const initial=await usage;
   assert.equal(initial.status(),200);
   assert.equal((await initial.json()).payAsYouGoEnabled,true);
   await modal.getByText('Could not load overage pricing.',{exact:true}).waitFor({state:'visible'});
   const disable=modal.getByRole('button',{name:'Disable future overages',exact:true});
   const saved=page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/subscription/toggle-pay-as-you-go'&&r.request().method()==='POST');
   await disable.click();
   const reply=await saved;
   assert.equal(reply.status(),200);
   const acknowledgement=await reply.json();
   assert.equal(acknowledgement.success,true);
   assert.equal(acknowledgement.payAsYouGoEnabled,false);
   const persisted=await context.request.get(proxyOrigin+'/api/subscription/usage',{headers:{Authorization:'Bearer '+ownedToken}});
   assert.equal(persisted.status(),200);
   assert.equal((await persisted.json()).payAsYouGoEnabled,false);
   await disable.waitFor({state:'hidden'});
   assert.equal(optOutWrites,1);
   assert.ok(optOutFailedPricing>=1);
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: saved overage opt-out persisted on isolated WEB4 while the pricing request failed.');
   return;
  }
  if(popupGroup==='subscription-statement-links'){
   stage='Read and display owned statement links';reportStatementStep('read');
   const settings=page.locator('#settings-modal-block.is-selected');
   const modal=settings.locator('#settings-tab-subscription #subscription-content');
   const [reply]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/subscription/overages/statements'&&r.request().method()==='GET'),
    page.goto(origin+'/subscription?tab=usage',{waitUntil:'domcontentloaded'})
   ]);
   assert.equal(reply.status(),200);
   const records=await reply.json();
   assert.equal(records.length,2);
   reportStatementStep('render');
   for(const [index,expected] of statementLinks.entries()){
    const stored=records.find(record=>record.id===expected._id);
    assert.deepEqual([stored.month,stored.hostedInvoiceUrl,stored.state],[expected.Month,expected.HostedInvoiceUrl,'open']);
    const row=modal.locator('.modal-item-row').filter({hasText:expected.Month});
    await row.waitFor({state:'visible'});
    const link=row.getByRole('link',{name:'View or pay Stripe invoice',exact:true});
    if(index===0){
     assert.equal(await link.getAttribute('href'),expected.HostedInvoiceUrl);
     assert.equal(await link.getAttribute('rel'),'noopener noreferrer');
    }else{
     await row.getByText('View or pay Stripe invoice unavailable',{exact:true}).waitFor({state:'visible'});
     assert.equal(await link.count(),0);
    }
    assert.equal(await row.getByRole('button',{name:'Retry this invoice',exact:true}).isVisible(),true);
   }
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   reportStatementStep('close');
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Usage kept both real statements visible and exposed only the valid invoice link.');
   return;
  }
  if(popupGroup==='security-history'){
   stage='Open Security history preferences';
   await page.locator('#dash-card-plan').click();
   const settings=page.locator('#settings-modal-block.is-selected');
   const security=settings.getByRole('button',{name:'Security',exact:true});
   const seal=settings.locator('#settings-seal-toggle');
   const purge=settings.locator('#settings-purge-select');
   const historyPaths=['/api/avatar/holon-seal','/api/avatar/version-purge'];
   const responseFor=(path,method)=>page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===path&&r.request().method()===method);
   const read=async()=>{
    const replies=await Promise.all([...historyPaths.map(path=>responseFor(path,'GET')),security.click()]);
    for(const reply of replies.slice(0,2))assert.equal(reply.status(),200);
    return Promise.all(replies.slice(0,2).map(async reply=>{
     const {result}=await reply.json();
     assert.equal(result.isError,false);
     return result.result;
    }));
   };
   const [initialSeal,initialPurge]=await read();
   assert.equal(initialSeal.nodeAvailable,false);
   assert.equal(initialPurge.nodeAvailable,false);
   assert.equal(initialPurge.globalDays,47);
   assert.equal(initialPurge.enabled,null,'Inheritance must be an explicit null on the wire');
   assert.equal(initialPurge.days,null,'Inherited retention must be an explicit null on the wire');
   stage='Persist only the avatar preferences';
   await page.waitForFunction(()=>document.getElementById('settings-seal-toggle')?.disabled===false);
   const sealTrack=settings.locator('label.settings-toggle:has(#settings-seal-toggle) .settings-toggle-track');
   const [sealed]=await Promise.all([responseFor(historyPaths[0],'POST'),sealTrack.click()]);
   assert.equal(await seal.isChecked(),true);
   assert.equal(sealed.status(),200);
   const [purged]=await Promise.all([responseFor(historyPaths[1],'POST'),purge.selectOption('false')]);
   assert.equal(purged.status(),200);
   stage='Save the owned effective history retention days in native WEB4';
   const days=settings.locator('#settings-purge-days-input');
   await days.fill('31');
   const [retention]=await Promise.all([responseFor(historyPaths[1],'POST'),days.press('Tab')]);
   assert.equal(retention.status(),200);
   await page.waitForFunction(()=>document.getElementById('settings-seal-badge')?.textContent==='On'&&
    document.getElementById('settings-purge-badge')?.textContent==='Never');
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   stage='Fresh Security read confirms stored preferences';
   await page.locator('#dash-card-plan').click();
   const [storedSeal,storedPurge]=await read();
   assert.equal(storedSeal.enabled,true);
   assert.equal(storedPurge.enabled,false);
   assert.equal(storedPurge.days,31);
   assert.equal(await days.inputValue(),'31');
   stage='Refresh sign-in records from native owned session storage';
   const path='/api/avatar/'+account.avatar.id+'/sessions';
   const refresh=settings.locator('#settings-sessions-refresh');
   await refresh.waitFor({state:'visible'});
   const [reloaded]=await Promise.all([responseFor(path,'GET'),refresh.click()]);
   assert.equal(reloaded.status(),200);
   const rawRecords=await reloaded.json(),envelope=typeof rawRecords.isError==='boolean'?rawRecords:rawRecords.result;
   assert.equal(envelope.isError,false);
   const records=envelope.result;
   assert.ok(records.totalSessions>=1);
   await page.waitForFunction(count=>document.querySelectorAll('#settings-sessions-list > p').length===count,records.totalSessions);
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual Security preference writes and readback while both node features stayed off.');
   return;
  }
  if(popupGroup==='header-search'){
   stage='Open Global Search from the header button';
   const search=page.locator('#global-search-modal-block');
   await search.waitFor({state:'attached'});
   await page.locator('header').getByRole('button',{name:'Search',exact:true}).click();
   const input=search.locator('#gs-input');
   await input.waitFor({state:'visible'});
   await search.getByRole('button',{name:'Avatars',exact:true}).click();
   stage='Render an exact stored avatar from WEB4 search';
   const [reply]=await Promise.all([
    page.waitForResponse(response=>{
     const url=new URL(response.url());
     return url.pathname==='/api/avatar/search-directory'&&url.searchParams.get('query')===recipient.username;
    }),
    (async()=>{await input.fill(recipient.username);await input.press('Enter');})()
   ]);
   assert.equal(reply.status(),200);
   const raw=await reply.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
   assert.equal(body.isError,false);
   const stored=body.result.find(row=>row.id===recipient.avatar.id);
   assert.ok(stored,'The owned avatar must be present in the actual directory results.');
   await search.getByText(stored.name||stored.username||stored.id,{exact:true}).waitFor();
   await search.locator('#global-search-modal-close-btn').click();
   await search.waitFor({state:'hidden'});
   stage='Dashboard Search opens the persisted Avatar directory';
   const dashboardSearch=page.locator('#dashboard button[onclick*="openSearchModal"]');
   const directory=page.locator('#search-modal-block');
   await directory.waitFor({state:'attached'});
   await dashboardSearch.click();
   await directory.waitFor({state:'visible'});
   await directory.locator('#search-avatar-input').fill(recipient.username);
   const [directoryReply]=await Promise.all([
    page.waitForResponse(response=>{
     const url=new URL(response.url());
     return url.pathname==='/api/avatar/search-directory'&&url.searchParams.get('query')===recipient.username;
    }),
    directory.locator('#search-avatar-btn').click()
   ]);
   assert.equal(directoryReply.status(),200);
   const directoryRaw=await directoryReply.json();
   const directoryBody=typeof directoryRaw.isError==='boolean'?directoryRaw:directoryRaw.result;
   assert.equal(directoryBody.isError,false);
   assert.ok(directoryBody.result.some(row=>row.id===recipient.avatar.id));
   await directory.locator('[data-search-message="'+recipient.avatar.id+'"]').waitFor({state:'visible'});
   stage='Close the Avatar directory using its button and Escape';
   await directory.getByRole('button',{name:'Close',exact:true}).click();
   await directory.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   await dashboardSearch.click();
   await directory.waitFor({state:'visible'});
   await page.keyboard.press('Escape');
   await directory.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'HeaderSearch',passed:true,stage:'Header and Dashboard search loaded owned data and dismissed normally',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: header Search button opened Global Search, rendered the owned WEB4 avatar and closed.');
   return;
  }
  if(['header-sign-out','header-grouped-sign-out'].includes(popupGroup)){
   stage='Read the current owned browser session before sign-out';
   ownedLogoutToken=await page.evaluate(()=>{
    const avatar=JSON.parse((window.portalSession||localStorage).getItem('avatar'));
    return avatar?.refreshToken||avatar?.RefreshToken||'';
   });
   assert.ok(ownedLogoutToken,'Browser sign-in must provide a revocable credential.');
   const menu=page.locator('header .nav__item--account');
   await menu.hover();
   stage='Beam Out and confirm the real WEB4 revoke response';
   const [response]=await Promise.all([
    page.waitForResponse(reply=>new URL(reply.url()).pathname==='/api/avatar/revoke-token'&&reply.request().method()==='POST'),
    menu.getByRole('link',{name:'Beam Out',exact:true}).click()
   ]);
   assert.equal(response.status(),200);
   const raw=await response.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
   assert.equal(body.isError,false);
   assert.equal(ownedLogoutPosts,1);
   await page.waitForFunction(()=>(window.portalSession||localStorage).getItem('loggedIn')==='false'&&!(window.portalSession||localStorage).getItem('avatar'));
   await page.locator('header #guest-links [data-signin="login"]').waitFor({state:'visible'});
   stage='Read back persisted revocation through the real WEB4 refresh route';
   const refresh=await fetch(new URL('/api/avatar/refresh-token',api),{
    method:'POST',
    headers:{'Content-Type':'application/json'},
    body:JSON.stringify({refreshToken:ownedLogoutToken}),
    signal:AbortSignal.timeout(10000)
   });
   const checked=await refresh.json(), checkedBody=typeof checked.isError==='boolean'?checked:checked.result;
   assert.equal(checkedBody.isError,true);
   assert.equal(await page.evaluate(()=>window.OLD_SIDE_MENU),popupGroup==='header-sign-out');
   await page.setViewportSize({width:390,height:844});
   const legacy=page.locator('.js-side-nav');
   const openLegacy=async label=>{
    if(!await legacy.evaluate(el=>el.classList.contains('is-visible')))await page.locator('.js-nav-trigger:visible').first().click();
    const entry=legacy.getByRole('link',{name:label,exact:true});
    await entry.scrollIntoViewIfNeeded();
    await entry.click({trial:true,timeout:10000});
    await entry.click({timeout:10000});
   };
   for(const [label,type] of [['Beam in','login'],['Sign up','signup']]){
    stage='Open signed-out legacy '+label;
    const form=page.locator('#'+type+'-form');
    await openLegacy(label);
    await form.waitFor({state:'visible'});
    await page.locator('.js-modal-block[data-type="'+type+'"].is-selected').getByRole('button',{name:'Close',exact:true}).click();
    await form.waitFor({state:'hidden'});
   }
   stage='Follow OPORTAL HOME from the signed-out legacy sidebar';
   await openLegacy('OPORTAL HOME');
   await page.waitForURL(origin+'/');
   await page.locator('.js-main-header').waitFor({state:'visible'});
   assert.notEqual(await page.evaluate(()=>(window.portalSession||localStorage).getItem('loggedIn')),'true');
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'HeaderSignOut',passed:true,stage:'Revoked owned refresh credential rejected after Beam Out',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: header Beam Out revoked the owned WEB4 refresh credential and returned to guest controls.');
   return;
  }
  if(['settings-mfa','settings-mfa-retry'].includes(popupGroup)){
   const settings=page.locator('#settings-modal-block');
   await settings.waitFor({state:'attached'});
   const accountMenu=page.locator('header .nav__item--account');
   await accountMenu.hover();
   await accountMenu.getByRole('link',{name:'Settings',exact:true}).click();
   await settings.waitFor({state:'visible'});
   const responseFor=(action,method)=>page.waitForResponse(r=>new URL(r.url()).pathname==='/api/avatar/mfa/'+action&&r.request().method()===method);
   const read=async pending=>{
    const response=await pending;
    const raw=await response.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(response.status(),200);assert.equal(body.isError,false);
    return body.result;
   };
   if(popupGroup==='settings-mfa-retry'){
    const security=settings.getByRole('button',{name:'Security',exact:true});
    stage='Read the actual Settings authenticator status refusal';
    await reachOwnedRateWindow(page);
    const [refused]=await Promise.all([responseFor('status','GET'),security.click()]);
    assert.equal(refused.status(),429);
    const retry=settings.getByRole('button',{name:'Retry status',exact:true});
    await retry.waitFor({state:'visible'});
    stage='Retry native authenticator status after the isolated rate window';
    await new Promise(resolve=>setTimeout(resolve,5100));
    const recovered=await read(Promise.all([responseFor('status','GET'),retry.click()]).then(([response])=>response));
    assert.equal(recovered.nodeEnabled,true);
    assert.equal(recovered.enabled,false);
    await settings.locator('#settings-mfa-status').filter({hasText:'Authenticator sign-in is off for your account.'}).waitFor({state:'visible'});
    await retry.waitFor({state:'hidden'});
    await settings.getByRole('button',{name:'Close',exact:true}).click();
    await settings.waitFor({state:'hidden'});
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SettingsAuthenticator',passed:true,stage:'Retry status recovered the actual native authenticator state',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Settings retried the real WEB4 authenticator status request.');
    return;
   }
   stage='Open Security and read the native authenticator status';
   const initial=await read(Promise.all([responseFor('status','GET'),settings.getByRole('button',{name:'Security',exact:true}).click()]).then(([response])=>response));
   assert.equal(initial.nodeEnabled,true);assert.equal(initial.enabled,false);
   ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const currentStatus=()=>account.call('saved MFA status','GET','/api/avatar/mfa/status',undefined,ownedToken,true);
   const manage=settings.locator('#settings-mfa-manage');
   const management=settings.locator('#settings-mfa-management');
   const act=action=>management.locator('[data-settings-mfa="'+action+'"]');
   await manage.click();
   await management.waitFor({state:'visible'});
   stage='Set up the owned authenticator';
   const enrol=await read(Promise.all([responseFor('enrol','POST'),act('enrol').click()]).then(([response])=>response));
   const authenticator=ownedAuthenticator(enrol.secret);
   try{
    await management.locator('#settings-mfa-enrolment').waitFor({state:'visible'});
    assert.ok(await management.locator('#settings-mfa-secret').textContent()===enrol.secret);
    const code=management.locator('#settings-mfa-code');
    stage='Confirm the saved authenticator with the issued setup key';
    await code.fill(await authenticator.next());
    const confirmed=await read(Promise.all([responseFor('confirm','POST'),act('confirm').click()]).then(([response])=>response));
    assert.ok(Array.isArray(confirmed.recoveryCodes)&&confirmed.recoveryCodes.length>0);
    await management.locator('#settings-mfa-recovery-result').waitFor({state:'visible'});
    assert.ok(await management.locator('#settings-mfa-recovery-codes').textContent()===confirmed.recoveryCodes.join(String.fromCharCode(10)));
    const enabled=await currentStatus();
    assert.equal(enabled.enabled,true);assert.equal(enabled.recoveryCodesLeft,confirmed.recoveryCodes.length);

    stage='Replace recovery codes through the shipping form';
    await code.fill(await authenticator.next());
    const replacement=await read(Promise.all([responseFor('recovery-codes','POST'),act('recovery-codes').click()]).then(([response])=>response));
    assert.ok(replacement.recoveryCodes.length>0&&replacement.recoveryCodes.every(code=>!confirmed.recoveryCodes.includes(code)));
    await management.locator('#settings-mfa-recovery-result').waitFor({state:'visible'});
    assert.ok(await management.locator('#settings-mfa-recovery-codes').textContent()===replacement.recoveryCodes.join(String.fromCharCode(10)));
    assert.equal((await currentStatus()).recoveryCodesLeft,replacement.recoveryCodes.length);
    await act('close').click();
    await management.waitFor({state:'hidden'});
    assert.ok((await management.locator('#settings-mfa-secret').textContent())==='');
    assert.ok((await management.locator('#settings-mfa-recovery-codes').textContent())==='');

    stage='Disable MFA with one owned replacement recovery code';
    await manage.click();
    await management.locator('#settings-mfa-disable-area').waitFor({state:'visible'});
    await management.locator('#settings-mfa-recovery').fill(replacement.recoveryCodes[0]);
    const disabled=await read(Promise.all([responseFor('disable','POST'),act('disable').click()]).then(([response])=>response));
    assert.equal(disabled,true);assert.equal((await currentStatus()).enabled,false);
    assert.equal(settingsMfaWrites,4);
    await management.waitFor({state:'hidden'});
   }finally{authenticator.clear();}
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SettingsAuthenticator',passed:true,stage:'Enrol confirm replace recovery codes and disable saved native MFA',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Settings completed the owned WEB4 authenticator lifecycle with independent status reads.');
   return;
  }
  if(['web4-direct-links','web4-avatar-alias','web4-direct-utilities'].includes(popupGroup)){
   const utilities=popupGroup==='web4-direct-utilities';
   const avatarOnly=popupGroup==='web4-avatar-alias';
   const routes=avatarOnly?[{route:'/avatar',expectedPath:'/avatar-popup',modal:'avatar',endpoint:'/api/avatar/profile',check:result=>assert.equal(result.profile.avatarId,account.avatar.id)}]:utilities?[
    {route:'/files',modal:'files',endpoint:'/api/files/get-all-files-stored-for-current-logged-in-avatar',close:'#files-close-btn'},
    {route:'/clan',modal:'clan',endpoint:'/api/clan',close:'#clan-close-btn'}
   ]:[
    {route:'/avatar-popup',modal:'avatar',endpoint:'/api/avatar/profile',check:result=>assert.equal(result.profile.avatarId,account.avatar.id)},
    {route:'/wallet',modal:'wallet',endpoint:'/api/wallet/avatar/'+account.avatar.id+'/wallets/false/false',selector:'#wallet-grid-empty'},
    {route:'/nft',modal:'nft',endpoint:'/api/nft/load-all-nfts-for-avatar/'+account.avatar.id,check:result=>assert.ok(Array.isArray(result))},
    {route:'/karma',modal:'karma',endpoint:'/api/karma/activity',selector:'#karma-records-list'},
    {route:'/messages',modal:'messaging',endpoint:'/api/messaging/messages',check:result=>assert.ok(Array.isArray(result))}
   ];
   for(const entry of routes){
    stage='Authenticated direct entry '+entry.route;
    reportBrowserPhase('direct'+entry.route.replace('/','-')+'-navigate');
    const [response]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname===entry.endpoint&&r.request().method()==='GET'),
     page.goto(origin+entry.route,{waitUntil:'domcontentloaded'}).then(navigation=>assert.equal(navigation.status(),200))]);
    if(response.status()!==200)stage='Direct '+entry.modal+' returned HTTP '+response.status();
    assert.equal(response.status(),200);
    const payload=await response.json(), body=typeof payload.isError==='boolean'?payload:payload.result;
    assert.equal(body.isError,false);
    if(entry.check)entry.check(body.result);
    reportBrowserPhase('direct'+entry.route.replace('/','-')+'-view');
    const modal=page.locator('#'+entry.modal+'-modal-block');
    await modal.waitFor({state:'visible'});
    if(entry.modal==='avatar'){
     await page.waitForFunction(()=>document.getElementById('av-username')?.disabled===false);
     const saved=await page.evaluate(()=>({active:JSON.parse(window.portalSession.getItem('avatar')),remembered:localStorage.getItem('avatar')}));
     assert.equal(saved.active.id,account.avatar.id);
     assert.equal(saved.remembered,null);
    }
    if(entry.selector)await modal.locator(entry.selector).waitFor({state:'visible'});
    assert.equal(new URL(page.url()).pathname,entry.expectedPath||entry.route);
    await modal.locator(entry.close||'#'+entry.modal+'-modal-close-btn').click();
    await modal.waitFor({state:'hidden'});
   }
   if(utilities){
    stage='Direct Settings opens the native routing preferences';
    const navigation=await page.goto(origin+'/settings',{waitUntil:'domcontentloaded'});
    assert.equal(navigation.status(),200);
    assert.equal(new URL(page.url()).pathname,'/settings');
    const settings=page.locator('#settings-modal-block');
    await settings.waitFor({state:'visible'});
    await settings.locator('[data-tab="preferences"]').click();
    const [routing]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname==='/api/settings/hyperdrive-settings'&&r.request().method()==='GET'),
     settings.getByRole('button',{name:'Manage Provider Routing'}).click()
    ]);
    assert.equal(routing.status(),200);
    const settingsBody=await routing.json();
    assert.equal(settingsBody.isError,false);
    const hyperdrive=page.locator('#hd-modal-block');
    await hyperdrive.locator('#hd-settings-form').waitFor({state:'visible'});
    await hyperdrive.locator('#hd-close-btn').click();
    await hyperdrive.waitFor({state:'hidden'});
   }
   stage='Direct routes browser script check';
   if(errors[1])stage='Direct routes browser script '+errors[1];
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Authenticated direct routes loaded real WEB4 responses and rendered the corresponding popups.');
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'Web4DirectLinks',passed:true,stage:avatarOnly?'Configured Avatar redirect loaded the exact native profile':utilities?'Files Clans and Settings native direct routes':'Avatar Wallet NFT Karma and Messages direct native routes',closePassed:true}]));
   return;
  }
  if(popupGroup==='holon-designer-direct'){
   stage='Open the direct Holon Designer after native WEB4 sign-in';
   await visitSignedInRoute('/holon-designer');
   const designer=page.locator('#holon-designer-modal-block');
   await designer.waitFor({state:'visible'});
   await designer.locator('#holon-designer-name').fill('OwnedPortalSchema');
   const canvas=designer.locator('#holon-designer-canvas');
   await canvas.getByText('OwnedPortalSchema',{exact:true}).waitFor();
   stage='Add a required typed field and remove an optional field';
   await designer.locator('#holon-designer-field-name').fill('Entries');
   await designer.locator('#holon-designer-field-type').selectOption('int');
   await designer.locator('#holon-designer-field-required').check();
   await designer.locator('#holon-designer-add-field-btn').click();
   const added=designer.locator('.holon-designer-field-row').filter({hasText:'Entries'});
   await added.locator('.holon-designer-field-req').waitFor();
   await canvas.getByText('int',{exact:true}).waitFor();
   const removed=designer.locator('.holon-designer-field-row').filter({hasText:'Description'});
   await removed.getByRole('button').click();
   await removed.waitFor({state:'hidden'});
   await canvas.getByText('Description',{exact:true}).waitFor({state:'hidden'});
   stage='Export the exact browser-generated schema and read back its saved bytes';
   const [download]=await Promise.all([page.waitForEvent('download'),designer.locator('#holon-designer-export-btn').click()]);
   assert.equal(download.suggestedFilename(),'OwnedPortalSchema-schema.json');
   try{
    assert.deepEqual(JSON.parse(await fs.readFile(await download.path(),'utf8')),{
     holonType:'OwnedPortalSchema',fields:{
      Id:{type:'Guid',required:true},Name:{type:'string',required:true},
      CreatedDate:{type:'DateTime',required:false},Entries:{type:'int',required:true}
     }
    });
   }finally{await download.delete();}
   stage='Open the real STARNET publishing guide and close with Escape and the Close button';
   await verifyPublicTab('https://starnet.oasisomniverse.one/#cli',()=>designer.getByRole('link',{name:'STARNET publishing guide',exact:true}).click());
   await page.keyboard.press('Escape');
   await designer.waitFor({state:'hidden'});
   await visitSignedInRoute('/holon-designer');
   await designer.locator('#holon-designer-modal-close-btn').click();
   await designer.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'HolonDesignerDirect',passed:true,stage:'Direct Designer exported exact schema bytes and opened the publishing guide',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Holon Designer exported its exact browser-generated schema after native sign-in.');
   return;
  }
  async function openSidebarLink(sections,label,grouped=false){
   assert.equal(await page.evaluate(()=>window.OLD_SIDE_MENU),!grouped);
   const menu=page.locator('.js-side-nav');
   if(!await menu.evaluate(el=>el.classList.contains('is-visible')))await page.locator('.js-nav-trigger:visible').first().click();
   let scope=menu;
   for(const name of sections){
    const heading=scope.getByRole('link',{name,exact:true});
    const submenu=heading.locator('..').locator(':scope > .sub-menu');
    await page.waitForFunction(element=>window.jQuery(element).queue('fx').length===0,await submenu.elementHandle());
    if(!await heading.evaluate(el=>el.classList.contains('submenu-open')))await heading.click();
    scope=submenu;
   }
   const link=scope.getByRole('link',{name:label,exact:true});
   await link.waitFor({state:'visible',timeout:10000});
   await link.scrollIntoViewIfNeeded();
   await link.click({trial:true,timeout:10000});
   await link.click({timeout:10000});
  }
  const openLegacySidebarLink=(section,label)=>openSidebarLink([section],label);
  async function visitSignedInRoute(route){
   const authenticated=await page.evaluate(async()=>{
    await window.jwtReadyPromise;
    return (window.portalSession||localStorage).getItem('loggedIn')==='true';
   });
   assert.equal(authenticated,true);
   let navigation;
   try{navigation=await page.goto(origin+route,{waitUntil:'commit'});}
   catch(error){
    const details=String(error.message||'');
    const reason=details.match(/net::(ERR_[A-Z_]+)/)?.[1]||
     (/interrupted/i.test(details)?'navigation interrupted':'navigation failed');
    stage='Direct '+route.slice(1).replaceAll('-',' ')+' '+reason;
    throw error;
   }
   assert.equal(navigation.status(),200);
   await page.waitForURL(origin+route,{waitUntil:'domcontentloaded'});
  }

  if(popupGroup==='web4-onode-lifecycle'){
   const {node,supervisor}=ownedLifecycle;
   const base='/api/v1/onode';
   const headers={Authorization:'Bearer '+ownedToken,'Cache-Control':'no-cache'};
   const processProbe="const fs=require('node:fs');try{const line=fs.readFileSync('/proc/'+process.argv[1]+'/cmdline','utf8');process.exit(line.includes('NextGenSoftware.OASIS.API.ONODE.WebAPI.dll')?0:3);}catch(e){process.exit(e.code==='ENOENT'?3:1);}";
   const ownedState=async (expected,previous)=>{
    const deadline=Date.now()+45000;
    let lastHttp,lastStatus,lastPid;
    do{
     const reply=await context.request.get(proxyOrigin+base+'/node-state/'+node,{headers,timeout:5000});
     lastHttp=reply.status();
     if(lastHttp===200){
      const data=await reply.json();
      assert.equal(data.nodeId,node);
      assert.equal(data.avatarId,account.avatar.id);
      const web4=data.services.find(row=>row.id==='web4');
      const status=String(web4?.status).toLowerCase();
      lastStatus=status;lastPid=web4?.pid;
      if(status===expected){
       const pid=web4.pid;
       const validPid=Number.isInteger(pid)&&pid>1;
       const probe=validPid?spawnSync('docker',['exec',supervisor,'node','-e',processProbe,String(pid)],{encoding:'utf8',timeout:5000}).status:3;
       if(expected==='stopped'&&probe===3)return web4;
       if(expected==='running'&&validPid&&pid!==previous&&probe===0)return web4;
      }
     }else assert.equal(reply.status(),404);
     await new Promise(resolve=>setTimeout(resolve,1000));
    }while(Date.now()<deadline);
    const log=spawnSync('docker',['logs','--tail','100',supervisor],{encoding:'utf8',timeout:9000});
    const raw=(log.stdout||'')+'\n'+(log.stderr||'');
    const reason=[[/authorization was rejected/i,'bridge denied'],[/invalid.*header|invalid.*URI/i,'bridge header invalid'],[/permission denied/i,'permission denied'],[/no remote polling was started/i,'missing bridge credential'],[/404.*Not Found/i,'native route not found'],[/HolonBridge state push failed/i,'state push failed'],[/Now listening/i,'supervisor listening']].find(([pattern])=>pattern.test(raw))?.[1]||'unknown';
    const status=['running','stopped','notinstalled','starting','stopping','degraded','crashed'].includes(lastStatus)?lastStatus:'unknown';
    stage='Supervisor expected '+expected+' HTTP '+lastHttp+' state '+status+' pid '+(Number.isInteger(lastPid)?lastPid:'none')+' '+reason;
    throw Error('The private supervisor did not report the expected native process state.');
   };
   stage='Discover the exact registered supervisor and its stopped real WEB4 child';
   await ownedState('stopped');
   await visitSignedInRoute('/onode');
   const modal=page.locator('#onode-modal-block'), nodeSelect=modal.locator('#onode-target');
   await nodeSelect.locator('option[value="'+node+'"]').waitFor({state:'attached'});
   await nodeSelect.selectOption(node);
   await modal.locator('[data-tab="services"]').click();
   const webRow=modal.locator('#onode-services-grid .onode-svc-row').filter({has:page.getByText('web4',{exact:true})});
   await webRow.waitFor({state:'visible'});
   page.on('dialog',async dialog=>{
    if(!/^(?:Stop|Restart) (?:the selected node services|web4)[?]$/.test(dialog.message())){await dialog.dismiss();return;}
    await dialog.accept();
   });
   let pid;
   for(const [command,service] of [['Start','all'],['Restart','all'],['Stop','all'],['Start','web4'],['Restart','web4'],['Stop','web4']]){
    stage='Execute '+command+' for owned '+service+' and read the real process state';
    const button=service==='all'?modal.locator('#onode-'+command.toLowerCase()+'-btn'):webRow.locator('[data-command="'+command+'"]');
    const [ack]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname===base+'/commands'&&r.request().method()==='POST'),
     button.click({timeout:22000})
    ]);
    assert.equal(ack.status(),200);
    const commandId=(await ack.json()).commandId;
    assert.match(commandId,/^[a-f0-9-]{36}$/);
    let outcome;
    for(let attempt=0;attempt<3;attempt++){
     const completed=await context.request.get(proxyOrigin+base+'/commands/'+commandId+'?waitMilliseconds=10000',{headers,timeout:12000});
     assert.equal(completed.status(),200);
     outcome=await completed.json();
     if(['Done','Error'].includes(outcome.status))break;
    }
    assert.equal(outcome.targetNodeId,node);assert.equal(outcome.command,command);
    assert.equal(outcome.service,service);assert.equal(outcome.status,'Done');
    const state=await ownedState(command==='Stop'?'stopped':'running',pid);
    if(command!=='Stop')assert.equal(state.port,18790);
    await modal.locator('#onode-refresh-btn').click();
    await webRow.getByText(command==='Stop'?'Stopped':'Running',{exact:true}).waitFor({state:'visible',timeout:18000});
    pid=state.pid;
   }
   assert.equal(ownedLifecycle.commandIndex,6);
   await modal.locator('#onode-close-btn').click();
   await modal.waitFor({state:'hidden'});assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'ONODELifecycle',passed:true,stage:'All six owned native node and service lifecycle writes verified',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: OPORTAL started stopped and restarted a real packaged WEB4 child at both scopes.');
   return;
  }
  if(popupGroup==='web4-onode-providers'){
   stage='Open ONODE and read the real supervisor provider lists';
   await visitSignedInRoute('/onode');
   const block=page.locator('#onode-modal-block');
   await block.locator('#onode-target').waitFor({state:'visible'});
   const endpoint='/api/v1/onode/providers';
   const read=role=>page.waitForResponse(response=>{
    const url=new URL(response.url());
    return url.pathname===endpoint&&url.searchParams.get('role')===role&&response.request().method()==='GET';
   });
   const rows=async response=>{
    assert.equal(response.status(),200);
    const body=await response.json();
    assert.ok(Array.isArray(body));
    return body;
   };
   const getProvider=(route,name)=>route.find(row=>row.providerType===name);
   const [initial]=await Promise.all([read('failover'),block.locator('[data-tab="providers"]').click()]);
   assert.equal(getProvider(await rows(initial),'MongoDBOASIS').priority,1);
   const role=block.locator('#onode-provider-role');
   await role.waitFor({state:'visible'});
   assert.equal(await role.inputValue(),'failover');
   stage='Switch to the persisted native replication policy';
   const [changed]=await Promise.all([read('replication'),role.selectOption('replication')]);
   const inherited=await rows(changed);
   assert.equal(getProvider(inherited,'MongoDBOASIS').priority,1);
   let revision=getProvider(inherited,'SQLLiteDBOASIS').revision;
   assert.equal(getProvider(inherited,'SQLLiteDBOASIS').isEnabled,false);
   const target=block.locator('#onode-providers-grid .onode-svc-row').filter({has:page.getByText('SQLLiteDBOASIS',{exact:true})});
   for(const [action,button,expected] of [
    ['enable','Include',[true,2]],
    ['priority','Move provider earlier',[true,1]],
    ['priority','Move provider later',[true,2]],
    ['disable','Remove',[false,0]]
   ]){
    stage='Save supervisor provider '+action+' and verify exact persisted readback';
    const [saved]=await Promise.all([
     page.waitForResponse(response=>new URL(response.url()).pathname===endpoint+'/SQLLiteDBOASIS/'+action&&response.request().method()==='PUT'),
     target.getByRole('button',{name:button,exact:true}).click()
    ]);
    assert.equal(saved.status(),200);
    assert.equal((await saved.json()).reloadRequired,true);
    const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
    const current=await context.request.get(proxyOrigin+endpoint+'?role=replication',{headers:{Authorization:'Bearer '+token,'Cache-Control':'no-cache'}});
    const nativeRows=await rows(current);
    const confirmed=getProvider(nativeRows,'SQLLiteDBOASIS');
    assert.equal(getProvider(nativeRows,'MongoDBOASIS').priority,expected[1]===1?2:1);
    await target.getByText(expected[0]?String(expected[1]):'—',{exact:true}).waitFor({state:'visible'});
    assert.deepEqual([confirmed.isEnabled,confirmed.priority],expected);
    assert.notEqual(confirmed.revision,revision);
    revision=confirmed.revision;
    await target.getByText(expected[0]?'Included':'Excluded',{exact:true}).waitFor({state:'visible'});
   }
   assert.equal(onodeProviderWrites,4);
   await block.locator('#onode-close-btn').click();
   await block.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'ONODEProviders',passed:true,stage:'Actual supervisor provider role enable priority disable and readback',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: ONODE saved and re-read four mutations on the actual owned ONODE supervisor.');
   return;
  }
  if(['web4-search-onode-direct','web4-avatar-search-direct','web4-onode-direct'].includes(popupGroup)){
   if(popupGroup!=='web4-onode-direct'){
    stage='Direct Avatar Search reads the persisted owned directory entry';
    await visitSignedInRoute('/search');
    const directory=page.locator('#search-modal-block');
    await directory.waitFor({state:'visible'});
    await directory.locator('#search-avatar-input').fill(recipient.username);
    const [lookup]=await Promise.all([
     page.waitForResponse(response=>{
      const url=new URL(response.url());
      return url.pathname==='/api/avatar/search-directory'&&url.searchParams.get('query')===recipient.username;
     }),
     directory.locator('#search-avatar-btn').click()
    ]);
    assert.equal(lookup.status(),200);
    const raw=await lookup.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    assert.ok(body.result.some(row=>row.id===recipient.avatar.id));
    await directory.locator('[data-search-message="'+recipient.avatar.id+'"]').waitFor({state:'visible'});
    await directory.getByRole('button',{name:'Close',exact:true}).click();
    await directory.waitFor({state:'hidden'});
   }
   if(popupGroup!=='web4-avatar-search-direct'){
    stage='Direct ONODE opens with the native node discovery options';
    const [discovery]=await Promise.all([
     page.waitForResponse(response=>new URL(response.url()).pathname==='/api/v1/onode/active-nodes'),
     visitSignedInRoute('/onode')
    ]);
    stage='Direct ONODE native discovery HTTP '+discovery.status();
    assert.equal(discovery.status(),200);
    const nodes=await discovery.json();
    assert.ok(Array.isArray(nodes));
    const onode=page.locator('#onode-modal-block');
    await onode.locator('#onode-target').waitFor({state:'visible'});
    await page.waitForFunction(ids=>JSON.stringify(Array.from(document.querySelectorAll('#onode-target option'),option=>option.value))===JSON.stringify(['',...ids]),nodes.map(node=>node.nodeId));
    if(popupGroup==='web4-onode-direct'){
     const endpoint='/api/v1/onode/';
     const watch=route=>page.waitForResponse(response=>new URL(response.url()).pathname===endpoint+route);
     const panel=async(tab,route)=>{
      stage='Open native ONODE '+tab+' tab';
      const [response]=await Promise.all([watch(route),onode.locator('.onode-tab[data-tab="'+tab+'"]').click()]);
      assert.equal(response.status(),200);
      const raw=await response.json(),result=typeof raw.isError==='boolean'?raw:raw.result;
      assert.equal(result.isError,false);
      await onode.locator('#onode-tab-'+tab).waitFor({state:'visible'});
      await onode.locator('#onode-modal-status').waitFor({state:'hidden'});
      return result.result;
     };
     await onode.locator('#onode-modal-status').waitFor({state:'hidden'});
     const info=await panel('overview','info');
     assert.ok(info.version);
     assert.ok((await onode.locator('#onode-info-grid').textContent()).includes(info.version));
     await panel('services','status');
     await onode.getByText('Select a registered node to see its reported services and control each service.',{exact:true}).waitFor();
     const metrics=await panel('metrics','metrics');
     assert.equal(typeof metrics.cpuUsage,'number');
     await onode.getByText('CPU (%)',{exact:true}).waitFor();
     const logs=await panel('logs','logs');
     assert.ok(Array.isArray(logs));
     await onode.locator('#onode-clear-logs-btn').click();
     assert.equal(await onode.locator('#onode-logs').textContent(),'');
     const peers=await panel('peers','peers');
     assert.ok(Array.isArray(peers));
     assert.equal(await onode.locator('#onode-peers-list .onode-peer-row').count(),peers.length);
     const config=await panel('config','public-config');
     assert.equal(config.schemaVersion,'onode-public-config-v1');
     const displayed=JSON.parse(await onode.locator('#onode-config').textContent());
     assert.equal(displayed.hyperDriveMode,config.oasisDna.hyperDriveMode);
     const dna=await panel('oasisdna','public-config');
     const publicView=JSON.parse(await onode.locator('#onode-oasisdna').textContent());
     assert.equal(publicView.hyperDriveMode,dna.oasisDna.hyperDriveMode);
     stage='Refresh the API managed ONODE then enable one live update';
     const [refresh]=await Promise.all([watch('status'),onode.locator('#onode-refresh-btn').click()]);
     assert.equal(refresh.status(),200);
     await onode.locator('#onode-modal-status').waitFor({state:'hidden'});
     const live=onode.locator('#onode-live-updates');
     const [liveRead]=await Promise.all([watch('status'),live.check()]);
     assert.equal(liveRead.status(),200);
     await live.uncheck();
     await onode.locator('#onode-modal-status').waitFor({state:'hidden'});
     stage='Open ONODE Providers and its actual HyperDrive configuration';
     const [providers]=await Promise.all([watch('providers'),onode.locator('.onode-tab[data-tab="providers"]').click()]);
     assert.equal(providers.status(),503);
     const [routing]=await Promise.all([
      page.waitForResponse(response=>new URL(response.url()).pathname==='/api/settings/hyperdrive-settings'),
      onode.getByRole('button',{name:'Open HyperDrive routing',exact:true}).click()
     ]);
     assert.equal(routing.status(),200);
     const hd=page.locator('#hd-modal-block');
     await hd.locator('#hd-settings-form').waitFor({state:'visible'});
     await hd.locator('#hd-close-btn').click();
     await hd.waitFor({state:'hidden'});
    }else{
     await onode.locator('#onode-close-btn').click();
     await onode.waitFor({state:'hidden'});
    }
   }
   assert.deepEqual(errors,[]);
   const verified=popupGroup==='web4-avatar-search-direct'?'Direct Search matched the persisted avatar':popupGroup==='web4-onode-direct'?'ONODE native tabs refresh logs live updates and routing handoff passed':'Direct Search and ONODE matched native WEB4 directory and node discovery';
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SearchAndOnodeDirect',passed:true,stage:verified,closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Direct Search and ONODE rendered their real WEB4 results.');
   return;
  }

  async function verifyPublicTab(link,open){
   const target=new URL(link);
   if(target.hostname==='oasisomniverse.one')target.hostname='www.oasisomniverse.one';
   const [opened,reply]=await Promise.all([
    context.waitForEvent('page'),
    context.waitForEvent('response',response=>response.request().isNavigationRequest()&&new URL(response.url()).pathname===target.pathname&&new URL(response.url()).origin===target.origin),
    open()
   ]);
   assert.equal(reply.status(),200);
   await opened.waitForLoadState('domcontentloaded');
   assert.equal(opened.url(),target.href);
   assert.equal(await opened.evaluate(()=>window.opener),null);
   assert.ok((await opened.title()).trim());
   if(target.hash)await opened.locator(target.hash).waitFor({state:'attached'});
   await opened.close();
  }
  if(['sidebar-legacy-platform','sidebar-grouped-platform'].includes(popupGroup)){
   const grouped=popupGroup==='sidebar-grouped-platform';
   for(const [label,link,sections=['OASIS Platform']] of publicDocuments){
    stage='Open public '+label+' from OASIS Platform';
    await verifyPublicTab(link,()=>openSidebarLink(sections,label,grouped));
   }
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SidebarPlatform',passed:true,stage:grouped?'Grouped platform documents and STARNET CLI guide opened':'Legacy platform submenu opened four public documents and sections',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Platform opened four exact public destinations with no opener.');
   return;
  }

  if(['sidebar-web4','sidebar-grouped-account','sidebar-network','sidebar-grouped-network'].includes(popupGroup)){
   const grouped=['sidebar-grouped-account','sidebar-grouped-network'].includes(popupGroup);
   assert.equal(await page.evaluate(()=>window.OLD_SIDE_MENU),!grouped);
   const network=['sidebar-network','sidebar-grouped-network'].includes(popupGroup);
   const sectionLabel=network?'Network':'Account';
   const nav=page.locator('.js-side-nav');
   const trigger=page.locator('.js-nav-trigger:visible').first();
   const section=nav.locator('.side__item').filter({has:page.getByRole('link',{name:sectionLabel,exact:true})});
   const read=async(path,action)=>{
    const [response]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===path.toLowerCase()&&r.request().method()==='GET'),action()]);
    assert.equal(response.status(),200);
    const raw=await response.json();
    if(path==='/api/v1/onode/active-nodes'&&Array.isArray(raw))return raw;
    const body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    return body.result;
   };
   const accountLinks=[
    ['My Avatar','#avatar-modal-block','#avatar-modal-close-btn','/api/avatar/profile'],
    ['Wallet','#wallet-modal-block','#wallet-modal-close-btn','/api/wallet/avatar/'+account.avatar.id+'/wallets/false/false'],
    ['NFT Wallet','#nft-modal-block','#nft-modal-close-btn','/api/nft/load-all-nfts-for-avatar/'+account.avatar.id],
    ['Karma','#karma-modal-block','#karma-modal-close-btn','/api/karma/activity'],
    ['Messages & Chat','#messaging-modal-block','#messaging-modal-close-btn','/api/messaging/messages'],
    ['Search Avatars','#search-modal-block','#search-modal-close-btn'],
    ['Gifts','#gifts-modal-block','#gifts-close-btn','/api/gifts/my-gifts'],
    ['Clans','#clan-modal-block','#clan-close-btn','/api/clan'],
    ['My Files','#files-modal-block','#files-close-btn','/api/files/get-all-files-stored-for-current-logged-in-avatar'],
    ['Subscription','#settings-modal-block','#settings-modal-close-btn'],
    ['Settings','#settings-modal-block','#settings-modal-close-btn']
   ];
   const networkLinks=[
    ['HyperDrive','#hd-modal-block','#hd-close-btn','/api/hyperdrive/status'],
    ['Provider activity','#chain-explorer-modal-block','#chain-explorer-modal-close-btn','/api/karma/activity'],
    ['ONODE','#onode-modal-block','#onode-close-btn','/api/v1/onode/active-nodes']
   ];
   for(const [label,modalSelector,closeSelector,endpoint] of network?networkLinks:accountLinks){
    const description=label.replace(' & ',' and ');
    stage='Expand '+sectionLabel+' sidebar for '+description;
    const accountLink=section.getByRole('link',{name:sectionLabel,exact:true});
    if(!await nav.evaluate(el=>el.classList.contains('is-visible')))await trigger.click();
    const submenu=section.locator('.sub-menu').first();
    await page.waitForFunction(element=>window.jQuery(element).queue('fx').length===0,await submenu.elementHandle());
    if(!await accountLink.evaluate(el=>el.classList.contains('submenu-open')))await accountLink.click();
    const link=label==='Subscription'&&grouped
     ?section.getByRole('link',{name:/^Subscription(?:\s|$)/})
     :section.getByRole('link',{name:label,exact:true});
    await link.waitFor({state:'visible'});
    await link.scrollIntoViewIfNeeded();
    await link.click({trial:true});
    const modal=page.locator(modalSelector);
    await modal.waitFor({state:'attached'});
    stage='Open '+sectionLabel+' sidebar '+description;
    if(endpoint){
     const stored=await read(endpoint,async()=>{
      await link.click();
      await modal.waitFor({state:'visible'});
     });
     if(label==='My Avatar')assert.equal(stored.profile.avatarId,account.avatar.id);
     if(label==='HyperDrive')assert.ok(stored&&typeof stored==='object');
     if(label==='Provider activity'){
      assert.ok(Array.isArray(stored));
      const status=stored.length?stored.length+' recent records':'No provider activity yet.';
      await modal.getByText(status,{exact:true}).waitFor({state:'visible'});
     }
     if(label==='ONODE'){
      assert.ok(Array.isArray(stored));
      await page.waitForFunction(ids=>JSON.stringify(Array.from(document.querySelectorAll('#onode-target option'),option=>option.value))===JSON.stringify(['',...ids]),stored.map(node=>node.nodeId));
     }
    }else{
     await link.click();
     await modal.waitFor({state:'visible'});
     if(label==='Search Avatars'){
      await modal.locator('#search-avatar-input').fill(recipient.username);
      const avatars=await read('/api/avatar/search-directory',()=>modal.locator('#search-avatar-btn').click());
      const stored=avatars.find(row=>row.id===recipient.avatar.id);
      assert.ok(stored);await modal.getByText(stored.name||stored.username||stored.id,{exact:true}).waitFor();
     }
     if(label==='Subscription'){
      await modal.locator('#subscription-content [data-tab="mysubs"]').click();
      const stored=await account.call('stored sidebar subscription','GET','/api/subscription/subscriptions/me',undefined,ownedToken);
      const active=stored.find(row=>row.planId==='free'&&row.status==='active');
      assert.ok(active);
      await modal.locator('#sub-mysubs-list').getByText(active.planName||'Subscription',{exact:true}).waitFor();
      assert.ok(reads.some(entry=>entry.path==='/api/subscription/subscriptions/me'&&entry.status===200));
     }
     if(label==='Settings'){
      await modal.locator('[data-tab="preferences"]').click();
      await read('/api/settings/hyperdrive-settings',()=>modal.getByRole('button',{name:'Manage Provider Routing'}).click());
      const routing=page.locator('#hd-modal-block');
      await routing.locator('#hd-close-btn').click();
      await routing.waitFor({state:'hidden'});
      continue;
     }
    }
    await modal.waitFor({state:'visible'});
    await modal.locator(closeSelector).click();
    await modal.waitFor({state:'hidden'});
   }
   assert.deepEqual(errors,[]);
   if(network){
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SidebarNetwork',passed:true,stage:grouped?'Grouped Network submenu opened three native destinations':'Legacy Network submenu opened three native destinations',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: The legacy Network sidebar opened HyperDrive, Provider activity and ONODE using native WEB4.');
    return;
   }
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SidebarWeb4',passed:true,stage:grouped?'Grouped Account menu opened eleven native WEB4 destinations':'Account menu and eleven signed-in links opened native WEB4 destinations',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: The Account sidebar opened its authenticated WEB4 destinations and displayed the owned data.');
   return;
  }
  if(popupGroup==='header-web4'){
   const menu=page.locator('header .nav__item--account');
   const read=async (path,action)=>{
    const [reply]=await Promise.all([page.waitForResponse(response=>
     new URL(response.url()).pathname.toLowerCase()===path.toLowerCase()&&response.request().method()==='GET'),action()]);
    assert.equal(reply.status(),200);
    const raw=await reply.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    return body.result;
   };
   const open=async (label,modal,action,path)=>{
    stage='Header opens '+label;
    const popup=page.locator('#'+modal+'-modal-block');
    await popup.waitFor({state:'attached'});
    await menu.hover();
    const link=menu.getByRole('link',{name:label,exact:true});
    const activate=()=>link.click();
    const result=path?await read(path,activate):await activate();
    await popup.waitFor({state:'visible'});
    if(action)await action(popup,result);
    await popup.locator('#'+modal+'-modal-close-btn').click();
    await popup.waitFor({state:'hidden'});
   };
   await open('My Avatar','avatar',async (_,result)=>assert.equal(result.profile.avatarId,account.avatar.id),'/api/avatar/profile');
   await open('Wallet','wallet',async popup=>await popup.locator('#wallet-grid-empty').waitFor({state:'visible'}),
    '/api/wallet/avatar/'+account.avatar.id+'/wallets/false/false');
   await open('NFT Wallet','nft',async (_,result)=>assert.ok(Array.isArray(result)),
    '/api/nft/load-all-nfts-for-avatar/'+account.avatar.id);
   await open('Karma','karma',async popup=>await popup.locator('#karma-records-list').getByText('No karma records found.').waitFor(),
    '/api/karma/activity');
   await open('Messages','messaging',async (_,result)=>assert.ok(Array.isArray(result)),
    '/api/messaging/messages');
   await open('Settings','settings',async popup=>{
    await popup.locator('[data-tab="preferences"]').click();
    await read('/api/settings/hyperdrive-settings',()=>popup.getByRole('button',{name:'Manage Provider Routing'}).click());
    const routing=page.locator('#hd-modal-block');
    await routing.waitFor({state:'visible'});
    await page.locator('#hd-close-btn').click();
    await routing.waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');
    await menu.hover();
    await menu.getByRole('link',{name:'Settings',exact:true}).click();
    await popup.waitFor({state:'visible'});
   });
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'HeaderWeb4',passed:true,stage:'Six account menu destinations loaded owned WEB4 responses',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: six signed-in header account menu destinations opened, loaded real WEB4 responses, and closed.');
   return;
  }
  if(['standalone-avatar','avatar-popup','avatar-portrait'].includes(popupGroup)){
   const profileResponse=method=>page.waitForResponse(r=>new URL(r.url()).pathname==='/api/avatar/profile'&&r.request().method()===method);
   const read=async pending=>{
    const response=await pending;
    assert.equal(response.status(),200);
    const body=await response.json();
    assert.equal(body.isError,false);
    assert.equal(body.result.profile.avatarId,account.avatar.id);
    return body.result.profile;
   };
   if(['avatar-popup','avatar-portrait'].includes(popupGroup)){
    const popup=page.locator('#avatar-modal-block');
    const hero=page.locator('#dashboard .dash-hero-avatar');
    const field=key=>popup.locator('[data-av-field='+key+']');
    const openPopup=async()=>{
     const response=profileResponse('GET');
     await hero.click();
     const profile=await read(response);
     await page.waitForFunction(()=>document.getElementById('av-username')?.disabled===false);
     return profile;
    };
    stage='Open and discard changes in the native Avatar popup';
    await popup.waitFor({state:'attached'});
    const original=await openPopup();
    if(popupGroup==='avatar-portrait'){
     stage='Choose the owned Avatar portrait and upload native bytes';
     const [chooser]=await Promise.all([page.waitForEvent('filechooser'),popup.locator('#avatar-img-wrap').click()]);
     const upload=page.waitForResponse(response=>response.request().method()==='POST'&&new URL(response.url()).pathname==='/api/avatar/upload-avatar-portrait');
     await chooser.setFiles({name:'owned-portrait.png',mimeType:'image/png',buffer:portraitPng});
     const response=await upload;
     assert.equal(response.status(),200);
     const saved=await response.json(),ack=typeof saved.isError==='boolean'?saved:saved.result;
     assert.equal(ack.isError,false);
     assert.equal(ack.result,true);
     await popup.getByText('Photo updated.',{exact:true}).waitFor({state:'visible'});
     await popup.locator('#avatar-modal-close-btn').click();
     await popup.waitFor({state:'hidden'});
     stage='Independently read and render the saved Avatar portrait';
     const endpoint='/api/avatar/get-avatar-portrait-by-username/'+original.username;
     const fetched=await context.request.get(proxyOrigin+endpoint,{headers:{Authorization:'Bearer '+ownedToken}});
     assert.equal(fetched.status(),200);
     const rawPortrait=await fetched.json(),portrait=typeof rawPortrait.isError==='boolean'?rawPortrait:rawPortrait.result;
     assert.equal(portrait.isError,false);
     assert.equal(portrait.result.imageBase64||portrait.result.image,portraitPng.toString('base64'));
     await page.reload({waitUntil:'domcontentloaded'});
     await popup.waitFor({state:'attached'});
     await openPopup();
     await page.waitForFunction(bytes=>{
      const image=document.getElementById('avatar-modal-image-large');
      return image?.src.endsWith(bytes)&&image.complete&&image.naturalWidth===1&&!image.dataset.localPreview;
     },portraitPng.toString('base64'));
     await popup.locator('#avatar-modal-close-btn').click();
     await popup.waitFor({state:'hidden'});
     assert.equal(portraitWrites,1);
     assert.deepEqual(errors,[]);
     console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AvatarPortrait',passed:true,stage:'Avatar portrait selected uploaded and reread from native WEB4',closePassed:true}]));
     console.log('PORTAL_STARTUP_BROWSER_PROOF: Owned portrait bytes persisted and rendered from a fresh native read.');
     return;
    }
    for(const key of Object.keys(popupProfileChanges))await field(key).fill(key==='email'?'discarded@startup.invalid':'Discarded');
    await popup.locator('#avatar-modal-discard-btn').click();
    for(const key of Object.keys(popupProfileChanges))assert.equal(await field(key).inputValue(),original[key]||'');
    assert.equal(profileWrites,0);
    stage='Save all Avatar popup fields and reread the native document';
    for(const [key,value] of Object.entries(popupProfileChanges))await field(key).fill(value);
    const popupWrite=profileResponse('PATCH');
    await popup.locator('#avatar-modal-save-btn').click();
    const popupSaved=await read(popupWrite);
    for(const [key,value] of Object.entries(popupProfileChanges))assert.equal(popupSaved[key],value);
    await popup.locator('#avatar-modal-discard-btn').waitFor({state:'hidden'});
    await popup.locator('#avatar-modal-close-btn').click();
    await popup.waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');
    const popupReadback=await openPopup();
    for(const [key,value] of Object.entries(popupProfileChanges))assert.equal(popupReadback[key],value);
    assert.notEqual(popupReadback.avatarRevision.versionId,original.avatarRevision.versionId);
    assert.notEqual(popupReadback.detailRevision.versionId,original.detailRevision.versionId);
    await page.keyboard.press('Escape');
    await popup.waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');
    assert.equal(profileWrites,1);
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'AvatarPopup',passed:true,stage:'Avatar popup fields saved and independently reloaded',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Avatar popup discarded unsaved edits, saved all editable fields, read exact native revisions and dismissed by Escape.');
    return;
   }
   const edit=page.locator('#avatar-toggle-edit');
   const input=field=>page.locator('#avatar-'+field);
   const verifyLoaded=async()=>{
    await page.waitForFunction(()=>['Profile loaded','Profile unavailable'].includes(
     document.querySelector('#avatar-status h3')?.textContent));
    const state=await page.locator('#avatar-status h3').textContent();
    if(state!=='Profile loaded'){
     const inconsistent=await page.evaluate(()=>{
      const account=JSON.parse((window.portalSession||localStorage).getItem('avatar')||'null');
      return !!(account?.id&&account?.avatarId&&account.id!==account.avatarId);
     });
     stage=inconsistent?'Standalone Avatar rejected alternate account identity':'Standalone Avatar rejected loaded profile';
     assert.equal(state,'Profile loaded');
    }
   };
   stage='Load standalone Avatar from WEB4';
   const loaded=profileResponse('GET');
   await page.goto(origin+'/avatar/index.html');
   const before=await read(loaded);
   await verifyLoaded();
   await edit.click();
   stage='Edit and cancel all standalone Avatar fields';
   for(const field of ['title','firstName','lastName','username','email','address']){
    assert.equal(await input(field).inputValue(),before[field]||'');
    await input(field).fill(field==='email'?'discarded@example.test':'discarded');
   }
   await page.locator('#avatar-cancel').click();
   await edit.click();
   for(const field of ['title','firstName','lastName','username','email','address'])
    assert.equal(await input(field).inputValue(),before[field]||'');
   stage='Save and reload standalone Avatar';
   const changes=standaloneProfileChanges;
   for(const [field,value] of Object.entries(changes))await input(field).fill(value);
   const written=profileResponse('PATCH');
   await page.locator('#avatar-save').click();
   const saved=await read(written);
   await page.locator('#avatar-status').getByText('Avatar updated').waitFor();
   const reloaded=profileResponse('GET');
   await page.reload();
   const after=await read(reloaded);
   for(const [field,value] of Object.entries(changes)){
    assert.equal(saved[field],value);
    assert.equal(after[field],value);
   }
   assert.notEqual(after.avatarRevision.versionId,before.avatarRevision.versionId);
   assert.notEqual(after.detailRevision.versionId,before.detailRevision.versionId);
   await verifyLoaded();
   assert.equal(profileWrites,1);
   assert.deepEqual(errors,[]);
   await page.getByRole('link',{name:'Back to portal'}).click();
   await page.waitForURL(url=>url.pathname==='/');
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'StandaloneAvatar',passed:true,stage:'Owned standalone profile saved and independently reloaded',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: standalone Avatar loads owned WEB4 profile, cancels edits, confirms profile update, reloads persisted values and returns to portal.');
   return;
  }
  if(popupGroup==='portal-shared-mobile'){
   stage='Dismiss the native Usage alert and confirm it stays dismissed after reload';
   const alert=page.locator('#usage-alert-banner');
   await alert.getByText(ownedUsageWarning.message,{exact:false}).waitFor({state:'visible'});
   await alert.getByRole('button',{name:'Dismiss',exact:true}).click();
   await alert.waitFor({state:'detached'});
   const key='usage-alert-dismissed:'+account.avatar.id;
   const today=new Date().toISOString().slice(0,10);
   assert.equal(await page.evaluate(key=>sessionStorage.getItem(key),key),today);
   await page.reload({waitUntil:'domcontentloaded'});
   await page.locator('.nav__item--account > a').waitFor({state:'visible'});
   assert.equal(await page.evaluate(key=>sessionStorage.getItem(key),key),today);
   const independent=await account.call('independently reread the native warning after browser dismissal','GET','/api/subscription/usage/alerts',undefined,ownedToken);
   assert.ok(independent.alerts.some(alert=>alert.message===ownedUsageWarning.message));
   assert.equal(await alert.count(),0);
   stage='Open and close the signed in mobile account popover for the exact owned avatar';
   assert.ok(await page.evaluate(()=>/Android/.test(navigator.userAgent)&&innerWidth<600));
   const accountLink=page.locator('.nav__item--account > a'), dropdown=page.locator('.nav__item--account .nav__sub-list');
   await accountLink.click();
   await dropdown.getByText(account.username,{exact:true}).waitFor({state:'visible'});
   assert.ok((await dropdown.getAttribute('class')).includes('nav__sub-list--clicked'));
   await accountLink.click();
   await page.waitForFunction(()=>!document.querySelector('.nav__item--account .nav__sub-list').classList.contains('nav__sub-list--clicked'));
   stage='Open and close the responsive menu using the shipping navigation button';
   const burger=page.getByRole('button',{name:'Toggle menu',exact:true});
   await burger.click();
   const drawer=page.locator('.side-nav.is-visible');
   await drawer.waitFor({state:'visible'});
   const geometry=await page.evaluate(()=>({
    padding:parseFloat(document.querySelector('.side-nav').style.paddingTop),
    bottom:document.querySelector('.js-main-header').getBoundingClientRect().bottom
   }));
   assert.ok(geometry.padding>=geometry.bottom);
   await burger.click();
   await drawer.waitFor({state:'hidden'});
   stage='Dismiss the live native Avatar popup by clicking its actual backdrop';
   await page.setViewportSize({width:1440,height:1050});
   const [avatarRead]=await Promise.all([
    page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname.toLowerCase()==='/api/avatar/get-avatar-detail-by-id/'+account.avatar.id.toLowerCase()),
    visitSignedInRoute('/avatar-popup')
   ]);
   assert.equal(avatarRead.status(),200);
   const avatarPopup=page.locator('#avatar-modal-block.is-selected');
   await avatarPopup.waitFor({state:'visible'});
   const point=await page.evaluate(()=>[[8,8],[8,480],[1430,8],[1430,700]].find(([x,y])=>document.elementFromPoint(x,y)?.matches('.js-modal.is-visible')));
   assert.ok(point);
   await page.mouse.click(point[0],point[1]);
   await avatarPopup.waitFor({state:'hidden'});
   await page.locator('.js-modal.is-visible').waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SharedPortalMobile',passed:true,stage:'Native Usage warning dismissal persisted after reload',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: responsive account and drawer controls and an actual native popup backdrop passed.');
   return;
  }
  if(['subscription-app-switch','subscription-app-billing-retry'].includes(popupGroup)){
   const modal=page.locator('#settings-modal-block.is-selected'),panel=modal.locator('#subscription-content #sub-usage-panel');
   const base='/api/subscription/app-owner/';
   const wait=(method,endpoint)=>page.waitForResponse(r=>r.request().method()===method&&new URL(r.url()).pathname===endpoint);
   const native=async r=>{
    assert.equal(r.status(),200);
    const raw=await r.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);return body.result;
   };
   stage='Open subscriber Usage and read exactly two owned application identities';
   const [list]=await Promise.all([wait('GET',base+'apps'),visitSignedInRoute('/subscription?tab=usage')]);
   const apps=await native(list);
   assert.deepEqual(apps.map(a=>a.appId).sort(),[...appSwitchFixture.ids].sort());
   for(const id of appSwitchFixture.ids){
    stage='Open the owned application and render its own usage settings and billing';
    const button=panel.locator('button[data-app="'+id+'"]');
    const detail=panel.locator('[data-detail="'+id+'"]');
    const [usage,settings,billing]=await Promise.all(['usage','settings','payg'].map(suffix=>wait('GET',base+id+'/'+suffix)).concat(button.click()));
    const slices=await Promise.all([native(usage),native(settings),native(billing)]);
    assert.equal(slices[0].series.subject,'app:'+id);
    assert.equal(slices[1].appId,id);
    assert.equal(slices[2].currency,'USD');
    await detail.getByRole('img',{name:'Daily requests for '+id,exact:true}).waitFor({state:'visible'});
    await detail.getByRole('heading',{name:'Pay-as-you-go for this app',exact:true}).waitFor({state:'visible'});
   }
   stage='Save only the second app and independently confirm both applications';
   const [first,second]=appSwitchFixture.ids;
   const detail=panel.locator('[data-detail="'+second+'"]');
   await detail.locator('#ao-warn').selectOption('off');
   const [saved]=await Promise.all([wait('POST',base+second+'/settings'),detail.locator('#ao-save').click()]);
   assert.equal((await native(saved)).overrides.warningsEnabled,false);
   await detail.getByText('Saved.',{exact:true}).waitFor({state:'visible'});
   const earlier=await account.call('read the other application settings','GET',base+first+'/settings',undefined,ownedToken);
   const changed=await account.call('read the saved application settings','GET',base+second+'/settings',undefined,ownedToken);
   assert.equal(earlier.overrides.warningsEnabled??null,null);
   assert.equal(changed.overrides.warningsEnabled,false);
   assert.equal(appSwitchFixture.writes,1);
   stage='Enter and read back the app billing cap and UTC billing month drafts';
   const cap=detail.locator('#ap-cap'),month=detail.locator('#ap-billing-month');
   const priorCap=await cap.inputValue(),priorMonth=await month.inputValue();
   assert.equal(Number(priorCap),5);
   await cap.fill('7.25');
   await month.fill('2025-12');
   await cap.focus();
   assert.equal(await cap.inputValue(),'7.25');
   assert.equal(await month.inputValue(),'2025-12');
   await cap.fill(priorCap);
   await month.fill(priorMonth);
   stage='Change and restore the app consent draft without submitting it';
   const consent=detail.locator('#ap-consent');
   assert.equal(await consent.isChecked(),false);
   await consent.check();
   assert.equal(await consent.isChecked(),true);
   await consent.uncheck();
   assert.equal(await consent.isChecked(),false);
   const draftBilling=await account.call('confirm app billing consent was not submitted','GET',base+second+'/payg',undefined,ownedToken);
   assert.equal(draftBilling.settings.enabled,true);
   assert.equal(draftBilling.settings.pricingVersion,appSwitchFixture.seededTerms);
   assert.equal(draftBilling.settings.monthlyCapUsd,5);
   stage='Turn off the exact app overage setting and read its native audit';
   const off=detail.locator('#ap-off');
   await off.waitFor({state:'visible'});
   const [disabled]=await Promise.all([wait('POST',base+second+'/payg'),off.click()]);
   const accountSaved=await native(disabled);
   assert.equal(accountSaved.appId,second);
   assert.equal(accountSaved.payg.enabled,false);
   assert.equal(accountSaved.payg.pricingVersion,appSwitchFixture.seededTerms);
   assert.equal(accountSaved.payg.monthlyCapUsd,5);
   await off.waitFor({state:'hidden'});
   const reloaded=await account.call('read the exact native app after opting out','GET',base+second+'/payg',undefined,ownedToken);
   assert.equal(reloaded.settings.enabled,false);
   assert.equal(reloaded.settings.pricingVersion,appSwitchFixture.seededTerms);
   const filter={Kind:'app-payg-settings-changed',UserId:'app:'+second};
   const audit='const rows=db.getSiblingDB('+JSON.stringify(appSwitchFixture.database)+').subscription_billing_audit.find('+JSON.stringify(filter)+').limit(2).toArray();print(JSON.stringify(rows.map(row=>{const p=JSON.parse(row.PayloadJson);return {actor:p.Actor,app:p.AppId,previous:p.Previous.Enabled,enabled:p.Settings.Enabled};})));';
   const records=JSON.parse(execFileSync('docker',['exec',appSwitchFixture.mongo,'mongosh','--quiet','--eval',audit],{encoding:'utf8',timeout:15000}));
   assert.deepEqual(records,[{actor:account.avatar.id,app:second,previous:true,enabled:false}]);
   assert.equal(appSwitchFixture.optOutWrites,1);
   stage='Pay uninvoiced app usage for an empty historical month and verify no invoice was created';
   assert.deepEqual(reloaded.statements,[]);
   const emptyMonth='2025-12';
   appSwitchFixture.confirmedEmptyMonth=emptyMonth;
   const payNow=detail.getByRole('button',{name:'Pay uninvoiced app usage',exact:true});
   await detail.locator('#ap-billing-month').fill(emptyMonth);
   const payPath=base+second+'/payg/pay-now';
   const retrying=popupGroup==='subscription-app-billing-retry';
   if(retrying){
    stage='Use Retry billing request after the browser loses a real no-charge acknowledgement';
    const rejected=page.waitForEvent('requestfailed',{predicate:r=>r.method()==='POST'&&new URL(r.url()).pathname===payPath});
    await payNow.click();
    await rejected;
    assert.equal(await detail.locator('#ap-billing-month').isDisabled(),true);
   }
   const action=retrying?detail.getByRole('button',{name:'Retry billing request',exact:true}):payNow;
   const [zeroCharge]=await Promise.all([wait('POST',payPath),action.click()]);
   const request=zeroCharge.request().postDataJSON();
   assert.deepEqual(Object.keys(request).sort(),['billingRequestId','month']);
   assert.match(request.billingRequestId,/^[0-9a-f-]{36}$/i);
   assert.equal(request.month,emptyMonth);
   const result=await native(zeroCharge);
   assert.equal(result.appId,second);
   assert.equal(result.noCharges,true);
   assert.equal(appSwitchFixture.noChargeRequests,retrying?2:1);
   assert.equal(result.statement??null,null);
   await detail.getByText('No uninvoiced app charges for '+emptyMonth+'.',{exact:true}).waitFor({state:'visible'});
   const finalBilling=await account.call('independently check the no-charge app statement list','GET',base+second+'/payg',undefined,ownedToken);
   assert.deepEqual(finalBilling.statements,[]);
   assert.deepEqual(finalBilling.settings,reloaded.settings);
   await modal.locator('#settings-modal-close-btn').click();
   await modal.waitFor({state:'hidden'});assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SubscriptionAppSwitch',passed:true,stage:retrying?'Native app billing retry reused the request with no charge': 'Native app consent draft and empty-month billing verified',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: both real owned apps rendered separate settings and only the selected app changed.');
   return;
  }
  if(popupGroup==='hyperdrive-app-storage'){
   const endpoint='/api/settings/holon-storage-policy';
   const modal=page.locator('#hd-modal-block'),form=modal.locator('#hd-storage-form');
   const field=name=>form.locator('[name="'+name+'"]');
   const native=async response=>{
    assert.equal(response.status(),200);const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);return body.result;
   };
   const wait=(method,appId)=>page.waitForResponse(r=>{
    const url=new URL(r.url());return url.pathname===endpoint&&r.request().method()===method&&url.searchParams.get('applicationId')===appId;
   });
   const submit=async(method,id)=>{
    const [written,read]=await Promise.all([wait(method,id),wait('GET',id),form.locator('#hd-storage-save').click()]);
    assert.equal(await native(written),true);
    const value=await native(read);
    await modal.locator('#hd-storage-feedback').getByText(/^Storage settings saved/).waitFor({state:'visible'});
    return value;
   };
   stage='Open real HyperDrive Data storage and save the avatar Virtual policy';
   await visitSignedInRoute('/hyperdrive');
   const [opened]=await Promise.all([wait('GET',null),modal.locator('[data-tab="storage"]').click()]);
   assert.equal((await native(opened)).memoryCacheSupported,false);
   await field('mode').selectOption('Virtual');
   const avatar=await submit('PUT',null);
   assert.equal(avatar.avatarPolicy.mode,'Virtual');
   stage='Load the exact isolated application scope and save a Hybrid materialization override';
   await field('scope').selectOption('application');
   await field('applicationId').fill(storageAppId);
   const [app]=await Promise.all([wait('GET',storageAppId),form.locator('#hd-storage-load').click()]);
   const inherited=await native(app);
   assert.equal(inherited.applicationId,storageAppId);
   assert.equal(inherited.applicationPolicy??null,null);
   assert.equal(inherited.effectivePolicy.mode,'Virtual');
   await field('mode').selectOption('Hybrid');
   await field('materializeOnExplicitSave').uncheck();
   await field('materializeOnExplicitSave').check();
   const stored=await submit('PUT',storageAppId);
   assert.equal(stored.applicationPolicy.mode,'Hybrid');
   assert.equal(stored.applicationPolicy.materializeOnExplicitSave,true);
   assert.equal(stored.avatarPolicy.mode,'Virtual');
   const independent=await account.call('read exact owned application storage policy','GET',endpoint+'?applicationId='+storageAppId,undefined,ownedToken);
   assert.deepEqual(independent.applicationPolicy,stored.applicationPolicy);
   stage='Reset the native application policy and independently read the inherited avatar selection';
   await field('mode').selectOption('');
   const reset=await submit('DELETE',storageAppId);
   assert.equal(reset.applicationPolicy??null,null);
   assert.equal(reset.effectivePolicy.mode,'Virtual');
   const after=await account.call('read native reset and inherited policy','GET',endpoint+'?applicationId='+storageAppId,undefined,ownedToken);
   assert.equal(after.applicationPolicy??null,null);
   assert.deepEqual(after.effectivePolicy,avatar.avatarPolicy);
   assert.equal(storageWrites,3);
   await modal.locator('#hd-close-btn').click();
   await modal.waitFor({state:'hidden'});assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'HyperDriveAppStorage',passed:true,stage:'Native application scope policy save and inherited reset verified',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual scoped storage preferences persisted and reset through shipping OPORTAL.');
   return;
  }
  if(popupGroup==='map-routes-page'){
   const crypto=require('node:crypto');
   const endpoint='/api/map/routes';
   const responseFor=(path,offset)=>page.waitForResponse(r=>{
    const url=new URL(r.url());return r.request().method()==='GET'&&url.pathname===path&&
     (offset===undefined||url.searchParams.get('offset')===String(offset));
   });
   const checked=async response=>{
    assert.equal(response.status(),200);
    const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    return body.result;
   };
   stage='Persist 51 private real routes with exact separate route and geometry identities';
   const stored=new Map();
   const order=[3,2,1,0,5,4,7,6,8,9,10,11,12,13,14,15];
   for(let n=1;n<=51;n++){
    const id=crypto.randomUUID(),operationId=crypto.randomUUID();
    const bytes=crypto.createHash('sha256').update('oasis:map-route-geometry:'+id).digest();
    const hex=order.map(i=>bytes[i].toString(16).padStart(2,'0')).join('');
    const geometryId=hex.replace(/^(.{8})(.{4})(.{4})(.{4})(.{12})$/,'$1-$2-$3-$4-$5');
    const name='Owned saved route '+n;
    const route={id,name,isPublic:false,sourceApp:'OPORTAL',sourceRouteId:id,
     segments:[[{latitude:46.98,longitude:8.25,utc:'2026-11-21T10:00:00Z'},{latitude:46.981,longitude:8.251,utc:'2026-11-21T10:01:00Z'}]]};
    const saved=await context.request.post(proxyOrigin+endpoint,{
     headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
     data:{operationId,expectedRevisions:{[id]:null,[geometryId]:null},route}
    });
    assert.deepEqual((await checked(saved)).map(row=>row.id).sort(),[id,geometryId].sort());
    stored.set(id,name);
   }
   stage='Open the real saved routes list and read the exact first page of 50';
   await visitSignedInRoute('/map');
   const block=page.locator('#map-modal-block');
   await block.locator('[data-tab="routes"]').click();
   const [first]=await Promise.all([responseFor(endpoint,0),block.locator('#map-routes-refresh').click()]);
   const a=await checked(first);
   assert.equal(a.items.length,50);
   assert.equal(a.nextOffset,50);
   const rows=block.locator('#map-saved-routes'),more=block.locator('#map-routes-more');
   await more.waitFor({state:'visible'});
   assert.equal(await rows.getByRole('button').count(),50);
   const remaining=[...stored.keys()].filter(id=>!a.items.some(row=>row.id===id));
   assert.equal(remaining.length,1);
   const [tail]=remaining, label=stored.get(tail)+' · private';
   const last=rows.getByRole('button',{name:label,exact:true});
   assert.equal(await last.count(),0);
   stage='Click Load more routes and read back the 51st exact persisted route';
   const [second]=await Promise.all([responseFor(endpoint,50),more.click()]);
   const b=await checked(second);
   assert.deepEqual(b.items.map(row=>row.id),[tail]);
   assert.equal(b.nextOffset??null,null);
   await last.waitFor({state:'visible'});
   assert.equal(await rows.getByRole('button').count(),51);
   await more.waitFor({state:'hidden'});
   const [oneRoute]=await Promise.all([responseFor(endpoint+'/'+tail),last.click()]);
   const savedRoute=await checked(oneRoute);
   assert.equal(savedRoute.header.id,tail);
   assert.equal(savedRoute.header.name,stored.get(tail));
   assert.equal(savedRoute.header.isPublic,false);
   await block.locator('#map-close-btn').click();
   await block.waitFor({state:'hidden'});assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'MapRoutesPage',passed:true,stage:'Loaded and opened the exact 51st native private route',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: the shipping Map loaded and opened its real 51st persisted route.');
   return;
  }
  if(popupGroup==='settings-sessions'){
   const f=settingsSessionFixture;
   const path='/api/avatar/'+account.avatar.id+'/sessions';
   const currentToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const currentId=f.sid(currentToken);
   assert.match(currentId,/^[a-f0-9]{64}$/);
   assert.ok(currentId!==f.firstId&&currentId!==f.secondId);
   const settings=page.locator('#settings-modal-block');
   const wait=(method,endpoint)=>page.waitForResponse(r=>r.request().method()===method&&new URL(r.url()).pathname===endpoint);
   const read=async response=>{
    assert.equal(response.status(),200);
    const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    return body.result;
   };
   const confirm=async text=>{
    page.once('dialog',async dialog=>{
     if(dialog.message()===text)await dialog.accept();else await dialog.dismiss();
    });
   };
   stage='Open Settings and refresh the saved native sign-in records';
   await page.locator('#dashboard').getByRole('button',{name:/Settings/}).click();
   await settings.locator('[data-tab="security"]').click();
   const refresh=settings.locator('#settings-sessions-refresh');
   await refresh.waitFor({state:'visible'});
   const [seen]=await Promise.all([wait('GET',path),refresh.click()]);
   const before=await read(seen);
   assert.equal(before.selectedRevocationProtocol,'admitted-authorities-v1');
   assert.equal(before.globalRevocationProtocol,'admitted-authorities-v1');
   for(const id of [f.firstId,f.secondId,currentId])assert.equal(before.sessions.find(row=>row.id===id)?.isActive,true);
   const target=before.sessions.findIndex(row=>row.id===f.firstId);
   const row=settings.locator('#settings-sessions-list p').nth(target);
   await row.getByRole('button',{name:'Sign Out This Session',exact:true}).waitFor({state:'visible'});
   stage='Revoke the chosen native session and verify the current session stays active';
   await confirm('Sign out this saved session? If this is your current session, you will need to beam in again.');
   const [revoke]=await Promise.all([wait('POST',path+'/logout'),row.getByRole('button',{name:'Sign Out This Session',exact:true}).click()]);
   assert.equal(await read(revoke),true);
   await settings.getByText('Selected session signed out. Your current session remains active.',{exact:true}).waitFor({state:'visible'});
   const updated=await account.call('independent selected session readback','GET',path,undefined,currentToken);
   assert.equal(updated.sessions.find(item=>item.id===f.firstId)?.isActive,false);
   for(const id of [f.secondId,currentId])assert.equal(updated.sessions.find(item=>item.id===id)?.isActive,true);
   stage='Sign out all issued native sessions and verify the browser returns signed out';
   await confirm('Sign out all sessions issued before this request, including this browser and other connected apps?');
   const [global]=await Promise.all([wait('POST',path+'/logout-all'),settings.locator('#settings-signout-all').click()]);
   assert.equal(await read(global),true);
   await settings.waitFor({state:'hidden'});
   await page.locator('.js-modal-trigger[data-signin="login"]:visible').first().waitFor({state:'visible'});
   const restored=await f.login();
   const freshId=f.sid(restored.jwtToken);
   const after=await account.call('independent global session readback','GET',path,undefined,restored.jwtToken);
   for(const id of [f.firstId,f.secondId,currentId])assert.equal(after.sessions.find(item=>item.id===id)?.isActive,false);
   assert.equal(after.sessions.find(item=>item.id===freshId)?.isActive,true);
   assert.equal(f.writes,2);assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SettingsSessions',passed:true,stage:'Exact persisted selected and global session revocations passed',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: OPORTAL refreshed real sign-in records and persisted both revocation scopes.');
   return;
  }
  if(popupGroup==='subscription-list-retry'){
   const settings=page.locator('#settings-modal-block');
   const subscribe=settings.getByRole('button',{name:'Subscription',exact:true});
   const endpoint='/api/subscription/subscriptions/me';
   const next=()=>page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname===endpoint);
   const read=async response=>{
    const raw=await response.json();
    const result=typeof raw.isError==='boolean'?raw.result:raw;
    assert.ok(Array.isArray(result));
    return result;
   };
   await page.locator('#dashboard').getByRole('button',{name:/Settings/}).click();
   stage='Read the saved owned Free plan when subscriber settings mounts';
   const [current]=await Promise.all([next(),subscribe.click()]);
   assert.equal(current.status(),200);
   const free=(await read(current)).find(row=>row.planId==='free'&&row.status==='active');
   assert.ok(free?.id);
   await settings.locator('#sub-stat-plan').getByText(free.planName||'Free',{exact:true}).waitFor({state:'visible'});
   await reachOwnedRateWindow(page);
   stage='Read the actual native subscription list refusal from My Subscription';
   const [refused]=await Promise.all([next(),settings.getByRole('tab',{name:'My Subscription',exact:true}).click()]);
   assert.equal(refused.status(),429);
   const panel=settings.locator('#sub-tab-mysubs');
   const retry=panel.getByRole('button',{name:'Retry subscriptions',exact:true});
   await retry.waitFor({state:'visible'});
   await new Promise(resolve=>setTimeout(resolve,5100));
   stage='Retry subscriptions and read back the exact original Free plan';
   const [restored]=await Promise.all([next(),retry.click()]);
   assert.equal(restored.status(),200);
   assert.ok((await read(restored)).some(row=>row.id===free.id&&row.planId==='free'&&row.status==='active'));
   const row=panel.locator('.modal-item-row').filter({hasText:free.planName||'Free'});
   await row.getByText('Status: active',{exact:true}).waitFor({state:'visible'});
   await retry.waitFor({state:'hidden'});
   stage='Open the exact Plans tab and confirm real catalogue availability status';
   const [plans]=await Promise.all([
    page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname==='/api/subscription/plans'),
    settings.getByRole('tab',{name:'Plans',exact:true}).click()
   ]);
   assert.equal(plans.status(),503);
   await settings.locator('#sub-tab-plans').getByText('Could not load subscription plans from WEB4.',{exact:true}).waitFor({state:'visible'});
   stage='Retry native WEB4 pricing through the exact visible Try again control';
   const retryPlans=settings.locator('#sub-tab-plans').getByRole('button',{name:'Try again',exact:true});
   const [retried]=await Promise.all([
    page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname==='/api/subscription/plans'),
    retryPlans.click()
   ]);
   assert.equal(retried.status(),503);
   await retryPlans.waitFor({state:'visible'});
   assert.equal(await settings.locator('#sub-tab-plans').evaluate(el=>el===document.activeElement),true);
   await settings.locator('#settings-modal-close-btn').click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SubscriptionAppSwitch',passed:true,stage:'Native Plans Try again issued the catalogue read and restored focus',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: the real subscriber list recovered through the visible Retry subscriptions button.');
   return;
  }
  if(['settings-account-tabs','developer-subscription-handoff'].includes(popupGroup)){
   const modal=page.locator('#settings-modal-block');
   const developer=page.locator('#dev-portal-modal-block');
   const developerLink=popupGroup==='developer-subscription-handoff';
   if(developerLink){
    await visitSignedInRoute('/developer');
    await developer.waitFor({state:'visible'});
   }else{
    await page.locator('#dashboard').getByRole('button',{name:/Settings/}).click();
    await modal.waitFor({state:'visible'});
   }
   stage=developerLink?'Follow the exact Developer Portal link to native Subscription Plans':
    'Open the exact Settings Subscription tab and read native pricing availability';
   const [catalogue]=await Promise.all([
    page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname==='/api/subscription/plans'),
    developerLink?developer.getByRole('link',{name:/Subscription Plans/}).click():
     modal.getByRole('button',{name:'Subscription',exact:true}).click()
   ]);
   if(developerLink)await developer.waitFor({state:'hidden'});
   assert.equal(catalogue.status(),503);
   const notices=modal.locator('#settings-tab-subscription #sub-tab-plans');
   await notices.getByText('Could not load subscription plans from WEB4.',{exact:true}).waitFor({state:'visible'});
   stage='Use View My Subscriptions and read back the actual owned plan';
   await notices.getByRole('button',{name:'View My Subscriptions',exact:true}).click();
   const bearer=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const saved=await account.call('independent plan read','GET','/api/subscription/subscriptions/me',undefined,bearer);
   const list=Array.isArray(saved)?saved:saved.items||saved.subscriptions;
   const free=list.find(p=>p.planId==='free'&&p.status==='active');
   assert.ok(free?.id);
   const subscription=modal.locator('#settings-tab-subscription #sub-tab-mysubs');
   const row=subscription.locator('.modal-item-row').filter({hasText:free.planName||'Free'});
   await row.getByText('Status: '+free.status,{exact:true}).waitFor({state:'visible'});
   if(!developerLink){
   stage='Return through the exact Account tab and compare native avatar identity';
   const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const data=await account.call('independent Settings identity','GET','/api/avatar/profile',undefined,token);
   const profile=data.profile||data;
   assert.equal(profile.avatarId||profile.id,account.avatar.id);
   await modal.getByRole('button',{name:'Account',exact:true}).click();
   const details=modal.locator('#settings-tab-account');
   await details.waitFor({state:'visible'});
   assert.equal(await details.locator('#settings-avatar-id').textContent(),account.avatar.id);
   assert.equal(await details.locator('#settings-username').textContent(),account.username);
   }
   await modal.locator('#settings-modal-close-btn').click();
   await modal.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SettingsAccountActions',passed:true,stage:developerLink?'Developer Portal handoff opened the native subscriber plan':'Native Account and Subscription tabs and the saved fallback plan passed',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Settings displayed the exact identity and saved native plan through its own tabs and fallback.');
   return;
  }
  if(popupGroup==='settings-account-actions'){
   const settings=page.locator('#settings-modal-block');
   const responseFor=(method,endpoint)=>page.waitForResponse(response=>
    response.request().method()===method&&new URL(response.url()).pathname.toLowerCase()===endpoint);
   const openTab=name=>settings.locator('[data-tab="'+name+'"]').click();
   stage='Open the exact service terms from Settings';
   await page.locator('#dashboard').getByRole('button',{name:/Settings/}).click();
   await settings.waitFor({state:'visible'});
   const [terms]=await Promise.all([
    page.waitForEvent('popup'),
    settings.getByRole('link',{name:'Terms of Service',exact:true}).click()
   ]);
   await terms.waitForURL(origin+'/TermsOfService.html');
   await terms.getByRole('heading',{name:/Terms of Service/i}).first().waitFor({state:'visible'});
   await terms.close();
   stage='Issue a fresh native reset token from the Settings security action';
   await openTab('security');
   assert.equal(ownedResetState(account).token,null);
   const reset=settings.locator('#settings-reset-btn');
   const [sent]=await Promise.all([responseFor('POST','/api/avatar/forgot-password'),reset.click()]);
   assert.equal(sent.status(),200);
   const returned=await sent.json();
   const acknowledged=typeof returned.isError==='boolean'?returned:returned.result;
   assert.equal(acknowledged.isError,false);
   const state=ownedResetState(account);
   assert.equal(typeof state.token,'string');
   assert.ok(state.token.length>=32&&Date.parse(state.expires)>Date.now());
   await reset.getByText('Email Sent ✓',{exact:true}).waitFor({state:'visible'});
   assert.equal(recoveryRequests.forgot,1);
   stage='Open the native My Subscriptions handoff and check the authenticated list';
   await openTab('security');
   const [subscriptions]=await Promise.all([
    responseFor('GET','/api/subscription/subscriptions/me'),
    settings.getByRole('button',{name:'Manage subscriptions and unfinished checkouts',exact:true}).click()
   ]);
   assert.equal(subscriptions.status(),200);
   await settings.locator('#sub-tab-mysubs').waitFor({state:'visible'});
   const payload=await subscriptions.json();
   assert.ok(Array.isArray(payload)||Array.isArray(payload.result));
   stage='Open the native Usage handoff and render the real request summary';
   await openTab('security');
   const [usage]=await Promise.all([
    responseFor('GET','/api/subscription/usage'),
    settings.getByRole('button',{name:'Review usage and invoices',exact:true}).click()
   ]);
   assert.equal(usage.status(),200);
   const summary=await usage.json();
   assert.ok(Number.isInteger(summary.currentMonth?.requests));
   const usePanel=settings.locator('#sub-tab-usage');
   await usePanel.waitFor({state:'visible'});
   const count=usePanel.locator('.modal-kv').filter({hasText:'Requests this UTC month'}).locator('.modal-kv-value');
   await count.getByText(String(summary.currentMonth.requests),{exact:true}).waitFor({state:'visible'});
   await settings.locator('#settings-modal-close-btn').click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SettingsAccountActions',passed:true,stage:'Native Settings reset issuance terms subscription and usage actions',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Settings issued a real owned reset token and opened both native subscription views.');
   return;
  }
  if(popupGroup==='settings-preferences'){
   const dashboard=page.locator('#dashboard');
   const settings=page.locator('#settings-modal-block');
   const prefs=settings.locator('#settings-tab-preferences');
   const openPrefs=async()=>{
    if(!(await settings.isVisible()))await dashboard.getByRole('button',{name:/Settings/}).click();
    await settings.locator('[data-tab="preferences"]').click();
    await prefs.waitFor({state:'visible'});
   };
   const toggle=id=>prefs.locator('label:has(#'+id+') .settings-toggle-track').click();
   const change=async id=>{
    const next=!(await prefs.locator('#'+id).isChecked());
    await toggle(id);
    assert.equal(await prefs.locator('#'+id).isChecked(),next);
    return next;
   };
   const responseFor=path=>page.waitForResponse(response=>new URL(response.url()).pathname.toLowerCase()===path&&response.request().method()==='GET');
   const verified=async response=>{
    assert.equal(response.status(),200);
    const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
   };

   stage='Open the exact NextGen Software company page from native Settings';
   await openPrefs();
   await settings.locator('[data-tab="account"]').click();
   const company=settings.getByRole('link',{name:'NextGen Software',exact:true});
   assert.equal(await company.getAttribute('href'),'https://www.nextgenworld.co.uk/');
   const [companyPage]=await Promise.all([page.waitForEvent('popup'),company.click()]);
   try{
    await companyPage.waitForLoadState('domcontentloaded',{timeout:20000});
    assert.equal(companyPage.url(),'https://www.nextgenworld.co.uk/');
    assert.match(await companyPage.title(),/nextgens*software/i);
    assert.equal(await companyPage.evaluate(()=>window.opener===null),true);
   }finally{await companyPage.close();}
   stage='Apply the new layout and menu display choices';
   await openPrefs();
   const layout=await change('settings-ux-new');
   const layoutValue=layout?'new':'classic';
   assert.equal(await page.evaluate(()=>document.documentElement.getAttribute('data-ux')),layoutValue);
   const chevrons=await change('settings-nav-chevrons');
   const titleCase=await change('settings-nav-lowercase');
   const nav=page.locator('.side-nav');
   assert.equal(await nav.evaluate(el=>el.classList.contains('no-chevrons')),!chevrons);
   assert.equal(await nav.evaluate(el=>el.classList.contains('submenu-lowercase')),titleCase);

   stage='Switch menu styles and read back retained Preferences';
   const oldMenu=!(await prefs.locator('#settings-nav-old-menu').isChecked());
   const navPath='/assets/components/side-nav-'+(oldMenu?'old':'new')+'.html';
   const timeOrigin=await page.evaluate(()=>performance.timeOrigin);
   const [fragment]=await Promise.all([responseFor(navPath),toggle('settings-nav-old-menu')]);
   assert.equal(fragment.status(),200);
   await page.waitForFunction(previous=>performance.timeOrigin!==previous,timeOrigin);
   await page.locator('.side-nav').waitFor({state:'attached'});
   await openPrefs();
   const retained=await page.evaluate(()=>[
    localStorage.getItem('nav_old_menu'),localStorage.getItem('oportal-ux'),
    localStorage.getItem('nav_chevrons'),localStorage.getItem('nav_lowercase')
   ]);
   assert.deepEqual(retained,[String(oldMenu),layoutValue,String(chevrons),String(titleCase)]);
   assert.equal(await prefs.locator('#settings-nav-old-menu').isChecked(),oldMenu);
   assert.equal(await prefs.locator('#settings-ux-new').isChecked(),layout);
   assert.equal(await prefs.locator('#settings-nav-chevrons').isChecked(),chevrons);
   assert.equal(await prefs.locator('#settings-nav-lowercase').isChecked(),titleCase);

   stage='Open Provider Routing and read native WEB4 settings';
   const [routing]=await Promise.all([
    responseFor('/api/settings/hyperdrive-settings'),prefs.getByRole('button',{name:'Manage Provider Routing'}).click()
   ]);
   await verified(routing);
   await page.locator('#hd-settings-form').waitFor({state:'visible'});
   await page.locator('#hd-close-btn').click();
   await page.waitForURL(origin+'/portal.html');

   stage='Open Manage Notifications and read real WEB4 subscription usage';
   await openPrefs();
   const [usage]=await Promise.all([
    responseFor('/api/subscription/usage'),prefs.getByRole('button',{name:'Manage Notifications'}).click()
   ]);
   assert.equal(usage.status(),200);
   const summary=await usage.json();
   assert.ok(Number.isInteger(summary.currentMonth?.requests)&&summary.currentMonth.requests>=0);
   assert.ok(Number.isInteger(summary.currentMonth.limit)&&summary.currentMonth.limit>0);
   const subscription=settings.locator('#settings-tab-subscription');
   await subscription.waitFor({state:'visible'});
   const usagePanel=subscription.locator('#sub-tab-usage');
   await usagePanel.waitFor({state:'visible'});
   const requests=usagePanel.locator('.modal-kv').filter({hasText:'Requests this UTC month'}).locator('.modal-kv-value');
   await requests.waitFor({state:'visible'});
   assert.equal(await requests.textContent(),String(summary.currentMonth.requests));
   await settings.locator('#settings-modal-close-btn').click();
   await page.waitForURL(origin+'/portal.html');
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SettingsPreferences',passed:true,stage:'Preferences persistence and real routing and notifications links',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: signed-in Preferences retained four browser choices and opened both real WEB4 destinations.');
   return;
  }
  if(['dashboard-network','dashboard-configuration','dashboard-map'].includes(popupGroup)){
   const dashboard=page.locator('#dashboard');
   const openShortcut=label=>dashboard.locator('button.dash-qa-btn').filter({has:page.getByText(label,{exact:true})}).click({timeout:10000});
   const read=endpoint=>page.waitForResponse(response=>response.request().method()==='GET'&&new URL(response.url()).pathname.toLowerCase()===endpoint);
   const result=async response=>{
    assert.equal(response.status(),200);
    const raw=await response.json();
    const body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    return body.result;
   };
   if(popupGroup==='dashboard-map'){
    const map=page.locator('#map-modal-block');
    for(const label of ['View Map','Map']){
     stage='Dashboard '+label+' opens the native Map';
     const [reply]=await Promise.all([read('/api/map/stats'),(label==='Map'?openShortcut(label):dashboard.getByRole('button',{name:label,exact:true}).click({timeout:10000}))]);
     const stats=await result(reply);
     assert.ok(Number.isInteger(stats.totalVisits)&&Number.isInteger(stats.uniqueLocations));
     await map.locator('#map-tab-nearby').waitFor({state:'visible'});
     await page.waitForFunction(values=>document.getElementById('map-stat-visits')?.textContent===String(values.totalVisits)&&document.getElementById('map-stat-unique')?.textContent===String(values.uniqueLocations),stats);
     if(label==='Map'){
      stage='Open Map Stats and match both native counters to the rendered cards';
      const [fresh]=await Promise.all([read('/api/map/stats'),map.locator('[data-tab="stats"]').click()]);
      const current=await result(fresh);
      assert.equal(current.totalVisits,stats.totalVisits);
      assert.equal(current.uniqueLocations,stats.uniqueLocations);
      const cards=map.locator('#map-stats-grid .map-stat-card');
      await cards.filter({hasText:/Total Visits/i}).locator('.map-stat-card-value').getByText(String(current.totalVisits),{exact:true}).waitFor({state:'visible'});
      await cards.filter({hasText:/Unique Locations/i}).locator('.map-stat-card-value').getByText(String(current.uniqueLocations),{exact:true}).waitFor({state:'visible'});
      const bearer=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
      const independent=await account.call('independently read native map stats','GET','/api/map/stats',undefined,bearer);
      assert.equal(independent.totalVisits,current.totalVisits);
      assert.equal(independent.uniqueLocations,current.uniqueLocations);
     }
     await map.locator('#map-close-btn').click();
     await map.waitFor({state:'hidden'});
    }
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'DashboardMap',passed:true,stage:'The Map Stats tab rendered the exact independent native WEB4 statistics',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Both Dashboard Map buttons loaded and rendered real WEB4 statistics.');
    return;
   }
   if(popupGroup==='dashboard-configuration'){
    const close=async(modal,button)=>{
     await modal.locator(button).click();
     await modal.waitFor({state:'hidden'});
    };
    const hyperdrive=page.locator('#hd-modal-block');
    stage='Dashboard Settings shortcut opens stored routing preferences';
    await openShortcut('Settings');
    const settings=page.locator('#settings-modal-block');
    await settings.locator('[data-tab="preferences"]').click();
    const [routing]=await Promise.all([read('/api/settings/hyperdrive-settings'),settings.getByRole('button',{name:'Manage Provider Routing'}).click()]);
    assert.ok(await result(routing));
    await hyperdrive.locator('#hd-settings-form').waitFor({state:'visible'});
    await close(hyperdrive,'#hd-close-btn');
    stage='Dashboard HyperDrive shortcut opens the native overview';
    const [status,metrics]=await Promise.all([read('/api/hyperdrive/status'),read('/api/hyperdrive/metrics'),openShortcut('HyperDrive')]);
    const initial=await result(status);
    assert.ok(await result(metrics));
    await hyperdrive.waitFor({state:'visible'});
    stage='Read native provider cards and refresh the live HyperDrive Overview';
    const names=initial.enabledProviders;
    assert.ok(Array.isArray(names)&&names.includes('MongoDBOASIS'));
    const cards=hyperdrive.locator('#hd-provider-grid .hd-provider-card strong');
    const labels=names.map(name=>name==='SQLLiteDBOASIS'?'SQLite':name.replace(/OASIS$/i,''));
    await cards.getByText('MongoDB',{exact:true}).waitFor({state:'visible'});
    assert.deepEqual((await cards.allTextContents()).sort(),labels.sort());
    const [fresh,observed]=await Promise.all([
     read('/api/hyperdrive/status'),read('/api/hyperdrive/metrics'),hyperdrive.locator('#hd-refresh-btn').click()
    ]);
    const refreshed=await result(fresh);
    assert.ok(await result(observed));
    assert.deepEqual(refreshed.enabledProviders,names);
    await page.waitForFunction(active=>document.getElementById('hd-stat-active')?.textContent===String(active),refreshed.activeProviders);
    await close(hyperdrive,'#hd-close-btn');
    stage='Dashboard Clans shortcut opens the native directory';
    const clan=page.locator('#clan-modal-block');
    const [directory]=await Promise.all([read('/api/clan'),openShortcut('Clans')]);
    assert.ok(Array.isArray(await result(directory)));
    await clan.waitFor({state:'visible'});
    await close(clan,'#clan-close-btn');
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'DashboardConfiguration',passed:true,stage:'Native HyperDrive provider cards and Overview Refresh passed',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Dashboard configuration shortcuts opened and read native WEB4 data.');
    return;
   }
   stage='Dashboard ONET shortcut reads native network status';
   const onet=page.locator('#onet-modal-block');
   const [status]=await Promise.all([read('/api/v1/onet/network/status'),openShortcut('ONET')]);
   const state=await result(status);
   assert.equal(typeof state.isRunning,'boolean');
   await onet.getByText(state.isRunning?'ONLINE':'OFFLINE',{exact:true}).waitFor({state:'visible'});
   await onet.locator('#onet-close-btn').click();
   await onet.waitFor({state:'hidden'});
   stage='Dashboard ONODE shortcut reads native node discovery';
   const onode=page.locator('#onode-modal-block');
   const [discovery]=await Promise.all([read('/api/v1/onode/active-nodes'),openShortcut('ONODE')]);
   assert.equal(discovery.status(),200);
   const nodes=await discovery.json();
   assert.ok(Array.isArray(nodes));
   await onode.locator('#onode-target').waitFor({state:'visible'});
   await page.waitForFunction(ids=>JSON.stringify(Array.from(document.querySelectorAll('#onode-target option'),option=>option.value))===JSON.stringify(['',...ids]),nodes.map(node=>node.nodeId));
   await onode.locator('#onode-close-btn').click();
   await onode.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'DashboardNetwork',passed:true,stage:'ONET and ONODE shortcut data matched native WEB4',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Dashboard network shortcuts opened and read live isolated WEB4 responses.');
   return;
  }
  if(['nft-mint-native','nft-mint-address-native','nft-mint-avatar-native','nft-mint-collection-native','nft-mint-external-native','nft-mint-onchain-admission'].includes(popupGroup)){
   const nft=page.locator('#nft-modal-block');
   const form=nft.locator('#nft-form-mint');
   const image=origin+'/assets/img/dummy-logo.svg';
   const getPath='/api/nft/load-all-nfts-for-avatar/'+account.avatar.id;
   const checked=async r=>{
    assert.equal(r.status(),200);
    const raw=await r.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    if(body.isError){
     stage='Native NFT mint rejection '+reportOwnedNftFailure(body,'mint');
    }
    assert.equal(body.isError,false);
    return body.result;
   };
   stage='Open and dismiss the Mint form through both shipping controls';
   await visitSignedInRoute('/nft');
   await nft.locator('#nft-btn-mint').waitFor({state:'visible'});
   const trigger=nft.locator('#nft-btn-mint');
   await trigger.click();
   await form.locator('button[aria-label="Close"]').click();
   await form.waitFor({state:'hidden'});
   await trigger.click();
   await form.getByRole('button',{name:'Cancel',exact:true}).click();
   await form.waitFor({state:'hidden'});
   assert.equal(mintFixture.writes,0);
   for(const recipient of mintFixture.recipients){
    await trigger.click();
    const title=mintFixture.title+' '+recipient.method;
    stage='Mint and deliver a native Metaplex NFT using '+recipient.method;
    await form.locator('#nft-mint-title').fill(title);
    await form.locator('#nft-mint-symbol').fill('OWNED');
    await form.locator('#nft-mint-desc').fill('Owned OPORTAL native Metaplex mint');
    await form.locator('#nft-mint-image-url').fill(image);
    await form.locator('#nft-mint-thumbnail-url').fill(image);
    await form.locator('#nft-mint-price').fill('7.25');
    await form.locator('#nft-mint-discount').fill('1.5');
    await form.locator('#nft-mint-memo').fill('Owned no payment NFT');
    await form.locator('#nft-mint-quantity').fill('1');
    await form.locator('#nft-mint-on-chain-provider').selectOption('SolanaOASIS');
    await form.locator('#nft-mint-nft-standard-type').selectOption('SPL');
    await form.locator('#nft-mint-off-chain-provider').selectOption('MongoDBOASIS');
    await form.locator('#nft-mint-off-chain-meta-type').selectOption(mintFixture.externalMetadata?'ExternalJSONURL':'OASIS');
    if(mintFixture.onChainMetadata)await form.locator('#nft-mint-store-onchain').check();
    if(mintFixture.externalMetadata)await form.locator('#nft-mint-json-url').fill(mintFixture.externalMetadata);
    await form.locator('#nft-mint-send-to-method').selectOption(recipient.method);
    const fields={address:'#nft-mint-send-to-address',id:'#nft-mint-send-to-avatar-id',username:'#nft-mint-send-to-username',email:'#nft-mint-send-to-email'};
    if(recipient.value)await form.locator(fields[recipient.method]).fill(recipient.value);
    if(await form.locator('#nft-mint-advanced-panel').isHidden())await form.locator('#nft-mint-advanced-toggle').click();
    await form.locator('#nft-mint-wait-till-minted').uncheck();
    await form.locator('#nft-mint-wait-till-minted').check();
    await form.locator('#nft-mint-wait-mint-seconds').fill('45');
    await form.locator('#nft-mint-attempt-mint-every').fill('2');
    await form.locator('#nft-mint-wait-till-sent').uncheck();
    await form.locator('#nft-mint-wait-till-sent').check();
    await form.locator('#nft-mint-wait-send-seconds').fill('50');
    await form.locator('#nft-mint-attempt-send-every').fill('3');
    if(mintFixture.collection){
     await form.locator('#nft-mint-collection-key').fill(mintFixture.collection);
     await form.locator('#nft-mint-wait-till-verified').uncheck();
     await form.locator('#nft-mint-wait-till-verified').check();
     await form.locator('#nft-mint-wait-verify-seconds').fill('40');
     await form.locator('#nft-mint-attempt-verify-every').fill('2');
    }
    const [created]=await Promise.all([
     page.waitForResponse(r=>r.request().method()==='POST'&&new URL(r.url()).pathname==='/api/nft/mint-nft',{timeout:95000}),
     form.locator('#nft-mint-submit-btn').click()
    ]);
    const record=await checked(created);
    assert.match(record.id,/^[a-f0-9-]{36}$/);
    assert.equal(record.title,title);
    const token=(record.web3NFTs||record.web3Nfts)?.[0];
    const address=token?.nftTokenAddress;
    const transaction=token?.mintTransactionHash||record.mintTransactionHash||token?.transactionResult;
    assert.match(address,/^[1-9A-HJ-NP-Za-km-z]{32,44}$/);
    assert.match(transaction,/^[1-9A-HJ-NP-Za-km-z]{64,88}$/);
    stage='Independently confirm the finalized mint account and reopen its exact native metadata';
    const chain=mintFixture.chain;
    const delivery=token?.sendNFTTransactionHash||token?.sendNftTransactionHash;
    assert.match(delivery,/^[1-9A-HJ-NP-Za-km-z]{64,88}$/);
    await chain.finalized([transaction,delivery]);
    if(mintFixture.collection){
     const verification=token.verifyCollectionTransactionHash;
     assert.match(verification,/^[1-9A-HJ-NP-Za-km-z]{64,88}$/);
     await chain.finalized([verification]);
     const proof=await chain.rpc('getTransaction',[verification,{encoding:'json',commitment:'finalized',maxSupportedTransactionVersion:0}]);
     assert.equal(proof.meta.err,null);
     assert.ok(proof.transaction.message.accountKeys.includes(mintFixture.collection));
     assert.ok(proof.transaction.message.accountKeys.includes(mintFixture.program));
    }
    const holdings=await chain.rpc('getTokenAccountsByOwner',[recipient.address,{mint:address},{encoding:'jsonParsed',commitment:'finalized'}]);
    assert.equal(holdings.value.reduce((total,item)=>total+Number(item.account.data.parsed.info.tokenAmount.amount),0),1);
    assert.deepEqual((await chain.rpc('getTokenSupply',[address,{commitment:'finalized'}])).value.amount,'1');
    const [catalogue]=await Promise.all([
     page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname===getPath),
     nft.locator('#nft-refresh-btn').click()
    ]);
    const persisted=(await checked(catalogue)).find(row=>row.id===record.id);
    assert.equal(persisted.title,title);
    assert.equal(persisted.imageUrl,image);
    assert.equal(persisted.thumbnailUrl,image);
    assert.equal(persisted.description,'Owned OPORTAL native Metaplex mint');
    assert.equal(persisted.symbol,'OWNED');
    assert.equal(persisted.price,7.25);
    assert.equal(persisted.discount,1.5);
    assert.equal(persisted.memoText,'Owned no payment NFT');
    assert.equal(persisted.isForSale,false);
    if(mintFixture.collection)assert.equal(persisted.collectionPublicKey,mintFixture.collection);
    assert.equal(persisted.mintedByAvatarId,account.avatar.id);
    assert.equal((persisted.web3NFTs||persisted.web3Nfts)?.[0]?.nftTokenAddress,address);
    await nft.getByRole('button',{name:'View details for '+title,exact:true}).click();
    await nft.getByRole('heading',{name:title,exact:true}).waitFor({state:'visible'});
    if(mintFixture.onChainMetadata){
     stage='Independently read the exact NFT metadata from the native Solana storage route';
     assert.equal(persisted.storeNFTMetaDataOnChain,true);
     const savedToken=(persisted.web3NFTs||persisted.web3Nfts)?.[0];
     const fileId=Object.entries(savedToken).find(([name])=>name.toLowerCase()==='jsonmetadataurlholonid')?.[1];
     assert.match(fileId,/^[a-f0-9-]{36}$/);
     const storage=await context.request.get(proxyOrigin+'/api/data/load-holon/'+fileId+'/false/false/0/false/0/SolanaOASIS/false',{
      headers:{Authorization:'Bearer '+await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken())}
     });
     const holon=await checked(storage);
     assert.equal(holon.id,fileId);
     assert.equal(JSON.parse(holon.metaData.data).name,title);
     assert.ok(holon.providerUniqueStorageKey?.SolanaOASIS||holon.providerUniqueStorageKey?.['3']);
    }
    if(mintFixture.externalMetadata){
     stage='Open the exact persisted external NFT metadata document';
     const savedUri=Object.entries(persisted).find(([name])=>name.toLowerCase()==='jsonmetadataurl')?.[1];
     assert.equal(savedUri,mintFixture.externalMetadata);
     const [documentTab]=await Promise.all([
      page.waitForEvent('popup'),nft.getByRole('link',{name:/View JSON/}).click()
     ]);
     try{
      await documentTab.waitForURL(savedUri);
      const readback=await documentTab.evaluate(async()=>{
       const response=await fetch(location.href);
       const json=await response.json();
       return {status:response.status,name:json.name,image:json.image};
      });
      assert.equal(readback.status,200);
      assert.equal(readback.name,'SMB #2194');
      assert.match(readback.image,/^https?:\/\//);
     }finally{await documentTab.close();}
    }
    if(popupGroup==='nft-mint-native'){
     stage='Open NFT Details View JSON and read its exact authorized native file';
     const savedToken=(persisted.web3NFTs||persisted.web3Nfts)?.[0];
     const fileId=savedToken.jsonMetaDataURLHolonId||savedToken.jSONMetaDataURLHolonId||savedToken.JSONMetaDataURLHolonId;
     assert.match(fileId,/^[a-f0-9-]{36}$/);
     const [file]=await Promise.all([
      page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname==='/api/data/load-holon/'+fileId),
      nft.getByRole('button',{name:'View JSON',exact:true}).click()
     ]);
     assert.equal(file.status(),200);
     const storedFile=await checked(file);
     assert.equal(storedFile.id,fileId);
     const savedJson=JSON.parse(storedFile.metaData.data);
     assert.equal(savedJson.name,title);
     assert.equal(savedJson.image,image);
     const displayed=nft.locator('#nft-detail-json-content');
     await displayed.getByText(title,{exact:false}).waitFor({state:'visible'});
     assert.deepEqual(JSON.parse(await displayed.textContent()),savedJson);
    }
    if(popupGroup==='nft-mint-address-native'){
     stage='Copy all four exact native mint and delivery records shown in NFT Details';
     for(const [label,expected] of [['Mint Tx',transaction],['Send Tx',delivery],['Token Address',address],['Owner Wallet',recipient.address]]){
      const row=nft.locator('.nft-detail-row').filter({has:page.locator('.nft-detail-row-label').getByText(label,{exact:true})});
      await row.getByRole('button',{name:'Copy',exact:true}).click();
      await page.waitForFunction(async exact=>await navigator.clipboard.readText()===exact,expected);
     }
     await page.evaluate(()=>navigator.clipboard.writeText(''));
    }
    await nft.locator('#nft-detail-back-btn').click();
   }
   assert.equal(mintFixture.writes,mintFixture.recipients.length);
   await nft.locator('#nft-modal-close-btn').click();
   await nft.waitFor({state:'hidden'});assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'NftMintNative',passed:true,stage:'Native Metaplex mint and exact wallet delivery passed',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: OPORTAL minted a real private ledger NFT and reopened exact native metadata.');
   return;
  }
  if(['nft-provider-controls','nft-sale-explorer','nft-place-controls','nft-transfer-native','nft-transfer-wallet-native'].includes(popupGroup)){
   stage='Save two owned NFT catalogue metadata records in native WEB4';
   const crypto=require('node:crypto');
   const fixtures=[
    {name:'Owned Solana catalogue NFT',provider:'SolanaOASIS',value:3,id:crypto.randomUUID()},
    {name:'Owned Ethereum catalogue NFT',provider:'EthereumOASIS',value:7,id:crypto.randomUUID()}
   ];
   const collectionKey=crypto.randomUUID();
   const outside={name:'Owned standalone NFT',provider:'SolanaOASIS',value:3,id:crypto.randomUUID()};
   if(['nft-provider-controls','nft-sale-explorer'].includes(popupGroup)){
    stage='Read the archived public Solana sale transaction without making a chain write';
    const sale={
     signature:'5nNtjezQMYBHvgSQmoRmJPiXGsPAWmJPoGSa64xanqrauogiVzFyGQhKeFataHGXq51jR2hjbzNTkPUpP787HAmL',
     mint:'FdsNQE5EeCe57tbEYCRV1JwW5dzNCof7MUTaGWhmzYqu',slot:171942732
    };
    const receipt=await fetch('https://api.mainnet-beta.solana.com',{
     method:'POST',headers:{'Content-Type':'application/json'},signal:AbortSignal.timeout(12000),
     body:JSON.stringify({jsonrpc:'2.0',id:1,method:'getTransaction',
      params:[sale.signature,{encoding:'jsonParsed',commitment:'finalized',maxSupportedTransactionVersion:0}]})
    });
    assert.equal(receipt.status,200);
    const chain=(await receipt.json()).result;
    assert.equal(chain?.slot,sale.slot);
    assert.equal(chain.meta.err,null);
    assert.ok(chain.transaction.signatures.includes(sale.signature));
    assert.ok(chain.meta.postTokenBalances.some(token=>token.mint===sale.mint));
    outside.publicSale=sale;
   }
   const persisted=[fixtures[0],outside,fixtures[1]];
   for(const nft of persisted){
    const operationId=crypto.randomUUID();
    const native=nftNative?.tokens[persisted.indexOf(nft)];
    const saved=await context.request.post(proxyOrigin+'/api/data/save-holon',{
     headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
     data:{holon:{id:nft.id,name:nft.name,description:'Owned NFT catalogue metadata',holonType:'Web4NFT',parentHolonId:account.avatar.id,
      metaData:{'NFT.MintedByAvatarId':account.avatar.id,'NFT.WEB4NFT':JSON.stringify({Id:nft.id,Title:nft.name,CollectionPublicKey:nft===outside?'':collectionKey,MintedByAvatarId:account.avatar.id,CurrentOwnerAvatarId:account.avatar.id,OnChainProvider:{Value:nft.value},OffChainProvider:{Value:47},NFTOffChainMetaType:{Value:0},NFTStandardType:{Value:0},MintWalletAddress:native?nftNative.sender:'',LastSaleTransactionHash:nft.publicSale?.signature,Web3NFTs:native?[{NFTTokenAddress:native.mint,TokenId:native.mint,OnChainProvider:{Value:3}}]:nft.publicSale?[{NFTTokenAddress:nft.publicSale.mint,TokenId:nft.publicSale.mint,OnChainProvider:{Value:3}}]:[]})}},
      saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[nft.id]:null}}
    });
    if(saved.status()!==200)stage='Native NFT catalogue metadata save HTTP '+saved.status();
    assert.equal(saved.status(),200);
    const raw=await saved.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    assert.equal(body.result.id,nft.id);
   }
   const nft=page.locator('#nft-modal-block'),grid=nft.locator('#nft-grid');
   const nativeRead=async action=>{
    const [reply]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/nft/load-all-nfts-for-avatar/'+account.avatar.id),
     action()
    ]);
    assert.equal(reply.status(),200);
    const raw=await reply.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    for(const expected of persisted){
     const stored=body.result.find(item=>item.id===expected.id);
     assert.equal(stored?.onChainProvider?.name,expected.provider);
     assert.equal(stored?.title,expected.name);
     assert.equal(stored?.collectionPublicKey||'',expected===outside?'':collectionKey);
     if(expected.publicSale)assert.equal(stored?.lastSaleTransactionHash,expected.publicSale.signature);
    }
   };
   stage='Read both exact native NFT catalogue entries from the shipping popup';
   await nativeRead(()=>page.locator('#dashboard #dash-card-nfts').click());
   await nft.waitFor({state:'visible'});
   try {
    for(const record of fixtures){
     stage='Render '+record.provider+' from native NFT catalogue';
     await grid.getByRole('button',{name:'View details for '+record.name,exact:true}).waitFor({state:'visible'});
    }
   } catch(error){
    const diagnostic=await nft.evaluate(el=>({
     catalogVisible:!!el.querySelector('#nft-tab-standard:not([hidden])'),
     cards:el.querySelectorAll('#nft-grid .nft-card').length,
     unnamed: [...el.querySelectorAll('#nft-grid .nft-card-name')].filter(card=>card.textContent==='Unnamed NFT').length,
     status:el.querySelector('#nft-modal-status')?.className,
     empty:!el.querySelector('#nft-empty-standard')?.hidden
    }));
    stage+=' '+JSON.stringify(diagnostic);
    throw error;
   }
   if(nftNative){
    const panel=nft.locator('#nft-detail-send-panel');
    for(const [index,token] of nftNative.tokens.entries()){
     stage='Open the exact owned NFT and select its native token';
     const record=persisted[index];
     await grid.getByRole('button',{name:'View details for '+record.name,exact:true}).click();
     await nft.getByRole('heading',{name:record.name,exact:true}).waitFor({state:'visible'});
     await nft.locator('#nft-detail-send-btn').click();
     await panel.waitFor({state:'visible'});
     const option=await panel.locator('select option').filter({hasText:token.mint}).getAttribute('value');
     assert.ok(option);
     await panel.locator('#nft-detail-send-token').selectOption(option);
     await panel.locator('#nft-detail-send-from').fill(nftNative.sender);
     if(token.method==='wallet'){
      await panel.locator('#nft-detail-send-by-wallet-btn').click();
      await panel.locator('#nft-detail-send-to').fill(nftNative.target);
      await panel.locator('#nft-detail-send-cancel-btn').click();
      await panel.waitFor({state:'hidden'});
      assert.equal(nftNative.transfers,0);
      await nft.locator('#nft-detail-send-btn').click();
      await panel.locator('#nft-detail-send-close-btn').click();
      await panel.waitFor({state:'hidden'});
      assert.equal(nftNative.transfers,0);
      await nft.locator('#nft-detail-send-btn').click();
      await panel.locator('#nft-detail-send-token').selectOption(option);
      await panel.locator('#nft-detail-send-from').fill(nftNative.sender);
      await panel.locator('#nft-detail-send-by-wallet-btn').click();
      await panel.locator('#nft-detail-send-to').fill(nftNative.target);
     }else{
      await panel.locator('#nft-detail-send-by-avatar-btn').click();
      await panel.locator('#nft-detail-send-avatar-username').fill(nftNative.username);
     }
     await panel.locator('#nft-detail-send-amount').fill('1');
     await panel.locator('#nft-detail-send-memo').fill('Owned OPORTAL '+token.method);
     stage='Check custody using the same shipping browser session immediately before NFT transfer';
     const browserToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
     assert.ok(browserToken);
     const stored=await account.call('read browser-owned native Solana wallet','GET','/api/wallet/avatar/'+account.avatar.id+'/wallets/false/false',undefined,browserToken);
     const group=Object.entries(stored).find(([provider])=>provider==='SolanaOASIS'||provider==='3')?.[1];
     assert.ok(group?.some(wallet=>wallet.walletAddress===nftNative.sender&&wallet.avatarId===account.avatar.id),'Exact browser wallet custody missing');
     stage='Submit native NFT transfer to the owned '+token.method+' recipient';
     const [sent]=await Promise.all([page.waitForResponse(
      r=>r.request().method()==='POST'&&new URL(r.url()).pathname==='/api/nft/send-nft',{timeout:95000}),
      panel.locator('#nft-detail-send-submit-btn').click()]);
     const raw=await sent.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
     if(body?.isError)stage='Native NFT transfer rejection '+reportOwnedNftFailure(body,'send');
     assert.equal(sent.status(),200);assert.equal(body.isError,false);
     const signature=body.result?.sendTransactionResult;
     assert.match(signature,/^[1-9A-HJ-NP-Za-km-z]{64,88}$/);
     await panel.locator('#nft-detail-send-status').getByText('Transfer submitted. Transaction: '+signature,{exact:true}).waitFor({state:'visible'});
     stage='Read the finalized NFT signer and recipient token accounts from private Agave';
     await nftNative.finalized([signature]);
     const transaction=await nftNative.connection.getParsedTransaction(signature,{commitment:'finalized',maxSupportedTransactionVersion:0});
     const memo=transaction?.transaction.message.instructions.find(instruction=>instruction.program==='spl-memo');
     assert.equal(memo?.parsed,'Owned OPORTAL '+token.method);
     assert.equal((await nftNative.spl.getAccount(nftNative.connection,token.source,'finalized')).amount,0n);
     assert.equal((await nftNative.spl.getAccount(nftNative.connection,token.recipient,'finalized')).amount,1n);
     await nft.locator('#nft-detail-back-btn').click();
    }
    assert.equal(nftNative.transfers,nftNative.tokens.length);
    await nft.locator('#nft-modal-close-btn').click();
    await nft.waitFor({state:'hidden'});assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'NftTransferNative',passed:true,stage:'Exact native NFT transfers reached the selected owned recipients',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: OPORTAL delivered the owned tokens across private Agave and read back the finalized accounts.');
    return;
   }
   stage='Select Ethereum and open the exact filtered NFT detail';
   await nft.locator('#nft-provider-select').selectOption('EthereumOASIS');
   await grid.getByText(fixtures[1].name,{exact:true}).waitFor({state:'visible'});
   await grid.getByText(fixtures[0].name,{exact:true}).waitFor({state:'hidden'});
   await grid.getByRole('button',{name:'View details for '+fixtures[1].name,exact:true}).click();
   await nft.getByRole('heading',{name:fixtures[1].name,exact:true}).waitFor({state:'visible'});
   await nft.locator('#nft-detail-back-btn').click();
   await nft.locator('#nft-detail-panel').waitFor({state:'hidden'});
   stage='Restore and refresh the exact native NFT catalogue';
   await nft.locator('#nft-provider-select').selectOption('All');
   await grid.getByText(fixtures[0].name,{exact:true}).waitFor({state:'visible'});
   await nativeRead(()=>nft.locator('#nft-refresh-btn').click());
   for(const record of fixtures)await grid.getByText(record.name,{exact:true}).waitFor({state:'visible'});
   stage='Group the persisted collection and open each exact member';
   const group=nft.locator('#nft-group-by-collection');
   await group.check();
   const collection=grid.locator('[data-collection-key="'+collectionKey+'"]');
   await collection.getByText('2 NFTs',{exact:true}).waitFor({state:'visible'});
   await collection.click();
   const expanded=grid.locator('[data-collection-expanded="'+collectionKey+'"]');
   for(const record of fixtures){
    await expanded.getByRole('button',{name:'View details for '+record.name,exact:true}).click();
    await nft.getByRole('heading',{name:record.name,exact:true}).waitFor({state:'visible'});
    if(popupGroup==='nft-provider-controls'){
     stage='Copy the exact persisted native collection address';
     const row=nft.locator('.nft-detail-row').filter({has:page.locator('.nft-detail-row-label').getByText('Collection',{exact:true})});
     await row.getByRole('button',{name:'Copy',exact:true}).click();
     await page.waitForFunction(async exact=>await navigator.clipboard.readText()===exact,collectionKey);
     await page.evaluate(()=>navigator.clipboard.writeText(''));
    }
    await nft.locator('#nft-detail-back-btn').click();
   }
   await expanded.getByRole('button',{name:'← Back to Collections',exact:true}).click();
   await expanded.waitFor({state:'hidden'});
   await group.uncheck();
   for(const record of persisted)await grid.getByText(record.name,{exact:true}).waitFor({state:'visible'});
   if(outside.publicSale&&popupGroup==='nft-provider-controls'){
    stage='Copy the exact archived public sale signature from the native NFT detail';
    await grid.getByRole('button',{name:'View details for '+outside.name,exact:true}).click();
    const row=nft.locator('.nft-detail-row').filter({has:page.locator('.nft-detail-row-label').getByText('Last Sale Tx',{exact:true})});
    await row.getByRole('button',{name:'Copy',exact:true}).click();
    await page.waitForFunction(async exact=>await navigator.clipboard.readText()===exact,outside.publicSale.signature);
    await page.evaluate(()=>navigator.clipboard.writeText(''));
    await nft.locator('#nft-detail-back-btn').click();
   }

   if(popupGroup==='nft-sale-explorer'){
    stage='Open the real Last Sale link to the archived Solana transaction';
    await grid.getByRole('button',{name:'View details for '+outside.name,exact:true}).click();
    const row=nft.locator('.nft-detail-row').filter({has:page.locator('.nft-detail-row-label').getByText('Last Sale Tx',{exact:true})});
    const [explorer]=await Promise.all([page.waitForEvent('popup'),row.getByRole('link').click()]);
    try{
     const target='https://explorer.solana.com/tx/'+outside.publicSale.signature;
     await explorer.waitForURL(target);
     const screening=explorer.getByText(/Vercel Security Checkpoint|verifying your browser/i).first();
     const identity=explorer.getByText(outside.publicSale.signature,{exact:true}).first();
     await Promise.race([identity.waitFor({state:'visible',timeout:16000}),screening.waitFor({state:'visible',timeout:16000})]);
     if(await screening.isVisible())stage='Canonical explorer presented its external browser checkpoint';
     assert.equal(await screening.isVisible(),false);
     assert.equal(await identity.isVisible(),true);
     await explorer.getByText(/^(?:Success|Finalized)$/i).first().waitFor({state:'visible',timeout:16000});
    }finally{await explorer.close();}
    await nft.locator('#nft-detail-back-btn').click();
   }
   if(popupGroup==='nft-place-controls'){
    stage='Fill every Place Geo-NFT field for the persisted owned asset';
    geoPlacementRequest={originalOASISNFTId:outside.id,originalOASISNFTOffChainProvider:'MongoDBOASIS',
     geoNFTMetaDataProvider:'Default',lat:51.5074,long:-0.1278,allowOtherPlayersToAlsoCollect:false,
     permSpawn:false,globalSpawnQuantity:3,playerSpawnQuantity:2,respawnDurationInSeconds:0};
    await nft.locator('#nft-provider-select').selectOption('SolanaOASIS');
    const trigger=nft.locator('#nft-btn-place');
    const form=nft.locator('#nft-form-place');
    stage='Close and cancel the exact Place form before writing a GeoNFT';
    await trigger.click();
    await form.waitFor({state:'visible'});
    await form.getByRole('button',{name:'Close',exact:true}).click();
    await form.waitFor({state:'hidden'});
    await trigger.click();
    await form.waitFor({state:'visible'});
    await form.getByRole('button',{name:'Cancel',exact:true}).click();
    await form.waitFor({state:'hidden'});
    assert.equal(geoPlacementWrites,0);
    const before=await account.call('owned GeoNFT before submit','GET','/api/nft/load-all-geo-nfts-for-avatar/'+account.avatar.id,undefined,ownedToken);
    assert.deepEqual(before,[]);
    stage='Fill the six exact owned GeoNFT placement fields';
    await trigger.click();
    await form.waitFor({state:'visible'});
    await form.locator('#nft-place-nft-select').selectOption(outside.id);
    for(const [selector,value] of [
     ['#nft-place-lat',51.5074],['#nft-place-lng',-0.1278],
     ['#nft-place-global-qty',3],['#nft-place-player-qty',2]
    ])await form.locator(selector).fill(String(value));
    await form.locator('#nft-place-allow-collect').uncheck();
    await form.locator('#nft-place-perm-spawn').uncheck();
    stage='Place the owned NFT through native WEB4 and obtain the stored identity';
    const [placed]=await Promise.all([
     page.waitForResponse(response=>new URL(response.url()).pathname==='/api/nft/place-geo-nft'),
     form.locator('#nft-place-submit-btn').click()
    ]);
    assert.equal(placed.status(),200);
    const raw=await placed.json(),native=typeof raw.isError==='boolean'?raw:raw.result;
    if(native.isError){
     const message=String(native.message||'');
     const reason=[
      [/current owner/i,'owner verification'],
      [/not a valid OASIS.*Provider/i,'invalid native provider'],
      [/saving metadata holon|admission|tariff|priced operation/i,'metadata save or admission'],
      [/loading original OASIS NFT|No Holon Found/i,'original record read'],
      [/unknown error/i,'native placement exception']
     ].find(([pattern])=>pattern.test(message));
     stage='Native GeoNFT placement '+(reason?.[1]||'logical error');
    }
    assert.equal(native.isError,false);
    const identity=native.result.id;
    assert.match(identity,/^[0-9a-f-]{36}$/i);
    const original=Object.entries(native.result).find(([name])=>name.toLowerCase()==='originalweb4oasisnftid');
    assert.equal(original?.[1],outside.id);
    await form.waitFor({state:'hidden'});
    stage='Read back the exact saved GeoNFT with its map coordinates and spawn policy';
    const stored=await account.call('owned GeoNFT readback','GET','/api/nft/load-all-geo-nfts-for-avatar/'+account.avatar.id,undefined,ownedToken);
    const geonft=stored.find(row=>row.id===identity);
    assert.ok(geonft);
    for(const name of ['lat','long','allowOtherPlayersToAlsoCollect','permSpawn','globalSpawnQuantity','playerSpawnQuantity'])
     assert.equal(geonft[name],geoPlacementRequest[name]);
    await nft.locator('[data-tab="geo"]').click();
    const card=nft.locator('#nft-geo-grid .nft-card').filter({has:page.getByText(outside.name,{exact:true})});
    await card.getByText('📍 51.5074, -0.1278',{exact:true}).waitFor({state:'visible'});
    assert.equal(geoPlacementWrites,1);
   }
   if(popupGroup==='nft-provider-controls'){
    stage='Open the real OASIS Omniverse public repository from the signed-in NFT footer';
    const [publicDocs]=await Promise.all([
     page.waitForEvent('popup'),nft.getByRole('link',{name:'OASIS Omniverse',exact:true}).click()
    ]);
    try{
     await publicDocs.waitForURL('https://github.com/NextGenSoftwareUK/OASIS/tree/master/OASIS%20Omniverse');
     await publicDocs.waitForFunction(()=>document.title.includes('OASIS Omniverse')&&document.body.innerText.includes('OASIS Omniverse'));
     assert.equal(await publicDocs.evaluate(()=>window.opener===null),true);
    }finally{await publicDocs.close();}
   }
   await page.keyboard.press('Escape');
   await nft.waitFor({state:'hidden'});
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:popupGroup==='nft-place-controls'?'NftPlaceControls':'NftProviderControls',passed:true,stage:popupGroup==='nft-place-controls'?'Native GeoNFT placement and persisted readback passed':'Native NFT provider and exact collection controls passed',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: NFT Wallet filtered and refreshed real persisted owned NFT metadata.');
   return;
  }
  if(popupGroup==='dashboard-web4-cards'){
   const dashboard=page.locator('#dashboard');
   const read=async(path,action)=>{
    const [response]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===path&&r.request().method()==='GET'),action()]);
    assert.equal(response.status(),200);
    const raw=await response.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    return body.result;
   };
   for(const [card,tab,endpoint] of [
    ['#dash-card-nfts','standard','load-all-nfts-for-avatar'],
    ['#dash-card-geonfts','geo','load-all-geo-nfts-for-avatar']
   ]){
    stage='Dashboard '+tab+' NFT card loads its native tab';
    const tokens=await read('/api/nft/'+endpoint+'/'+account.avatar.id,()=>dashboard.locator(card).click());
    assert.ok(Array.isArray(tokens));
    const nft=page.locator('#nft-modal-block');
    await nft.locator('#nft-tab-'+tab).waitFor({state:'visible'});
    assert.equal(await nft.locator('.nft-tab[data-tab="'+tab+'"]').evaluate(element=>element.classList.contains('is-active')),true);
    await nft.locator('#nft-modal-close-btn').click();
    await nft.waitFor({state:'hidden'});
   }
   if(errors[1])stage='Dashboard JS failure '+errors[1];
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'DashboardAccountCards',passed:true,stage:'NFT and GeoNFT cards opened native WEB4 content',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Dashboard NFT and GeoNFT opened the matching native WEB4 content.');
   return;
  }
  if(popupGroup==='dashboard-subscription'){
   const dashboard=page.locator('#dashboard');
   stage='Dashboard Subscription card opens the native personal account';
   await dashboard.locator('#dash-card-plan').click();
   const settings=page.locator('#settings-modal-block');
   const subscription=settings.locator('#subscription-content');
   await subscription.waitFor({state:'visible'});
   await subscription.locator('[data-tab="mysubs"]').click();
   assert.ok(reads.some(entry=>entry.path==='/api/subscription/subscriptions/me'&&entry.status===200));
   const stored=await account.call('stored dashboard subscription','GET','/api/subscription/subscriptions/me',undefined,ownedToken);
   const active=stored.find(row=>row.planId==='free'&&row.status==='active');
   assert.ok(active);
   await subscription.locator('#sub-mysubs-list').getByText(active.planName||'Subscription',{exact:true}).waitFor();
   await settings.locator('#settings-modal-close-btn').click();
   await settings.waitFor({state:'hidden'});
   if(errors[1])stage='Dashboard JS failure '+errors[1];
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'DashboardSubscription',passed:true,stage:'Subscription card rendered the stored native Free plan',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: The Dashboard Subscription card displayed the owned Free plan from native WEB4.');
   return;
  }
  if(popupGroup==='dashboard-web4'){
   const dashboard=page.locator('#dashboard');
   await dashboard.waitFor({state:'visible'});
   await page.waitForFunction(name=>document.getElementById('dash-name')?.textContent===name,account.username);
   const inventoryEmpty={selector:'#inv-mine-list',text:'Your inventory is empty.'};
   const giftEmpty={selector:'#gifts-inbox-list',text:'No gifts yet.'};
   const karmaEmpty={selector:'#karma-records-list',text:'No karma records found.'};
   const fileEmpty={selector:'#files-list',text:'No files stored yet.'};
   const walletEmpty={selector:'#wallet-grid-empty'};
   const open=async (description,action,path,ready,close)=>{
    stage='Dashboard opens '+description;
    const [reply]=await Promise.all([
     page.waitForResponse(response=>new URL(response.url()).pathname.toLowerCase()===path&&response.request().method()==='GET'),
     action.click()
    ]);
    assert.equal(reply.status(),200);
    const raw=await reply.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    const visible=page.locator(ready.selector);
    await visible.waitFor({state:'visible'});
    if(ready.text)await page.waitForFunction(({selector,text})=>document.querySelector(selector)?.textContent.includes(text),ready);
    await page.locator(close).click();
    await page.waitForURL(origin+'/portal.html');
    await dashboard.waitFor({state:'visible'});
   };
   const walletPath='/api/wallet/avatar/'+account.avatar.id+'/wallets/false/false';
   await open('Karma',dashboard.locator('#dash-card-karma'),'/api/karma/activity',karmaEmpty,'#karma-modal-close-btn');
   await open('Files',dashboard.locator('#dash-card-files'),'/api/files/get-all-files-stored-for-current-logged-in-avatar',fileEmpty,'#files-close-btn');
   await open('Wallet',dashboard.locator('#dash-card-wallets'),walletPath,walletEmpty,'#wallet-modal-close-btn');
   await open('Gifts',dashboard.locator('#dash-card-gifts'),'/api/gifts/my-gifts',giftEmpty,'#gifts-close-btn');
   await open('Inventory',dashboard.locator('#dash-card-inventory'),'/api/avatar/inventory',inventoryEmpty,'#inventory-close-btn');
   await open('Karma through View All',dashboard.getByRole('button',{name:'View All',exact:true}),'/api/karma/activity',karmaEmpty,'#karma-modal-close-btn');
   await open('Wallet through its panel',dashboard.getByRole('button',{name:'Open',exact:true}),walletPath,walletEmpty,'#wallet-modal-close-btn');

   stage='Dashboard Data card reads owned holons';
   const [dataReply]=await Promise.all([
    page.waitForResponse(response=>new URL(response.url()).pathname==='/api/data/load-holons-for-parent'&&response.request().method()==='POST'),
    dashboard.locator('#dash-card-holons').click()
   ]);
   assert.equal(dataReply.status(),200);
   const rawData=await dataReply.json(), data=typeof rawData.isError==='boolean'?rawData:rawData.result;
   assert.equal(data.isError,false);
   assert.ok(Array.isArray(data.result));
   await page.waitForFunction(count=>document.querySelector('#data-modal-block').classList.contains('is-selected')&&
    document.querySelector('#data-modal-status').hidden&&document.querySelectorAll('#data-browse-grid .data-holon-card').length===count,data.result.length);
   await page.locator('#data-modal-close-btn').click();
   await page.waitForURL(origin+'/portal.html');
   assert.equal(dataReads,1);

   for(const [description,action] of [
    ['profile hero',dashboard.locator('.dash-hero-avatar')],
    ['My Avatar quick action',dashboard.locator('.dash-qa-btn').filter({hasText:'My Avatar'})]
   ]){
    stage='Dashboard '+description+' reads the owned profile';
    const [profileReply]=await Promise.all([
     page.waitForResponse(response=>new URL(response.url()).pathname==='/api/avatar/profile'&&response.request().method()==='GET'),
     action.click()
    ]);
    assert.equal(profileReply.status(),200);
    const raw=await profileReply.json(), profile=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(profile.isError,false);
    assert.equal(profile.result.profile.avatarId,account.avatar.id);
    await page.waitForFunction(name=>{
     const input=document.getElementById('av-username');
     return input?.value===name&&!input.disabled&&document.getElementById('avatar-modal-block').classList.contains('is-selected');
    },profile.result.profile.username);
    await page.locator('#avatar-modal-close-btn').click();
    await page.waitForURL(origin+'/portal.html');
   }
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'DashboardWeb4',passed:true,stage:'Owned dashboard and ten popup entry controls',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: dashboard navigation opened real WEB4 Karma, Files, Wallet, Gifts, Inventory, Data and Avatar views and returned after each.');
   return;
  }
  if(['notifications-list','messaging-notifications'].includes(popupGroup)){
   const notificationsPath='/api/messaging/notifications';
   const send=async number=>assert.equal(await recipient.call(
    'owned notification fixture','POST','/api/messaging/send-message-to-avatar/'+account.avatar.id,
    'Owned notification '+number+' for '+account.avatar.id,recipientToken),true);
   const readOwned=async offset=>account.call(
    'owned notification state','GET',notificationsPath+'?limit=50&offset='+offset,undefined,ownedToken);
   if(popupGroup==='messaging-notifications'){
    stage='Seed more owned notifications than one Messaging page';
    for(let number=1;number<=21;number++)await send(number);
    const seeded=await readOwned(0);
    assert.equal(seeded.length,21);
    const popup=page.locator('#messaging-modal-block');
    const rows=popup.locator('#msg-notifications-list .msg-notification-row');
    const readPage=async (offset,action)=>{
     const [reply]=await Promise.all([page.waitForResponse(response=>{
      const url=new URL(response.url());
      return url.pathname===notificationsPath&&url.searchParams.get('limit')==='20'&&url.searchParams.get('offset')===String(offset);
     }),action()]);
     assert.equal(reply.status(),200);
     const raw=await reply.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
     assert.equal(body.isError,false);
     return body.result.map(row=>row.id);
    };
    stage='Open the Messaging Notifications tab and load older records';
    await page.locator('#dash-card-messages').click();
    const first=await readPage(0,()=>popup.locator('[data-tab="notifications"]').click());
    assert.deepEqual(first,seeded.slice(0,20).map(row=>row.id));
    const older=await readPage(20,()=>popup.locator('#msg-notifications-more').click());
    assert.deepEqual(older,seeded.slice(20).map(row=>row.id));
    await page.waitForFunction(()=>document.querySelectorAll('#msg-notifications-list .msg-notification-row').length===21);
    stage='Refresh the Messaging Notifications tab after another stored delivery';
    await send(22);
    const newest=await readOwned(0);
    assert.equal(newest.length,22);
    assert.ok(!first.includes(newest[0].id));
    assert.deepEqual(await readPage(0,()=>popup.locator('#msg-notifications-refresh').click()),newest.slice(0,20).map(row=>row.id));
    stage='Mark all owned Messaging notifications and messages as read';
    const messages=()=>account.call('owned message state','GET','/api/messaging/messages?limit=50&offset=0',undefined,ownedToken);
    expectedPanelMessageIds=(await messages()).filter(row=>row.isRead===false).map(row=>row.id).sort();
    incomingNotificationIds=newest.filter(row=>row.isRead===false).map(row=>row.id).sort();
    assert.ok(expectedPanelMessageIds.length>0&&incomingNotificationIds.length===22);
    await popup.locator('#msg-mark-read-btn').click();
    await page.waitForFunction(()=>document.getElementById('messaging-modal-status')?.textContent==='Inbox marked as read.');
    assert.equal(markedMessages,1);assert.equal(markedNotifications,1);
    assert.equal((await readOwned(0)).filter(row=>row.isRead===true).length,22);
    assert.equal((await messages()).filter(row=>expectedPanelMessageIds.includes(row.id)&&row.isRead===true).length,expectedPanelMessageIds.length);
    await rows.first().waitFor({state:'visible'});
    await popup.locator('#messaging-modal-close-btn').click();
    await popup.waitFor({state:'hidden'});
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'MessagingNotifications',passed:true,stage:'Messaging tab pagination refresh and persisted inbox mark-read',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Messaging Notifications tab rendered owned WEB4 pages, refreshed and persisted bulk read state.');
    return;
   }
   stage='Persist native owned notifications and mark the newest as read';
   for(let number=1;number<=51;number++)await send(number);
   const storedFirst=await readOwned(0);
   const storedOlder=await readOwned(50);
   assert.equal(storedFirst.length,50);
   assert.ok(storedOlder.length>0);
   const markedId=storedFirst[0].id;
   assert.equal(await account.call('fixture read state','POST','/api/messaging/mark-notifications-read',[markedId],ownedToken),true);
   assert.equal((await readOwned(0)).find(row=>row.id===markedId).isRead,true);

   const panel=page.locator('#notif-panel');
   const rows=panel.locator('.notif-row');
   const highlighted=panel.locator('.notif-row--read');
   const proofFor=offset=>page.waitForResponse(response=>{
    const url=new URL(response.url());
    return url.pathname===notificationsPath&&url.searchParams.get('limit')==='50'&&
     url.searchParams.get('offset')===String(offset)&&response.request().method()==='GET';
   });
   const readResponse=async response=>{
    assert.equal(response.status(),200);
    const body=await response.json();
    assert.equal(body.isError,false);
    return body.result;
   };

   stage='Open the bell and compare the All and Unread views';
   const [opened]=await Promise.all([proofFor(0),page.locator('#notif-bell-btn').click()]);
   const visiblePage=await readResponse(opened);
   assert.deepEqual(visiblePage.map(row=>row.id),storedFirst.map(row=>row.id));
   await panel.locator('#notif-more-btn').waitFor({state:'visible'});
   await panel.locator('#notif-tab-all').click();
   assert.equal(await rows.count(),visiblePage.length);
   assert.equal(await highlighted.count(),visiblePage.filter(row=>row.isRead).length);
   await panel.locator('#notif-tab-unread').click();
   assert.equal(await rows.count(),visiblePage.filter(row=>!row.isRead).length);
   assert.equal(await highlighted.count(),0);

   stage='Load the older persisted notifications';
   const [loaded]=await Promise.all([proofFor(50),panel.locator('#notif-more-btn').click()]);
   const olderPage=await readResponse(loaded);
   assert.deepEqual(olderPage.map(row=>row.id),storedOlder.map(row=>row.id));
   await panel.locator('[data-notification-id="'+olderPage.find(row=>!row.isRead).id+'"]').waitFor({state:'visible'});
   assert.equal(await rows.count(),[...visiblePage,...olderPage].filter(row=>!row.isRead).length);

   stage='Refresh from zero and display a new stored notification';
   await send(52);
   const next=await readOwned(0);
   assert.ok(!visiblePage.some(row=>row.id===next[0].id));
   const [refresh]=await Promise.all([proofFor(0),panel.locator('#notif-refresh-btn').click()]);
   const refreshed=await readResponse(refresh);
   assert.deepEqual(refreshed.map(row=>row.id),next.map(row=>row.id));
   await panel.locator('[data-notification-id="'+next[0].id+'"]').waitFor({state:'visible'});
   assert.equal(await rows.count(),refreshed.filter(row=>!row.isRead).length);
   await panel.locator('#notif-panel-close-btn').click();
   await panel.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'NotificationsList',passed:true,stage:'Unread filter older page and persisted refresh',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual OPORTAL notification filters, pagination and refresh rendered real owned WEB4 records.');
   return;
  }
  if(popupGroup==='gifts'){
   let popup=page.locator('#gifts-modal-block');
   const waitGift=(method,path)=>page.waitForResponse(response=>
    new URL(response.url()).pathname===path&&response.request().method()===method);
   const openGifts=async()=>{
    const [opened]=await Promise.all([
     waitGift('GET','/api/gifts/my-gifts'),page.goto(origin+'/gifts',{waitUntil:'domcontentloaded'})
    ]);
    assert.equal(opened.status(),200);
    await popup.waitFor({state:'visible'});
   };

   stage='Sign in as the isolated gift recipient';
   reportBrowserPhase('gifts-recipient-sign-in');
   const recipientPage=await context.newPage();
   recipientPage.setDefaultTimeout(12000);
   recipientPage.on('pageerror',()=>errors.push('page-error'));
   await recipientPage.goto(origin+'/portal.html',{waitUntil:'domcontentloaded'});
   await recipientPage.locator('#login-email').waitFor({state:'attached'});
   await recipientPage.locator('.js-modal-trigger[data-signin="login"]:visible').first().click();
   await recipientPage.locator('#login-email').fill(recipient.username);
   await recipientPage.locator('#login-password').fill(recipient.password);
   const [recipientLogin]=await Promise.all([recipientPage.waitForResponse(r=>new URL(r.url()).pathname==='/api/avatar/authenticate'&&r.request().method()==='POST'),recipientPage.locator('#login-submit').click()]);
   httpFacts.push({path:'/api/avatar/authenticate',status:recipientLogin.status()});
   assert.equal(recipientLogin.status(),200);
   const loginBody=await recipientLogin.json();
   assert.notEqual(loginBody.isError,true);
   assert.notEqual(loginBody.result?.isError,true);
   const signedRecipient=loginBody.result?.result??loginBody.result;
   assert.equal(signedRecipient.id??signedRecipient.avatarId,recipient.avatar.id);
   await recipientPage.waitForFunction(id=>document.body&&JSON.parse((window.portalSession||localStorage).getItem('avatar')||'null')?.id===id,recipient.avatar.id);

   stage='Create the referenced holon and seed owned gift history';
   reportBrowserPhase('gifts-seed-history');
   const operationId=require('node:crypto').randomUUID();
   const holonResponse=await context.request.post(proxyOrigin+'/api/data/save-holon',{
    headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
    data:{holon:{id:giftHolonId,name:'Owned gift reference',parentHolonId:account.avatar.id},
     saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[giftHolonId]:null}}
   });
   const holonReply=await holonResponse.json();
   assert.equal(holonResponse.status(),200);
   assert.equal(holonReply.result.isSaved,true);
   assert.equal(holonReply.result.result.id,giftHolonId);
   const senderHistory=offset=>account.call('owned sent history','GET','/api/gifts/history?limit=50&offset='+offset,undefined,ownedToken);
   const seeded=new Set();
   for(let index=0;index<50;index++){
    const response=await context.request.post(proxyOrigin+'/api/gifts/send-gift/'+recipient.avatar.id,{
     headers:{Authorization:'Bearer '+ownedToken},params:{giftType:'Custom',message:'Owned history gift '+index},data:{}
    });
    assert.equal(response.status(),200);
    const body=await response.json();
    assert.equal(body.isError,false);
    assert.equal(body.result.fromAvatarId,account.avatar.id);
    assert.equal(body.result.toAvatarId,recipient.avatar.id);
    seeded.add(body.result.id);
   }
   assert.equal(seeded.size,50);

   stage='Open Gifts and send one owned gift';
   reportBrowserPhase('gifts-send');
   await openGifts();
   await popup.locator('[data-tab="send"]').click();
   await popup.locator('#gifts-to-id').fill(recipient.avatar.id);
   await popup.locator('#gifts-message').fill(giftMessage);
   await popup.locator('#gifts-item-id').fill(giftHolonId);
   const [sent]=await Promise.all([
    waitGift('POST','/api/gifts/send-gift/'+recipient.avatar.id),popup.locator('#gifts-send-btn').click()
   ]);
   httpFacts.push({path:'/api/gifts/send-gift',status:sent.status()});
   assert.equal(sent.status(),200);
   const giftBody=await sent.json();
   assert.equal(giftBody.isError,false);
   const gift=giftBody.result;
   assert.equal(gift.fromAvatarId,account.avatar.id);
   assert.equal(gift.toAvatarId,recipient.avatar.id);
   assert.equal(gift.message,giftMessage);
   assert.match(gift.id,/^[0-9a-f-]{36}$/i);
   giftId=gift.id;
   await page.waitForFunction(()=>document.querySelector('#gifts-status')?.textContent.includes('Gift sent!'));
   const inbox=async()=>await recipient.call('owned inbox readback','GET','/api/gifts/my-gifts',undefined,recipientToken);
   const initial=(await inbox()).filter(row=>row.id===giftId);
   assert.equal(initial.length,1);
   assert.equal(initial[0].message,giftMessage);
   assert.equal(initial[0].isReceived,false);
   assert.equal(initial[0].metadata.holonId,giftHolonId);

   stage='Page through the stored sent history';
   reportBrowserPhase('gifts-sent-history');
   const [firstPage]=await Promise.all([waitGift('GET','/api/gifts/history'),popup.locator('[data-tab="history"]').click()]);
   const firstHistory=(await firstPage.json()).result;
   assert.equal(firstPage.status(),200);
   assert.equal(firstHistory.length,50);
   assert.deepEqual(firstHistory.map(row=>row.id),(await senderHistory(0)).map(row=>row.id));
   const more=popup.locator('#gifts-history-more');
   await more.waitFor({state:'visible'});
   const [secondPage]=await Promise.all([waitGift('GET','/api/gifts/history'),more.click()]);
   assert.equal(secondPage.status(),200);
   assert.equal(new URL(secondPage.url()).searchParams.get('offset'),'50');
   const older=(await secondPage.json()).result;
   assert.equal(older.length,1);
   assert.deepEqual(older.map(row=>row.id),(await senderHistory(50)).map(row=>row.id));
   await popup.locator('#gifts-history-list .modal-item-row').filter({hasText:older[0].giftId}).waitFor({state:'visible'});
   await more.waitFor({state:'hidden'});

   stage='Return to My Gifts and dismiss with Escape';
   reportBrowserPhase('gifts-dismiss');
   await popup.getByRole('button',{name:'My Gifts',exact:true}).click();
   await popup.locator('#gifts-tab-inbox').waitFor({state:'visible'});
   await page.keyboard.press('Escape');
   await popup.waitFor({state:'hidden'});

   stage='Open the authenticated recipient inbox';
   reportBrowserPhase('gifts-recipient-inbox');
   await page.close();
   page=recipientPage;
   popup=page.locator('#gifts-modal-block');
   await openGifts();

   stage='Receive the stored gift through the actual inbox';
   reportBrowserPhase('gifts-receive');
   const receive=popup.locator('[data-gift-receive="'+giftId+'"]');
   const [received]=await Promise.all([waitGift('POST','/api/gifts/receive-gift/'+giftId),receive.click()]);
   assert.equal(received.status(),200);
   const receiveBody=await received.json();
   assert.equal(receiveBody.isError,false);assert.equal(receiveBody.result,true);
   assert.equal((await inbox()).find(row=>row.id===giftId).isReceived,true);

   stage='Open the gift and read the stored opened state';
   reportBrowserPhase('gifts-open');
   const open=popup.locator('[data-gift-open="'+giftId+'"]');
   const [opened]=await Promise.all([waitGift('POST','/api/gifts/open-gift/'+giftId),open.click()]);
   assert.equal(opened.status(),200);
   const openBody=await opened.json();
   assert.equal(openBody.isError,false);assert.equal(openBody.result,true);
   const row=popup.locator('#gifts-inbox-list .modal-item-row').filter({hasText:giftMessage});
   await row.getByText('Opened',{exact:true}).waitFor({state:'visible'});
   await row.getByText('Holon: '+giftHolonId,{exact:true}).waitFor({state:'visible'});
   const [refreshed]=await Promise.all([waitGift('GET','/api/gifts/my-gifts'),popup.locator('#gifts-refresh-btn').click()]);
   assert.equal(refreshed.status(),200);
   assert.equal((await refreshed.json()).result.find(giftRow=>giftRow.id===giftId).isOpened,true);
   await row.getByText('Opened',{exact:true}).waitFor({state:'visible'});

   stage='Load and refresh the stored gift history';
   reportBrowserPhase('gifts-refresh-history');
   const [historyLoad]=await Promise.all([
    waitGift('GET','/api/gifts/history'),popup.locator('[data-tab="history"]').click()
   ]);
   const history=popup.locator('#gifts-history-list');
   const openedHistory=history.locator('.modal-item-row').filter({hasText:giftId}).getByText('Opened',{exact:true});
   const verifyHistory=async response=>{
    assert.equal(response.status(),200);
    const body=await response.json();
    assert.equal(body.isError,false);
    const kinds=body.result.filter(entry=>entry.giftId===giftId).map(entry=>entry.transactionType);
    assert.ok(kinds.includes('Received')&&kinds.includes('Opened'));
    await openedHistory.waitFor({state:'visible'});
   };
   await verifyHistory(historyLoad);
   const [historyRefresh]=await Promise.all([
    waitGift('GET','/api/gifts/history'),popup.locator('#gifts-history-refresh').click()
   ]);
   await verifyHistory(historyRefresh);
   await popup.locator('#gifts-close-btn').click();
   await popup.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   assert.equal(giftWrites,3);
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'Gifts',passed:true,stage:'Direct Gifts inbox and persisted holon reference and older history',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: owned sender and recipient persisted one gift and read the received and opened states through isolated WEB4.');
   return;
  }
  if(popupGroup==='karma-ledger'){
   const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   assert.ok(token);
   const unique='Owned ledger '+require('node:crypto').randomUUID();
   const title=index=>unique+' record '+index;
   const save=async index=>{
    const reply=await context.request.post(proxyOrigin+'/api/karma/add-karma-to-avatar/'+account.avatar.id,{
     headers:{Authorization:'Bearer '+token,'Idempotency-Key':require('node:crypto').randomUUID()},
     data:{karmaType:'PickupLitter',karmaSourceType:'API',karamSourceTitle:title(index),karmaSourceDesc:'Isolated portal ledger'}
    });
    assert.equal(reply.status(),200);
    const body=await reply.json();
    assert.equal(body.isError,false);assert.equal(body.result.avatarId,account.avatar.id);
   };
   stage='Seed 51 owned Karma Ledger records';
   for(let index=1;index<=51;index++)await save(index);

   const activity=offset=>page.waitForResponse(response=>{
    const url=new URL(response.url());
    return url.pathname==='/api/karma/activity'&&url.searchParams.get('limit')==='50'&&url.searchParams.get('offset')===String(offset);
   });
   stage='Open the deep linked Karma Ledger';
   const [first]=await Promise.all([activity(0),page.goto(origin+'/karma-ledger',{waitUntil:'domcontentloaded'})]);
   assert.equal(first.status(),200);
   const ledger=page.locator('#karma-ledger-modal-block'), more=ledger.locator('#karma-ledger-more-btn');
   const rows=ledger.locator('.karma-ledger-event-action');
   await more.waitFor({state:'visible'});
   assert.equal(await rows.count(),50);

   stage='Load the older native Karma page';
   const [older]=await Promise.all([activity(50),more.click()]);
   assert.equal(older.status(),200);
   await more.waitFor({state:'hidden'});
   assert.deepEqual((await rows.allTextContents()).sort(),Array.from({length:51},(_,i)=>title(i+1)).sort());

   stage='Filter the persisted Karma records in the popup';
   const filter=ledger.locator('#karma-ledger-filter');
   await filter.fill(title(51));
   assert.deepEqual(await rows.allTextContents(),[title(51)]);
   await filter.fill('No owned record contains this phrase');
   assert.equal(await ledger.locator('#karma-ledger-list').textContent(),'No events match.');
   await filter.fill('');
   assert.equal(await rows.count(),51);

   stage='Refresh and read a newly persisted Karma record';
   await save(52);
   const [refreshed]=await Promise.all([activity(0),ledger.locator('#karma-ledger-refresh-btn').click()]);
   assert.equal(refreshed.status(),200);
   await ledger.getByText(title(52),{exact:true}).waitFor({state:'visible'});
   assert.equal(await rows.count(),50);

   stage='Close Karma Ledger and return to portal home';
   await ledger.locator('#karma-ledger-modal-close-btn').click();
   await ledger.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   stage='Reopen saved Karma activity and dismiss with Escape';
   const [reopened]=await Promise.all([activity(0),page.goto(origin+'/karma-ledger',{waitUntil:'domcontentloaded'})]);
   assert.equal(reopened.status(),200);
   await ledger.getByText(title(52),{exact:true}).waitFor({state:'visible'});
   await page.keyboard.press('Escape');
   await ledger.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   stage='Open the Karma popup and read native score and statistics';
   const karma=page.locator('#karma-modal-block');
   const nativeGet=endpoint=>page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname===endpoint);
   const nativeResult=async (response,label)=>{
    if(response.status()!==200)stage='Karma '+label+' returned HTTP '+response.status();
    assert.equal(response.status(),200);
    const raw=await response.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);return body.result;
   };
   const [,scoreReply,statsReply]=await Promise.all([activity(0),nativeGet('/api/karma/get-karma-for-avatar/'+account.avatar.id),nativeGet('/api/karma/get-karma-stats/'+account.avatar.id),page.goto(origin+'/karma',{waitUntil:'domcontentloaded'})]);
   const score=await nativeResult(scoreReply,'score'),stats=await nativeResult(statsReply,'statistics');
   assert.ok(Number.isFinite(score)&&Number.isFinite(stats.transactionCount));
   await karma.waitFor({state:'visible'});
   await page.waitForFunction(value=>document.getElementById('karma-score-value')?.textContent===value.toLocaleString(),score);
   const karmaRows=karma.locator('.karma-record-row');
   const moreRecords=karma.locator('#karma-records-more');
   await moreRecords.waitFor({state:'visible'});
   stage='Verify the Stats and Weightings tabs';
   await karma.getByRole('button',{name:'Stats',exact:true}).click();
   await page.waitForFunction(value=>Array.from(document.querySelectorAll('#karma-stats-grid .karma-stat-card')).some(card=>card.querySelector('.karma-stat-card-label')?.textContent==='Total Transactions'&&card.querySelector('.karma-stat-card-value')?.textContent===String(value)),stats.transactionCount);
   const [weightReply]=await Promise.all([nativeGet('/api/karma/weightings'),karma.getByRole('button',{name:'Weightings',exact:true}).click()]);
   const weighting=await nativeResult(weightReply,'weightings');
   const expected=Object.values(weighting).filter(Number.isInteger).map(value=>value>0?'+'+value:String(value)).sort();
   assert.ok(expected.length>0);
   await karma.locator('.karma-weighting-points').last().waitFor();
   assert.deepEqual((await karma.locator('.karma-weighting-points').allTextContents()).sort(),expected);
   stage='Browse the older persisted Akashic Records';
   await karma.getByRole('button',{name:'Akashic Records',exact:true}).click();
   const [olderRecords]=await Promise.all([activity(50),moreRecords.click()]);
   const prior=await nativeResult(olderRecords,'older records');
   const oldest=prior.find(row=>row.sourceTitle===title(1));
   assert.ok(oldest);
   await page.waitForFunction(name=>Array.from(document.querySelectorAll('#karma-records-list .karma-record-action')).some(row=>row.firstChild?.textContent===name),oldest.sourceDescription||oldest.sourceTitle);
   assert.equal(await karmaRows.count(),52);
   stage='Refresh Karma and dismiss it with Escape';
   const [newRecords]=await Promise.all([activity(0),karma.locator('#karma-refresh-btn').click()]);
   assert.ok((await nativeResult(newRecords,'refreshed records')).some(row=>row.sourceTitle===title(52)));
   await moreRecords.waitFor({state:'visible'});
   assert.equal(await karmaRows.count(),50);
   await page.keyboard.press('Escape');
   await karma.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'KarmaLedger',passed:true,stage:'Native Karma Ledger and popup tabs refresh paging and Escape',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: the Karma Ledger displayed 51 persisted records, filtered them, refreshed to show a new persisted record, and closed.');
   return;
  }
  if(api6){
   stage='Open signed-in AI popup and load owned WEB6 models';
   const responseFor=(method,path)=>page.waitForResponse(response=>
    new URL(response.url()).pathname===path&&response.request().method()===method);
   const openAi=['ai-chat-models','ai-chat-consent'].includes(popupGroup)
    ? ()=>page.locator('#dashboard button.dash-qa-btn').filter({has:page.getByText('OASIS AI',{exact:true})}).click({timeout:10000})
    : ()=>page.goto(origin+'/ai',{waitUntil:'domcontentloaded'});
   let models;
   if(['ai-chat-models','ai-chat-consent'].includes(popupGroup)){
    const token=await page.evaluate(async()=>{
     await window.jwtReadyPromise;
     return window.oasisClient?.http.tokenStore.getToken();
    });
    assert.ok(token,'The shipping browser must own an authenticated account');
    stage='Verify the actual WEB6 model endpoint responds to the owned browser account';
    const native=await context.request.get(proxy6Origin+'/v1/models',{headers:{Authorization:'Bearer '+token}});
    assert.equal(native.status(),200);
    stage='Open Chat and wait for the shipping browser model catalogue request';
    const observed=[];
    const observe=request=>{
     const url=new URL(request.url());
     if(url.pathname==='/v1/models'||url.pathname.includes('oasis-web6-sdk.js'))observed.push(url.pathname);
    };
    page.on('request',observe);
    try { [models]=await Promise.all([responseFor('GET','/v1/models'),openAi()]); }
    catch(error) {
     const facts=await page.evaluate(()=>{
      const modal=document.getElementById('ai-modal-block');
      const status=document.getElementById('ai-modal-status')?.textContent||'';
      const kind=/sign in|beam in|avatar id/i.test(status)?'auth':/could not load oasis ai|sdk/i.test(status)?'sdk':/window has changed|session has changed/.test(status)?'scope':'other';
      return [modal?.classList.contains('is-selected')?'visible':'hidden',kind];
     });
     stage='Chat catalogue '+facts.join(' ')+' requests '+observed.map(p=>p.includes('sdk')?'sdk':'models').join(' ');
     throw error;
    } finally {page.off('request',observe);}
   }else{
    [models]=await Promise.all([responseFor('GET','/v1/models'),openAi()]);
   }
   assert.equal(models.status(),200);
   const modal=page.locator('#ai-modal-block');
   if(['ai-chat-models','ai-chat-consent'].includes(popupGroup)){
    const getResult=async reply=>{
     const raw=await reply.json();
     if(typeof raw.isError!=='boolean')return raw;
     assert.equal(raw.isError,false);
     return raw.result;
    };
    const initial=await getResult(models);
    assert.ok(Array.isArray(initial?.models));
    stage='Open the Chat tab and refresh the two native catalogue inputs';
    await modal.locator('.ai-tab[data-tab="braid"]').click();
    await modal.locator('.ai-tab[data-tab="chat"]').click();
    const [catalogue,subscriptions]=await Promise.all([
     responseFor('GET','/v1/models'),responseFor('GET','/api/subscription/subscriptions/me'),
     modal.locator('#ai-models-refresh-btn').click()
    ]);
    assert.equal(catalogue.status(),200);
    assert.equal(subscriptions.status(),200);
    const native=await getResult(catalogue), plans=await getResult(subscriptions);
    assert.ok(plans.some(plan=>plan.planId==='bronze'&&plan.status==='active'));
    const eligible=model=>model.providerName==='OpenServ'&&[0,1,'Free','Bronze','free','bronze'].includes(model.minPlan);
    const names=list=>list.filter(eligible).map(model=>model.name+' ('+(model.minPlanLabel??model.minPlan)+')');
    const expected=names(native.models);
    assert.ok(expected.length>=2);
    assert.deepEqual(expected,names(initial.models));
    const select=modal.locator('#ai-chat-model');
    await page.waitForFunction(expected=>Array.from(document.querySelector('#ai-chat-model').options).some(option=>option.textContent===expected),expected[1]);
    assert.deepEqual(await select.locator('option').allTextContents(),expected);
    await select.selectOption({label:expected[1]});
    assert.equal(await select.locator('option:checked').textContent(),expected[1]);
    if(popupGroup==='ai-chat-consent'){
     stage='Read the actual native consent refusal before trying billing setup';
     await modal.locator('#ai-chat-input').fill('Owned browser consent check');
     const [denied]=await Promise.all([responseFor('POST','/v1/complete'),modal.locator('#ai-chat-send-btn').click()]);
     const problem=await denied.json();
     const category=/PERSONAL_OVERAGE_CONSENT|overage terms/i.test(JSON.stringify(problem))?'consent':/provider|openserv|configuration/i.test(JSON.stringify(problem))?'provider':/unauthorized|auth/i.test(JSON.stringify(problem))?'authorization':'unknown';
     stage='Native WEB6 completion returned '+denied.status()+' '+category;
     assert.ok([400,402,409].includes(denied.status()));
     assert.match(JSON.stringify(problem),/PERSONAL_OVERAGE_CONSENT|overage terms/i);
     const button=modal.getByRole('button',{name:'Open billing settings',exact:true});
     await button.waitFor({state:'visible'});
     stage='Open the live native subscriber billing settings from the AI notice';
     const [usage]=await Promise.all([responseFor('GET','/api/subscription/usage'),button.click()]);
     assert.equal(usage.status(),200);
     const settings=page.locator('#settings-modal-block.is-selected');
     await settings.locator('#sub-tab-usage').waitFor({state:'visible'});
     await settings.getByRole('button',{name:'Close',exact:true}).click();
     await settings.waitFor({state:'hidden'});
     assert.deepEqual(errors,[]);
     console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'ChatConsentLink',passed:true,stage:'Native WEB6 consent notice opened authenticated billing settings',closePassed:true}]));
     console.log('PORTAL_STARTUP_BROWSER_PROOF: the native consent gate denied inference and the billing settings link opened real subscriber Usage.');
     return;
    }
    stage='Open the shipping Image Generation tab and switch the actual provider and size controls';
    const chat=modal.locator('.ai-tab[data-tab="chat"]');
    const chatDraft=modal.locator('#ai-chat-input');
    await chatDraft.fill('Owned browser chat draft');
    const images=modal.locator('.ai-tab[data-tab="images"]');
    const imageDraft=modal.locator('#ai-img-prompt');
    const imageModel=modal.locator('#ai-img-model'),imageSize=modal.locator('#ai-img-size');
    const formats=()=>imageSize.locator('option').evaluateAll(options=>options.map(option=>option.value));
    await images.click();
    await imageModel.waitFor({state:'visible'});
    await imageModel.selectOption('auto');
    assert.deepEqual(await formats(),['1024x1024']);
    await imageModel.selectOption('gpt-image-1.5');
    assert.deepEqual(await formats(),['1024x1024','1536x1024','1024x1536']);
    await imageSize.selectOption('1024x1536');
    await imageDraft.fill('An owned browser image draft');
    await chat.click();
    assert.equal(await chatDraft.inputValue(),'Owned browser chat draft');
    await images.click();
    assert.equal(await imageDraft.inputValue(),'An owned browser image draft');
    assert.equal(await imageModel.inputValue(),'gpt-image-1.5');
    assert.equal(await imageSize.inputValue(),'1024x1536');
    stage='Dismiss the native AI popup by pressing Escape from the draft field';
    await imageDraft.focus();
    await imageDraft.press('Escape');
    await modal.waitFor({state:'hidden'});
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'ChatModelCatalogue',passed:true,stage:'The exact AI popup closed with Escape after the native catalogue loaded',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: the WEB6 Chat picker matched the real catalogue and current subscriber tier.');
    return;
   }
   if(['ai-orchestrator','ai-grouped-orchestrator'].includes(popupGroup)){
    stage='Check the real WEB6 sentiment GraphQL target directly';
    const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
    assert.ok(token);
    const query='query($input: String!) { analyseSentiment(text: $input) }';
    const directOperation=require('node:crypto').randomUUID();
    const direct=await context.request.post(proxy6Origin+'/graphql',{
     headers:{Authorization:'Bearer '+token,'Idempotency-Key':directOperation,'X-COSMIC-Operation-Id':directOperation},
     data:{query,variables:{input:adapterInput}}
    });
    const directBody=await direct.json().catch(()=>null);
    const gqlError=directBody?.errors?.[0];
    const errorCode=gqlError?.extensions?.code||directBody?.errorCode||directBody?.code||directBody?.ErrorCode||directBody?.Code;
    const text=String(gqlError?.message||directBody?.title||directBody?.message||directBody?.Message||'');
    const routingMessage=[
     [/does not exist|not defined|unknown field/i,'UNKNOWN_FIELD'],
     [/syntax|unexpected|parse/i,'GRAPHQL_PARSE'],
     [/content.type|request body/i,'REQUEST_BODY'],
     [/authoriz|authenticat|access denied/i,'GRAPHQL_AUTH'],
     [/schema|unable to infer/i,'GRAPHQL_SCHEMA'],
     [/variables|variable|argument/i,'GRAPHQL_ARGUMENT'],
     [/operation/i,'GRAPHQL_OPERATION']
    ].find(([pattern])=>pattern.test(text))?.[1]||'UNCLASSIFIED';
    httpFacts.push({path:'/graphql',status:direct.status(),isError:!!gqlError,
     resultShape:directBody===null?'non-json':gqlError?'graphql-errors':'json',
     routingMessage,...(typeof errorCode==='string'&&/^[A-Z0-9_]{1,60}$/.test(errorCode)?{errorCode}:{})});
    assert.equal(direct.status(),200);
    assert.equal(directBody.data?.analyseSentiment,'Positive');

    stage='Provision an owned Orchestrator adapter for the real WEB6 sentiment API';
    const operationId=require('node:crypto').randomUUID();
    const headers={Authorization:'Bearer '+token,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId};
    const provision=await context.request.post(proxyOrigin+'/api/data/save-holon',{headers,data:{
     holon:{id:adapterId,name:adapterName,holonType:'OrchestratorAdapter',parentHolonId:account.avatar.id,
      metaData:{Protocol:'GraphQL',EndpointUrl:'http://127.0.0.1:8081/graphql',AuthToken:token,
       ExtraConfig:JSON.stringify({query})}},
     saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[adapterId]:null}
    }});
    assert.equal(provision.status(),200);
    const provisioned=(await provision.json()).result;
    assert.equal(provisioned.isError,false);assert.equal(provisioned.result.id,adapterId);

    stage='List and refresh the owned Orchestrator adapter in OPORTAL';
    const listPath='/v1/orchestrators', select=modal.locator('#ai-orch-adapter');
    const [list]=await Promise.all([responseFor('GET',listPath),modal.locator('.ai-tab[data-tab="orchestrator"]').click()]);
    assert.equal(list.status(),200);
    const listBody=await list.json();
    assert.equal(listBody.isError,false);
    assert.deepEqual(listBody.result,[{id:adapterId,name:adapterName,protocol:'GraphQL'}]);
    await select.locator('option[value="'+adapterId+'"]').waitFor({state:'attached'});
    const [refresh]=await Promise.all([responseFor('GET',listPath),modal.locator('#ai-orch-refresh-btn').click()]);
    assert.equal(refresh.status(),200);
    assert.deepEqual((await refresh.json()).result,listBody.result);
    await select.selectOption(adapterId);
    await modal.locator('#ai-orch-input').fill(adapterInput);
    await modal.locator('#ai-orch-parameters').fill('{}');

    stage='Invoke the owned adapter against the real WEB6 GraphQL service';
    const [invoked]=await Promise.all([responseFor('POST',listPath+'/invoke'),modal.locator('#ai-orch-invoke-btn').click()]);
    httpFacts.push({path:listPath+'/invoke',status:invoked.status()});
    assert.equal(invoked.status(),200);
    const invokedBody=await invoked.json();
    assert.equal(invokedBody.isError,false);
    assert.equal(invokedBody.result.adapterName,adapterName);
    const actual=JSON.parse(invokedBody.result.output);
    assert.equal(actual.data.analyseSentiment,'Positive');
    await modal.locator('#ai-orch-result').waitFor({state:'visible'});
    assert.equal(await modal.locator('#ai-orch-result').textContent(),invokedBody.result.output);

    stage='Close the AI Orchestrator popup';
    await modal.locator('#ai-modal-close-btn').click();
    await modal.waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');
    for(const [entry,openEntry] of [
     ['Dashboard',()=>page.locator('#dashboard button.dash-qa-btn').filter({has:page.getByText('OASIS AI',{exact:true})}).click()],
     ['World menu',()=>openSidebarLink(['World'],'OASIS AI',popupGroup==='ai-grouped-orchestrator')]
    ]){
     if(entry==='World menu')await page.reload({waitUntil:'domcontentloaded'});
     await modal.waitFor({state:'attached'});
     stage=entry+' OASIS AI opens the native model catalogue';
     const [catalogue,subscription]=await Promise.all([
      responseFor('GET','/v1/models'),
      responseFor('GET','/api/subscription/subscriptions/me'),
      (async()=>{await openEntry();await modal.waitFor({state:'visible',timeout:10000});})()
     ]);
     assert.equal(catalogue.status(),200);
     assert.equal(subscription.status(),200);
     const rawModels=await catalogue.json();
     const modelList=rawModels.models||rawModels.result?.models;
     assert.ok(Array.isArray(modelList));
     const optionLabels=modelList.map(model=>model.name+' ('+(model.minPlanLabel??model.minPlan)+')');
     await page.waitForFunction(labels=>{
      const options=[...document.querySelectorAll('#ai-chat-model option')].map(option=>option.textContent);
      return options.length===1&&options[0]==='No OpenServ chat models for this plan'||
       options.length>0&&options.every(option=>labels.includes(option));
     },optionLabels);
     await modal.locator('#ai-modal-close-btn').click();
     await modal.waitFor({state:'hidden'});
     await page.waitForURL(origin+'/portal.html');
    }
    assert.equal(adapterInvocations,1);
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Browser refreshed the owned adapter list and invoked the real WEB6 GraphQL sentiment API.');
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'Orchestrator',passed:true,stage:'Browser owned adapter refresh and real WEB6 invocation',closePassed:true}]));
    return;
   }
   if(['ai-reasoning','ai-reasoning-dispatch'].includes(popupGroup)){
    const modalAgent=modal.locator('#ai-rn-agent-sel');
    const agentPath='/v1/reasoning-network/agents';
    const [opened]=await Promise.all([responseFor('GET',agentPath),modal.locator('[data-tab="reasoning"]').click()]);
    stage='Open the native WEB6 registered reasoning agents';
    assert.equal(opened.status(),200);
    const initial=await opened.json();
    assert.equal(initial.isError,false);
    assert.ok(Array.isArray(initial.result));
    const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
    const nativeModels=await models.json(),catalogue=nativeModels.models||nativeModels.result?.models;
    const actualDispatch=popupGroup==='ai-reasoning-dispatch';
    const model=actualDispatch?catalogue.find(item=>item.id==='llama3.2'):catalogue.find(item=>typeof item.id==='string'&&item.id);
    assert.ok(model);
    const name='Owned portal reasoning agent '+process.env.GITHUB_RUN_ID;
    const agent={agentName:name,provider:actualDispatch?'Ollama':'OpenServ',model:model.id};
    const send=adminKey=>context.request.post(proxy6Origin+agentPath,{
     headers:{Authorization:'Bearer '+token,...(adminKey?{'X-Web6-Admin-Key':adminKey}:{})},data:agent
    });
    stage='Register a real owned WEB6 agent with the job-only administrator credential';
    assert.equal((await send()).status(),403);
    const nativeAdmin=process.env.OASIS_STARTUP_WEB6_FIXTURE_ADMIN_KEY;
    assert.ok(nativeAdmin);
    const inserted=await send(nativeAdmin);
    assert.equal(inserted.status(),200);
    const saved=await inserted.json();
    assert.equal(saved.isError,false);
    assert.match(saved.result.id,/^[0-9a-f-]{36}$/i);
    assert.equal(saved.result.agentName,name);
    stage='Refresh the native reasoning agent list and select the exact saved agent';
    const [refresh]=await Promise.all([responseFor('GET',agentPath),modal.locator('#ai-rn-refresh-btn').click()]);
    assert.equal(refresh.status(),200);
    const reply=await refresh.json();
    assert.equal(reply.isError,false);
    assert.ok(reply.result.some(row=>row.id===saved.result.id&&row.agentName===name&&row.model===model.id));
    await modal.locator('#ai-rn-agents').getByText(name+' · '+model.id,{exact:true}).waitFor({state:'visible'});
    await modalAgent.selectOption(saved.result.id);
    assert.equal(await modalAgent.inputValue(),saved.result.id);
    if(actualDispatch){
     stage='Dispatch the portal task to the owned isolated Ollama model';
     const problem='In one short sentence, give a practical step to organise books on a shelf.';
     const taskType='oportal-ci-books';
     await modal.locator('#ai-rn-task').fill(problem);
     await modal.locator('#ai-rn-task-type').fill(taskType);
     const [dispatch]=await Promise.all([responseFor('POST','/v1/reasoning-network/dispatch'),modal.locator('#ai-rn-dispatch-btn').click()]);
     const body=await dispatch.json();
     const serviceCode=[body.code,body.errorCode,body.result?.errorCode].find(value=>typeof value==='string'&&/^[A-Z0-9_]{1,80}$/.test(value));
     httpFacts.push({path:'/v1/reasoning-network/dispatch',status:dispatch.status(),errorCode:serviceCode});
     assert.equal(dispatch.status(),200);
     assert.equal(body.isError,false);
     const sent=dispatch.request().postDataJSON();
     assert.equal(sent.problem,problem);
     assert.equal(sent.taskType,taskType);
     assert.deepEqual(sent.eligibleAgentIds,[saved.result.id]);
     const plans=body.result?.agentPlans;
     assert.equal(plans?.length,1);
     const plan=plans[0];
     assert.equal(plan.agentId,saved.result.id);
     assert.equal(plan.provider,'Ollama');
     assert.ok(plan.tokensUsed>0);
     assert.ok(typeof plan.plan==='string'&&plan.plan.trim().length>0);
     const display=modal.locator('#ai-rn-result');
     await display.waitFor({state:'visible'});
     assert.deepEqual(JSON.parse(await display.textContent()),body.result);
     stage='Independently read the completed task from native reasoning agent statistics';
     const persisted=await context.request.get(proxy6Origin+agentPath,{headers:{Authorization:'Bearer '+token,'Cache-Control':'no-cache'}});
     assert.equal(persisted.status(),200);
     const persistedBody=await persisted.json();
     assert.equal(persistedBody.isError,false);
     const scored=persistedBody.result.find(row=>row.id===saved.result.id);
     assert.equal(scored?.tasksCompleted,(saved.result.tasksCompleted||0)+1);
    }
    await modal.locator('#ai-modal-close-btn').click();
    await modal.waitFor({state:'hidden'});
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'ReasoningNetwork',passed:true,stage:actualDispatch?'Native WEB6 dispatch returned the selected agent Ollama plan':'Native WEB6 reasoning agent persisted refreshed and selected',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Reasoning Network displayed and selected the exact native saved agent.');
    return;
   }
   if(popupGroup==='ai-memory'){
    stage='Load and refresh the stored Earth memory holon';
    memoryOwner=account.avatar.id;
    const earthPath=memoryPrefix+'/earth';
    const [first]=await Promise.all([responseFor('GET',earthPath),modal.locator('.ai-tab[data-tab="memory"]').click()]);
    assert.equal(first.status(),200);
    const earth=await first.json();
    assert.equal(earth.isError,false);
    memoryEarth=earth.result.id;
    assert.match(memoryEarth,/^[0-9a-f-]{36}$/i);
    const earthText=modal.locator('#ai-memory-earth');
    await page.waitForFunction(id=>document.querySelector('#ai-memory-earth').textContent.includes(id),memoryEarth);
    assert.ok((await earthText.textContent()).includes(earth.result.name));
    const [refresh]=await Promise.all([responseFor('GET',earthPath),modal.locator('#ai-memory-refresh-btn').click()]);
    assert.equal(refresh.status(),200);
    assert.equal((await refresh.json()).result.id,memoryEarth);
    await page.waitForFunction(()=>!document.querySelector('#ai-memory-refresh-btn').disabled);

    stage='Record an insight in the owned personal holon';
    const field=modal.locator('#ai-memory-input');
    await modal.locator('#ai-memory-type').selectOption(memoryItem.fieldName);
    await field.fill(memoryValue);
    const [saved]=await Promise.all([
     page.waitForResponse(response=>Boolean(memoryHolon)&&new URL(response.url()).pathname===memoryPrefix+'/holons/'+memoryHolon+'/memory'&&response.request().method()==='POST'),
     modal.locator('#ai-memory-record-btn').click()
    ]);
    assert.equal(saved.status(),200);
    const savedBody=await saved.json();
    assert.equal(savedBody.isError,false);assert.equal(savedBody.result,true);
    await page.waitForFunction(id=>document.querySelector('#ai-memory-target').textContent.includes(id),memoryHolon);
    assert.equal(await field.inputValue(),'');

    stage='Read the persisted insight from the real WEB6 API';
    const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
    assert.ok(token);
    const readback=await context.request.get(proxy6Origin+memoryPrefix+'/holons/'+memoryHolon+'/memory/search',{
     headers:{Authorization:'Bearer '+token},params:{q:memoryValue,topK:5}
    });
    assert.equal(readback.status(),200);
    const memoryReply=await readback.json();
    assert.equal(memoryReply.isError,false);
    assert.ok(memoryReply.result.some(result=>result.item.fieldName===memoryItem.fieldName&&
     result.item.value===memoryItem.value&&result.item.tags.includes('oportal')));

    stage='Close the AI memory popup';
    await modal.locator('#ai-modal-close-btn').click();
    await modal.waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');
    stage='Check memory operations and browser errors';
    assert.equal(memoryCreates,1);assert.equal(memoryRecords,1);
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Browser refreshed Earth, recorded an insight, and verified the stored insight through WEB6.');
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'HolonicMemory',passed:true,stage:'Earth refresh and personal insight persisted readback',closePassed:true}]));
    return;
   }
   await modal.locator('.ai-tab[data-tab="braid"]').click();
   const diagram=modal.locator('#ai-braid-graph'), author=modal.locator('#ai-braid-model');
   const status=modal.locator('#ai-braid-status');
   await modal.locator('#ai-braid-task-type').fill(braidTask);
   await diagram.fill(braidRecord.mermaidDiagram);
   await author.fill(braidRecord.generatedByModel);

   stage='Save graph through owned WEB6';
   const [saved]=await Promise.all([responseFor('POST',braidPath),modal.locator('#ai-braid-save-btn').click()]);
   assert.equal(saved.status(),200);
   const savedReply=await saved.json(), graph=savedReply.result;
   assert.equal(savedReply.isError,false);
   assert.match(graph.id,/^[0-9a-f-]{36}$/i);
   assert.ok(Number.isInteger(graph.version)&&graph.version>0);
   for(const [field,value] of Object.entries(braidRecord))assert.equal(graph[field],value);
   await page.waitForFunction(id=>document.querySelector('#ai-braid-status').textContent.includes('Saved graph '+id),graph.id);
   await status.waitFor({state:'visible'});

   stage='Read the persisted graph through owned WEB6';
   await diagram.fill('');
   await author.fill('');
   const [loaded]=await Promise.all([responseFor('GET',braidPath),modal.locator('#ai-braid-load-btn').click()]);
   assert.equal(loaded.status(),200);
   const loadedReply=await loaded.json(), persisted=loadedReply.result;
   assert.equal(loadedReply.isError,false);
   for(const field of ['id','version','mermaidDiagram','generatedByModel'])assert.equal(persisted[field],graph[field]);
   await page.waitForFunction(id=>document.querySelector('#ai-braid-status').textContent.includes('Loaded graph '+id),graph.id);
   await status.waitFor({state:'visible'});
   assert.equal(await diagram.inputValue(),braidRecord.mermaidDiagram);
   assert.equal(await author.inputValue(),braidRecord.generatedByModel);

   stage='Close the AI popup';
   await modal.locator('#ai-modal-close-btn').click();
   await modal.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   stage='Check graph operations and browser errors';
   assert.equal(braidWrites,1);assert.equal(braidReads,1);
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Browser saved the graph, loaded the same stored graph through WEB6, and returned to the portal.');
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'HolonicBraid',passed:true,stage:'Browser graph save and persisted readback',closePassed:true}]));
   return;
  }
  if(popupGroup==='startup-timing'){
   const dashboardReady=performance.now(), auth=await authentication;
   assert.equal(auth.status,200);
   const assets=await page.evaluate(()=>performance.getEntriesByType('resource').filter(entry=>
    entry.initiatorType==='script'&&new URL(entry.name).origin===location.origin).length);
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_TIMINGS:'+JSON.stringify({
    documentReadyMs:Math.round(domReady-navigationStart),
    submitToAuthResponseMs:Math.round(auth.at-submitted),
    authResponseToDashboardMs:Math.round(dashboardReady-auth.at),
    sameOriginScriptRequests:assets
   }));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: bounded isolated startup phase timing recorded.');
   return;
  }
  if(popupGroup==='subscription-mcp'){
   stage='Developer Portal opens the MCP tab for the current native WEB4 session';
   await visitSignedInRoute('/developer');
   const developer=page.locator('#dev-portal-modal-block');
   await developer.getByRole('link',{name:'MCP License Key',exact:false}).click();
   await developer.waitFor({state:'hidden'});
   const settings=page.locator('#settings-modal-block.is-selected');
   const modal=settings.locator('#settings-tab-subscription #subscription-content');
   const copy=modal.locator('#sub-mcp-copy-btn');
   await page.waitForFunction(()=>!document.getElementById('sub-mcp-copy-btn')?.disabled&&
     Boolean(document.getElementById('sub-mcp-config-pre')?.textContent));
   const configurationMatches=await page.evaluate(()=>{
    const token=window.oasisClient.http.tokenStore.getToken();
    const config=JSON.parse(document.getElementById('sub-mcp-config-pre').textContent).mcpServers.oasis;
    return Boolean(token)&&config.command==='oasis-mcp'&&
     document.getElementById('sub-mcp-key-value').textContent===token&&
     config.env.OASIS_BEARER_TOKEN===token&&config.env.WEB4_API_BASE_URL===window.apiUrl&&
     config.env.OASIS_MCP_URL===new URL('/mcp',window.web6ApiUrl).href;
   });
   assert.equal(configurationMatches,true,'MCP configuration matches the active session without emitting its values');
   try {
    await copy.click();
    await modal.getByRole('button',{name:'Copied!',exact:true}).waitFor({state:'visible'});
    assert.equal(await page.evaluate(async()=>await navigator.clipboard.readText()===
      window.oasisClient.http.tokenStore.getToken()),true,'Clipboard contains the session token without emitting it');
   } finally {
    await page.evaluate(()=>navigator.clipboard.writeText(''));
   }
   stage='Open both public MCP help links from the authenticated Subscription tab';
   for(const [name,expected,title] of [
    ['MCP Server overview','https://www.oasisweb4.com/products/mcp',/MCP/i],
    ['MCP tool reference','https://github.com/NextGenSoftwareUK/OASIS/blob/master/Docs/Devs/API%20Documentation/WEB6/WEB6_MCP_Tool_Reference.md',/WEB6_MCP_Tool_Reference/i]
   ]){
    const link=modal.getByRole('link',{name,exact:true});
    assert.equal(await link.getAttribute('href'),expected);
    const [destination]=await Promise.all([page.waitForEvent('popup'),link.click()]);
    try {
     await destination.waitForLoadState('domcontentloaded',{timeout:23000});
     const url=new URL(destination.url());
     if(name==='MCP Server overview')assert.ok(['www.oasisweb4.com','oasisweb4.com'].includes(url.hostname)&&url.pathname.startsWith('/products/mcp'));
     else assert.equal(destination.url(),expected);
     await destination.waitForFunction(source=>new RegExp(source,'i').test(document.title),title.source,{timeout:13000});
     assert.equal(await destination.evaluate(()=>window.opener===null),true);
    }finally{await destination.close();}
   }
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'SubscriberMcpLinks',passed:true,stage:'Both Subscriber MCP help links opened their public pages',closePassed:true}]));
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: MCP config and clipboard matched the active isolated avatar session.');
   return;
  }
  if(popupGroup==='subscription-orders'){
   stage='Read the stored invoice from Orders';
   await page.locator('#dash-card-plan').click();
   const settings=page.locator('#settings-modal-block.is-selected');
   const modal=settings.locator('#settings-tab-subscription #subscription-content');
   const path='/api/subscription/orders/me';
   const [orders]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===path&&r.request().method()==='GET'),
    modal.getByRole('button',{name:'Orders',exact:true}).click()]);
   assert.equal(orders.status(),200);
   const body=await orders.json();
   assert.equal(body.isError,false);
   assert.deepEqual(body.result.map(o=>[o.id,o.currency,o.amount,o.status]),[[ownedInvoiceId,'GBP',9,'paid']]);
   await modal.getByText(invoiceDescription,{exact:true}).waitFor({state:'visible'});
   await modal.getByText(/GBP 9 paid/).waitFor({state:'visible'});
   stage='Orders exclude a foreign invoice';
   const other=await context.request.get(proxyOrigin+path,{headers:{Authorization:'Bearer '+foreignOrdersToken}});
   assert.equal(other.status(),200);
   assert.deepEqual((await other.json()).result,[]);
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Orders rendered the owned invoice and a separate avatar received an empty list.');
   return;
  }
  if(['checkout-journal','checkout-unavailable'].includes(popupGroup)){
   stage='Review unfinished checkout from My Subscription';
   await page.locator('#dash-card-plan').click();
   const settings=page.locator('#settings-modal-block.is-selected');
   const modal=settings.locator('#settings-tab-subscription #subscription-content');
   await modal.getByRole('button',{name:'My Subscription',exact:true}).click();
   const pendingPath='/api/subscription/checkout/pending';
   const [pending]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===pendingPath&&r.request().method()==='GET'),
    modal.locator('#sub-checkout-review').click()]);
   assert.equal(pending.status(),200);
   const body=await pending.json();
   assert.equal(body.isError,false);
   assert.deepEqual(body.result.map(a=>[a.operationId,a.planId,a.hasProviderSession]),[[checkoutOperation,'bronze',false]]);
   await modal.getByRole('button',{name:'Check original checkout',exact:true}).waitFor({state:'visible'});
   assert.equal(await modal.locator('[data-resume-checkout]').count(),0);
   if(popupGroup==='checkout-unavailable'){
    stage='Original checkout retained when Stripe is unavailable';
    const reconcilePath='/api/subscription/checkout/operations/'+checkoutOperation+'/reconcile';
    const [unavailable]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===reconcilePath&&r.request().method()==='POST'),
     modal.getByRole('button',{name:'Check original checkout',exact:true}).click()]);
    assert.equal(unavailable.status(),503);
    const result=await unavailable.json();
    assert.equal(result.code,'CHECKOUT_PROVIDER_UNAVAILABLE');
    await modal.getByText(/Checkout verification is temporarily unavailable.*No replacement payment was started/).waitFor({state:'visible'});
    assert.equal(await modal.locator('[data-resume-checkout], [data-cancel-checkout]').count(),0);
    const stillPending=await context.request.get(proxyOrigin+pendingPath,{headers:{Authorization:'Bearer '+ownedToken}});
    assert.equal(stillPending.status(),200);
    assert.deepEqual((await stillPending.json()).result.map(a=>a.operationId),[checkoutOperation]);
    const headers={Authorization:'Bearer '+ownedToken};
    const statusPath='/api/subscription/checkout/session/cs_test_isolated_'+checkoutOperation;
    const status=await context.request.get(proxyOrigin+statusPath,{headers});
    assert.equal(status.status(),503);
    assert.equal((await status.json()).code,'CHECKOUT_PROVIDER_UNAVAILABLE');
    const cancelPath='/api/subscription/checkout/operations/'+checkoutOperation+'/cancel';
    const cancel=await context.request.post(proxyOrigin+cancelPath,{headers});
    assert.equal(cancel.status(),409,'Unacknowledged checkout must be reconciled before cancellation');
    await settings.getByRole('button',{name:'Close',exact:true}).click();
    await settings.waitFor({state:'hidden'});
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Stripe configuration is unavailable and the native original attempt remains pending.');
    return;
   }
   stage='Foreign checkout is absent';
   const headers={Authorization:'Bearer '+checkoutForeignToken};
   const other=await context.request.get(proxyOrigin+pendingPath,{headers});
   assert.equal(other.status(),200);assert.deepEqual((await other.json()).result,[]);
   const reconcile=body.result[0].reconcileUrl;
   assert.equal(reconcile.toLowerCase(),'/api/subscription/checkout/operations/'+checkoutOperation+'/reconcile');
   assert.equal((await context.request.post(proxyOrigin+reconcile,{headers})).status(),404);
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: unfinished checkout displayed and foreign journal access refused before Stripe.');
   return;
  }
  if(['app-owner-startup','app-owner-policy'].includes(popupGroup)){
   stage='Normal OPORTAL app-owner subscription panel';
   const prefix='/api/subscription/app-owner/';
   const ownerRead=path=>page.waitForResponse(r=>new URL(r.url()).pathname===prefix+path&&r.request().method()==='GET');
   await page.locator('#dash-card-plan').click();
   const settings=page.locator('#settings-modal-block.is-selected');
   const modal=settings.locator('#settings-tab-subscription #subscription-content');
   const [list]=await Promise.all([ownerRead('apps'),modal.locator('#sub-tab-button-usage').click()]);
   assert.equal(list.status(),200);
   const apps=(await list.json()).result;
   assert.deepEqual(apps.map(app=>app.appId),[billingAppId]);
   await modal.getByText(billingAppName,{exact:false}).waitFor({state:'visible'});
   const replies=await Promise.all([
    ...['usage','settings','payg'].map(suffix=>ownerRead(billingAppId+'/'+suffix)),
    modal.locator('.uo-open[data-app="'+billingAppId+'"]').click()]);
   for(const reply of replies.slice(0,3))assert.equal(reply.status(),200);
   const detail=modal.locator('.uo-detail[data-detail="'+billingAppId+'"]');
   await detail.getByRole('heading',{name:'Pay-as-you-go for this app'}).waitFor({state:'visible'});
   if(popupGroup==='app-owner-policy'){
    stage='Loaded node history policy';
    const policy=(await replies[1].json()).result.nodeDefaults;
    assert.equal(policy.sealedHistoryAvailable,false);
    assert.equal(policy.versionPurgeAvailable,false);
    assert.equal(policy.versionPurgeAfterDays,47);
    await detail.getByText('Effective: 47 days (global default).',{exact:true}).waitFor({state:'visible'});
    await settings.getByRole('button',{name:'Close',exact:true}).click();
    await settings.waitFor({state:'hidden'});
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_BROWSER_PROOF: owner sees the loaded 47-day policy and history availability.');
    return;
   }
   stage='Save the six individually edited native app settings';
   const settingsPath=prefix+billingAppId+'/settings';
   const save=detail.getByRole('button',{name:'Save app settings'});
   await detail.locator('#ao-view').selectOption('off');
   await detail.locator('#ao-warn').selectOption('off');
   await detail.locator('#ao-log').selectOption('on');
   await detail.locator('#ao-seal').check();
   await detail.locator('#ao-purge').selectOption('off');
   await detail.locator('#ao-purge-days').fill('37');
   const [saveReply]=await Promise.all([
    page.waitForResponse(r=>new URL(r.url()).pathname===settingsPath&&r.request().method()==='POST'),save.click()]);
   assert.equal(saveReply.status(),200);
   await detail.getByText('Saved.',{exact:true}).waitFor({state:'visible'});
   assert.equal(ownerSettingsWrites,1);
   const ownerHeaders={Authorization:'Bearer '+ownedToken};
   const readSettings=async()=>{
    const response=await context.request.get(proxyOrigin+settingsPath,{headers:ownerHeaders});
    assert.equal(response.status(),200);
    const body=await response.json();assert.equal(body.isError,false);
    return body.result.overrides;
   };
   const expected={ownerViewEnabled:false,warningsEnabled:false,accessLogEnabled:true,sealedHistoryEnabled:true,versionPurgeEnabled:false,versionPurgeDays:37};
   const saved=await readSettings();
   for(const field of Object.keys(expected))assert.equal(saved[field],expected[field]);
   const hiddenUsage=await context.request.get(proxyOrigin+prefix+billingAppId+'/usage',{headers:ownerHeaders});
   assert.equal(hiddenUsage.status(),409);
   stage='Ordinary non-owner isolation';
   const headers={Authorization:'Bearer '+billingForeignToken};
   const foreignApps=await context.request.get(proxyOrigin+prefix+'apps',{headers});
   assert.equal(foreignApps.status(),200);assert.deepEqual((await foreignApps.json()).result,[]);
   const refused=await context.request.get(proxyOrigin+prefix+billingAppId+'/payg',{headers});
   assert.equal(refused.status(),403);
   const refusedWrite=await context.request.post(proxyOrigin+settingsPath,{headers,data:{warningsEnabled:true}});
   assert.equal(refusedWrite.status(),403);
   const persisted=await readSettings();
   for(const field of Object.keys(expected))assert.equal(persisted[field],expected[field]);
   await settings.getByRole('button',{name:'Close',exact:true}).click();
   await settings.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_BROWSER_PROOF: normal subscription Startup delivered app-owner usage, settings and billing with non-owner isolation and close.');
   return;
  }
  if(popupGroup==='data-children'){
   stage='Create an owned parent and child in Mongo';
   const randomUUID=require('node:crypto').randomUUID;
   dataParentId=randomUUID();dataChildId=randomUUID();
   for(const [id,parentHolonId,name] of [[dataParentId,account.avatar.id,'Owned parent holon'],[dataChildId,dataParentId,'Owned linked child']]){
    const operationId=randomUUID();
    const response=await context.request.post(proxyOrigin+'/api/data/save-holon',{
     headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
     data:{holon:{id,name,parentHolonId,holonType:'Holon',...(id===dataChildId?{metaData:{oasisFileType:'file',fileName:'owned-child.png',contentType:'image/png',data:dataChildImage}}:{})},
      providerType:'MongoDBOASIS',saveChildren:false,recursive:false,
      operationId,expectedRevisions:{[id]:null}}
    });
    assert.equal(response.status(),200);
    const body=(await response.json()).result;
    assert.equal(body.isSaved,true);assert.equal(body.result.id,id);
   }
  }
  if(popupGroup==='data-export'){
   stage='Data export actual record provision';
   dataExportRecordId=require('node:crypto').randomUUID();const operationId=require('node:crypto').randomUUID();
   const response=await context.request.post(proxyOrigin+'/api/data/save-holon',{
    headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
    data:{holon:{id:dataExportRecordId,name:'Owned JSON download',description:'Loaded record café 記録',holonType:'Holon',
     parentHolonId:account.avatar.id,metaData:{CaseSensitiveKey:'Value café 記録',category:'download-proof'}},
     saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[dataExportRecordId]:null}}});
   const body=await response.json();assert.equal(response.status(),200);assert.equal(body.result.isError,false);
   assert.equal(body.result.isSaved,true);assert.equal(body.result.result.id,dataExportRecordId);
  }
  if(['data-search','data-search-fields'].includes(popupGroup)){
   stage='Data search owned real records';
   for(const [writer,token,category] of [[account,ownedToken,'nature'],[account,ownedToken,'city'],[recipient,recipientToken,'nature']]){
    const id=require('node:crypto').randomUUID(),operationId=require('node:crypto').randomUUID();
    const descriptionMatch=popupGroup==='data-search-fields'&&category==='city';
    const name=descriptionMatch?'Owned description match':dataName;
    const description=descriptionMatch?dataName:'Owned Data search fixture';
    const response=await context.request.post(proxyOrigin+'/api/data/save-holon',{
     headers:{Authorization:'Bearer '+token,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
     data:{holon:{id,name,description,parentHolonId:writer.avatar.id,metaData:{category}},
      saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[id]:null}}});
    const raw=await response.json(),saved=raw.result;
    assert.equal(response.status(),200);assert.equal(saved.isError,false);assert.equal(saved.isSaved,true);
    assert.equal(saved.result.id,id);assert.equal(saved.result.createdByAvatarId,writer.avatar.id);
    if(writer===account)dataSearchRecords.push({id,category});else dataSearchForeignId=id;
   }
   assert.equal(dataSearchRecords.length,2);assert.ok(dataSearchForeignId);
  }
  if(popupGroup==='provider-migration'){
   stage='Migration actual source graph create';
   migrationRootId=require('node:crypto').randomUUID();migrationChildId=require('node:crypto').randomUUID();const operation=require('node:crypto').randomUUID();
   const created=await context.request.post(proxyOrigin+'/api/data/save-holon',{headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operation},data:{holon:{id:migrationRootId,name:'Owned migration root',children:[{id:migrationChildId,parentHolonId:migrationRootId,name:'Owned migration child'}]},saveChildren:true,recursive:true,providerType:'MongoDBOASIS',operationId:operation,expectedRevisions:{[migrationRootId]:null,[migrationChildId]:null}}});
   const wrapped=await created.json(),saved=wrapped.result;
   httpFacts.push({path:'/api/data/save-holon',status:created.status(),isError:saved?.isError===true,...(typeof saved?.errorCode==='string'&&/^[A-Z0-9_]{1,80}$/.test(saved.errorCode)?{errorCode:saved.errorCode}:{})});
   assert.equal(created.status(),200);assert.equal(saved.isError,false);assert.equal(saved.isSaved,true);assert.equal(saved.result.id,migrationRootId);assert.ok(saved.result.children.some(row=>row.id===migrationChildId));
  }
  if(['activity-populated','provider-activity-pages'].includes(popupGroup)){
   const paginate=popupGroup==='provider-activity-pages';
   ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const headers=()=>({Authorization:'Bearer '+ownedToken,'Idempotency-Key':require('node:crypto').randomUUID(),'Content-Type':'application/json'});
   stage='Activity real owned karma writes';
   for(const record of [{direction:'add',type:'PickupLitter',title:'Owned litter cleanup'},{direction:'add',type:'HelpOtherPerson',title:'Owned community help'},{direction:'remove',type:'BeingSelfish',title:'Owned negative activity'},...(paginate?Array.from({length:9},(_,i)=>({direction:'add',type:'HelpOtherPerson',title:'Owned page activity '+i})):[])]){
    const endpoint='/api/karma/'+(record.direction==='add'?'add-karma-to-avatar/':'remove-karma-from-avatar/')+account.avatar.id;
    const response=await context.request.post(proxyOrigin+endpoint,{headers:headers(),data:{karmaType:record.type,karmaSourceType:'API',karamSourceTitle:record.title,karmaSourceDesc:'Actual isolated activity popup journey'}});
    const saved=await response.json();httpFacts.push({path:'/api/karma/'+(record.direction==='add'?'add-karma-to-avatar/':'remove-karma-from-avatar/')+'{owned}',status:response.status(),isError:saved.isError===true});
    assert.equal(response.status(),200);assert.equal(saved.isError,false);assert.equal(saved.result.avatarId,account.avatar.id);
   }
   stage='Activity independent actual feed read';
   const response=await context.request.get(proxyOrigin+'/api/karma/activity?limit=50',{headers:headers()}),feed=await response.json();assert.equal(response.status(),200);assert.equal(feed.isError,false);
   assert.equal(feed.result.length,paginate?12:3);assert.ok(feed.result.every(r=>r.avatarId===account.avatar.id&&r.provider==='MongoDBOASIS'&&Number.isFinite(Date.parse(r.date))));
   assert.equal(feed.result.filter(r=>r.isPositive===true).length,paginate?11:2);assert.equal(feed.result.filter(r=>r.isPositive===false).length,1);
  }
  if(['eggs-navigation','eggs-grouped-navigation','eggs-popup-controls'].includes(popupGroup)){
   stage='Persist an owned hatchable egg through native discovery';
   const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const crypto=require('node:crypto');
   const location={name:'Owned navigation egg',locationId:crypto.randomUUID(),locationName:'Owned isolated trail',discoveryMethod:'Exploration'};
   const discovery=await context.request.post(proxyOrigin+'/api/eggs/discover?'+new URLSearchParams(location),{
    headers:{Authorization:'Bearer '+token,'Idempotency-Key':crypto.randomUUID(),'Content-Type':'application/json'},data:JSON.stringify('Dragon')
   });
   assert.equal(discovery.status(),200);
   const saved=await discovery.json();
   assert.equal(saved.isError,false);
   assert.equal(saved.isSaved,true);
   const egg=saved.result;
   assert.equal(egg.avatarId,account.avatar.id);
   assert.equal(egg.isHatchable,true);
   assert.match(egg.id,/^[0-9a-f-]{36}$/i);
   const modal=page.locator('#eggs-modal-block');
   const grouped=popupGroup==='eggs-grouped-navigation';
   const entries=grouped?[
    ['Grouped My Eggs','my-eggs','#eggs-my-grid',()=>openSidebarLink(['World','Eggs'],'My Eggs',true)],
    ['Grouped All Eggs','get-all-eggs','#eggs-all-grid',()=>openSidebarLink(['World','Eggs'],'All Eggs',true)]
   ]:[
    ['Dashboard','my-eggs','#eggs-my-grid',()=>page.locator('#dashboard button.dash-qa-btn').filter({has:page.getByText('Eggs',{exact:true})}).click()],
    ['Legacy World','my-eggs','#eggs-my-grid',()=>openLegacySidebarLink('World','Eggs')]
   ];
   const readEggList=async(path,selector,open)=>{
    const [reply]=await Promise.all([
     page.waitForResponse(response=>new URL(response.url()).pathname.toLowerCase()==='/api/eggs/'+path&&response.request().method()==='GET'),
     open()
    ]);
    assert.equal(reply.status(),200);
    const raw=await reply.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    assert.ok(body.result.some(item=>item.id===egg.id&&item.avatarId===account.avatar.id));
    await modal.locator(selector).getByText(location.name,{exact:true}).waitFor({state:'visible'});
   };
   if(popupGroup==='eggs-popup-controls'){
    const [,path,selector,open]=entries[0];
    stage='Open the saved Egg before switching popup tabs';
    await readEggList(path,selector,open);
    stage='Load the persisted Egg through the All Eggs popup tab';
    await readEggList('get-all-eggs','#eggs-all-grid',()=>modal.locator('[data-tab="all"]').click());
    stage='Return to the persisted Egg through the My Eggs popup tab';
    await readEggList('my-eggs','#eggs-my-grid',()=>modal.locator('[data-tab="my"]').click());
    stage='Refresh the selected Eggs tab and read the exact stored Egg';
    await readEggList('my-eggs','#eggs-my-grid',()=>modal.locator('#eggs-refresh-btn').click());
    stage='Dismiss Eggs by Escape';
    await page.keyboard.press('Escape');
    await modal.waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');
   }else{
    for(const [entry,path,selector,open] of entries){
     stage='Open the owned Egg from '+entry;
     await readEggList(path,selector,open);
     await modal.locator('#eggs-modal-close-btn').click();
     await modal.waitFor({state:'hidden'});
    }
   }
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'EggsNavigation',passed:true,stage:popupGroup==='eggs-popup-controls'?'Eggs My and All tabs Refresh and Escape passed':grouped?'Grouped My and All Eggs read the stored native Egg':'Dashboard and legacy World read the stored native Egg',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Dashboard and legacy World Eggs links read the same persisted isolated egg.');
   return;
  }
  if(['web5-inventory','web5-grouped-inventory'].includes(popupGroup)){
   assert.ok(api5);
   const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   assert.ok(token);
   const ownedName='Owned personal item '+require('node:crypto').randomUUID();
   const personal=await account.call('add isolated personal inventory','POST','/api/avatar/inventory',{name:ownedName,quantity:3},token,true);
   assert.match(personal.id,/^[0-9a-f-]{36}$/i);
   const catalogueName='Owned STAR inventory '+require('node:crypto').randomUUID();
   const operation=require('node:crypto').randomUUID();
   stage='Persist the real isolated STARNET Inventory item';
   const created=await context.request.post(proxy5Origin+'/api/inventoryitems',{
    headers:{Authorization:'Bearer '+token,'Idempotency-Key':operation,'X-COSMIC-Operation-Id':operation},
    data:{id:require('node:crypto').randomUUID(),name:catalogueName,description:'Real owned STARNET inventory',holonType:'InventoryItem'}
   });
   httpFacts.push({path:'/api/inventoryitems',status:created.status()});
   assert.equal(created.status(),200);
   const createdBody=await created.json();
   assert.equal(createdBody.isError,false);
   const starId=createdBody.result.id;
   assert.match(starId,/^[0-9a-f-]{36}$/i);

   const modal=page.locator('#inventory-modal-block');
   const details=modal.locator('#inv-detail');
   const readInventory=(path,action)=>Promise.all([
    page.waitForResponse(response=>new URL(response.url()).pathname.toLowerCase()===path&&response.request().method()==='GET'),
    action()
   ]);
   stage='Open personal Inventory and refresh the stored item';
   const [mine]=await readInventory('/api/avatar/inventory',()=>page.goto(origin+'/inventory',{waitUntil:'domcontentloaded'}));
   assert.equal(mine.status(),200);
   const mineCard=modal.locator('#inv-mine-list article').filter({hasText:ownedName});
   await mineCard.getByRole('button',{name:'View details'}).click();
   await details.getByText(personal.id,{exact:true}).waitFor({state:'visible'});
   await details.locator('#inv-detail-close').click();
   await details.waitFor({state:'hidden'});
   const [mineRefresh]=await readInventory('/api/avatar/inventory',()=>modal.locator('#inv-mine-refresh-btn').click());
   assert.equal(mineRefresh.status(),200);
   await mineCard.waitFor({state:'visible'});

   stage='Read the stored STARNET item through the catalogue';
   const [all]=await readInventory('/api/inventoryitems',()=>modal.locator('[data-tab="all"]').click());
   assert.equal(all.status(),200);
   const starCard=modal.locator('#inv-all-list article').filter({hasText:catalogueName});
   await starCard.getByRole('button',{name:'View details'}).click();
   await details.getByText(starId,{exact:true}).waitFor({state:'visible'});
   await details.locator('#inv-detail-close').click();
   await details.waitFor({state:'hidden'});

   stage='Search and refresh the real STARNET catalogue';
   const search=modal.locator('#inv-search');
   await search.fill('Does not match any owned Inventory item');
   await modal.getByText('No items match your search.',{exact:true}).waitFor({state:'visible'});
   await search.fill(catalogueName);
   await starCard.waitFor({state:'visible'});
   const [starRefresh]=await readInventory('/api/inventoryitems',()=>modal.locator('#inv-refresh-btn').click());
   assert.equal(starRefresh.status(),200);
   await starCard.waitFor({state:'visible'});

   stage='Return to My Items and close the Inventory';
   await modal.locator('[data-tab="mine"]').click();
   await mineCard.waitFor({state:'visible'});
   await modal.locator('#inventory-close-btn').click();
   await modal.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   stage='Open owned Inventory from the World submenu';
   const [sidebarRead]=await readInventory('/api/avatar/inventory',()=>openSidebarLink(['World'],'Inventory',popupGroup==='web5-grouped-inventory'));
   assert.equal(sidebarRead.status(),200);
   await mineCard.waitFor({state:'visible'});
   if(popupGroup==='web5-grouped-inventory'){
    stage='Open the public STARNET asset types guide from Inventory';
    await modal.locator('[data-tab="all"]').click();
    await starCard.waitFor({state:'visible'});
    const guide=modal.getByRole('link',{name:'STARNET asset types',exact:true});
    await verifyPublicTab('https://starnet.oasisomniverse.one/#holons',()=>guide.click());
    stage='Dismiss Inventory with Escape after native readback';
    await page.keyboard.press('Escape');
   }else await modal.locator('#inventory-close-btn').click();
   await modal.waitFor({state:'hidden'});
   await page.waitForURL(origin+'/portal.html');
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'Inventory',passed:true,stage:'Personal and STARNET catalogue search refresh detail and close',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: persisted personal WEB4 and STARNET WEB5 items rendered, refreshed and opened in the Inventory popup.');
   return;
  }
  if(popupGroup==='web5-competition-pages'){
   const crypto=require('node:crypto');
   const now=new Date();
   const seasonStart=new Date(Date.UTC(now.getUTCFullYear(),now.getUTCMonth(),1));
   const seasonEnd=new Date(Date.UTC(now.getUTCFullYear(),now.getUTCMonth()+1,1));
   const category='leaderboard:EggCollection:Monthly:'+seasonStart.toISOString().slice(0,10).replaceAll('-','');
   const systemId='00000000-0000-0000-0000-000000000000';
   // Native Settings stores MD5 bytes as a .NET Guid with little-endian first fields.
   const hash=crypto.createHash('md5').update('settings:'+systemId+':'+category).digest();
   const id=[Buffer.from(hash.subarray(0,4)).reverse(),Buffer.from(hash.subarray(4,6)).reverse(),
    Buffer.from(hash.subarray(6,8)).reverse(),hash.subarray(8,10),hash.subarray(10)].map(bytes=>bytes.toString('hex')).join('-');
   const entries=Array.from({length:51},(_,index)=>({
    AvatarId:index===0?account.avatar.id:crypto.randomUUID(), Rank:index+1, Score:500-index,
    CompetitionType:'EggCollection',SeasonType:'Monthly',SeasonStart:seasonStart.toISOString(),SeasonEnd:seasonEnd.toISOString()
   }));
   const operationId=crypto.randomUUID();
   stage='Persist the native monthly leaderboard snapshot on the isolated WEB4 datastore';
   const save=await context.request.post(proxyOrigin+'/api/data/save-holon',{
    headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
    data:{holon:{id,name:'settings_avatar_'+systemId+'_'+category,holonType:'Holon',metaData:{entries:JSON.stringify(entries)}},
     saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[id]:null}}
   });
   stage='Persist the isolated monthly leaderboard snapshot HTTP '+save.status();
   assert.equal(save.status(),200);
   const raw=await save.json(),stored=typeof raw.isError==='boolean'?raw:raw.result;
   assert.equal(stored.isError,false);
   assert.equal(stored.result.id,id);
   const modal=page.locator('#competition-modal-block');
   const endpoint='/api/competition/leaderboard/EggCollection/Monthly';
   const readPage=async (offset,action)=>{
    const [response]=await Promise.all([
     page.waitForResponse(reply=>{
      const url=new URL(reply.url());
      return url.pathname===endpoint&&url.searchParams.get('offset')===String(offset)&&url.searchParams.get('limit')==='50';
     }),action()
    ]);
    assert.equal(response.status(),200);
    const body=await response.json();
    assert.equal(body.isError,false);
    return body.result;
   };
   stage='Load the first native monthly leaderboard page';
   await visitSignedInRoute('/competition');
   await modal.locator('#comp-season-sel').selectOption('Monthly');
   const first=await readPage(0,()=>modal.locator('#comp-type-sel').selectOption('EggCollection'));
   assert.deepEqual(first.map(row=>row.avatarId),entries.slice(0,50).map(entry=>entry.AvatarId));
   const rows=modal.locator('#comp-leaderboard-list .modal-item-row');
   const more=modal.locator('#comp-more-btn');
   await more.waitFor({state:'visible'});
   assert.equal(await rows.count(),50);
   stage='Load more exact records from offset 50 in native WEB5';
   const second=await readPage(50,()=>more.click());
   assert.deepEqual(second.map(row=>row.avatarId),[entries[50].AvatarId]);
   await rows.nth(50).waitFor({state:'visible'});
   assert.equal(await rows.count(),51);
   await rows.nth(0).getByText('#1',{exact:true}).waitFor();
   await rows.nth(50).getByText('#51',{exact:true}).waitFor();
   await more.waitFor({state:'hidden'});
   await modal.locator('#competition-close-btn').click();
   await modal.waitFor({state:'hidden'});
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'CompetitionPages',passed:true,stage:'Load more appended the exact native second leaderboard page',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Competition showed the real offset 0 and offset 50 pages as 51 ordered ranks.');
   return;
  }
  if(popupGroup==='web5-games-controls'){
   const modal=page.locator('#games-modal-block');
   const filter=modal.locator('#games-filter');
   const read=async (path,action)=>{
    const [response]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===path&&r.request().method()==='GET'),
     action()
    ]);
    assert.equal(response.status(),200);
    const raw=await response.json();
    const body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    assert.doesNotMatch(body.message||'',/test data|test mode/i);
    assert.ok(Array.isArray(body.result));
    return body.result;
   };
   const assertStatus=async (shown,total,kind)=>{
    await page.waitForFunction(expected=>document.getElementById('games-filter-status')?.textContent===expected,'Showing '+shown+' of '+total+' '+kind+'.');
   };
   stage='Create one owned game through native WEB5';
   const token=await page.evaluate(()=>window.starClient.http.tokenStore.getToken());
   const uuid=require('node:crypto').randomUUID;
   const name='Owned Games launch '+uuid();
   const sourcePath=path.join(owned,'owned-games-launch');
   await fs.mkdir(sourcePath);
   const operationHeaders=()=>{
    const operation=uuid();
    return {Authorization:'Bearer '+token,'Idempotency-Key':operation,'X-COSMIC-Operation-Id':operation};
   };
   const created=await context.request.post(proxy5Origin+'/api/games',{
    headers:operationHeaders(),data:{name,description:'Owned Games detail and launch acceptance',holonType:'Game',gameType:0}
   });
   assert.equal(created.status(),200);
   const saved=await created.json();
   assert.equal(saved.isError,false);
   const gameId=saved.result.starnetdna.id;
   assert.match(gameId,/^[0-9a-f-]{36}$/i);
   const launchTarget=origin+'/index.html';
   stage='Publish the exact launch target on the owned native Game';
   const published=await context.request.post(proxy5Origin+'/api/games/'+gameId+'/publish',{
    headers:operationHeaders(),data:{sourcePath,launchTarget,edit:false,registerOnSTARNET:true,generateBinary:false,uploadToCloud:false}
   });
   assert.equal(published.status(),200);
   const completion=await published.json();
   assert.equal(completion.isError,false);
   assert.equal(completion.result.starnetdna.launchTarget,launchTarget);
   stage='Read direct Games route and its native catalogue';
   const catalogue=await read('/api/games',()=>visitSignedInRoute('/games'));
   await modal.waitFor({state:'visible'});
   await assertStatus(catalogue.length,catalogue.length,'games');
   const row=catalogue.find(game=>game.starnetdna?.id===gameId);
   assert.ok(row);
   assert.equal(row.starnetdna.launchTarget,launchTarget);
   const card=modal.locator('#games-tab-all article').filter({has:page.getByText(name,{exact:true})});
   const disclosure=card.getByText('View game details',{exact:true});
   stage='Open and close the native saved game details';
   await disclosure.click();
   await card.getByText(row.id,{exact:true}).first().waitFor({state:'visible'});
   await card.getByText(launchTarget,{exact:true}).waitFor({state:'visible'});
   await disclosure.click();
   await card.getByText(launchTarget,{exact:true}).waitFor({state:'hidden'});
   stage='Launch the exact saved game URL in a new tab';
   const [launchTab]=await Promise.all([page.waitForEvent('popup'),card.getByRole('link',{name:'Open game',exact:true}).click()]);
   await launchTab.waitForURL(launchTarget);
   await launchTab.waitForLoadState('domcontentloaded');
   assert.equal(launchTab.url(),launchTarget);
   assert.ok(await launchTab.title());
   await launchTab.close();
   stage='Read the hosted publishing guide opened from Games';
   const [guide]=await Promise.all([page.waitForEvent('popup'),modal.getByRole('link',{name:'Publish a game with STARNET',exact:true}).click()]);
   await guide.waitForURL('https://starnet.oasisomniverse.one/#cli');
   await guide.locator('#cli').waitFor({state:'visible'});
   await guide.close();
   stage='Filter the active native Games list';
   await filter.fill('unmatched-'+require('node:crypto').randomUUID());
   await assertStatus(0,catalogue.length,'games');
   await filter.clear();
   await assertStatus(catalogue.length,catalogue.length,'games');
   stage='Open My Games against the native avatar library';
   const mine=await read('/api/games/load-all-for-avatar',()=>modal.getByRole('button',{name:'My Games',exact:true}).click());
   await assertStatus(mine.length,mine.length,'games');
   stage='Open Cross-Game Quests and refresh its native result';
   const quests=await read('/api/games/cross-game-quests',()=>modal.getByRole('button',{name:'Cross-Game Quests',exact:true}).click());
   await assertStatus(quests.length,quests.length,'cross-game quests');
   const refreshed=await read('/api/games/cross-game-quests',()=>modal.locator('#games-refresh-btn').click());
   assert.deepEqual(refreshed,quests);
   await assertStatus(quests.length,quests.length,'cross-game quests');
   stage='Switch back to All Games and close the popup';
   await modal.getByRole('button',{name:'All Games',exact:true}).click();
   await assertStatus(catalogue.length,catalogue.length,'games');
   await modal.locator('#games-close-btn').click();
   await modal.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'GamesControls',passed:true,stage:'Native Games route filter tabs Refresh details launch guide and Close passed',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Games controls rendered the real WEB5 catalogue, library and cross-game quests.');
   return;
  }
  if(['web5-game-links','web5-grouped-game-links'].includes(popupGroup)){
   const grouped=popupGroup==='web5-grouped-game-links';
   const modal=page.locator('#games-modal-block');
   for(const label of grouped?['Games','ODOOM','OQUAKE','StarCraft 2']:['Games','Game']){
    const filter=grouped&&label!=='Games'?label:'';
    stage='Read the native catalogue from '+label;
    const [catalogue]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/games'&&r.request().method()==='GET'),
     openSidebarLink(filter?['World','Game']:['World'],label,grouped)
    ]);
    assert.equal(catalogue.status(),200);
    const body=await catalogue.json();
    assert.equal(body.isError,false);
    assert.doesNotMatch(body.message||'',/test data|test mode/i);
    assert.ok(Array.isArray(body.result));
    await modal.waitFor({state:'visible'});
    assert.equal(await modal.locator('#games-filter').inputValue(),filter);
    const matches=body.result.filter(record=>!filter||[record.name||record.Name||record.title||record.Title,record.description||record.Description].some(value=>typeof value==='string'&&value.toLowerCase().includes(filter.toLowerCase())));
    await page.waitForFunction(count=>document.getElementById('games-stat-total')?.textContent===String(count),body.result.length);
    await modal.getByText('Showing '+matches.length+' of '+body.result.length+' games.',{exact:true}).waitFor({state:'visible'});
    await modal.locator('#games-close-btn').click();
    await modal.waitFor({state:'hidden'});
   }
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'GameLinks',passed:true,stage:grouped?'Grouped Game links rendered native WEB5 results with exact filters':'Both legacy Game links rendered the native WEB5 catalogue',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: Game links rendered the exact native WEB5 catalogue result.');
   return;
  }
  if(['web5-missions','web5-grouped-missions'].includes(popupGroup)){
   stage='Save the owned mission through real WEB5';
   const name='Portal Breadth Mission '+process.env.GITHUB_RUN_ID;
   const description='Owned mission for native filter and detail readback';
   const sourceFolderPath=path.join(owned,'owned-mission-source');
   await fs.mkdir(sourceFolderPath);
   const operation=require('node:crypto').randomUUID();
   ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const headers={Authorization:'Bearer '+ownedToken,'Idempotency-Key':operation,'X-COSMIC-Operation-Id':operation};
   const created=await context.request.post(proxy5Origin+'/api/missions/create',{headers,data:{name,description,sourceFolderPath}});
   const saved=await created.json();
   assert.equal(created.status(),200);assert.equal(saved.isError,false);assert.equal(saved.result?.name,name);
   const missionId=saved.result.id;
   assert.ok(missionId);
   const read=async(path,action,query)=>{
    const [response]=await Promise.all([page.waitForResponse(r=>{
     const url=new URL(r.url());
     return url.pathname.toLowerCase()===path&&r.request().method()==='GET'&&(!query||url.searchParams.get('query')===query);
    }),action()]);
    const body=await response.json();
    assert.equal(response.status(),200);assert.equal(body.isError,false);
    return body.result;
   };
   const modal=page.locator('#missions-modal-block');
   await modal.waitFor({state:'attached'});
   stage='Open the Dashboard Missions card and read the owned mission';
   const ownedMissions=await read('/api/missions/load-all-for-avatar',()=>page.locator('#dash-card-missions').click());
   assert.ok(ownedMissions.some(row=>row.id===missionId));
   await modal.locator('#missions-my-list').getByText(name,{exact:true}).waitFor();
   stage='Select All Missions and refresh the persisted catalogue';
   const allTab=modal.locator('[data-tab="all"]');
   const all=await read('/api/missions',()=>allTab.click());
   assert.ok(Array.isArray(all));
   await modal.locator('#missions-refresh-btn').waitFor();
   const refreshed=await read('/api/missions',()=>modal.locator('#missions-refresh-btn').click());
   assert.deepEqual(refreshed.map(row=>row.id),all.map(row=>row.id));

   stage='Select Search and submit the owned Mission name';
   await modal.locator('[data-tab="search"]').click();
   const input=modal.locator('#missions-search-input');
   await input.fill(name);
   const matches=await read('/api/missions/search',()=>modal.locator('#missions-search-btn').click(),name);
   assert.ok(matches.some(row=>row.id===missionId));
   const row=modal.locator('#missions-search-results .mission-card').filter({hasText:name});
   await row.waitFor({state:'visible'});
   stage='Read exact native Mission detail and close it';
   const detail=await read('/api/missions/'+missionId.toLowerCase(),()=>row.getByRole('button',{name:'View details',exact:true}).click());
   assert.equal(detail.id,missionId);assert.equal(detail.description,description);
   const details=modal.locator('#missions-detail');
   await details.getByText(description,{exact:true}).waitFor();
   await details.locator('#missions-detail-close-btn').click();
   await details.waitFor({state:'hidden'});
   await modal.locator('[data-tab="my"]').click();
   await modal.locator('#missions-my-list').getByText(name,{exact:true}).waitFor();
   await modal.locator('#missions-modal-close-btn').click();
   await modal.waitFor({state:'hidden'});
   if(popupGroup==='web5-grouped-missions'){
    stage='Open grouped All Missions and find the exact saved Mission';
    const entries=await read('/api/missions',()=>openSidebarLink(['World','Missions'],'All Missions',true));
    assert.ok(entries.some(row=>row.id===missionId));
    await modal.locator('#missions-all-list').getByText(name,{exact:true}).waitFor();
    await modal.locator('#missions-modal-close-btn').click();
    await modal.waitFor({state:'hidden'});
    stage='Open grouped Search Missions and find the exact saved Mission';
    await openSidebarLink(['World','Missions'],'Search Missions',true);
    await input.fill(name);
    const found=await read('/api/missions/search',()=>modal.locator('#missions-search-btn').click(),name);
    assert.ok(found.some(row=>row.id===missionId));
    await modal.locator('#missions-search-results').getByText(name,{exact:true}).waitFor();
    await modal.locator('#missions-modal-close-btn').click();
    await modal.waitFor({state:'hidden'});
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'MissionControls',passed:true,stage:'Grouped All Missions and Search Missions matched native WEB5',closePassed:true}]));
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Grouped Missions links opened the intended tabs and read the exact persisted Mission.');
    return;
   }
   stage='Open the stored Mission from the legacy World submenu';
   const reopened=await read('/api/missions/load-all-for-avatar',()=>openLegacySidebarLink('World','Missions'));
   assert.ok(reopened.some(row=>row.id===missionId));
   await modal.locator('#missions-my-list').getByText(name,{exact:true}).waitFor();
   await page.keyboard.press('Escape');
   await modal.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'MissionControls',passed:true,stage:'Dashboard entry and native Mission tabs search refresh detail and Escape',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: The Dashboard opened an owned Mission and the browser read its exact WEB5 record through tab, refresh and search controls.');
   return;
  }
  if(['web5-records','web5-grouped-records'].includes(popupGroup)){
   ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const headers={Authorization:'Bearer '+ownedToken};
   function operationHeaders(){const op=require('node:crypto').randomUUID();return {...headers,'Idempotency-Key':op,'X-COSMIC-Operation-Id':op};}
   stage='Record browser actual typed create';
   const made=await context.request.post(proxy5Origin+'/api/holons',{headers:operationHeaders(),data:{id:require('node:crypto').randomUUID(),name:recordName,description:'Actual populated Smart Brick browser'}});
   const brick=await made.json();assert.equal(made.status(),200);assert.equal(brick.isError,false);recordStoredId=brick.result.id;recordIdentity=brick.result.starnetdna.id;
   if(popupGroup==='web5-records'){
    stage='Persist a second native Holon for catalogue sorting';
    const sorted=await context.request.post(proxy5Origin+'/api/holons',{headers:operationHeaders(),data:{id:require('node:crypto').randomUUID(),name:recordSortName,description:'Owned Holon Browser sorting fixture'}});
    assert.equal(sorted.status(),200);
    const saved=await sorted.json();
    assert.equal(saved.isError,false);
    assert.notEqual(saved.result.id,recordStoredId);
   }

   const marker='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   const hex=require('node:crypto').createHash('sha256').update(marker+'_records_oapp').digest('hex').slice(0,32);
   recordOappIdentity=[hex.slice(0,8),hex.slice(8,12),hex.slice(12,16),hex.slice(16,20),hex.slice(20)].join('-');
   stage='Search actual OAPP create';
   const app=await context.request.post(proxy5Origin+'/api/oapps',{headers:operationHeaders(),data:{id:recordOappIdentity,name:recordOappName,description:'Actual stable search identity',holonType:'OAPP',oappType:'GeneratedCodeOnly'}});
   const created=await app.json();assert.equal(app.status(),200);assert.equal(created.isError,false);assert.equal(created.result.starnetdna.id,recordOappIdentity);
   stage='Search actual metadata publication';
   const published=await context.request.post(proxy5Origin+'/api/oapps/'+recordOappIdentity+'/publish',{headers:operationHeaders(),data:{sourcePath:'',launchTarget:'',edit:false,registerOnSTARNET:true,generateBinary:false,uploadToCloud:false}});
   const publication=await published.json();assert.equal(published.status(),200);assert.equal(publication.isError,false);assert.equal(publication.isSaved,true);
   assert.equal(publication.result.starnetdna.id,recordOappIdentity);
   stage='Search actual second metadata publication';
   const recordSourceFolder=path.join(owned,'record-oapp-source');await fs.mkdir(recordSourceFolder);
   await fs.writeFile(path.join(recordSourceFolder,'OAPPDNA.json'),JSON.stringify({...publication.result.starnetdna,version:'2.0.0',description:'Actual second search version'}));
   const second=await context.request.post(proxy5Origin+'/api/oapps/'+recordOappIdentity+'/publish',{headers:operationHeaders(),data:{sourcePath:recordSourceFolder,launchTarget:groupedRecords?origin+'/portal.html':'',edit:false,registerOnSTARNET:true,generateBinary:false,uploadToCloud:false}});
   const secondPublication=await second.json();
   httpFacts.push({path:'/api/oapps/{id}/publish',status:second.status(),isError:secondPublication.isError===true,routingMessage:'Saved='+String(secondPublication.isSaved===true)+'; distinctStoredIdentity='+String(secondPublication.result?.id!==recordOappIdentity)});
   assert.equal(second.status(),200);assert.equal(secondPublication.isError,false);assert.equal(secondPublication.isSaved,true);
   recordOappStoredId=secondPublication.result.id;assert.equal(secondPublication.result.starnetdna.id,recordOappIdentity);
   assert.notEqual(recordOappStoredId,recordOappIdentity,'A later published version has its own stored identity');

  }
  if(popupGroup==='web5-diff'){
   const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   const hex=require('node:crypto').createHash('sha256').update(owner+'_diff').digest('hex').slice(0,32);
   diffIdentity=hex.slice(0,8)+'-'+hex.slice(8,12)+'-'+hex.slice(12,16)+'-'+hex.slice(16,20)+'-'+hex.slice(20);
   const headers={Authorization:'Bearer '+ownedToken};
   stage='Holon cold real history';const empty=await context.request.get(proxy5Origin+'/api/holons/'+diffIdentity+'/versions',{headers});
   const initial=await empty.json();assert.equal(empty.status(),200);assert.equal(initial.isError,false);assert.deepEqual(initial.result,[]);
   stage='Holon real typed create';const operation=require('node:crypto').randomUUID();
   const made=await context.request.post(proxy5Origin+'/api/holons',{headers:{...headers,'Idempotency-Key':operation,'X-COSMIC-Operation-Id':operation},data:{id:diffIdentity,name:'Owned diff Smart Brick',description:'Actual published version comparison'}});
   const created=await made.json();httpFacts.push({path:'/api/holons',status:made.status(),isError:created.isError===true});assert.equal(made.status(),200);assert.equal(created.isError,false);assert.equal(created.result.starnetdna.id,diffIdentity);
   const folder=path.join(owned,'holon-diff-source');await fs.mkdir(folder);const dnaFile=path.join(folder,'HolonDNA.json');
   for(const version of ['1.0.0','2.0.0']){
    stage='Holon real publish '+version;
    let sourcePath='';
    if(version==='2.0.0'){
     const first=await context.request.get(proxy5Origin+'/api/holons/'+diffIdentity+'/version/1.0.0',{headers});const stored=await first.json();assert.equal(first.status(),200);assert.equal(stored.isError,false);
     await fs.writeFile(dnaFile,JSON.stringify({...stored.result.starnetdna,version:'2.0.0',description:'Actual second published version'}));sourcePath=folder;
    }
    const op=require('node:crypto').randomUUID();const published=await context.request.post(proxy5Origin+'/api/holons/'+diffIdentity+'/publish',{headers:{...headers,'Idempotency-Key':op,'X-COSMIC-Operation-Id':op},data:{sourcePath,launchTarget:'',edit:false,registerOnSTARNET:true,generateBinary:false,uploadToCloud:false}});
    const body=await published.json();let diagnostic=String(body.message||'').replace(/(?:mongodb(?:\+srv)?|https?):\/\/[^\s]+/gi,'[URI]').replace(/eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/g,'[JWT]');if(/password|secret|credential|connectionstring|refresh.?token/i.test(diagnostic))diagnostic='Sensitive diagnostic withheld';httpFacts.push({path:'/api/holons/{id}/publish',status:published.status(),isError:body.isError===true,routingMessage:diagnostic.slice(0,320),...(typeof body.errorCode==='string'&&/^[A-Z0-9_]{1,80}$/.test(body.errorCode)?{errorCode:body.errorCode}:{})});assert.equal(published.status(),200);assert.equal(body.isError,false);assert.equal(body.isSaved,true);assert.equal(body.result.starnetdna.version,version);diffStoredIds.push(body.result.id);
   }
   assert.equal(new Set(diffStoredIds).size,2,'Two independently stored published versions');
  }
  if(['map-search','map-visit','map-purpose','map-use-location'].includes(popupGroup))ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
  if(['clan-membership','clan-leave'].includes(popupGroup)){
   stage='Owned clan membership fixture';ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const owner=popupGroup==='clan-leave'?recipient:account,member=popupGroup==='clan-leave'?account:recipient;
   const ownerToken=popupGroup==='clan-leave'?recipientToken:ownedToken,memberToken=popupGroup==='clan-leave'?ownedToken:recipientToken;
   const created=await owner.call('owned membership clan','POST','/api/clan',{name:clanName,description:'Owned membership fixture'},ownerToken,true);
   clanId=created.id;assert.match(clanId,/^[0-9a-f-]{36}$/i);assert.equal(created.ownerAvatarId,owner.avatar.id);assert.deepEqual(created.memberIds,[owner.avatar.id]);
   assert.equal(await owner.call('owned member fixture','POST','/api/clan/'+clanId+'/members/'+member.avatar.id,undefined,ownerToken,true),true);
   const before=await member.call('member fixture readback','GET','/api/clan/'+clanId,undefined,memberToken,true);assert.equal(before.memberIds.length,2);assert.ok(before.memberIds.includes(member.avatar.id));
  }
  if(['map-renderer','map-visibility','map-search','map-visit','map-purpose','map-use-location'].includes(popupGroup)){
   stage='Create actual stored map location';
   mapRendererRecordId=['map-visit','map-purpose'].includes(popupGroup)?'6bf56398-6aa1-4f22-b01b-42cf941b8d38':require('node:crypto').randomUUID();
   const operationId=require('node:crypto').randomUUID(),bytes=require('node:crypto').createHash('sha256').update('oasis:map-locations:v1').digest().subarray(0,16);
   const catalogueId=[bytes.readUInt32LE(0).toString(16).padStart(8,'0'),bytes.readUInt16LE(4).toString(16).padStart(4,'0'),bytes.readUInt16LE(6).toString(16).padStart(4,'0'),bytes.subarray(8,10).toString('hex'),bytes.subarray(10).toString('hex')].join('-');
   const created=await context.request.post(proxyOrigin+'/api/data/save-holon',{headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
    data:{holon:{id:mapRendererRecordId,name:'Owned renderer point',description:'Real API location for browser map controls',holonType:'Custom',customHolonType:'OASIS.MapLocation',parentHolonId:catalogueId,
     metaData:{mapLocation:JSON.stringify({Latitude:46.98,Longitude:8.25,Type:6,IsActive:true,Metadata:{sourceApp:'Shared Places CI'}})}},
     saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[mapRendererRecordId]:null}}});
   const envelope=await created.json(),saved=envelope.result;
   let diagnostic=String(saved?.message||envelope.message||'').replace(/(?:https?|mongodb(?:\+srv)?):\/\/[^\s]+/gi,'[URI]').replace(/eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/g,'[JWT]');
   if(/password|secret|credential|connectionstring|refresh.?token/i.test(diagnostic))diagnostic='Sensitive detail withheld';
   httpFacts.push({path:'/api/data/save-holon',status:created.status(),isError:saved?.isError===true,routingMessage:diagnostic.slice(0,320)});
   assert.equal(created.status(),200);assert.equal(saved.isError,false);assert.equal(saved.result.id,mapRendererRecordId);
   if(['map-renderer','map-visibility'].includes(popupGroup)){
   const response=await context.request.get(proxyOrigin+'/api/map/nearby?latitude=46.98&longitude=8.25&radiusKm=5',{headers:{Authorization:'Bearer '+ownedToken}});
   const nearby=await response.json();assert.equal(response.status(),200);assert.equal(nearby.isError,false);assert.equal(nearby.result.length,1);assert.equal(nearby.result[0].id,mapRendererRecordId);
   }
  }
  if(popupGroup==='map-visit-history-older'){
   stage='Create two real owned map locations and record fifty one native visits';
   const crypto=require('node:crypto'),bytes=crypto.createHash('sha256').update('oasis:map-locations:v1').digest().subarray(0,16);
   const catalogueId=[bytes.readUInt32LE(0).toString(16).padStart(8,'0'),bytes.readUInt16LE(4).toString(16).padStart(4,'0'),bytes.readUInt16LE(6).toString(16).padStart(4,'0'),bytes.subarray(8,10).toString('hex'),bytes.subarray(10,16).toString('hex')].join('-');
   const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const oldest='af7763fe-829a-4cc3-b620-27dcd93f1227';
   const recent='6bf56398-6aa1-4f22-b01b-42cf941b8d38';
   const reply=async response=>{
    assert.equal(response.status(),200);
    const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    return body.result;
   };
   const write=async (route,format)=>{
    const operationId=crypto.randomUUID();
    return reply(await context.request.post(proxyOrigin+route,{
     headers:{Authorization:'Bearer '+token,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId,'Content-Type':'application/json'},
     data:format(operationId)
    }));
   };
   for(const [id,location] of [[oldest,'Owned earliest map point'],[recent,'Owned recent map point']]){
    const stored=await write('/api/data/save-holon',operationId=>({
     holon:{id,name:location,holonType:'Custom',customHolonType:'OASIS.MapLocation',parentHolonId:catalogueId,
      metaData:{mapLocation:JSON.stringify({Latitude:46.98,Longitude:8.25,Type:6,IsActive:true})}},
     saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[id]:null}
    }));
    assert.equal(stored.id,id);
   }
   for(let number=0;number<51;number++){
    const location=number===0?oldest:recent;
    const saved=await write('/api/map/visit/'+location,()=>JSON.stringify('Owned map visit '+number));
    assert.equal(saved,true);
   }
   const endpoint='/api/map/visit-history';
   const expected=await reply(await context.request.get(proxyOrigin+endpoint+'?limit=50&offset=50',{headers:{Authorization:'Bearer '+token}}));
   assert.equal(expected.length,1);
   assert.equal(expected[0].locationId,oldest);
   assert.equal(expected[0].avatarId,account.avatar.id);
   stage='Open Visit History and load the exact older native WEB4 visit';
   await visitSignedInRoute('/map');
   const map=page.locator('#map-modal-block');
   const more=map.getByRole('button',{name:'Load older visits',exact:true});
   const pageAt=offset=>page.waitForResponse(response=>{
    const url=new URL(response.url());
    return response.request().method()==='GET'&&url.pathname===endpoint&&Number(url.searchParams.get('offset'))===offset;
   });
   const [first]=await Promise.all([pageAt(0),map.locator('[data-tab="history"]').click()]);
   const visits=await reply(first);
   assert.equal(visits.length,50);
   assert.ok(visits.every(entry=>entry.locationId===recent));
   const rows=map.locator('#map-history-list .map-history-row');
   await more.waitFor({state:'visible'});
   assert.equal(await rows.count(),50);
   assert.equal(await rows.getByText(oldest,{exact:true}).count(),0);
   const [older]=await Promise.all([pageAt(50),more.click()]);
   const result=await reply(older);
   assert.deepEqual(result.map(visit=>visit.id),expected.map(visit=>visit.id));
   await rows.getByText(oldest,{exact:true}).waitFor({state:'visible'});
   assert.equal(await rows.count(),51);
   await more.waitFor({state:'hidden'});
   await map.locator('#map-close-btn').click();
   await map.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'MapVisit',passed:true,stage:'Load older visits appended the exact native oldest visit',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: the real Map history control appended a native persisted visit.');
   return;
  }
  if(popupGroup==='map-geonft-marker'){
   stage='Persist an owned native NFT and place it through the real WEB4 API';
   const uuid=require('node:crypto').randomUUID;
   const token=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
   const id=uuid(),title='Owned Map GeoNFT placement';
   const call=async (method,path,body)=>{
    const operationId=uuid(),response=await context.request.fetch(proxyOrigin+path,{
     method,headers:{Authorization:'Bearer '+token,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
     data:path==='/api/data/save-holon'?{...body,operationId}:body
    });
    assert.equal(response.status(),200);
    const raw=await response.json(),result=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(result.isError,false);
    return result.result;
   };
   const contract={Id:id,Title:title,MintedByAvatarId:account.avatar.id,CurrentOwnerAvatarId:account.avatar.id,
    OnChainProvider:{Value:3},OffChainProvider:{Value:47},NFTOffChainMetaType:{Value:0},NFTStandardType:{Value:0}};
   const stored=await call('POST','/api/data/save-holon',{
    holon:{id,name:title,holonType:'Web4NFT',parentHolonId:account.avatar.id,
     metaData:{'NFT.MintedByAvatarId':account.avatar.id,'NFT.WEB4NFT':JSON.stringify(contract)}},
    saveChildren:false,recursive:false,providerType:'MongoDBOASIS',expectedRevisions:{[id]:null}
   });
   assert.equal(stored.id,id);
   const placed=await call('POST','/api/nft/place-geo-nft',{
    originalOASISNFTId:id,originalOASISNFTOffChainProvider:'MongoDBOASIS',geoNFTMetaDataProvider:'Default',
    lat:46.98,long:8.25,globalSpawnQuantity:1,playerSpawnQuantity:1,
    allowOtherPlayersToAlsoCollect:false,permSpawn:false,respawnDurationInSeconds:0
   });
   assert.equal(placed.isVisibleOnMap,true);
   const uri='/api/nft/load-all-geo-nfts-for-avatar/'+account.avatar.id;
   stage='Load the exact saved GeoNFT from the native WEB4 catalogue in Map';
   await visitSignedInRoute('/map');
   const map=page.locator('#map-modal-block');
   await map.locator('#map-latitude').fill('46.98');
   await map.locator('#map-longitude').fill('8.25');
   await map.locator('[data-tab="geo"]').click();
   const [nearby]=await Promise.all([
    page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname===uri),
    map.locator('#map-load-geo').click()
   ]);
   assert.equal(nearby.status(),200);
   const raw=await nearby.json(),result=typeof raw.isError==='boolean'?raw:raw.result;
   assert.equal(result.isError,false);
   assert.ok(result.result.some(row=>row.id===placed.id&&row.isVisibleOnMap===true&&row.lat===46.98&&row.long===8.25));
   stage='Click the exact native GeoNFT marker and match its popup identity';
   await page.evaluate(async()=>{
    const library=await import('https://unpkg.com/maplibre-gl@6.19.0/dist/maplibre-gl.mjs');
    const addControl=library.Map.prototype.addControl;
    library.Map.prototype.addControl=function(...args){
     window.__ownedGeoMap=this;library.Map.prototype.addControl=addControl;
     return addControl.apply(this,args);
    };
   });
   await map.locator('#map-show-interactive').click();
   await map.locator('#map-fit-loaded').click();
   await page.waitForFunction(id=>{
    const map=window.__ownedGeoMap;
    return map?.getLayer('geonfts')&&!map.isMoving()&&map.queryRenderedFeatures({layers:['geonfts']}).some(row=>row.properties.identity===id);
   },placed.id);
   const screen=await page.evaluate(()=>window.__ownedGeoMap.project([8.25,46.98]));
   await map.locator('.maplibregl-canvas').click({position:{x:screen.x,y:screen.y}});
   await map.locator('.maplibregl-popup-content').getByText(placed.id,{exact:true}).waitFor({state:'visible'});
   await map.locator('#map-close-btn').click();
   await map.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'MapRenderer',passed:true,stage:'The actual GeoNFT marker showed its native placement identity',closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: the shipping map opened details for the actual native GeoNFT marker.');
   return;
  }
  if(popupGroup==='map-use-location'){
   stage='Open the normal signed-in Map with the owned browser device location';
   const coordinates={latitude:46.98,longitude:8.25,accuracy:12};
   await context.grantPermissions(['geolocation'],{origin});
   await context.setGeolocation(coordinates);
   await visitSignedInRoute('/map');
   const map=page.locator('#map-modal-block');
   await map.waitFor({state:'visible'});
   stage='Use my location and read the exact owned nearby record from native WEB4';
   const [nearby]=await Promise.all([
    page.waitForResponse(r=>r.request().method()==='GET'&&new URL(r.url()).pathname==='/api/map/nearby'),
    map.getByRole('button',{name:'Use my location',exact:true}).click()
   ]);
   assert.equal(nearby.status(),200);
   const query=new URL(nearby.url()).searchParams;
   assert.equal(Number(query.get('latitude')),coordinates.latitude);
   assert.equal(Number(query.get('longitude')),coordinates.longitude);
   assert.equal(Number(await map.locator('#map-latitude').inputValue()),coordinates.latitude);
   assert.equal(Number(await map.locator('#map-longitude').inputValue()),coordinates.longitude);
   const raw=await nearby.json(),answer=typeof raw.isError==='boolean'?raw:raw.result;
   assert.equal(answer.isError,false);
   assert.ok(answer.result.some(row=>row.id===mapRendererRecordId&&row.name==='Owned renderer point'));
   const owned=map.locator('#map-nearby-grid .map-visit-btn[data-id="'+mapRendererRecordId+'"]');
   await owned.waitFor({state:'visible'});
   stage='Use the shipping Search tab and find the exact stored native map result';
   await map.locator('[data-tab=search]').click();
   const search=map.locator('#map-search-input');
   await search.fill('Owned renderer point');
   const [found]=await Promise.all([
    page.waitForResponse(r=>{
     const url=new URL(r.url());
     return r.request().method()==='GET'&&url.pathname==='/api/map/search-locations'&&url.searchParams.get('query')==='Owned renderer point';
    }),
    map.locator('#map-search-btn').click()
   ]);
   assert.equal(found.status(),200);
   const matches=await found.json();
   assert.equal(matches.isError,false);
   assert.ok(matches.result.some(row=>row.id===mapRendererRecordId&&row.name==='Owned renderer point'));
   await map.locator('#map-search-results .map-visit-btn[data-id="'+mapRendererRecordId+'"]').waitFor({state:'visible'});
   stage='Press Enter in Map Search and verify the exact stored native location again';
   await search.fill('renderer point');
   const [keyboard]=await Promise.all([
    page.waitForResponse(r=>{
     const url=new URL(r.url());
     return r.request().method()==='GET'&&url.pathname==='/api/map/search-locations'&&url.searchParams.get('query')==='renderer point';
    }),
    search.press('Enter')
   ]);
   assert.equal(keyboard.status(),200);
   const keyboardMatches=await keyboard.json();
   assert.equal(keyboardMatches.isError,false);
   assert.ok(keyboardMatches.result.some(row=>row.id===mapRendererRecordId));
   await map.locator('#map-search-results .map-visit-btn[data-id="'+mapRendererRecordId+'"]').waitFor({state:'visible'});
   stage='Return to Nearby and reopen the independently stored map result';
   await map.locator('[data-tab=nearby]').click();
   await map.locator('#map-tab-search').waitFor({state:'hidden'});
   await owned.waitFor({state:'visible'});
   await map.locator('#map-close-btn').click();
   await map.waitFor({state:'hidden'});
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify([{name:'MapRenderer',passed:true,stage,closePassed:true}]));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: the real browser location action loaded a stored native WEB4 map record.');
   return;
  }
  if(popupGroup==='map-purpose'){
   stage='Actual delivered SDK JSON string purpose';
   const [response,reply]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/map/visit/'+mapRendererRecordId&&r.request().method()==='POST'),page.evaluate(id=>window.oasisClient.map.visitLocation({locationId:id,purpose:'Walking'}),mapRendererRecordId)]);
   httpFacts.push({path:'/api/map/visit/{id}',status:response.status(),isError:reply.isError===true});assert.equal(response.status(),200);assert.equal(reply.isError,false);assert.equal(reply.raw?.isSaved,true);assert.equal(reply.result,true);assert.equal(visitWrites,1);
   stage='Purpose independent persisted history';const headers={Authorization:'Bearer '+ownedToken};
   const historyResponse=await context.request.get(proxyOrigin+'/api/map/visit-history?limit=50&offset=0',{headers});const history=await historyResponse.json();assert.equal(historyResponse.status(),200);assert.equal(history.isError,false);assert.equal(history.result.length,1);assert.equal(history.result[0].locationId,mapRendererRecordId);assert.equal(history.result[0].avatarId,account.avatar.id);assert.equal(history.result[0].purpose,'Walking');assert.ok(history.result[0].visitedAt);
   assert.deepEqual(errors,[]);console.log('PORTAL_STARTUP_MAP_PURPOSE_CONTRACT:'+JSON.stringify({actualSdk:true,jsonStringBody:true,savedAcknowledgement:true,persistedPurpose:true,identityMatched:true,visitWrites:1}));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual delivered SDK optional-purpose write and independent private persisted history on owned real Mongo; no repeated UI Visit, physical karma, provider suite or hosted acceptance.');return;
  }
  if(popupGroup==='map-search'){
   function safeMapSearchMessage(value){let text=String(value||'').replace(/(?:https?|mongodb(?:\+srv)?):\/\/[^\s]+/gi,'[URI]').replace(/eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/g,'[JWT]');return /password|secret|credential|connectionstring|refresh.?token/i.test(text)?'Sensitive detail withheld':text.slice(0,240);}
   const positive='Owned renderer point',negative='No matching owned map location';
   const restCounts=[];
   stage='Actual SDK JSON map filters';
   for(const query of [positive,negative]){
    expectedMapSearchQuery=query;
    const [response,reply]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/map/search'),page.evaluate(query=>window.oasisClient.map.search({query,type:'Custom',latitude:46.98,longitude:8.25,radiusKm:5}),query)]);
    httpFacts.push({path:'/api/map/search',status:response.status(),isError:reply.isError===true,routingMessage:safeMapSearchMessage(reply.message)});
    assert.equal(response.status(),200);assert.equal(reply.isError,false);assert.ok(Array.isArray(reply.result));
    const expected=restCounts.length===0?1:0;assert.equal(reply.result.length,expected);
    if(expected)assert.equal(reply.result[0].id,mapRendererRecordId);restCounts.push(reply.result.length);expectedMapSearchQuery=null;
   }
   assert.equal(mapSearchRequestCount,2);
   stage='Actual gRPC client map filters';
   const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
   const apiState=JSON.parse(execFileSync('docker',['inspect',owner+'_api'],{encoding:'utf8',timeout:15000}))[0];
   assert.equal(apiState.Config.Labels['oasis.startup.owner'],owner);
   const privateIp=apiState.NetworkSettings.Networks[owner+'_net'].IPAddress;
   const grpcUrl=new URL(process.env.OASIS_STARTUP_MAP_GRPC_URL);assert.equal(grpcUrl.hostname,privateIp);assert.equal(grpcUrl.port,'5002');assert.equal(grpcUrl.protocol,'http:');
   const probe=await fs.realpath(process.env.OASIS_STARTUP_MAP_GRPC_PROBE);
   assert.equal(probe,path.join(process.env.RUNNER_TEMP,'oasis-map-search-owned','probe','MapSearchTransportProbe.dll'));
   let native;
   try{native=execFileSync('dotnet',[probe],{input:JSON.stringify({address:grpcUrl.href,bearer:ownedToken,query:positive,noMatchQuery:negative,recordId:mapRendererRecordId}),encoding:'utf8',timeout:60000});}
   catch(error){const reason=String(error.stderr||'').match(/MAP_SEARCH_GRPC_FAILURE:([^\r\n]*)/);httpFacts.push({path:'/oasis.web4.MapService/SearchMapLocations',status:0,isError:true,routingMessage:safeMapSearchMessage(reason?reason[1]:'Native client failed')});throw error;}
   const proof=native.match(/MAP_SEARCH_GRPC_PROOF:(\{[^\r\n]*\})/);assert.ok(proof);
   const grpc=JSON.parse(proof[1]);assert.deepEqual(grpc,{positiveCount:1,noMatchCount:0,identityMatched:true,actualClient:'Grpc.Net.Client',actualSourceProto:true});
   stage='Actual GraphQL map filters';
   const graphCounts=[];
   for(const query of [positive,negative]){
    const operation=require('node:crypto').randomUUID();
    const response=await context.request.post(proxyOrigin+'/graphql',{headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':operation,'X-COSMIC-Operation-Id':operation},
     data:{query:'query { searchMapLocations(query: '+JSON.stringify(query)+', locationTypeStr: "Custom", latitude: 46.98, longitude: 8.25, radiusKm: 5) }'}});
    const result=await response.json();httpFacts.push({path:'/graphql',status:response.status(),isError:Array.isArray(result.errors)&&result.errors.length>0,routingMessage:safeMapSearchMessage(result.errors?.[0]?.message)});
    assert.equal(response.status(),200);assert.ok(!result.errors?.length);assert.equal(typeof result.data?.searchMapLocations,'string');
    const rows=JSON.parse(result.data.searchMapLocations),expected=graphCounts.length===0?1:0;assert.equal(rows.length,expected);
    if(expected)assert.equal(rows[0].Id,mapRendererRecordId);graphCounts.push(rows.length);
   }
   assert.deepEqual(errors,[]);
   console.log('PORTAL_STARTUP_MAP_SEARCH_CONTRACTS:'+JSON.stringify({rest:{positiveCount:restCounts[0],noMatchCount:restCounts[1],identityMatched:true},grpc,graphql:{positiveCount:graphCounts[0],noMatchCount:graphCounts[1],identityMatched:true}}));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: real SDK JSON REST, actual source-proto gRPC SDK and GraphQL map filters on one owned native Mongo location; existing Wizard admission retained; no popup/hosted/MCP/provider-suite claim.');
   return;
  }
  if(popupGroup==='map-geo'){
   async function createGeo(path,body){
    const operationId=require('node:crypto').randomUUID();
    const response=await context.request.post(proxy5Origin+path,{headers:{Authorization:'Bearer '+ownedToken,'X-COSMIC-Operation-Id':operationId,'Idempotency-Key':operationId},data:body});
    const result=await response.json();
    httpFacts.push({path,status:response.status(),isError:result.isError===true,...(typeof result.errorCode==='string'&&/^[A-Z0-9_]{1,80}$/.test(result.errorCode)?{errorCode:result.errorCode}:{})});
    assert.equal(response.status(),200);assert.equal(result.isError,false);assert.ok(result.result?.id);return result.result;
   }
   stage='Create actual visible hotspot';
   const visible=await createGeo('/api/geoHotSpots',{id:require('node:crypto').randomUUID(),name:'Owned visible map hotspot',description:'Native catalogue and quest location',lat:46.98,long:8.25,isActive:true,isVisibleOnMap:true});
   mapGeoVisibleId=visible.id;assert.equal(visible.isVisibleOnMap,true);assert.equal(visible.lat,46.98);assert.equal(visible.long,8.25);
   stage='Create actual hidden hotspot';
   const hidden=await createGeo('/api/geoHotSpots',{id:require('node:crypto').randomUUID(),name:'Owned hidden map hotspot',description:'Hidden catalogue record',lat:46.981,long:8.251,isActive:true,isVisibleOnMap:false});
   mapGeoHiddenId=hidden.id;assert.equal(hidden.isVisibleOnMap,false);
   stage='Create actual linked quest';
   const quest=await createGeo('/api/quests',{id:require('node:crypto').randomUUID(),name:'Owned hotspot-linked quest',description:'Actual root quest location',isActive:true,linkedGeoHotSpotId:visible.id});
   mapGeoQuestId=quest.id;assert.equal(quest.linkedGeoHotSpotId,visible.id);
   stage='Independent geo catalogue reads';
   const near=await context.request.get(proxy5Origin+'/api/geoHotSpots/nearby?latitude=46.98&longitude=8.25&radiusKm=5',{headers:{Authorization:'Bearer '+ownedToken}});
   const nearBody=await near.json();assert.equal(near.status(),200);assert.equal(nearBody.isError,false);assert.deepEqual(nearBody.result.map(x=>x.id),[visible.id]);
   const questRead=await context.request.get(proxy5Origin+'/api/quests/all-for-avatar',{headers:{Authorization:'Bearer '+ownedToken}});
   const quests=await questRead.json();assert.equal(questRead.status(),200);assert.equal(quests.isError,false);assert.equal(quests.result.length,1);assert.equal(quests.result[0].id,quest.id);assert.equal(quests.result[0].linkedGeoHotSpotId,visible.id);
  }
  if(popupGroup==='map-places'){
   function safeVisitMessage(value){let text=String(value||'').replace(/(?:mongodb(?:\+srv)?|https?):\/\/[^\s]+/gi,'[URI]').replace(/eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/g,'[JWT]');return /password|secret|credential|connectionstring|refresh.?token/i.test(text)?'Sensitive detail withheld':text.slice(0,320);}
   stage='Real place catalogue';const [catalogueReply,catalogue]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/places/nearby'),page.evaluate(origin=>window.oasisClient.places.nearby({category:'Mountain',...origin}),process.env.OASIS_STARTUP_ISOLATED_CATALOGUE==='true'?{latitude:47.15,longitude:9.56}:{latitude:46.98,longitude:8.25})]);
   const catalogueRaw=await catalogueReply.json();
   const catalogueMessage=String(catalogueRaw.message||'');
   const catalogueUpstreamStatus=catalogueMessage.match(/response status code does not indicate success:\s*([45][0-9]{2})\b/i)?.[1];
   const catalogueFailure=catalogueRaw.isError===true
    ? (catalogueUpstreamStatus ? 'upstream-http' : /did not complete its query/i.test(catalogueMessage) ? 'incomplete-query' : /timeout|timed out|canceled/i.test(catalogueMessage) ? 'timeout-or-cancellation' : 'unclassified')
    : null;
   httpFacts.push({path:'/api/places/nearby',status:catalogueReply.status(),isError:catalogueRaw.isError===true,catalogueFailure,...(catalogueUpstreamStatus?{upstreamStatus:Number(catalogueUpstreamStatus)}:{})});assert.equal(catalogueReply.status(),200);
   assert.equal(catalogueRaw.isError,false);
   assert.equal(catalogue.isError,false);assert.ok(Array.isArray(catalogue.result));
   const point=catalogue.result.find(row=>row.source==='OpenStreetMap'&&String(row.id).startsWith('osm:node:')&&Number.isFinite(row.latitude)&&Number.isFinite(row.longitude));
   assert.ok(point,'The real catalogue must supply a point venue; no synthetic place substitution');mapPlaceId=point.id;
   if(process.env.OASIS_STARTUP_PLACES_MCP_URL){
    stage='Shipping WEB6 Places MCP operations';
    const {qualifyMcpPlaces}=require(path.join(process.env.RUNNER_TEMP,'places-mcp-probe.cjs'));
    const id=await qualifyMcpPlaces(process.env.OASIS_STARTUP_PLACES_MCP_URL,ownedToken,point);
    const rest=await page.evaluate(()=>window.oasisClient.places.visits({offset:0,limit:1}));
    assert.equal(rest.isError,false);assert.equal(rest.result.total,1);
    assert.deepEqual(rest.result.items.map(row=>row.id),[id]);
    console.log('PORTAL_STARTUP_BROWSER_PROOF: shipping WEB6 MCP Places calls and independent WEB4 REST readback.');
    return;
   }
   if(process.env.OASIS_STARTUP_PLACES_GRAPHQL==='true'){
    stage='Authenticated GraphQL place operations';
    const billing=process.env.OASIS_STARTUP_PLACES_GRAPHQL_BILLING==='true';
    const operationIds={};
    const anonymous=await context.request.get(proxyOrigin+'/graphql',{params:{query:'query {placesNearby(category:"Mountain",latitude:47.15,longitude:9.56) {isError}}'}});
    const denied=await anonymous.json();
    assert.equal(anonymous.status(),200);
    assert.equal(denied.errors?.[0]?.extensions?.code,'AUTH_NOT_AUTHENTICATED');
    assert.equal(denied.data?.placesNearby??null,null);
    const selection='{isError isWarning message json}';
    async function graph(field,query){
     const operation=require('node:crypto').randomUUID();
     const endpoint=proxyOrigin+'/graphql';
     const authorization={Authorization:'Bearer '+ownedToken};
     const useGet=field==='placesNearby'&&!billing;
     const response=useGet
      ? await context.request.get(endpoint,{headers:authorization,params:{query}})
      : await context.request.post(endpoint,{headers:{...authorization,'Idempotency-Key':operation,'X-COSMIC-Operation-Id':operation},data:{query}});
     const envelope=await response.json(),payload=envelope.data?.[field];
     const code=typeof envelope.code==='string'&&/^[A-Z_0-9]{1,80}$/.test(envelope.code)?envelope.code:undefined;
     httpFacts.push({path:'/graphql',status:response.status(),isError:!response.ok()||Boolean(envelope.errors?.length||payload?.isError),errorCode:code,routingMessage:safeVisitMessage(envelope.errors?.[0]?.message||payload?.message||envelope.message)});
     assert.equal(response.status(),200);assert.ok(!envelope.errors?.length);assert.equal(payload?.isError,false);assert.equal(payload.isWarning,false);
     if(billing){
      assert.equal(response.headers()['x-oasis-usage-settlement'],'settled');
      const usageId=response.headers()['x-oasis-operation-id'];
      assert.match(usageId,/^[a-f0-9-]{36}$/);
      operationIds[field]=usageId;
     }
     return JSON.parse(payload.json);
    }
    const nearby=await graph('placesNearby','query {placesNearby(category:"Mountain",latitude:47.15,longitude:9.56) '+selection+'}');
    assert.ok(nearby.some(row=>row.id===point.id));
    const quoted=JSON.stringify;
    const args='id:'+quoted(require('node:crypto').randomUUID())+',observedUtc:'+quoted(new Date().toISOString())+',placeId:'+quoted(point.id)+',latitude:'+point.latitude+',longitude:'+point.longitude+',sourceApp:"GraphQL CI"';
    const observed=await graph('observePlace','mutation {observePlace('+args+') '+selection+'}');
    assert.equal(observed.oApp,'GraphQL CI');assert.equal(observed.placeId,point.id);assert.equal(observed.karma,100);
    const active=await graph('placesPresence','query {placesPresence '+selection+'}');
    assert.deepEqual(active.map(row=>row.id),[observed.id]);
    const history=await graph('placesVisits','query {placesVisits(offset:0,limit:1) '+selection+'}');
    assert.equal(history.total,1);assert.deepEqual(history.items.map(row=>row.id),[observed.id]);
    const rest=await page.evaluate(()=>window.oasisClient.places.visits({offset:0,limit:1}));
    assert.equal(rest.isError,false);assert.deepEqual(rest.result.items.map(row=>row.id),[observed.id]);
    if(billing){
     stage='GraphQL mixed catalogue and measured storage settlement';
     const mixed=await graph('placesPresence','query {placesNearby(category:"Mountain",latitude:47.15,longitude:9.56) '+selection+' placesPresence '+selection+'}');
     assert.deepEqual(mixed.map(row=>row.id),[observed.id]);
     console.log('PORTAL_STARTUP_GRAPHQL_BILLING_IDS:'+JSON.stringify([operationIds.placesNearby,operationIds.observePlace,operationIds.placesPresence]));
     console.log('PORTAL_STARTUP_BROWSER_PROOF: GraphQL catalogue POST and mixed storage settlement.');
     return;
    }
    stage='Authenticated gRPC place operations';
    const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
    const apiState=JSON.parse(execFileSync('docker',['inspect',owner+'_api'],{encoding:'utf8',timeout:15000}))[0];
    assert.equal(apiState.Config.Labels['oasis.startup.owner'],owner);
    const grpcUrl=new URL(process.env.OASIS_STARTUP_MAP_GRPC_URL);
    assert.equal(grpcUrl.origin,'http://'+apiState.NetworkSettings.Networks[owner+'_net'].IPAddress+':5002');
    const probe=await fs.realpath(process.env.OASIS_STARTUP_MAP_GRPC_PROBE);
    assert.equal(probe,path.join(process.env.RUNNER_TEMP,'oasis-map-search-owned','probe','MapSearchTransportProbe.dll'));
    let native;
    try {
     native=execFileSync('dotnet',[probe],{input:JSON.stringify({address:grpcUrl.href,bearer:ownedToken,placeId:point.id,latitude:point.latitude,longitude:point.longitude,recordId:observed.id,query:'',noMatchQuery:''}),encoding:'utf8',timeout:120000,stdio:['pipe','pipe','pipe']});
    } catch (error) {
     const reason=String(error.stderr||'').match(/MAP_SEARCH_GRPC_FAILURE:([^\r\n]*)/);
     httpFacts.push({path:'/oasis.web4.PlacesService',status:0,isError:true,routingMessage:safeVisitMessage(reason?.[1]||'Native client failed')});
     throw new Error('Private gRPC place probe failed');
    }
    const returned=native.match(/PLACES_GRPC_PROOF:([a-f0-9-]{36})/)?.[1];
    assert.ok(returned);assert.notEqual(returned,observed.id);
    const afterGrpc=await page.evaluate(()=>window.oasisClient.places.visits({offset:0,limit:2}));
    assert.equal(afterGrpc.isError,false);assert.equal(afterGrpc.result.total,2);
    assert.deepEqual(afterGrpc.result.items.map(row=>row.id).sort(),[observed.id,returned].sort());
    console.log('PORTAL_STARTUP_BROWSER_PROOF: authenticated GraphQL and gRPC place operations with independent REST readback.');
    return;
   }
   const before=await page.evaluate(id=>window.oasisClient.http.get('api/karma/get-karma-stats/'+id),account.avatar.id);
   assert.equal(before.isError,false);mapKarmaBefore=before.result.totalKarma;assert.ok(Number.isSafeInteger(mapKarmaBefore));
   async function observe(sourceApp,latitude,longitude){
    expectedPlaceObservation={id:require('node:crypto').randomUUID(),placeId:point.id,latitude,longitude,observedUtc:new Date().toISOString(),sourceApp};
    const [reply,normalized]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/places/observe'&&r.request().method()==='POST'),page.evaluate(body=>window.oasisClient.places.observe(body),expectedPlaceObservation)]);
    const raw=await reply.json();httpFacts.push({path:'/api/places/observe',status:reply.status(),isError:raw.isError===true,routingMessage:safeVisitMessage(raw.message)});
    assert.equal(reply.status(),200);assert.equal(normalized.isError,false);assert.equal(raw.isError,false);assert.notEqual(raw.isWarning,true,'Visit and avatar audit must both acknowledge');
    expectedPlaceObservation=null;return raw.result;
   }
   stage='Our World compatible real observation';const first=await observe('Our World',point.latitude,point.longitude);
   assert.equal(first.oApp,'Our World');assert.equal(first.placeId,point.id);assert.equal(first.karma,100);assert.equal(first.firstVisit,true);mapVisitIds.push(first.id);
   stage='Real place departure';const departure=await observe('Our World',point.latitude+0.02,point.longitude);assert.ok(departure==null);
   stage='Other app real return observation';const second=await observe('Shared Places CI',point.latitude,point.longitude);
   assert.equal(second.oApp,'Shared Places CI');assert.equal(second.placeId,point.id);assert.equal(second.karma,50);assert.equal(second.firstVisit,false);mapVisitIds.push(second.id);
   assert.equal(placeObservationCount,3);assert.equal(new Set(mapVisitIds).size,2);
   if(process.env.OASIS_STARTUP_PLACES_OLDER==='true'){
    stage='Record the remaining actual native Place Visits on the owned fixture';
    for(let index=2;index<51;index++){
     const left=await observe('Shared Places CI',point.latitude+0.02,point.longitude);
     assert.ok(left==null);
     const returned=await observe('Shared Places CI',point.latitude,point.longitude);
     assert.ok(returned?.id);
     mapVisitIds.push(returned.id);
    }
    assert.equal(placeObservationCount,101);
    assert.equal(new Set(mapVisitIds).size,51);
    const oldest=await page.evaluate(()=>window.oasisClient.places.visits({offset:50,limit:50}));
    assert.equal(oldest.isError,false);
    assert.deepEqual(oldest.result.items.map(row=>row.id),[first.id]);
   }else{

   stage='Cross app native visit readback';const visits=await page.evaluate(()=>window.oasisClient.places.visits({offset:0,limit:50}));
   assert.equal(visits.isError,false);assert.equal(visits.result.total,2);assert.deepEqual(visits.result.items.map(row=>row.oApp).sort(),['Our World','Shared Places CI']);
   assert.deepEqual(visits.result.items.map(row=>row.id).sort(),mapVisitIds.slice().sort());
   const after=await page.evaluate(id=>window.oasisClient.http.get('api/karma/get-karma-stats/'+id),account.avatar.id);
   assert.equal(after.isError,false);assert.equal(after.result.totalKarma,mapKarmaBefore+150);
   stage='Independent avatar audit readback';
   const audit=await page.evaluate(id=>window.oasisClient.http.get('api/karma/get-karma-akashic-records-for-avatar/'+id),account.avatar.id);
   assert.equal(audit.isError,false);assert.ok(Array.isArray(audit.result));
   for(const [index,label,amount,total] of [[0,'Our World',100,100],[1,'Shared Places CI',50,150]]){
    const marker=' [place-visit:'+mapVisitIds[index]+']';
    const entries=audit.result.filter(entry=>entry.karmaSourceDesc?.endsWith(marker));
    assert.equal(entries.length,1);assert.equal(entries[0].karma,amount);
    assert.equal(entries[0].karmaSourceTitle,label+' \u2014 Places');assert.equal(entries[0].totalKarma,mapKarmaBefore+total);
   }
   }
  }
  if(popupGroup==='web5-depth'){
   stage='Catalogue create actual OAPP graph';const operationId=require('node:crypto').randomUUID();
   const rootId=require('node:crypto').randomUUID(),child={id:require('node:crypto').randomUUID(),parentHolonId:rootId,holonType:'Holon',name:'Owned catalogue child',description:'Actual selected descendant'};
   const native=await context.request.post(proxy5Origin+'/api/oapps',{headers:{Authorization:'Bearer '+ownedToken,'X-COSMIC-Operation-Id':operationId,'Idempotency-Key':operationId},data:{id:rootId,name:catalogueName,description:'Owned populated depth proof',holonType:'OAPP',oappType:'GeneratedCodeOnly',children:[child]}});
   const created=await native.json();httpFacts.push({path:'/api/oapps',status:native.status(),isError:created.isError});assert.equal(native.status(),200);assert.equal(created.isError,false);catalogueAppId=created.result.id;catalogueIdentity=created.result.starnetdna.id;assert.equal(created.result.starnetdna.starnetCategory,'GeneratedCodeOnly','OAPP category is not the general record kind');assert.match(catalogueAppId,/^[0-9a-f-]{36}$/i);assert.match(catalogueIdentity,/^[0-9a-f-]{36}$/i);
   assert.equal(catalogueAppId,rootId,'Typed graph root identity retained');
   assert.ok(Array.isArray(created.result.children)&&created.result.children.some(row=>row.id===child.id),'Graph acknowledgement includes selected child');
   stage='Catalogue native depth comparison';
   for(const deep of [false,true]){
    stage=deep?'Catalogue native deep read':'Catalogue native shallow read';
    const reply=await context.request.get(proxy5Origin+'/api/oapps'+(deep?'?loadChildren=true':''),{headers:{Authorization:'Bearer '+ownedToken}});const body=await reply.json();const app=Array.isArray(body.result)?body.result.find(row=>row.id===catalogueAppId):null;
    httpFacts.push({path:'/api/oapps',status:reply.status(),isError:body.isError===true,resultShape:Array.isArray(body.result)?'array':typeof body.result,resultCount:Array.isArray(body.result)?body.result.length:0,oappShape:{loadChildren:deep,rootPresent:!!app,childrenArray:Array.isArray(app?.children),childPresent:Array.isArray(app?.children)&&app.children.some(row=>row.id===child.id),childCount:Array.isArray(app?.children)?app.children.length:0}});
    assert.equal(reply.status(),200);assert.equal(body.isError,false);assert.ok(Array.isArray(body.result));assert.ok(app);assert.ok(Array.isArray(app.children));assert.equal(app.children.some(row=>row.id===child.id),deep,'Actual descendant loading matches explicit request');
   }
  }

  if(selectedPopups.length){
   const outcomes=[];
   async function checkPopup(name,closeSelector,work){
    if(!selectedPopups.includes(name))return;
    let passed=false,closePassed=true,observedStage=name;
    try{await work();passed=true;observedStage=stage;}
    catch(error){observedStage=stage;const location=String(error.stack||'').match(/portal-startup-browser\.cjs:(\d+):/);console.error('PORTAL_STARTUP_POPUP_FAILURE:'+JSON.stringify({name,stage,errorType:['AssertionError','TimeoutError','TypeError','Error'].includes(error.name)?error.name:'Error',sourceLine:location?Number(location[1]):0}));if(name==='MapRenderer'){
     const rendererState=await page.evaluate(()=>({rendererStatus:document.getElementById('map-renderer-status')?.textContent||'',mapPresent:!!window.__ownedRealMap,glContext:!!window.__ownedRealMap?.getCanvas()?.getContext('webgl2')})).catch(()=>({rendererStatus:'Unavailable',mapPresent:false,glContext:false}));
     function safeRendererText(value){let text=String(value||'').split('\n')[0].replace(/(?:https?|mongodb(?:\+srv)?):\/\/[^\s]+/gi,'[URI]').replace(/eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/g,'[JWT]');return /password|secret|credential|connectionstring|refresh.?token/i.test(text)?'Sensitive detail withheld':text.slice(0,320);}
     console.error('PORTAL_STARTUP_RENDERER_FAILURE:'+JSON.stringify({stage,errorType:['AssertionError','TimeoutError','TypeError','Error'].includes(error.name)?error.name:'Error',sourceLine:location?Number(location[1]):0,message:safeRendererText(error.message),rendererStatus:safeRendererText(rendererState.rendererStatus),mapPresent:rendererState.mapPresent,glContext:rendererState.glContext,blockedAssetCount:otherServices.filter(row=>row.includes('unpkg.com')).length}));
    }if(name==='Clan'){
     const state=await page.evaluate(()=>({status:document.getElementById('clan-status')?.textContent||'',nameLength:document.getElementById('clan-create-name')?.value.length||0,buttonDisabled:document.getElementById('clan-create-btn')?.disabled===true,activeTab:document.querySelector('#clan-modal-block .map-tab.is-active')?.dataset.tab||'unknown',
      formOwner:document.getElementById('clan-create-btn')?.form?.id||'none',
      formValid:document.getElementById('clan-create-form')?.matches(':valid')===true,
      invalidFields:Array.from(document.getElementById('clan-create-form')?.querySelectorAll(':invalid')||[]).map(node=>node.id),
      bound:document.getElementById('clan-modal-block')?.dataset.clanBound==='true',
      hit:(()=>{const button=document.getElementById('clan-create-btn'),rect=button?.getBoundingClientRect(),hit=rect&&document.elementFromPoint(rect.left+rect.width/2,rect.top+rect.height/2);return hit?{tag:hit.tagName,id:hit.id,classes:String(hit.className).slice(0,120)}:null;})()})).catch(()=>({unavailable:true}));
     if(state.status){state.status=state.status.replace(/(?:https?|mongodb(?:\+srv)?):\/\/[^\s]+/gi,'[URI]').replace(/eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/g,'[JWT]').slice(0,320);if(/password|secret|credential|connectionstring|refresh.?token/i.test(state.status))state.status='Sensitive detail withheld';}
     const match=String(error.stack||'').match(/portal-startup-browser\.cjs:(\d+):/);state.errorType=['AssertionError','TimeoutError','TypeError','Error'].includes(error.name)?error.name:'Error';state.sourceLine=match?Number(match[1]):0;state.operation=String(error.message||'').startsWith('page.waitForResponse')?'response':String(error.message||'').startsWith('locator.click')?'click':'other';
     console.error('PORTAL_STARTUP_CLAN_FAILURE:'+JSON.stringify(state));
    }}
    try{
     if(await page.locator(closeSelector).isVisible()){
      await page.locator(closeSelector).click();await page.waitForURL(url=>url.pathname==='/portal.html');
     }
    }catch(error){console.error('PORTAL_STARTUP_POPUP_CLOSE_FAILURE:'+JSON.stringify({name,errorType:error.name,path:new URL(page.url()).pathname}));closePassed=false;passed=false;if(observedStage===name)observedStage=name+' close';}
    outcomes.push({name,passed,stage:observedStage,closePassed});
   }
   await checkPopup('EggQuests','#eggs-modal-close-btn',async()=>{
    stage='Egg quest native persisted writers';const proof=ownedEggNative('quests');
    assert.equal(proof.activeQuests,1);assert.equal(proof.leaderboardRows,1);assert.equal(proof.score,75);
    stage='Egg quest current persisted tab';
    const quests=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/eggs/get-current-egg-quests');
    const grouped=popupGroup==='eggs-grouped-quests';
    if(grouped)await openSidebarLink(['World','Eggs'],'Egg Quests',true);
    else await page.evaluate(()=>window.openEggsModal('quests'));
    const response=await quests,body=await response.json();
    assert.equal(response.status(),200);assert.equal(body.isError,false);assert.equal(body.result.length,1);assert.equal(body.result[0].id,proof.questId);assert.equal(body.result[0].avatarId,account.avatar.id);assert.equal(body.result[0].isActive,true);
    await page.waitForFunction(()=>document.getElementById('eggs-quests-list').textContent.includes('Owned persisted egg quest'));
    assert.equal(await page.locator('#eggs-quests-list .egg-quest-item').count(),1);
    assert.ok((await page.locator('#eggs-quests-list').textContent()).includes('1 / 3 steps'));assert.ok(!(await page.locator('#eggs-quests-list').textContent()).includes('Inactive owned egg quest'));
    stage='Egg quest leaderboard persisted read';
    const leaders=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/eggs/get-current-egg-quest-leader-board');
    if(grouped){
     const modal=page.locator('#eggs-modal-block');
     await modal.locator('#eggs-modal-close-btn').click();
     await modal.waitFor({state:'hidden'});
     stage='Read the persisted leaderboard through the grouped menu';
     await openSidebarLink(['World','Eggs'],'Egg Leaderboard',true);
    }else await page.locator('#eggs-modal-block .eggs-tab[data-tab="leaderboard"]').click();
    const leadersResponse=await leaders,leaderboard=await leadersResponse.json();
    assert.equal(leadersResponse.status(),200);assert.equal(leaderboard.isError,false);assert.equal(leaderboard.result.length,1);assert.equal(leaderboard.result[0].avatarId,account.avatar.id);assert.equal(leaderboard.result[0].score,75);assert.equal(leaderboard.result[0].rank,1);
    await page.waitForFunction(name=>document.getElementById('eggs-leaderboard-list').textContent.includes(name),account.username);
    assert.equal(await page.locator('#eggs-leaderboard-list tbody tr').count(),1);assert.equal(await page.locator('#eggs-leaderboard-list tbody tr td').last().textContent(),'75');
   });
   await checkPopup('EggsPopulated','#eggs-modal-close-btn',async()=>{
    stage='Eggs real discovery';
    ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
    const headers=()=>({Authorization:'Bearer '+ownedToken,'Idempotency-Key':require('node:crypto').randomUUID(),'Content-Type':'application/json'});
    const location=require('node:crypto').randomUUID();
    const discovered=await context.request.post(proxyOrigin+'/api/eggs/discover?'+new URLSearchParams({name:'Owned collectible egg',locationId:location,locationName:'Owned isolated nature area',discoveryMethod:'Exploration'}),{headers:headers(),data:JSON.stringify('Dragon')});
    const discovery=await discovered.json();assert.equal(discovered.status(),200);assert.equal(discovery.isError,false);assert.equal(discovery.isSaved,true);
    const collectible=discovery.result;assert.equal(collectible.avatarId,account.avatar.id);assert.equal(collectible.isHatchable,false);assert.equal(collectible.isHatched,false);
    stage='Eggs collectible native refusal';
    const refused=await context.request.post(proxyOrigin+'/api/eggs/hatch/'+collectible.id,{headers:headers()});const denied=await refused.json();
    assert.equal(denied.isError,true);assert.equal(denied.errorCode,'EGG_NOT_HATCHABLE');assert.ok(denied.result==null);
    stage='Eggs real hatchable record';const hatchedId=ownedEggNative('seed').id;eggHatchId=hatchedId;assert.match(hatchedId,/^[0-9a-f-]{36}$/i);
    await page.evaluate(()=>window.openEggsModal());
    const button=page.locator('[data-egg-id="'+hatchedId+'"]');await button.waitFor({state:'visible'});
    assert.equal(await page.locator('#eggs-my-grid .egg-card').count(),2);assert.equal(await page.locator('[data-egg-id="'+collectible.id+'"]').count(),0);
    stage='Eggs acknowledged UI hatch';const hatch=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/eggs/hatch/'+hatchedId&&r.request().method()==='POST');
    await button.click();const reply=await hatch,body=await reply.json();assert.equal(reply.status(),200);assert.equal(body.isError,false);assert.equal(body.isSaved,true);assert.equal(body.result.isHatched,true);
    await page.waitForFunction(()=>document.getElementById('eggs-status').textContent==='Egg hatch saved.'&&document.querySelectorAll('#eggs-my-grid .egg-card--hatched').length===1);
    assert.equal(ownedEggNative('verify',hatchedId).id,hatchedId);assert.equal(eggHatches,1);
    stage='Eggs all populated tab';await page.locator('#eggs-modal-block .eggs-tab[data-tab="all"]').click();
    await page.waitForFunction(()=>document.querySelectorAll('#eggs-all-grid .egg-card').length===2);
    stage='Eggs real corrupt-read error';assert.equal(ownedEggNative('corrupt',hatchedId).id,hatchedId);
    const failed=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/eggs/get-all-eggs');await page.locator('#eggs-refresh-btn').click();
    const raw=await(await failed).json();assert.equal(raw.isError,true);assert.ok(raw.result==null,'Invalid persisted native collection cannot become a successful empty list');
    await page.waitForFunction(()=>document.getElementById('eggs-status').classList.contains('eggs-status--error')&&!document.getElementById('eggs-status').hidden);
    assert.equal(await page.locator('#eggs-all-grid .egg-card').count(),0);
   });
   await checkPopup('ActivityPopulated','#activity-feed-modal-close-btn',async()=>{
    stage='Open direct Activity Feed with the persisted signed records';
    await visitSignedInRoute('/activity-feed');
    await page.waitForFunction(()=>document.getElementById('activity-feed-status')?.textContent==='3 recent events');
    assert.equal(await page.locator('#activity-feed-list .afeed-row').count(),3);
    assert.ok((await page.locator('#activity-feed-list').textContent()).includes('Owned negative activity'));
    const values=await page.locator('#activity-feed-list .afeed-karma').allTextContents();assert.equal(values.filter(v=>v.startsWith('+')).length,2);assert.equal(values.filter(v=>v.startsWith('-')).length,1);
    stage='Activity type and source filters';await page.locator('#activity-feed-type-sel').selectOption('PickupLitter');assert.equal(await page.locator('#activity-feed-list .afeed-row').count(),1);
    await page.locator('#activity-feed-search').fill('no owned match');assert.equal(await page.locator('#activity-feed-list').textContent(),'No activity matches these filters.');
    await page.locator('#activity-feed-search').fill('Owned litter cleanup');assert.equal(await page.locator('#activity-feed-list .afeed-row').count(),1);
    stage='Activity bounded refresh and live close';const refreshed=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/karma/activity');await page.locator('#activity-feed-refresh-btn').click();assert.equal((await refreshed).status(),200);
    await page.waitForFunction(()=>document.getElementById('activity-feed-status').textContent==='3 recent events');
    const live=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/karma/activity');await page.locator('#activity-feed-live-btn').click();assert.equal((await live).status(),200);
    assert.equal(await page.locator('#activity-feed-live-btn').textContent(),'Pause live updates');
    stage='Pause live updates and dismiss the Activity Feed with Escape';
    await page.locator('#activity-feed-live-btn').click();
    assert.equal(await page.locator('#activity-feed-live-btn').textContent(),'Start live updates');
    await page.keyboard.press('Escape');
    await page.locator('#activity-feed-modal-block').waitFor({state:'hidden'});
   });
   await checkPopup('ProviderActivityPopulated','#chain-explorer-modal-close-btn',async()=>{
    stage='Open direct Provider activity with the persisted records';
    await visitSignedInRoute('/chain-explorer');
    const paginate=popupGroup==='provider-activity-pages';
    await page.waitForFunction(count=>document.getElementById('chain-explorer-status')?.textContent===count+' recent records',paginate?12:3);
    const rows=page.locator('#chain-explorer-tbody tr');
    if(paginate){
     stage='Page through the twelve persisted Provider activity rows';
     assert.equal(await rows.count(),10);
     await page.locator('#chain-explorer-next-btn').click();
     assert.equal(await rows.count(),2);
     await page.locator('#chain-explorer-prev-btn').click();
     assert.equal(await rows.count(),10);
    }else assert.equal(await rows.count(),3);
assert.ok((await page.locator('#chain-explorer-tbody').textContent()).includes('MongoDBOASIS'));
    stage='Provider activity selected source and type';await page.locator('#chain-explorer-provider-select').selectOption('MongoDBOASIS');
    await page.locator('#chain-explorer-filter').fill('Pickup Litter');assert.equal(await page.locator('#chain-explorer-tbody tr').count(),1);assert.ok(!(await page.locator('#chain-explorer-tbody').textContent()).includes('No matching'));
    await page.locator('#chain-explorer-filter').fill('no owned match');assert.ok((await page.locator('#chain-explorer-tbody').textContent()).includes('No matching recorded activity.'));
    await page.locator('#chain-explorer-filter').fill('');const refreshed=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/karma/activity');await page.locator('#chain-explorer-refresh-btn').click();assert.equal((await refreshed).status(),200);
    await page.waitForFunction(count=>document.getElementById('chain-explorer-status')?.textContent===count+' recent records',paginate?12:3);
    assert.equal(await rows.count(),paginate?10:3);
    if(paginate){
     stage='Dismiss Provider activity after native refresh with Escape';
     await page.keyboard.press('Escape');
     await page.locator('#chain-explorer-modal-block').waitFor({state:'hidden'});
    }
   });
   if(popupGroup==='activity-populated')assert.equal(await page.locator('#activity-feed-live-btn').textContent(),'Start live updates');
   await checkPopup('CelestialPopulated','#celestial-map-modal-close-btn',async()=>{
    ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
    const headers=()=>({Authorization:'Bearer '+ownedToken,'Idempotency-Key':require('node:crypto').randomUUID(),'Content-Type':'application/json'});
    const bodyIdentity=require('node:crypto').randomUUID(),spaceIdentity=require('node:crypto').randomUUID();
    stage='Celestial actual typed creation';
    const createdSpace=await context.request.post(proxy5Origin+'/api/celestialspaces',{headers:headers(),data:{name:'Owned celestial space',description:'Actual stored space selection',celestialSpaceType:'SolarSystem',celestialSpaceId:spaceIdentity}});
    const space=await createdSpace.json();httpFacts.push({path:'/api/celestialspaces',status:createdSpace.status(),isError:space.isError===true});assert.equal(createdSpace.status(),200);assert.equal(space.isError,false);assert.ok(space.result.id);
    const createdBody=await context.request.post(proxy5Origin+'/api/celestialbodies',{headers:headers(),data:{name:'Owned celestial planet',description:'Actual stored body selection',celestialBodyType:'Planet',celestialBodyId:bodyIdentity,parentCelestialSpaceId:spaceIdentity}});
    const body=await createdBody.json();httpFacts.push({path:'/api/celestialbodies',status:createdBody.status(),isError:body.isError===true});assert.equal(createdBody.status(),200);assert.equal(body.isError,false);assert.ok(body.result.id);
    stage='Celestial independent persisted identities';
    const storedSpaces=await context.request.get(proxy5Origin+'/api/celestialspaces',{headers:headers()}),spaces=await storedSpaces.json();
    const storedBodies=await context.request.get(proxy5Origin+'/api/celestialbodies',{headers:headers()}),bodies=await storedBodies.json();
    assert.equal(storedSpaces.status(),200);assert.equal(spaces.isError,false);assert.equal(storedBodies.status(),200);assert.equal(bodies.isError,false);
    const savedSpace=spaces.result.find(row=>row.id===space.result.id),savedBody=bodies.result.find(row=>row.id===body.result.id);
    assert.ok(savedSpace);assert.ok(savedBody);assert.equal(savedSpace.celestialSpaceId,spaceIdentity);assert.equal(savedBody.celestialBodyId,bodyIdentity);assert.equal(savedBody.celestialBodyType,'Planet');assert.equal(savedBody.parentCelestialSpaceId,spaceIdentity);
    if(popupGroup==='web5-grouped-celestial'){
     stage='Open direct Celestial Map and read the saved space and body';
     assert.equal((await page.goto(origin+'/celestial-map',{waitUntil:'domcontentloaded'})).status(),200);
     await page.waitForFunction(()=>document.getElementById('celestial-map-status')?.textContent.startsWith('1 spaces · 1 bodies'));
     const popup=page.locator('#celestial-map-modal-block');
     await popup.getByRole('button',{name:'View body Owned celestial planet',exact:true}).click();
     await popup.locator('#celestial-map-detail-inner').getByText('Actual stored body selection',{exact:false}).waitFor({state:'visible'});
     await popup.locator('#celestial-map-modal-close-btn').click();
     await popup.waitFor({state:'hidden'});
    }
    stage='Open stored celestial space and body from the World menu';
    await openSidebarLink(['World'],'Celestial Map',popupGroup==='web5-grouped-celestial');
    await page.waitForFunction(()=>document.getElementById('celestial-map-status').textContent.startsWith('1 spaces · 1 bodies'));
    const circles=page.locator('#celestial-map-svg circle');assert.equal(await circles.count(),2);
    stage='Celestial space label selection';const spaceControl=page.getByRole('button',{name:'View space Owned celestial space',exact:true});
    assert.equal(await spaceControl.evaluate(node=>{const rect=node.querySelector('circle').getBoundingClientRect();return node.contains(document.elementFromPoint(rect.left+rect.width/2,rect.top+rect.height/2));}),true,'Decorative connectors do not intercept the node centre');await spaceControl.click();assert.ok((await page.locator('#celestial-map-detail-inner').textContent()).includes('Actual stored space selection'));
    stage='Celestial body label selection';await page.getByRole('button',{name:'View body Owned celestial planet',exact:true}).click();assert.ok((await page.locator('#celestial-map-detail-inner').textContent()).includes('Actual stored body selection'));
    stage='Celestial keyboard selection';await spaceControl.press('Enter');assert.ok((await page.locator('#celestial-map-detail-inner').textContent()).includes('Actual stored space selection'));
    stage='Celestial filter and reset';await page.locator('#celestial-map-filter').fill('Owned celestial planet');assert.equal(await page.locator('#celestial-map-svg circle').count(),2);
    await page.locator('#celestial-map-reset-btn').click();assert.equal(await page.locator('#celestial-map-svg > g').getAttribute('transform'),'translate(0,0) scale(1)');
    if(popupGroup==='web5-grouped-celestial'){
     const popup=page.locator('#celestial-map-modal-block');
     const svg=popup.locator('#celestial-map-svg');
     const transform=svg.locator(':scope > g');
     stage='Hide the exact saved celestial body details';
     await popup.getByRole('button',{name:'View body Owned celestial planet',exact:true}).click();
     await popup.getByRole('button',{name:'Hide details',exact:true}).click();
     await popup.locator('#celestial-map-detail').waitFor({state:'hidden'});
     stage='Pan and zoom the shipping celestial SVG map';
     const box=await svg.boundingBox();
     assert.ok(box&&box.width>100&&box.height>100);
     await page.mouse.move(box.x+28,box.y+28);
     await page.mouse.down();
     await page.mouse.move(box.x+58,box.y+48,{steps:3});
     await page.mouse.up();
     await page.waitForFunction(()=>document.querySelector('#celestial-map-svg > g')?.getAttribute('transform')==='translate(30,20) scale(1)');
     await page.mouse.wheel(0,-120);
     await page.waitForFunction(()=>document.querySelector('#celestial-map-svg > g')?.getAttribute('transform')==='translate(30,20) scale(1.18)');
     stage='Refresh the persisted celestial body from native WEB5';
     const [refreshed]=await Promise.all([
      page.waitForResponse(response=>new URL(response.url()).pathname.toLowerCase()==='/api/celestialbodies'&&response.request().method()==='GET'),
      popup.locator('#celestial-map-refresh-btn').click()
     ]);
     assert.equal(refreshed.status(),200);
     const records=await refreshed.json();
     assert.equal(records.isError,false);
     assert.ok(records.result.some(record=>record.id===savedBody.id));
     await popup.getByRole('button',{name:'View body Owned celestial planet',exact:true}).waitFor({state:'attached'});
     stage='Open Celestial publishing on STARNET and dismiss with Escape';
     await verifyPublicTab('https://starnet.oasisomniverse.one/#holons',()=>popup.getByRole('link',{name:'Celestial publishing on STARNET',exact:true}).click());
     await page.keyboard.press('Escape');
     await popup.waitFor({state:'hidden'});
     await page.waitForURL(origin+'/portal.html');
    }

   });
   await checkPopup('CompetitionPopulated','#competition-close-btn',async()=>{
    stage='Competition real earned score';
    ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
    const headers=()=>({Authorization:'Bearer '+ownedToken,'Idempotency-Key':require('node:crypto').randomUUID(),'Content-Type':'application/json'});
    const earned=await context.request.post(proxyOrigin+'/api/eggs/discover?'+new URLSearchParams({name:'Owned competition egg',locationId:require('node:crypto').randomUUID(),locationName:'Owned isolated trail',discoveryMethod:'Exploration'}),{headers:headers(),data:JSON.stringify('Dragon')});
    const discovery=await earned.json();assert.equal(earned.status(),200);assert.equal(discovery.isError,false);assert.equal(discovery.isSaved,true);
    stage='Competition real Wizard publication';
    const compOwner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;assert.match(compOwner,/^oasis_startup_[0-9]+_[0-9]+$/);const digest=require('node:crypto').createHash('sha256').update(compOwner+'_competition_tournament').digest('hex').slice(0,32);competitionTournamentId=[digest.slice(0,8),digest.slice(8,12),digest.slice(12,16),digest.slice(16,20),digest.slice(20)].join('-');const now=Date.now(),iso=delta=>new Date(now+delta).toISOString();
    const tournament={id:competitionTournamentId,name:'Owned Egg Tournament',description:'Owned registration journey',competitionType:'EggCollection',status:'Registration',startDate:iso(3600000),endDate:iso(7200000),registrationStart:iso(-3600000),registrationEnd:iso(1800000),maxParticipants:2,participants:[]};
    const published=await context.request.put(proxy5Origin+'/api/competition/tournaments',{headers:headers(),data:tournament});const saved=await published.json();
    assert.equal(published.status(),200);assert.equal(saved.isError,false);assert.equal(saved.isSaved,true);assert.equal(saved.result.id,competitionTournamentId);
    stage='Open Competition from the Dashboard rank card';
    await page.locator('#dashboard #dash-card-rank').click();
    await page.locator('#competition-modal-block').waitFor({state:'visible'});
    stage='Competition populated selected filter';
    await page.locator('#comp-type-sel').selectOption('EggCollection');
    await page.waitForFunction(()=>document.getElementById('comp-stat-rank').textContent==='#1'&&document.getElementById('comp-stat-tournaments').textContent==='1');
    await page.waitForFunction(()=>document.getElementById('comp-leaderboard-list').textContent.includes(' pts'));
    assert.ok((await page.locator('#comp-leaderboard-list').textContent()).includes('You ('));
    stage='Competition stored rank detail';await page.locator('#competition-modal-block .map-tab[data-tab="myrank"]').click();
    await page.waitForFunction(()=>document.getElementById('comp-myrank-panel').textContent.includes('Points')&&!document.getElementById('comp-myrank-panel').textContent.includes('Loading'));
    stage='Competition actual join';await page.locator('#competition-modal-block .map-tab[data-tab="tournaments"]').click();
    const join=page.locator('[data-join-tournament="'+competitionTournamentId+'"]');await join.waitFor({state:'visible'});
    const registered=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/competition/tournaments/'+competitionTournamentId+'/join');await join.click();const registeredReply=await registered,joined=await registeredReply.json();
    assert.equal(registeredReply.status(),200);assert.equal(joined.isError,false);assert.equal(joined.result,true);
    await page.waitForFunction(()=>document.getElementById('comp-tournaments-list').textContent.includes('Registered'));
    const read=await context.request.get(proxy5Origin+'/api/competition/tournaments?competitionType=EggCollection',{headers:headers()}),readback=await read.json();assert.equal(read.status(),200);assert.equal(readback.isError,false);
    const stored=readback.result.find(row=>row.id===competitionTournamentId);assert.equal(stored.currentParticipants,1);assert.equal(stored.participants.filter(row=>row.avatarId===account.avatar.id).length,1);assert.equal(competitionJoins,1);
    stage='Competition filtered headers refresh';await page.locator('#comp-type-sel').selectOption('Karma');
    await page.waitForFunction(()=>document.getElementById('comp-stat-rank').textContent==='—'&&document.getElementById('comp-stat-tournaments').textContent==='0');
    await page.locator('#comp-type-sel').selectOption('EggCollection');
    await page.waitForFunction(()=>document.getElementById('comp-stat-rank').textContent==='#1'&&document.getElementById('comp-stat-tournaments').textContent==='1'&&document.getElementById('comp-tournaments-list').textContent.includes('Registered'));
    stage='Competition bounded manual summary';const before=reads.filter(r=>r.path==='/api/competition/tournaments').length;
    const tournaments=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/competition/tournaments');const stats=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/competition/stats/EggCollection/Yearly');
    await page.locator('#comp-load-btn').click();assert.equal((await tournaments).status(),200);assert.equal((await stats).status(),200);
    await page.waitForFunction(()=>document.getElementById('comp-tournaments-list').textContent.includes('Registered'));
    assert.equal(reads.filter(r=>r.path==='/api/competition/tournaments').length-before,1,'Selected tournament refresh has no duplicate summary query');
    stage='Open saved Competition rank from the World submenu';
    const competition=page.locator('#competition-modal-block');
    await competition.locator('#competition-close-btn').click();
    await competition.waitFor({state:'hidden'});
    if(popupGroup==='web5-grouped-competition'){
     stage='Open direct Competition and read the saved native rank';
     assert.equal((await page.goto(origin+'/competition',{waitUntil:'domcontentloaded'})).status(),200);
     await competition.locator('#comp-type-sel').selectOption('EggCollection');
     await page.waitForFunction(()=>document.getElementById('comp-stat-rank')?.textContent==='#1');
     await competition.locator('#competition-close-btn').click();
     await competition.waitFor({state:'hidden'});
    }
    await openSidebarLink(['World'],'Competition',popupGroup==='web5-grouped-competition');
    await competition.locator('#comp-type-sel').selectOption('EggCollection');
    await page.waitForFunction(()=>document.getElementById('comp-stat-rank').textContent==='#1'&&document.getElementById('comp-stat-tournaments').textContent==='1');
    stage='Change Competition season and render the native monthly leaderboard';
    const [monthly]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname==='/api/competition/leaderboard/EggCollection/Monthly'&&r.request().method()==='GET'),
     competition.locator('#comp-season-sel').selectOption('Monthly')
    ]);
    assert.equal(monthly.status(),200);
    const monthlyBody=await monthly.json();
    assert.equal(monthlyBody.isError,false);
    assert.ok(Array.isArray(monthlyBody.result));
    if(monthlyBody.result.length){
     await page.waitForFunction(count=>document.querySelectorAll('#comp-leaderboard-list .modal-item-row').length===count,monthlyBody.result.length);
    }else await competition.getByText('No ranked entries for this competition and season.',{exact:true}).waitFor({state:'visible'});
    stage='Dismiss Competition by Escape';
    await page.keyboard.press('Escape');
    await competition.waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');


   });
   await checkPopup('ProviderHealth','#provider-health-modal-close-btn',async()=>{
    stage='Health actual endpoint rendering';
    const first=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/health');
    await page.evaluate(()=>window.openProviderHealthModal());
    const response=await first;assert.equal(response.status(),200);assert.equal((await response.json()).status,'healthy');
    await page.waitForFunction(()=>document.getElementById('ph-last-checked').textContent.startsWith('Last:'));
    assert.equal(await page.locator('#ph-grid .ph-card').count(),7);
    assert.match(await page.locator('#ph-card-0 .ph-badge').textContent(),/^Healthy/);
    assert.match(await page.locator('#ph-card-0 .ph-card-latency').textContent(),/^\d+ ms$/);
    assert.equal(await page.locator('#ph-card-1 .ph-badge').textContent(),'Unavailable');
    assert.equal(await page.locator('#ph-card-2 .ph-badge').textContent(),'Unavailable');
    assert.equal(await page.locator('#ph-grid .ph-card--unsupported').count(),4);
    stage='Health bounded manual refresh';
    const again=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/health');
    await page.locator('#ph-check-btn').click();assert.equal((await again).status(),200);
    await page.waitForFunction(()=>!document.getElementById('ph-check-btn').disabled);
    assert.equal(reads.filter(r=>r.path==='/api/health'&&r.status===200).length,2);
    stage='Start Auto-poll and read the scheduled native health response';
    const poll=page.locator('#ph-poll-btn');
    const next=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/health',{timeout:40000});
    await poll.click();
    assert.match(await poll.textContent(),/Stop auto-poll/);
    const scheduled=await next;
    assert.equal(scheduled.status(),200);
    assert.equal((await scheduled.json()).status,'healthy');
    stage='Stop Auto-poll and verify native requests stop';
    await poll.click();
    assert.match(await poll.textContent(),/Auto-poll \(30s\)/);
    await new Promise(resolve=>setTimeout(resolve,31000));
    assert.equal(reads.filter(r=>r.path==='/api/health'&&r.status===200).length,3);
    stage='Dismiss Provider Health by Escape';
    await page.keyboard.press('Escape');
    await page.locator('#provider-health-modal-block').waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');
   });
   if(popupGroup==='provider-health'){
    assert.ok((await page.locator('#ph-poll-btn').textContent()).includes('Auto-poll (30s)'));
    assert.equal(await page.locator('#ph-check-btn').isDisabled(),false);
    assert.equal(reads.filter(r=>r.path==='/api/health'&&r.status===200).length,3);
   }
   await checkPopup('HolonBrowserPopulated','#holon-browser-modal-close-btn',async()=>{
    stage='Open the persisted Holon from legacy Network Smart Bricks';
    const [catalogue]=await Promise.all([
     page.waitForResponse(response=>new URL(response.url()).pathname==='/api/holons'&&response.request().method()==='GET'),
     openSidebarLink(['Network'],'Smart Bricks',groupedRecords)
    ]);
    assert.equal(catalogue.status(),200);
    const nativeCatalogue=await catalogue.json();
    assert.equal(nativeCatalogue.isError,false);
    const persistedRecord=nativeCatalogue.result.find(item=>item.id===recordStoredId);
    assert.equal(persistedRecord?.name,recordName);
    const row=page.locator('#hbrow-list .hbrow-row').filter({hasText:recordName});await row.waitFor({state:'visible'});
    await row.click();assert.equal(await page.locator('#hbrow-detail-name').textContent(),recordName);
    const detail=await page.locator('#hbrow-detail-fields').textContent();assert.ok(detail.includes(recordStoredId));assert.ok(detail.includes(recordIdentity));
    stage='Record browser local name filter';
    await page.locator('#hbrow-search').fill(recordName);assert.equal(await page.locator('#hbrow-list .hbrow-row').count(),1);
    if(!groupedRecords){
     stage='Return from the exact Holon detail to the catalogue';
     await row.click();
     await page.locator('#hbrow-detail-col').waitFor({state:'hidden'});
     await page.locator('#hbrow-search').fill('');
     for(const [field,source] of [['hbrow-type-sel','holonType'],['hbrow-provider-sel','createdProviderType']]){
      const control=page.locator('#'+field);
      const entry=persistedRecord[source];
      const nativeValue=entry?.name??entry?.value??entry;
      const value=nativeValue!=null?String(nativeValue):source==='createdProviderType'?'Provider not recorded':'';
      stage=source==='createdProviderType'?'Filter exact native Holons by recorded provider availability':'Filter exact native Holons by type';
      assert.ok(value,'The owned native record must contain filter metadata');
      assert.ok(await control.locator('option').evaluateAll((options,expected)=>options.some(option=>option.value===expected),value),'The native category must be offered by its selector');
      await control.selectOption(value);
      assert.equal(await control.inputValue(),value);
      await row.waitFor({state:'visible'});
     }
     stage='Sort the two persisted Holons by name in both directions';
     const order=page.locator('#hbrow-sort-sel'),list=page.locator('#hbrow-list .hbrow-row');
     await order.selectOption('name-asc');
     const asc=await list.allTextContents();
     const first=asc.findIndex(value=>value.includes(recordName)),second=asc.findIndex(value=>value.includes(recordSortName));
     assert.ok(first>=0&&second>first);
     await order.selectOption('name-desc');
     const desc=await list.allTextContents();
     const left=desc.findIndex(value=>value.includes(recordSortName)),right=desc.findIndex(value=>value.includes(recordName));
     assert.ok(left>=0&&right>left);
     stage='Refresh the stored native Holons and dismiss with Escape';
     const [fresh]=await Promise.all([
      page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/holons'&&r.request().method()==='GET'),
      page.locator('#hbrow-refresh-btn').click()
     ]);
     assert.equal(fresh.status(),200);
     const data=await fresh.json();
     assert.equal(data.isError,false);
     assert.ok(data.result.some(item=>item.id===recordStoredId));
     await row.waitFor({state:'visible'});
     await page.keyboard.press('Escape');
     await page.locator('#holon-browser-modal-block').waitFor({state:'hidden'});
     await page.waitForURL(origin+'/portal.html');
    }else{
     stage='Open direct Holon Browser and show the same stored WEB5 identities';
     const browser=page.locator('#holon-browser-modal-block');
     await browser.locator('#holon-browser-modal-close-btn').click();
     await browser.waitFor({state:'hidden'});
     const [directCatalogue]=await Promise.all([
      page.waitForResponse(response=>new URL(response.url()).pathname==='/api/holons'&&response.request().method()==='GET'),
      visitSignedInRoute('/holon-browser')
     ]);
     assert.equal(directCatalogue.status(),200);
     const body=await directCatalogue.json();
     assert.equal(body.isError,false);
     assert.ok(body.result.some(item=>item.id===recordStoredId&&item.starnetdna?.id===recordIdentity));
     await row.click();
     assert.equal(await browser.locator('#hbrow-detail-name').textContent(),recordName);
     const exact=await browser.locator('#hbrow-detail-fields').textContent();
     assert.ok(exact.includes(recordStoredId)&&exact.includes(recordIdentity));
    }

   });
   await checkPopup('RecordSearch','#global-search-modal-close-btn',async()=>{
    stage='Record global Holon search';
    await page.evaluate(()=>window.openGlobalSearchModal());
    await page.locator('.gs-chip[data-type="Holon"]').click();
    const holonReply=page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/holons/search');
    await page.locator('#gs-input').fill(recordName);const holonResponse=await holonReply,holons=await holonResponse.json();
    assert.equal(holonResponse.status(),200);assert.equal(holons.isError,false);assert.ok(holons.result.some(r=>r.id===recordStoredId));
    await page.waitForFunction(name=>document.getElementById('gs-results').textContent.includes(name),recordName);
    stage='Record global OAPP stable identity';
    await page.locator('#gs-input').fill('');await page.locator('.gs-chip[data-type="OAPP"]').click();
    const appReply=page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps/search');
    await page.locator('#gs-input').fill(recordOappName);const appResponse=await appReply,apps=await appResponse.json();
    assert.equal(appResponse.status(),200);assert.equal(apps.isError,false);
    const published=apps.result.find(r=>r.id===recordOappStoredId);assert.ok(published);assert.equal(published.starnetdna.id,recordOappIdentity);
    const result=page.locator('#gs-results .gs-result-row').filter({hasText:recordOappName});await result.waitFor({state:'visible'});
    const detailReply=page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps/'+recordOappIdentity.toLowerCase());
    await result.getByRole('button',{name:'View OAPP',exact:true}).click();
    const detailsResponse=await detailReply,details=await detailsResponse.json();
    assert.equal(detailsResponse.status(),200);assert.equal(details.isError,false);assert.equal(details.result.starnetdna.id,recordOappIdentity);
    await page.waitForFunction(()=>document.getElementById('oapp-launcher-status').textContent==='OAPP details');
    assert.ok((await page.locator('#oapp-store-grid').textContent()).includes(recordOappName));
    assert.ok((await page.locator('#oapp-store-grid').textContent()).includes(recordOappIdentity));
    stage='Record search detail normal close';
    await page.locator('#oapp-launcher-modal-close-btn').click();await page.waitForURL(url=>url.pathname==='/portal.html');
    stage='Open Dashboard OAPPs shortcut and read the owned catalogue';
    const oapps=page.locator('#oapps-modal-block');
    const owned=page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps/load-all-for-avatar'&&r.request().method()==='GET');
    await page.locator('#dashboard button.dash-qa-btn').filter({has:page.getByText('OAPPs',{exact:true})}).click();
    const read=await owned,rawOwned=await read.json(),ownedBody=typeof rawOwned.isError==='boolean'?rawOwned:rawOwned.result;
    assert.equal(read.status(),200);
    assert.equal(ownedBody.isError,false);
    assert.ok(ownedBody.result.some(app=>app.starnetdna?.id===recordOappIdentity));
    await oapps.locator('#oapps-my-list').getByText(recordOappName,{exact:true}).waitFor({state:'visible'});
    await oapps.locator('#oapps-modal-close-btn').click();
    await oapps.waitFor({state:'hidden'});
    await page.waitForURL(url=>url.pathname==='/portal.html');
    stage='Open the persisted OAPP from the World submenu';
    const [sidebarOapps]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps/load-all-for-avatar'&&r.request().method()==='GET'),
     groupedRecords?openSidebarLink(['World','OApps'],'My OAPPs',true):openLegacySidebarLink('World','OApps')
    ]);
    assert.equal(sidebarOapps.status(),200);
    await oapps.locator('#oapps-my-list').getByText(recordOappName,{exact:true}).waitFor({state:'visible'});
    await oapps.locator('#oapps-modal-close-btn').click();
    await oapps.waitFor({state:'hidden'});
    await page.waitForURL(url=>url.pathname==='/portal.html');


    if(groupedRecords){
     stage='Open direct OAPPs and read the saved catalogue item';
     const [directOapps,navigation]=await Promise.all([
      page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps/load-all-for-avatar'&&r.request().method()==='GET'),
      page.goto(origin+'/oapps',{waitUntil:'domcontentloaded'})
     ]);
     assert.equal(navigation.status(),200);
     assert.equal(directOapps.status(),200);
     await oapps.locator('#oapps-my-list').getByText(recordOappName,{exact:true}).waitFor({state:'visible'});
     await oapps.locator('#oapps-modal-close-btn').click();
     await oapps.waitFor({state:'hidden'});
     stage='Read the persisted OAPP from grouped All OAPPs';
     const [allOapps]=await Promise.all([
      page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps'&&r.request().method()==='GET'),
      openSidebarLink(['World','OApps'],'All OAPPs',true)
     ]);
     assert.equal(allOapps.status(),200);
     await oapps.locator('#oapps-all-list').getByText(recordOappName,{exact:true}).waitFor({state:'visible'});
     await oapps.locator('#oapps-modal-close-btn').click();
     await oapps.waitFor({state:'hidden'});
     stage='Find the persisted OAPP from grouped Search OAPPs';
     await openSidebarLink(['World','OApps'],'Search OAPPs',true);
     await oapps.locator('#oapps-search-input').fill(recordOappName);
     const [found]=await Promise.all([
      page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps/search'&&r.request().method()==='GET'),
      oapps.locator('#oapps-search-btn').click()
     ]);
     assert.equal(found.status(),200);
     const foundBody=await found.json();
     assert.equal(foundBody.isError,false);
     assert.ok(foundBody.result.some(app=>app.starnetdna?.id===recordOappIdentity));
     await oapps.locator('#oapps-search-results').getByText(recordOappName,{exact:true}).waitFor({state:'visible'});
     stage='Open and close the stored native OAPP details';
     const card=oapps.locator('#oapps-search-results .oapps-card').filter({hasText:recordOappName});
     const details=card.locator('details'),summary=details.getByText('View details',{exact:true});
     await summary.click();
     await details.getByText(recordOappIdentity,{exact:true}).waitFor({state:'visible'});
     await summary.click();
     assert.equal(await details.getAttribute('open'),null);
     stage='Open the persisted application and the real public publishing guide';
     await verifyPublicTab(origin+'/portal.html',()=>card.getByRole('link',{name:'Open application',exact:true}).click());
     await verifyPublicTab('https://starnet.oasisomniverse.one/#cli',()=>oapps.getByRole('link',{name:'Publish an OAPP with STARNET',exact:true}).click());
     for(const [tab,route,selector] of [
      ['all','/api/oapps','#oapps-all-list'],
      ['my','/api/oapps/load-all-for-avatar','#oapps-my-list']
     ]){
      stage='Open the native '+tab+' OAPPs popup tab';
      const [catalogue]=await Promise.all([
       page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===route&&r.request().method()==='GET'),
       oapps.locator('.oapps-tab[data-tab="'+tab+'"]').click()
      ]);
      assert.equal(catalogue.status(),200);
      await oapps.locator(selector).getByText(recordOappName,{exact:true}).waitFor({state:'visible'});
     }
     stage='Refresh the native My OAPPs list and reread the persisted application';
     const [refresh]=await Promise.all([
      page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps/load-all-for-avatar'&&r.request().method()==='GET'),
      oapps.getByRole('button',{name:'Refresh',exact:true}).click()
     ]);
     assert.equal(refresh.status(),200);
     await oapps.locator('#oapps-my-list').getByText(recordOappName,{exact:true}).waitFor({state:'visible'});
     stage='Open the Search popup tab and dismiss OAPPs by Escape';
     await oapps.locator('.oapps-tab[data-tab="search"]').click();
     await oapps.locator('#oapps-search-input').waitFor({state:'visible'});
     await page.keyboard.press('Escape');
     await oapps.waitFor({state:'hidden'});
    }
   });
   if(['web5-records','web5-grouped-records','web5-search','web5-search-directory'].includes(popupGroup)){
    const searchCases=[
     ['SearchQuests','Quests','/api/quests',{isActive:true}],
     ['SearchCelestialBodies','Celestial Bodies','/api/celestialbodies',{celestialBodyType:'Planet'}],
     ['SearchZomes','Zomes','/api/zomes',{holonType:'STARZome',zomeType:'GameModule'}],
     ['SearchAll','All','/api/holons',{}]
    ];
    const searchEndpoints=['/api/avatar/search-directory','/api/holons/search','/api/oapps/search','/api/quests/search','/api/celestialbodies/search','/api/zomes/search'];
    for(const [caseName,label,endpoint,seed] of searchCases){
     await checkPopup(caseName,'#global-search-modal-close-btn',async()=>{
      const crypto=require('node:crypto');
      let id=crypto.randomUUID();
      if(caseName==='SearchZomes'){
       const marker='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;
       const hex=crypto.createHash('sha256').update(marker+'_search_zome').digest('hex').slice(0,32);
       id=[hex.slice(0,8),hex.slice(8,12),hex.slice(12,16),hex.slice(16,20),hex.slice(20)].join('-');
      }
      const name='PortalBreadth'+id.replace(/-/g,'');
      const op=require('node:crypto').randomUUID();
      ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
      const headers={Authorization:'Bearer '+ownedToken,'Idempotency-Key':op,'X-COSMIC-Operation-Id':op};
      stage='Create an owned WEB5 '+label+' search result';
      let recordSeed={...seed};
      if(caseName==='SearchCelestialBodies'){
       const spaceId=require('node:crypto').randomUUID();
       const spaceReply=await context.request.post(proxy5Origin+'/api/celestialspaces',{headers,data:{name:name+'Space',description:'Owned parent space for breadth search',celestialSpaceType:'SolarSystem',celestialSpaceId:spaceId}});
       const space=await spaceReply.json();
       assert.equal(spaceReply.status(),200);assert.equal(space.isError,false);assert.ok(space.result?.id);
       recordSeed={...recordSeed,celestialBodyId:id,parentCelestialSpaceId:spaceId};
      }
      const recordOp=require('node:crypto').randomUUID();
      const created=await context.request.post(proxy5Origin+endpoint,{headers:{...headers,'Idempotency-Key':recordOp,'X-COSMIC-Operation-Id':recordOp},data:{id,name,description:'Owned portal breadth search result',...recordSeed}});
      const raw=await created.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
      httpFacts.push({path:endpoint,status:created.status(),isError:body?.isError===true});
      assert.equal(created.status(),200);assert.equal(body.isError,false);assert.ok(body.result?.id);
      const storedId=body.result.id;
      let zomePoint='not checked';
      if(caseName==='SearchZomes'){
       stage='Confirm the owned native STARZome identity before searching';
       assert.equal(body.result.starnetdna?.id,id);
       assert.equal(body.result.starnetdna?.createdByAvatarId,account.avatar.id);
       const loaded=await context.request.get(proxy5Origin+'/api/zomes/'+id+'/load',{headers});
       const reply=await loaded.json();
       zomePoint=String(loaded.status())+' '+(reply?.result?.starnetdna?.id===id?'identity matched':reply?.errorCode==='COSMIC_METADATA_HYDRATION_FAILED'?'hydration failed':'identity missing');
       httpFacts.push({path:'/api/zomes/{id}/load',status:loaded.status(),isError:reply?.isError===true,
        resultHasIdentity:reply?.result?.starnetdna?.id===id,
        ...(typeof reply.errorCode==='string'&&/^[A-Z0-9_]{1,80}$/.test(reply.errorCode)?{errorCode:reply.errorCode}:{})});
       assert.equal(loaded.status(),200);
       assert.equal(reply.isError,false);
       assert.equal(reply.result.starnetdna.id,id);
       assert.equal(reply.result.zomeType,'GameModule');
       stage='Read a native legacy saved Zome whose subtype was its HolonType';
       const legacyId=crypto.randomUUID(),legacyName=name+'Legacy',operationId=crypto.randomUUID();
       const legacyDna={...body.result.starnetdna,id:legacyId,name:legacyName,starnetCategory:'STARZome'};
       const legacy=await context.request.post(proxyOrigin+'/api/data/save-holon',{
        headers:{...headers,'Idempotency-Key':operationId,'X-COSMIC-Operation-Id':operationId},
        data:{holon:{id:legacyId,name:legacyName,description:'Owned legacy persisted Zome metadata',holonType:'STARZome',parentHolonId:account.avatar.id,metaData:{
         STARNETHolonId:legacyId,ZomeName:legacyName,ZomeType:'STARZome',Version:'1.0.0',VersionSequence:1,
         Active:'1',CreatedByAvatarId:account.avatar.id,STARZomeDNAJSON:JSON.stringify(legacyDna)
        }},saveChildren:false,recursive:false,providerType:'MongoDBOASIS',operationId,expectedRevisions:{[legacyId]:null}}
       });
       assert.equal(legacy.status(),200);
       const legacyRaw=await legacy.json();
       const savedLegacy=typeof legacyRaw.isError==='boolean'?legacyRaw:legacyRaw.result;
       if(savedLegacy?.isError){
        const code=savedLegacy.errorCode;
        const category=typeof code==='string'&&/^[A-Z][A-Z0-9_]{2,50}$/.test(code)? code:'native save rejected';
        stage='Native legacy Zome seed '+category;
       }
       assert.equal(savedLegacy?.isError,false);
       assert.equal(savedLegacy.result.id,legacyId);
       const loadedLegacy=await context.request.get(proxy5Origin+'/api/zomes/'+legacyId+'/load',{headers});
       assert.equal(loadedLegacy.status(),200);
       const legacyReply=await loadedLegacy.json();
       assert.equal(legacyReply.isError,false);
       assert.equal(legacyReply.result.id,legacyId);
       assert.equal(legacyReply.result.zomeType,'Custom');
      }

      stage='Use Global Search '+label+' and read the exact saved WEB5 identity';
      const modal=page.locator('#global-search-modal-block');
      if(popupGroup==='web5-search-directory')await visitSignedInRoute('/global-search');
      else await page.locator('header').getByRole('button',{name:'Search',exact:true}).click();
      const filter=modal.getByRole('button',{name:label,exact:true});
      await filter.click();
      assert.equal(await filter.getAttribute('aria-pressed'),'true');
      const paths=caseName==='SearchAll'?searchEndpoints:[endpoint+'/search'];
      const replies=paths.map(path=>page.waitForResponse(response=>{
       const url=new URL(response.url());
       return url.pathname.toLowerCase()===path&&[...url.searchParams.values()].includes(name);
      }));
      const [responses]=await Promise.all([Promise.all(replies),modal.locator('#gs-input').fill(name)]);
      for(const response of responses){
       const path=new URL(response.url()).pathname.toLowerCase();
       const rawSearch=await response.json(), result=typeof rawSearch.isError==='boolean'?rawSearch:rawSearch.result;
       if(caseName==='SearchZomes'){
        const message=String(result?.message||rawSearch?.title||'');
        const details=[result?.detailedMessage,result?.exception?.message,result?.exception?.Message,
         result?.exception?.innerException?.message,result?.exception?.ClassName].filter(value=>typeof value==='string').join(' ');
        const classifier=details.match(/custom numeric metadata cannot be represented exactly|ambiguous custom metadata property|requires a public setter|non-nullable custom metadata property|cannot create an instance of an interface|jsonserializationexception|invaliddataexception/i)?.[0];
        const field=details.match(/\b(?:STARZomeDNAJSON|ZomeType|ZomeId|Zome|STARNETDNA)\b/)?.[0];
        httpFacts.push({path:'/api/zomes/search',status:response.status(),isError:result?.isError===true,
         ...(classifier?{metadataFailureClass:classifier.toLowerCase()}:{}),...(field?{metadataField:field}:{})});
        const routingMessage=/credential|password|secret|bearer|token|connectionstring/i.test(message)
         ?'Sensitive detail withheld'
         :message.replace(/(?:https?|mongodb(?:\+srv)?):\/\/[^\s]+/gi,'[URI]').replace(/\b[0-9a-f]{8}-[0-9a-f-]{27}\b/gi,'[ID]')
          .replace(/[\r\n]+/g,' ').slice(0,220);
        httpFacts.push({path,status:response.status(),isError:result?.isError===true,routingMessage});
        if(response.status()!==200)stage='Native Zome search HTTP '+response.status();
        else if(result?.isError===true){
          const cause=classifier?.toLowerCase().includes('numeric')?' numeric':classifier?.toLowerCase().includes('interface')?' interface':'';
          stage='Zome search failed'+(classifier?' '+classifier.toLowerCase():cause)+' point read '+zomePoint+(field?' '+field:'');
         }
       }else httpFacts.push({path,status:response.status(),isError:result?.isError===true});
       assert.equal(response.status(),200);assert.equal(result.isError,false);
       if(path===endpoint+'/search'){
        const record=result.result.find(row=>row.id===storedId);
        assert.ok(record);
        if(caseName==='SearchZomes')assert.equal(record.zomeType,'GameModule');
       }
      }
      await modal.locator('#gs-results').getByText(name,{exact:true}).waitFor();
      if(caseName==='SearchQuests'){
       await modal.locator('#global-search-modal-close-btn').click();
       await modal.waitFor({state:'hidden'});
       await page.waitForURL(origin+'/portal.html');
       const quests=page.locator('#quests-modal-block');
       const dashboardQuest=page.locator('#dash-card-quests');
       const readQuest=async(endpoint,action,query)=>{
        const [response]=await Promise.all([page.waitForResponse(r=>{
         const u=new URL(r.url());
         return r.request().method()==='GET'&&u.pathname.toLowerCase()===endpoint&&(!query||u.searchParams.get('query')===query);
        }),action()]);
        const raw=await response.json(), result=typeof raw.isError==='boolean'?raw:raw.result;
        assert.equal(response.status(),200);assert.equal(result.isError,false);
        return result.result;
       };
       const hasQuest=list=>assert.ok(list.some(row=>row.id===storedId&&row.name===name));
       stage='Open Dashboard Quests and read the owned item';
       hasQuest(await readQuest('/api/quests/all-for-avatar',()=>dashboardQuest.click()));
       await quests.locator('#quests-my-list').getByText(name,{exact:true}).waitFor();
       stage='Browse all Quests and refresh the stored item';
       hasQuest(await readQuest('/api/quests',()=>quests.getByRole('button',{name:'All Quests',exact:true}).click()));
       await quests.locator('#quests-all-list').getByText(name,{exact:true}).waitFor();
       hasQuest(await readQuest('/api/quests',()=>quests.locator('#quests-refresh-btn').click()));
       await quests.locator('#quests-all-list').getByText(name,{exact:true}).waitFor();
       stage='Search native Quests and open exact saved details';
       await quests.locator('[data-tab=search]').click();
       await quests.locator('#quests-search-input').fill(name);
       hasQuest(await readQuest('/api/quests/search',()=>quests.locator('#quests-search-btn').click(),name));
       const card=quests.locator('#quests-search-results .quest-card').filter({hasText:name});
       const detail=await readQuest('/api/quests/'+storedId.toLowerCase(),()=>card.getByRole('button',{name:'View details',exact:true}).click());
       assert.equal(detail.id,storedId);
       assert.equal(detail.description,'Owned portal breadth search result');
       await quests.locator('#quests-detail').getByText(detail.description,{exact:true}).waitFor();
       await quests.locator('#quests-detail-close-btn').click();
       await quests.locator('#quests-detail').waitFor({state:'hidden'});
       await quests.getByRole('button',{name:'My Quests',exact:true}).click();
       await quests.locator('#quests-my-list').getByText(name,{exact:true}).waitFor();
       await quests.locator('#quests-modal-close-btn').click();
       await quests.waitFor({state:'hidden'});
       await page.waitForURL(origin+'/portal.html');
       stage='Open the stored Quest from the World submenu';
       hasQuest(await readQuest('/api/quests/all-for-avatar',()=>groupedRecords?openSidebarLink(['World','Quests'],'My Quests',true):openLegacySidebarLink('World','Quests')));
       await quests.locator('#quests-my-list').getByText(name,{exact:true}).waitFor();
       await page.keyboard.press('Escape');
       await quests.waitFor({state:'hidden'});
       await page.waitForURL(origin+'/portal.html');
       if(groupedRecords){
        stage='Read the persisted Quest from grouped All Quests';
        hasQuest(await readQuest('/api/quests',()=>openSidebarLink(['World','Quests'],'All Quests',true)));
        await quests.locator('#quests-all-list').getByText(name,{exact:true}).waitFor();
        await quests.locator('#quests-modal-close-btn').click();
        await quests.waitFor({state:'hidden'});
        stage='Find the persisted Quest from grouped Search Quests';
        await openSidebarLink(['World','Quests'],'Search Quests',true);
        await quests.locator('#quests-search-input').fill(name);
        hasQuest(await readQuest('/api/quests/search',()=>quests.locator('#quests-search-btn').click(),name));
        await quests.locator('#quests-search-results').getByText(name,{exact:true}).waitFor();
        await quests.locator('#quests-modal-close-btn').click();
        await quests.waitFor({state:'hidden'});
       }
      }
     });
    }
   }
   await checkPopup('WalletDashboard','#wallet-modal-close-btn',async()=>{
    try {
     stage='Wallet legacy flag real read error';
     ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
     const headers=()=>({Authorization:'Bearer '+ownedToken,'Idempotency-Key':require('node:crypto').randomUUID()});
     const missing=await context.request.get(proxyOrigin+'/api/wallet/avatar/'+require('node:crypto').randomUUID()+'/wallets/false/false',{headers:headers()});
     const absent=await missing.json();assert.equal(absent.isError,true);assert.ok(absent.result==null,'A native read failure is not a successful empty wallet list');
     stage='Wallet dashboard configured native registration';
     const registration=await context.request.post(proxyOrigin+'/api/provider/register-provider-type/SolanaOASIS',{headers:headers()});assert.equal(registration.status(),200);
     const present=await context.request.get(proxyOrigin+'/api/provider/is-provider-registered/SolanaOASIS',{headers:headers()});assert.equal((await present.json()).result,true);
     stage='Wallet dashboard holds real earlier snapshot';
     let timer;try{await Promise.race([walletSummaryReady,new Promise((_,reject)=>{timer=setTimeout(()=>reject(new Error('Real wallet summary deadline')),15000);})]);}finally{clearTimeout(timer);}
     await page.locator('#dash-card-wallets').click();
     await page.waitForFunction(()=>document.getElementById('wallet-modal-status').hidden);
     await page.locator('#wallet-create-default').uncheck();
     stage='Wallet dashboard acknowledged create';
     const created=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/wallet/avatar/'+account.avatar.id+'/create-wallet'&&r.request().method()==='POST');
     await page.locator('#wallet-create-btn').click();const reply=await created,body=await reply.json();assert.equal(reply.status(),200);assert.equal(body.isError,false);
     await page.waitForFunction(()=>document.getElementById('wallet-modal-status').textContent==='Solana wallet created.');
     stage='Wallet dashboard newer real summary';
     await page.waitForFunction(()=>document.getElementById('dash-card-wallets').textContent==='1');
     assert.equal(walletCreates,1);assert.equal(walletSummaryRequests,2,'One initial read and one explicit mutation refresh');
     const older=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/wallet/current-avatar/summary'&&r.request().headers()['idempotency-key']===heldWalletOperation);
     releaseWalletSummary();const oldResponse=await older;await oldResponse.finished();
     await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
     stage='Wallet dashboard late snapshot preserved';
     assert.equal(await page.locator('#dash-card-wallets').textContent(),'1');
    } finally {releaseWalletSummary();}
   });
   await checkPopup('WalletCreate','#wallet-modal-close-btn',async()=>{
    stage='Read the owned wallet list';
    ownedToken=await page.evaluate(()=>window.oasisClient.http.tokenStore.getToken());
    const headers={Authorization:'Bearer '+ownedToken};
    const walletsPath='/api/wallet/avatar/'+account.avatar.id+'/wallets/false/false';
    async function readWallets(){
     const r=await page.request.get(new URL(walletsPath,api).href,{headers,timeout:15000});
     assert.equal(r.status(),200);const b=await r.json();assert.equal(b.isError,false);
     assert.ok(b.result&&typeof b.result==='object'&&!Array.isArray(b.result));return Object.values(b.result).flat();
    }
    const before=await readWallets();
    if(popupGroup==='wallet-create'){
     stage='Wallet rejected unsupported native keys';
     const rejected=await page.request.post(new URL('/api/wallet/avatar/'+account.avatar.id+'/create-wallet',api).href,
      {headers,data:{name:'Must not persist',walletProviderType:'MongoDBOASIS',generateKeyPair:true,isDefaultWallet:false},timeout:15000});
     const rejection=await rejected.json();assert.equal(rejection.isError,true);assert.equal(rejection.result,null);
     assert.equal((await readWallets()).length,before.length,'Failed native generation cannot persist a wallet');
    }
    stage='Wallet configured native SDK registration';
    const registered=await page.request.post(new URL('/api/provider/register-provider-type/SolanaOASIS',api).href,{headers,timeout:15000});
    assert.equal(registered.status(),200);
    const registration=await page.request.get(new URL('/api/provider/is-provider-registered/SolanaOASIS',api).href,{headers,timeout:15000});
    assert.equal((await registration.json()).result,true,'Actual configured provider is registered without activating chain storage');
    stage='Wallet create through actual UI';
    await page.locator('#dash-card-wallets').click();
    await page.locator('#wallet-modal-block.is-selected').waitFor({state:'visible'});
    await page.locator('#wallet-create-btn').waitFor({state:'visible'});
    await page.waitForFunction(()=>document.getElementById('wallet-modal-status').hidden);
    await page.locator('#wallet-create-default').setChecked(['wallet-controls','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets'].includes(popupGroup));
    const created=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/wallet/avatar/'+account.avatar.id+'/create-wallet'&&r.request().method()==='POST');
    await page.locator('#wallet-create-btn').click();
    const response=await created;assert.equal(response.status(),200);const body=await response.json();
    assert.equal(body.isError,false);assert.ok(body.result?.walletId||body.result?.id);
    const address=body.result.walletAddress;assert.match(address,/^[1-9A-HJ-NP-Za-km-z]{32,44}$/);
    assert.equal(body.result.publicKey,address);assert.ok(!body.result.secretRecoveryPhrase,'No unrelated recovery phrase is invented');
    await page.waitForFunction(()=>document.getElementById('wallet-modal-status').textContent==='Solana wallet created.');
    assert.equal(walletCreates,1);
    stage='Wallet independent persisted readback';
    const after=await readWallets();assert.equal(after.length,before.length+1);
    const stored=after.find(w=>w.walletAddress===address);assert.ok(stored);assert.equal(stored.isDefaultWallet,['wallet-controls','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets'].includes(popupGroup));
    assert.equal(await page.locator('#wallet-grid .wallet-card-address').evaluateAll((nodes,address)=>nodes.some(n=>n.title===address),address),true);
    assert.equal(await page.locator('#wallet-stat-wallets').textContent(),String(after.length));

    stage='Refresh the native Wallet popup and copy the stored public address';
    const [walletRefresh]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname===walletsPath&&r.request().method()==='GET'),
     page.locator('#wallet-refresh-btn').click()]);
    assert.equal(walletRefresh.status(),200);
    const refreshed=await walletRefresh.json();
    assert.equal(refreshed.isError,false);
    assert.ok(Object.values(refreshed.result).flat().some(wallet=>wallet.walletAddress===address));
    const copy=page.locator('.wallet-copy-btn[data-address="'+address+'"]');
    await copy.click();
    await copy.filter({hasText:'Copied!'}).waitFor({state:'visible'});
    assert.equal(await page.evaluate(()=>navigator.clipboard.readText()),address);
    if(['wallet-controls','wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets'].includes(popupGroup)){
     const walletBlock=page.locator('#wallet-modal-block');
     let transferRecipient;
     if(['wallet-native-portfolio','wallet-native-transfer','wallet-native-history','wallet-native-assets'].includes(popupGroup)){
      stage='Persist a second unfunded native wallet for portfolio selection';
      const secondWrite=await context.request.post(proxyOrigin+'/api/wallet/avatar/'+account.avatar.id+'/create-wallet',{
       headers:{...headers,'Idempotency-Key':require('node:crypto').randomUUID()},
       data:{name:'Owned secondary portfolio wallet',walletProviderType:'SolanaOASIS',generateKeyPair:true,isDefaultWallet:false}
      });
      assert.equal(secondWrite.status(),200);
      const secondBody=await secondWrite.json();
      assert.equal(secondBody.isError,false);
      const second=secondBody.result;
      transferRecipient=second.walletAddress;
      const defaultId=stored.walletId||stored.id,secondId=second.walletId||second.id;
      assert.ok(defaultId&&secondId&&defaultId!==secondId);
      const [reread]=await Promise.all([
       page.waitForResponse(r=>new URL(r.url()).pathname===walletsPath&&r.request().method()==='GET'),
       walletBlock.locator('#wallet-refresh-btn').click()
      ]);
      assert.equal(reread.status(),200);
      await walletBlock.locator('.wallet-copy-btn[data-address="'+second.walletAddress+'"]').waitFor({state:'visible'});
      const walletPrefix='/api/wallet/avatar/'+account.avatar.id;
      const read=async paths=>Promise.all(paths.map(path=>page.waitForResponse(response=>new URL(response.url()).pathname===path)));
      const result=async(response,label)=>{
       stage='Native Wallet '+label+' HTTP '+response.status();
       assert.equal(response.status(),200);
       const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
       if(body.isError){
        const message=String(body.message||'').toLowerCase();
        const reason=['not found','no address','not owned','no public key','not supported','rpc','balance','token accounts','provider','timed out'].find(text=>message.includes(text));
        const code=typeof body.errorCode==='string'&&/^[A-Z][A-Z0-9_]{2,50}$/.test(body.errorCode)?body.errorCode:'';
        stage += ' '+(code||reason||'unclassified native error');
       }
       assert.equal(body.isError,false);
       return body.result;
      };
      const walletPaths=id=>[walletPrefix+'/wallet/'+id+'/tokens',walletPrefix+'/wallet/'+id+'/analytics'];
      stage='Open Portfolio and read default native token and finalized activity lists';
      const [defaultReplies]=await Promise.all([
       read([walletPrefix+'/portfolio/value',...walletPaths(defaultId)]),
       walletBlock.getByRole('button',{name:'Portfolio',exact:true}).click()
      ]);
      const value=await result(defaultReplies[0],'portfolio value');
      const tokens=await result(defaultReplies[1],'tokens');
      const activity=await result(defaultReplies[2],'history');
      const select=walletBlock.locator('#wallet-portfolio-selector select');
      assert.equal(await select.inputValue(),defaultId);
      assert.equal(value.currency,'USD');
      assert.equal(value.complete,false);
      assert.ok(value.unpricedWallets>=2);
      assert.deepEqual(tokens.map(asset=>[asset.symbol,asset.rawAmount]),[['SOL','0']]);
      assert.deepEqual(activity.recentActivity,[]);
      await walletBlock.locator('#wallet-tokens-grid').getByText('SOL',{exact:true}).waitFor({state:'visible'});
      await walletBlock.getByText('No finalized wallet activity.',{exact:true}).waitFor({state:'visible'});
      stage='Select the second stored wallet and load its distinct native results';
      const [otherReplies]=await Promise.all([read(walletPaths(secondId)),select.selectOption(secondId)]);
      assert.equal(await select.inputValue(),secondId);
      assert.deepEqual((await result(otherReplies[0],'second wallet tokens')).map(asset=>[asset.symbol,asset.rawAmount]),[['SOL','0']]);
      assert.deepEqual((await result(otherReplies[1],'second wallet history')).recentActivity,[]);
      await walletBlock.getByText('No finalized wallet activity.',{exact:true}).waitFor({state:'visible'});
      if(popupGroup==='wallet-native-history'){
       stage='Persist 51 different finalized transactions in the private Agave ledger';
       const {rpc,finalized}=ownedWalletLedger();
       const funded=await rpc('requestAirdrop',[transferRecipient,1000000000]);
       await finalized([funded]);
       const signatures=[funded];
       for(let offset=1;offset<=50;offset+=6){
        const amounts=Array.from({length:Math.min(6,51-offset)},(_,index)=>offset+index);
        signatures.push(...await Promise.all(amounts.map(amount=>rpc('requestAirdrop',[transferRecipient,amount]))));
       }
       assert.equal(new Set(signatures).size,51);
       await finalized(signatures);
       const chain=await rpc('getSignaturesForAddress',[transferRecipient,{limit:51,commitment:'finalized'}]);
       assert.equal(chain.length,51);
       assert.deepEqual(chain.map(row=>row.signature).sort(),signatures.sort());
       stage='Render the first 50 finalized transactions for the selected wallet';
       await select.selectOption(defaultId);
       const history=walletPaths(secondId)[1];
       const [first]=await Promise.all([
        page.waitForResponse(r=>new URL(r.url()).pathname===history&&new URL(r.url()).search===''),
        select.selectOption(secondId)
       ]);
       const firstPage=await result(first,'first history page');
       assert.deepEqual(firstPage.recentActivity.map(row=>row.signature),chain.slice(0,50).map(row=>row.signature));
       assert.equal(firstPage.nextBefore,chain[49].signature);
       const panel=walletBlock.locator('#wallet-analytics');
       const more=panel.getByRole('button',{name:'Load older transactions',exact:true});
       await more.waitFor({state:'visible'});
       assert.equal(await panel.locator('li').count(),50);
       stage='Load the exact older finalized transaction through the native cursor';
       const [older]=await Promise.all([
        page.waitForResponse(r=>{
         const url=new URL(r.url());
         return url.pathname===history&&url.searchParams.get('before')===firstPage.nextBefore;
        }),
        more.click()
       ]);
       const lastPage=await result(older,'older history page');
       assert.deepEqual(lastPage.recentActivity.map(row=>row.signature),[chain[50].signature]);
       assert.equal(lastPage.hasMore,false);
       await panel.getByText(chain[50].signature,{exact:true}).waitFor({state:'visible'});
       assert.equal(await panel.locator('li').count(),51);
       await more.waitFor({state:'hidden'});
      }
      if(popupGroup==='wallet-native-assets'){
       stage='Mint 50 distinct SPL assets into owned test accounts on the private Agave ledger';
       const {validator,rpc,finalized}=ownedWalletLedger();
       const packages=process.env.OASIS_STARTUP_WALLET_ASSET_MODULES;
       assert.equal(packages,path.join(process.env.RUNNER_TEMP,'oportal-wallet-asset-sdk','node_modules'));
       const solana=require(path.join(packages,'@solana','web3.js'));
       const spl=require(path.join(packages,'@solana','spl-token'));
       const payer=solana.Keypair.generate(),owner=new solana.PublicKey(transferRecipient);
       await finalized([await rpc('requestAirdrop',[payer.publicKey.toBase58(),1000000000])]);
       const connection=new solana.Connection(validator.href,'confirmed');
       const mintRent=await connection.getMinimumBalanceForRentExemption(spl.MINT_SIZE);
       const tokenRent=await connection.getMinimumBalanceForRentExemption(spl.ACCOUNT_SIZE);
       const expected=new Set(),mintSignatures=[];
       for(let start=0; start<50; start+=5){
        const {blockhash}=await connection.getLatestBlockhash('confirmed');
        const batch=await Promise.all(Array.from({length:5},async()=>{
         const mint=solana.Keypair.generate(),token=solana.Keypair.generate();
         expected.add(mint.publicKey.toBase58());
         const tx=new solana.Transaction({feePayer:payer.publicKey,recentBlockhash:blockhash}).add(
          solana.SystemProgram.createAccount({fromPubkey:payer.publicKey,newAccountPubkey:mint.publicKey,
           space:spl.MINT_SIZE,lamports:mintRent,programId:spl.TOKEN_PROGRAM_ID}),
          spl.createInitializeMint2Instruction(mint.publicKey,0,payer.publicKey,null),
          solana.SystemProgram.createAccount({fromPubkey:payer.publicKey,newAccountPubkey:token.publicKey,
           space:spl.ACCOUNT_SIZE,lamports:tokenRent,programId:spl.TOKEN_PROGRAM_ID}),
          spl.createInitializeAccount3Instruction(token.publicKey,mint.publicKey,owner),
          spl.createMintToInstruction(mint.publicKey,token.publicKey,payer.publicKey,1n)
         );
         tx.sign(payer,mint,token);
         return connection.sendRawTransaction(tx.serialize(),{preflightCommitment:'confirmed'});
        }));
        mintSignatures.push(...batch);
       }
       assert.equal(expected.size,50);
       await finalized(mintSignatures);
       stage='Read the exact native Wallet token list and display its first 50 assets';
       const tokensPath=walletPaths(secondId)[0];
       await select.selectOption(defaultId);
       const [assets]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname===tokensPath),select.selectOption(secondId)]);
       const rows=await result(assets,'private SPL assets');
       assert.equal(rows.length,51);
       assert.equal(rows[0].symbol,'SOL');
       assert.deepEqual(rows.slice(1).map(row=>row.mint).sort(),[...expected].sort());
       assert.ok(rows.slice(1).every(row=>row.rawAmount==='1'));
       const grid=walletBlock.locator('#wallet-tokens-grid'),more=grid.getByRole('button',{name:'Show more tokens',exact:true});
       const finalMint=rows[50].mint;
       await more.waitFor({state:'visible'});
       assert.equal(await grid.locator('.wallet-token-card').count(),50);
       assert.equal(await grid.getByText(finalMint,{exact:true}).count(),0);
       stage='Show the exact remaining native asset from the normal Wallet control';
       await more.click();
       await grid.getByText(finalMint,{exact:true}).waitFor({state:'visible'});
       assert.equal(await grid.locator('.wallet-token-card').count(),51);
       await more.waitFor({state:'hidden'});
      }
     }
     stage='Open Wallet Networks from the saved native wallet';
     const modal=page.locator('#wallet-modal-block');
     await modal.getByRole('button',{name:'Wallet Networks',exact:true}).click();
     await modal.locator('#wallet-tab-chains').waitFor({state:'visible'});
     await modal.locator('#wallet-chains-grid').getByText('Solana',{exact:false}).first().waitFor();

     stage='Select the stored default wallet and fill the Transfer form';
     await modal.getByRole('button',{name:'Transfer',exact:true}).click();
     const form=modal.locator('#wallet-transfer-form');
     await form.waitFor({state:'visible'});
     const from=form.locator('#wallet-from-wallet');
     await from.selectOption(address);
     assert.equal(await from.inputValue(),address);
     for(const [selector,value] of [
      ['#wallet-to-address',popupGroup==='wallet-native-transfer'?transferRecipient:address],
      ['#wallet-amount','0.001'],
      ['#wallet-memo','Owned portal transfer form verification']
     ]){
      const input=form.locator(selector);
      await input.fill(value);
      assert.equal(await input.inputValue(),value);
     }
     assert.ok(!reads.some(read=>/send-token|transfer-token/i.test(read.path)));
     if(popupGroup==='wallet-native-transfer'){
      stage='Fund the owned sender with test lamports on the job-owned private validator';
      const {rpc,finalized}=ownedWalletLedger();
      assert.match(transferRecipient,/^[1-9A-HJ-NP-Za-km-z]{32,44}$/);
      assert.notEqual(transferRecipient,address);
      const balance=async key=>(await rpc('getBalance',[key,{commitment:'finalized'}])).value;
      await finalized([await rpc('requestAirdrop',[address,1000000000])]);
      assert.equal(await balance(address),1000000000);
      assert.equal(await balance(transferRecipient),0);
      const provider={value:'SolanaOASIS'};
      const memoText='Owned portal transfer form verification';
      walletTransferRequest={fromProvider:provider,toProvider:provider,fromWalletAddress:address,toWalletAddress:transferRecipient,amount:0.001,memoText};
      stage='Confirm one browser Send SOL on the private CI ledger';
      const confirmed=page.waitForEvent('dialog').then(async dialog=>{
       await dialog.accept();
       assert.equal(dialog.type(),'confirm');
       assert.equal(dialog.message(),'Send 0.001 SOL from '+address+' to '+transferRecipient+'?');
      });
      const [response]=await Promise.all([
       page.waitForResponse(r=>new URL(r.url()).pathname==='/api/wallet/send-token'&&r.request().method()==='POST'),
       confirmed,
       form.locator('#wallet-transfer-btn').click()
      ]);
      assert.equal(response.status(),200);
      const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
      assert.equal(body.isError,false);
      const signature=body.result.sendTransactionResult;
      assert.match(signature,/^[1-9A-HJ-NP-Za-km-z]{80,90}$/);
      await walletBlock.getByText('Solana transaction '+signature,{exact:true}).waitFor({state:'visible'});
      stage='Verify the exact receipt and settled balances on the private Solana ledger';
      await finalized([signature]);
      const transaction=await rpc('getTransaction',[signature,{commitment:'finalized',maxSupportedTransactionVersion:0}]);
      assert.equal(transaction.meta.err,null);
      assert.ok(transaction.transaction.signatures.includes(signature));
      assert.equal(await balance(transferRecipient),1000000);
      assert.equal(await balance(address),1000000000-1000000-transaction.meta.fee);
      assert.equal(walletTransferWrites,1);
     }
     await modal.getByRole('button',{name:'My Wallets',exact:true}).click();
     await modal.locator('#wallet-tab-wallets').waitFor({state:'visible'});
     assert.ok(await modal.locator('.wallet-copy-btn[data-address="'+address+'"]').isVisible());
     await page.keyboard.press('Escape');
     await modal.waitFor({state:'hidden'});
     await page.waitForURL(origin+'/portal.html');
     if(popupGroup==='wallet-native-portfolio')stage='Native wallet balances and history matched the isolated Agave ledger';
     if(popupGroup==='wallet-native-transfer')stage='Owned wallet transfer finalized on the private Agave ledger';
     if(popupGroup==='wallet-native-history')stage='Exact finalized older transaction appended through the native wallet cursor';
     if(popupGroup==='wallet-native-assets')stage='Native token list revealed the exact 51st persisted asset';
    }
   });
   await checkPopup('MapRenderer','#map-close-btn',async()=>{
    stage='Map real stored location';
    await page.locator('#dashboard button.dash-panel-link').filter({hasText:'View Map'}).click();
    await page.locator('#map-latitude').fill('46.98');await page.locator('#map-longitude').fill('8.25');await page.locator('#map-radius').fill('5');
    await page.locator('#map-refresh-btn').click();
    await page.waitForFunction(()=>document.getElementById('map-target')?.options.length===2);
    stage='Real MapLibre renderer';
    await page.evaluate(async()=>{
     const library=await import('https://unpkg.com/maplibre-gl@6.19.0/dist/maplibre-gl.mjs'),original=library.Map.prototype.addControl;
     library.Map.prototype.addControl=function(...args){window.__ownedRealMap=this;library.Map.prototype.addControl=original;return original.apply(this,args);};
    });
    await page.locator('#map-show-interactive').click();
    await page.waitForFunction(()=>window.__ownedRealMap?.isStyleLoaded()&&window.__ownedRealMap.getLayer('selected-item'));
    assert.equal(await page.evaluate(()=>window.__ownedRealMap.getCanvas().getContext('webgl2')?.drawingBufferWidth>0),true,'Actual WebGL2 context');
    if(popupGroup==='map-visibility'){
     stage='Toggle all six real map layer controls and verify renderer visibility';
     for(const layer of ['nearby','search','places','geonfts','hotspots','quests']){
      const input=page.locator('#map-layer-'+layer);
      const original=await input.isChecked();
      for(const desired of [!original,original]){
       await input.setChecked(desired);
       assert.equal(await page.evaluate(layer=>window.__ownedRealMap.getLayoutProperty(layer,'visibility'),layer),desired?'visible':'none');
      }
     }
     stage='Fit the actual persisted nearby feature and open it by its rendered map pin';
     await page.locator('#map-fit-loaded').click();
     await page.waitForFunction(id=>{
      const map=window.__ownedRealMap;
      return !map.isMoving()&&map.queryRenderedFeatures({layers:['nearby']}).some(feature=>feature.properties.identity===id);
     },mapRendererRecordId);
     const screen=await page.evaluate(()=>window.__ownedRealMap.project([8.25,46.98]));
     const canvas=page.locator('#map-interactive .maplibregl-canvas');
     await canvas.click({position:{x:screen.x,y:screen.y}});
     await page.locator('.maplibregl-popup-content').getByText('Owned renderer point',{exact:true}).waitFor({state:'visible'});
     stage='Pan and zoom the actual MapLibre viewport with pointer controls';
     const rect=await canvas.boundingBox();
     assert.ok(rect&&rect.width>300&&rect.height>200);
     const start=await page.evaluate(()=>({lng:window.__ownedRealMap.getCenter().lng,zoom:window.__ownedRealMap.getZoom()}));
     await page.mouse.move(rect.x+rect.width*0.3,rect.y+rect.height*0.55);
     await page.mouse.down();
     await page.mouse.move(rect.x+rect.width*0.55,rect.y+rect.height*0.55,{steps:8});
     await page.mouse.up();
     await page.waitForFunction(longitude=>Math.abs(window.__ownedRealMap.getCenter().lng-longitude)>0.001,start.lng);
     await page.mouse.wheel(0,-140);
     await page.waitForFunction(zoom=>window.__ownedRealMap.getZoom()>zoom+0.05,start.zoom);
     stage='Native MapLibre layer Fit pin pan and zoom controls passed';
     return;
    }
    await page.locator('#map-modal-block [data-tab="controls"]').click();
    const target=await page.locator('#map-target option').filter({hasText:'Owned renderer point'}).getAttribute('value');assert.ok(target);
    await page.locator('#map-target').selectOption(target);
    stage='Map actual item selection';await page.locator('#map-select-holon-btn').click();
    await page.waitForFunction(()=>document.querySelector('.maplibregl-popup-content')?.textContent.includes('Owned renderer point'));
    const selected=await page.evaluate(()=>({lat:window.__ownedRealMap.getCenter().lat,lng:window.__ownedRealMap.getCenter().lng,zoom:window.__ownedRealMap.getZoom()}));
    assert.ok(Math.abs(selected.lat-46.98)<1e-6&&Math.abs(selected.lng-8.25)<1e-6);
    stage='Map actual zoom controls';await page.locator('#map-zoom-value').fill('1');
    await page.locator('#map-zoom-in-btn').click();assert.equal(await page.evaluate(()=>window.__ownedRealMap.getZoom()),selected.zoom+1);
    await page.locator('#map-zoom-out-btn').click();assert.equal(await page.evaluate(()=>window.__ownedRealMap.getZoom()),selected.zoom);
    stage='Map actual pan controls';await page.locator('#map-pan-value').fill('100');
    for(const [direction,axis,sign] of [['up','lat',1],['down','lat',-1],['left','lng',-1],['right','lng',1]]){
     const before=await page.evaluate(axis=>window.__ownedRealMap.getCenter()[axis],axis);
     await page.locator('#map-pan-'+direction+'-btn').click();
     const after=await page.evaluate(axis=>window.__ownedRealMap.getCenter()[axis],axis);assert.ok((after-before)*sign>0.001,'Actual '+direction+' pan');
    }
    stage='Map actual target zoom';await page.locator('#map-zoom-holon-btn').click();
    assert.equal(await page.evaluate(()=>window.__ownedRealMap.getZoom()),15);
    stage='Map actual pin highlight';await page.locator('#map-highlight-building-btn').click();
    await page.waitForFunction(id=>window.__ownedRealMap.isSourceLoaded('selected-item')&&window.__ownedRealMap.queryRenderedFeatures({layers:['selected-item']}).some(feature=>feature.properties.identity===id),mapRendererRecordId);
    assert.ok(!reads.some(read=>/^\/api\/map\/(Zoom|Pam|Select|Highlight)/.test(read.path)),'No legacy server camera command');
   });
   if(['map-renderer','map-visibility'].includes(popupGroup)){
    assert.equal(await page.evaluate(()=>window.__ownedRealMap.getCanvas().isConnected),false,'Real renderer disposed');
    assert.equal(await page.locator('#map-target option').count(),1,'Private loaded targets cleared');
    assert.equal(await page.locator('#map-zoom-in-btn').isDisabled(),true);
   }
   await checkPopup('MapVisit','#map-close-btn',async()=>{
    stage='Map Visit real saved location';
    await page.locator('#dashboard button.dash-panel-link').filter({hasText:'View Map'}).click();
    await page.locator('#map-latitude').fill('46.98');await page.locator('#map-longitude').fill('8.25');await page.locator('#map-radius').fill('5');
    await page.locator('#map-refresh-btn').click();
    const button=page.locator('#map-modal-block .map-visit-btn[data-id="'+mapRendererRecordId+'"]');await button.waitFor({state:'visible'});
    stage='Map Visit acknowledged write';
    const responsePromise=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/map/visit/'+mapRendererRecordId&&r.request().method()==='POST');
    await button.click();const response=await responsePromise,reply=await response.json();assert.equal(response.status(),200);assert.equal(reply.isError,false);assert.equal(reply.isSaved,true);assert.equal(reply.result,true);assert.equal(visitWrites,1);
    stage='Map Visit independent history and statistics';
    const headers={Authorization:'Bearer '+ownedToken};
    const historyResponse=await context.request.get(proxyOrigin+'/api/map/visit-history?limit=50&offset=0',{headers});const history=await historyResponse.json();assert.equal(historyResponse.status(),200);assert.equal(history.isError,false);assert.equal(history.result.length,1);assert.equal(history.result[0].locationId,mapRendererRecordId);assert.equal(history.result[0].avatarId,account.avatar.id);assert.ok(history.result[0].visitedAt);
    const statsResponse=await context.request.get(proxyOrigin+'/api/map/stats',{headers});const stats=await statsResponse.json();assert.equal(statsResponse.status(),200);assert.equal(stats.isError,false);assert.equal(stats.result.totalVisits,1);assert.equal(stats.result.uniqueLocations,1);assert.equal(stats.result.mostVisitedLocation,mapRendererRecordId);
    await page.locator('#map-modal-block [data-tab="history"]').click();await page.waitForFunction(id=>document.getElementById('map-history-list')?.textContent.includes(id),mapRendererRecordId);
    await page.waitForFunction(()=>document.getElementById('map-stat-visits')?.textContent==='1'&&document.getElementById('map-stat-unique')?.textContent==='1');
   });
   await checkPopup('MapGeo','#map-close-btn',async()=>{
    stage='Map actual hotspot and quest layers';
    await page.locator('#dashboard button.dash-panel-link').filter({hasText:'View Map'}).click();
    await page.locator('#map-latitude').fill('46.98');await page.locator('#map-longitude').fill('8.25');await page.locator('#map-radius').fill('5');
    await page.locator('#map-modal-block [data-tab="geo"]').click();await page.locator('#map-load-geo').click();
    await page.waitForFunction(()=>document.getElementById('map-geo-status')?.textContent==='0 GeoNFTs, 1 hotspots, 1 quest/objective locations loaded.');
    for(const endpoint of ['/api/geoHotSpots/nearby','/api/quests/all-for-avatar'])
     assert.ok(reads.some(read=>read.path===endpoint&&read.status===200),'Actual map layer API '+endpoint);
    assert.ok(mapGeoVisibleId&&mapGeoHiddenId&&mapGeoQuestId);
   });
   await checkPopup('MapPlaces','#map-close-btn',async()=>{
    stage='Map actual cross app place visits';await page.locator('#dashboard button.dash-panel-link').filter({hasText:'View Map'}).click();
    await page.locator('#map-modal-block [data-tab="places"]').click();
    if(process.env.OASIS_STARTUP_PLACES_OLDER==='true'){
     stage='Load the exact oldest native Place Visit from the normal next-page button';
     const more=page.getByRole('button',{name:'Load older place visits',exact:true});
     await more.waitFor({state:'visible'});
     const rows=page.locator('#map-places-list .map-history-row');
     assert.equal(await rows.count(),50);
     assert.equal(await rows.filter({hasText:'Our World'}).count(),0);
     const [older]=await Promise.all([
      page.waitForResponse(r=>{
       const url=new URL(r.url());
       return r.request().method()==='GET'&&url.pathname==='/api/places/visits'&&url.searchParams.get('offset')==='50';
      }),
      more.click()
     ]);
     assert.equal(older.status(),200);
     const envelope=await older.json();
     assert.equal(envelope.isError,false);
     assert.deepEqual(envelope.result.items.map(row=>row.id),[mapVisitIds[0]]);
     await rows.filter({hasText:'Our World'}).waitFor({state:'visible'});
     assert.equal(await rows.count(),51);
     await more.waitFor({state:'hidden'});
     return;
    }

    await page.waitForFunction(()=>{const s=document.getElementById('map-places-list')?.textContent||'';return s.includes('Our World')&&s.includes('Shared Places CI');});
    const rows=page.locator('#map-places-list .map-history-row');assert.equal(await rows.count(),2);
    const text=await page.locator('#map-places-list').textContent();assert.ok(text.includes(mapPlaceId));assert.ok(text.includes('100 karma'));assert.ok(text.includes('50 karma'));
    assert.equal(await page.locator('#map-places-more').isVisible(),false);assert.equal(placeObservationCount,3);
   });
   await checkPopup('ONET','#onet-close-btn',async()=>{
    stage='ONET real initial reads';await page.evaluate(()=>window.openONETModal());
    await page.waitForFunction(()=>['ONLINE','OFFLINE'].includes(document.getElementById('onet-status-label')?.textContent));
    await page.waitForFunction(()=>document.getElementById('onet-stats-grid')?.textContent.includes('Network Running'));
    const before=await context.request.get(proxyOrigin+'/api/v1/onet/network/status',{headers:{Authorization:'Bearer '+ownedToken}});
    assert.equal(before.status(),200);const initial=await before.json();assert.equal(initial.isError,false);assert.equal(initial.result.isRunning,false);
    await page.locator('#onet-modal-block [data-tab="nodes"]').click();
    await page.waitForFunction(()=>document.getElementById('onet-active-onodes')?.textContent==='No ONODEs have synced recently.');
    assert.ok((await page.locator('#onet-nodes-list').textContent()).includes('No nodes found'));
    await page.locator('#onet-modal-block [data-tab="topology"]').click();
    await page.waitForFunction(()=>{try{const t=JSON.parse(document.getElementById('onet-topology').textContent);return Array.isArray(t.nodes)&&Array.isArray(t.connections);}catch{return false;}});
    const network=page.locator('#onet-modal-block');
    stage='Use ONET Overview to refresh the native network status';
    await network.getByRole('button',{name:'Overview',exact:true}).click();
    await network.locator('#onet-tab-overview').waitFor({state:'visible'});
    const [statusRefresh]=await Promise.all([
     page.waitForResponse(response=>new URL(response.url()).pathname==='/api/v1/onet/network/status'),
     network.locator('#onet-refresh-btn').click()
    ]);
    assert.equal(statusRefresh.status(),200);
    const refreshResult=await statusRefresh.json();
    assert.equal(refreshResult.isError,false);assert.equal(refreshResult.result.isRunning,false);
    await network.getByRole('button',{name:'Actions',exact:true}).click();
    await network.locator('#onet-tab-actions').waitFor({state:'visible'});
    stage='Enter owned ONET peer details and a broadcast message';
    for(const [field,value] of [
     ['#onet-peer-id','owned-isolated-peer'],['#onet-peer-address','127.0.0.1:60001'],
     ['textarea[placeholder="Enter message to broadcast to the ONET…"]','Owned native ONET verification']
    ]){
     const input=network.locator(field);
     await input.fill(value);
     assert.equal(await input.inputValue(),value);
    }
    stage='ONET real local start';await page.locator('#onet-start-btn').click();
    await page.waitForFunction(()=>document.getElementById('onet-modal-status').textContent==='Start successful.'&&document.getElementById('onet-status-label').textContent==='ONLINE');
    const started=await context.request.get(proxyOrigin+'/api/v1/onet/network/status',{headers:{Authorization:'Bearer '+ownedToken}});
    assert.equal(started.status(),200);const live=await started.json();assert.equal(live.isError,false);assert.equal(live.result.isRunning,true);
    if(popupGroup==='onet-peer-controls'){
     const peerApi=new URL(process.env.OASIS_STARTUP_ONET_PEER_API);
     assert.equal(peerApi.hostname,'127.0.0.1');
     const peerAddress=process.env.OASIS_STARTUP_ONET_PEER_ADDRESS;
     const localAddress=process.env.OASIS_STARTUP_ONET_PRIMARY_ADDRESS;
     assert.notEqual(peerAddress,localAddress);
     for(const address of [peerAddress,localAddress])assert.match(address,/^(10\.|172\.(1[6-9]|2[0-9]|3[01])\.|192\.168\.).*:38470$/);
     const networkPath='/api/v1/onet/network/';
     const headers={Authorization:'Bearer '+ownedToken};
     const call=async(origin,path,method='GET',data)=>{
      const response=await context.request.fetch(new URL(path,origin).href,{method,headers,data});
      assert.equal(response.status(),200);
      const body=await response.json();
      assert.equal(body.isError,false);
      return body.result;
     };
     stage='Start the second owned native ONET peer';
     const deadline=Date.now()+60000;
     let ready=false;
     while(Date.now()<deadline&&!ready){
      try{const health=await context.request.get(new URL('/api/health',peerApi).href,{timeout:3000});ready=health.status()===200&&(await health.json()).status==='healthy';}catch{}
      if(!ready)await new Promise(resolve=>setTimeout(resolve,1000));
     }
     assert.equal(ready,true);
     assert.equal(await call(peerApi,networkPath+'start','POST'),true);
     try{
      const peer=await call(peerApi,networkPath+'stats');
      const local=await call(proxyOrigin,networkPath+'stats');
      for(const node of [peer,local])assert.match(node.nodeId,/^[a-f0-9]{64}$/);
      assert.notEqual(peer.nodeId,local.nodeId);
      assert.equal(await call(peerApi,networkPath+'connect','POST',{nodeId:local.nodeId,nodeAddress:localAddress}),true);
      const nativeAction=async(action,control)=>{
       const [response]=await Promise.all([
        page.waitForResponse(r=>new URL(r.url()).pathname===networkPath+action&&r.request().method()==='POST'),
        network.locator(control).click()
       ]);
       assert.equal(response.status(),200);
       const body=await response.json();
       assert.equal(body.isError,false);
       assert.equal(body.result,true);
       return body;
      };
      stage='Connect the portal to the owned native peer and read back its identity';
      await network.locator('#onet-peer-id').fill(peer.nodeId);
      await network.locator('#onet-peer-address').fill(peerAddress);
      await nativeAction('connect','#onet-connect-btn');
      const connected=await call(proxyOrigin,networkPath+'nodes');
      assert.ok(connected.some(node=>node.id===peer.nodeId&&node.address===peerAddress));
      stage='Broadcast and verify the signed native peer acknowledgement';
      await network.locator('#onet-broadcast-msg').fill('Owned ONET broadcast '+process.env.GITHUB_RUN_ID);
      const broadcast=await nativeAction('broadcast','#onet-broadcast-btn');
      assert.equal(Boolean(broadcast.isWarning),false);
      assert.equal(broadcast.message,'ONET peers acknowledged the broadcast (1/1).');
      stage='Disconnect the peer and read back the native node list';
      await nativeAction('disconnect','#onet-disconnect-btn');
      assert.ok(!(await call(proxyOrigin,networkPath+'nodes')).some(node=>node.id===peer.nodeId));
     }finally{
      assert.equal(await call(peerApi,networkPath+'stop','POST'),true);
     }
    }
    stage='ONET real local stop';await page.locator('#onet-stop-btn').click();
    await page.waitForFunction(()=>document.getElementById('onet-modal-status').textContent==='Stop successful.'&&document.getElementById('onet-status-label').textContent==='OFFLINE');
    const stopped=await context.request.get(proxyOrigin+'/api/v1/onet/network/status',{headers:{Authorization:'Bearer '+ownedToken}});
    assert.equal(stopped.status(),200);const off=await stopped.json();assert.equal(off.isError,false);assert.equal(off.result.isRunning,false);
    const actions=popupGroup==='onet-peer-controls'?['start','stop','connect','disconnect','broadcast']:['start','stop'];
    assert.deepEqual(onetWrites,Object.fromEntries(actions.map(action=>['/api/v1/onet/network/'+action,1])));
    stage='Dismiss the stopped native ONET network view with Escape';
    await page.keyboard.press('Escape');
    await network.waitFor({state:'hidden'});
   });
   await checkPopup('HolonDiff','#holon-diff-modal-close-btn',async()=>{
    stage='Open direct Holon Diff and load the native published versions';
    await visitSignedInRoute('/holon-diff');
    const brickId=page.locator('#holon-diff-holon-id');
    await brickId.fill(diffIdentity);
    await page.locator('#holon-diff-load-btn').click();
    await page.waitForFunction(()=>document.getElementById('holon-diff-status')?.textContent==='Comparing published versions 1.0.0 and 2.0.0.');
    assert.equal(await page.locator('#holon-diff-ver-a option').count(),2);
    assert.ok((await page.locator('#holon-diff-pre-a').textContent()).includes('1.0.0'));assert.ok((await page.locator('#holon-diff-pre-b').textContent()).includes('2.0.0'));
    await page.waitForFunction(()=>{const seal=document.getElementById('holon-diff-seal');return seal?.children.length===2&&!seal.textContent.includes('checking sealed history')&&!seal.textContent.includes('verification failed');});
    assert.deepEqual([...diffSealReads].sort(),[...diffStoredIds].sort());
    const left=page.locator('#holon-diff-ver-a'),right=page.locator('#holon-diff-ver-b');
    await left.selectOption({index:1});
    await right.selectOption({index:0});
    await page.locator('#holon-diff-compare-btn').click();
    await page.waitForFunction(()=>document.getElementById('holon-diff-status')?.textContent==='Comparing published versions 2.0.0 and 1.0.0.');
    stage='Holon Diff actual stored seal identities for the reversed comparison';
    await page.waitForFunction(()=>{const seal=document.getElementById('holon-diff-seal');return seal?.children.length===2&&!seal.textContent.includes('checking sealed history')&&!seal.textContent.includes('verification failed');});
    assert.deepEqual(diffSealReads.slice(2).sort(),[...diffStoredIds].sort());
    const seal=await page.locator('#holon-diff-seal').textContent();assert.ok(seal.includes('Version 1.0.0:'));assert.ok(seal.includes('Version 2.0.0:'));
   });
   await checkPopup('Migration','#provider-migration-modal-close-btn',async()=>{
    stage='Direct Provider Migration opens with the registered native providers';
    await visitSignedInRoute('/provider-migration');
    await page.locator('#pmig-form:not([hidden])').waitFor({state:'visible'});
    await page.locator('#pmig-holon-id').fill(migrationRootId);await page.locator('#pmig-src').selectOption('MongoDBOASIS');await page.locator('#pmig-dst').selectOption('SQLLiteDBOASIS');
    stage='Migration real source preview';await page.locator('#pmig-preview-source').click();
    await page.waitForFunction(()=>document.getElementById('pmig-preview').textContent.includes('Source: Owned migration root')&&document.getElementById('pmig-preview').textContent.includes('MongoDBOASIS'));
    stage='Migration real destination copy';await page.locator('#pmig-form button[type="submit"]').click();
    await page.waitForFunction(id=>document.getElementById('pmig-status').textContent==='Copy confirmed by WEB4 for '+id+'.',migrationRootId);
    stage='Migration real destination preview';await page.locator('#pmig-preview-destination').click();
    await page.waitForFunction(()=>document.getElementById('pmig-preview').textContent.includes('Destination: Owned migration root')&&document.getElementById('pmig-preview').textContent.includes('SQLLiteDBOASIS'));
    stage='Migration independent graph readback';
    for(const provider of ['MongoDBOASIS','SQLLiteDBOASIS']){
     const read=await context.request.post(proxyOrigin+'/api/data/load-holon',{headers:{Authorization:'Bearer '+ownedToken,'Idempotency-Key':require('node:crypto').randomUUID()},data:{id:migrationRootId,providerType:provider,loadChildren:true,recursive:true}});
     const body=await read.json(),loaded=body.result;
     httpFacts.push({path:'/api/data/load-holon',status:read.status(),isError:loaded?.isError===true,migrationShape:{provider,rootPresent:loaded?.result?.id===migrationRootId,childPresent:Array.isArray(loaded?.result?.children)&&loaded.result.children.some(row=>row.id===migrationChildId),childCount:Array.isArray(loaded?.result?.children)?loaded.result.children.length:0},...(typeof loaded?.errorCode==='string'&&/^[A-Z0-9_]{1,80}$/.test(loaded.errorCode)?{errorCode:loaded.errorCode}:{})});
     assert.equal(read.status(),200);assert.equal(loaded.isError,false);assert.equal(loaded.result.name,'Owned migration root');assert.ok(loaded.result.children.some(row=>row.id===migrationChildId&&row.parentHolonId===migrationRootId));
    }
    assert.equal(migrationCopies,1);assert.deepEqual(migrationReads,{MongoDBOASIS:1,SQLLiteDBOASIS:1});
    stage='Migration persisted native SQLite';
    const owner='oasis_startup_'+process.env.GITHUB_RUN_ID+'_'+process.env.GITHUB_RUN_ATTEMPT;assert.match(owner,/^oasis_startup_[0-9]+_[0-9]+$/);
    const check="const fs=require('fs'),assert=require('assert/strict');const p="+JSON.stringify('/tmp/'+owner+'_migration.sqlite')+";assert.ok(fs.statSync(p).isFile());const fd=fs.openSync(p,'r'),header=Buffer.alloc(16);try{fs.readSync(fd,header,0,16,0);}finally{fs.closeSync(fd);}assert.equal(header.subarray(0,15).toString('ascii'),'SQLite format 3');assert.equal(header[15],0);";
    execFileSync('docker',['exec',owner+'_api','node','-e',check],{encoding:'utf8',timeout:15000});
    stage='Dismiss the verified Provider Migration result with Escape';
    await page.keyboard.press('Escape');
    await page.locator('#provider-migration-modal-block').waitFor({state:'hidden'});
   });
   await checkPopup('OappMap','#oapp-map-modal-close-btn',async()=>{
    stage='Open direct OAPP Map and read the native relationship catalogue';const [response]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps'),visitSignedInRoute('/oapp-map')]);
    assert.equal(new URL(response.url()).searchParams.get('loadChildren'),'true');const raw=await response.json();assert.equal(raw.isError,false);assert.ok(Array.isArray(raw.result));assert.equal(raw.result.length,popupGroup==='web5-depth'?1:0);
    await page.waitForFunction(expected=>document.getElementById('oapp-map-status').textContent===expected,popupGroup==='web5-depth'?'1 OAPPs · returned relationships only':'No OAPPs found.');
    stage='OAPP map filter and reset';await page.locator('#oapp-map-filter').fill('no matching OAPP');assert.equal(await page.locator('#oapp-map-detail').isHidden(),true);await page.locator('#oapp-map-reset-btn').click();
    stage='OAPP map refresh reads the same persisted app';
    const [refreshed]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps'&&new URL(r.url()).searchParams.get('loadChildren')==='true'),
     page.locator('#oapp-map-refresh-btn').click()
    ]);
    assert.equal(refreshed.status(),200);
    const body=await refreshed.json();assert.equal(body.isError,false);
    assert.deepEqual(body.result.map(item=>item.id),raw.result.map(item=>item.id));
    const graph=page.locator('#oapp-map-modal-block');
    await graph.locator('#oapp-map-filter').clear();
    const root=body.result.find(app=>app.id===catalogueAppId);
    const child=root.children.find(item=>item.parentHolonId===root.id);
    assert.ok(child);
    stage='Select exact native root and child records in the dependency graph';
    const detail=graph.locator('#oapp-map-detail-content');
    for(const [record,other] of [[root,child],[child,root]]){
     const node=graph.getByRole('button',{name:'Show details for '+record.name,exact:true});
     await node.focus();await node.press('Enter');
     const view=JSON.parse(await detail.textContent());
     assert.equal(view.id,record.id);assert.ok(view.relatedRecordIds.includes(other.id));
    }
    stage='Pan zoom and reset the populated native OAPP dependency graph';
    const svg=graph.locator('#oapp-map-svg');
    const box=await svg.boundingBox();
    assert.ok(box);
    const x=box.x+box.width-52,y=box.y+box.height-52;
    await page.mouse.move(x,y);await page.mouse.down();
    await page.mouse.move(x+22,y+14,{steps:3});await page.mouse.up();
    await page.waitForFunction(()=>document.querySelector('#oapp-map-svg > g')?.getAttribute('transform')==='translate(22,14) scale(1)');
    await page.mouse.wheel(0,-120);
    await page.waitForFunction(()=>document.querySelector('#oapp-map-svg > g')?.getAttribute('transform')==='translate(22,14) scale(1.18)');
    await graph.locator('#oapp-map-reset-btn').click();
    await page.waitForFunction(()=>document.querySelector('#oapp-map-svg > g')?.getAttribute('transform')==='translate(0,0) scale(1)');
    stage='Dismiss the populated native OAPP Map with Escape';
    await page.keyboard.press('Escape');await graph.waitFor({state:'hidden'});
   });
   await checkPopup('Launcher','#oapp-launcher-modal-close-btn',async()=>{
    stage='OAPP launcher shallow catalogue';const [response]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps'),page.evaluate(()=>window.openOappLauncherModal())]);
    assert.equal(new URL(response.url()).searchParams.get('loadChildren'),null);const raw=await response.json();assert.equal(raw.isError,false);assert.ok(Array.isArray(raw.result));assert.equal(raw.result.length,popupGroup==='web5-depth'?1:0);
    await page.waitForFunction(expected=>document.getElementById('oapp-launcher-status').textContent===expected,popupGroup==='web5-depth'?'1 OAPP':'0 OAPPs');
    if(popupGroup==='web5-depth'){
     stage='OAPP launcher category';assert.ok((await page.locator('#oapp-store-grid').textContent()).includes('OAPP type: GeneratedCodeOnly'));await page.locator('#oapp-launcher-search').fill('GeneratedCodeOnly');assert.equal(await page.locator('#oapp-launcher-status').textContent(),'1 OAPP');
     stage='Open the saved OAPP through its View details button';
     await page.locator('#oapp-store-grid .oapp-store-card').filter({hasText:catalogueName}).getByRole('button',{name:'View details',exact:true}).click();await page.waitForFunction(()=>document.getElementById('oapp-launcher-status').textContent==='OAPP details');assert.ok((await page.locator('#oapp-store-grid').textContent()).includes(catalogueName));
     stage='OAPP launcher browse return';await page.locator('#oapp-launcher-browse-btn').click();await page.waitForFunction(()=>document.getElementById('oapp-launcher-status').textContent==='1 OAPP');
    }
    stage='OAPP Launcher search hides a nonmatching native record';
    const launcher=page.locator('#oapp-launcher-modal-block');
    await launcher.locator('#oapp-launcher-search').fill('no matching OAPP');
    assert.equal(await launcher.locator('.oapp-store-card').count(),0);
    assert.equal(await launcher.locator('#oapp-launcher-browse-btn').isHidden(),true);
    stage='Refresh OAPP Launcher and read the exact persisted identity';
    await launcher.locator('#oapp-launcher-search').clear();
    const [refresh]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/oapps'&&new URL(r.url()).searchParams.get('loadChildren')===null),
     launcher.locator('#oapp-launcher-refresh-btn').click()
    ]);
    assert.equal(refresh.status(),200);
    const refreshed=await refresh.json();assert.equal(refreshed.isError,false);
    assert.deepEqual(refreshed.result.map(app=>app.id),raw.result.map(app=>app.id));
    await launcher.getByRole('heading',{name:catalogueName,exact:true}).waitFor({state:'visible'});
    stage='Open the real STARNET CLI guide and dismiss Launcher with Escape';
    await verifyPublicTab('https://starnet.oasisomniverse.one/#cli',()=>launcher.getByRole('link',{name:'STARNET CLI',exact:true}).click());
    await page.keyboard.press('Escape');await launcher.waitFor({state:'hidden'});
   });
   await checkPopup('SocialGraph','#social-graph-modal-close-btn',async()=>{
    stage='Open direct Social Graph with the persisted contact';
    await visitSignedInRoute('/social-graph');
    await page.waitForFunction(()=>document.getElementById('social-graph-status')?.textContent.includes('1 messaging contacts'));
    const contact=page.locator('#social-graph-svg [data-contact-id="'+recipient.avatar.id.toLowerCase()+'"]');
    await contact.waitFor({state:'visible'});
    assert.equal(await page.locator('#social-graph-svg circle').count(),2);
    const more=page.locator('#social-graph-more-btn');
    if(popupGroup==='social-graph-pages'){
     stage='Load the exact second persisted contact from native message offset 50';
     const earlier=page.locator('#social-graph-svg [data-contact-id="'+earlierContact.avatar.id.toLowerCase()+'"]');
     const read=async(offset,action)=>{
      const [response]=await Promise.all([
       page.waitForResponse(reply=>{
        const url=new URL(reply.url());
        return url.pathname==='/api/messaging/messages'&&url.searchParams.get('offset')===String(offset)&&url.searchParams.get('limit')==='50';
       }),
       action()
      ]);
      assert.equal(response.status(),200);
      const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
      assert.equal(body.isError,false);
      return body.result;
     };
     await earlier.waitFor({state:'hidden'});
     const next=await read(50,()=>more.click());
     assert.deepEqual(next.map(message=>message.fromAvatarId),[earlierContact.avatar.id]);
     await earlier.waitFor({state:'visible'});
     await contact.waitFor({state:'visible'});
     await more.waitFor({state:'hidden'});
     stage='Refresh the graph from native message offset 0 and close with Escape';
     const refreshed=await read(0,()=>page.locator('#social-graph-refresh-btn').click());
     assert.equal(refreshed.length,50);
     assert.ok(refreshed.every(message=>message.fromAvatarId===recipient.avatar.id));
     await earlier.waitFor({state:'hidden'});
     await contact.waitFor({state:'visible'});
     await page.keyboard.press('Escape');
     await page.locator('#social-graph-modal-block').waitFor({state:'hidden'});
     return;
    }
    assert.equal(await more.isVisible(),false);
    if(popupGroup==='social-graph-direct')return;
    stage='Social graph composer handoff';await contact.focus();await contact.press('Enter');
    const messaging=page.locator('#messaging-modal-block');
    await messaging.waitFor({state:'visible'});
    await messaging.getByRole('log').getByText(messageText,{exact:true}).waitFor({state:'visible'});
    await messaging.locator('.oasis-chat__composer').waitFor({state:'visible'});
    assert.equal(sentMessage,0,'Contact navigation must never send a message');
    await page.goBack();
    await page.locator('#social-graph-modal-block.is-selected').waitFor({state:'visible'});
   });
   await checkPopup('ActivityFeed','#activity-feed-modal-close-btn',async()=>{
    stage='Activity feed native empty read';
    await page.evaluate(()=>window.openActivityFeedModal());
    await page.waitForFunction(()=>document.getElementById('activity-feed-status').textContent==='No activity yet.');
    assert.equal(await page.locator('#activity-feed-list').textContent(),'');
    assert.equal(await page.locator('#activity-feed-type-sel option').count(),1);
    stage='Activity feed refresh';
    const refreshed=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/karma/activity');
    await page.locator('#activity-feed-refresh-btn').click();
    const raw=await(await refreshed).json(),result=typeof raw.isError==='boolean'?raw:raw.result;
    console.log('PORTAL_STARTUP_ACTIVITY_SHAPE:'+JSON.stringify({topKeys:Object.keys(raw),isErrorType:typeof raw.isError,resultArray:Array.isArray(raw.result),innerKeys:raw.result&&!Array.isArray(raw.result)&&typeof raw.result==='object'?Object.keys(raw.result):[],innerErrorType:typeof raw.result?.isError}));
    assert.equal(result.isError,false);assert.deepEqual(result.result,[]);
    await page.waitForFunction(()=>document.getElementById('activity-feed-status').textContent==='No activity yet.');
   });
   await checkPopup('NFT','#nft-modal-close-btn',async()=>{
   const nftPaths=[
    '/api/nft/load-all-nfts-for-avatar/'+account.avatar.id,
    '/api/nft/load-all-geo-nfts-for-avatar/'+account.avatar.id,
    '/api/oland/load-all-olands',
    '/api/oland/get-oland-price'
   ];
   const readCatalogue=async action=>{
    const [responses]=await Promise.all([
     Promise.all(nftPaths.map(path=>page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()===path&&r.request().method()==='GET'))),
     action()
    ]);
    return Promise.all(responses.map(async response=>{
     assert.equal(response.status(),200);
     const raw=await response.json();
     const body=typeof raw.isError==='boolean'?raw:raw.result;
     assert.equal(body.isError,false);
     return body.result;
    }));
   };
   stage='Read all four native NFT Wallet feeds';
   const initialCatalogue=await readCatalogue(()=>page.locator('#dash-card-nfts').click());
   await page.waitForFunction(()=>['standard','geo','oland'].every(kind=>
    !document.getElementById('nft-empty-'+kind).hidden&&document.getElementById('nft-error-'+kind).hidden));
   stage='Refresh all four native NFT Wallet feeds and compare the rendered state';
   const refreshedCatalogue=await readCatalogue(()=>page.locator('#nft-refresh-btn').click());
   assert.deepEqual(refreshedCatalogue,initialCatalogue);
   await page.waitForFunction(()=>['standard','geo','oland'].every(kind=>
    !document.getElementById('nft-empty-'+kind).hidden&&document.getElementById('nft-error-'+kind).hidden));
   stage='NFT grouping';await page.locator('#nft-group-by-collection').check();
   assert.equal(await page.locator('#nft-empty-standard').isVisible(),true);
   assert.equal(await page.locator('#nft-error-standard').isVisible(),false);
   stage='NFT tabs';
   for(const tab of ['geo','oland']){
    await page.locator('#nft-modal-block [data-tab="'+tab+'"]').click();
    await page.locator('#nft-tab-'+tab).waitFor({state:'visible'});
   }
   });
   await checkPopup('Data','#data-modal-close-btn',async()=>{
   stage='Data browse';const dataRead=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/data/load-holons-for-parent');
   await page.locator('#dash-card-holons').click();
   const raw=await (await dataRead).json();assert.equal(raw.result.isError,false,'Real Data result');
   assert.ok(Array.isArray(raw.result.result),'Real Data list');
   await page.waitForFunction(n=>document.getElementById('data-modal-status').hidden&&
    document.querySelectorAll('#data-browse-grid .data-holon-card').length===n,raw.result.result.length);
   assert.equal(dataReads,1);
   stage='Dismiss the loaded Data popup with Escape';
   const dataPopup=page.locator('#data-modal-block');
   await dataPopup.waitFor({state:'visible'});
   await page.keyboard.press('Escape');
   await dataPopup.waitFor({state:'hidden'});
   await page.locator('#dashboard').waitFor({state:'visible'});
   assert.equal(holonDeletes,0);
   });
   await checkPopup('DataChildren','#data-modal-close-btn',async()=>{
    stage='Open the real stored parent record';
    await page.locator('#dash-card-holons').click();
    await page.locator('#data-browse-grid [data-holon-idx="'+dataParentId+'"]').click();
    const detail=page.locator('#data-detail-panel');
    await detail.getByText('Owned parent holon',{exact:true}).first().waitFor({state:'visible'});

    stage='Load child holons from native WEB4';
    const [reply]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/data/load-holons-for-parent'&&
     r.request().postDataJSON().id===dataParentId),detail.getByRole('button',{name:'Load child holons',exact:true}).click()]);
    assert.equal(reply.status(),200);
    const response=(await reply.json()).result;
    assert.equal(response.isError,false);
    assert.deepEqual(response.result.map(row=>row.id),[dataChildId]);

    stage='Open the linked child and verify independent Mongo readback';
    await detail.locator('[data-holon-idx="'+dataChildId+'"]').click();
    assert.equal(await detail.locator('#data-detail-title').textContent(),'Owned linked child');
    const read=await context.request.post(proxyOrigin+'/api/data/load-holon',{headers:{Authorization:'Bearer '+ownedToken},
     data:{id:dataChildId,providerType:'MongoDBOASIS',loadChildren:false,recursive:false}});
    assert.equal(read.status(),200);
    const stored=(await read.json()).result;
    assert.equal(stored.isError,false);assert.equal(stored.result.id,dataChildId);
    assert.equal(stored.result.parentHolonId,dataParentId);
    assert.equal(stored.result.createdByAvatarId,account.avatar.id);
    assert.equal(stored.result.metaData.data,dataChildImage);

    stage='Preview and download the stored file bytes';
    const image=detail.getByRole('img',{name:'owned-child.png'});
    await image.waitFor({state:'visible'});
    await page.waitForFunction(()=>document.querySelector('#data-detail-panel img[alt="owned-child.png"]')?.naturalWidth===1);
    const [download]=await Promise.all([page.waitForEvent('download'),detail.getByRole('button',{name:/Download owned-child\.png/}).click()]);
    assert.equal(download.suggestedFilename(),'owned-child.png');
    const stream=await download.createReadStream();
    const chunks=[];for await(const chunk of stream)chunks.push(chunk);
    assert.equal(Buffer.concat(chunks).toString('base64'),dataChildImage);
    assert.equal(dataReads,2);
    await detail.locator('#data-detail-back-btn').click();
    await detail.waitFor({state:'hidden'});
    await page.locator('#data-browse-grid [data-holon-idx="'+dataParentId+'"]').waitFor({state:'visible'});
   });
   await checkPopup('DataExport','#data-modal-close-btn',async()=>{
    stage='Data export actual browse snapshot';
    const browse=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/data/load-holons-for-parent'&&r.request().method()==='POST');
    await page.locator('#dash-card-holons').click();const raw=await(await browse).json();
    assert.equal(raw.result.isError,false);assert.ok(Array.isArray(raw.result.result));
    const expected=raw.result.result.find(h=>h.id===dataExportRecordId);assert.ok(expected);
    assert.equal(expected.metaData.CaseSensitiveKey,'Value café 記録');
    await page.locator('#data-browse-grid [data-holon-idx="'+dataExportRecordId+'"]').click();
    stage='Data actual browser clipboard';
    await page.locator('#data-detail-copy-id-btn').click();
    await page.waitForFunction(()=>document.getElementById('data-detail-action-status').textContent==='Record ID copied.');
    assert.equal(await page.evaluate(()=>navigator.clipboard.readText()),dataExportRecordId);
    stage='Data actual JSON download';
    const [download]=await Promise.all([page.waitForEvent('download'),page.locator('#data-detail-export-btn').click()]);
    assert.equal(download.suggestedFilename(),'oasis-record-'+dataExportRecordId+'.json');
    const stream=await download.createReadStream();assert.ok(stream);
    const chunks=[];for await(const chunk of stream)chunks.push(chunk);
    const bytes=Buffer.concat(chunks);assert.ok(bytes.length>0);
    const exported=JSON.parse(bytes.toString('utf8'));assert.deepEqual(exported,expected,'Actual file equals the real loaded API record');
    await page.waitForFunction(()=>document.getElementById('data-detail-action-status').textContent==='JSON download started.');
    stage='Data independent stored record readback';
    const stored=await context.request.post(proxyOrigin+'/api/data/load-holon',{headers:{Authorization:'Bearer '+ownedToken},
     data:{id:dataExportRecordId,providerType:'MongoDBOASIS',loadChildren:false,recursive:false}});
    const result=await stored.json();assert.equal(stored.status(),200);assert.equal(result.result.isError,false);
    assert.equal(result.result.result.id,exported.id);assert.equal(result.result.result.createdByAvatarId,account.avatar.id);
    assert.equal(result.result.result.metaData.CaseSensitiveKey,exported.metaData.CaseSensitiveKey);
    assert.equal(dataReads,1,'Clipboard/download reuse the loaded record');
    stage='Data detail action cleanup';
    await page.locator('#data-detail-back-btn').click();
    assert.equal(await page.evaluate(()=>['data-detail-copy-id-btn','data-detail-export-btn'].every(id=>{
     const button=document.getElementById(id);return button.disabled&&button.onclick===null;
    })&&document.getElementById('data-detail-action-status').hidden),true);
   });
   await checkPopup('DataSearch','#data-modal-close-btn',async()=>{
    stage='Data search initial browse';await page.locator('#dash-card-holons').click();
    await page.waitForFunction(()=>document.getElementById('data-modal-status').hidden);
    await page.locator('#data-modal-block [data-tab="search"]').click();
    await page.locator('#data-search-query').fill(dataName);
    if(popupGroup==='data-search-fields'){
     const name=page.locator('#data-search-in-name'), description=page.locator('#data-search-in-desc');
     for(const [field,category] of [['Name','nature'],['Description','city']]){
      stage='Data search matches only the selected '+field+' field';
      await name.setChecked(field==='Name');
      await description.setChecked(field==='Description');
      const [response]=await Promise.all([
       page.waitForResponse(r=>new URL(r.url()).pathname==='/api/search'&&r.request().method()==='POST'),
       page.locator('#data-search-btn').click()
      ]);
      assert.equal(response.status(),200);
      const body=await response.json();
      const expected=dataSearchRecords.find(record=>record.category===category);
      assert.equal(body.isError,false);
      assert.deepEqual(body.result.searchResultHolons.map(holon=>holon.id),[expected.id]);
      await page.locator('#data-search-results [data-holon-idx="'+expected.id+'"]').waitFor({state:'visible'});
      assert.equal(await page.locator('#data-search-results .data-holon-card').count(),1);
     }
     assert.equal(dataSearchRequests,2);
     return;
    }
    await page.locator('#data-search-in-meta').check();
    await page.locator('#data-search-meta-key').fill('category');await page.locator('#data-search-meta-val').fill('nature');
    stage='Data search real metadata match';
    const filtered=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/search'&&r.request().method()==='POST');
    await page.locator('#data-search-btn').click();
    const first=await(await filtered).json();assert.equal(first.isError,false,first.message);assert.equal(first.result.numberOfResults,1);
    assert.deepEqual(first.result.searchResultHolons.map(h=>h.id),[dataSearchRecords.find(r=>r.category==='nature').id]);
    await page.waitForFunction(()=>document.querySelectorAll('#data-search-results .data-holon-card').length===1);
    stage='Data search ignores hidden stale filter';
    await page.locator('#data-search-in-meta').uncheck();
    const unfiltered=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/search'&&r.request().method()==='POST');
    await page.locator('#data-search-btn').click();
    const second=await(await unfiltered).json();assert.equal(second.isError,false,second.message);assert.equal(second.result.numberOfResults,2);
    assert.deepEqual(second.result.searchResultHolons.map(h=>h.id).sort(),dataSearchRecords.map(r=>r.id).sort());
    assert.ok(!second.result.searchResultHolons.some(h=>h.id===dataSearchForeignId),'Authenticated ownership excludes another avatar');
    await page.waitForFunction(()=>document.querySelectorAll('#data-search-results .data-holon-card').length===2);
    stage='Data search incomplete metadata is explicit';
    await page.locator('#data-search-in-meta').check();await page.locator('#data-search-meta-val').fill('');
    await page.locator('#data-search-btn').click();
    await page.waitForFunction(()=>document.getElementById('data-modal-status').textContent.includes('Enter the metadata value'));
    assert.equal(dataSearchRequests,2);assert.equal(dataReads,1);
    stage='Data search real provider validation';
    const [invalidResponse,invalidReply]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname==='/api/search'&&r.request().method()==='POST'),
     page.evaluate(async query=>{
      const reply=await window.oasisClient.search.search({searchOnlyForCurrentAvatar:true,recursive:false,
       metaKeyValuePairMatchMode:2147483647,
       searchGroups:[{kind:'text',searchQuery:query,holonType:'All',searchHolons:true,searchAvatars:false,
        holonSearchParams:{searchAllFields:false,name:true,description:true,metaData:false}}]});
      return {isError:reply.isError,noResult:reply.raw?.result==null};
     },dataName)
    ]);
    assert.equal(invalidResponse.status(),200,'Logical provider validation reached the actual action, not HTTP model rejection');
    assert.equal(invalidReply.isError,true,'Legacy test-data configuration cannot fabricate search success');
    assert.equal(invalidReply.noResult,true);assert.equal(dataSearchRequests,3);

   });
   await checkPopup('DataWrite','#data-modal-close-btn',async()=>{
    const explicit=popupGroup==='data-controls';
    const offchain=popupGroup==='data-offchain';
    stage='Data create form';await page.locator('#dash-card-holons').click();
    await page.waitForFunction(()=>document.getElementById('data-modal-status').hidden);
    const tab=offchain?'offchain':'save';
    await page.locator('#data-modal-block [data-tab="'+tab+'"]').click();
    await page.locator('#data-'+tab+'-name').fill(dataName);
    await page.locator('#data-'+tab+'-desc').fill('Owned create read delete journey');
    if(explicit)await page.locator('#data-save-type').selectOption({label:'Holon'});
    if(explicit||offchain)await page.locator('#data-'+tab+'-provider').selectOption('MongoDBOASIS');
    else assert.equal(await page.locator('#data-save-provider').inputValue(),'','Keep default provider selection');
    stage='Data create';const create=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/data/save-holon'&&r.request().method()==='POST');
    await page.locator('#data-'+tab+'-btn').click();const created=await (await create).json();
    assert.equal(created.result.isError,false,'Real conditional create');savedHolonId=created.result.result.id;
    assert.match(savedHolonId,/^[0-9a-f-]{36}$/i);assert.equal(created.result.result.name,dataName);
    stage='Data point read';await page.locator('#data-modal-block [data-tab="load"]').click();
    await page.locator('#data-load-id').fill(savedHolonId);
    if(explicit||offchain)await page.locator('#data-load-provider').selectOption('MongoDBOASIS');
    const point=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/data/load-holon'&&r.request().method()==='POST');
    await page.locator('#data-load-btn').click();const loaded=await (await point).json();
    assert.equal(loaded.result.isError,false);assert.equal(loaded.result.result.id,savedHolonId);assert.equal(loaded.result.result.description,'Owned create read delete journey');
    await page.locator('#data-load-result .data-holon-card').waitFor({state:'visible'});
    if(popupGroup==='data-edit'){
     stage='Data edit';await page.locator('#data-load-result .data-holon-card').click();
     await page.locator('#data-detail-edit-name').fill(dataName+' edited');
     await page.locator('#data-detail-edit-description').fill('Updated through detail form');
     await page.locator('#data-detail-edit-save').click();
     await page.waitForFunction(()=>document.getElementById('data-detail-edit-status')?.textContent==='Changes saved.');
     await page.locator('#data-detail-back-btn').click();
     stage='Data edited point read';const updatedRead=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/data/load-holon'&&r.request().method()==='POST');
     await page.locator('#data-load-btn').click();const updated=await(await updatedRead).json();
     assert.equal(updated.result.isError,false);assert.equal(updated.result.result.id,savedHolonId);
     assert.equal(updated.result.result.name,dataName+' edited');assert.equal(updated.result.result.description,'Updated through detail form');
    }
    stage='Data delete confirmation';await page.locator('#data-modal-block [data-tab="browse"]').click();
    const overlay=page.locator('#data-confirm-overlay');
    const deleteButton=page.locator('#data-browse-grid .data-card-delete[data-id="'+savedHolonId+'"]');
    if(explicit){
     stage='Browse the stored Data record through explicit Mongo routing';
     const readBrowse=async action=>{
      const [reply]=await Promise.all([page.waitForResponse(response=>
       new URL(response.url()).pathname==='/api/data/load-holons-for-parent'&&
       response.request().method()==='POST'&&response.request().postDataJSON().providerType==='MongoDBOASIS'),action()]);
      assert.equal(reply.status(),200);
      const body=(await reply.json()).result;
      assert.equal(body.isError,false);
      assert.ok(body.result.some(row=>row.id===savedHolonId));
      await deleteButton.waitFor({state:'visible'});
     };
     await readBrowse(()=>page.locator('#data-provider-select').selectOption('MongoDBOASIS'));
     stage='Cancel Data deletion and refresh the stored record';
     await deleteButton.click();
     await overlay.waitFor({state:'visible'});
     await overlay.locator('#data-confirm-cancel-btn').click();
     await overlay.waitFor({state:'hidden'});
     assert.equal(holonDeletes,0);
     await readBrowse(()=>page.locator('#data-refresh-btn').click());
    }
    await deleteButton.click();
    await overlay.waitFor({state:'visible'});
    const deletion=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/data/delete-holon'&&r.request().method()==='DELETE');
    const after=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/data/load-holons-for-parent'&&r.request().method()==='POST');
    stage='Data delete';await page.locator('#data-confirm-delete-btn').click();const deleted=await (await deletion).json();
    assert.equal(deleted.result.isError,false);assert.equal(deleted.result.result.id,savedHolonId,'Acknowledged deleted holon identity');
    const remaining=await (await after).json();assert.equal(remaining.result.isError,false);assert.ok(Array.isArray(remaining.result.result));
    assert.ok(!remaining.result.result.some(row=>row.id===savedHolonId));
    await deleteButton.waitFor({state:'detached'});
    await page.locator('#data-modal-status.data-status--success').getByText('Holon deleted.',{exact:true}).waitFor({state:'visible'});
    assert.equal(holonSaves,popupGroup==='data-edit'?2:1);assert.equal(pointReads,popupGroup==='data-edit'?2:1);assert.equal(holonDeletes,1);
   });
   await checkPopup('ClanLeave','#clan-close-btn',async()=>{
    stage='Clan member self leave selection';await page.evaluate(()=>window.openClanModal());await page.locator('[data-clan-view="'+clanId+'"]').click();
    const leave=page.locator('#clan-leave-btn');await leave.waitFor({state:'visible'});assert.equal(await page.locator('#clan-edit-form').count(),0,'Member does not have owner controls');
    stage='Clan acknowledged member self leave';const responsePromise=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/clan/'+clanId+'/members/'+account.avatar.id&&r.request().method()==='DELETE');
    await leave.click();const response=await responsePromise,raw=await response.json(),reply=typeof raw.isError==='boolean'?raw:raw.result;assert.equal(response.status(),200);assert.equal(reply.isError,false);assert.equal(reply.result,true);assert.equal(clanMemberRemovals,1);
    await page.waitForFunction(()=>!document.getElementById('clan-leave-btn')&&document.getElementById('clan-detail-panel')?.textContent.includes('MEMBERS (1)'));
    stage='Clan self leave persisted membership';const stored=await recipient.call('self leave owner readback','GET','/api/clan/'+clanId,undefined,recipientToken,true);assert.equal(stored.id,clanId);assert.equal(stored.ownerAvatarId,recipient.avatar.id);assert.deepEqual(stored.memberIds,[recipient.avatar.id]);
    stage='Clan self leave writer identity';httpFacts.push({path:'/api/clan/{id}',status:200,isError:false,routingMessage:'Actual leaving member is recorded writer: '+String(stored.modifiedByAvatarId===account.avatar.id)});assert.equal(stored.modifiedByAvatarId,account.avatar.id,'Mutation records the authenticated actor rather than the owner');
   });
   await checkPopup('ClanMembership','#clan-close-btn',async()=>{
    stage='Clan existing member selection';await page.evaluate(()=>window.openClanModal());
    await page.locator('[data-clan-view="'+clanId+'"]').click();
    const remove=page.locator('[data-clan-remove="'+recipient.avatar.id+'"]');await remove.waitFor({state:'visible'});
    assert.ok((await page.locator('#clan-detail-panel').textContent()).includes('MEMBERS (2)'));
    stage='Clan acknowledged member removal';const responsePromise=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/clan/'+clanId+'/members/'+recipient.avatar.id&&r.request().method()==='DELETE');
    await remove.click();const response=await responsePromise,raw=await response.json(),reply=typeof raw.isError==='boolean'?raw:raw.result;assert.equal(response.status(),200);assert.equal(reply.isError,false);assert.equal(reply.result,true);assert.equal(clanMemberRemovals,1);
    await page.waitForFunction(id=>!document.querySelector('[data-clan-remove="'+id+'"]')&&document.getElementById('clan-detail-panel')?.textContent.includes('MEMBERS (1)'),recipient.avatar.id);
    stage='Clan member removal persisted readback';const stored=await recipient.call('removed membership readback','GET','/api/clan/'+clanId,undefined,recipientToken,true);assert.equal(stored.id,clanId);assert.equal(stored.ownerAvatarId,account.avatar.id);assert.deepEqual(stored.memberIds,[account.avatar.id]);
   });
   await checkPopup('Clan','#clan-close-btn',async()=>{
    stage='Clan create form';await page.evaluate(()=>window.openClanModal());await page.waitForFunction(()=>document.getElementById('clan-browse-list').textContent.includes('No clans found.'));
    await page.locator('#clan-modal-block [data-tab="create"]').click();await page.locator('#clan-create-name').fill(clanName);await page.locator('#clan-create-desc').fill('Owned clan journey');
    stage='Clan create';const [createResponse]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname==='/api/clan'&&r.request().method()==='POST'),page.locator('#clan-create-btn').click()]);
    const createdRaw=await createResponse.json(),created=typeof createdRaw.isError==='boolean'?createdRaw:createdRaw.result;assert.equal(created.isError,false);clanId=created.result.id;assert.match(clanId,/^[0-9a-f-]{36}$/i);
    assert.equal(created.result.ownerAvatarId,account.avatar.id);assert.ok(created.result.memberIds.includes(account.avatar.id));
    await page.locator('#clan-edit-form').waitFor({state:'attached'});await page.locator('#clan-detail-panel details summary').click();
    stage='Clan edit';await page.locator('#clan-edit-name').fill(clanName+' edited');await page.locator('#clan-edit-description').fill('Edited clan journey');await page.locator('#clan-edit-form button').click();
    await page.waitForFunction(name=>document.querySelector('#clan-detail-panel h3')?.textContent===name,clanName+' edited');
    stage='Clan add member';await page.locator('#clan-add-username').fill(recipient.username);await page.locator('#clan-add-member-form button').click();
    await page.locator('[data-clan-remove="'+recipient.avatar.id+'"]').waitFor({state:'visible'});
    const native=await recipient.call('owned clan member readback','GET','/api/clan/'+clanId,undefined,recipientToken,true);assert.equal(native.name,clanName+' edited');assert.equal(native.description,'Edited clan journey');assert.ok(native.memberIds.includes(recipient.avatar.id));
    if(popupGroup==='clan'){
     const modal=page.locator('#clan-modal-block');
     const browsePath='/api/clan', detailPath=browsePath+'/'+clanId;
     const read=async(path,action)=>{
      const [response]=await Promise.all([page.waitForResponse(r=>new URL(r.url()).pathname===path&&r.request().method()==='GET'),action()]);
      const raw=await response.json(), body=typeof raw.isError==='boolean'?raw:raw.result;
      assert.equal(response.status(),200);assert.equal(body.isError,false);return body.result;
     };
     stage='Browse and Refresh show the exact stored Clan';
     const browsed=await read(browsePath,()=>modal.locator('[data-tab="browse"]').click());
     const refreshed=await read(browsePath,()=>modal.locator('#clan-refresh-btn').click());
     for(const rows of [browsed,refreshed])assert.ok(rows.some(row=>row.id===clanId&&row.name===native.name));
     await modal.locator('#clan-browse-list').getByText(native.name,{exact:true}).waitFor();
     stage='Clan Detail and Refresh details read back the selected Clan';
     const detail=await read(detailPath,()=>modal.locator('[data-tab="detail"]').click());
     const reloaded=await read(detailPath,()=>modal.locator('#clan-detail-refresh-btn').click());
     for(const record of [detail,reloaded]){
      assert.equal(record.id,clanId);
      assert.equal(record.description,native.description);
      assert.deepEqual(record.memberIds,native.memberIds);
     }
     await modal.locator('#clan-detail-panel h3').getByText(native.name,{exact:true}).waitFor();
    }
    stage='Clan delete';page.once('dialog',dialog=>dialog.accept());await page.locator('#clan-delete-btn').click();await page.waitForFunction(()=>document.getElementById('clan-browse-list').textContent.includes('No clans found.')&&document.getElementById('clan-stat-total').textContent==='0');
    if(popupGroup==='clan'){
     stage='Dismiss Clan with Escape after the native lifecycle';
     await page.keyboard.press('Escape');
     await page.locator('#clan-modal-block').waitFor({state:'hidden'});
     await page.waitForURL(origin+'/portal.html');
    }
    assert.equal(clanCreates,1);assert.equal(clanUpdates,1);assert.equal(clanMembers,1);assert.equal(clanDeletes,1);
   });
   await checkPopup('Chat','#messaging-modal-close-btn',async()=>{
    stage='Chat start';await page.locator('#dash-card-messages').click();await page.locator('#messaging-modal-block [data-tab="chat"]').click();
    await page.waitForFunction(()=>document.getElementById('msg-active-sessions').textContent.includes('No active chats.'));
    await page.locator('#msg-chat-recipient').fill(recipient.avatar.id);
    const start=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/chat/start-new-chat-session');await page.locator('#msg-start-session-btn').click();
    const startRaw=await(await start).json(),started=typeof startRaw.isError==='boolean'?startRaw:startRaw.result;
    assert.equal(started.isError,false);chatId=started.result;assert.ok(typeof chatId==='string'&&chatId.length>0);
    await page.locator('#msg-chat-session-wrap').waitFor({state:'visible'});
    const pageMessages=[];
    if(popupGroup==='chat-controls'){
     stage='Persist 50 earlier messages through the real participant chat API';
     for(let i=0;i<50;i++){
      const text='Owned history row '+String(i).padStart(2,'0')+' '+process.env.GITHUB_RUN_ID;
      const id=await recipient.call('owned chat history seed','POST','/api/chat/send-message/'+chatId,text,recipientToken);
      assert.ok(id);
      pageMessages.push(text);
     }
    }
    stage='Chat send';await page.locator('#msg-chat-input').fill(messageText);await page.locator('#msg-chat-send-btn').click();
    await page.waitForFunction(value=>document.getElementById('msg-chat-messages').textContent.includes(value),messageText);
    stage='Chat participant readback';const history=await recipient.call('participant history','GET','/api/chat/history/'+encodeURIComponent(chatId)+'?limit=50&offset=0',undefined,recipientToken);
    assert.ok(Array.isArray(history));assert.equal(history.filter(row=>row.message===messageText||row.content===messageText).length,1);
    stage='Chat resume';
    await page.locator('#msg-chat-choose-btn').click();
    const resume=page.locator('[data-chat-resume="'+chatId+'"]');
    if(popupGroup==='chat-controls'){
     stage='Refresh active chats and verify the exact saved session';
     const [refreshed]=await Promise.all([
      page.waitForResponse(response=>new URL(response.url()).pathname==='/api/chat/active-sessions'&&response.request().method()==='GET'),
      page.locator('#msg-chat-refresh-sessions').click()
     ]);
     assert.equal(refreshed.status(),200);
     const raw=await refreshed.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
     assert.equal(body.isError,false);
     assert.ok(body.result.some(row=>row.id===chatId));
    }
    await resume.click();
    if(popupGroup==='chat-controls'){
     stage='Load native chat history at offset 50 and append its exact earlier message';
     const more=page.locator('#msg-chat-older-btn');
     const list=page.locator('#msg-chat-messages');
     const first=list.getByText(pageMessages[0],{exact:true});
     await more.waitFor({state:'visible'});
     assert.equal(await first.count(),0);
     const [older]=await Promise.all([
      page.waitForResponse(response=>{
       const url=new URL(response.url());
       return url.pathname==='/api/chat/history/'+chatId&&url.searchParams.get('limit')==='50'&&url.searchParams.get('offset')==='50';
      }),
      more.click()
     ]);
     assert.equal(older.status(),200);
     const raw=await older.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
     assert.equal(body.isError,false);
     assert.deepEqual(body.result.map(row=>row.message||row.content),[pageMessages[0]]);
     await first.waitFor({state:'visible'});
     await more.waitFor({state:'hidden'});
     assert.equal(await list.locator('.msg-chat-bubble-text').count(),51);
     stage='Native active chat refresh and history pagination verified';
     return;
    }
    await page.waitForFunction(value=>document.getElementById('msg-chat-messages').textContent.includes(value),messageText);
    stage='Chat end';
    let ready,release,acknowledged;
    if(popupGroup==='chat-renewal'){
     acknowledged=new Promise(resolve=>{ready=resolve;});
     heldChatEnd={ready,release:new Promise(resolve=>{release=resolve;})};
    }
    const endResponse=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/chat/end-chat-session/'+chatId);
    try{
     await page.locator('#msg-end-session-btn').click();
     if(heldChatEnd){
      stage='Renew while the real end-chat acknowledgement is held';
      await Promise.race([acknowledged,endResponse.then(()=>assert.fail('End-chat response was delivered before renewal'))]);
      stage='Chat renew authenticated browser session';
      assert.equal(await page.evaluate(async()=>{
       const previous=window.oasisClient.http.tokenStore.getToken();
       return !!previous&&await window.refreshPortalSession()&&window.oasisClient.http.tokenStore.getToken()!==previous;
      }),true,'Native renewal must change the active token before the acknowledgement is released.');
      stage='Chat controls remain pending after renewal';
      assert.ok(await page.locator('#msg-end-session-btn').isDisabled());
     }
    }finally{
     release?.();
     heldChatEnd=undefined;
    }
    stage='Chat browser receives native acknowledgement';
    const endRaw=await(await endResponse).json(),ended=typeof endRaw.isError==='boolean'?endRaw:endRaw.result;assert.equal(ended.isError,false);assert.equal(ended.result,true);
    stage='Chat closed and active list refreshed';
    await page.waitForFunction(()=>document.getElementById('msg-no-session').hidden===false&&document.getElementById('msg-active-sessions').textContent.includes('No active chats.'));
    stage='Chat participant verifies persisted termination';
    const sessions=await recipient.call('participant ended sessions','GET','/api/chat/active-sessions',undefined,recipientToken);assert.ok(Array.isArray(sessions));assert.ok(!sessions.some(row=>row.id===chatId));
    assert.equal(chatStarts,1);assert.equal(chatSends,1);assert.equal(chatEnds,1);
   });
   await checkPopup('DirectoryMessage','#messaging-modal-close-btn',async()=>{
    stage='Directory search';await page.locator('#dashboard button[onclick*="openSearchModal"]').click();
    await page.locator('#search-avatar-input').fill(recipient.username);await page.locator('#search-avatar-btn').click();
    await page.locator('[data-search-message="'+recipient.avatar.id+'"]').waitFor({state:'visible'});
    stage='Directory compose';await page.locator('[data-search-message="'+recipient.avatar.id+'"]').click();
    await page.locator('#messaging-tab-send').waitFor({state:'visible'});
    assert.equal(await page.locator('#msg-to-avatar').inputValue(),recipient.avatar.id);assert.equal(sentMessage,0,'Directory handoff must not send');
    await page.locator('#msg-body').fill(messageText);await page.locator('#msg-send-btn').click();
    await page.waitForFunction(()=>document.getElementById('messaging-modal-status').textContent==='Message sent.');
    stage='Directory recipient readback';const inbox=await recipient.call('directory recipient native inbox','GET','/api/messaging/messages?limit=50&offset=0',undefined,recipientToken);
    assert.equal(inbox.filter(row=>row.content===messageText&&row.fromAvatarId===account.avatar.id&&row.toAvatarId===recipient.avatar.id).length,1);assert.equal(sentMessage,1);
    stage='Directory return';await page.locator('#messaging-modal-close-btn').click();await page.waitForURL(url=>url.pathname==='/search');
    await page.locator('#search-modal-close-btn').click();await page.waitForURL(url=>url.pathname==='/');
   });
   await checkPopup('HyperDriveRefresh','#hd-close-btn',async()=>{
    const pathOf=request=>new URL(request.url()).pathname.toLowerCase();
    const settingsPath='/api/settings/hyperdrive-settings';
    const overviewPaths=new Set(['/api/hyperdrive/status','/api/hyperdrive/metrics']);
    const reads=[];
    const record=request=>{if(request.method()==='GET')reads.push(pathOf(request));};
    page.on('request',record);
    const tab=name=>page.locator('#hd-modal-block [data-tab="'+name+'"]');
    try{
     stage='HyperDrive refresh overview';
     const firstStatus=page.waitForResponse(r=>pathOf(r.request())==='/api/hyperdrive/status');
     const firstMetrics=page.waitForResponse(r=>pathOf(r.request())==='/api/hyperdrive/metrics');
     await page.locator('#dashboard .dash-qa-btn').filter({hasText:'HyperDrive'}).click();
     await Promise.all([firstStatus,firstMetrics]);
     stage='HyperDrive My routing refresh';
     await tab('settings').click();
     await page.locator('#hd-settings-form').waitFor({state:'visible'});
     const previousSettings=reads.filter(path=>path===settingsPath).length;
     const previousOverview=reads.filter(path=>overviewPaths.has(path)).length;
     const refreshed=page.waitForResponse(r=>r.request().method()==='GET'&&pathOf(r.request())===settingsPath);
     await page.locator('#hd-refresh-btn').click();
     assert.equal((await refreshed).status(),200);
     await page.locator('#hd-settings-form').waitFor({state:'visible'});
     assert.equal(reads.filter(path=>path===settingsPath).length,previousSettings+1);
     assert.equal(reads.filter(path=>overviewPaths.has(path)).length,previousOverview);
     stage='Save all six owned HyperDrive routing preferences';
     const form=page.locator('#hd-settings-form');
     const fields=Object.entries(hyperDrivePreferences);
     for(const [name,value] of fields){
      const control=form.locator('[name="'+name+'"]');
      if(typeof value==='boolean') await control.selectOption(String(value));
      else await control.fill(value);
     }
     const [saved,verified]=await Promise.all([
      page.waitForResponse(r=>r.request().method()==='PUT'&&pathOf(r.request())===settingsPath),
      page.waitForResponse(r=>r.request().method()==='GET'&&pathOf(r.request())===settingsPath),
      form.getByRole('button',{name:'Save routing preferences',exact:true}).click()
     ]);
     const responseResult=async response=>{
      assert.equal(response.status(),200);
      const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
      assert.equal(body.isError,false);
      return body.result;
     };
     assert.equal(await responseResult(saved),true);
     stage='Verify HyperDrive overrides from native independent readback';
     const persisted=await responseResult(verified);
     for(const [name,value] of fields){
      const actual=persisted.avatarOverrides[name];
      assert.equal(Array.isArray(actual)?actual.join(', '):actual,value);
     }
     await page.locator('#hd-settings-feedback').getByText('Routing preferences saved.',{exact:true}).waitFor();
     assert.equal(hyperDriveWrites,1);
     for(const [name,value] of fields) assert.equal(await form.locator('[name="'+name+'"]').inputValue(),String(value));
     stage='HyperDrive tab-specific controls';
     await tab('deliveries').click();
     assert.equal(await page.locator('#hd-refresh-btn').isHidden(),true);
     assert.equal(await page.locator('#hd-deliveries-refresh').isVisible(),true);
     await tab('storage').click();
     assert.equal(await page.locator('#hd-refresh-btn').isHidden(),true);
     assert.equal(await page.locator('#hd-storage-load').isVisible(),true);
    }finally{page.off('request',record);}
   });
   await checkPopup('HyperDrive','#hd-close-btn',async()=>{
    stage='HyperDrive status';const statusResponse=page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/hyperdrive/status');
    await page.locator('#dashboard .dash-qa-btn').filter({hasText:'HyperDrive'}).click();
    const raw=await(await statusResponse).json(),response=typeof raw.isError==='boolean'?raw:raw.result;assert.equal(response.isError,false);
    const status=response.result;assert.equal(typeof status.totalProviders,'number');
    await page.waitForFunction(count=>document.getElementById('hd-stat-count').textContent===String(count),status.totalProviders);
    stage='HyperDrive routing panels';for(const tab of ['failover','replication','loadbalance']){await page.locator('#hd-modal-block [data-tab="'+tab+'"]').click();assert.equal(await page.locator('#hd-tab-'+tab).isVisible(),true);}
    stage='HyperDrive routing preferences';await page.locator('#hd-modal-block [data-tab="settings"]').click();await page.locator('#hd-settings-form').waitFor({state:'visible'});
    assert.equal(await page.locator('#hd-settings-fields').isDisabled(),false);
   });
   await checkPopup('MessagingRealtime','#messaging-modal-close-btn',async()=>{
    stage='Open actual Messaging popup and connect isolated WebSocket';
    const socketOpened=page.waitForEvent('websocket',{predicate:socket=>new URL(socket.url()).pathname==='/ws/messaging'});
    const syncing=page.waitForResponse(response=>new URL(response.url()).pathname==='/api/messaging/sync'&&response.ok());
    await page.locator('#dash-card-messages').click();
    const [socket,firstSync]=await Promise.all([socketOpened,syncing,realtimeHandshake]);
    assert.equal(await firstSync.finished(),null);
    const sentId=require('node:crypto').randomUUID();
    stage='Send one native message and verify client delivery without HTTP catchup';
    preventRealtimeCatchup=true;
    try{
     const pushed=socket.waitForEvent('framereceived',{timeout:8000,predicate:frame=>{
      if(typeof frame.payload!=='string')return false;
      const event=JSON.parse(frame.payload);
      return event.type==='message'&&event.message?.content===messageText;
     }});
     const [stored,frame]=await Promise.all([
      recipient.call('owned live message','POST','/api/messaging/send',{id:sentId,toAvatarId:account.avatar.id,content:messageText},recipientToken),
      pushed
     ]);
     realtimeMessageId=stored.id;
     assert.equal(stored.id,sentId);
     assert.equal(JSON.parse(frame.payload).message.id,stored.id);
     assert.equal(JSON.parse(frame.payload).message.fromAvatarId,recipient.avatar.id);
     await page.locator('#msg-view').getByText(messageText,{exact:true}).waitFor({state:'visible',timeout:8000});
     assert.equal(await page.locator('#msg-view').getByText(messageText,{exact:true}).count(),1);
    }finally{releaseRealtimeCatchup();}
   });
   await checkPopup('MessagingRead','#messaging-modal-close-btn',async()=>{
    stage='Inbox unread state';await page.waitForFunction(()=>document.getElementById('dash-card-messages').textContent==='1 unread');
    await page.locator('#dash-card-messages').click();
    await page.locator('#messaging-modal-block [data-tab="notifications"]').click();
    await page.locator('#msg-notifications-list .msg-notification-row:not(.msg-notification-row--read)').first().waitFor({state:'visible'});
    stage='Inbox mark read';await page.locator('#msg-mark-read-btn').click();
    await page.waitForFunction(()=>document.getElementById('messaging-modal-status').textContent==='Inbox marked as read.');
    await page.waitForFunction(()=>document.querySelectorAll('#msg-notifications-list .msg-notification-row--read').length>0&&!document.querySelector('#msg-notifications-list .msg-notification-row:not(.msg-notification-row--read)'));
    stage='Inbox persisted readback';
    const messages=await account.call('marked native messages','GET','/api/messaging/messages?limit=50&offset=0',undefined,ownedToken);
    assert.equal(messages.find(row=>row.id===incomingMessageId)?.isRead,true);
    const notifications=await account.call('marked native notifications','GET','/api/messaging/notifications?limit=20&offset=0',undefined,ownedToken);
    assert.ok(incomingNotificationIds.every(id=>notifications.some(row=>row.id===id&&row.isRead===true)));
    stage='Inbox dashboard refresh';await page.waitForFunction(()=>document.getElementById('dash-card-messages').textContent==='1');
    assert.equal(markedMessages,1);assert.equal(markedNotifications,1);
   });
   await checkPopup('FilesWrite','#files-close-btn',async()=>{
    stage='Files upload form';await page.locator('#dash-card-files').click();
    await page.waitForFunction(()=>document.getElementById('files-stat-count').textContent==='0');
    await page.locator('#files-modal-block [data-tab="upload"]').click();
    await page.locator('#files-upload-input').setInputFiles({name:'owned-roundtrip.txt',mimeType:'text/plain',buffer:fileBytes});
    await page.locator('#files-upload-name').fill(fileDisplayName);
    await page.locator('#files-upload-desc').fill('Owned file roundtrip');
    stage='Files upload';const uploadResponse=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/files/upload-file');
    await page.locator('#files-upload-btn').click();const raw=await(await uploadResponse).json(),upload=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(upload.isError,false,'Actual file upload');fileId=upload.result.id;assert.match(fileId,/^[0-9a-f-]{36}$/i);
    await page.locator('[data-file-download="'+fileId+'"]').waitFor({state:'visible'});
    assert.ok((await page.locator('#files-list').textContent()).includes('Owned file roundtrip'));
    stage='Cancel deletion and refresh the persisted Files list';
    const remove=page.locator('[data-file-delete="'+fileId+'"]');
    page.once('dialog',dialog=>dialog.dismiss());
    await remove.click();
    assert.equal(fileDeletes,0);
    const [listReply]=await Promise.all([
     page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/files/get-all-files-stored-for-current-logged-in-avatar'&&r.request().method()==='GET'),
     page.locator('#files-refresh-btn').click()
    ]);
    assert.equal(listReply.status(),200);
    const listRaw=await listReply.json(), list=typeof listRaw.isError==='boolean'?listRaw:listRaw.result;
    assert.equal(list.isError,false);
    assert.equal(list.result.find(file=>file.id===fileId)?.fileName,fileDisplayName);
    await page.locator('#files-list').getByText(fileDisplayName,{exact:true}).waitFor();
    stage='Files download';const downloadEvent=page.waitForEvent('download');await page.locator('[data-file-download="'+fileId+'"]').click();
    const download=await downloadEvent;
    try{assert.equal(download.suggestedFilename(),fileDisplayName);const stream=await download.createReadStream();const chunks=[];for await(const chunk of stream)chunks.push(chunk);assert.deepEqual(Buffer.concat(chunks),fileBytes);}finally{await download.delete();}
    stage='Files delete';page.once('dialog',dialog=>dialog.accept());await page.locator('[data-file-delete="'+fileId+'"]').click();
    await page.waitForFunction(()=>document.getElementById('files-stat-count').textContent==='0'&&document.getElementById('files-list').textContent.includes('No files stored yet'));
    assert.equal(fileUploads,1);assert.equal(fileDeletes,1);
    stage='Dismiss Files with Escape and reopen for the close button';
    await page.keyboard.press('Escape');
    await page.locator('#files-modal-block').waitFor({state:'hidden'});
    await page.waitForURL(origin+'/portal.html');
    await page.locator('#dash-card-files').click();
    await page.locator('#files-modal-block').waitFor({state:'visible'});
   });
   await checkPopup('MapRoute','#map-close-btn',async()=>{
    stage='Map routes open';await page.locator('#dashboard button.dash-panel-link').filter({hasText:'View Map'}).click();
    await page.locator('#map-modal-block [data-tab="routes"]').click();
    stage='Map GPX import';
    const gpx='<?xml version="1.0"?><gpx xmlns="http://www.topografix.com/GPX/1/1" version="1.1" creator="Owned fixture"><trk><name>Owned walk</name><extensions><route xmlns="https://oasisomniverse.one/schemas/map-route/v1" sourceApp="Our World" sourceRouteId="owned-walk"/></extensions><trkseg><trkpt lat="21.1" lon="-86.8"><time>2026-11-21T10:00:00.1234567Z</time></trkpt><trkpt lat="21.1001" lon="-86.8001"><time>2026-11-21T10:01:00Z</time></trkpt></trkseg></trk></gpx>';
    await page.locator('#map-route-file').setInputFiles({name:'owned-walk.gpx',mimeType:'application/gpx+xml',buffer:Buffer.from(gpx)});
    await page.waitForFunction(()=>document.getElementById('map-route-status').textContent.includes('2 points in 1 connected segments'));
    assert.equal(await page.locator('#map-route-public').isChecked(),false);
    stage='Map route publish';await page.locator('#map-route-save').click();
    await page.waitForFunction(()=>document.getElementById('map-route-status').textContent.startsWith('Private to its owner.'));
    assert.ok(routeId);assert.equal(await page.locator('#map-route-id').inputValue(),routeId);
    stage='Map route rename';await page.locator('#map-route-name').fill('Renamed owned walk');await page.locator('#map-route-save').click();
    await page.waitForFunction(()=>document.getElementById('map-route-status').textContent.startsWith('Private to its owner.')&&document.getElementById('map-route-name').value==='Renamed owned walk'&&!document.getElementById('map-route-save').disabled);
    stage='Map saved-route reopen';await page.locator('#map-route-clear').click();
    await page.locator('#map-route-id').fill(routeId);await page.locator('#map-route-open').click();
    await page.waitForFunction(()=>document.getElementById('map-route-status').textContent.includes('Our World / owned-walk.')&&document.getElementById('map-route-name').value==='Renamed owned walk');
    await page.locator('#map-routes-refresh').click();await page.waitForFunction(()=>document.getElementById('map-saved-routes').textContent.includes('Renamed owned walk'));
    if(popupGroup==='map-route-controls'){
     stage='Save sharing through WEB4 and read the same route as another signed-in avatar';
     await page.locator('#map-route-public').check();
     await page.locator('#map-route-save').click();
     await page.waitForFunction(()=>document.getElementById('map-route-status').textContent.startsWith('Shared with signed-in OASIS avatars.'));
     assert.equal(await page.locator('#map-route-public').isChecked(),true);
     const shared=await recipient.call('shared route readback','GET','/api/map/routes/'+routeId,undefined,recipientToken);
     assert.equal(shared.header.id,routeId);
     assert.equal(shared.header.isPublic,true);
     assert.equal(shared.header.name,'Renamed owned walk');
     stage='Copy and reopen the exact stored route URL';
     await page.locator('#map-route-copy').click();
     await page.waitForFunction(()=>document.getElementById('map-route-status').textContent.startsWith('Route link copied.'));
     const copied=new URL(await page.evaluate(()=>navigator.clipboard.readText()));
     assert.equal(copied.origin,origin);
     assert.equal(copied.pathname,'/map');
     assert.equal(copied.searchParams.get('mapRoute'),routeId);
     await page.locator('#map-close-btn').click();
     const [reopened]=await Promise.all([
      page.waitForResponse(response=>new URL(response.url()).pathname==='/api/map/routes/'+routeId&&response.request().method()==='GET'),
      visitSignedInRoute(copied.pathname+copied.search)
     ]);
     assert.equal(reopened.status(),200);
     await page.locator('#map-route-status').getByText(/^Shared with signed-in OASIS avatars./).waitFor({state:'visible'});
     assert.equal(await page.locator('#map-route-id').inputValue(),routeId);
     stage='Open the persisted shared route from the saved catalogue';
     await page.locator('#map-routes-refresh').click();
     const routeRow=page.locator('#map-saved-routes').getByRole('button',{name:'Renamed owned walk · shared',exact:true});
     const [opened]=await Promise.all([
      page.waitForResponse(response=>new URL(response.url()).pathname==='/api/map/routes/'+routeId&&response.request().method()==='GET'),
      routeRow.click()
     ]);
     assert.equal(opened.status(),200);
     const raw=await opened.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
     assert.equal(body.isError,false);
     assert.equal(body.result.header.id,routeId);
     await page.waitForFunction(()=>document.getElementById('map-route-status').textContent.startsWith('Shared with signed-in OASIS avatars.'));
    }
    assert.equal(routeCreates,1);assert.equal(routeUpdates,popupGroup==='map-route-controls'?2:1);
   });
   await checkPopup('Messaging','#messaging-modal-close-btn',async()=>{
    stage='Open the native Direct Messages tab and its Chat form';
    await page.locator('#dash-card-messages').click();
    const modal=page.locator('#messaging-modal-block');
    await modal.locator('[data-tab="conversations"]').click();
    const view=modal.locator('#msg-view');
    const form=view.locator('.oasis-chat__new');
    await form.getByRole('textbox',{name:'Username, email or avatar ID',exact:true}).fill(recipient.avatar.id);
    await form.getByRole('button',{name:'Chat',exact:true}).click();
    const composer=view.locator('.oasis-chat__composer');
    await composer.getByRole('textbox',{name:'Message',exact:true}).fill(messageText);
    stage='Reach the configured isolated native rate window before sending';
    const retry=view.locator('.oasis-chat__msg[data-state="failed"]').filter({hasText:messageText})
     .getByRole('button',{name:'Retry',exact:true});
    await reachOwnedRateWindow(page);
    stage='Read the real native refusal and open the shipping Retry action';
    directBeforeRetry=true;
    const [refused]=await Promise.all([
     page.waitForResponse(r=>r.request().method()==='POST'&&new URL(r.url()).pathname==='/api/messaging/send'),
     composer.getByRole('button',{name:'Send',exact:true}).click()
    ]);
    directBeforeRetry=false;
    assert.equal(refused.status(),429);
    await retry.waitFor({state:'visible',timeout:12000});
    // The owned WEB4 fixture uses a five-second sliding rate window.
    await new Promise(resolve=>setTimeout(resolve,5100));
    const before=await recipient.call('recipient inbox before retry','GET','/api/messaging/messages?limit=50&offset=0',undefined,recipientToken);
    assert.equal(before.filter(m=>m.content===messageText).length,0);
    stage='Retry the failed direct message against native WEB4 and read the recipient inbox';
    const [response]=await Promise.all([
     page.waitForResponse(r=>r.request().method()==='POST'&&new URL(r.url()).pathname==='/api/messaging/send'),
     retry.click()
    ]);
    assert.equal(response.status(),200);
    const raw=await response.json(),body=typeof raw.isError==='boolean'?raw:raw.result;
    assert.equal(body.isError,false);
    const sent=body.result;
    assert.match(sent.id,/^[a-f0-9-]{36}$/i);
    const inbox=await recipient.call('recipient inbox','GET','/api/messaging/messages?limit=50&offset=0',undefined,recipientToken);
    const delivered=inbox.filter(m=>m.id===sent.id&&m.content===messageText&&m.fromAvatarId===account.avatar.id&&m.toAvatarId===recipient.avatar.id);
    assert.equal(delivered.length,1);
    await retry.waitFor({state:'hidden'});
    stage='Use the responsive Back control and reopen the same persisted direct thread';
    await page.setViewportSize({width:390,height:844});
    await view.getByRole('button',{name:'Back to conversations',exact:true}).click();
    assert.equal(await view.locator('.oasis-chat').getAttribute('data-view'),'list');
    await view.getByRole('option').filter({hasText:messageText}).click();
    await view.getByRole('log').getByText(messageText,{exact:true}).waitFor({state:'visible'});
    assert.equal(sentMessage,1);
   });
   if(errors.length)outcomes.forEach(outcome=>{outcome.passed=false;});
   console.log('PORTAL_STARTUP_POPUP_OUTCOMES:'+JSON.stringify(outcomes));
   assert.deepEqual(errors,[]);assert.ok(outcomes.every(outcome=>outcome.passed),'Every selected popup must pass');
   console.log('PORTAL_STARTUP_BROWSER_PROOF: selected real NFT/Data/message journeys passed through shipping WEB4 Startup/owned Mongo; independent failures are retained and still fail qualification. No external mint, paid Stripe, WEB6 or hosted claim.');
   return;
  }
  if(process.env.OASIS_STARTUP_POPUP_BREADTH==='true'){
   assert.equal(api5,null,'WEB4-only new-popup scenario');
   stage='Files popup';await page.locator('#dash-card-files').click();
   await page.waitForFunction(()=>document.getElementById('files-stat-count').textContent==='0'&&
    document.getElementById('files-list').textContent.includes('No files stored yet'));
   await page.locator('#files-close-btn').click();await page.waitForURL(url=>url.pathname==='/portal.html');
   stage='Wallet popup';await page.locator('#dash-card-wallets').click();
   await page.waitForFunction(()=>document.getElementById('wallet-stat-wallets').textContent==='0'&&
    !document.getElementById('wallet-grid-empty').hidden&&document.getElementById('wallet-modal-status').hidden);
   await page.locator('#wallet-modal-close-btn').click();await page.waitForURL(url=>url.pathname==='/portal.html');
   stage='Karma popup';await page.locator('#dash-card-karma').click();
   await page.waitForFunction(()=>document.getElementById('karma-records-list').textContent.includes('No karma records found')&&
    document.querySelectorAll('#karma-stats-grid .karma-stat-card').length===4&&
    document.getElementById('karma-modal-status').hidden);
   await page.locator('#karma-modal-block [data-tab="stats"]').click();
   await page.locator('#karma-tab-stats').waitFor({state:'visible'});
   await page.locator('#karma-modal-close-btn').click();await page.waitForURL(url=>url.pathname==='/portal.html');
   assert.deepEqual(errors,[]);
   assert.ok(reads.some(read=>read.path.includes('/api/wallet/avatar/')&&read.isError===false));
   assert.ok(reads.some(read=>read.path.includes('/api/files/')&&read.isError===false));
   assert.ok(reads.some(read=>read.path.includes('/api/karma/')&&read.isError===false));
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual page Files/Wallet/Karma reads, empty lists, Karma stats tab and normal closes through shipping WEB4 Startup/native owned Mongo. Prior subscription/Games/OAPP cohorts not selected; writes, external chain execution, paid Stripe, WEB6 and hosted excluded.');
   return;
  }
  if(api5){
   if(popupGroup==='web5-games-renewal'){
    stage='Our World menu link and filtered Games catalogue';
    const link=page.locator('.js-side-nav a[href="/games?search=Our%20World"]');
    await link.first().waitFor({state:'attached'});
    let ready,release;
    const received=new Promise(resolve=>{ready=resolve;});
    heldGames={ready, release:new Promise(resolve=>{release=resolve;})};
    try{
     const browserResponse=page.waitForResponse(r=>new URL(r.url()).pathname.toLowerCase()==='/api/games');
     await link.first().evaluate(el=>el.click());
     await page.waitForURL(url=>url.pathname==='/games'&&url.searchParams.get('search')==='Our World');
     stage='Real Games response held before renewal';
     await Promise.race([received,browserResponse.then(()=>assert.fail('Games response delivered before renewal'))]);
     stage='Renew the portal session during Games read';
     assert.equal(await page.evaluate(async()=>{
      const prior=window.starClient.http.tokenStore.getToken();
      return !!prior&&await window.refreshPortalSession()&&window.starClient.http.tokenStore.getToken()!==prior;
     }),true);
    }finally{release();}
    stage='Our World filter kept after renewed Games read';
    assert.equal(await page.locator('#games-filter').inputValue(),'Our World');
    await page.waitForFunction(()=>document.getElementById('games-stat-total').textContent==='0');
    await page.locator('#games-filter').fill('Other game');
    await page.waitForFunction(()=>document.getElementById('games-filter-status').textContent==='Showing 0 of 0 games.');
    assert.equal(gamesScopeReads,1);
    await page.locator('#games-close-btn').click();
    assert.deepEqual(errors,[]);
    console.log('PORTAL_STARTUP_BROWSER_PROOF: Our World menu filter, real isolated WEB5 catalogue and one read across WEB4 renewal.');
    return;
   }
   stage='WEB5 Games dashboard';await page.locator('#dash-card-games').scrollIntoViewIfNeeded();
   await page.waitForFunction(()=>document.getElementById('dash-card-games').textContent==='0');
   await page.locator('#dash-card-games').click();
   await page.waitForFunction(()=>document.getElementById('games-stat-total').textContent==='0');
   await page.locator('#games-modal-block [data-tab="mine"]').click();
   await page.waitForFunction(()=>document.getElementById('games-stat-mine').textContent==='0');
   await page.locator('#games-close-btn').click();await page.waitForURL(url=>url.pathname==='/');
   stage='WEB5 OAPPs';await page.locator('#dashboard [onclick*="openOAPPsModal"]').first().click();
   await page.waitForFunction(()=>document.getElementById('oapps-my-list').textContent.includes('no OAPPs'));
   assert.deepEqual(errors,[]);
   for(const endpoint of ['/api/games','/api/games/load-all-for-avatar','/api/oapps/load-all-for-avatar'])
    assert.ok(reads.some(read=>read.path===endpoint&&read.status===200),'Actual WEB5 catalogue read');
   console.log('PORTAL_STARTUP_BROWSER_PROOF: actual page Beam In and WEB5 Games/OAPPs through real shipping WEB5 entry point and enabled WEB4 usage ledger/native owned Mongo. Fresh empty catalogue scope; populated component evidence retained. Paid Stripe/WEB6/hosted excluded.');
   return;
  }
  await page.waitForFunction(()=>/^\d[\d,]*$/.test(document.getElementById('dash-card-holons').textContent)&&
   /^\d[\d,]*$/.test(document.getElementById('dash-card-inventory').textContent)&&
   document.getElementById('dash-card-plan').textContent==='No active plan');
  stage='subscription plans';await page.locator('#dash-card-plan').click();
  // This isolated image intentionally has no Stripe secrets/prices. Prove the real
  // failure is visible, then continue independent account screens; no paid-plan acceptance.
  await page.locator('#sub-plans-list [data-sub-plans-retry]').waitFor({state:'visible'});
  assert.ok((await page.locator('#sub-plans-list').textContent()).includes('Could not load subscription plans'));
  assert.ok(reads.some(read=>read.path==='/api/subscription/plans'&&read.status===503));
  stage='my subscription';await page.locator('#subscription-modal-block [data-tab="mysubs"]').click();
  await page.waitForFunction(()=>document.getElementById('sub-mysubs-list').textContent.includes('No active subscriptions'));
  assert.equal(new URL(page.url()).searchParams.get('tab'),'mysubs');
  stage='orders';await page.locator('#subscription-modal-block [data-tab="orders"]').click();
  await page.waitForFunction(()=>document.getElementById('sub-orders-list').textContent.includes('No orders found'));
  await page.locator('#subscription-modal-block [data-tab="mysubs"]').click();
  stage='authenticated refresh';await page.reload({waitUntil:'domcontentloaded'});
  await page.locator('#subscription-modal-block.is-selected').waitFor({state:'visible'});
  await page.waitForFunction(()=>document.getElementById('sub-mysubs-list').textContent.includes('No active subscriptions'));
  assert.equal(await page.evaluate(()=>(window.portalSession||localStorage).getItem('loggedIn')),'true');
  stage='explicit session renewal';
  assert.equal(await page.evaluate(()=>window.refreshPortalSession()),true,'Native session renewal acknowledged');
  for(const endpoint of ['/api/avatar/authenticate','/api/avatar/refresh-token','/api/subscription/orders/me','/api/subscription/subscriptions/me'])
   assert.ok(reads.some(read=>read.path===endpoint&&read.status===200),'Acknowledged API '+endpoint);
  assert.deepEqual(errors,[]);
  console.log('PORTAL_STARTUP_BROWSER_PROOF: actual page Beam In, native dashboard counts/plan, explicit missing-Stripe Plans error, subscription list/orders and authenticated deep-link reload and explicit native session renewal passed through shipping WEB4 Startup. WEB5/WEB6 requests blocked; cross-service functionality, available paid catalogue and hosted Stripe excluded.');
  console.log('Other-service requests blocked before dispatch: '+otherServices.length);
 }catch(error){
  if(['mfa-restart','web4-direct-links','web4-avatar-alias','web4-direct-utilities','web4-search-onode-direct','web4-avatar-search-direct','web4-onode-direct','gifts'].includes(popupGroup)){
   const match=String(error.stack||'').match(/portal-startup-browser\.cjs:(\d+):/);
   if(match)reportBrowserPhase('browser-failure-line-'+match[1]);
  }
  throw error;
 }finally{
  const traceCleanup=['mfa-restart','web4-direct-links','web4-avatar-alias','web4-direct-utilities','web4-search-onode-direct','web4-avatar-search-direct','web4-onode-direct','gifts'].includes(popupGroup);
  if(traceCleanup)reportBrowserPhase('browser-close');
  if(browser)await browser.close();
  if(traceCleanup)reportBrowserPhase('listeners-close');
  const closedListeners=listeners.map(listener=>new Promise((resolve,reject)=>{
   listener.close(error=>error&&error.code!=='ERR_SERVER_NOT_RUNNING'?reject(error):resolve());
  }));
  for(const socket of ownedSockets)socket.destroy();
  await Promise.all(closedListeners);
  await fs.rm(key,{force:true});await fs.rm(cert,{force:true});
  console.log('Owned portal browser, static/proxy listeners and temporary TLS files closed/removed.');
 }
}
main().catch(error=>{
 const match=String(error.stack||'').match(/portal-startup-browser\.cjs:(\d+):/);
 const caseName={'web4-avatar-alias':'Web4DirectLinks','holon-designer-direct':'HolonDesignerDirect','web5-competition-pages':'CompetitionPages','web4-search-onode-direct':'SearchAndOnodeDirect','web4-avatar-search-direct':'SearchAndOnodeDirect','web4-onode-direct':'SearchAndOnodeDirect','web4-onode-providers':'ONODEProviders','web4-onode-lifecycle':'ONODELifecycle','nft-provider-controls':'NftProviderControls','nft-sale-explorer':'NftProviderControls','nft-place-controls':'NftPlaceControls','nft-transfer-native':'NftTransferNative','nft-transfer-wallet-native':'NftTransferNative','nft-mint-native':'NftMintNative','nft-mint-address-native':'NftMintNative','nft-mint-avatar-native':'NftMintNative','nft-mint-collection-native':'NftMintNative','nft-mint-external-native':'NftMintNative','nft-mint-onchain-admission':'NftMintNative','web5-game-links':'GameLinks','web5-grouped-game-links':'GameLinks','web5-games-controls':'GamesControls','sidebar-legacy-platform':'SidebarPlatform','sidebar-grouped-platform':'SidebarPlatform','eggs-navigation':'EggsNavigation','eggs-grouped-navigation':'EggsNavigation','eggs-popup-controls':'EggsNavigation','avatar-portrait':'AvatarPortrait','sidebar-network':'SidebarNetwork','sidebar-grouped-network':'SidebarNetwork','dashboard-map':'DashboardMap','dashboard-configuration':'DashboardConfiguration','dashboard-network':'DashboardNetwork','avatar-popup':'AvatarPopup',gifts:'Gifts','web4-direct-links':'Web4DirectLinks','web4-direct-utilities':'Web4DirectLinks','mfa-restart':'MfaRestart','web5-missions':'MissionControls','web5-grouped-missions':'MissionControls','remember-login':'RememberLogin','settings-preferences':'SettingsPreferences','settings-account-actions':'SettingsAccountActions','settings-account-tabs':'SettingsAccountActions','developer-subscription-handoff':'SettingsAccountActions','settings-sessions':'SettingsSessions','map-routes-page':'MapRoutesPage','hyperdrive-app-storage':'HyperDriveAppStorage','subscription-mcp':'SubscriberMcpLinks','subscription-warning-preferences':'SubscriberWarningPreferences','subscription-app-switch':'SubscriptionAppSwitch','subscription-app-billing-retry':'SubscriptionAppSwitch','subscription-list-retry':'SubscriptionAppSwitch','portal-shared-mobile':'SharedPortalMobile','admin-read-tabs':'AdminReadTabs','admin-list-pagination':'AdminListPagination','admin-catalogue-editor':'AdminCatalogueEditor','admin-usage-owner':'AdminUsageOwner','admin-app-account':'AdminAppAccount','settings-mfa':'SettingsAuthenticator','settings-mfa-retry':'SettingsAuthenticator','dashboard-web4':'DashboardWeb4','dashboard-web4-cards':'DashboardAccountCards','dashboard-subscription':'DashboardSubscription','standalone-avatar':'StandaloneAvatar','avatar-popup':'AvatarPopup','header-web4':'HeaderWeb4','sidebar-web4':'SidebarWeb4','sidebar-grouped-account':'SidebarWeb4','header-sign-out':'HeaderSignOut','header-grouped-sign-out':'HeaderSignOut','header-search':'HeaderSearch','inline-reset':'InlineReset',
  'notifications-list':'NotificationsList','karma-ledger':'KarmaLedger','web5-inventory':'Inventory','web5-grouped-inventory':'Inventory',
  'ai-braid':'PortalAI','ai-memory':'PortalAI','ai-chat-models':'PortalAI','ai-chat-consent':'PortalAI','ai-orchestrator':'PortalAI','ai-grouped-orchestrator':'PortalAI','ai-reasoning':'PortalAI','ai-reasoning-dispatch':'PortalAI'}[process.env.OASIS_STARTUP_POPUP_GROUP];
 if(match&&caseName){
  const artifactStage=/^[A-Za-z0-9 /-]{1,80}$/.test(stage)?stage:'Native browser step failed';
  console.error('PORTAL_STARTUP_POPUP_FAILURE:'+JSON.stringify({name:caseName,stage:artifactStage,errorType:['AssertionError','TimeoutError','TypeError','Error'].includes(error.name)?error.name:'Error',sourceLine:Number(match[1])}));
 }
 console.error('PORTAL_STARTUP_HTTP_FACTS:'+JSON.stringify(httpFacts.slice(-64)));console.error('PORTAL_STARTUP_BROWSER_FAILURE stage='+stage+'; response bodies and credentials withheld.');process.exitCode=1;});
