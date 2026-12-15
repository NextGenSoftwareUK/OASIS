'use strict';

const { spawn } = require('node:child_process');
const { createOwnedAvatar } = require('./startup-authentication.cjs');

async function main() {
  const checkout = process.argv[2];
  const web4 = process.env.OASIS_STARTUP_API_URL;
  const star = process.env.OASIS_STARTUP_WEB5_URL;
  const { username, password } = await createOwnedAvatar(web4);
  // Enclose the generated credentials in the owned process only. Neither the
  // arguments nor the Playwright artifacts carry the account or its session.
  await new Promise((resolve, reject) => {
    const smoke = spawn(process.execPath, ['scripts/smoke-star.js'], {
      cwd: checkout,
      env: { ...process.env, WEB4_HOST: web4, STAR_HOST: star, OASIS_USER: username, OASIS_PASS: password },
      stdio: 'inherit',
    });
    smoke.on('error', reject);
    smoke.on('exit', (code) => {
      if (code === 0) resolve();
      else reject(new Error('Owned STARNET smoke checks failed.'));
    });
  });
}

main().catch(() => {
  console.error('Owned STARNET smoke setup or checks failed.');
  process.exitCode = 1;
});
