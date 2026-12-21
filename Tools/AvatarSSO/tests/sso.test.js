import test from 'node:test';
import assert from 'node:assert/strict';
import { OasisAvatarSSO, challengeFor, b64url } from '../src/oasis-avatar-sso.js';

const mem = () => { const m = new Map(); return { getItem: k => m.get(k) ?? null, setItem: (k, v) => m.set(k, String(v)), removeItem: k => m.delete(k) }; };
const mk = (extra = {}) => { const nav = []; const s = new OasisAvatarSSO({ clientId: 'site', redirectUri: 'https://site.test/cb', storage: mem(), navigate: u => nav.push(u), ...extra }); return { s, nav }; };

test('PKCE S256 challenge matches RFC 7636 appendix B', async () => {
  assert.equal(await challengeFor('dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk'), 'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM');
});
test('signIn sends a registered-client PKCE request to the hub', async () => {
  const { s, nav } = mk(); await s.signIn();
  const q = new URL(nav[0]).searchParams;
  assert.equal(q.get('response_type'), 'code'); assert.equal(q.get('client_id'), 'site');
  assert.equal(q.get('code_challenge_method'), 'S256'); assert.ok(q.get('code_challenge').length >= 43); assert.ok(q.get('state'));
});
test('handleCallback rejects a wrong state and a missing pending request', async () => {
  const { s } = mk(); await s.signIn();
  await assert.rejects(s.handleCallback('https://site.test/cb?code=c&state=bad'), /state/);
  await assert.rejects(s.handleCallback('https://site.test/cb?code=c&state=bad'), /state/);
});
test('handleCallback surfaces an authorize error', async () => {
  const { s } = mk(); await s.signIn();
  await assert.rejects(s.handleCallback('https://site.test/cb?error=login_required&error_description=Sign+in'), /Sign in/);
});
test('handleCallback exchanges the code with the verifier and stores the session', async () => {
  const calls = []; let state;
  const fetch = async (u, o) => { calls.push([u, o]); return u.endsWith('/oauth/token') ? { ok: true, json: async () => ({ access_token: 'AT', refresh_token: 'RT', expires_in: 900 }) } : { ok: true, json: async () => ({ sub: 'a1', name: 'neo' }) }; };
  const { s, nav } = mk({ fetch }); await s.signIn(); state = new URL(nav[0]).searchParams.get('state');
  const ses = await s.handleCallback(`https://site.test/cb?code=C&state=${state}`);
  const body = new URLSearchParams(calls[0][1].body);
  assert.equal(body.get('code'), 'C'); assert.ok(body.get('code_verifier').length >= 43); assert.equal(body.get('client_id'), 'site');
  assert.equal(calls[1][1].headers.Authorization, 'Bearer AT'); assert.equal(ses.avatar.sub, 'a1'); assert.equal(s.getSession().accessToken, 'AT');
  s.signOut(); assert.equal(s.getSession(), null);
});
test('a failed token exchange is an error, not a session', async () => {
  const { s, nav } = mk({ fetch: async () => ({ ok: false, status: 400 }) }); await s.signIn();
  await assert.rejects(s.handleCallback(`https://site.test/cb?code=C&state=${new URL(nav[0]).searchParams.get('state')}`), /400/);
  assert.equal(s.getSession(), null);
});
test('constructor requires clientId and redirectUri', () => assert.throws(() => new OasisAvatarSSO({})));
test('b64url is URL safe', () => assert.equal(b64url(new Uint8Array([251, 255, 254])), '-__-'));
