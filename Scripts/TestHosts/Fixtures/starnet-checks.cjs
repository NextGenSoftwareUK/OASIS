'use strict';

const { spawn } = require('node:child_process');
const { createOwnedAvatar } = require('./startup-authentication.cjs');

async function main() {
  const [checkout, check] = process.argv.slice(2);
  if (check !== 'browser' && check !== 'smoke') throw new Error('Unknown owned check.');
  const web4 = process.env.OASIS_STARTUP_API_URL;
  const star = process.env.OASIS_STARTUP_WEB5_URL;
  const { username, password, avatar } = await createOwnedAvatar(web4);
  const command = check === 'browser' ? 'npm' : process.execPath;
  const args = check === 'browser' ? ['run', 'test:e2e'] : ['scripts/smoke-star.js'];
  // Enclose the generated credentials in the owned process only. Neither the
  // arguments nor the Playwright artifacts carry the account or its session.
  await new Promise((resolve, reject) => {
    const child = spawn(command, args, {
      cwd: checkout,
      env: {
        ...process.env, WEB4_HOST: web4, STAR_HOST: star,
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

main().catch(() => {
  console.error('Owned STARNET setup or checks failed.');
  process.exitCode = 1;
});
