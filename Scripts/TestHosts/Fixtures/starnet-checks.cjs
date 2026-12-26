'use strict';

const { execFileSync, spawn } = require('node:child_process');
const { mkdir, readFile, writeFile } = require('node:fs/promises');
const path = require('node:path');
const { createOwnedAvatar } = require('./startup-authentication.cjs');

let stage = 'validate arguments';
let verificationFailure;
function verificationStage(stderr) {
  return String(stderr || '').match(
    /^STARNET_AVATAR_VERIFICATION_FAILURE:(VALIDATE_OWNED_SCOPE|LOAD_REGISTERED_AVATAR|VERIFY_REGISTERED_AVATAR|SEED_COMPETITION|GRANT_OWNED_MINT_PLAN|VERIFY_HEDERA_SIGNER)$/m,
  )?.[1];
}
let registrationHttp;
let missingScreens;
const observeHttp = (fact) => { registrationHttp = fact; };

function verifyOwnedAvatar(username, avatarId, preparation = '') {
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
      ...(preparation ? [preparation] : []),
    ], { encoding: 'utf8', timeout: preparation === 'mint' ? 90000 : 30000, stdio: ['ignore', 'pipe', 'pipe'] });
    if (!reply.split(/\r?\n/).includes('STARNET_OWNED_AVATAR_VERIFIED')) {
      throw new Error('Owned avatar verification acknowledgement missing.');
    }
  } catch (error) {
    verificationFailure = verificationStage(error.stderr);
    throw new Error('Owned avatar verification failed.');
  }
}

function browserProjects() {
  return ['chromium', 'firefox', 'webkit'].flatMap((engine) =>
    ['desktop', 'tablet', 'phone'].map((viewport) => engine + '-' + viewport)).sort();
}

function projectArgs(project, plansQualification, hederaQualification) {
  // Playwright's --project consumes subsequent positional arguments as project names.
  const file = plansQualification ? 'subscription.spec.js' : hederaQualification ? 'hedera-mint-submission.spec.js' : null;
  return ['--', ...(file ? [file] : []), '--project', project];
}

function verifyBrowserReport(report, requiredScreens, project, functionalOnly = false, dedicatedOnly = false) {
  const available = browserProjects();
  if (project && !available.includes(project)) throw new Error('Unknown STARNET browser project.');
  if (functionalOnly && !dedicatedOnly && project !== 'chromium-desktop') {
    throw new Error('The functional pass requires the Chromium desktop project.');
  }
  const projects = project ? [project] : available;
  if (!requiredScreens.size) throw new Error('Required STARNET screenshot inventory is empty.');
  const capturedScreens = new Map(projects.map((project) => [project, new Set()]));
  if (report.errors.length || report.stats.unexpected || report.stats.flaky || report.stats.skipped) {
    throw new Error('Playwright reported a browser error, failure, retry recovery or skip.');
  }

  function verifySuite(suite) {
    let checks = 0;
    for (const spec of suite.specs) {
      const actualProjects = spec.tests.map((test) => test.projectName).sort();
      if (actualProjects.join(',') !== projects.join(',')) {
        throw new Error('A STARNET browser case did not run in every required project.');
      }
      for (const test of spec.tests) {
        if (test.expectedStatus !== 'passed' || test.status !== 'expected' ||
            test.results.length !== 1 || test.results[0].status !== 'passed') {
          throw new Error('A STARNET browser case did not pass on its first execution.');
        }
        for (const attachment of test.results[0].attachments ?? []) {
          if (attachment.contentType === 'image/png' && attachment.path && attachment.name.startsWith('screen-')) {
            capturedScreens.get(test.projectName).add(attachment.name.slice('screen-'.length));
          }
        }
        checks++;
      }
    }
    for (const child of suite.suites ?? []) checks += verifySuite(child);
    return checks;
  }

  const checks = report.suites.reduce((count, suite) => count + verifySuite(suite), 0);
  if (!checks || checks !== report.stats.expected) {
    throw new Error('The STARNET browser report does not account for all passing executions.');
  }
  if (functionalOnly || dedicatedOnly) return checks;
  const missing = projects.flatMap((project) => {
    const screens = [...requiredScreens].filter((screen) => !capturedScreens.get(project).has(screen));
    return screens.length ? [{ project, screens }] : [];
  });
  if (missing.length) {
    const description = missing.map(({ project, screens }) => project + ': ' + screens.join(', ')).join('\n');
    throw Object.assign(new Error('Missing STARNET screenshot evidence:\n' + description), { missingScreens: missing });
  }
  return checks;
}

