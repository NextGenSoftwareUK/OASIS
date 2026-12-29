'use strict';
const test = require('node:test');
const assert = require('node:assert');
const { EventEmitter } = require('node:events');
const { setTimeout: delay } = require('node:timers/promises');
const { superviseOnDemand, settings } = require('../../Docker/host-sandbox-ondemand.cjs');

test('starts a sidecar only when asked, stops it when idle and restarts it', async () => {
  const launched = [], signals = new EventEmitter();
  let environment, clock = 0;
  const launch = (command, args, options) => {
    const child = new EventEmitter();
    child.kill = () => setImmediate(() => child.emit('exit', 0));
    launched.push(command);
    if (command === 'web4') environment = options.env;
    return child;
  };
  const source = command => ({ command, args: [], check: async () => {} });
  const done = superviseOnDemand({ groups: { DaprOASIS: [source('garnet'), source('daprd')], GUNOASIS: [source('gun')] },
    idleMilliseconds: 1000, sweepMilliseconds: 5, stopMilliseconds: 100, now: () => clock, launch, signals,
    api: { command: 'web4', args: [] }, environment: {} });
  while (!environment) await delay(5);
  assert.deepStrictEqual(launched, ['web4']);
  const ensure = async name => (await fetch(environment.OASIS_SIDECAR_CONTROL + 'ensure/' + name, { method: 'POST' })).status;
  assert.strictEqual(await ensure('MongoDBOASIS'), 204);
  assert.deepStrictEqual(await Promise.all([ensure('DaprOASIS'), ensure('DaprOASIS')]), [204, 204]);
  assert.deepStrictEqual(launched, ['web4', 'garnet', 'daprd']);
  const call = async path => fetch(environment.OASIS_SIDECAR_CONTROL + path, { method: 'POST' });
  const state = async name => (await (await call('status')).json()).find(item => item.name === name).state;
  clock = 5000; await delay(40);
  assert.strictEqual(await state('DaprOASIS'), 'running', 'a leased sidecar is never stopped');
  await call('release/DaprOASIS'); await call('release/DaprOASIS');
  clock = 10000; await delay(40);
  assert.strictEqual(await state('DaprOASIS'), 'stopped');
  assert.strictEqual(await ensure('DaprOASIS'), 204);
  assert.deepStrictEqual(launched, ['web4', 'garnet', 'daprd', 'garnet', 'daprd']);
  signals.emit('SIGTERM');
  assert.strictEqual(await done, 0);
});

test('a group can have a shorter idle period than the others', async () => {
  const signals = new EventEmitter(), stopped = [];
  let environment, clock = 0;
  const launch = (command, args, options) => {
    const child = new EventEmitter();
    child.kill = () => { stopped.push(command); setImmediate(() => child.emit('exit', 0)); };
    if (command === 'web4') environment = options.env;
    return child;
  };
  const source = command => [{ command, args: [], check: async () => {} }];
  const done = superviseOnDemand({ groups: { GUNOASIS: source('gun'), HoloNETSandbox: source('holonet') }, idleMilliseconds: 30000,
    idleOverrides: { HoloNETSandbox: 10000 }, sweepMilliseconds: 5, now: () => clock, launch, signals,
    api: { command: 'web4', args: [] }, environment: {}, log() {} });
  while (!environment) await delay(5);
  const call = path => fetch(environment.OASIS_SIDECAR_CONTROL + path, { method: 'POST' });
  assert.deepStrictEqual((await (await call('status')).json()).map(item => item.startupSeconds), [null, null]);
  for (const name of ['GUNOASIS', 'HoloNETSandbox']) { await call('ensure/' + name); await call('release/' + name); }
  clock = 11000; await delay(40);
  assert.deepStrictEqual(stopped, ['holonet']);
  assert.deepStrictEqual((await (await call('status')).json()).map(item => item.startupSeconds), [0, 0]);
  signals.emit('SIGTERM');
  assert.strictEqual(await done, 0);
});

test('restarts after a crash and keeps an always-on sidecar running', async () => {
  const children = [], signals = new EventEmitter(), lines = [];
  let environment, clock = 0;
  const launch = (command, args, options) => {
    const child = new EventEmitter();
    child.kill = () => setImmediate(() => child.emit('exit', 0));
    child.command = command;
    children.push(child);
    if (command === 'web4') environment = options.env;
    return child;
  };
  const done = superviseOnDemand({ groups: { GUNOASIS: [{ command: 'gun', args: [], check: async () => {} }] },
    alwaysOn: ['GUNOASIS'], idleMilliseconds: 1000, sweepMilliseconds: 5, now: () => clock, launch, signals,
    api: { command: 'web4', args: [] }, environment: {}, log: line => lines.push(line) });
  while (!environment) await delay(5);
  clock = 5000; await delay(30);
  assert.deepStrictEqual(children.map(child => child.command), ['gun', 'web4']);
  children[0].emit('exit', 1); await delay(40);
  assert.deepStrictEqual(children.map(child => child.command), ['gun', 'web4', 'gun']);
  assert.ok(lines.some(line => line.startsWith('SIDECAR crash name=GUNOASIS')));
  signals.emit('SIGTERM');
  assert.strictEqual(await done, 0);
});

