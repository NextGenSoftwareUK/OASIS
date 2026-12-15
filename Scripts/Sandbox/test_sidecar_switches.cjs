'use strict';
// Tests Docker/sandbox-sidecar-switches.cjs: the DNA switches each sandbox sidecar, OASIS_SANDBOX_<NAME> overrides it,
// and nothing set means off.
const test = require('node:test');
const assert = require('node:assert');
const { execFileSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const switches = require('../../Docker/sandbox-sidecar-switches.cjs');

const script = path.join(__dirname, '..', '..', 'Docker', 'sandbox-sidecar-switches.cjs');
const dna = sidecars => ({ OASIS: { Sandbox: { Sidecars: sidecars } } });

test('every sidecar is off when neither the DNA nor the environment sets it', () => {
  const result = switches.resolve({}, {});
  assert.strictEqual(Object.keys(result).length, 11);
  for (const value of Object.values(result)) assert.strictEqual(value, 'false');
});

test('the DNA switches a sidecar on', () => {
  const result = switches.resolve(dna({ HoloNET: true, PouchDB: true }), {});
  assert.strictEqual(result.OASIS_SANDBOX_HOLONET, 'true');
  assert.strictEqual(result.OASIS_SANDBOX_POUCHDB, 'true');
  assert.strictEqual(result.OASIS_SANDBOX_IPFS, 'false');
});

test('the environment variable overrides the DNA both ways', () => {
  const result = switches.resolve(dna({ HoloNET: true, DuckDB: false }),
    { OASIS_SANDBOX_HOLONET: 'false', OASIS_SANDBOX_DUCKDB: 'true' });
  assert.strictEqual(result.OASIS_SANDBOX_HOLONET, 'false');
  assert.strictEqual(result.OASIS_SANDBOX_DUCKDB, 'true');
});

test('an empty environment variable leaves the DNA value', () => {
  assert.strictEqual(switches.resolve(dna({ NATS: true }), { OASIS_SANDBOX_NATS: '' }).OASIS_SANDBOX_NATS, 'true');
});

test('a value other than true or false is refused', () => {
  assert.throws(() => switches.resolve({}, { OASIS_SANDBOX_GUN: 'yes' }), /OASIS_SANDBOX_GUN must be true or false/);
  assert.throws(() => switches.resolve(dna({ Waku: 'true' }), {}), /OASIS\.Sandbox\.Sidecars\.Waku must be true or false/);
});

test('the names match the DNA keys and the existing environment variables', () => {
  assert.deepStrictEqual(switches.SIDECARS.map(switches.environmentName), [
    'OASIS_SANDBOX_IPFS', 'OASIS_SANDBOX_SOLID', 'OASIS_SANDBOX_POUCHDB', 'OASIS_SANDBOX_ORBITDB', 'OASIS_SANDBOX_GUN',
    'OASIS_SANDBOX_WAKU', 'OASIS_SANDBOX_DUCKDB', 'OASIS_SANDBOX_NATS', 'OASIS_SANDBOX_DAPR', 'OASIS_SANDBOX_OPENVINO',
    'OASIS_SANDBOX_HOLONET']);
});

test('the reference DNA carries every switch, off', () => {
  const reference = path.join(__dirname, '..', '..', 'OASIS Architecture', 'NextGenSoftware.OASIS.API.DNA', 'Default', 'OASIS_DNA.json');
  const sidecars = switches.readDna(reference).OASIS.Sandbox.Sidecars;
  for (const name of switches.SIDECARS) assert.strictEqual(sidecars[name], false, name);
});

test('run by the entrypoint, it prints export lines and fails on a bad value', () => {
  const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'sidecar-switches-'));
  try {
    const file = path.join(folder, 'OASIS_DNA.json');
    fs.writeFileSync(file, '﻿' + JSON.stringify(dna({ HoloNET: true })));
    const environment = { ...process.env };
    for (const name of switches.SIDECARS) delete environment[switches.environmentName(name)];
    const output = execFileSync(process.execPath, [script, file], { env: environment, encoding: 'utf8' });
    assert.match(output, /^export OASIS_SANDBOX_HOLONET=true$/m);
    assert.match(output, /^export OASIS_SANDBOX_IPFS=false$/m);
    assert.throws(() => execFileSync(process.execPath, [script, file],
      { env: { ...environment, OASIS_SANDBOX_IPFS: '1' }, stdio: 'pipe' }));
    const missing = execFileSync(process.execPath, [script, path.join(folder, 'absent.json')], { env: environment, encoding: 'utf8' });
    assert.match(missing, /^export OASIS_SANDBOX_HOLONET=false$/m);
  } finally {
    fs.rmSync(folder, { recursive: true, force: true });
  }
});
