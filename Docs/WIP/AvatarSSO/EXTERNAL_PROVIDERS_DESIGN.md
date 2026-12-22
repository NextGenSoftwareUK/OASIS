# Sign up / sign in TO OASIS with Google, Facebook, Apple and others: design

Status 22 Dec 2026: design only. No code yet: this is auth and token code that must be built with the audit session's Opus review, and it needs one Core decision (the temporary claim, below). Searched Core, ONODE and the WebAPI for existing external-login code (Google, Facebook, Apple endpoints, "ExternalLogin"): none exists, so this is new.

## One generic layer, providers as config

`ExternalProviderManager` (ONODE.WebAPI service, over AvatarManager) with two adapters:
- **OIDC adapter** (Google, Apple, Microsoft, Xbox via Microsoft, LinkedIn, Amazon, Twitch, Line, Kakao, Naver): discovery document, authorization code + PKCE, ID token validated server side (RS256/ES256 per the provider's JWKS: signature, `iss`, `aud`, `exp`, `nonce`, `azp`; `kid` from the cached JWKS, refreshed on an unknown `kid` at most once a minute).
- **OAuth2 + profile call adapter** (Facebook, X, GitHub, Discord, Reddit, Spotify, Slack, Yahoo, TikTok, VK, WeChat, Epic, Telegram widget check): code exchange, then the provider's profile endpoint; subject = the provider's stable user id.
- Special: Steam (OpenID 2.0 `check_authentication` back-channel), SIWE (EIP-4361 message + signature recovery), Sign-In With Solana (ed25519 over the SIWS message), PlayStation only if partner access is granted.

Flow (server-driven, the browser never holds a provider token): `GET /api/avatar/external/{provider}/start` (state, nonce and PKCE verifier stored server side with a short expiry) -> provider -> `GET /api/avatar/external/{provider}/callback` validates, resolves the subject, then either signs the avatar in (WEB4 session as for `authenticate`), starts sign-up, or asks to link. SDK, Postman, MCP, docs and the button (`provider="google"` options after the OASIS one) follow every endpoint change.

## DNA (typed defaults, every copy, Railway)
`OASIS.Security.ExternalProviders.<Provider> = { Enabled=false, ClientId="", ClientSecret="" (secret path), Scopes, RedirectUri }`, one typed class per provider with an `Enabled` default of false, an entry in every DNA JSON copy and a row in the DNA reference. Secrets only through the hidden-input script.

## Linking rules
- Sign-up from a provider creates an avatar from the verified profile (name, email only when the provider says it is verified, photo).
- Link to an existing avatar only when the avatar is signed in (or proves control by password) AND confirms, and only for a provider email that is verified. Never merge by matching email alone (account takeover).
- Storage (David, 22 Dec): linked accounts live in the avatar's metadata (`external.<provider>` = subject, verified email, link date). Uniqueness of `<provider>:<subject>` comes from a **temporary, expiring claim**: take it before the avatar save, query avatars by that metadata key and refuse if one owns it (the claim stops two requests both passing), save, then remove the claim whether the save succeeded or failed. Sign-in resolves by an indexed metadata lookup.
- **Open decision for the audit session / Core owner:** the claim primitive. The searches found no generic claim API in the HolonManager under "Claim"; AGENTS.md names `HolonManager.UpdateSystemRecordAsync` (atomic, revision-checked) as the building block. The claim must be one expiring holon per `<provider>:<subject>` created through the manager with an atomic create-if-absent; if Core lacks that, add it to Core. Do not build a side table.

## Tests
Unit: ID-token validation (good, wrong `aud`, wrong `iss`, expired, bad signature, unknown `kid`, `alg` none/HS256, wrong nonce) per adapter; link rules (unverified email refused, no silent merge, claim lost = no link, claim released on failure). Integration and harness against each provider's test app or sandbox in CI (Google test client, Apple Services ID in sandbox, Microsoft test tenant, Facebook test app and test users, X, GitHub test OAuth app). Playwright on the OASIS sign-in page for the "Continue with ..." buttons (three sizes, three engines).

## Order
1 generic layer + OIDC adapter + Google; 2 Apple, Microsoft, Facebook, X, GitHub; 3 tier 2; 4 gaming; 5 wallets (SIWE/SIWS linked through KeyManager/WalletManager); 6 regional.

## Developer apps David must create (exact steps, per provider; secrets never in chat or source)
Redirect URI for all: `https://api.web4.oasisomniverse.one/api/avatar/external/<provider>/callback` (and the dev host).
- **Google**: console.cloud.google.com > APIs & Services > OAuth consent screen (External, app name OASIS, authorised domain oasisomniverse.one, scopes openid email profile) > Credentials > Create OAuth client ID > Web application > add the redirect URIs > copy client id and secret.
- **Apple**: developer.apple.com > Identifiers > register an App ID with Sign in with Apple, then a Services ID (the client id) > configure domain and return URL > Keys > create a key with Sign in with Apple, download the .p8 once (the DNA holds the key, key id and team id).
- **Microsoft**: entra.microsoft.com > App registrations > New (accounts in any directory and personal accounts) > Web redirect URIs > Certificates & secrets > new client secret > copy the value once.
- **Facebook**: developers.facebook.com > Create app (Consumer) > add Facebook Login > Valid OAuth Redirect URIs > Settings > Basic: app id and secret; add test users for testing; later submit for app review to leave development mode.
- **X**: developer.x.com > Project and app > User authentication settings > OAuth 2.0 (Web app, confidential) > callback URL > client id and secret.
- **GitHub**: github.com/settings/developers > New OAuth App (an organisation owner account for the org) > callback URL > generate a client secret.
Tier 2 to 5 providers get their steps added here when they are built.
