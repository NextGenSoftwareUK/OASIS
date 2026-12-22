// Sign In With OASIS Avatar: OAuth 2.0 authorization code + PKCE (S256) against the WEB4 OIDC endpoints
// (/oauth/authorize, /oauth/token, /oauth/userinfo). Public client: no secret ever ships to a browser.
// The avatar signs in on the OASIS sign-in hub (one origin, so one login serves every OASIS site = single sign-on).
export const DEFAULTS = {
  apiUrl: 'https://api.web4.oasisomniverse.one',
  hubUrl: 'https://oasisomniverse.one/sso/',
  scope: 'openid profile',
};
const KEY = 'oasis.sso.pending';
const SESSION = 'oasis.sso.session';

export function b64url(bytes) {
  let s = ''; for (const b of bytes) s += String.fromCharCode(b);
  return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}
export function randomString(n = 32, c = globalThis.crypto) { return b64url(c.getRandomValues(new Uint8Array(n))); }
export async function challengeFor(verifier, c = globalThis.crypto) {
  return b64url(new Uint8Array(await c.subtle.digest('SHA-256', new TextEncoder().encode(verifier))));
}

export class OasisAvatarSSO {
  constructor(o) {
    if (!o || !o.clientId || !o.redirectUri) throw new Error('clientId and redirectUri are required');
    this.o = { ...DEFAULTS, ...Object.fromEntries(Object.entries(o).filter(([, v]) => v !== undefined && v !== null && v !== '')) };
    this.store = o.storage || globalThis.sessionStorage;
    this.fetch = o.fetch || ((...a) => globalThis.fetch(...a));
    this.navigate = o.navigate || (u => globalThis.location.assign(u));
  }
  /** Start sign-in (or sign-up: the hub offers both). Redirects the browser to the hub. */
  async signIn(extra = {}) {
    const verifier = randomString(48), state = randomString(16), nonce = randomString(16);
    this.store.setItem(KEY, JSON.stringify({ verifier, state, nonce }));
    const p = new URLSearchParams({ response_type: 'code', client_id: this.o.clientId, redirect_uri: this.o.redirectUri,
      scope: this.o.scope, state, nonce, code_challenge: await challengeFor(verifier), code_challenge_method: 'S256', ...extra });
    this.navigate(`${this.o.hubUrl}?${p}`);
  }
  /** True when the current URL is the redirect back from the hub. */
  isCallback(url = globalThis.location.href) { const q = new URL(url).searchParams; return q.has('code') || q.has('error'); }
  /** Finish sign-in on the redirect page: check state, exchange the code (with the verifier), read the avatar. */
  async handleCallback(url = globalThis.location.href) {
    const q = new URL(url).searchParams, pending = JSON.parse(this.store.getItem(KEY) || 'null');
    this.store.removeItem(KEY);
    if (q.get('error')) throw new Error(q.get('error_description') || q.get('error'));
    if (!pending || !q.get('state') || q.get('state') !== pending.state) throw new Error('Sign-in state mismatch');
    const r = await this.fetch(`${this.o.apiUrl}/oauth/token`, { method: 'POST',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({ grant_type: 'authorization_code', code: q.get('code'), client_id: this.o.clientId,
        redirect_uri: this.o.redirectUri, code_verifier: pending.verifier }) });
    if (!r.ok) throw new Error('Token exchange failed (' + r.status + ')');
    const t = await r.json();
    if (t.id_token) await this.verifyIdToken(t.id_token, pending.nonce);
    const u = await this.fetch(`${this.o.apiUrl}/oauth/userinfo`, { headers: { Authorization: 'Bearer ' + t.access_token } });
    if (!u.ok) throw new Error('Could not read the avatar (' + u.status + ')');
    const session = { accessToken: t.access_token, refreshToken: t.refresh_token, expiresIn: t.expires_in, avatar: await u.json() };
    this.store.setItem(SESSION, JSON.stringify(session));
    return session;
  }
  /** Verify the RS256 id_token against the server's published keys: algorithm pinned, kid must be in the key set, then issuer, audience, expiry and nonce. */
  async verifyIdToken(jwt, nonce, now = Date.now() / 1000) {
    const [h, p, s] = String(jwt).split('.');
    if (!h || !p || !s) throw new Error('Malformed id_token');
    const dec = x => JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(x.replace(/-/g, '+').replace(/_/g, '/')), c => c.charCodeAt(0))));
    const head = dec(h), claims = dec(p);
    if (head.alg !== 'RS256') throw new Error('id_token must be RS256');
    const r = await this.fetch(`${this.o.apiUrl}/oauth/jwks`);
    if (!r.ok) throw new Error('Could not read the OASIS key set');
    const jwk = ((await r.json()).keys || []).find(k => k.kid === head.kid && k.kty === 'RSA' && !('d' in k));
    if (!jwk) throw new Error('id_token key is not published');
    const c = this.o.crypto || globalThis.crypto;
    const key = await c.subtle.importKey('jwk', jwk, { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' }, false, ['verify']);
    const sig = Uint8Array.from(atob(s.replace(/-/g, '+').replace(/_/g, '/')), x => x.charCodeAt(0));
    if (!(await c.subtle.verify('RSASSA-PKCS1-v1_5', key, sig, new TextEncoder().encode(h + '.' + p)))) throw new Error('id_token signature is not valid');
    const aud = [].concat(claims.aud || []);
    if (!aud.includes(this.o.clientId)) throw new Error('id_token is for another client');
    if (this.o.issuer && claims.iss !== this.o.issuer) throw new Error('id_token issuer mismatch');
    if (!claims.exp || claims.exp < now) throw new Error('id_token has expired');
    if (nonce && claims.nonce !== nonce) throw new Error('id_token nonce mismatch');
    return claims;
  }
  getSession() { return JSON.parse(this.store.getItem(SESSION) || 'null'); }
  signOut() { this.store.removeItem(SESSION); }
}

