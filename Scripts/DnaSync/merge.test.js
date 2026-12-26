// node --test Scripts/DnaSync
// Locks the invariant that adding one DNA key leaves every other byte of the text exactly as it was.
const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const { add } = require('./merge');

const sha = v => crypto.createHash('sha256').update(JSON.stringify(v)).digest('hex');
const flat = (o, p = '', a = {}) => {
  if (o && typeof o === 'object' && !Array.isArray(o)) { for (const k in o) flat(o[k], p + '/' + k, a); } else a[p] = sha(o);
  return a;
};
const HOSTS = '["oportal.example","portal.example"]';
// Odd spacing and a comment-free but irregular layout on purpose: the text must survive byte for byte.
const BEFORE = '{\n  "OASIS":   { "Email": { "Host": "mail.example", "Port": 587 },\n   "Other": [1, 2, 3] },\n "Tail": null }';

test('adds the missing key and changes no other setting', () => {
  const { text, added } = add(BEFORE, 'OASIS.Email.PasswordResetReturnHosts', HOSTS);
  const b = flat(JSON.parse(BEFORE)), a = flat(JSON.parse(text));
  assert.deepEqual(added, ['/OASIS/Email/PasswordResetReturnHosts']);
  for (const k of Object.keys(b)) assert.equal(a[k], b[k], `${k} changed`);
  assert.deepEqual(JSON.parse(text).OASIS.Email.PasswordResetReturnHosts, JSON.parse(HOSTS));
  assert.equal(Object.keys(a).length, Object.keys(b).length + 1);
});

test('keeps the text before and after the insertion byte-identical', () => {
  const { text } = add(BEFORE, 'OASIS.Email.PasswordResetReturnHosts', HOSTS);
  const at = text.indexOf(',"PasswordResetReturnHosts"');
  assert.ok(at > 0);
  const inserted = ',"PasswordResetReturnHosts":' + JSON.stringify(JSON.parse(HOSTS));
  assert.equal(text.slice(0, at) + text.slice(at + inserted.length), BEFORE);
});

test('an existing key is left alone, even with a different value', () => {
  const once = add(BEFORE, 'OASIS.Email.PasswordResetReturnHosts', HOSTS).text;
  const twice = add(once, 'OASIS.Email.PasswordResetReturnHosts', '["changed"]');
  assert.equal(twice.text, once);
  assert.deepEqual(twice.added, []);
});

test('a missing parent section is created holding only the new key', () => {
  const { text } = add('{"A":{"x":1}}', 'B.C.D', '[1]');
  assert.deepEqual(JSON.parse(text), { A: { x: 1 }, B: { C: { D: [1] } } });
});

test('an empty object gets the key', () => {
  assert.deepEqual(JSON.parse(add('{"OASIS":{"Email":{}}}', 'OASIS.Email.K', '"v"').text), { OASIS: { Email: { K: 'v' } } });
});

test('a value that is not JSON is rejected without echoing it', () => {
  assert.throws(() => add(BEFORE, 'OASIS.Email.K', 'secret-not-json'), err => /not valid JSON/.test(err.message) && !/secret-not-json/.test(err.message));
});

test('a malformed path is rejected', () => {
  assert.throws(() => add(BEFORE, 'OASIS..K', '1'), /Dotted/);
});