async function main() {
  const [checkout, check] = process.argv.slice(2);
  if (check !== 'browser' && check !== 'smoke') throw new Error('Unknown owned check.');
  const project = process.env.OASIS_STARTUP_STARNET_PROJECT;
  if (project && !browserProjects().includes(project)) throw new Error('Unknown STARNET browser project.');
  const web4 = process.env.OASIS_STARTUP_API_URL;
  const star = process.env.OASIS_STARTUP_WEB5_URL;
  const emailQualification = process.env.OASIS_STARTUP_STARNET_EMAIL === 'true';
  const plansQualification = process.env.OASIS_STARTUP_STARNET_PLANS === 'true';
  if (plansQualification && (check !== 'browser' || project !== 'chromium-desktop' ||
      process.env.STARNET_FUNCTIONAL_ONLY !== '1' || process.env.OASIS_STARTUP_STARNET_MAIN_NATIVE === 'true'))
    throw new Error('Plans qualification requires its own desktop project.');
  const hederaQualification = process.env.OASIS_STARTUP_STARNET_HEDERA === 'true';
  const pinataQualification = process.env.OASIS_STARTUP_STARNET_PINATA === 'true';
  if ((hederaQualification || pinataQualification) && (check !== 'browser' || !project || emailQualification ||
      process.env.OASIS_STARTUP_STARNET_PUSH === 'true' || (hederaQualification && pinataQualification)))
    throw new Error('The native provider qualification requires its own selected browser project.');
  if (emailQualification && (check !== 'browser' || project !== 'chromium-desktop'))
    throw new Error('The Resend test requires its isolated desktop signup case.');
  let username = '', password = '', avatar = { id: '' };
  if (!emailQualification) {
    stage = 'register and verify the owned WEB4 avatar';
    ({ username, password, avatar } = await createOwnedAvatar(web4, undefined,
      (username, id) => verifyOwnedAvatar(username, id, check === 'browser' ? 'competition' : ''), observeHttp));
  }
  let reader = {};
  if (check === 'browser' && !emailQualification) {
    stage = 'register and verify the owned messaging recipient';
    const recipient = await createOwnedAvatar(web4, undefined, verifyOwnedAvatar, observeHttp);
    reader = {
      OASIS_READER_USER: recipient.username,
      OASIS_READER_PASS: recipient.password,
      OASIS_STARTUP_READER_ID: recipient.avatar.id,
    };
  }
  let mintIdentity = {};
  if (check === 'browser' && !emailQualification && process.env.OASIS_STARTUP_STARNET_MINT_SANDBOX === 'true' &&
      process.env.OASIS_STARTUP_STARNET_PUSH !== 'true') {
    stage = 'register and grant the owned mint avatar a test entitlement';
    const mint = await createOwnedAvatar(web4, undefined,
      (username, id) => verifyOwnedAvatar(username, id, 'mint'), observeHttp);
    mintIdentity = {
      OASIS_MINT_USER: mint.username, OASIS_MINT_PASS: mint.password,
      OASIS_STARTUP_MINT_AVATAR_ID: mint.avatar.id,
    };
  }
  if (check === 'browser' && process.env.OASIS_STARNET_STRIPE_WEBHOOK_READY === 'true') {
    const ownerPath = path.resolve(process.env.OASIS_STARNET_STRIPE_OWNER_IDS ?? '');
    const runnerRoot = path.resolve(process.env.RUNNER_TEMP ?? '');
    if (!ownerPath.startsWith(runnerRoot + path.sep) || path.basename(ownerPath) !== 'owners.json' ||
        path.basename(path.dirname(ownerPath)) !== 'stripe-webhook') {
      throw new Error('The Stripe webhook requires the owned runner admission file.');
    }
    const identities = [avatar.id, reader.OASIS_STARTUP_READER_ID];
    if (!identities.every(id => typeof id === 'string' && /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(id))) {
      throw new Error('The Stripe webhook admission requires the exact registered disposable avatars.');
    }
    await writeFile(ownerPath, JSON.stringify(identities), { flag: 'wx', mode: 0o600 });
  }
  const command = check === 'browser' ? 'npm' : process.execPath;
  const args = check === 'browser' ? ['run', 'test:e2e'] : ['scripts/smoke-star.js'];
  if (check === 'browser' && project) {
    args.push(...projectArgs(project, plansQualification, hederaQualification));
  }
  const pushQualification = process.env.OASIS_STARTUP_STARNET_PUSH === 'true';
  if (pushQualification) {
    if (check !== 'browser' || project !== 'chromium-desktop') throw new Error('Chrome push requires the desktop browser check.');
    args.push('--grep', 'messaging checks owned push capability and qualifies actual Chrome delivery when configured');
  }
  if (emailQualification) args.push('--grep', 'signup validates consent and persists the new avatar in owned WEB4');
  if (pinataQualification) args.push('--grep', '(NFT|GeoNFT) mint stores and reads the exact JSON through a dedicated Pinata test account');
  else if (check === 'browser' && process.env.OASIS_STARTUP_STARNET_MAIN_NATIVE === 'true')
    args.push('--grep-invert', 'Hedera (NFT|GeoNFT) mint retains native HTS consensus receipts and exact recipient serial|(NFT|GeoNFT) mint stores and reads the exact JSON through a dedicated Pinata test account');
  // Enclose the generated credentials in the owned process only. Neither the
  // arguments nor the Playwright artifacts carry the account or its session.
  stage = 'execute STARNET ' + check + ' checks';
  await new Promise((resolve, reject) => {
    const child = spawn(command, args, {
      cwd: checkout,
      env: {
        ...process.env, ...reader, ...mintIdentity, WEB4_HOST: web4, STAR_HOST: star,
        OASIS_USER: username, OASIS_PASS: password, OASIS_STARTUP_AVATAR_ID: avatar.id,
        OASIS_STARNET_SIGNUP_VERIFIER: __filename,
      },
      stdio: 'inherit',
    });
    child.on('error', reject);
    child.on('exit', (code) => {
      if (code === 0) resolve();
      else reject(new Error('Owned STARNET checks failed.'));
    });
  });
  if (check === 'browser') {
    stage = 'verify full STARNET Playwright execution';
    const reportPath = path.join(checkout, 'tests', 'e2e', 'test-results', 'report.json');
    const { requiredScreens } = require(path.resolve(checkout, 'tests', 'e2e', 'review-inventory.cjs'));
    const functionalOnly = process.env.STARNET_FUNCTIONAL_ONLY === '1';
    const checks = verifyBrowserReport(JSON.parse(await readFile(reportPath, 'utf8')), requiredScreens, project, functionalOnly, hederaQualification || pinataQualification);
    if ((hederaQualification || pinataQualification) && checks !== 2) throw new Error('The dedicated native provider run must execute both exact mint cases.');
    if ((pushQualification || emailQualification) && checks !== 1) throw new Error('A dedicated provider-test run must execute its one exact case.');
    if (plansQualification && checks !== 6) throw new Error('Plans qualification requires all six subscription cases.');
    console.log(`Verified ${checks} passing STARNET browser executions for ${project || 'all nine projects'}.`);
  }
}

module.exports = { verifyBrowserReport, verifyOwnedAvatar, projectArgs, verificationStage };

if (require.main === module) main().catch(async (error) => {
  missingScreens = error.missingScreens;
  console.error(missingScreens ? error.message : 'Owned STARNET setup or checks failed.');
  process.exitCode = 1;
  const [checkout, check] = process.argv.slice(2);
  if (!checkout || (check !== 'browser' && check !== 'smoke')) return;
  const directory = path.join(checkout, 'tests', 'e2e', 'test-results');
  await mkdir(directory, { recursive: true });
  await writeFile(path.join(directory, 'owned-' + check + '-failure.json'), JSON.stringify({
    observedAt: new Date().toISOString(), stage, verificationFailure, registrationHttp, missingScreens,
  }, null, 2) + '\n');
}).catch(() => {
  console.error('Could not write the owned STARNET failure receipt.');
  process.exitCode = 1;
});
