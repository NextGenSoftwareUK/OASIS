'use strict';
const { execFile, spawn } = require('node:child_process');
const { createHash } = require('node:crypto');
const { once } = require('node:events');
const fs = require('node:fs/promises');
const { setTimeout: delay } = require('node:timers/promises');
const { promisify } = require('node:util');

const run = promisify(execFile);
const work = '/tmp/owned-ipfs-seed';
const ipfs = '/usr/local/bin/ipfs';
const api = '/app/NextGenSoftware.OASIS.API.ONODE.WebAPI';
const rpc = 'http://127.0.0.1:5001';
const nativeEnv = {
  PATH: process.env.PATH,
  HOME: process.env.HOME,
  IPFS_PATH: work + '/repo',
  IPFS_LOGGING: 'error'
};
const native = (...args) => run(ipfs, args, { env: nativeEnv, timeout: 20000, maxBuffer: 65536, encoding: 'buffer' });

async function main() {
  if (process.env.OASIS_IPFS_SEED_SCOPE !== 'owned-runner')
    throw new Error('The native IPFS fixture requires its isolated runner.');
  await fs.mkdir(work, { mode: 0o700 });
  await native('init', '--empty-repo', '--profile=server');
  const configPath = work + '/repo/config';
  const config = JSON.parse(await fs.readFile(configPath, 'utf8'));
  config.Addresses = { ...config.Addresses, API: '/ip4/127.0.0.1/tcp/5001', Gateway: '', Swarm: [] };
  config.Bootstrap = [];
  config.Discovery.MDNS.Enabled = false;
  await fs.writeFile(configPath, JSON.stringify(config), { mode: 0o600 });
  const daemon = spawn(ipfs, ['daemon', '--offline', '--migrate=false'],
    { env: nativeEnv, stdio: 'ignore' });
  const exited = once(daemon, 'exit');
  try {
    const deadline = Date.now() + 35000;
    while (true) {
      try {
        const response = await fetch(rpc + '/api/v0/version', { method: 'POST', signal: AbortSignal.timeout(1200) });
        if (response.ok) {
          if ((await response.json()).Version !== '0.43.1')
            throw new Error('The packaged native Kubo version differs.');
          break;
        }
      } catch (error) {
        if (error.name !== 'TypeError' && error.name !== 'TimeoutError') throw error;
      }
      if (daemon.exitCode !== null || Date.now() >= deadline)
        throw new Error('The isolated native Kubo RPC did not become ready.');
      await delay(250);
    }
    const result = await run('dotnet', ['exec', '--runtimeconfig', api + '.runtimeconfig.json',
      '--depsfile', api + '.deps.json', '/app/IpfsSandboxSeed.dll'], { timeout: 60000, maxBuffer: 65536 });
    const receipts = result.stdout.split('\n').filter(line => line.startsWith('OASIS_IPFS_SEED='));
    if (receipts.length !== 1) throw new Error('The shipping IPFS provider did not acknowledge one isolated catalogue.');
    const { catalogueCid, recordCids } = JSON.parse(receipts[0].slice('OASIS_IPFS_SEED='.length));
    const cids = [catalogueCid, ...recordCids];
    if (cids.length !== 4 || new Set(cids).size !== 4 || cids.some(cid => !/^[A-Za-z0-9]{40,128}$/.test(cid)))
      throw new Error('The native fixture did not produce the required distinct catalogue and record roots.');
    const blocks = [];
    for (const cid of cids) {
      const { stdout } = await native('dag', 'export', cid);
      if (!stdout.length || stdout.length > 32768) throw new Error('The real Kubo CAR exceeds the fixture bound.');
      blocks.push({ cid, sha256: createHash('sha256').update(stdout).digest('hex'), carBase64: stdout.toString('base64') });
    }
    process.stdout.write(JSON.stringify({ schema: 1, catalogueCid, blocks }));
  } finally {
    if (daemon.exitCode === null) daemon.kill('SIGTERM');
    const forced = setTimeout(() => daemon.kill('SIGKILL'), 5000);
    try { await exited; } finally { clearTimeout(forced); }
  }
}
main().catch(error => {
  console.error(error instanceof Error && !error.cmd ? error.message : 'The native IPFS fixture did not complete.');
  process.exitCode = 1;
});
