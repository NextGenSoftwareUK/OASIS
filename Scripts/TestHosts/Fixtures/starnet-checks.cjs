'use strict';

const { execFileSync, spawn } = require('node:child_process');
const { mkdir, writeFile } = require('node:fs/promises');
const path = require('node:path');
const { createOwnedAvatar } = require('./startup-authentication.cjs');

let stage = 'validate arguments';
let verificationFailure;
let registrationHttp;
const observeHttp = (fact) => { registrationHttp = fact; };

function verifyOwnedAvatar(username, avatarId) {
  stage = 'verify the owned WEB4 avatar through AvatarManager';
  const owner = 'oasis_startup_' + process.env.GITHUB_RUN_ID + '_' + process.env.GITHUB_RUN_ATTEMPT;
  const api = owner + '_api';
  const host = process.env.OASIS_STARNET_OWNED_MONGO_HOST;
  if (!/^oasis_startup_\d+_\d+$/.test(owner) || require('node:net').isIP(host) !== 4) {
    throw new Error('Exact owned WEB4 and Mongo identifiers are required.');
  }
  const label = execFileSync('docker', [
    'inspect', '--format', '{{ index .Config.Labels "oasis.startup.owner" }}', api,
  ], { encoding: 'utf8', timeout: 15000 }).trim();
  if (label !== owner) throw new Error('Unexpected WEB4 owner.');
  try {
    const reply = execFileSync('docker', [
      'exec', '-w', '/app', api, 'dotnet', 'exec',
      '--depsfile', '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI.deps.json',
      '--runtimeconfig', '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI.runtimeconfig.json',
      '/app/OwnedStarnetVerification.dll', username, avatarId, host,
    ], { encoding: 'utf8', timeout: 30000, stdio: ['ignore', 'pipe', 'pipe'] });
    if (!reply.split(/\r?\n/).includes('STARNET_OWNED_AVATAR_VERIFIED')) {
      throw new Error('Owned avatar verification acknowledgement missing.');
    }
  } catch (error) {
    verificationFailure = String(error.stderr || '').match(
      /STARNET_AVATAR_VERIFICATION_FAILURE:(VALIDATE_OWNED_SCOPE|LOAD_REGISTERED_AVATAR|VERIFY_REGISTERED_AVATAR)/,
    )?.[1];
    throw new Error('Owned avatar verification failed.');
  }
}

async function main() {
  const [checkout, check] = process.argv.slice(2);
  if (check !== 'browser' && check !== 'smoke') throw new Error('Unknown owned check.');
  const web4 = process.env.OASIS_STARTUP_API_URL;
  const star = process.env.OASIS_STARTUP_WEB5_URL;
  stage = 'register and verify the owned WEB4 avatar';
  const { username, password, avatar } = await createOwnedAvatar(web4, undefined, verifyOwnedAvatar, observeHttp);
  let reader = {};
  if (check === 'browser') {
    stage = 'register and verify the owned messaging recipient';
    const recipient = await createOwnedAvatar(web4, undefined, verifyOwnedAvatar, observeHttp);
    reader = {
      OASIS_READER_USER: recipient.username,
      OASIS_READER_PASS: recipient.password,
      OASIS_STARTUP_READER_ID: recipient.avatar.id,
    };
  }
  const command = check === 'browser' ? 'npm' : process.execPath;
  const args = check === 'browser' ? ['run', 'test:e2e'] : ['scripts/smoke-star.js'];
  // Enclose the generated credentials in the owned process only. Neither the
  // arguments nor the Playwright artifacts carry the account or its session.
  stage = 'execute STARNET ' + check + ' checks';
  await new Promise((resolve, reject) => {
    const child = spawn(command, args, {
      cwd: checkout,
      env: {
        ...process.env, ...reader, WEB4_HOST: web4, STAR_HOST: star,
        OASIS_USER: username, OASIS_PASS: password, OASIS_STARTUP_AVATAR_ID: avatar.id,
      },
      stdio: 'inherit',
    });
    child.on('error', reject);
    child.on('exit', (code) => {
      if (code === 0) resolve();
      else reject(new Error('Owned STARNET checks failed.'));
    });
  });
}

main().catch(async () => {
  console.error('Owned STARNET setup or checks failed.');
  process.exitCode = 1;
  const [checkout, check] = process.argv.slice(2);
  if (!checkout || (check !== 'browser' && check !== 'smoke')) return;
  const directory = path.join(checkout, 'tests', 'e2e', 'test-results');
  await mkdir(directory, { recursive: true });
  await writeFile(path.join(directory, 'owned-' + check + '-failure.json'), JSON.stringify({
    observedAt: new Date().toISOString(), stage, verificationFailure, registrationHttp,
  }, null, 2) + '\n');
}).catch(() => {
  console.error('Could not write the owned STARNET failure receipt.');
  process.exitCode = 1;
});
