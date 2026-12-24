// The WEB6 SDK names the FAHRN module `fahrnSolve`; `fahrn` does not exist. Run: node --test Scripts/Sandbox/
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');

test('the WEB6 sandbox calls the FAHRN module by the name the SDK exports', () => {
  const page = fs.readFileSync(path.join(__dirname, '..', '..', 'Oportal-DevPortal', 'sandbox', 'index.html'), 'utf8');
  assert.doesNotMatch(page, /\.fahrn\.\w+\(/);
  assert.match(page, /\)\.fahrnSolve\.solve\(args\)/);
});
