# OASIS Avatar SSO & HerzID — Developer Integration Guide

**Audience:** Third-party developers integrating OASIS Avatar authentication, karma, or HerzID into their own application.  
**Base URL:** `https://api.oasisomniverse.one/api` (dev: `https://dev.api.web4.oasisomniverse.one/api`)

---

## Table of Contents

1. [Overview](#1-overview)
2. [Quick Start — 5 minutes to "Login with OASIS"](#2-quick-start)
3. [Authentication — three ways to integrate](#3-authentication)
4. [Avatar API reference](#4-avatar-api)
5. [Karma API reference](#5-karma-api)
6. [HerzID — what it is and how to add it](#6-herzid)
7. [HerzID API reference](#7-herzid-api)
8. [Voice biometrics](#8-voice-biometrics)
9. [SDK & code examples](#9-sdk--code-examples)
10. [Configuration checklist](#10-configuration-checklist)
11. [Error handling](#11-error-handling)
12. [Changelog](#12-changelog)

---

## 1. Overview

OASIS provides three things a third-party app can use:

| Feature | What it gives you |
|---------|-------------------|
| **Avatar SSO** | "Login with OASIS" — authenticate users against the OASIS Avatar system |
| **Karma** | A cross-app reputation score that follows the user across any OASIS-connected app |
| **HerzID** | A sovereign, cryptographically-sealed member identity for the Enlightened Nations / HerzWorld ecosystem |

These are independent layers. You can use any one without the others.

---

## 2. Quick Start

The fastest path: authenticate a user and get their identity in 5 minutes.

### Option A — Direct JWT (your own backend)

```http
POST /api/avatar/login
Content-Type: application/json

{
  "email": "user@example.com",
  "password": "their-password"
}
```

```json
{
  "isSuccess": true,
  "result": {
    "id": "xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx",
    "username": "alice",
    "email": "user@example.com",
    "token": "eyJ...",
    "refreshToken": "..."
  }
}
```

Store `token` as a Bearer token. Pass it in the `Authorization` header on every subsequent request:

```
Authorization: Bearer eyJ...
```

### Option B — OAuth code flow ("Login with OASIS")

The OASIS OAuth endpoints serve an avatar that is already signed in to OASIS; OASIS has no sign-in page of its own yet. The
authorization endpoint is called with the avatar's OASIS token in the `Authorization: Bearer` header, and only two callers
may hold that token:

- **The OASIS sign-in hub** (for browser applications, once it is live). The hub signs the avatar in, shows your client's
  name, redirect host and scopes, waits for the avatar's click and then calls authorize (see "Sign-in hub" below).
- **Your own backend** (server to server). It signs the avatar in with Option A (and the second step when MFA is on), calls
  authorize from the server with the token, and sends the browser to the `Location` of the 302.

A browser application must not call `/oauth/authorize` from its own origin with the avatar's token: that origin gets no CORS
headers on this endpoint, and the avatar's OASIS token must never be handed to a third-party page. The request:

```
GET /oauth/authorize
  ?client_id=YOUR_CLIENT_ID
  &redirect_uri=https://yourapp.com/auth/callback
  &response_type=code
  &scope=openid email profile herzid
  &state=RANDOM_CSRF_TOKEN
  &code_challenge=BASE64URL_SHA256_OF_VERIFIER
  &code_challenge_method=S256
```

Your client must be registered in `OASIS.Security.Oidc.Clients` (a `ClientId`, its `RedirectUris`, and for a server-side app the
SHA-256 of its `client_secret` as `ClientSecretSha256`). `redirect_uri` must equal one of the registered URIs exactly (scheme,
host, port, path and query, case-sensitive): there is no prefix or wildcard matching, and a request that does not match gets a
400 error and is never redirected. Every client must use PKCE: send `code_challenge` (43 base64url characters, the S256 hash of
the verifier) with `code_challenge_method=S256`, and the verifier at the token endpoint; a confidential client sends its secret
as well. A registered
redirect URI is absolute with no fragment and uses https; http is allowed only for localhost, and a native app may use a
private-use scheme in reverse-domain form (`com.example.app:/callback`, RFC 8252).

Your client is granted the requested scopes that are listed in its `AllowedScopes` (by default `openid`, `profile` and
`email`); other requested scopes are left out. `oasis_api` gives your client the avatar's full WEB4 session token, so an
operator lists it only for a first-party application (the HERZ app, for example); without it the access token only works at
`/oauth/userinfo`.

Once the client and its redirect URI are known, any other problem goes back to that redirect URI as
`?error=...&error_description=...&state=...` (RFC 6749 section 4.1.2.1): `unsupported_response_type`, `invalid_request` (for
example a request without S256 PKCE), `invalid_scope` (a scope OASIS does not know, or none your client is allowed), or
`login_required` when the request carries no OASIS token or carries a token that was issued to a client (only the avatar's own
OASIS session token can authorise a code).

OASIS redirects to your `redirect_uri` with `?code=AUTH_CODE&state=...`; check that the state is the one you sent. The code
works once, for 60 seconds (`AuthorizationCodeLifetimeSeconds`), for that client and redirect URI.

**Sign-in hub (browser, JSON mode).** A browser redirect cannot carry the avatar's bearer token, so the OASIS sign-in hub page calls `GET /oauth/authorize` with `fetch`, `Authorization: Bearer ...` and `Accept: application/json`. JSON mode answers only a request whose `Origin` is exactly one of `OASIS.Security.Oidc.HubOrigins` and whose `Accept` header, parsed, prefers `application/json` (with q above 0); every other request, including one from an SDK or axios that always sends `Accept: application/json`, gets the normal 302. The checks are the same as above; the reply is `{ "redirect_url": "...?code=...&state=..." }` (or the same URL with `error=...`) with `Cache-Control: no-store` and `Vary: Accept, Origin`, and the hub navigates to that URL. Only the hub origins receive CORS headers on this endpoint (`GET`, `Authorization` and `Accept` only, no credentials), whatever the case or trailing slash of the path; a client application's own origin never does. `HubOrigins` is empty by default; give the hub a dedicated origin (for example a sign-in subdomain with a strict Content-Security-Policy and no third-party scripts), because every script on a hub origin can read codes. The hub must show the client name and scopes and wait for the avatar's click before calling it, must not be framed (`frame-ancestors 'none'`) and must never put the token in a URL.

**What the hub shows before the click.** The hub reads what it shows from `GET /oauth/authorize/client?client_id=...&redirect_uri=...&scope=...`, with the avatar's own OASIS token in `Authorization: Bearer` (a token issued to a client is refused). It makes the same checks as authorize and issues no code. The answer (`Cache-Control: no-store`, `Vary: Origin`, CORS for the hub origins only) is:

```json
{ "client_id": "your-app", "client_name": "Your app", "redirect_origin": "https://yourapp.com", "scopes": ["openid", "email"] }
```

`redirect_origin` is the scheme, host and port the code will be sent to (for a native app, its scheme, such as `com.example.app:`), and `scopes` is what the client will be granted, which can be fewer than it asked for. The hub shows the client name, that origin and the scopes, and calls `/oauth/authorize` with the same parameters only after the avatar clicks to approve. Errors are JSON with the authorize error codes: `400` with `unauthorized_client` (unknown client or redirect URI), `invalid_request` or `invalid_scope`, and `401` with `login_required`. With OIDC off it answers `404`.

Exchange the code:

```http
POST /oauth/token
Content-Type: application/x-www-form-urlencoded

grant_type=authorization_code
&code=AUTH_CODE
&client_id=YOUR_CLIENT_ID
&client_secret=YOUR_CLIENT_SECRET
&redirect_uri=https://yourapp.com/auth/callback
&code_verifier=PKCE_VERIFIER
```

A confidential client authenticates with `client_secret` (form field or HTTP Basic); every client sends `code_verifier`. The
`refresh_token` grant needs the same client authentication. The response (sent with `Cache-Control: no-store`) carries an
`access_token`, its `expires_in`, the granted `scope` and a new `refresh_token`; a stored credential is never returned.

- With `oasis_api` granted, the access token is the avatar's WEB4 session token: it works on every WEB4 endpoint and names
  your client (`azp`) and the scope.
- Otherwise it is a token that only `/oauth/userinfo` accepts. It names your client and the scope too.

Either way it lasts `JwtTokenExpirationMinutes` and ends when the OASIS session it belongs to ends. The refresh token is sealed
by OASIS for your client: only your client can use it at `/oauth/token`, it keeps the granted scope (a refresh may send `scope`
to ask for fewer of the granted scopes, never more), and it is not a WEB4 refresh token (`/api/avatar/refresh` does not accept
it).

When `openid` was granted, the code exchange also returns an `id_token` (the refresh grant does not). It is a JWT signed `RS256`
with the `kid` of a key published at `GET /oauth/jwks`; it names the avatar (`sub`), your client (`aud` and `azp`), the issuer
(`iss`), `iat`, `exp`, `auth_time` (when the avatar approved the sign-in) and the `nonce` you sent to authorize. Verify it with
the key set: accept only `RS256`, take the key by `kid`, and check `iss` against the discovery issuer, `aud` against your client
id, `exp` and your nonce. During a key rotation the key set holds the old and the new key, so refetch it when you meet an
unknown `kid`. Call `GET /oauth/userinfo` with the access token for the claims of the granted scopes (it needs `openid`):

```json
{
  "sub": "avatar-uuid",
  "email": "user@example.com",
  "name": "Alice",
  "herzid": "052·0·000·000·001·✦",
  "herzid_clearance": 3
}
```

`herzid` and `herzid_clearance` are absent for users who haven't registered a HerzID — handle their absence gracefully.

> **Discovery document:** `GET /.well-known/openid-configuration` lists the issuer, the endpoints, the key set and `RS256`. OIDC libraries that need an OASIS sign-in page (NextAuth, Passport.js and similar) do not work with OASIS until the sign-in hub is live; use the calls above.

---

## 3. Authentication

### 3.1 Direct login (server-to-server or mobile)

| Endpoint | Method | Auth required |
|----------|--------|---------------|
| `/api/avatar/login` | POST | None |
| `/api/avatar/refresh` | POST | Refresh token |
| `/api/avatar/logout` | POST | Bearer |

**Login request:**
```json
{
  "email": "user@example.com",
  "password": "password"
}
```

**Login response:**
```json
{
  "isSuccess": true,
  "result": {
    "id": "uuid",
    "username": "alice",
    "email": "user@example.com",
    "token": "eyJ...",
    "refreshToken": "...",
    "tokenExpires": "2026-10-18T12:00:00Z"
  }
}
```

Tokens are short-lived (15 minutes by default). Use the refresh token endpoint to get a new one without re-authenticating:

```http
POST /api/avatar/refresh
Content-Type: application/json

{ "refreshToken": "..." }
```

### 3.2 OAuth code flow (Login with OASIS)

OASIS implements the OAuth 2.0 authorization-code flow with PKCE (RFC 6749, RFC 7636) for registered clients, plus the OIDC
discovery, key set, ID token and userinfo endpoints. It does not host a sign-in page yet, so follow section 2, Option B.

**Discovery endpoint:** `GET /.well-known/openid-configuration`

**Scopes:**

| Scope | Claims included |
|-------|-----------------|
| `openid` | `sub`, `id` (required: userinfo answers only a grant with `openid`) |
| `email` | `email` |
| `profile` | `name`, and `did` when the avatar has one |
| `herzid` | `herzid`, `herzid_clearance`, `herzid_country`, `herzid_seq` (when the avatar has a HerzID) |
| `oasis_api` | no claims: the access token is the avatar's WEB4 session token |

A client is granted only the requested scopes in its `AllowedScopes`.

**Token endpoint:** `POST /oauth/token`  
**UserInfo endpoint:** `GET /oauth/userinfo`  
**Key set:** `GET /oauth/jwks` returns the public RSA keys (`kty`, `use`, `alg`, `kid`, `n`, `e`) that sign ID tokens and the
userinfo access tokens. It may be cached for an hour (`Cache-Control: public, max-age=3600`).

**Example — exchanging the code and reading the user (Node.js):**

```js
// OASIS redirected to https://yourapp.com/auth/callback?code=...&state=... (check the state first).
const tokenResponse = await fetch('https://api.web4.oasisomniverse.one/oauth/token', {
  method: 'POST',
  headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
  body: new URLSearchParams({
    grant_type: 'authorization_code',
    code,
    client_id: process.env.OASIS_CLIENT_ID,
    client_secret: process.env.OASIS_CLIENT_SECRET,
    redirect_uri: 'https://yourapp.com/auth/callback',
    code_verifier,
  }),
});
const { access_token, refresh_token, expires_in, id_token } = await tokenResponse.json();
// Verify id_token with the keys from /oauth/jwks (RS256 only; iss, aud = your client id, exp, nonce) before trusting it.
const user = await (await fetch('https://api.web4.oasisomniverse.one/oauth/userinfo', {
  headers: { Authorization: `Bearer ${access_token}` },
})).json();
```

### 3.3 Registration

```http
POST /api/avatar/register
Content-Type: application/json

{
  "username": "alice",
  "email": "user@example.com",
  "password": "SecurePass1!",
  "firstName": "Alice",
  "lastName": "Smith",
  "acceptTerms": true
}
```

A verification email is sent. The avatar cannot log in until verified (unless `SendVerificationEmail` is disabled in the OASIS config).

---

## 4. Avatar API

All endpoints require `Authorization: Bearer <token>` unless marked **[public]**.

### GET /api/avatar  
Returns the authenticated user's avatar.

```json
{
  "isSuccess": true,
  "result": {
    "id": "uuid",
    "username": "alice",
    "email": "user@example.com",
    "firstName": "Alice",
    "lastName": "Smith",
    "bio": "...",
    "image": "https://...",
    "karmaScore": 1234,
    "level": 7,
    "createdDate": "2025-01-01T00:00:00Z",
    "lastLoginDate": "2026-10-17T09:00:00Z",
    "herzId": "052·0·000·000·001·✦",
    "herzClearanceLevel": 3
  }
}
```

### GET /api/avatar/{id}  [public]
Returns a public avatar profile by UUID.

### PATCH /api/avatar
Updates the authenticated user's profile.

```json
{
  "firstName": "Alice",
  "bio": "Building for the planet.",
  "image": "https://cdn.example.com/avatar.jpg"
}
```

---

## 5. Karma API

Karma is a cross-app reputation score. It persists across every OASIS-connected application.

### GET /api/karma/{avatarId}  [public]
Returns the karma score for any avatar.

```json
{
  "isSuccess": true,
  "result": {
    "karmaScore": 1234,
    "rank": 42,
    "level": 7,
    "nextLevelAt": 1500
  }
}
```

### POST /api/karma/add
Award karma to an avatar from your application. Requires your application's API key in the `X-Api-Key` header.

```json
{
  "avatarId": "uuid",
  "amount": 10,
  "reason": "Completed a community challenge",
  "karmaType": "karmaAkashicRecord",
  "karmaSourceType": "dApp"
}
```

### GET /api/karma/{avatarId}/history
Returns the karma history for an avatar (paginated). Requires auth.

---

## 6. HerzID

HerzID is a sovereign member identity for the Enlightened Nations / HerzWorld ecosystem. It is layered on top of OASIS Avatar SSO — every HerzID holder is also an OASIS Avatar.

### What a HerzID looks like

```
052 · 0 · 000 · 000 · 001 · ✦
 │                          │
 │   sequential number       └── QEA seal (cryptographic proof)
 └── 3-digit country code (ISO 3166-1 numeric)
```

The `✦` glyph is display-only. The actual stored seal is a single alphanumeric character (A–Z, 0–9) computed via HMAC-SHA256.

### Clearance tiers

| Level | Title | Notes |
|-------|-------|-------|
| 1 | Explorer | Before HerzID assigned |
| 2 | Wanderer | Newly registered (default) |
| 3 | Tribe Member | Community contributor |
| 4 | Contributor | Active builder |
| 5 | Ally | Trusted partner |
| 6 | Guardian | Ecosystem steward |
| 7 | Elder | Long-standing leader |
| 8 | Flame Keeper | Governance authority — can set others' clearance |
| 9 | Sovereign / Founder | Unlimited vouches, founding member |

### The vouching requirement

New members cannot self-register. An existing HerzID holder must vouch for them first. Each holder starts with **12 vouches** to gift; Founders have unlimited. Every HerzID traces back to a founder through a verifiable chain.

**Bootstrapping your integration:** You need at least one Founder HerzID before any of your users can register. Contact Enlightened Nations to register your founder account, or register directly via the OASIS API with founder-level credentials.

### Verifying a HerzID

Anyone can verify a HerzID — no authentication required:

```http
GET /api/herzid/verify/052%C2%B70%C2%B7000%C2%B7000%C2%B7001%C2%B7%E2%9C%A6
```

```json
{
  "valid": true,
  "herzId": "052·0·000·000·001·✦",
  "clearanceLevel": 2,
  "assignedDate": "2026-09-13T00:00:00Z",
  "message": "✦ QEA VERIFIED — genuine, aligned."
}
```

Use this to gate features in your app: check `valid === true` before granting access.

---

## 7. HerzID API

All endpoints require `Authorization: Bearer <token>` unless marked **[public]**.

Enable HerzID by setting `OASIS.Security.HerzId.Enabled = true` in your OASIS deployment config, or via the `OASIS_HERZID_ENABLED=true` environment variable. All endpoints return `404` when disabled.

### POST /api/herzid/vouch
Gift a vouch to a new member. Must be called before the member can register.

```json
{
  "newMemberAvatarId": "uuid-of-new-member"
}
```

```json
{
  "isSuccess": true,
  "result": {
    "success": true,
    "vouchesRemaining": 11,
    "message": "Vouch recorded."
  }
}
```

### POST /api/herzid/register
Register a HerzID for the authenticated avatar. The avatar must have been vouched for.

```json
{
  "countryCode": "052",
  "qeaProfile": "369-144-999",
  "voucherHerzId": "052·0·000·000·001·✦",
  "voiceprintId": "azure-speaker-profile-guid"
}
```

`voiceprintId` is optional — provide it if the user has enrolled a voice biometric.

```json
{
  "isSuccess": true,
  "result": {
    "herzId": "052·0·000·000·002·✦",
    "countryCode": "052",
    "sequentialNumber": 2,
    "clearanceLevel": 2,
    "assignedAt": "2026-10-17T12:00:00Z",
    "message": "HerzID assigned. You have 12 vouches to gift."
  }
}
```

### GET /api/herzid/profile
Returns the authenticated user's full HerzID profile.

```json
{
  "isSuccess": true,
  "result": {
    "herzId": "052·0·000·000·002·✦",
    "countryCode": "052",
    "globalRank": 2,
    "clearanceLevel": 2,
    "qeaTier": "QEA-2 (Wanderer)",
    "assignedDate": "2026-10-17T12:00:00Z",
    "vouchesRemaining": 12,
    "totalVouched": 0,
    "hasVoiceprint": false
  }
}
```

### GET /api/herzid/verify/{herzId}  [public]
Verify a HerzID's cryptographic seal. No authentication required.

```json
{
  "valid": true,
  "herzId": "052·0·000·000·002·✦",
  "clearanceLevel": 2,
  "assignedDate": "2026-10-17T00:00:00Z",
  "message": "✦ QEA VERIFIED — genuine, aligned."
}
```

### GET /api/herzid/vouch-chain/{herzId}  [public]
Returns the vouch chain from a HerzID up to the founding member (max 50 hops). Useful for displaying trust lineage.

```json
{
  "isSuccess": true,
  "result": [
    { "herzId": "052·0·000·000·002·✦", "clearanceLevel": 2, "isFounder": false, "vouchedBy": "052·0·000·000·001·✦" },
    { "herzId": "052·0·000·000·001·✦", "clearanceLevel": 9, "isFounder": true, "vouchedBy": null }
  ]
}
```

### GET /api/herzid/vouches-issued
Returns all members this avatar has vouched for. Requires auth.

### POST /api/herzid/set-clearance
Admin — requires clearance level 8 (Flame Keeper) or 9 (Founder).

```json
{
  "avatarId": "uuid",
  "clearanceLevel": 5
}
```

### POST /api/herzid/ghost-check/{herzId}
Admin — requires clearance level 8+. Returns a risk score to detect potential ghost accounts.

**Risk signals:**

| Signal | Weight |
|--------|--------|
| Registered < 24 hours ago | +1 |
| No voice biometric enrolled | +1 |
| Clearance still at level 1 | +1 |
| Voucher issued > 2× allocation in last 30 days | +3 |
| Voucher total exceeds allocation | +2 |

Score: 0 = Low, 1–2 = Moderate, 3–4 = High, 5+ = Critical.

---

## 8. Voice Biometrics

Optional. Requires Azure Cognitive Services Speaker Recognition to be configured on the OASIS deployment.

All endpoints require `Authorization: Bearer <token>`. Audio uploads are multipart form data (`audio` field), WAV/OGG/MP3, minimum 20 seconds.

| Endpoint | Description |
|----------|-------------|
| `GET /api/biometric/status` | Returns enrollment status for the authenticated avatar |
| `POST /api/biometric/voice/enroll` | Enrol a voice biometric — submit audio, returns a voiceprint profile id |
| `POST /api/biometric/voice/verify` | Verify a voice — returns `{ accepted: bool, score: float }` |
| `DELETE /api/biometric/voice` | Remove the voiceprint from Azure and the avatar |

The `score` returned by verify is 0–1; the minimum acceptable score is configurable (`Biometric.VoiceVerificationMinScore`, default `0.5`).

---

## 9. SDK & Code Examples

### JavaScript / TypeScript (plain fetch, no dependencies)

```ts
const OASIS_BASE = 'https://api.oasisomniverse.one/api';

async function oasisLogin(email: string, password: string) {
  const res = await fetch(`${OASIS_BASE}/avatar/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password }),
  });
  if (!res.ok) throw new Error(`OASIS login failed: ${res.status}`);
  const data = await res.json();
  if (!data.isSuccess) throw new Error(data.message);
  return data.result; // { id, username, email, token, refreshToken }
}

async function getAvatar(token: string) {
  const res = await fetch(`${OASIS_BASE}/avatar`, {
    headers: { Authorization: `Bearer ${token}` },
  });
  return (await res.json()).result;
}

async function getKarma(avatarId: string, token: string) {
  const res = await fetch(`${OASIS_BASE}/karma/${avatarId}`, {
    headers: { Authorization: `Bearer ${token}` },
  });
  return (await res.json()).result; // { karmaScore, rank, level }
}

async function verifyHerzId(herzId: string) {
  const res = await fetch(`${OASIS_BASE}/herzid/verify/${encodeURIComponent(herzId)}`);
  return (await res.json()).result; // { valid, clearanceLevel, ... }
}
```

### Official npm package

```
npm install @oasis/web4-api-client
```

```ts
import { OASISWeb4Client } from '@oasis/web4-api-client';

const client = new OASISWeb4Client({
  apiUrl: 'https://api.oasisomniverse.one/api',
});

const { result } = await client.login('user@example.com', 'password');
const avatar = await client.getAvatar(result.token);
const karma  = await client.getKarma(result.id, result.token);
```

### React hook (if using lightseed or a similar Firebase app)

The lightseed open-source starter ships `useOasisIdentity()` — a self-contained React hook that handles link, unlink, karma sync, and HerzID registration. See `docs/oasis-herzid-integration.md` in the lightseed repo.

### C# / .NET

```csharp
using var http = new HttpClient { BaseAddress = new Uri("https://api.oasisomniverse.one/api/") };

// Login
var loginResp = await http.PostAsJsonAsync("avatar/login", new { email, password });
var login = await loginResp.Content.ReadFromJsonAsync<OasisResult<AuthResult>>();

http.DefaultRequestHeaders.Authorization =
    new AuthenticationHeaderValue("Bearer", login.Result.Token);

// Get karma
var karmaResp = await http.GetFromJsonAsync<OasisResult<KarmaResult>>($"karma/{login.Result.Id}");

// Verify a HerzID
var verifyResp = await http.GetFromJsonAsync<OasisResult<HerzVerifyResult>>(
    $"herzid/verify/{Uri.EscapeDataString(herzId)}");
```

---

## 10. Configuration Checklist

If you are running your own OASIS deployment (Railway, Docker, self-hosted):

### Minimum — Avatar SSO only

```json
{
  "OASIS": {
    "Security": {
      "SecretKey": "YOUR_JWT_SIGNING_SECRET_MIN_32_CHARS",
      "JwtTokenExpirationMinutes": 15,
      "RefreshTokenExpirationDays": 7
    }
  }
}
```

Set via environment variable: `OASIS_SECURITY_SECRETKEY=...`

### Add OIDC ("Login with OASIS")

```json
{
  "OASIS": {
    "Security": {
      "Oidc": {
        "Enabled": true,
        "Issuer": "https://api.web4.oasisomniverse.one",
        "ProviderName": "OASIS",
        "AuthorizationCodeLifetimeSeconds": 60,
        "HubOrigins": [],
        "SigningKeys": [
          { "Kid": "oasis-20261221-abc123def456", "PrivateKeyPem": "<PKCS#8 PEM, kept only in the live DNA>", "NotBefore": "2026-12-21T00:00:00Z", "RetireAfter": null }
        ],
        "Clients": [
          {
            "ClientId": "your-app",
            "Name": "Your app",
            "ClientSecretSha256": "<lower-case hex SHA-256 of the client secret; empty for a public client>",
            "RedirectUris": [ "https://yourapp.com/auth/callback" ],
            "AllowedScopes": [ "openid", "profile", "email" ]
          }
        ]
      }
    }
  }
}
```

Each application is one entry in `Clients`; ask the operator to register yours. Only the SHA-256 of a client secret is stored,
never the secret itself. A client with no `ClientSecretSha256` is a public client. Every client must use PKCE (S256).
`AllowedScopes` lists the scopes the client may be granted (default `openid`, `profile`, `email`); add `herzid` for the HerzID
claims, and `oasis_api` only for a first-party application that needs the avatar's full WEB4 session token.

With `Enabled` true, two settings are required, and every OAuth endpoint answers `500` with `server_error` and a description of
what is missing until both are set:

- `Issuer`: the instance's public URL (https; http only on localhost), with no query or fragment. It is never taken from the
  request's `Host` or `X-Forwarded-Host`.
- `SigningKeys`: at least one RSA key (2048 bits or more, 3072 recommended) that can sign now. Make one with
  `python Scripts/Oidc/new_oidc_signing_key.py --out <a file outside any repository>`, which prints the entry to add, then put the
  PEM into the live DNA with `python Scripts/Security/rotate_dna_secret.py --path "OASIS.Security.Oidc.SigningKeys[0].PrivateKeyPem"
  --value-file <that file> --env <env>`. Never commit a key or paste it into chat. The newest key whose `NotBefore` has passed
  signs; every key not past `RetireAfter` is published, so to rotate add the new key with a `NotBefore` a day or more ahead, wait
  for it to sign, then set the old key's `RetireAfter` past the lifetime of the tokens it signed and remove it after that.

### Add HerzID

```json
{
  "OASIS": {
    "Security": {
      "HerzId": {
        "Enabled": true,
        "QeaPrivateSeed": "GENERATE_A_RANDOM_64_HEX_CHAR_SEED",
        "NewMemberVouches": 12,
        "SequentialDigits": 10,
        "QeaSealDisplayGlyph": "✦"
      }
    }
  }
}
```

**Environment variables (never commit secrets):**

| Variable | Purpose |
|----------|---------|
| `OASIS_SECURITY_SECRETKEY` | JWT signing secret |
| `OASIS_HERZID_QEA_SEED` | QEA seal HMAC private seed |
| `OASIS_WICCIAN_API_KEY` | Wiccian QEA Registry (optional — adds notarisation) |
| `OASIS_AZURE_SPEECH_ENDPOINT` | Azure Speaker Recognition endpoint (voice biometrics) |
| `OASIS_AZURE_SPEECH_KEY` | Azure Speaker Recognition key |

### Rate limiting

```json
{
  "OASIS": {
    "Security": {
      "RateLimiting": {
        "Enabled": true,
        "RequestsPerWindow": 100,
        "WindowSeconds": 60
      }
    }
  }
}
```

---

## 11. Error Handling

All OASIS API responses follow a consistent envelope:

```json
{
  "isSuccess": true | false,
  "message": "Human-readable description",
  "result": { ... } | null
}
```

Always check `isSuccess` before reading `result`. `message` is safe to display to the user.

**HTTP status codes:**

| Code | Meaning |
|------|---------|
| 200 | Success — check `isSuccess` in the body |
| 400 | Bad request — `message` explains what's wrong |
| 401 | Missing or expired Bearer token |
| 403 | Insufficient clearance level |
| 404 | Feature disabled (`HerzId.Enabled = false`) or resource not found |
| 429 | Rate limit exceeded |
| 500 | Server error — report to the OASIS team |

**HerzID-specific errors:**

| Scenario | message |
|----------|---------|
| User has no vouch yet | `"This avatar has not been vouched for."` |
| Voucher has no vouches left | `"Voucher has no remaining vouches."` |
| HerzID already registered | `"This avatar already has a HerzID."` |
| Invalid QEA seal on verify | `valid: false` in the result |

---

## 12. Changelog

| Date | What changed |
|------|-------------|
| 2026-12-21 | RS256 signing keys (`SigningKeys`), `id_token` on the code exchange, public keys at `/oauth/jwks`, the issuer only from configuration |
| 2026-12-21 | `GET /oauth/authorize/client`: what the sign-in hub shows before the avatar approves |
| 2026-12-21 | Scopes per client (`AllowedScopes`, `oasis_api` for the full WEB4 token), PKCE for every client, client refresh tokens bound to the client and scope |
| 2026-10-17 | This guide published |
| 2026-09-20 | HerzID Phase 3 complete — OIDC, voice biometrics, distributed counter, ghost-check, vouch-chain endpoints |
| 2026-09-13 | HerzID Phase 2 — register, vouch, verify, profile, set-clearance endpoints |
| 2026-09-01 | OASIS Avatar SSO stable on Railway WEB4 |

---

## Questions & support

- **GitHub Issues:** [github.com/NextGenSoftwareUK/OASIS-API](https://github.com/NextGenSoftwareUK/OASIS-API)
- **OASIS Developer Discord:** [oasisomniverse.one/discord](https://oasisomniverse.one/discord)
- **HerzID / Enlightened Nations:** Contact Sarah Elahina via the Enlightened Nations portal
