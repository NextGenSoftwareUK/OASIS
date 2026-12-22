// Sign up / sign in TO OASIS with Google, Apple, Microsoft, Facebook, X or GitHub.
// Browser client for /api/avatar/external (see Docs/Devs/API Documentation/WEB4 OASIS API/External-Auth-API.md).
// No token ever goes in a URL: the page is sent back with a one-time ticket (in the #fragment) that it redeems over fetch.
// The page keeps a random verifier in sessionStorage and sends only its SHA-256 at start; only this page can redeem. No cookies are used,
// so it works with third-party cookies blocked (Safari, Firefox strict, Brave).

const STORE_PREFIX = 'oasis_ext_verifier_';
const b64url = (bytes) => btoa(String.fromCharCode(...bytes)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
async function sha256Hex(text) { const d = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text)); return [...new Uint8Array(d)].map((b) => b.toString(16).padStart(2, '0')).join(''); }

const API = 'https://api.web4.oasisomniverse.one';

export async function listExternalProviders({ apiUrl = API, fetchImpl = fetch } = {}) {
  const r = await fetchImpl(`${apiUrl}/api/avatar/external/providers`);
  if (!r.ok) throw new Error(`Could not list sign-in providers (${r.status}).`);
  return r.json();
}

/** Starts the flow and navigates to the provider. Pass `token` (an avatar JWT) with `link: true` to link instead of sign in. */
export async function startExternalSignIn(provider, { returnUrl, link = false, token, apiUrl = API, fetchImpl = fetch, navigate = (u) => location.assign(u), storage = (typeof sessionStorage !== 'undefined' ? sessionStorage : null) } = {}) {
  if (!provider) throw new Error('A provider is required.');
  if (!returnUrl) throw new Error('A returnUrl is required.');
  const headers = { 'Content-Type': 'application/json' };
  if (link) { if (!token) throw new Error('Linking needs the signed-in avatar token.'); headers.Authorization = `Bearer ${token}`; }
  if (!storage) throw new Error('Sign-in needs sessionStorage.');
  const verifier = b64url(crypto.getRandomValues(new Uint8Array(32)));
  const challenge = await sha256Hex(verifier);
  const r = await fetchImpl(`${apiUrl}/api/avatar/external/${encodeURIComponent(provider)}/start`, { method: 'POST', headers, body: JSON.stringify({ returnUrl, link, challenge }) });
  if (!r.ok) throw new Error(r.status === 404 ? `${provider} sign-in is not available.` : r.status === 400 ? 'This page is not allowed to use external sign-in.' : `Could not start ${provider} sign-in (${r.status}).`);
  const { authorizeUrl, state } = await r.json();
  if (!authorizeUrl || !state) throw new Error('The server returned no sign-in address.');
  storage.setItem(STORE_PREFIX + state, verifier);   // one per flow, so a second tab or a retry does not break the first
  navigate(authorizeUrl);
  return authorizeUrl;
}

/** True when the current URL is the return from a provider (it carries a ticket). */
// The ticket rides in the URL fragment (never sent to a server, logs or Referer).
function ticketParams(href) { return new URLSearchParams(new URL(href).hash.replace(/^#/, '')); }
export function isExternalReturn(href = location.href) { return ticketParams(href).has('external_ticket'); }

/** Redeems the ticket. Resolves { status, message, errorCode, provider, email, avatar }; throws when the ticket is bad or expired. */
export async function completeExternalSignIn({ href = location.href, apiUrl = API, fetchImpl = fetch, token, secondFactorCode, recoveryCode, history: hist = (typeof history !== 'undefined' ? history : null), storage = (typeof sessionStorage !== 'undefined' ? sessionStorage : null) } = {}) {
  const url = new URL(href);
  const params = ticketParams(href);
  const ticket = params.get('external_ticket'), flow = params.get('flow');
  if (!ticket) throw new Error('This is not a sign-in return.');
  const key = STORE_PREFIX + flow;
  const verifier = storage && flow ? storage.getItem(key) : null;
  if (!verifier) {
    if (hist) hist.replaceState(null, '', url.pathname + url.search);   // drops the whole fragment
    throw new Error('This sign-in was not started in this browser tab. Start again.');
  }
  const body = { ticket, verifier };
  if (secondFactorCode) body.secondFactorCode = secondFactorCode;
  if (recoveryCode) body.recoveryCode = recoveryCode;
  const r = await fetchImpl(`${apiUrl}/api/avatar/external/redeem`, { method: 'POST', headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) }, body: JSON.stringify(body) });
  if (r.status === 403) {
    const e = await r.json().catch(() => ({}));
    if (e.error === 'second_factor_required' || e.error === 'second_factor_invalid') {
      // the ticket and the verifier are kept: ask for the code, then call again with secondFactorCode (or recoveryCode)
      const err = new Error(e.message || 'Enter a code from your authenticator app to link this sign-in method.'); err.code = e.error; throw err;
    }
    storage.removeItem(key); if (hist) hist.replaceState(null, '', url.pathname + url.search);
    throw new Error('Sign in again, then link the account.');
  }
  storage.removeItem(key); if (hist) hist.replaceState(null, '', url.pathname + url.search);
  if (!r.ok) throw new Error('This sign-in has expired. Start again.');
  return r.json();
}
