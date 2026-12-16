'use strict';
// Runs inside the owned, network-isolated shipping API image. Never outputs credentials or responses.
const assert=require('node:assert/strict'),crypto=require('node:crypto');
const {execFileSync}=require('node:child_process');
let stage='preparation';
async function createOwnedAvatar(base,readOwnedVerificationToken){
 const url=new URL(base);assert.equal(url.hostname,'127.0.0.1');assert.equal(url.protocol,'http:');
 assert.equal(url.pathname,'/');base=url.origin;
 const password='Owned!'+crypto.randomBytes(24).toString('hex');
 const username='startup_'+crypto.randomBytes(10).toString('hex');
 async function call(label,method,endpoint,body,token,wrapped=false){
  stage=label;
  const response=await fetch(base+endpoint,{method,signal:AbortSignal.timeout(20000),
   headers:{'Content-Type':'application/json',...(token?{Authorization:'Bearer '+token}:{})},
   ...(body===undefined?{}:{body:JSON.stringify(body)})});
  let json;
  try { json=await response.json(); }
  catch(error){
   console.error('PORTAL_STARTUP_HTTP_FACTS:'+JSON.stringify([{path:endpoint.split('?')[0],status:response.status,json:false}]));
   throw error;
  }
  const result=wrapped?json.result:json;
  if(response.status!==200||result?.isError!==false){
   let message=String(result?.message||json.message||json.title||'No application acknowledgement');
   for(const value of [password,token,body?.password,body?.confirmPassword,body?.token])
    if(typeof value==='string'&&value)message=message.split(value).join('[private]');
   message=message.replace(/(?:https?|mongodb(?:\+srv)?):\/\/[^\s]+/gi,'[URI]')
    .replace(/eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/g,'[JWT]')
    .replace(/[a-f0-9]{32,}/gi,'[identifier]').slice(0,320);
   if(/password|secret|credential|connectionstring|verificationtoken|resettoken/i.test(message))message='Sensitive failure detail withheld';
   const fact={path:endpoint.split('?')[0],status:response.status,isError:result?.isError===true,routingMessage:message};
   if(typeof result?.errorCode==='string'&&/^[A-Z0-9_]{1,80}$/.test(result.errorCode))fact.errorCode=result.errorCode;
   console.error('PORTAL_STARTUP_HTTP_FACTS:'+JSON.stringify([fact]));
  }
  assert.equal(response.status,200,label+' HTTP status');
  assert.equal(result?.isError,false,label+' application result');
  return result.result;
 }
 const avatar=await call('registration','POST','/api/avatar/register',{
  title:'',firstName:'Owned',lastName:'Startup',avatarType:'Human',email:username+'@startup.invalid',
  username,password,confirmPassword:password,acceptTerms:true,suppressVerificationEmail:true},undefined,true);
 assert.match(avatar?.id||'',/^[0-9a-f-]{36}$/i,'Persisted registration identity');
 // Browser fixtures read the token from their labelled disposable database. Shipping JSON intentionally redacts it.
 const verificationToken=readOwnedVerificationToken?readOwnedVerificationToken(username,avatar.id):avatar.verificationToken;
 assert.equal(typeof verificationToken,'string','Owned verification token');
 assert.ok(verificationToken.length>0,'Verification token present');
 const verified=await call('verification','POST','/api/avatar/verify-email',{token:verificationToken},undefined,true);
 assert.equal(verified,true,'Verification acknowledged');
 return {username,password,avatar,call};
}
async function main(){
 const {username,password,avatar,call}=await createOwnedAvatar('http://127.0.0.1:8080');
 const signed=await call('authentication','POST','/api/avatar/authenticate',{username,password},undefined,true);
 assert.equal(signed?.id,avatar.id,'Authenticated avatar identity');
 assert.equal(typeof signed.jwtToken,'string','Issued bearer');
 assert.ok(signed.jwtToken.length>0,'Issued bearer present');
 await call('sessions','GET','/api/avatar/'+encodeURIComponent(avatar.id)+'/sessions',undefined,signed.jwtToken);
 const subscriptions=await call('subscriptions','GET','/api/subscription/subscriptions/me',undefined,signed.jwtToken);
 assert.ok(Array.isArray(subscriptions),'Real subscription list');
 console.log('STARTUP_AUTH_PROOF: shipping Program/Startup registration, verification, password issuance and protected session/subscription reads passed against owned native Mongo; no synthetic JWT, shared backend or Stripe calls. Full portal browser excluded.');
}
function readOwnedVerificationToken(database, username) {
  assert.equal(process.env.GITHUB_ACTIONS, 'true');
  const owner = 'oasis_startup_' + process.env.GITHUB_RUN_ID + '_' + process.env.GITHUB_RUN_ATTEMPT;
  assert.match(owner, /^oasis_startup_[0-9]+_[0-9]+$/);
  assert.match(username, /^startup_[a-f0-9]{20}$/);
  assert.match(database, /^[a-zA-Z0-9_.-]+$/);
  const mongo = owner + '_mongo';
  const label = execFileSync('docker', ['inspect', '--format', '{{ index .Config.Labels "oasis.startup.owner" }}', mongo],
    { encoding: 'utf8', timeout: 15000 }).trim();
  assert.equal(label, owner, 'The verification token must come from the runner-owned database');
  const query = 'const row=db.getSiblingDB(' + JSON.stringify(database) + ').getCollection("Avatar").findOne({Username:' +
    JSON.stringify(username) + '},{VerificationToken:1,_id:0});if(!row?.VerificationToken)throw Error("Owned avatar lacks verification");print(row.VerificationToken);';
  // Existing registration writes through AvatarManager. The one-time token stays in the owned runner process.
  const token = execFileSync('docker', ['exec', mongo, 'mongosh', '--quiet', '--eval', query],
    { encoding: 'utf8', timeout: 15000, stdio: ['ignore', 'pipe', 'pipe'] }).trim();
  if (token.length < 32) throw new Error('The owned avatar did not have a usable verification token.');
  return token;
}
module.exports={createOwnedAvatar,readOwnedVerificationToken};
if(require.main===module)main().catch(()=>{console.error('Owned production Startup authentication check failed at '+stage+'; credential-bearing responses withheld.');process.exitCode=1;});
