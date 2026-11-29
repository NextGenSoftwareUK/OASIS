#!/bin/sh
set -eu
bridge=${1:?Usage: install-lancedb-sdk.sh /absolute/LanceDbSdkBridge}
test -d "$bridge"
test -f "$bridge/worker.mjs"
test -f "$bridge/package.json"
test -f "$bridge/package-lock.json"
node -e 'if (Number(process.versions.node.split(".")[0]) < 22) throw new Error("LanceDB requires Node22or newer")'
npm ci --prefix "$bridge" --omit=dev --ignore-scripts --no-audit --no-fund
node --input-type=module - "$bridge" <<'JS'
import { createRequire } from 'node:module';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
const root = resolve(process.argv[2]);
const require = createRequire(resolve(root, 'package.json'));
const metadata = JSON.parse(readFileSync(resolve(root, 'node_modules/@lancedb/lancedb/package.json'), 'utf8'));
if (metadata.version !== '0.41.0') throw new Error('Unexpected LanceDB SDK version');
const sdk = require('@lancedb/lancedb');
if (typeof sdk.connect !== 'function') throw new Error('The shipped LanceDB native SDK export is missing');
JS