test('settings default to off with a ten minute idle period and a two minute floor', () => {
  assert.deepStrictEqual(settings('{}'), { onDemand: false, idleMilliseconds: 600000, alwaysOn: [] });
  assert.throws(() => settings('{"OASIS":{"Sandbox":{"Sidecars":{"IdleMinutes":1}}}}'), /at least 2/);
});

test('holds a real child process until the last lease is released', { timeout: 10000 }, async () => {
  const signals = new EventEmitter();
  const { spawn } = require('node:child_process');
  const { once } = require('node:events');
  const children = [];
  const keepAlive = ['-e', 'setInterval(() => {}, 1000)'];
  let clock = 0;
  let control;
  let sidecar;
  const done = superviseOnDemand({
    groups: {
      GUNOASIS: [{
        command: process.execPath, args: [...keepAlive, 'sidecar'],
        check: signal => once(sidecar, 'spawn', { signal })
      }]
    },
    idleMilliseconds: 1000, sweepMilliseconds: 10, stopMilliseconds: 1000,
    now: () => clock, signals,
    api: { command: process.execPath, args: keepAlive },
    launch(command, args, options) {
      const child = spawn(command, args, options);
      children.push({ child, exited: once(child, 'exit') });
      if (options.env?.OASIS_SIDECAR_CONTROL)
        control = options.env.OASIS_SIDECAR_CONTROL;
      else
        sidecar = child;
      return child;
    },
    log() {}
  });
  const timeout = AbortSignal.timeout(7000);
  const call = path => fetch(control + path, { method: 'POST', signal: timeout });
  try {
    while (!control) await delay(10, undefined, { signal: timeout });
    assert.strictEqual(children.length, 1);
    assert.strictEqual((await call('ensure/GUNOASIS')).status, 204);
    assert.strictEqual((await call('ensure/GUNOASIS')).status, 204);
    assert.strictEqual(children.length, 2);
    assert.strictEqual((await call('release/GUNOASIS')).status, 204);
    clock = 5000;
    await delay(50);
    const [status] = await (await call('status')).json();
    assert.strictEqual(status.state, 'running');
    assert.strictEqual(status.activeRequests, 1);
    assert.strictEqual((await call('release/GUNOASIS')).status, 204);
    clock = 10000;
    await children[1].exited;
    const [stopped] = await (await call('status')).json();
    assert.strictEqual(stopped.state, 'stopped');
    assert.strictEqual(stopped.activeRequests, 0);
  } finally {
    signals.emit('SIGTERM');
    assert.strictEqual(await done, 0);
    await Promise.all(children.map(({ exited }) => exited));
  }
});

test('the HoloNET sandbox sidecar gets its own token, no WEB4 secrets, and is ready only when its conductor answers', async () => {
  const holonet = require('../../Docker/host-sandbox-holonet.cjs');
  const environment = { PATH: '/bin', OASIS_DNA_JSON: 'secret', MONGO: 'secret' };
  const answers = [() => { throw Error('refused'); }, () => ({ ready: false }), () => ({ ready: true })], calls = [];
  const probe = async (url, options) => {
    calls.push([url, options.headers['X-Sandbox-Token']]);
    const result = answers[calls.length - 1]();
    return { ok: true, json: async () => ({ result }) };
  };
  const service = holonet.serviceConfiguration(environment, { probe });
  assert.ok(!JSON.stringify(service).includes('secret'));
  assert.match(environment.OASIS_HOLONET_SANDBOX_TOKEN, /^[a-f0-9]{64}$/);
  assert.strictEqual(service.env.SANDBOX_GATEWAY_TOKEN, environment.OASIS_HOLONET_SANDBOX_TOKEN);
  const conductor = require('node:fs').readFileSync(require('node:path').join(__dirname,
    '../../ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Cql/HoloOasisDevelopmentConductor.cs'), 'utf8');
  assert.ok(conductor.includes(`AdminEndpoint = "${service.env.HOLONET_ADMIN_URI}"`) && service.env.SANDBOX_MODE === 'web4');
  assert.ok(conductor.includes(`HolochainVersion = "${service.env.SANDBOX_CONDUCTOR_VERSION}"`), 'the version shown is the one that runs');
  assert.ok(new URL(environment.OASIS_HOLONET_SANDBOX_URL).hostname === '127.0.0.1');
  await service.check(new AbortController().signal);
  assert.strictEqual(calls.length, 3);
  assert.ok(calls.every(call => call[1] === environment.OASIS_HOLONET_SANDBOX_TOKEN));
  const never = holonet.serviceConfiguration({}, { probe: async () => { throw Error('refused'); }, readyMilliseconds: 300 });
  await assert.rejects(never.check(new AbortController().signal), /did not become ready/);
});
