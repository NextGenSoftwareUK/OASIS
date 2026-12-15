/* Explicit sandbox deployment provisioning and process ownership. No business-write retries. */
'use strict';
const fs = require('node:fs/promises');

// The whole DNA: the entrypoint joins OASIS_DNA_JSON, OASIS_DNA_JSON_2 ... into /app/OASIS_DNA.json, so the variable alone
// can be only its first part.
function dnaText() {
  const joined = '/app/OASIS_DNA.json';
  return require('node:fs').existsSync(joined) ? require('node:fs').readFileSync(joined, 'utf8') : process.env.OASIS_DNA_JSON;
}
const path = require('node:path');
const crypto = require('node:crypto');
const { execFile, spawn } = require('node:child_process');
const { promisify } = require('node:util');
const { setTimeout: delay } = require('node:timers/promises');
const execute = promisify(execFile);
const sha256 = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const rootKeys = (value, expected) => value && typeof value === 'object' && !Array.isArray(value) &&
  Object.keys(value).sort().join(',') === [...expected].sort().join(',');

function captureBundle(text) {
  if (typeof text !== 'string' || Buffer.byteLength(text) > 131072) throw Error('IPFS bootstrap bundle is missing or too large.');
  const value = JSON.parse(text);
  if (!rootKeys(value, ['schema', 'catalogueCid', 'blocks']) || value.schema !== 1 ||
      !Array.isArray(value.blocks) || value.blocks.length < 2 || value.blocks.length > 9) throw Error('Invalid IPFS bootstrap bundle.');
  const blocks = value.blocks.map(block => {
    if (!rootKeys(block, ['cid', 'sha256', 'carBase64']) || typeof block.cid !== 'string' ||
        !/^[A-Za-z0-9]{40,128}$/.test(block.cid) || typeof block.carBase64 !== 'string' ||
        !/^[a-f0-9]{64}$/.test(block.sha256)) throw Error('Invalid IPFS bootstrap block.');
    const bytes = Buffer.from(block.carBase64, 'base64');
    if (!bytes.length || bytes.length > 32768 || bytes.toString('base64') !== block.carBase64 || sha256(bytes) !== block.sha256)
      throw Error('IPFS bootstrap block hash or encoding differs.');
    return { cid: block.cid, sha256: block.sha256, carBase64: block.carBase64 };
  });
  if (new Set(blocks.map(block => block.cid)).size !== blocks.length || value.catalogueCid !== blocks[0].cid)
    throw Error('IPFS bootstrap source identity differs.');
  const captured = { schema: 1, catalogueCid: value.catalogueCid, blocks };
  return { ...captured, digest: sha256(JSON.stringify(captured)) };
}

async function exists(file) {
  try { await fs.lstat(file); return true; }
  catch (error) { if (error.code === 'ENOENT') return false; throw error; }
}

function nativeEnvironment(repo) {
  const result = { IPFS_PATH: repo, IPFS_LOGGING: 'error' };
  for (const key of ['PATH', 'HOME', 'USERPROFILE', 'SystemRoot', 'SYSTEMROOT', 'TEMP', 'TMP'])
    if (process.env[key]) result[key] = process.env[key];
  return result; // The daemon/CLI do not need WEB4 credentials or the record encryption key.
}

async function bootstrap({ bundle, directory, binary }) {
  const repo = path.join(directory, 'repo');
  async function cli(...args) {
    try { return (await execute(binary, args, { env: nativeEnvironment(repo), windowsHide: true,
      timeout: 20000, maxBuffer: 4194304 })).stdout; }
    catch (error) { throw new Error(`IPFS bootstrap native ${args[0]} failed; preserve the original intent.`, { cause: error }); }
  }
  const version = JSON.parse(await cli('version', '--enc=json'));
  if (version.Version !== '0.43.1') throw Error('Pinned IPFS runtime version differs.');
  const ackPath = path.join(directory, 'bootstrap.acknowledged.json');
  if (await exists(ackPath)) {
    const ack = JSON.parse(await fs.readFile(ackPath, 'utf8'));
    if (ack.schema !== 1 || ack.digest !== bundle.digest || ack.version !== version.Version)
      throw Error('Existing IPFS bootstrap acknowledgement differs; explicit migration required.');
  } else {
    // A previous interruption is an unknown outcome. Never initialize over it or
    // replace its node identity, and never repeat its import automatically.
    if (await exists(directory)) throw Error('IPFS bootstrap state exists without acknowledgement; reconcile it before continuing.');
    await fs.mkdir(directory, { recursive: true, mode: 0o700 });
    const intent = { schema: 1, digest: bundle.digest, cids: bundle.blocks.map(block => block.cid), version: version.Version };
    const writeNew = async (file, value) => {
      const handle = await fs.open(file, 'wx', 0o600);
      try { await handle.writeFile(JSON.stringify(value)); await handle.sync(); } finally { await handle.close(); }
    };
    await writeNew(path.join(directory, 'bootstrap.intent.json'), intent);
    await cli('init', '--empty-repo', '--profile=server');
    const configPath = path.join(repo, 'config');
    const config = JSON.parse(await fs.readFile(configPath, 'utf8'));
    config.Addresses.API = '/ip4/127.0.0.1/tcp/5001';
    config.Addresses.Gateway = '';
    config.Addresses.Swarm = [];
    config.Bootstrap = [];
    config.Discovery.MDNS.Enabled = false;
    await fs.writeFile(configPath, JSON.stringify(config), { mode: 0o600 });
    for (const [index, block] of bundle.blocks.entries()) {
      const car = path.join(directory, `source-${index}.car`);
      await fs.writeFile(car, Buffer.from(block.carBase64, 'base64'), { flag: 'wx', mode: 0o600 });
      await cli('dag', 'import', '--pin-roots=true', car);
      await cli('cat', block.cid); // Offline native verification; no gateway/network substitute.
    }
    await writeNew(ackPath, intent);
  }
  const config = JSON.parse(await fs.readFile(path.join(repo, 'config'), 'utf8'));
  if (config.Addresses.API !== '/ip4/127.0.0.1/tcp/5001' || config.Addresses.Gateway !== '' || config.Addresses.Swarm.length)
    throw Error('Owned IPFS listener configuration differs.');
  for (const block of bundle.blocks) await cli('cat', block.cid);
  if (typeof config.Identity?.PeerID !== 'string' || !config.Identity.PeerID) throw Error('Owned IPFS node identity is missing.');
  return { repo, peerId: config.Identity.PeerID, nativeEnv: nativeEnvironment(repo) };
}

