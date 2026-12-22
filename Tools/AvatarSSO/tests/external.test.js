import test from 'node:test';
import assert from 'node:assert/strict';
import { listExternalProviders, startExternalSignIn, isExternalReturn, completeExternalSignIn } from '../src/oasis-external-signin.js';

const mem = () => { const m = new Map(); return { setItem: (k, v) => m.set(k, v), getItem: (k) => m.get(k) ?? null, removeItem: (k) => m.delete(k), m }; };
const reply = (status, body) => async () => ({ ok: status < 300, status, json: async () => body });

test('lists the enabled providers', async () => assert.deepEqual(await listExternalProviders({ apiUrl: 'https://a', fetchImpl: reply(200, ['google', 'github']) }), ['google', 'github']));
test('start posts the return url and navigates to the provider', async () => {
  let seen, nav; const st = mem();
  const fetchImpl = async (u, o) => { seen = { u, o }; return { ok: true, status: 200, json: async () => ({ authorizeUrl: 'https://accounts.google.com/x', state: 'st1' }) }; };
  await startExternalSignIn('google', { returnUrl: 'https://site/after', apiUrl: 'https://a', fetchImpl, storage: st, navigate: (u) => (nav = u) });
  assert.equal(seen.u, 'https://a/api/avatar/external/google/start'); assert.equal(JSON.parse(seen.o.body).returnUrl, 'https://site/after'); assert.equal(nav, 'https://accounts.google.com/x');
  assert.equal(seen.o.headers.Authorization, undefined);
  // only the hash of the verifier leaves the page; the verifier stays in sessionStorage for this flow
  const body = JSON.parse(seen.o.body), verifier = st.getItem('oasis_ext_verifier_st1');
  assert.match(body.challenge, /^[0-9a-f]{64}$/); assert.ok(verifier && verifier.length >= 32); assert.notEqual(body.challenge, verifier);
  assert.equal(seen.o.credentials, undefined);   // no cookies involved
});
test('linking sends the bearer token and refuses to start without one', async () => {
  let seen; const fetchImpl = async (u, o) => { seen = o; return { ok: true, status: 200, json: async () => ({ authorizeUrl: 'https://p/', state: 'st2' }) }; };
  await startExternalSignIn('github', { returnUrl: 'https://s/', link: true, token: 'jwt', apiUrl: 'https://a', fetchImpl, storage: mem(), navigate() {} });
  assert.equal(seen.headers.Authorization, 'Bearer jwt');
  await assert.rejects(startExternalSignIn('github', { returnUrl: 'https://s/', link: true, apiUrl: 'https://a', fetchImpl, storage: mem(), navigate() {} }), /token/);
});
test('start explains a disabled provider and a refused return url', async () => {
  await assert.rejects(startExternalSignIn('x', { returnUrl: 'https://s/', fetchImpl: reply(404, {}), storage: mem(), navigate() {} }), /not available/);
  await assert.rejects(startExternalSignIn('x', { returnUrl: 'https://s/', fetchImpl: reply(400, {}), storage: mem(), navigate() {} }), /not allowed/);
});
test('start needs a provider and a return url', async () => {
  await assert.rejects(startExternalSignIn('', { returnUrl: 'https://s/' }), /provider/);
  await assert.rejects(startExternalSignIn('google', {}), /returnUrl/);
});
test('detects the return and redeems the ticket, removing it from the address bar', async () => {
  assert.equal(isExternalReturn('https://s/after#external_ticket=t1&flow=st1&provider=google'), true); assert.equal(isExternalReturn('https://s/after?external_ticket=t1'), false); assert.equal(isExternalReturn('https://s/after'), false);
  const st = mem(); st.setItem('oasis_ext_verifier_st1', 'verifier-kept-by-this-page-0123456789ab'); let body, replaced, sent; const fetchImpl = async (u, o) => { body = JSON.parse(o.body); sent = o; return { ok: true, status: 200, json: async () => ({ status: 'signed_in', avatar: { jwtToken: 'j' } }) }; };
  const r = await completeExternalSignIn({ href: 'https://s/after?x=1#external_ticket=t1&flow=st1&provider=google', apiUrl: 'https://a', token: 'jwt', storage: st, fetchImpl, history: { replaceState: (a, b, u) => (replaced = u) } });
  assert.equal(body.ticket, 't1'); assert.equal(r.status, 'signed_in'); assert.equal(replaced, '/after?x=1'); assert.equal(body.verifier, 'verifier-kept-by-this-page-0123456789ab'); assert.equal(st.getItem('oasis_ext_verifier_st1'), null); assert.equal(sent.credentials, undefined); assert.equal(sent.headers.Authorization, 'Bearer jwt');
});
test('an expired ticket and a non-return page are errors', async () => {
  await assert.rejects(completeExternalSignIn({ href: 'https://s/after#external_ticket=t&flow=f', storage: (() => { const s = mem(); s.setItem('oasis_ext_verifier_f', 'v'.repeat(40)); return s; })(), fetchImpl: reply(400, {}), history: null }), /expired/);
  await assert.rejects(completeExternalSignIn({ href: 'https://s/after' }), /not a sign-in return/);
});
test('a ticket that landed in another tab or browser has no verifier and is not even sent', async () => {
  let called = false; const fetchImpl = async () => { called = true; return { ok: true, status: 200, json: async () => ({}) }; };
  await assert.rejects(completeExternalSignIn({ href: 'https://s/after#external_ticket=t&flow=elsewhere', storage: mem(), fetchImpl, history: null }), /not started in this browser tab/);
  assert.equal(called, false);
});

test('a second-factor request keeps the ticket and verifier, and the retry carries the code', async () => {
  const st = mem(); st.setItem('oasis_ext_verifier_f', 'v'.repeat(40));
  const href = 'https://s/after#external_ticket=t&flow=f&provider=google';
  const sent = [];
  const fetchImpl = async (u, o) => { const b = JSON.parse(o.body); sent.push(b); return b.secondFactorCode === '123456' ? { ok: true, status: 200, json: async () => ({ ok: 1 }) } : { ok: false, status: 403, json: async () => ({ error: 'second_factor_required', message: 'Enter a code' }) }; };
  await assert.rejects(completeExternalSignIn({ href, apiUrl: 'https://a', token: 'jwt', storage: st, fetchImpl, history: null }), (e) => e.code === 'second_factor_required');
  assert.ok(st.getItem('oasis_ext_verifier_f'), 'the verifier is kept so the page can retry');
  const r = await completeExternalSignIn({ href, apiUrl: 'https://a', token: 'jwt', secondFactorCode: '123456', storage: st, fetchImpl, history: null });
  assert.deepEqual(r, { ok: 1 }); assert.equal(sent[1].secondFactorCode, '123456'); assert.equal(st.getItem('oasis_ext_verifier_f'), null);
});
