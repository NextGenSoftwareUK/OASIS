'use strict';
// Decides which sandbox sidecars this container runs. Each one is on when OASIS.Sandbox.Sidecars.<Name> is true in the DNA;
// the environment variable OASIS_SANDBOX_<NAME> (true or false), when set, overrides the DNA. Nothing set means off.
// Docker/entrypoint.onode.sh runs this once at start and exports the result, so every later reader (the node hosts and
// WEB4 itself) keeps reading the OASIS_SANDBOX_* variables.
const fs = require('fs');

const SIDECARS = ['IPFS', 'Solid', 'PouchDB', 'OrbitDB', 'Gun', 'Waku', 'DuckDB', 'NATS', 'Dapr', 'OpenVINO', 'HoloNET'];

function environmentName(name) {
  return `OASIS_SANDBOX_${name.toUpperCase()}`;
}

function resolve(dna, environment) {
  const fromDna = dna?.OASIS?.Sandbox?.Sidecars ?? {};
  const switches = {};
  for (const name of SIDECARS) {
    const variable = environmentName(name);
    const override = environment[variable];
    if (override !== undefined && override !== '') {
      if (override !== 'true' && override !== 'false')
        throw Error(`${variable} must be true or false.`);
      switches[variable] = override;
      continue;
    }
    const value = fromDna[name] ?? false;
    if (typeof value !== 'boolean')
      throw Error(`OASIS.Sandbox.Sidecars.${name} must be true or false.`);
    switches[variable] = String(value);
  }
  return switches;
}

function readDna(path) {
  if (!path || !fs.existsSync(path)) return {};
  return JSON.parse(fs.readFileSync(path, 'utf8').replace(/^﻿/, ''));
}

if (require.main === module) {
  try {
    const switches = resolve(readDna(process.argv[2]), process.env);
    for (const [variable, value] of Object.entries(switches))
      process.stdout.write(`export ${variable}=${value}\n`);
  } catch (error) {
    process.stderr.write(`${error.message}\n`);
    process.exit(1);
  }
}

module.exports = { SIDECARS, environmentName, resolve, readDna };