async function supervise({ launch = spawn, ready, services, signals = process, stopMilliseconds = 10000 }) {
  const children = [];
  let interrupted = false;
  let stop;
  let health;
  const healthAbort = new AbortController();
  const stopping = new Promise(resolve => { stop = resolve; });
  const signal = () => { interrupted = true; stop(); healthAbort.abort(); };
  signals.on('SIGTERM', signal); signals.on('SIGINT', signal);
  function child(command, args, options) {
    const process = launch(command, args, options);
    const owned = { process, finished: false };
    owned.done = new Promise(resolve => {
      const finish = code => { if (!owned.finished) { owned.finished = true; resolve(code); } };
      process.once('error', () => finish(1));
      process.once('exit', code => finish(code ?? 1));
    });
    children.push(owned);
    return owned;
  }
  try {
    const sources = services ?? [{ command: '/usr/local/bin/ipfs', args: ['daemon', '--offline', '--migrate=false'],
      env: ready.env, check: ready.check }];
    for (const source of sources) {
      healthAbort.signal.throwIfAborted();
      child(source.command, source.args, { stdio: 'inherit', env: source.env, cwd: source.cwd });
      health = Promise.resolve(source.check(healthAbort.signal));
      const started = await Promise.race([health.then(() => 'ready'),
        ...children.map(owned => owned.done.then(() => 'exit')), stopping.then(() => 'stop')]);
      if (started !== 'ready') return interrupted ? 0 : 1;
    }
    const api = child('dotnet', ['NextGenSoftware.OASIS.API.ONODE.WebAPI.dll'], { stdio: 'inherit' });
    const outcome = await Promise.race([api.done.then(code => ({ code })),
      ...children.filter(owned => owned !== api).map(owned => owned.done.then(() => ({ code: 1 }))), stopping.then(() => ({ code: 0 }))]);
    return outcome.code;
  } finally {
    healthAbort.abort();
    // Startup rejection is owned by the race above; observe cancelled health
    // work before releasing the process owner, rather than detaching a poller.
    if (health) await Promise.allSettled([health]);
    signals.removeListener('SIGTERM', signal); signals.removeListener('SIGINT', signal);
    for (const owned of children) if (!owned.finished) owned.process.kill('SIGTERM');
    const all = Promise.all(children.map(owned => owned.done));
    let timer;
    await Promise.race([all, new Promise(resolve => { timer = setTimeout(resolve, stopMilliseconds); })]);
    clearTimeout(timer);
    for (const owned of children) if (!owned.finished) owned.process.kill('SIGKILL');
    // Do not leave an unobserved child after escalation.
    let terminalTimer;
    try { await Promise.race([all, new Promise((_, reject) => { terminalTimer = setTimeout(() => reject(Error('Owned native/API process remains unconfirmed after stop.')), stopMilliseconds); })]); }
    finally { clearTimeout(terminalTimer); }
  }
}

async function waitForNative(signal, peerId, probe = fetch) {
  const deadline = Date.now() + 15000;
  // Bounded startup health polling only. No query, import or business save retry.
  while (Date.now() < deadline) {
    let response;
    signal.throwIfAborted();
    const options = { method: 'POST', redirect: 'error', signal: AbortSignal.any([signal, AbortSignal.timeout(1000)]) };
    try { response = await probe('http://127.0.0.1:5001/api/v0/version', options); }
    catch (error) { signal.throwIfAborted(); await delay(100, undefined, { signal }); continue; }
    if (!response.ok || (await response.json()).Version !== '0.43.1') throw Error('Owned native IPFS health check differs.');
    const identity = await probe('http://127.0.0.1:5001/api/v0/id', options);
    if (!identity.ok || (await identity.json()).ID !== peerId) throw Error('Native IPFS node identity differs; refusing another daemon.');
    return;
  }
  throw Error('Owned native IPFS readiness deadline expired.');
}

