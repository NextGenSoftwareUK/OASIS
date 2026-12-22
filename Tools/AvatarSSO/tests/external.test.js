import test from 'node:test';
import assert from 'node:assert/strict';
import { listExternalProviders, startExternalSignIn, isExternalReturn, completeExternalSignIn } from '../src/oasis-external-signin.js';

const reply = (status, body) => async () => ({ ok: status < 300, status, json: async () => body });

test('lists the enabled providers', async () => assert.deepEqual(await listExternalProviders({ apiUrl: 'https://a', fetchImpl: reply(200, ['google', 'github']) }), ['google', 'github']));
test('start posts the return url and navigates to the provider', async () => {
  let seen, nav;
  const fetchImpl = async (u, o) => { seen = { u, o }; return { ok: true, status: 200, json: async () => ({ authorizeUrl: 'https://accounts.google.com/x' }) }; };
  await startExternalSignIn('google', { returnUrl: 'https://site/after', apiUrl: 'https://a', fetchImpl, navigate: (u) => (nav = u) });
  assert.equal(seen.u, 'https://a/api/avatar/external/google/start'); assert.equal(JSON.parse(seen.o.body).returnUrl, 'https://site/after'); assert.equal(nav, 'https://accounts.google.com/x');
  assert.equal(seen.o.headers.Authorization, undefined);
});
test('linking sends the bearer token and refuses to start without one', async () => {
  let seen; const fetchImpl = async (u, o) => { seen = o; return { ok: true, status: 200, json: async () => ({ authorizeUrl: 'https://p/' }) }; };
  await startExternalSignIn('github', { returnUrl: 'https://s/', link: true, token: 'jwt', apiUrl: 'https://a', fetchImpl, navigate() {} });
  assert.equal(seen.headers.Authorization, 'Bearer jwt');
  await assert.rejects(startExternalSignIn('github', { returnUrl: 'https://s/', link: true, apiUrl: 'https://a', fetchImpl, navigate() {} }), /token/);
});
test('start explains a disabled provider and a refused return url', async () => {
  await assert.rejects(startExternalSignIn('x', { returnUrl: 'https://s/', fetchImpl: reply(404, {}), navigate() {} }), /not available/);
  await assert.rejects(startExternalSignIn('x', { returnUrl: 'https://s/', fetchImpl: reply(400, {}), navigate() {} }), /not allowed/);
});
test('start needs a provider and a return url', async () => {
  await assert.rejects(startExternalSignIn('', { returnUrl: 'https://s/' }), /provider/);
  await assert.rejects(startExternalSignIn('google', {}), /returnUrl/);
});
test('detects the return and redeems the ticket, removing it from the address bar', async () => {
  assert.equal(isExternalReturn('https://s/after#external_ticket=t1&provider=google'), true); assert.equal(isExternalReturn('https://s/after?external_ticket=t1'), false); assert.equal(isExternalReturn('https://s/after'), false);
  let body, replaced, sent; const fetchImpl = async (u, o) => { body = JSON.parse(o.body); sent = o; return { ok: true, status: 200, json: async () => ({ status: 'signed_in', avatar: { jwtToken: 'j' } }) }; };
  const r = await completeExternalSignIn({ href: 'https://s/after?x=1#external_ticket=t1&provider=google', apiUrl: 'https://a', token: 'jwt', fetchImpl, history: { replaceState: (a, b, u) => (replaced = u) } });
  assert.equal(body.ticket, 't1'); assert.equal(r.status, 'signed_in'); assert.equal(replaced, '/after?x=1'); assert.equal(sent.credentials, 'include'); assert.equal(sent.headers.Authorization, 'Bearer jwt');
});
test('an expired ticket and a non-return page are errors', async () => {
  await assert.rejects(completeExternalSignIn({ href: 'https://s/after#external_ticket=t', fetchImpl: reply(400, {}), history: null }), /expired/);
  await assert.rejects(completeExternalSignIn({ href: 'https://s/after' }), /not a sign-in return/);
});