const MARK = '<svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><circle cx="12" cy="12" r="10" fill="none" stroke="currentColor" stroke-width="2"/><circle cx="12" cy="9" r="3" fill="currentColor"/><path d="M6.5 18c.8-3 3-4.5 5.5-4.5s4.7 1.5 5.5 4.5" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>';
const CSS = `:host{display:inline-block}button{all:unset;box-sizing:border-box;display:inline-flex;align-items:center;gap:12px;cursor:pointer;font:500 14px/1.4 Roboto,Arial,sans-serif;border-radius:6px;padding:12px 16px;min-height:44px;border:1px solid #dadce0;background:#fff;color:#1f1f1f}
:host([variant=dark]) button{background:#131314;color:#fff;border-color:#131314}:host([variant=outline]) button{background:transparent;border-color:#747775}
:host([size=small]) button{min-height:36px;padding:8px 12px;font-size:13px}:host([size=large]) button{min-height:52px;padding:12px 24px;font-size:16px}
:host([size=icon]) .t{display:none}button:focus-visible{outline:2px solid #1a73e8;outline-offset:2px}button[disabled]{opacity:.7;cursor:progress}
.s{width:16px;height:16px;border:2px solid currentColor;border-right-color:transparent;border-radius:50%;animation:r .8s linear infinite}@keyframes r{to{transform:rotate(360deg)}}`;
const LABELS = { signin: 'Sign in with OASIS Avatar', signup: 'Sign up with OASIS Avatar', continue: 'Continue with OASIS Avatar' };

/** <oasis-signin-button client-id redirect-uri scope hub-url api-url variant="light|dark|outline" size="small|medium|large|icon" text="signin|signup|continue" text-only> */
export function defineSigninButton(name = 'oasis-signin-button') {
  if (typeof customElements === 'undefined' || customElements.get(name)) return;
  customElements.define(name, class extends HTMLElement {
    static get observedAttributes() { return ['text', 'text-only', 'busy']; }
    connectedCallback() { this.root ||= this.attachShadow({ mode: 'open' }); this.render(); }
    attributeChangedCallback() { if (this.root) this.render(); }
    render() {
      const busy = this.hasAttribute('busy'), label = LABELS[this.getAttribute('text')] || LABELS.signin;
      const lead = busy ? '<span class="s" role="status"></span>' : (this.hasAttribute('text-only') ? '' : MARK);
      this.root.innerHTML = `<style>${CSS}</style><button type="button" ${busy ? 'disabled aria-busy="true"' : ''} aria-label="${label}">${lead}<span class="t">${busy ? 'Opening OASIS sign-in\u2026' : label}</span></button>`;
      this.root.querySelector('button').onclick = () => this.click_();
    }
    async click_() {
      this.setAttribute('busy', '');
      try {
        const sso = this.sso || new OasisAvatarSSO({ clientId: this.getAttribute('client-id'), redirectUri: this.getAttribute('redirect-uri'),
          hubUrl: this.getAttribute('hub-url') || undefined, apiUrl: this.getAttribute('api-url') || undefined, scope: this.getAttribute('scope') || undefined });
        await sso.signIn(this.getAttribute('text') === 'signup' ? { prompt: 'create' } : {});
      } catch (e) { this.removeAttribute('busy'); this.dispatchEvent(new CustomEvent('error', { detail: e })); }
    }
  });
}
