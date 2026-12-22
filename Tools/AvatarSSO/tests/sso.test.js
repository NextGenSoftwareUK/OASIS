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

import { webcrypto as wc } from 'node:crypto';
const u8 = s => Buffer.from(s).toString('base64url');
async function signed(claims, { alg = 'RS256', kid = 'k1', tamper = false } = {}) {
  const kp = await wc.subtle.generateKey({ name: 'RSASSA-PKCS1-v1_5', modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: 'SHA-256' }, true, ['sign', 'verify']);
  const h = u8(JSON.stringify({ alg, kid })), p = u8(JSON.stringify(claims));
  const sig = Buffer.from(await wc.subtle.sign('RSASSA-PKCS1-v1_5', kp.privateKey, Buffer.from(h + '.' + p))).toString('base64url');
  const pub = { ...(await wc.subtle.exportKey('jwk', kp.publicKey)), kid: 'k1', use: 'sig', alg: 'RS256' };
  return { jwt: h + '.' + p + '.' + (tamper ? sig.slice(0, -4) + 'AAAA' : sig), jwks: { keys: [pub] } };
}
const verifier = jwks => new OasisAvatarSSO({ clientId: 'site', redirectUri: 'https://site.test/cb', storage: mem(), fetch: async () => ({ ok: true, json: async () => jwks }) });
const good = { aud: 'site', iss: 'I', exp: 2e9, nonce: 'n1' };
test('id_token: a valid RS256 token verifies against the published key', async () => { const { jwt, jwks } = await signed(good); assert.equal((await verifier(jwks).verifyIdToken(jwt, 'n1', 1)).aud, 'site'); });
test('id_token: bad signature, HS256, unknown kid, wrong audience, expiry and nonce are refused', async () => {
  const ok = await signed(good), v = verifier(ok.jwks);
  await assert.rejects(verifier((await signed(good, { tamper: true })).jwks).verifyIdToken((await signed(good, { tamper: true })).jwt, 'n1', 1));
  await assert.rejects(v.verifyIdToken((await signed(good, { alg: 'HS256' })).jwt, 'n1', 1), /RS256/);
  const other = await signed(good, { kid: 'zz' }); await assert.rejects(verifier({ keys: [] }).verifyIdToken(other.jwt, 'n1', 1), /not published/);
  const aud = await signed({ ...good, aud: 'other' }); await assert.rejects(verifier(aud.jwks).verifyIdToken(aud.jwt, 'n1', 1), /another client/);
  await assert.rejects(v.verifyIdToken(ok.jwt, 'n1', 3e9), /expired/);
  await assert.rejects(v.verifyIdToken(ok.jwt, 'wrong', 1), /nonce/);
});
test('id_token: a published key with private fields is never used', async () => { const { jwt, jwks } = await signed(good); jwks.keys[0].d = 'x'; await assert.rejects(verifier(jwks).verifyIdToken(jwt, 'n1', 1), /not published/); });

test('undefined or empty options keep the defaults (the element passes missing attributes as undefined)', async () => {
  const nav = []; const s = new OasisAvatarSSO({ clientId: 'c', redirectUri: 'https://s.test/cb', hubUrl: undefined, apiUrl: '', scope: null, storage: mem(), navigate: u => nav.push(u) });
  await s.signIn(); assert.match(nav[0], /^https:\/\/oasisomniverse\.one\/sso\/\?/); assert.equal(new URL(nav[0]).searchParams.get('scope'), 'openid profile');
});
