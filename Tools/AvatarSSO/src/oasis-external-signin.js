// Sign up / sign in TO OASIS with Google, Apple, Microsoft, Facebook, X or GitHub.
// Browser client for /api/avatar/external (see Docs/Devs/API Documentation/WEB4 OASIS API/External-Auth-API.md).
// No token ever goes in a URL: the page is sent back with a one-time ticket that it redeems over fetch.

const API = 'https://api.web4.oasisomniverse.one';

export async function listExternalProviders({ apiUrl = API, fetchImpl = fetch } = {}) {
  const r = await fetchImpl(`${apiUrl}/api/avatar/external/providers`);
  if (!r.ok) throw new Error(`Could not list sign-in providers (${r.status}).`);
  return r.json();
}

/** Starts the flow and navigates to the provider. Pass `token` (an avatar JWT) with `link: true` to link instead of sign in. */
export async function startExternalSignIn(provider, { returnUrl, link = false, token, apiUrl = API, fetchImpl = fetch, navigate = (u) => location.assign(u) } = {}) {
  if (!provider) throw new Error('A provider is required.');
  if (!returnUrl) throw new Error('A returnUrl is required.');
  const headers = { 'Content-Type': 'application/json' };
  if (link) { if (!token) throw new Error('Linking needs the signed-in avatar token.'); headers.Authorization = `Bearer ${token}`; }
  const r = await fetchImpl(`${apiUrl}/api/avatar/external/${encodeURIComponent(provider)}/start`, { method: 'POST', headers, body: JSON.stringify({ returnUrl, link }), credentials: 'include' });
  if (!r.ok) throw new Error(r.status === 404 ? `${provider} sign-in is not available.` : r.status === 400 ? 'This page is not allowed to use external sign-in.' : `Could not start ${provider} sign-in (${r.status}).`);
  const { authorizeUrl } = await r.json();
  if (!authorizeUrl) throw new Error('The server returned no sign-in address.');
  navigate(authorizeUrl);
  return authorizeUrl;
}

/** True when the current URL is the return from a provider (it carries a ticket). */
// The ticket rides in the URL fragment (never sent to a server, logs or Referer).
function ticketParams(href) { return new URLSearchParams(new URL(href).hash.replace(/^#/, '')); }
export function isExternalReturn(href = location.href) { return ticketParams(href).has('external_ticket'); }

/** Redeems the ticket. Resolves { status, message, errorCode, provider, email, avatar }; throws when the ticket is bad or expired. */
export async function completeExternalSignIn({ href = location.href, apiUrl = API, fetchImpl = fetch, token, history: hist = (typeof history !== 'undefined' ? history : null) } = {}) {
  const url = new URL(href);
  const ticket = ticketParams(href).get('external_ticket');
  if (!ticket) throw new Error('This is not a sign-in return.');
  if (hist) hist.replaceState(null, '', url.pathname + url.search);   // drops the whole fragment
  const r = await fetchImpl(`${apiUrl}/api/avatar/external/redeem`, { method: 'POST', headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) }, body: JSON.stringify({ ticket }), credentials: 'include' });   // credentials: the browser-binding cookie set at start
  if (r.status === 403) throw new Error('Sign in again, then link the account.');
  if (!r.ok) throw new Error('This sign-in has expired. Start again.');
  return r.json();
}
