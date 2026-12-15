'use strict';

const { spawn } = require('node:child_process');
const { mkdir, writeFile } = require('node:fs/promises');
const path = require('node:path');
const { createOwnedAvatar } = require('./startup-authentication.cjs');

let stage = 'validate arguments';

async function main() {
  const [checkout, check] = process.argv.slice(2);
  if (check !== 'browser' && check !== 'smoke') throw new Error('Unknown owned check.');
  const web4 = process.env.OASIS_STARTUP_API_URL;
  const star = process.env.OASIS_STARTUP_WEB5_URL;
  stage = 'register and verify the owned WEB4 avatar';
  const { username, password, avatar } = await createOwnedAvatar(web4);
  let reader = {};
  if (check === 'browser') {
    stage = 'register and verify the owned messaging recipient';
    const recipient = await createOwnedAvatar(web4);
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
    observedAt: new Date().toISOString(), stage,
  }, null, 2) + '\n');
}).catch(() => {
  console.error('Could not write the owned STARNET failure receipt.');
  process.exitCode = 1;
});