function assertSandbox(text) {
  let dna;
  try { dna = JSON.parse(text); }
  catch { throw Error('Sandbox DNA could not be parsed.'); }
  if (dna?.OASIS?.Sandbox?.Enabled !== true) throw Error('Owned native sandbox runtime requires OASIS.Sandbox.Enabled.');
}

async function main() {
  assertSandbox(dnaText());
  const services = [];
  const groups = {}; // The same services keyed by provider, for on-demand starts.
  const add = (provider, ...configured) => { groups[provider] = configured; services.push(...configured); };
  if (process.env.OASIS_SANDBOX_OPENVINO === 'true')
    add('IntelOpenVINOOASIS', await require('./host-sandbox-openvino.cjs').serviceConfiguration(process.env,
      require('./openvino-model-server-pins.json')));
  if (process.env.OASIS_SANDBOX_NATS === 'true')
    add('NATSJetStreamOASIS', await require('./host-sandbox-nats.cjs').serviceConfiguration(process.env));
  if (process.env.OASIS_SANDBOX_DAPR === 'true')
    add('DaprOASIS', ...await require('./host-sandbox-dapr.cjs').serviceConfigurations(process.env));
  if (process.env.OASIS_SANDBOX_DUCKDB === 'true')
    await require('./host-sandbox-duckdb.cjs').prepareEnvironment(process.env);
  if (process.env.OASIS_SANDBOX_IPFS === 'true') {
    const bundle = captureBundle(process.env.OASIS_SANDBOX_IPFS_BOOTSTRAP_JSON);
    const native = await bootstrap({ bundle, directory: '/data/COSMIC/SandboxIPFS', binary: '/usr/local/bin/ipfs' });
    add('IPFSOASIS', { command: '/usr/local/bin/ipfs', args: ['daemon', '--offline', '--migrate=false'],
      env: native.nativeEnv, check: signal => waitForNative(signal, native.peerId) });
  }
  if (process.env.OASIS_SANDBOX_SOLID === 'true') {
    const solid = require('./host-sandbox-solid.cjs');
    const { Parser } = require('/opt/solid/node_modules/n3');
    const bundle = solid.captureBundle(process.env.OASIS_SANDBOX_SOLID_BOOTSTRAP_JSON);
    const native = await solid.prepare({ bundle, directory: '/data/COSMIC/SandboxSOLID' });
    add('SOLIDOASIS', { ...native, check: signal => solid.verify(native, signal, Parser) });
  }
  if (process.env.OASIS_SANDBOX_POUCHDB === 'true') {
    const pouch = require('./host-sandbox-pouchdb.cjs');
    add('PouchDBOASIS', pouch.serviceConfiguration(process.env));
  }
  if (process.env.OASIS_SANDBOX_WAKU === 'true') {
    const waku = require('./host-sandbox-waku.cjs');
    add('WakuOASIS', await waku.serviceConfiguration(process.env));
  }
  if (process.env.OASIS_SANDBOX_ORBITDB === 'true' || process.env.OASIS_SANDBOX_GUN === 'true') {
    const teaching = require('./host-sandbox-teaching.cjs');
    if (process.env.OASIS_SANDBOX_ORBITDB === 'true')
      add('OrbitDBOASIS', await teaching.serviceConfiguration(process.env, 'OrbitDBOASIS'));
    if (process.env.OASIS_SANDBOX_GUN === 'true')
      add('GUNOASIS', await teaching.serviceConfiguration(process.env, 'GUNOASIS'));
  }
  if (!services.length && process.env.OASIS_SANDBOX_DUCKDB !== 'true' && process.env.OASIS_SANDBOX_HOLONET !== 'true')
    throw Error('No native sandbox source was explicitly enabled.');
  const onDemand = require('./host-sandbox-ondemand.cjs');
  const sidecars = onDemand.settings(dnaText());
  // Only on demand: the other mode stops WEB4 when a sidecar exits, and a demo must never do that.
  if (process.env.OASIS_SANDBOX_HOLONET === 'true') {
    if (sidecars.onDemand) groups.HoloNETSandbox = [require('./host-sandbox-holonet.cjs').serviceConfiguration(process.env)];
    else console.error('OASIS_SANDBOX_HOLONET needs OASIS.Sandbox.Sidecars.OnDemand; the HoloNET sandbox is off.');
  }
  if (!sidecars.onDemand) return supervise({ services });
  return onDemand.superviseOnDemand({ groups, idleMilliseconds: sidecars.idleMilliseconds,
    idleOverrides: { HoloNETSandbox: Math.min(sidecars.idleMilliseconds, 10 * 60000) }, alwaysOn: sidecars.alwaysOn });
}

module.exports = { captureBundle, bootstrap, supervise, waitForNative, assertSandbox };
if (require.main === module) main().then(code => { process.exitCode = code; }, error => { console.error(error.message); process.exitCode = 1; });
